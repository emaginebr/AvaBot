using AvaBot.Application.Services.AiConfig;
using AvaBot.Application.Services.Email;
using AvaBot.Application.Services.Payments;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Settings;
using AvaBot.Infra.Interfaces.Repository;
using Microsoft.Extensions.Logging;

namespace AvaBot.Application.Services.Plans;

/// <summary>
/// Catalogo, plano do agente, previa e troca de plano (feature 028, research R2/R7). A troca nao apaga configuracao
/// (FR-007, FR-010). Feature 032 (T042): plano pago so com assinatura paga. Upgrade, troca de mensal para anual ou
/// plano pago sem assinatura respondem 402 (PaymentRequiredException); downgrade pago e troca de anual para mensal
/// ficam agendados para a renovacao; o Gratuito cancela a assinatura (ou, sem ela, troca na hora).
/// </summary>
public class AgentPlanService
{
    public const string PlanRequiredMessage = "Escolha um plano.";
    public const string BillingCycleRequiredMessage = "Escolha mensal ou anual.";
    public const int HistoryLimit = 50;

    private readonly IAgentRepository<Agent> _agents;
    private readonly IAgentPlanChangeRepository<AgentPlanChange> _planChanges;
    private readonly IAgentTokenBalanceRepository<AgentTokenBalance> _balances;
    private readonly IAgentImageRepository<AgentImage> _images;
    private readonly IAgentPlanPolicy _policy;
    private readonly AgentPurchaseService _purchases;
    private readonly IUserRepository<User> _users;
    private readonly IEmailNotificationService _emails;
    private readonly ILogger<AgentPlanService> _logger;
    private readonly Func<DateTime> _utcNow;
    private readonly IUnitOfWork? _unitOfWork;
    // Feature 032: sem assinaturas (testes antigos), todo agente e tratado como sem assinatura.
    private readonly IPlanSubscriptions? _subscriptions;
    // Feature 033: lotes do plano e congelamento. Sem eles (testes antigos), nenhum lote e criado e o congelamento
    // e calculado so com a assinatura atual.
    private readonly ITokenLotService? _tokenLots;
    private readonly IAgentFreezeService? _freeze;
    // Feature 035: cotacao da troca (tipo, credito e efeito). Sem ela (testes antigos), a previa so classifica, sem credito.
    private readonly IPlanChangeQuoteService? _quotes;

    public AgentPlanService(
        IAgentRepository<Agent> agents,
        IAgentPlanChangeRepository<AgentPlanChange> planChanges,
        IAgentTokenBalanceRepository<AgentTokenBalance> balances,
        IAgentImageRepository<AgentImage> images,
        IAgentPlanPolicy policy,
        AgentPurchaseService purchases,
        IUserRepository<User> users,
        IEmailNotificationService emails,
        ILogger<AgentPlanService> logger,
        IUnitOfWork? unitOfWork = null,
        IPlanSubscriptions? subscriptions = null,
        ITokenLotService? tokenLots = null,
        IAgentFreezeService? freeze = null,
        IPlanChangeQuoteService? quotes = null)
        : this(agents, planChanges, balances, images, policy, purchases, users, emails, logger, () => DateTime.UtcNow, unitOfWork, subscriptions,
            tokenLots, freeze, quotes) { }

    public AgentPlanService(
        IAgentRepository<Agent> agents,
        IAgentPlanChangeRepository<AgentPlanChange> planChanges,
        IAgentTokenBalanceRepository<AgentTokenBalance> balances,
        IAgentImageRepository<AgentImage> images,
        IAgentPlanPolicy policy,
        AgentPurchaseService purchases,
        IUserRepository<User> users,
        IEmailNotificationService emails,
        ILogger<AgentPlanService> logger,
        Func<DateTime> utcNow,
        IUnitOfWork? unitOfWork = null,
        IPlanSubscriptions? subscriptions = null,
        ITokenLotService? tokenLots = null,
        IAgentFreezeService? freeze = null,
        IPlanChangeQuoteService? quotes = null)
    {
        _agents = agents;
        _planChanges = planChanges;
        _balances = balances;
        _images = images;
        _policy = policy;
        _purchases = purchases;
        _users = users;
        _emails = emails;
        _logger = logger;
        _utcNow = utcNow;
        _unitOfWork = unitOfWork;
        _subscriptions = subscriptions;
        _tokenLots = tokenLots;
        _freeze = freeze;
        _quotes = quotes;
    }

