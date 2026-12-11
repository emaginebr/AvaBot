using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using AvaBot.Application.Services.Email;
using AvaBot.Application.Services.Plans;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Asaas;
using AvaBot.DTO.Settings;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Application.Services.Payments;

/// <summary>
/// Assinatura recorrente do plano do agente no Asaas (feature 032, T039-T041, research R6/R7/R9):
/// - ativacao da primeira cobranca paga (a anterior e apagada no Asaas e marcada Replaced);
/// - renovacoes (compra Renewal gravada no PAYMENT_CREATED, aplicada na confirmacao, com o downgrade agendado);
/// - atraso, cancelamento, agendamento de downgrade, troca do cartao e volta ao Gratuito.
/// Feature 033 (research R2/R3/R4): cada pagamento confirmado abre um periodo de 30 dias (anual: 12) com os lotes do
/// plano, e a proxima cobranca no Asaas e reposicionada para o ultimo dia do periodo. O atraso nao leva mais ao
/// Gratuito: a conta fica congelada (derivado da data) ate o pagamento ou o cancelamento.
/// Implementa o ISubscriptionPaymentHook (chamado pelo PaymentApplyService e pelo PaymentWebhookService) e o
/// IPlanSubscriptions (AgentPlanService). Nao depende do AgentPlanService nem do PaymentApplyService (sem ciclo no
/// DI): a criacao da assinatura fica no SubscriptionCheckoutService.
/// Do cartao, so a bandeira e o final; os logs registram so ids, situacao e valor.
/// Feature 035 (research R3/R5): o valor da assinatura volta ao cheio depois da primeira cobranca com o credito do
/// upgrade; a renovacao com downgrade paga antes do vencimento fica aguardando apply_at (IScheduledRenewalApplier).
/// </summary>
public class SubscriptionService : ISubscriptionPaymentHook, IPlanSubscriptions, IScheduledRenewalApplier
{
    /// <summary>Renovacoes aguardando aplicadas por rodada da conciliacao.</summary>
    public const int ScheduledRenewalBatchSize = 200;

    public const string SubscriptionReferencePrefix = "agent-subscription:";
    public const string NoSubscriptionMessage = "O agente não tem assinatura para cancelar.";
    public const string NoCardSubscriptionMessage = "A assinatura do agente não é no cartão de crédito.";
    public const string CardRefusedMessage = PaymentRefusedException.DefaultMessage;

    private readonly IAgentRepository<Agent> _agents;
    private readonly IUserRepository<User> _users;
    private readonly IAgentSubscriptionRepository<AgentSubscription> _subscriptions;
    private readonly IAgentPurchaseRepository<AgentPurchase> _purchases;
    private readonly IAgentPlanChangeRepository<AgentPlanChange> _planChanges;
    private readonly ITokenLotService _tokenLots;
    private readonly IAgentPlanPolicy _policy;
    private readonly IAsaasAppService _asaas;
    private readonly IEmailNotificationService _emails;
    private readonly IUnitOfWork _unitOfWork;
    private readonly SavedCardService _savedCards;
    private readonly PaymentsSettings _settings;
    private readonly TimeProvider _time;
    private readonly ILogger<SubscriptionService> _logger;

    public SubscriptionService(
        IAgentRepository<Agent> agents,
        IUserRepository<User> users,
        IAgentSubscriptionRepository<AgentSubscription> subscriptions,
        IAgentPurchaseRepository<AgentPurchase> purchases,
        IAgentPlanChangeRepository<AgentPlanChange> planChanges,
        ITokenLotService tokenLots,
        IAgentPlanPolicy policy,
        IAsaasAppService asaas,
        IEmailNotificationService emails,
        IUnitOfWork unitOfWork,
        SavedCardService savedCards,
        IOptions<PaymentsSettings> settings,
        TimeProvider time,
        ILogger<SubscriptionService> logger)
    {
        _agents = agents;
        _users = users;
        _subscriptions = subscriptions;
        _purchases = purchases;
        _planChanges = planChanges;
        _tokenLots = tokenLots;
        _policy = policy;
        _asaas = asaas;
        _emails = emails;
        _unitOfWork = unitOfWork;
        _savedCards = savedCards;
        _settings = settings.Value;
        _time = time;
        _logger = logger;
    }

    private DateTime UtcNow => _time.GetUtcNow().UtcDateTime;

    private DateOnly TodayBrasilia => DateOnly.FromDateTime(EmailFormatting.ToBrasilia(UtcNow));

    public static string ToAsaasCycle(BillingCycle cycle) => cycle == BillingCycle.Annual ? AsaasCycle.YEARLY : AsaasCycle.MONTHLY;

    public static string ToAsaasBillingType(PaymentMethod method) => method switch
    {
        PaymentMethod.Boleto => AsaasBillingType.BOLETO,
        PaymentMethod.CreditCard => AsaasBillingType.CREDIT_CARD,
        _ => AsaasBillingType.PIX
    };

    public static PaymentMethod? FromAsaasBillingType(string? billingType) => billingType switch
    {
        AsaasBillingType.PIX => PaymentMethod.Pix,
        AsaasBillingType.BOLETO => PaymentMethod.Boleto,
        AsaasBillingType.CREDIT_CARD => PaymentMethod.CreditCard,
        _ => null
    };

    // ---------- Consulta (GET agents/{id}/subscription) ----------

    /// <summary>Assinatura do agente para qualquer membro: a atual (ativa, em atraso ou cancelada no periodo pago) ou a pendente.</summary>
    public async Task<AgentSubscriptionInfo> GetInfoAsync(long agentId, long userId)
    {
        var agent = await _agents.GetByIdAsync(agentId, userId)
            ?? throw new KeyNotFoundException("Agente nao encontrado");
        return await BuildInfoAsync(agent);
    }

    private async Task<AgentSubscriptionInfo> BuildInfoAsync(Agent agent)
    {
        var now = UtcNow;
        var all = await _subscriptions.ListByAgentAsync(agent.AgentId);
        var current = all.FirstOrDefault(s => s.Status is AgentSubscriptionStatus.Active or AgentSubscriptionStatus.Overdue)
            ?? all.FirstOrDefault(s => s.Status == AgentSubscriptionStatus.Canceled && s.EndsAt != null && s.EndsAt > now);
        var pending = all.FirstOrDefault(s => s.Status == AgentSubscriptionStatus.Pending);
        var shown = current ?? pending;
        if (shown == null)
            return new AgentSubscriptionInfo { Status = "none" };

        var info = ToInfo(shown);
        // Feature 033: a assinatura cancelada que ainda espera o fim do periodo nao congela.
        var deciding = current ?? all.FirstOrDefault(s => s.Status == AgentSubscriptionStatus.Canceled && s.EndsAt != null);
        info.Frozen = _policy.IsFrozen(agent, deciding, now);

        // Compra a pagar: a primeira cobranca da assinatura pendente (upgrade em andamento) ou a renovacao em aberto.
        AgentPurchase? pendingPurchase = null;
        if (pending != null)
            pendingPurchase = (await _purchases.ListBySubscriptionAsync(pending.AgentSubscriptionId))
                .FirstOrDefault(p => p.PaymentStatus == PurchasePaymentStatus.Pending);
        if (pendingPurchase == null && current is { Status: AgentSubscriptionStatus.Active or AgentSubscriptionStatus.Overdue })
            pendingPurchase = (await _purchases.ListBySubscriptionAsync(current.AgentSubscriptionId))
                .FirstOrDefault(p => p.PaymentStatus == PurchasePaymentStatus.Pending && p.Type == PurchaseType.Renewal);
        info.PendingPurchaseId = pendingPurchase?.AgentPurchaseId;

        // Feature 035 (research R5): renovacao com downgrade paga, aguardando o fim do periodo.
        var awaiting = (await _purchases.ListAwaitingApplyByAgentAsync(agent.AgentId))?.FirstOrDefault();
        if (awaiting != null)
        {
            info.PendingApplyAt = awaiting.ApplyAt;
            info.PendingPlanName = awaiting.ToPlanName ?? _policy.Catalog.Find(awaiting.ToPlanKey)?.Name ?? awaiting.ToPlanKey;
        }
        return info;
    }

