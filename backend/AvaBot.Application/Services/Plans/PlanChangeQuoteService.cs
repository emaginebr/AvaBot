using Microsoft.Extensions.Options;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Settings;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Application.Services.Plans;

/// <summary>
/// Cotacao de uma troca de plano (feature 035, research R2/R6): o tipo da troca, se ha cobranca agora, o credito
/// proporcional do periodo em vigor, o total e o efeito. Usada pela previa (AgentPlanService.PreviewAsync) e
/// recalculada no servidor na criacao da assinatura (SubscriptionCheckoutService).
/// </summary>
public sealed record PlanChangeQuote
{
    public string ChangeKind { get; init; } = PlanChangeKinds.Current;
    public bool ChargeNow { get; init; }
    /// <summary>Preco cheio do plano escolhido no ciclo escolhido.</summary>
    public decimal ListAmount { get; init; }
    /// <summary>Valor pago pelo periodo em vigor (0 sem credito).</summary>
    public decimal PaidAmount { get; init; }
    public decimal ProrationCredit { get; init; }
    public int ProrationDays { get; init; }
    public int ProrationPeriodDays { get; init; }
    /// <summary>Valor cobrado agora (0 sem cobranca agora).</summary>
    public decimal TotalAmount { get; init; }
    public bool MinimumApplied { get; init; }
    /// <summary>Quando a troca passa a valer; nulo quando vale na confirmacao do pagamento (ou nao ha troca).</summary>
    public DateTime? EffectiveAt { get; init; }
    public decimal? NextChargeAmount { get; init; }
    public DateOnly? NextChargeDate { get; init; }
    /// <summary>Compra que pagou o periodo em vigor (base do credito); nula sem credito.</summary>
    public long? CreditPurchaseId { get; init; }
    /// <summary>
    /// Feature 035: valor integral das renovacoes ja pagas que aguardavam apply_at (periodo ainda nao comecado), somado
    /// ao credito. Essas compras sao fechadas sem aplicar na confirmacao do upgrade.
    /// </summary>
    public decimal DeferredCredit { get; init; }
    /// <summary>Renovacoes aguardando apply_at abatidas no credito.</summary>
    public IReadOnlyList<long> DeferredPurchaseIds { get; init; } = Array.Empty<long>();
    /// <summary>
    /// Feature 035: valor integral das compras de plano pagas e aplicadas cujo periodo ainda nao comecou (renovacao do
    /// mesmo plano paga antes do vencimento, com os lotes agendados), somado ao credito. Os lotes delas sao revogados
    /// pelo ReplacePlanLotsAsync na confirmacao do upgrade.
    /// </summary>
    public decimal FutureCredit { get; init; }
    /// <summary>Compras com o periodo ainda nao comecado abatidas no credito.</summary>
    public IReadOnlyList<long> FuturePurchaseIds { get; init; } = Array.Empty<long>();
    /// <summary>
    /// Credito que sobrou alem do que o minimo de cobranca permite usar (credito &gt; preco - minimo). Ele se perde
    /// (research R2, limitacao).
    /// </summary>
    public decimal ExcessCredit { get; init; }
}

public interface IPlanChangeQuoteService
{
    /// <summary>
    /// Cotacao da troca do plano atual do agente para <paramref name="target"/> em <paramref name="cycle"/>.
    /// <paramref name="subscription"/> e a assinatura Active ou Overdue do agente (nula sem ela).
    /// </summary>
    Task<PlanChangeQuote> QuoteAsync(Agent agent, PlanDefinition target, BillingCycle cycle, AgentSubscription? subscription);
}

public class PlanChangeQuoteService : IPlanChangeQuoteService
{
    private readonly IAgentTokenLotRepository<AgentTokenLot> _lots;
    private readonly IAgentPurchaseRepository<AgentPurchase> _purchases;
    private readonly IAgentPlanPolicy _policy;
    private readonly IAgentFreezeService _freeze;
    private readonly PaymentsSettings _settings;
    private readonly TimeProvider _time;

    public PlanChangeQuoteService(
        IAgentTokenLotRepository<AgentTokenLot> lots,
        IAgentPurchaseRepository<AgentPurchase> purchases,
        IAgentPlanPolicy policy,
        IAgentFreezeService freeze,
        IOptions<PaymentsSettings> settings,
        TimeProvider time)
    {
        _lots = lots;
        _purchases = purchases;
        _policy = policy;
        _freeze = freeze;
        _settings = settings.Value;
        _time = time;
    }