    public PlanCatalogInfo GetCatalog() => new()
    {
        Plans = _policy.Catalog.Active.Select(ToPlanInfo).ToList(),
        TokenPacks = _policy.Catalog.TokenPacks.Where(t => t > 0).Distinct().OrderBy(t => t).ToList()
    };

    public static PlanInfo ToPlanInfo(PlanDefinition plan) => new()
    {
        Key = plan.Key,
        Name = plan.Name,
        MonthlyPrice = plan.MonthlyPrice,
        AnnualDiscountPercent = plan.AnnualDiscountPercent,
        AnnualMonthlyPrice = plan.AnnualMonthlyPrice,
        AnnualTotalPrice = plan.AnnualTotalPrice,
        MonthlyTokens = plan.MonthlyTokens,
        CustomBranding = plan.CustomBranding,
        Telegram = plan.Telegram,
        Whatsapp = plan.Whatsapp,
        PowerBI = plan.PowerBI,
        Mcp = plan.Mcp,
        Consulting = plan.Consulting
    };

    /// <summary>Plano do agente para qualquer membro (FR-008: so o dono troca).</summary>
    public async Task<AgentPlanInfo> GetAsync(long agentId, long userId)
    {
        var agent = await LoadAsync(agentId, userId);
        var subscription = _subscriptions == null ? null : await _subscriptions.GetCurrentAsync(agent.AgentId);
        return await ToInfoAsync(agent, userId, subscription);
    }

    /// <summary>
    /// O que a troca faria, sem trocar. So o dono. Feature 035 (research R6): o tipo da troca, se ha cobranca agora, o
    /// credito proporcional, o total, o efeito e a proxima cobranca (contracts/api.md). Sem billingCycle, o ciclo atual.
    /// </summary>
    public async Task<PlanPreviewInfo> PreviewAsync(long agentId, long userId, string? planKey, string? billingCycle)
    {
        var agent = await LoadOwnedAsync(agentId, userId);
        var target = RequireActivePlan(planKey);
        var cycle = string.IsNullOrWhiteSpace(billingCycle) ? agent.BillingCycle : RequireCycle(billingCycle);

        var subscription = _subscriptions == null ? null : await _subscriptions.GetCurrentAsync(agent.AgentId);
        var quote = _quotes != null
            ? await _quotes.QuoteAsync(agent, target, cycle, subscription)
            : FallbackQuote(agent, target, cycle, subscription);

        var current = _policy.Get(agent);
        var lost = await LostFeaturesAsync(agent, current, target);
        var used = await UsedThisMonthAsync(agent.AgentId);

        return new PlanPreviewInfo
        {
            ChangeKind = quote.ChangeKind,
            ChargeNow = quote.ChargeNow,
            ListAmount = quote.ListAmount,
            ProrationCredit = quote.ProrationCredit,
            ProrationDays = quote.ProrationDays,
            ProrationPeriodDays = quote.ProrationPeriodDays,
            PaidAmount = quote.PaidAmount,
            TotalAmount = quote.ChargeNow ? quote.TotalAmount : 0m,
            MinimumApplied = quote.ChargeNow && quote.MinimumApplied,
            EffectiveAt = quote.EffectiveAt,
            NextChargeAmount = quote.NextChargeAmount,
            NextChargeDate = quote.NextChargeDate,
            LostFeatures = lost.Select(f => f.ToKey()).ToList(),
            NewMonthlyTokens = target.MonthlyTokens,
            MonthlyRemainingAfter = Math.Max(0, target.MonthlyTokens - used),
            IsDowngrade = target.Order < current.Order
        };
    }