    public AgentSubscriptionInfo ToInfo(AgentSubscription subscription)
    {
        var plan = _policy.Catalog.Find(subscription.PlanKey);
        var scheduled = _policy.Catalog.Find(subscription.ScheduledPlanKey);
        var canceled = subscription.Status == AgentSubscriptionStatus.Canceled;
        return new AgentSubscriptionInfo
        {
            Status = subscription.Status.ToKey(),
            PlanKey = subscription.PlanKey,
            PlanName = plan?.Name ?? subscription.PlanKey,
            BillingCycle = subscription.BillingCycle.ToKey(),
            Value = subscription.Value,
            Method = subscription.PaymentMethod.ToKey(),
            Card = string.IsNullOrWhiteSpace(subscription.CardLast4) && string.IsNullOrWhiteSpace(subscription.CardBrand)
                ? null
                : new CardSummaryInfo { Brand = subscription.CardBrand, Last4 = subscription.CardLast4 },
            NextDueDate = canceled ? null : subscription.NextDueDate,
            EndsAt = subscription.EndsAt,
            ScheduledPlanKey = subscription.ScheduledPlanKey,
            ScheduledPlanName = subscription.ScheduledPlanKey == null ? null : scheduled?.Name ?? subscription.ScheduledPlanKey,
            ScheduledBillingCycle = subscription.ScheduledPlanKey == null
                ? null
                : (subscription.ScheduledBillingCycle ?? subscription.BillingCycle).ToKey(),
            OverdueSince = subscription.Status == AgentSubscriptionStatus.Overdue ? subscription.OverdueSince : null,
            // Preenchido pelo BuildInfoAsync, que conhece o agente (feature 033).
            Frozen = false
        };
    }

    // ---------- IPlanSubscriptions (T041/T042) ----------

    public Task<AgentSubscription?> GetCurrentAsync(long agentId) => _subscriptions.GetActiveByAgentAsync(agentId);

    public async Task<long?> GetPendingPurchaseIdAsync(long agentId)
    {
        var all = await _subscriptions.ListByAgentAsync(agentId);
        var current = all.FirstOrDefault(s => s.Status is AgentSubscriptionStatus.Active or AgentSubscriptionStatus.Overdue);
        if (current != null)
        {
            var renewal = (await _purchases.ListBySubscriptionAsync(current.AgentSubscriptionId))
                .FirstOrDefault(p => p.PaymentStatus == PurchasePaymentStatus.Pending && p.Type == PurchaseType.Renewal);
            if (renewal != null)
                return renewal.AgentPurchaseId;
        }

        var pending = all.FirstOrDefault(s => s.Status == AgentSubscriptionStatus.Pending);
        if (pending == null)
            return null;
        return (await _purchases.ListBySubscriptionAsync(pending.AgentSubscriptionId))
            .FirstOrDefault(p => p.PaymentStatus == PurchasePaymentStatus.Pending)?.AgentPurchaseId;
    }

    public async Task ScheduleChangeAsync(Agent agent, AgentSubscription subscription, PlanDefinition target, BillingCycle cycle)
    {
        var clear = target.Key == subscription.PlanKey && cycle == subscription.BillingCycle;
        if (clear && subscription.ScheduledPlanKey == null)
            return;

        if (!string.IsNullOrWhiteSpace(subscription.GatewaySubscriptionId))
        {
            if (!_asaas.IsConfigured)
                throw new PaymentUnavailableException();
            // So as proximas cobrancas: a ja gerada continua com o valor atual.
            await _asaas.UpdateSubscriptionAsync(subscription.GatewaySubscriptionId, new AsaasSubscriptionUpdateRequest
            {
                Value = AgentPurchaseService.Amount(target, cycle),
                Cycle = ToAsaasCycle(cycle),
                UpdatePendingPayments = false
            });
        }

        subscription.ScheduledPlanKey = clear ? null : target.Key;
        subscription.ScheduledBillingCycle = clear ? null : cycle;
        await _subscriptions.UpdateAsync(subscription);

        _logger.LogInformation(clear
                ? "Agendamento da assinatura {SubscriptionId} do agente {AgentId} desfeito ({Plan}, {Cycle})."
                : "Troca agendada na assinatura {SubscriptionId} do agente {AgentId}: {Plan} ({Cycle}) na renovacao.",
            subscription.AgentSubscriptionId, agent.AgentId, target.Key, cycle.ToKey());
    }

    public async Task CancelAsync(Agent agent, AgentSubscription subscription, long userId)
    {
        if (!string.IsNullOrWhiteSpace(subscription.GatewaySubscriptionId))
        {
            if (!_asaas.IsConfigured)
                throw new PaymentUnavailableException();
            // O Asaas remove as cobrancas pendentes da assinatura.
            await _asaas.DeleteSubscriptionAsync(subscription.GatewaySubscriptionId);
        }

        var now = UtcNow;

        // Feature 033 (research R4): com a conta congelada, a cobertura ja acabou e o agente vai na hora para o Gratuito.
        if (_policy.IsFrozen(agent, subscription, now))
        {
            var fromName = _policy.Get(agent).Name;
            await _unitOfWork.ExecuteInTransactionAsync(async () =>
            {
                // Processada: sem ends_at, a rotina de fim de assinatura nao a pega de novo.
                MarkCanceled(subscription, now, null);
                await _subscriptions.UpdateAsync(subscription);
                await CancelPendingPurchasesAsync(subscription.AgentSubscriptionId, now);
                await MoveToFreeAsync(agent, now);
            });

            _logger.LogInformation("Assinatura {SubscriptionId} do agente {AgentId} (congelado) cancelada pelo usuario {UserId}; agente no Gratuito.",
                subscription.AgentSubscriptionId, agent.AgentId, userId);
            await NotifyExpiredAsync(agent, fromName, PlanExpiredReason.SubscriptionCanceled);
            return;
        }

        var endsAt = agent.PlanRenewsAt > now ? agent.PlanRenewsAt : now;
        await _unitOfWork.ExecuteInTransactionAsync(async () =>
        {
            MarkCanceled(subscription, now, endsAt);
            await _subscriptions.UpdateAsync(subscription);
            await CancelPendingPurchasesAsync(subscription.AgentSubscriptionId, now);
        });

        _logger.LogInformation("Assinatura {SubscriptionId} do agente {AgentId} cancelada pelo usuario {UserId}; plano ate {EndsAt:o}.",
            subscription.AgentSubscriptionId, agent.AgentId, userId, endsAt);

        await NotifyCanceledAsync(agent, subscription, userId, endsAt, now);
    }

    /// <summary>
    /// DELETE agents/{id}/subscription (so o dono): cancela a assinatura atual (o plano continua ate endsAt) ou, sem
    /// ela, a pendente (upgrade em andamento). Devolve a assinatura.
    /// </summary>
    public async Task<AgentSubscriptionInfo> CancelForOwnerAsync(long agentId, long userId)
    {
        var agent = await LoadOwnedAsync(agentId, userId);

        var current = await _subscriptions.GetActiveByAgentAsync(agent.AgentId);
        if (current != null)
        {
            await CancelAsync(agent, current, userId);
            return await BuildInfoAsync(agent);
        }

        var pending = await _subscriptions.GetPendingByAgentAsync(agent.AgentId);
        if (pending == null)
            throw new InvalidOperationException(NoSubscriptionMessage);

        if (!string.IsNullOrWhiteSpace(pending.GatewaySubscriptionId))
        {
            if (!_asaas.IsConfigured)
                throw new PaymentUnavailableException();
            await _asaas.DeleteSubscriptionAsync(pending.GatewaySubscriptionId);
        }

        var now = UtcNow;
        await _unitOfWork.ExecuteInTransactionAsync(async () =>
        {
            pending.Status = AgentSubscriptionStatus.Failed;
            pending.CanceledAt = now;
            await _subscriptions.UpdateAsync(pending);
            await CancelPendingPurchasesAsync(pending.AgentSubscriptionId, now);
        });
        _logger.LogInformation("Assinatura pendente {SubscriptionId} do agente {AgentId} cancelada pelo usuario {UserId}.",
            pending.AgentSubscriptionId, agent.AgentId, userId);

        return await BuildInfoAsync(agent);
    }

    /// <summary>
    /// PUT agents/{id}/subscription/card (so o dono): troca o cartao das proximas cobrancas. Grava so a bandeira e o
    /// final. Sem assinatura no cartao: ArgumentException (400). Recusado: PaymentRefusedException (402).
    /// </summary>
    public Task<CardSummaryInfo> UpdateCardAsync(long agentId, long userId, CreditCardInfo? card, CreditCardHolderInfo? holder,
        string? remoteIp, CancellationToken cancellationToken = default) =>
        UpdateCardAsync(agentId, userId, new SubscriptionCardUpdateInfo { CreditCard = card, CreditCardHolder = holder }, remoteIp,
            cancellationToken);