    public async Task<PlanChangeQuote> QuoteAsync(Agent agent, PlanDefinition target, BillingCycle cycle, AgentSubscription? subscription)
    {
        var now = _time.GetUtcNow().UtcDateTime;
        // O congelamento aplica antes a renovacao paga que aguardava o vencimento (AgentFreezeService, research R5).
        var frozen = (await _freeze.GetAsync(agent)).Frozen;
        var current = _policy.Get(agent);
        var kind = Classify(agent, current, target, cycle);

        PaidPeriod? paid = null;
        IReadOnlyList<AgentPurchase> deferred = Array.Empty<AgentPurchase>();
        if (IsChargedNow(kind, subscription) && !frozen && AgentPlanPolicy.IsPaidPlan(agent.PlanKey))
        {
            paid = await FindPaidPeriodAsync(agent, now);
            // Renovacao ja paga aguardando apply_at: o periodo dela ainda nao comecou, entao entra inteira no credito.
            deferred = (await _purchases.ListAwaitingApplyByAgentAsync(agent.AgentId) ?? new List<AgentPurchase>())
                .Where(p => p.Amount is > 0)
                .ToList();
        }

        var quote = Build(agent, target, cycle, kind, subscription, frozen, paid, _settings, now,
            deferred.Sum(p => p.Amount!.Value), deferred.Select(p => p.AgentPurchaseId).ToList());
        if (!quote.ChargeNow || frozen || !AgentPlanPolicy.IsPaidPlan(agent.PlanKey))
            return quote;

        // Compras pagas e aplicadas cujo periodo ainda nao comecou (renovacao paga antes do vencimento): entram inteiras.
        var future = await FindFuturePurchasesAsync(agent.AgentId, paid?.PurchaseId, deferred.Select(p => p.AgentPurchaseId), now);
        return future.Count == 0 ? quote : WithExtraCredit(quote, future.Sum(p => p.Amount!.Value),
            future.Select(p => p.AgentPurchaseId).ToList(), _settings.MinimumChargeBrl);
    }

    /// <summary>Soma um credito integral (periodo ainda nao comecado) a uma cotacao cobrada agora.</summary>
    public static PlanChangeQuote WithExtraCredit(PlanChangeQuote quote, decimal futureCredit, IReadOnlyList<long> futurePurchaseIds,
        decimal minimumCharge)
    {
        if (!quote.ChargeNow || futureCredit <= 0)
            return quote;
        var credit = quote.ProrationCredit + futureCredit;
        var net = quote.ListAmount - credit;
        var total = Math.Max(net, minimumCharge);
        return quote with
        {
            PaidAmount = quote.PaidAmount + futureCredit,
            ProrationCredit = credit,
            TotalAmount = total,
            MinimumApplied = total > net,
            FutureCredit = futureCredit,
            FuturePurchaseIds = futurePurchaseIds,
            ExcessCredit = Math.Max(0m, credit - Math.Max(0m, quote.ListAmount - minimumCharge))
        };
    }

    /// <summary>
    /// Compras de plano pagas e aplicadas cujos lotes ainda nao comecaram: o primeiro lote da compra comeca depois de
    /// agora. A compra do periodo em vigor (a do lote ativo; no anual, os 12 lotes sao dela) ja entra pelo proporcional
    /// e as renovacoes aguardando apply_at ja entram pelo valor integral: nenhuma e contada duas vezes.
    /// </summary>
    private async Task<List<AgentPurchase>> FindFuturePurchasesAsync(long agentId, long? currentPurchaseId, IEnumerable<long> deferredIds,
        DateTime now)
    {
        var skip = new HashSet<long>(deferredIds);
        if (currentPurchaseId is { } currentId)
            skip.Add(currentId);

        var result = new List<AgentPurchase>();
        var candidates = (await _lots.ListScheduledPlanLotsAsync(agentId, now) ?? new List<AgentTokenLot>())
            .Select(l => l.AgentPurchaseId!.Value)
            .Distinct()
            .Where(id => !skip.Contains(id));
        foreach (var purchaseId in candidates)
        {
            var lots = await _lots.ListPlanLotsByPurchaseAsync(purchaseId);
            if (lots.Count == 0 || lots.Min(l => l.StartsAt) <= now)
                continue; // periodo ja comecado: e o periodo em vigor (proporcional)
            var purchase = await _purchases.GetByIdAsync(purchaseId);
            if (purchase is { PaymentStatus: PurchasePaymentStatus.Paid, AppliedAt: not null, Amount: > 0 }
                && purchase.Type != PurchaseType.TokenPack)
                result.Add(purchase);
        }
        return result;
    }