    // Sem o servico de cotacao: classifica e monta sem credito, com os prazos padrao.
    private PlanChangeQuote FallbackQuote(Agent agent, PlanDefinition target, BillingCycle cycle, AgentSubscription? subscription)
    {
        var now = _utcNow();
        var kind = PlanChangeQuoteService.Classify(agent, _policy.Get(agent), target, cycle);
        var frozen = _policy.IsFrozen(agent, subscription, now);
        return PlanChangeQuoteService.Build(agent, target, cycle, kind, subscription, frozen, null,
            _tokenLots?.Settings ?? new PaymentsSettings(), now);
    }

    /// <summary>
    /// Troca o plano e/ou o ciclo. So o dono; exige confirmacao quando desliga recursos em uso. Feature 032 (T042):
    /// - upgrade, troca de mensal para anual ou plano pago sem assinatura: PaymentRequiredException (402);
    /// - downgrade pago ou troca de anual para mensal: agenda na assinatura para a proxima renovacao (scheduled);
    /// - Gratuito: cancela a assinatura (o plano continua ate o fim do periodo); sem assinatura, troca na hora.
    /// </summary>
    public async Task<AgentPlanInfo> ChangeAsync(long agentId, long userId, AgentPlanChangeInfo info)
    {
        var agent = await LoadOwnedAsync(agentId, userId);
        var target = RequireActivePlan(info.PlanKey);
        var cycle = RequireCycle(info.BillingCycle);
        var subscription = _subscriptions == null ? null : await _subscriptions.GetCurrentAsync(agent.AgentId);

        if (agent.PlanKey == target.Key && agent.BillingCycle == cycle)
        {
            // Voltar ao plano atual desfaz um downgrade agendado.
            if (subscription?.ScheduledPlanKey != null && subscription.PlanKey == target.Key && subscription.BillingCycle == cycle)
                await _subscriptions!.ScheduleChangeAsync(agent, subscription, target, cycle);
            return await ToInfoAsync(agent, userId, subscription);
        }

        var current = _policy.Get(agent);
        var isFree = target.Key == PlanKeys.Free || AgentPurchaseService.Amount(target, cycle) <= 0;

        if (!isFree)
        {
            var upgrade = target.Order > current.Order;
            var toAnnual = cycle == BillingCycle.Annual && agent.BillingCycle != BillingCycle.Annual;
            if (subscription == null || upgrade || toAnnual)
                throw new PaymentRequiredException(target.Key, cycle);
        }

        var lost = await LostFeaturesAsync(agent, current, target);
        if (lost.Count > 0 && !info.Confirm)
            throw new PlanChangeConfirmationRequiredException(lost);

        if (subscription != null)
        {
            if (isFree)
                await _subscriptions!.CancelAsync(agent, subscription, userId);
            else
                await _subscriptions!.ScheduleChangeAsync(agent, subscription, target, cycle);

            _logger.LogInformation(isFree
                    ? "Assinatura do agente {AgentId} cancelada pela troca para {To} ({Cycle}) pelo usuario {UserId}."
                    : "Troca do agente {AgentId} para {To} ({Cycle}) agendada pelo usuario {UserId}.",
                agent.AgentId, target.Key, cycle.ToKey(), userId);
            return await ToInfoAsync(agent, userId, isFree ? null : subscription);
        }

        // Sem assinatura, so o Gratuito chega aqui: troca na hora, como na feature 031.
        var fromKey = agent.PlanKey;
        var fromCycle = agent.BillingCycle;
        var now = _utcNow();

        // Feature 031 (research R6): agente, historico, cota e compra numa transacao so; uma falha em qualquer
        // passo desfaz a troca inteira, para o historico de compras ficar completo.
        AgentPurchase purchase = null!;
        await InTransactionAsync(async () =>
        {
            await ApplyChangeCoreAsync(agent, target, cycle, userId, now);
            purchase = await _purchases.RecordPlanChangeAsync(agent, current, target, fromCycle, cycle, userId, now);
        });

        // O email vai para a fila so depois da confirmacao, e nunca derruba nada.
        await NotifyPlanChangedAsync(agent, purchase, current, target, userId);

        _logger.LogInformation("Plano do agente {AgentId} trocado de {From} para {To} ({Cycle}) pelo usuario {UserId}.",
            agent.AgentId, fromKey, target.Key, cycle.ToKey(), userId);

        return await ToInfoAsync(agent, userId);
    }