    /// <summary>
    /// Troca o cartao das proximas cobrancas (PUT subscriptions/{id}/creditCard). Feature 034: com useSavedCard, usa o
    /// token do cartao salvo (SavedCardUnavailableException sem ele); com saveCard, tokeniza o cartao novo e o salva
    /// quando a troca da certo (CardSummaryInfo.cardSaved). Research R10: o token vale so com o cliente do Asaas que o
    /// gerou, entao a referencia e o cliente da assinatura (lido no Asaas), nao o cliente atual do usuario:
    /// - useSavedCard com o cartao salvo de outro cliente: 400 saved_card_unavailable ("outro cadastro de pagador"),
    ///   sem apagar o cartao;
    /// - saveCard: tokeniza com o cliente da assinatura e so grava o cartao se ele for o cliente atual do usuario.
    /// </summary>
    public async Task<CardSummaryInfo> UpdateCardAsync(long agentId, long userId, SubscriptionCardUpdateInfo info, string? remoteIp,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(info);
        var agent = await LoadOwnedAsync(agentId, userId);
        if (!_asaas.IsConfigured)
            throw new PaymentUnavailableException();

        var subscription = await _subscriptions.GetActiveByAgentAsync(agent.AgentId);
        if (subscription == null || subscription.PaymentMethod != PaymentMethod.CreditCard
            || string.IsNullOrWhiteSpace(subscription.GatewaySubscriptionId))
            throw new ArgumentException(NoCardSubscriptionMessage);
        SavedCardService.EnsureValidCardInput(PaymentMethod.CreditCard, info.CreditCard, info.CreditCardHolder, info.SaveCard, info.UseSavedCard);
        if (string.IsNullOrWhiteSpace(remoteIp))
            throw new ArgumentException(TokenCheckoutService.RemoteIpMessage);

        var user = await _users.GetByIdAsync(userId)
            ?? throw new UnauthorizedAccessException("Usuario nao encontrado");
        var subscriptionCustomerId = await GetSubscriptionCustomerAsync(subscription, cancellationToken);
        var charge = await _savedCards.PrepareForSubscriptionAsync(user, subscriptionCustomerId, info.CreditCard, info.CreditCardHolder,
            info.SaveCard, info.UseSavedCard, remoteIp, cancellationToken);

        var request = new AsaasSubscriptionCreditCardRequest { RemoteIp = remoteIp };
        charge.ApplyTo(request);

        AsaasSubscriptionInfo updated;
        try
        {
            updated = await _asaas.UpdateSubscriptionCreditCardAsync(subscription.GatewaySubscriptionId, request, cancellationToken);
        }
        catch (AsaasException ex) when (ex.IsCardRefused)
        {
            charge.Clear();
            _logger.LogInformation("Cartao recusado na troca do cartao da assinatura {SubscriptionId} (cartao salvo: {SavedCard}).",
                subscription.AgentSubscriptionId, charge.UsesSavedCard);
            // Feature 034 (FR-008): na recusa do cartao salvo, ele continua salvo.
            throw charge.UsesSavedCard
                ? new PaymentRefusedException(null, SavedCardService.SavedCardRefusedMessage)
                : new PaymentRefusedException(null);
        }
        catch (AsaasException ex) when (ex.IsBadRequest)
        {
            charge.Clear();
            _logger.LogWarning("Troca do cartao da assinatura {SubscriptionId} recusada: codigos {Codes}.",
                subscription.AgentSubscriptionId, string.Join(",", ex.ErrorCodes));
            throw new ArgumentException(TokenCheckoutService.CardDataMessage);
        }
        catch
        {
            charge.Clear();
            throw;
        }
        finally
        {
            // O cartao e o token so vivem nesta requisicao.
            request.CreditCard = null;
            request.CreditCardHolderInfo = null;
            request.CreditCardToken = null;
            charge.ClearOpenCard();
        }

        subscription.CardBrand = PaymentApplyService.Truncate(updated.CreditCard?.CreditCardBrand, 20)
            ?? PaymentApplyService.Truncate(charge.Brand, 20);
        subscription.CardLast4 = PaymentApplyService.Last4(updated.CreditCard?.CreditCardNumber) ?? charge.KnownLast4;
        await _subscriptions.UpdateAsync(subscription);

        // Feature 034: o cartao novo e salvo quando a troca da certo (e o token e do cliente atual do usuario, R10).
        await _savedCards.CommitAsync(userId, charge, accepted: true, savedAt: UtcNow);

        _logger.LogInformation("Cartao da assinatura {SubscriptionId} do agente {AgentId} trocado (cartao salvo: {SavedCard}).",
            subscription.AgentSubscriptionId, agent.AgentId, charge.UsesSavedCard);
        return new CardSummaryInfo
        {
            Brand = subscription.CardBrand,
            Last4 = subscription.CardLast4,
            CardSaved = charge.CardSaved,
            CardSavedMessage = charge.CardSavedMessage
        };
    }

    // ---------- ISubscriptionPaymentHook (T039/T040) ----------

    public async Task OnPlanPurchasePaidAsync(AgentPurchase purchase, Agent agent, AsaasPaymentInfo payment, DateTime now)
    {
        var subscription = await _subscriptions.GetByIdAsync(purchase.AgentSubscriptionId!.Value)
            ?? throw new InvalidOperationException("Assinatura da compra nao encontrada.");
        if (subscription.Status is AgentSubscriptionStatus.Active or AgentSubscriptionStatus.Overdue)
            return;

        // A anterior (upgrade ou troca de ciclo) e apagada no Asaas e marcada Replaced antes de a nova ficar Active
        // (indice unico de assinatura ativa). O DELETE e idempotente: uma falha desfaz tudo e a conciliacao tenta de novo.
        var previous = await _subscriptions.GetActiveByAgentAsync(agent.AgentId);
        if (previous != null && previous.AgentSubscriptionId != subscription.AgentSubscriptionId)
        {
            if (!string.IsNullOrWhiteSpace(previous.GatewaySubscriptionId))
                await _asaas.DeleteSubscriptionAsync(previous.GatewaySubscriptionId);
            previous.Status = AgentSubscriptionStatus.Replaced;
            previous.ScheduledPlanKey = null;
            previous.ScheduledBillingCycle = null;
            previous.CanceledAt = now;
            await _subscriptions.UpdateAsync(previous);
            await CancelPendingPurchasesAsync(previous.AgentSubscriptionId, now);
        }

        // Feature 035: a renovacao ja paga que aguardava apply_at foi abatida (integral) no credito deste upgrade.
        await CloseDeferredRenewalsForUpgradeAsync(purchase, agent, now);

        // Uma assinatura cancelada ainda no periodo pago deixa de levar o agente ao Gratuito.
        foreach (var ending in (await _subscriptions.ListByAgentAsync(agent.AgentId))
                     .Where(s => s.Status == AgentSubscriptionStatus.Canceled && s.EndsAt != null))
        {
            ending.EndsAt = null;
            await _subscriptions.UpdateAsync(ending);
        }

        subscription.Status = AgentSubscriptionStatus.Active;
        // Feature 033 (research R3): a proxima cobranca vence no ultimo dia do periodo aberto pelo
        // ApplyPaidChangeAsync; o Asaas e ajustado depois do commit (AfterSubscriptionPurchasePaidAsync).
        subscription.NextDueDate = PlanPeriod.NextDueDate(agent.PlanRenewsAt);
        subscription.OverdueSince = null;
        subscription.OverdueNotices = 0;
        subscription.CanceledAt = null;
        subscription.EndsAt = null;
        if (payment.CreditCard != null && string.IsNullOrWhiteSpace(subscription.CardLast4))
        {
            subscription.CardBrand = PaymentApplyService.Truncate(payment.CreditCard.CreditCardBrand, 20);
            subscription.CardLast4 = PaymentApplyService.Last4(payment.CreditCard.CreditCardNumber);
        }
        await _subscriptions.UpdateAsync(subscription);

        _logger.LogInformation("Assinatura {SubscriptionId} do agente {AgentId} ativa ({Plan}, {Cycle}); anterior {Previous} substituida.",
            subscription.AgentSubscriptionId, agent.AgentId, subscription.PlanKey, subscription.BillingCycle.ToKey(), previous?.AgentSubscriptionId);
    }