    /// <summary>Tipo da troca (contracts/api.md): pela ordem dos planos e pelo ciclo.</summary>
    public static string Classify(Agent agent, PlanDefinition current, PlanDefinition target, BillingCycle cycle)
    {
        if (target.Key == PlanKeys.Free || AgentPurchaseService.Amount(target, cycle) <= 0)
            return agent.PlanKey == target.Key ? PlanChangeKinds.Current : PlanChangeKinds.Cancel;
        if (agent.PlanKey == target.Key && agent.BillingCycle == cycle)
            return PlanChangeKinds.Current;
        if (!AgentPlanPolicy.IsPaidPlan(agent.PlanKey) || target.Order > current.Order)
            return PlanChangeKinds.Upgrade;

        var toAnnual = cycle == BillingCycle.Annual && agent.BillingCycle != BillingCycle.Annual;
        // Mensal para anual e cobrado na hora (feature 032), mesmo num plano de ordem menor.
        if (toAnnual)
            return PlanChangeKinds.ToAnnual;
        return target.Order < current.Order ? PlanChangeKinds.Downgrade : PlanChangeKinds.ToMonthly;
    }

    /// <summary>
    /// Ha cobranca agora: upgrade e troca para anual; downgrade e troca para mensal so sem assinatura (plano pago sem
    /// assinatura so muda pagando, feature 032).
    /// </summary>
    public static bool IsChargedNow(string kind, AgentSubscription? subscription) => kind switch
    {
        PlanChangeKinds.Upgrade or PlanChangeKinds.ToAnnual => true,
        PlanChangeKinds.Downgrade or PlanChangeKinds.ToMonthly => subscription == null,
        _ => false
    };

    /// <summary>Periodo pago em vigor: valor, inicio, fim e dias (base do credito).</summary>
    public sealed record PaidPeriod(long PurchaseId, decimal Amount, DateTime StartUtc, DateTime EndUtc, int PeriodDays);