    /// <summary>
    /// Aplicacao da troca (feature 031): agente (plano, ciclo e datas) e historico. Nao grava a compra nem abre
    /// transacao: o chamador decide (ChangeAsync ou ApplyPaidChangeAsync). Feature 033: o plano pago recebe o periodo
    /// (inicio e fim) calculado pelo PlanPeriod; sem periodo (Gratuito), as datas de sempre.
    /// </summary>
    private Task ApplyChangeCoreAsync(Agent agent, PlanDefinition target, BillingCycle cycle, long? userId, DateTime now,
        PlanPeriodResult? period = null) =>
        PlanChangeApplier.ApplyAsync(_agents, _planChanges, agent, target, cycle, period?.StartUtc ?? now, userId, now,
            renewsAt: period?.EndUtc);

    /// <summary>
    /// Feature 032 (T017/T042): aplica uma troca de plano ja paga, descrita pela compra (plano e ciclo de destino).
    /// Usa a mesma rotina da feature 031 (agente, historico e cota), dentro da transacao do chamador (ou numa
    /// propria). Nao grava a compra (ja existe) nem envia email: o chamador chama NotifyPaidPlanChangedAsync
    /// depois do commit. Devolve os planos de origem e de destino.
    /// </summary>
    public async Task<(PlanDefinition From, PlanDefinition To)> ApplyPaidChangeAsync(Agent agent, AgentPurchase purchase, long? userId, DateTime now)
    {
        // Sem exigir "ativo": o plano pode ter saido do catalogo entre a cobranca e o pagamento.
        var target = _policy.Catalog.Find(purchase.ToPlanKey)
            ?? throw new InvalidOperationException(PlanRequiredMessage);
        var cycle = purchase.BillingCycle ?? agent.BillingCycle;
        var current = _policy.Get(agent);

        // Feature 033 (research R2/R5): o pagamento abre um periodo de 30 dias (anual: 12) e cria os lotes do plano.
        // Upgrade, troca de mensal para anual e saida do Gratuito comecam na confirmacao e substituem os lotes do
        // plano anterior; o mesmo plano pago antes do vencimento cola o periodo novo no atual.
        var isReplacement = IsReplacement(agent, current, target, cycle);
        var period = _tokenLots?.ComputePeriod(agent, cycle, isReplacement, now);

        await InTransactionAsync(async () =>
        {
            await ApplyChangeCoreAsync(agent, target, cycle, userId, now, period);
            if (_tokenLots != null && period != null)
            {
                if (isReplacement)
                    await _tokenLots.ReplacePlanLotsAsync(agent.AgentId, now);
                await _tokenLots.CreatePlanLotsAsync(agent, purchase, target, period, now);
            }
        });

        _logger.LogInformation("Plano pago aplicado ao agente {AgentId}: {From} para {To} ({Cycle}), compra {PurchaseId}.",
            agent.AgentId, current.Key, target.Key, cycle.ToKey(), purchase.AgentPurchaseId);
        return (current, target);
    }

    /// <summary>
    /// Feature 033: o pagamento substitui o periodo em vigor (comeca na confirmacao) quando sai de um plano sem periodo
    /// pago (Gratuito), troca de plano ou passa de mensal para anual. Senao, e uma renovacao antecipada ou atrasada.
    /// </summary>
    public static bool IsReplacement(Agent agent, PlanDefinition current, PlanDefinition target, BillingCycle cycle) =>
        !AgentPlanPolicy.IsPaidPlan(agent.PlanKey)
        || current.Key != target.Key
        || (cycle == BillingCycle.Annual && agent.BillingCycle != BillingCycle.Annual);