    public async Task<bool> OnRenewalPaidAsync(AgentPurchase purchase, Agent agent, AsaasPaymentInfo payment, DateTime now)
    {
        var subscription = (purchase.AgentSubscriptionId is { } id ? await _subscriptions.GetByIdAsync(id) : null)
            ?? throw new InvalidOperationException("Assinatura da renovacao nao encontrada.");

        var target = _policy.Catalog.Find(purchase.ToPlanKey) ?? _policy.Catalog.Find(subscription.PlanKey) ?? _policy.Get(agent);
        var cycle = purchase.BillingCycle ?? subscription.BillingCycle;
        var current = _policy.Get(agent);

        // Feature 035 (research R5): downgrade (ou anual para mensal) pago antes do vencimento nao tira os beneficios do
        // periodo ja pago. A compra fica paga, sem applied_at, e e aplicada em plan_renews_at (conciliacao ou freeze).
        if (IsDowngradeRenewal(agent, current, target, cycle) && now < agent.PlanRenewsAt)
        {
            var applyAt = agent.PlanRenewsAt;
            await _purchases.DeferApplyAsync(purchase.AgentPurchaseId, applyAt);
            purchase.ApplyAt = applyAt;
            purchase.AppliedAt = null;
            UpdateCardFromPayment(subscription, payment);
            await _subscriptions.UpdateAsync(subscription);

            _logger.LogInformation("Renovacao {PurchaseId} da assinatura {SubscriptionId} (agente {AgentId}) paga antes do vencimento: {Plan} ({Cycle}) vale em {ApplyAt:o}.",
                purchase.AgentPurchaseId, subscription.AgentSubscriptionId, agent.AgentId, target.Key, cycle.ToKey(), applyAt);
            return false;
        }

        // Feature 033 (research R2): periodo de 30 dias (anual: 12) a partir da confirmacao, ou colado no atual se o
        // pagamento veio antes do vencimento. A troca agendada (downgrade, anual para mensal) nao substitui o periodo.
        var isReplacement = target.Order > current.Order || (cycle == BillingCycle.Annual && agent.BillingCycle != BillingCycle.Annual);
        var period = _tokenLots.ComputePeriod(agent, cycle, isReplacement, now);

        await ApplyRenewalCoreAsync(purchase, agent, subscription, target, cycle, period, isReplacement, now);
        UpdateCardFromPayment(subscription, payment);
        await _subscriptions.UpdateAsync(subscription);

        _logger.LogInformation("Renovacao {PurchaseId} da assinatura {SubscriptionId} aplicada ao agente {AgentId}: {Plan} ({Cycle}) ate {RenewsAt:o}.",
            purchase.AgentPurchaseId, subscription.AgentSubscriptionId, agent.AgentId, target.Key, cycle.ToKey(), agent.PlanRenewsAt);
        return true;
    }

    /// <summary>
    /// Feature 035 (research R2): na confirmacao de um upgrade, fecha sem aplicar (applied_at = agora, sem lotes e sem
    /// trocar o plano) as renovacoes pagas que aguardavam apply_at: o valor integral delas entrou no credito do upgrade.
    /// Uma renovacao paga depois da criacao da compra do upgrade nao entrou na cotacao e e registrada como nao abatida.
    /// Dentro da transacao do chamador.
    /// </summary>
    private async Task CloseDeferredRenewalsForUpgradeAsync(AgentPurchase upgrade, Agent agent, DateTime now)
    {
        var awaiting = await _purchases.ListAwaitingApplyByAgentAsync(agent.AgentId) ?? new List<AgentPurchase>();
        foreach (var deferred in awaiting.Where(p => p.AgentPurchaseId != upgrade.AgentPurchaseId))
        {
            if (!await _purchases.TryMarkAppliedAsync(deferred.AgentPurchaseId, now))
                continue;
            deferred.AppliedAt = now;
            await _purchases.UpdateAsync(deferred);

            if (deferred.PaidAt is { } paidAt && paidAt > upgrade.CreatedAt)
                _logger.LogWarning("Renovacao aguardando {PurchaseId} ({Amount}) do agente {AgentId} fechada no upgrade da compra {UpgradeId} sem ter sido abatida (paga depois da cotacao).",
                    deferred.AgentPurchaseId, deferred.Amount, agent.AgentId, upgrade.AgentPurchaseId);
            else
                _logger.LogInformation("Renovacao aguardando {PurchaseId} ({Amount}) do agente {AgentId} fechada sem aplicar: abatida no upgrade da compra {UpgradeId}.",
                    deferred.AgentPurchaseId, deferred.Amount, agent.AgentId, upgrade.AgentPurchaseId);
        }
    }

    /// <summary>
    /// Feature 035 (research R5): a renovacao troca para um plano de ordem menor ou do anual para o mensal (o downgrade
    /// agendado). So vale para um agente num plano pago.
    /// </summary>
    public static bool IsDowngradeRenewal(Agent agent, PlanDefinition current, PlanDefinition target, BillingCycle cycle) =>
        AgentPlanPolicy.IsPaidPlan(agent.PlanKey)
        && (target.Order < current.Order
            || (target.Order == current.Order && cycle == BillingCycle.Monthly && agent.BillingCycle == BillingCycle.Annual));

    // Plano, datas, lotes e assinatura de uma renovacao aplicada (na confirmacao ou em apply_at). Dentro da transacao
    // do chamador; a assinatura e gravada por ele.
    private async Task ApplyRenewalCoreAsync(AgentPurchase purchase, Agent agent, AgentSubscription subscription, PlanDefinition target,
        BillingCycle cycle, PlanPeriodResult period, bool replaceLots, DateTime now)
    {
        await PlanChangeApplier.ApplyAsync(_agents, _planChanges, agent, target, cycle, period.StartUtc, purchase.UserId, now,
            alwaysRecordHistory: false, renewsAt: period.EndUtc);
        if (replaceLots)
            await _tokenLots.ReplacePlanLotsAsync(agent.AgentId, now);
        await _tokenLots.CreatePlanLotsAsync(agent, purchase, target, period, now);

        subscription.PlanKey = target.Key;
        subscription.BillingCycle = cycle;
        if (purchase.Amount is { } amount && amount > 0)
            subscription.Value = amount;
        if (subscription.ScheduledPlanKey == target.Key && (subscription.ScheduledBillingCycle ?? cycle) == cycle)
        {
            subscription.ScheduledPlanKey = null;
            subscription.ScheduledBillingCycle = null;
        }
        subscription.Status = AgentSubscriptionStatus.Active;
        subscription.OverdueSince = null;
        subscription.OverdueNotices = 0;
        // Research R3: proxima cobranca no ultimo dia do periodo; o Asaas e ajustado depois do commit.
        subscription.NextDueDate = period.DueDate;
    }

    private static void UpdateCardFromPayment(AgentSubscription subscription, AsaasPaymentInfo payment)
    {
        if (payment.CreditCard == null)
            return;
        var last4 = PaymentApplyService.Last4(payment.CreditCard.CreditCardNumber);
        if (last4 == null)
            return;
        subscription.CardBrand = PaymentApplyService.Truncate(payment.CreditCard.CreditCardBrand, 20);
        subscription.CardLast4 = last4;
    }

    // ---------- Feature 035: renovacao paga aguardando o fim do periodo (research R5) ----------

    public async Task<int> ApplyDueScheduledRenewalsAsync(DateTime nowUtc, CancellationToken cancellationToken = default)
    {
        var due = await _purchases.ListDueScheduledAsync(nowUtc, ScheduledRenewalBatchSize);
        var applied = 0;
        foreach (var purchase in due)
        {
            if (cancellationToken.IsCancellationRequested)
                break;
            try
            {
                if (await ApplyScheduledRenewalAsync(purchase, purchase.Agent, nowUtc))
                    applied++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // O escopo pode ter ficado com alteracoes da transacao desfeita: a proxima rodada continua.
                _logger.LogWarning("Renovacao aguardando {PurchaseId} (agente {AgentId}) nao aplicada: {Error}.",
                    purchase.AgentPurchaseId, purchase.AgentId, ex.GetType().Name);
                break;
            }
        }

        if (applied > 0)
            _logger.LogInformation("{Applied} de {Total} renovacoes aguardando o vencimento aplicadas.", applied, due.Count);
        return applied;
    }

    public async Task<bool> ApplyDueForAgentAsync(Agent agent, DateTime nowUtc)
    {
        try
        {
            var due = (await _purchases.ListAwaitingApplyByAgentAsync(agent.AgentId))
                .Where(p => p.ApplyAt <= nowUtc)
                .ToList();
            var any = false;
            foreach (var purchase in due)
            {
                var target = purchase.Agent ?? agent;
                if (!await ApplyScheduledRenewalAsync(purchase, target, nowUtc))
                    continue;
                any = true;
                if (!ReferenceEquals(target, agent))
                {
                    agent.PlanKey = target.PlanKey;
                    agent.BillingCycle = target.BillingCycle;
                    agent.PlanStartedAt = target.PlanStartedAt;
                    agent.PlanRenewsAt = target.PlanRenewsAt;
                }
            }
            return any;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Nunca derruba o canal: a conciliacao tenta de novo.
            _logger.LogWarning("Renovacao aguardando do agente {AgentId} nao aplicada: {Error}.", agent.AgentId, ex.GetType().Name);
            return false;
        }
    }