    /// <summary>Monta a cotacao (funcao pura, testavel sem banco).</summary>
    /// <param name="deferredCredit">Valor integral das renovacoes pagas aguardando apply_at (somado ao credito).</param>
    public static PlanChangeQuote Build(Agent agent, PlanDefinition target, BillingCycle cycle, string kind,
        AgentSubscription? subscription, bool frozen, PaidPeriod? paid, PaymentsSettings settings, DateTime now,
        decimal deferredCredit = 0m, IReadOnlyList<long>? deferredPurchaseIds = null)
    {
        var listAmount = AgentPurchaseService.Amount(target, cycle);
        var expiresOn = AgentPlanPolicy.IsPaidPlan(agent.PlanKey) ? PlanPeriod.ExpiresOn(agent.PlanRenewsAt) : (DateOnly?)null;

        switch (kind)
        {
            case PlanChangeKinds.Upgrade:
            case PlanChangeKinds.ToAnnual:
            case PlanChangeKinds.Downgrade when subscription == null:
            case PlanChangeKinds.ToMonthly when subscription == null:
            {
                var proration = paid != null && !frozen
                    ? PlanProration.Compute(paid.Amount, paid.StartUtc, paid.EndUtc, paid.PeriodDays, now, listAmount, settings.MinimumChargeBrl)
                    : PlanProrationResult.NoCredit(listAmount, settings.MinimumChargeBrl);
                var hasProportional = proration.Credit > 0;
                var deferred = frozen ? 0m : Math.Max(0m, deferredCredit);
                // Credito = proporcional do periodo em vigor + renovacoes pagas que ainda nao comecaram (integrais).
                var credit = proration.Credit + deferred;
                var net = listAmount - credit;
                var total = Math.Max(net, settings.MinimumChargeBrl);
                var paidAmount = (hasProportional ? paid!.Amount : 0m) + deferred;
                // Proximas cobrancas: preco cheio, no fim do periodo novo aberto na confirmacao.
                var newPeriod = PlanPeriod.Compute(now, null, cycle, isReplacement: true, settings);
                return new PlanChangeQuote
                {
                    ChangeKind = kind,
                    ChargeNow = true,
                    ListAmount = listAmount,
                    PaidAmount = credit > 0 ? paidAmount : 0m,
                    ProrationCredit = credit,
                    ProrationDays = hasProportional ? proration.RemainingDays : 0,
                    ProrationPeriodDays = hasProportional ? proration.PeriodDays : 0,
                    TotalAmount = total,
                    MinimumApplied = total > net,
                    EffectiveAt = null,
                    NextChargeAmount = listAmount,
                    NextChargeDate = newPeriod.DueDate,
                    CreditPurchaseId = hasProportional ? paid!.PurchaseId : null,
                    DeferredCredit = deferred,
                    DeferredPurchaseIds = deferred > 0 ? deferredPurchaseIds ?? Array.Empty<long>() : Array.Empty<long>(),
                    // O que nao cabe no preco (respeitado o minimo) se perde.
                    ExcessCredit = Math.Max(0m, credit - Math.Max(0m, listAmount - settings.MinimumChargeBrl))
                };
            }
            case PlanChangeKinds.Downgrade:
            case PlanChangeKinds.ToMonthly:
                return new PlanChangeQuote
                {
                    ChangeKind = kind,
                    ChargeNow = false,
                    ListAmount = listAmount,
                    // Com a conta congelada, o fim do periodo ja passou: vale quando a cobranca for paga.
                    EffectiveAt = agent.PlanRenewsAt,
                    NextChargeAmount = listAmount,
                    NextChargeDate = expiresOn
                };
            case PlanChangeKinds.Cancel:
            {
                var endsLater = subscription != null && !frozen && agent.PlanRenewsAt > now;
                return new PlanChangeQuote
                {
                    ChangeKind = kind,
                    ChargeNow = false,
                    ListAmount = 0m,
                    EffectiveAt = endsLater ? agent.PlanRenewsAt : now
                };
            }
            default:
                return new PlanChangeQuote
                {
                    ChangeKind = PlanChangeKinds.Current,
                    ChargeNow = false,
                    ListAmount = listAmount,
                    NextChargeAmount = subscription != null ? listAmount : null,
                    NextChargeDate = subscription != null ? expiresOn : null
                };
        }
    }

    /// <summary>
    /// Compra paga que gerou o periodo em vigor (research R2): achada pelo lote do plano em vigor; o periodo vai do
    /// inicio do primeiro lote dela ao fim do ultimo (limitado a plan_renews_at). Plano sem tokens (sem lote): a ultima
    /// compra de plano aplicada no mesmo plano e ciclo, com o periodo do agente. Nulo sem compra paga.
    /// </summary>
    private async Task<PaidPeriod?> FindPaidPeriodAsync(Agent agent, DateTime now)
    {
        var lot = await _lots.GetCurrentPlanLotAsync(agent.AgentId, now);
        if (lot?.AgentPurchaseId is { } purchaseId)
        {
            var purchase = await _purchases.GetByIdAsync(purchaseId);
            if (purchase is not { PaymentStatus: PurchasePaymentStatus.Paid, Amount: > 0 })
                return null;

            var lots = await _lots.ListPlanLotsByPurchaseAsync(purchaseId);
            var start = lots.Count > 0 ? lots.Min(l => l.StartsAt) : lot.StartsAt;
            var end = lots.Count > 0 ? lots.Max(l => l.ExpiresAt) : lot.ExpiresAt;
            if (agent.PlanRenewsAt < end)
                end = agent.PlanRenewsAt;
            var cycle = purchase.BillingCycle ?? agent.BillingCycle;
            return new PaidPeriod(purchaseId, purchase.Amount!.Value, start, end, PeriodDays(cycle));
        }

        var last = await _purchases.GetLastAppliedPlanPurchaseAsync(agent.AgentId);
        if (last == null || last.Amount is not > 0 || last.ToPlanKey != agent.PlanKey
            || (last.BillingCycle ?? agent.BillingCycle) != agent.BillingCycle)
            return null;
        return new PaidPeriod(last.AgentPurchaseId, last.Amount.Value, agent.PlanStartedAt, agent.PlanRenewsAt, PeriodDays(agent.BillingCycle));
    }

    private int PeriodDays(BillingCycle cycle) =>
        Math.Max(1, _settings.PlanPeriodDays) * (cycle == BillingCycle.Annual ? Math.Max(1, _settings.AnnualPeriods) : 1);
}