    /// <summary>Feature 032: email de troca de plano paga, com a frase do pagamento. Chamar depois do commit. Nunca lanca.</summary>
    public Task NotifyPaidPlanChangedAsync(Agent agent, AgentPurchase purchase, PlanDefinition from, PlanDefinition to,
        long actorUserId, string paymentNote) =>
        NotifyPlanChangedAsync(agent, purchase, from, to, actorUserId, paymentNote);

    private Task InTransactionAsync(Func<Task> work) =>
        _unitOfWork == null ? work() : _unitOfWork.ExecuteInTransactionAsync(work);

    /// <summary>
    /// Recursos do plano atual que o novo nao tem e que o agente usa (data-model, "Troca"): Telegram com
    /// token, WhatsApp com sessao, Power BI ligado, nome ou imagem proprios e, sempre, o MCP.
    /// </summary>
    public async Task<List<PlanFeature>> LostFeaturesAsync(Agent agent, PlanDefinition current, PlanDefinition target)
    {
        var lost = new List<PlanFeature>();
        foreach (var feature in PlanEnumNames.AllFeatures)
        {
            if (!current.Has(feature) || target.Has(feature))
                continue;

            var inUse = feature switch
            {
                PlanFeature.CustomBranding => !string.Equals(agent.Name, PlanKeys.DefaultAgentName, StringComparison.Ordinal)
                    || !string.IsNullOrEmpty(agent.ImagePreset)
                    || await _images.GetHashAsync(agent.AgentId) != null,
                PlanFeature.Telegram => !string.IsNullOrEmpty(agent.TelegramBotToken),
                PlanFeature.Whatsapp => !string.IsNullOrEmpty(agent.WhatsappToken),
                PlanFeature.PowerBI => agent.PowerBIEnabled,
                PlanFeature.Mcp => true,
                _ => false
            };

            if (inUse)
                lost.Add(feature);
        }

        return lost;
    }

    /// <summary>Recursos do plano de destino que a origem nao tem.</summary>
    public static List<PlanFeature> GainedFeatures(PlanDefinition current, PlanDefinition target) =>
        PlanEnumNames.AllFeatures.Where(f => target.Has(f) && !current.Has(f)).ToList();

    /// <summary>Recursos do plano de origem que o destino nao tem (em uso ou nao).</summary>
    public static List<PlanFeature> RemovedFeatures(PlanDefinition current, PlanDefinition target) =>
        PlanEnumNames.AllFeatures.Where(f => current.Has(f) && !target.Has(f)).ToList();

    // Email so para o dono (Q1 = A). Hoje o dono e quem troca. Nunca lanca.
    private async Task NotifyPlanChangedAsync(Agent agent, AgentPurchase purchase, PlanDefinition current, PlanDefinition target, long actorUserId,
        string? paymentNote = null)
    {
        try
        {
            var ownerId = agent.OwnerUserId ?? actorUserId;
            var owner = agent.Owner?.UserId == ownerId ? agent.Owner : await _users.GetByIdAsync(ownerId);
            if (owner == null)
                return;
            var actor = actorUserId == owner.UserId ? owner : await _users.GetByIdAsync(actorUserId);

            if (paymentNote == null)
                _emails.EnqueuePlanChanged(owner, agent, purchase, current, target,
                    GainedFeatures(current, target), RemovedFeatures(current, target), actor?.Name ?? owner.Name);
            else
                _emails.EnqueuePlanChanged(owner, agent, purchase, current, target,
                    GainedFeatures(current, target), RemovedFeatures(current, target), actor?.Name ?? owner.Name, paymentNote);
        }
        catch (Exception ex)
        {
            _logger.LogError("Erro ao preparar o email de troca de plano do agente {AgentId}: {Error}", agent.AgentId, ex.GetType().Name);
        }
    }

    private async Task<long> UsedThisMonthAsync(long agentId)
    {
        var balance = await _balances.GetAsync(agentId, TokenQuotaService.PeriodStartFor(_utcNow()));
        return balance?.UsedTokens ?? 0;
    }