    /// <summary>
    /// Aplica uma renovacao paga aguardando apply_at (research R5): plano e recursos (PlanChangeApplier), encerra o lote
    /// do plano anterior, cria os lotes do periodo novo a partir de apply_at e volta a assinatura ao normal. A compra e
    /// reivindicada pelo UPDATE atomico de applied_at (idempotente com outra rodada ou requisicao). Se a assinatura
    /// foi cancelada depois do pagamento, so fecha a compra (o upgrade antes do vencimento ja a fecha na confirmacao,
    /// com o valor abatido no credito).
    /// </summary>
    private async Task<bool> ApplyScheduledRenewalAsync(AgentPurchase purchase, Agent? agent, DateTime now)
    {
        if (!purchase.IsAwaitingApply || purchase.ApplyAt is not { } applyAt || applyAt > now)
            return false;
        agent ??= await _agents.GetByIdAsync(purchase.AgentId);
        if (agent == null)
            return false;
        var subscription = purchase.AgentSubscriptionId is { } id ? await _subscriptions.GetByIdAsync(id) : null;

        var claimed = false;
        var applied = false;
        await _unitOfWork.ExecuteInTransactionAsync(async () =>
        {
            claimed = await _purchases.TryMarkAppliedAsync(purchase.AgentPurchaseId, now);
            if (!claimed)
                return;
            purchase.AppliedAt = now;

            if (subscription is not { Status: AgentSubscriptionStatus.Active or AgentSubscriptionStatus.Overdue }
                || agent.PlanRenewsAt > applyAt)
            {
                await _purchases.UpdateAsync(purchase);
                return;
            }

            var target = _policy.Catalog.Find(purchase.ToPlanKey) ?? _policy.Catalog.Find(subscription.PlanKey) ?? _policy.Get(agent);
            var cycle = purchase.BillingCycle ?? subscription.BillingCycle;
            // Periodo colado no anterior: comeca em apply_at (o mesmo de uma renovacao em dia).
            var period = PlanPeriod.Compute(applyAt.AddTicks(-1), applyAt, cycle, isReplacement: false, _settings);
            await ApplyRenewalCoreAsync(purchase, agent, subscription, target, cycle, period, replaceLots: true, now);
            await _subscriptions.UpdateAsync(subscription);
            await _purchases.UpdateAsync(purchase);
            applied = true;
        });

        if (!claimed)
            return false;
        if (!applied)
        {
            _logger.LogWarning("Renovacao aguardando {PurchaseId} do agente {AgentId} fechada sem aplicar: assinatura {SubscriptionId} nao esta mais em vigor.",
                purchase.AgentPurchaseId, purchase.AgentId, purchase.AgentSubscriptionId);
            return false;
        }

        _logger.LogInformation("Renovacao aguardando {PurchaseId} aplicada ao agente {AgentId} em {ApplyAt:o}: {Plan} ({Cycle}) ate {RenewsAt:o}.",
            purchase.AgentPurchaseId, agent.AgentId, applyAt, agent.PlanKey, agent.BillingCycle.ToKey(), agent.PlanRenewsAt);
        await AfterSubscriptionPurchasePaidAsync(purchase, agent, now);
        return true;
    }

    public async Task AfterSubscriptionPurchasePaidAsync(AgentPurchase purchase, Agent agent, DateTime now)
    {
        // Feature 035 (research R5): renovacao paga aguardando o vencimento; o Asaas e o email ficam para a aplicacao.
        if (purchase.IsAwaitingApply)
            return;

        // Feature 033 (research R3): depois do commit, a proxima cobranca vai para o ultimo dia do periodo.
        // Feature 035 (research R3): a primeira cobranca com o credito do upgrade foi menor; as proximas voltam ao
        // valor cheio (subscription.Value) na mesma atualizacao.
        if (purchase.AgentSubscriptionId is { } subscriptionId)
        {
            var subscription = await _subscriptions.GetByIdAsync(subscriptionId);
            if (subscription is { Status: AgentSubscriptionStatus.Active })
                await TryRepositionNextDueDateAsync(subscription, FullValueAfter(purchase, subscription));
        }

        // A primeira cobranca ja levou o email de troca de plano (PaymentApplyService); a renovacao manda o dela.
        if (purchase.Type != PurchaseType.Renewal)
            return;

        try
        {
            var owner = await LoadOwnerAsync(agent);
            if (owner == null)
                return;
            var from = _policy.Catalog.Find(purchase.FromPlanKey) ?? _policy.Get(agent);
            var to = _policy.Catalog.Find(purchase.ToPlanKey) ?? from;
            var note = PaymentNotes.Confirmed(purchase.PaymentMethod, purchase.CardBrand, purchase.CardLast4, purchase.PaidAt ?? now);
            _emails.EnqueuePlanChanged(owner, agent, purchase, from, to,
                AgentPlanService.GainedFeatures(from, to), AgentPlanService.RemovedFeatures(from, to), owner.Name, note);
        }
        catch (Exception ex)
        {
            _logger.LogError("Erro ao preparar o email da renovacao {PurchaseId}: {Error}", purchase.AgentPurchaseId, ex.GetType().Name);
        }
    }

    public async Task<AgentPurchase?> ResolveSubscriptionPurchaseAsync(string eventName, AsaasPaymentInfo payment,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(payment.Id))
            return null;

        // Nunca so o corpo do aviso: a cobranca e relida no Asaas.
        var remote = await _asaas.GetPaymentAsync(payment.Id, cancellationToken);
        if (remote == null || remote.Deleted || AsaasPaymentStatus.IsReversed(remote.Status))
            return null;

        var existing = await _purchases.GetByGatewayPaymentIdAsync(remote.Id);
        if (existing != null)
            return existing;

        var subscription = await FindSubscriptionAsync(remote.Subscription ?? payment.Subscription, remote.ExternalReference);
        if (subscription == null)
            return null;

        var purchases = await _purchases.ListBySubscriptionAsync(subscription.AgentSubscriptionId);

        // Primeira cobranca de uma assinatura pendente: a compra foi gravada antes de a cobranca existir.
        if (subscription.Status is AgentSubscriptionStatus.Pending or AgentSubscriptionStatus.Failed)
        {
            var first = purchases.FirstOrDefault(p => p.Type != PurchaseType.Renewal && string.IsNullOrWhiteSpace(p.GatewayPaymentId));
            if (first == null)
                return null;
            first.GatewayPaymentId = remote.Id;
            first.DueDate ??= PaymentApplyService.ParseDate(remote.DueDate);
            await _purchases.UpdateAsync(first);
            _logger.LogInformation("Cobranca {PaymentId} associada a primeira compra {PurchaseId} da assinatura {SubscriptionId}.",
                remote.Id, first.AgentPurchaseId, subscription.AgentSubscriptionId);
            return first;
        }

        if (subscription.Status is not (AgentSubscriptionStatus.Active or AgentSubscriptionStatus.Overdue))
            return null;

        // Renovacao (T040): compra Renewal "Aguardando pagamento".
        var agent = subscription.Agent ?? await _agents.GetByIdAsync(subscription.AgentId);
        if (agent == null)
            return null;

        var (target, cycle, amount) = RenewalTarget(subscription, remote.Value);
        var from = _policy.Catalog.Find(subscription.PlanKey);
        var method = FromAsaasBillingType(remote.BillingType) ?? subscription.PaymentMethod;
        var now = UtcNow;
        var purchase = await _purchases.AddAsync(new AgentPurchase
        {
            AgentId = subscription.AgentId,
            Type = PurchaseType.Renewal,
            FromPlanKey = subscription.PlanKey,
            FromPlanName = from?.Name ?? subscription.PlanKey,
            ToPlanKey = target?.Key ?? subscription.PlanKey,
            ToPlanName = target?.Name ?? subscription.PlanKey,
            BillingCycle = cycle,
            Amount = amount,
            Currency = PurchaseEnumNames.DefaultCurrency,
            PaymentStatus = PurchasePaymentStatus.Pending,
            PaymentMethod = method,
            GatewayPaymentId = remote.Id,
            AgentSubscriptionId = subscription.AgentSubscriptionId,
            DueDate = PaymentApplyService.ParseDate(remote.DueDate),
            UserId = agent.OwnerUserId,
            CreatedAt = now,
            StatusCheckedAt = now
        });
        purchase.Agent ??= agent;

        _logger.LogInformation("Renovacao {PurchaseId} ({Method}, {Value}) gravada para a assinatura {SubscriptionId} do agente {AgentId}, cobranca {PaymentId}.",
            purchase.AgentPurchaseId, method.ToKey(), amount, subscription.AgentSubscriptionId, agent.AgentId, remote.Id);

        // PIX e boleto: o dono paga pelo painel (o Asaas nao avisa o pagador).
        if (method != PaymentMethod.CreditCard && !AsaasPaymentStatus.IsPaid(remote.Status))
        {
            try
            {
                var owner = await LoadOwnerAsync(agent);
                if (owner != null)
                    _emails.EnqueuePaymentPending(owner, agent, purchase);
            }
            catch (Exception ex)
            {
                _logger.LogError("Erro ao preparar o email da renovacao pendente {PurchaseId}: {Error}", purchase.AgentPurchaseId, ex.GetType().Name);
            }
        }

        return purchase;
    }

    public async Task OnPurchaseClosedAsync(AgentPurchase purchase, PurchasePaymentStatus status, DateTime now)
    {
        // Primeira cobranca recusada, expirada ou cancelada: a assinatura pendente falha e e apagada no Asaas.
        if (purchase.AgentSubscriptionId is not { } id || purchase.Type == PurchaseType.Renewal)
            return;
        var subscription = await _subscriptions.GetByIdAsync(id);
        if (subscription is not { Status: AgentSubscriptionStatus.Pending })
            return;

        subscription.Status = AgentSubscriptionStatus.Failed;
        await _subscriptions.UpdateAsync(subscription);
        _logger.LogInformation("Assinatura pendente {SubscriptionId} falhou: compra {PurchaseId} {Status}.",
            subscription.AgentSubscriptionId, purchase.AgentPurchaseId, status.ToKey());

        await TryDeleteRemoteAsync(subscription);
    }

    public async Task<bool> OnRenewalOverdueAsync(AgentPurchase purchase, AsaasPaymentInfo payment, DateTime now)
    {
        var subscription = purchase.AgentSubscriptionId is { } id ? await _subscriptions.GetByIdAsync(id) : null;
        if (subscription == null)
            return false;
        if (subscription.Status == AgentSubscriptionStatus.Overdue)
            return true;
        if (subscription.Status != AgentSubscriptionStatus.Active)
            return false;

        var agent = purchase.Agent ?? await _agents.GetByIdAsync(subscription.AgentId);
        subscription.Status = AgentSubscriptionStatus.Overdue;
        subscription.OverdueSince = PaymentApplyService.ParseDate(payment.DueDate) ?? purchase.DueDate ?? TodayBrasilia;
        // Feature 033 (research R4): o aviso "agente congelado" so sai com a conta congelada (periodo vencido); antes
        // disso, a rotina diaria manda o aviso quando congelar.
        var frozen = agent != null && _policy.IsFrozen(agent, subscription, now);
        subscription.OverdueNotices = frozen ? 1 : 0;
        await _subscriptions.UpdateAsync(subscription);

        _logger.LogWarning("Assinatura {SubscriptionId} do agente {AgentId} em atraso desde {OverdueSince} (compra {PurchaseId}); congelado: {Frozen}.",
            subscription.AgentSubscriptionId, subscription.AgentId, subscription.OverdueSince, purchase.AgentPurchaseId, frozen);

        if (agent != null && frozen)
            await NotifyOverdueAsync(agent, subscription, purchase.Amount ?? subscription.Value);
        return true;
    }

    public async Task OnPlanRefundedAsync(AgentPurchase purchase, Agent agent, DateTime now)
    {
        var subscription = purchase.AgentSubscriptionId is { } id ? await _subscriptions.GetByIdAsync(id) : null;
        if (subscription is not { Status: AgentSubscriptionStatus.Active or AgentSubscriptionStatus.Overdue })
            subscription = await _subscriptions.GetActiveByAgentAsync(agent.AgentId);
        if (subscription == null)
        {
            _logger.LogWarning("Estorno da compra de plano {PurchaseId} (agente {AgentId}) sem assinatura ativa.", purchase.AgentPurchaseId, agent.AgentId);
            return;
        }

        // R7: a assinatura e cancelada e o agente vai para o Gratuito em plan_renews_at (rotina diaria).
        if (!string.IsNullOrWhiteSpace(subscription.GatewaySubscriptionId))
            await _asaas.DeleteSubscriptionAsync(subscription.GatewaySubscriptionId);
        MarkCanceled(subscription, now, agent.PlanRenewsAt > now ? agent.PlanRenewsAt : now);
        await _subscriptions.UpdateAsync(subscription);
        await CancelPendingPurchasesAsync(subscription.AgentSubscriptionId, now);

        _logger.LogWarning("Assinatura {SubscriptionId} do agente {AgentId} cancelada pelo estorno da compra {PurchaseId}.",
            subscription.AgentSubscriptionId, agent.AgentId, purchase.AgentPurchaseId);
    }

    // ---------- Rotina diaria (T044) ----------

    /// <summary>
    /// Assinatura em atraso (feature 033, research R4): o agente fica congelado (derivado da data) e nao volta mais ao
    /// Gratuito. Aqui so os avisos por email: "agente congelado" quando congela (se o aviso do OVERDUE nao saiu) e o
    /// lembrete depois de OverdueSecondNoticeDays dias congelado. Devolve true se avisou.
    /// </summary>
    public async Task<bool> ProcessOverdueAsync(AgentSubscription subscription)
    {
        if (subscription.Status != AgentSubscriptionStatus.Overdue)
            return false;

        var agent = subscription.Agent ?? await _agents.GetByIdAsync(subscription.AgentId);
        if (agent == null || !_policy.IsFrozen(agent, subscription, UtcNow))
            return false;

        // Dias congelado, contados do dia em que o periodo venceu (00:00 de Brasilia de plan_renews_at).
        var frozenSince = PlanPeriod.BrasiliaDate(agent.PlanRenewsAt);
        var daysFrozen = TodayBrasilia.DayNumber - frozenSince.DayNumber;
        var expected = daysFrozen >= Math.Max(1, _settings.OverdueSecondNoticeDays) ? 2 : 1;
        if (subscription.OverdueNotices >= expected)
            return false;

        subscription.OverdueNotices = expected;
        await _subscriptions.UpdateAsync(subscription);
        var pending = (await _purchases.ListBySubscriptionAsync(subscription.AgentSubscriptionId))
            .FirstOrDefault(p => p.PaymentStatus == PurchasePaymentStatus.Pending && p.Type == PurchaseType.Renewal);
        await NotifyOverdueAsync(agent, subscription, pending?.Amount ?? subscription.Value);
        return true;
    }

    /// <summary>Assinatura cancelada com o periodo pago encerrado: Gratuito e email plan-expired.</summary>
    public async Task<bool> ProcessCanceledEndingAsync(AgentSubscription subscription)
    {
        if (subscription.Status != AgentSubscriptionStatus.Canceled || subscription.EndsAt is not { } endsAt || endsAt > UtcNow)
            return false;

        var agent = subscription.Agent ?? await _agents.GetByIdAsync(subscription.AgentId);
        if (agent == null)
            return false;

        // Outra assinatura em vigor (nova assinatura depois do cancelamento): so encerra esta.
        var current = await _subscriptions.GetActiveByAgentAsync(agent.AgentId);
        var now = UtcNow;
        var fromName = _policy.Get(agent).Name;
        var moveToFree = current == null && agent.PlanKey != PlanKeys.Free;

        await _unitOfWork.ExecuteInTransactionAsync(async () =>
        {
            subscription.EndsAt = null;
            await _subscriptions.UpdateAsync(subscription);
            if (moveToFree)
                await MoveToFreeAsync(agent, now);
        });

        if (moveToFree)
        {
            _logger.LogInformation("Fim da assinatura cancelada {SubscriptionId}: agente {AgentId} no Gratuito.", subscription.AgentSubscriptionId, agent.AgentId);
            await NotifyExpiredAsync(agent, fromName, PlanExpiredReason.SubscriptionCanceled);
        }
        return moveToFree;
    }

    /// <summary>
    /// Agente em plano pago sem assinatura (research R9): email subscription-required com SubscriptionInviteDays de
    /// antecedencia e Gratuito em plan_renews_at. Devolve true se mudou algo ou avisou.
    /// </summary>
    public async Task<bool> ProcessWithoutSubscriptionAsync(long agentId)
    {
        var agent = await _agents.GetByIdAsync(agentId);
        if (agent == null || agent.PlanKey == PlanKeys.Free)
            return false;
        if (await _subscriptions.GetActiveByAgentAsync(agent.AgentId) != null)
            return false;

        var now = UtcNow;
        var plan = _policy.Get(agent);
        if (agent.PlanRenewsAt <= now)
        {
            await _unitOfWork.ExecuteInTransactionAsync(() => MoveToFreeAsync(agent, now));
            _logger.LogInformation("Agente {AgentId} sem assinatura no fim do periodo: {Plan} para o Gratuito.", agent.AgentId, plan.Key);
            await NotifyExpiredAsync(agent, plan.Name, PlanExpiredReason.NoSubscription);
            return true;
        }

        var renewsOn = DateOnly.FromDateTime(EmailFormatting.ToBrasilia(agent.PlanRenewsAt));
        if (renewsOn.DayNumber - TodayBrasilia.DayNumber != Math.Max(1, _settings.SubscriptionInviteDays))
            return false;

        try
        {
            var owner = await LoadOwnerAsync(agent);
            if (owner != null)
                _emails.EnqueueSubscriptionRequired(owner, agent, plan.Name, agent.PlanRenewsAt);
        }
        catch (Exception ex)
        {
            _logger.LogError("Erro ao preparar o aviso de assinatura do agente {AgentId}: {Error}", agent.AgentId, ex.GetType().Name);
        }
        return true;
    }

    // ---------- Apoio ----------

    // Volta ao Gratuito (configuracoes guardadas, como no downgrade). Dentro da transacao do chamador.
    private Task MoveToFreeAsync(Agent agent, DateTime now)
    {
        var free = _policy.Catalog.Find(PlanKeys.Free) ?? _policy.Get(PlanKeys.Free);
        return PlanChangeApplier.ApplyAsync(_agents, _planChanges, agent, free, agent.BillingCycle, now, null, now);
    }

    private static void MarkCanceled(AgentSubscription subscription, DateTime now, DateTime? endsAt)
    {
        subscription.Status = AgentSubscriptionStatus.Canceled;
        subscription.CanceledAt = now;
        subscription.EndsAt = endsAt;
        subscription.ScheduledPlanKey = null;
        subscription.ScheduledBillingCycle = null;
        subscription.NextDueDate = null;
    }

    private async Task CancelPendingPurchasesAsync(long agentSubscriptionId, DateTime now)
    {
        foreach (var pending in (await _purchases.ListBySubscriptionAsync(agentSubscriptionId))
                     .Where(p => p.PaymentStatus == PurchasePaymentStatus.Pending))
        {
            if (!await _purchases.TryUpdateStatusAsync(pending.AgentPurchaseId, PurchasePaymentStatus.Pending, PurchasePaymentStatus.Canceled, now))
                continue;
            pending.PaymentStatus = PurchasePaymentStatus.Canceled;
            // Feature 034 (research R10): a primeira cobranca cancelada antes de paga leva o cartao que ela salvou.
            if (pending.SavedCardOnPurchase)
                await _savedCards.ForgetSavedByPurchaseAsync(pending);
        }
    }

    private async Task TryDeleteRemoteAsync(AgentSubscription subscription)
    {
        if (string.IsNullOrWhiteSpace(subscription.GatewaySubscriptionId) || !_asaas.IsConfigured)
            return;
        try
        {
            await _asaas.DeleteSubscriptionAsync(subscription.GatewaySubscriptionId);
        }
        catch (AsaasException ex)
        {
            _logger.LogWarning("Assinatura {SubscriptionId} nao apagada no Asaas: HTTP {Status}.", subscription.AgentSubscriptionId, (int?)ex.StatusCode);
        }
    }

    /// <summary>
    /// Plano, ciclo e valor esperados de uma renovacao. O valor cobrado decide entre o downgrade agendado (cobrancas
    /// geradas depois do agendamento) e o plano atual (cobranca ja gerada antes). Um valor diferente dos dois fica com
    /// o esperado, e o PaymentApplyService marca Review.
    /// </summary>
    private (PlanDefinition? Target, BillingCycle Cycle, decimal Amount) RenewalTarget(AgentSubscription subscription, decimal charged)
    {
        var current = _policy.Catalog.Find(subscription.PlanKey);
        var scheduled = _policy.Catalog.Find(subscription.ScheduledPlanKey);
        var scheduledCycle = subscription.ScheduledBillingCycle ?? subscription.BillingCycle;

        if (scheduled != null)
        {
            var scheduledAmount = AgentPurchaseService.Amount(scheduled, scheduledCycle);
            if (scheduledAmount == charged)
                return (scheduled, scheduledCycle, scheduledAmount);
        }
        if (subscription.Value == charged)
            return (current, subscription.BillingCycle, subscription.Value);

        return scheduled != null
            ? (scheduled, scheduledCycle, AgentPurchaseService.Amount(scheduled, scheduledCycle))
            : (current, subscription.BillingCycle, subscription.Value);
    }

    private async Task<AgentSubscription?> FindSubscriptionAsync(string? asaasSubscriptionId, string? externalReference)
    {
        if (!string.IsNullOrWhiteSpace(asaasSubscriptionId))
        {
            var byId = await _subscriptions.GetByGatewayIdAsync(asaasSubscriptionId);
            if (byId != null)
                return byId;
        }

        // Queda entre criar a assinatura no Asaas e gravar o id: o externalReference associa.
        if (string.IsNullOrWhiteSpace(externalReference)
            || !externalReference.StartsWith(SubscriptionReferencePrefix, StringComparison.Ordinal)
            || !long.TryParse(externalReference[SubscriptionReferencePrefix.Length..], out var subscriptionId))
            return null;

        var subscription = await _subscriptions.GetByIdAsync(subscriptionId);
        if (subscription == null)
            return null;
        if (!string.IsNullOrWhiteSpace(subscription.GatewaySubscriptionId))
            return string.Equals(subscription.GatewaySubscriptionId, asaasSubscriptionId, StringComparison.Ordinal) ? subscription : null;
        if (string.IsNullOrWhiteSpace(asaasSubscriptionId))
            return null;

        subscription.GatewaySubscriptionId = asaasSubscriptionId.Length > 40 ? asaasSubscriptionId[..40] : asaasSubscriptionId;
        await _subscriptions.UpdateAsync(subscription);
        return subscription;
    }

    /// <summary>
    /// Conciliacao do nextDueDate (feature 033, T028): numa assinatura Active, confere no Asaas o vencimento da
    /// proxima cobranca e reaplica subscription.NextDueDate se divergir. A referencia e a cobranca ainda nao paga mais
    /// antiga ou, sem ela, o nextDueDate da assinatura no Asaas. Nao mexe quando ha cobranca paga ainda nao aplicada
    /// (o periodo novo ainda nao foi aberto) nem quando o vencimento esperado ja passou. Devolve true se reaplicou.
    /// </summary>
    public async Task<bool> ReconcileNextDueDateAsync(AgentSubscription subscription, IReadOnlyCollection<AsaasPaymentInfo> payments,
        CancellationToken cancellationToken = default)
    {
        if (subscription is not { Status: AgentSubscriptionStatus.Active, NextDueDate: { } expected }
            || string.IsNullOrWhiteSpace(subscription.GatewaySubscriptionId) || expected < TodayBrasilia)
            return false;

        var live = payments.Where(p => !p.Deleted && !string.IsNullOrWhiteSpace(p.Id) && !AsaasPaymentStatus.IsReversed(p.Status)).ToList();
        foreach (var paid in live.Where(p => AsaasPaymentStatus.IsPaid(p.Status)))
        {
            var purchase = await _purchases.GetByGatewayPaymentIdAsync(paid.Id);
            if (purchase is not { PaymentStatus: PurchasePaymentStatus.Paid or PurchasePaymentStatus.Refunded })
                return false;
            // Feature 035: renovacao paga aguardando o vencimento; o periodo novo ainda nao foi aberto.
            if (purchase.IsAwaitingApply)
                return false;
        }

        DateOnly? actual;
        var unpaid = live
            .Where(p => p.Status is AsaasPaymentStatus.PENDING or AsaasPaymentStatus.OVERDUE)
            .Select(p => PaymentApplyService.ParseDate(p.DueDate))
            .Where(d => d != null)
            .OrderBy(d => d)
            .FirstOrDefault();
        if (unpaid != null)
            actual = unpaid;
        else
        {
            var remote = await _asaas.GetSubscriptionAsync(subscription.GatewaySubscriptionId, cancellationToken);
            if (remote == null || remote.Deleted)
                return false;
            actual = PaymentApplyService.ParseDate(remote.NextDueDate);
        }

        if (actual == expected)
            return false;

        _logger.LogInformation("Assinatura {SubscriptionId}: proxima cobranca em {Actual} no Asaas, esperada em {Expected}; reposicionando.",
            subscription.AgentSubscriptionId, actual, expected);
        return await TryRepositionNextDueDateAsync(subscription, cancellationToken: cancellationToken);
    }

    /// <summary>
    /// Feature 033 (research R3): leva a proxima cobranca da assinatura no Asaas para subscription.NextDueDate (ultimo
    /// dia do periodo), com updatePendingPayments, para a cobranca ja gerada tambem mudar. Feature 035: com
    /// <paramref name="fullValue"/>, a mesma atualizacao volta o valor da assinatura ao cheio (a primeira cobranca, ja
    /// paga, teve o credito do upgrade; so as cobrancas pendentes e as proximas mudam). Uma falha so e logada (a
    /// conciliacao refaz). Devolve true se o Asaas aceitou.
    /// </summary>
    public async Task<bool> TryRepositionNextDueDateAsync(AgentSubscription subscription, decimal? fullValue = null,
        CancellationToken cancellationToken = default)
    {
        if (subscription.NextDueDate is not { } nextDueDate || string.IsNullOrWhiteSpace(subscription.GatewaySubscriptionId)
            || !_asaas.IsConfigured)
            return false;

        try
        {
            await _asaas.UpdateSubscriptionAsync(subscription.GatewaySubscriptionId, new AsaasSubscriptionUpdateRequest
            {
                NextDueDate = nextDueDate.ToString("yyyy-MM-dd"),
                Value = fullValue,
                UpdatePendingPayments = true
            }, cancellationToken);
            _logger.LogInformation("Proxima cobranca da assinatura {SubscriptionId} (agente {AgentId}) em {NextDueDate}{Value}.",
                subscription.AgentSubscriptionId, subscription.AgentId, nextDueDate, fullValue is { } v ? $", valor {v}" : string.Empty);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var status = ex is AsaasException asaasEx ? (int?)asaasEx.StatusCode : null;
            _logger.LogWarning("Proxima cobranca da assinatura {SubscriptionId} nao reposicionada no Asaas: {Error} (HTTP {Status}).",
                subscription.AgentSubscriptionId, ex.GetType().Name, status);
            return false;
        }
    }

    /// <summary>
    /// Feature 035 (research R3): valor cheio a reaplicar no Asaas depois da primeira cobranca de um upgrade com credito
    /// (compra com ProrationCredit &gt; 0). Nulo quando nao ha o que corrigir.
    /// </summary>
    public static decimal? FullValueAfter(AgentPurchase purchase, AgentSubscription subscription) =>
        purchase.Type != PurchaseType.Renewal && purchase.ProrationCredit is > 0 && subscription.Value > 0
            ? subscription.Value
            : null;

    /// <summary>
    /// Conciliacao do valor (feature 035, research R3): numa assinatura Active cuja primeira cobranca paga teve o credito
    /// do upgrade e que ainda nao renovou, confere o valor no Asaas e reaplica o cheio (subscription.Value) se ele ainda
    /// for o com desconto. Devolve true se reaplicou.
    /// </summary>
    public async Task<bool> ReconcileValueAsync(AgentSubscription subscription, CancellationToken cancellationToken = default)
    {
        if (subscription is not { Status: AgentSubscriptionStatus.Active } || subscription.Value <= 0
            || string.IsNullOrWhiteSpace(subscription.GatewaySubscriptionId) || !_asaas.IsConfigured)
            return false;

        var purchases = await _purchases.ListBySubscriptionAsync(subscription.AgentSubscriptionId);
        if (purchases.Any(p => p.Type == PurchaseType.Renewal)
            || !purchases.Any(p => p.Type != PurchaseType.Renewal && p.PaymentStatus == PurchasePaymentStatus.Paid && p.ProrationCredit is > 0))
            return false;

        var remote = await _asaas.GetSubscriptionAsync(subscription.GatewaySubscriptionId, cancellationToken);
        if (remote == null || remote.Deleted || remote.Value == subscription.Value)
            return false;

        await _asaas.UpdateSubscriptionAsync(subscription.GatewaySubscriptionId, new AsaasSubscriptionUpdateRequest
        {
            Value = subscription.Value,
            UpdatePendingPayments = true
        }, cancellationToken);
        _logger.LogInformation("Assinatura {SubscriptionId}: valor {Remote} no Asaas, esperado {Expected}; reaplicado.",
            subscription.AgentSubscriptionId, remote.Value, subscription.Value);
        return true;
    }

    // Cliente do Asaas da assinatura (research R10): a AgentSubscription nao guarda o id; vem do GET subscriptions/{id}.
    private async Task<string> GetSubscriptionCustomerAsync(AgentSubscription subscription, CancellationToken cancellationToken)
    {
        AsaasSubscriptionInfo? remote;
        try
        {
            remote = await _asaas.GetSubscriptionAsync(subscription.GatewaySubscriptionId!, cancellationToken);
        }
        catch (AsaasException ex)
        {
            _logger.LogWarning("Assinatura {SubscriptionId} indisponivel no Asaas para a troca do cartao: HTTP {Status}.",
                subscription.AgentSubscriptionId, (int?)ex.StatusCode);
            throw new PaymentUnavailableException();
        }

        if (remote == null || remote.Deleted)
            throw new ArgumentException(NoCardSubscriptionMessage);
        if (string.IsNullOrWhiteSpace(remote.Customer))
        {
            _logger.LogWarning("Assinatura {SubscriptionId} sem cliente na resposta do Asaas.", subscription.AgentSubscriptionId);
            throw new PaymentUnavailableException();
        }
        return remote.Customer.Trim();
    }

    private async Task<Agent> LoadOwnedAsync(long agentId, long userId)
    {
        var agent = await _agents.GetByIdAsync(agentId, userId)
            ?? throw new KeyNotFoundException("Agente nao encontrado");
        if (agent.OwnerUserId != userId)
            throw new AgentOwnerRequiredException(AgentOwnerRequiredException.OwnerOnlyMessage);
        return agent;
    }

    private async Task<User?> LoadOwnerAsync(Agent agent)
    {
        if (agent.OwnerUserId is not { } ownerId)
            return null;
        return agent.Owner?.UserId == ownerId ? agent.Owner : await _users.GetByIdAsync(ownerId);
    }

    // Emails nunca desfazem nada nem lancam.
    private async Task NotifyCanceledAsync(Agent agent, AgentSubscription subscription, long userId, DateTime endsAt, DateTime now)
    {
        try
        {
            var owner = await LoadOwnerAsync(agent);
            if (owner == null)
                return;
            var actor = userId == owner.UserId ? owner : await _users.GetByIdAsync(userId);
            var from = _policy.Catalog.Find(subscription.PlanKey) ?? _policy.Get(agent);
            var free = _policy.Catalog.Find(PlanKeys.Free) ?? _policy.Get(PlanKeys.Free);

            // Compra so para o email (nao gravada): a troca para o Gratuito vale em ends_at.
            var notice = new AgentPurchase
            {
                AgentId = agent.AgentId,
                Type = PurchaseType.Downgrade,
                FromPlanKey = from.Key,
                FromPlanName = from.Name,
                ToPlanKey = free.Key,
                ToPlanName = free.Name,
                BillingCycle = subscription.BillingCycle,
                Amount = 0m,
                PaymentStatus = PurchasePaymentStatus.NotCharged,
                UserId = userId,
                CreatedAt = now
            };
            _emails.EnqueuePlanChanged(owner, agent, notice, from, free,
                AgentPlanService.GainedFeatures(from, free), AgentPlanService.RemovedFeatures(from, free),
                actor?.Name ?? owner.Name, PaymentNotes.SubscriptionCanceled(from.Name, endsAt));
        }
        catch (Exception ex)
        {
            _logger.LogError("Erro ao preparar o email de cancelamento da assinatura do agente {AgentId}: {Error}", agent.AgentId, ex.GetType().Name);
        }
    }

    private async Task NotifyOverdueAsync(Agent agent, AgentSubscription subscription, decimal amount)
    {
        try
        {
            var owner = await LoadOwnerAsync(agent);
            if (owner == null)
                return;
            var plan = _policy.Catalog.Find(subscription.PlanKey) ?? _policy.Get(agent);
            _emails.EnqueuePaymentOverdue(owner, agent, plan.Name, amount, subscription.BillingCycle,
                PlanPeriod.ExpiresOn(agent.PlanRenewsAt));
        }
        catch (Exception ex)
        {
            _logger.LogError("Erro ao preparar o email de atraso do agente {AgentId}: {Error}", agent.AgentId, ex.GetType().Name);
        }
    }

    private async Task NotifyExpiredAsync(Agent agent, string fromPlanName, PlanExpiredReason reason)
    {
        try
        {
            var owner = await LoadOwnerAsync(agent);
            if (owner != null)
                _emails.EnqueuePlanExpired(owner, agent, fromPlanName, reason);
        }
        catch (Exception ex)
        {
            _logger.LogError("Erro ao preparar o email de volta ao Gratuito do agente {AgentId}: {Error}", agent.AgentId, ex.GetType().Name);
        }
    }
}