    private PlanDefinition RequireActivePlan(string? planKey)
    {
        var plan = _policy.Catalog.Find(planKey);
        if (plan == null || !plan.Active)
            throw new InvalidOperationException(PlanRequiredMessage);
        return plan;
    }

    private static BillingCycle RequireCycle(string? billingCycle) =>
        PlanEnumNames.ParseBillingCycle(billingCycle)
            ?? throw new InvalidOperationException(BillingCycleRequiredMessage);

    private async Task<Agent> LoadAsync(long agentId, long userId) =>
        await _agents.GetByIdAsync(agentId, userId)
            ?? throw new KeyNotFoundException("Agente nao encontrado");

    private async Task<Agent> LoadOwnedAsync(long agentId, long userId)
    {
        var agent = await LoadAsync(agentId, userId);
        if (agent.OwnerUserId != userId)
            throw new AgentOwnerRequiredException(AgentOwnerRequiredException.OwnerOnlyMessage);
        return agent;
    }

    private async Task<AgentPlanInfo> ToInfoAsync(Agent agent, long userId, AgentSubscription? subscription = null)
    {
        var plan = _policy.Get(agent);
        var catalogPlan = _policy.Catalog.Find(agent.PlanKey);
        var history = await _planChanges.ListByAgentAsync(agent.AgentId, HistoryLimit);

        var paid = AgentPlanPolicy.IsPaidPlan(agent.PlanKey);
        var frozen = _freeze != null
            ? (await _freeze.GetAsync(agent)).Frozen
            : _policy.IsFrozen(agent, subscription, _utcNow());
        var pendingPurchaseId = frozen && _subscriptions != null
            ? await _subscriptions.GetPendingPurchaseIdAsync(agent.AgentId)
            : null;
        // Feature 035 (research R5): renovacao com downgrade paga, aguardando o fim do periodo.
        var awaiting = paid ? await _purchases.GetAwaitingApplyAsync(agent.AgentId) : null;

        return new AgentPlanInfo
        {
            PlanKey = agent.PlanKey,
            PlanName = plan.Name,
            BillingCycle = agent.BillingCycle.ToKey(),
            StartedAt = agent.PlanStartedAt,
            RenewsAt = agent.PlanRenewsAt,
            ExpiresOn = paid ? PlanPeriod.ExpiresOn(agent.PlanRenewsAt) : null,
            Frozen = frozen,
            PendingPurchaseId = pendingPurchaseId,
            CanChange = agent.OwnerUserId == userId,
            PlanActive = catalogPlan?.Active == true,
            Plan = catalogPlan != null ? ToPlanInfo(catalogPlan) : null,
            History = history.Select(h => new AgentPlanHistoryInfo
            {
                FromPlanKey = h.FromPlanKey,
                ToPlanKey = h.ToPlanKey,
                BillingCycle = h.BillingCycle.ToKey(),
                Reason = h.Reason.ToKey(),
                ChangedBy = h.ChangedBy?.Name,
                CreatedAt = h.CreatedAt
            }).ToList(),
            Scheduled = ToScheduled(agent, subscription),
            PendingApplyAt = awaiting?.ApplyAt,
            PendingPlanName = awaiting == null
                ? null
                : awaiting.ToPlanName ?? _policy.Catalog.Find(awaiting.ToPlanKey)?.Name ?? awaiting.ToPlanKey
        };
    }

    // Feature 032: downgrade agendado na assinatura; vale na renovacao (plan_renews_at).
    private AgentPlanScheduledInfo? ToScheduled(Agent agent, AgentSubscription? subscription)
    {
        if (subscription?.ScheduledPlanKey is not { } scheduledKey)
            return null;
        var scheduled = _policy.Catalog.Find(scheduledKey);
        return new AgentPlanScheduledInfo
        {
            PlanKey = scheduledKey,
            PlanName = scheduled?.Name ?? scheduledKey,
            BillingCycle = (subscription.ScheduledBillingCycle ?? subscription.BillingCycle).ToKey(),
            EffectiveAt = agent.PlanRenewsAt
        };
    }
}
