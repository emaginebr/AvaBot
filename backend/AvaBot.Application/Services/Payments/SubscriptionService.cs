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
/// Implementa o ISubscriptionPaymentHook (chamado pelo PaymentApplyService e pelo PaymentWebhookService) e o
/// IPlanSubscriptions (AgentPlanService). Nao depende do AgentPlanService nem do PaymentApplyService (sem ciclo no
/// DI): a criacao da assinatura fica no SubscriptionCheckoutService.
/// Do cartao, so a bandeira e o final; os logs registram so ids, situacao e valor.
/// </summary>
public class SubscriptionService : ISubscriptionPaymentHook, IPlanSubscriptions
{
    public const string SubscriptionReferencePrefix = "agent-subscription:";
    public const string NoSubscriptionMessage = "O agente não tem assinatura para cancelar.";
    public const string NoCardSubscriptionMessage = "A assinatura do agente não é no cartão de crédito.";
    public const string CardRefusedMessage = PaymentRefusedException.DefaultMessage;

    private readonly IAgentRepository<Agent> _agents;
    private readonly IUserRepository<User> _users;
    private readonly IAgentSubscriptionRepository<AgentSubscription> _subscriptions;
    private readonly IAgentPurchaseRepository<AgentPurchase> _purchases;
    private readonly IAgentPlanChangeRepository<AgentPlanChange> _planChanges;
    private readonly IAgentTokenBalanceRepository<AgentTokenBalance> _balances;
    private readonly IAgentPlanPolicy _policy;
    private readonly IAsaasAppService _asaas;
    private readonly IEmailNotificationService _emails;
    private readonly IUnitOfWork _unitOfWork;
    private readonly PaymentsSettings _settings;
    private readonly TimeProvider _time;
    private readonly ILogger<SubscriptionService> _logger;

    public SubscriptionService(
        IAgentRepository<Agent> agents,
        IUserRepository<User> users,
        IAgentSubscriptionRepository<AgentSubscription> subscriptions,
        IAgentPurchaseRepository<AgentPurchase> purchases,
        IAgentPlanChangeRepository<AgentPlanChange> planChanges,
        IAgentTokenBalanceRepository<AgentTokenBalance> balances,
        IAgentPlanPolicy policy,
        IAsaasAppService asaas,
        IEmailNotificationService emails,
        IUnitOfWork unitOfWork,
        IOptions<PaymentsSettings> settings,
        TimeProvider time,
        ILogger<SubscriptionService> logger)
    {
        _agents = agents;
        _users = users;
        _subscriptions = subscriptions;
        _purchases = purchases;
        _planChanges = planChanges;
        _balances = balances;
        _policy = policy;
        _asaas = asaas;
        _emails = emails;
        _unitOfWork = unitOfWork;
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

        // Compra a pagar: a primeira cobranca da assinatura pendente (upgrade em andamento) ou a renovacao em aberto.
        AgentPurchase? pendingPurchase = null;
        if (pending != null)
            pendingPurchase = (await _purchases.ListBySubscriptionAsync(pending.AgentSubscriptionId))
                .FirstOrDefault(p => p.PaymentStatus == PurchasePaymentStatus.Pending);
        if (pendingPurchase == null && current is { Status: AgentSubscriptionStatus.Active or AgentSubscriptionStatus.Overdue })
            pendingPurchase = (await _purchases.ListBySubscriptionAsync(current.AgentSubscriptionId))
                .FirstOrDefault(p => p.PaymentStatus == PurchasePaymentStatus.Pending && p.Type == PurchaseType.Renewal);
        info.PendingPurchaseId = pendingPurchase?.AgentPurchaseId;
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
            GraceEndsAt = subscription.Status == AgentSubscriptionStatus.Overdue && subscription.OverdueSince is { } since
                ? since.AddDays(Math.Max(0, _settings.OverdueGraceDays))
                : null
        };
    }

    // ---------- IPlanSubscriptions (T041/T042) ----------

    public Task<AgentSubscription?> GetCurrentAsync(long agentId) => _subscriptions.GetActiveByAgentAsync(agentId);

    public async Task ScheduleChangeAsync(Agent agent, AgentSubscription subscription, PlanDefinition target, BillingCycle cycle)
    {
        var clear = target.Key == subscription.PlanKey && cycle == subscription.BillingCycle;
        if (clear && subscription.ScheduledPlanKey == null)
            return;

        if (!string.IsNullOrWhiteSpace(subscription.AsaasSubscriptionId))
        {
            if (!_asaas.IsConfigured)
                throw new PaymentUnavailableException();
            // So as proximas cobrancas: a ja gerada continua com o valor atual.
            await _asaas.UpdateSubscriptionAsync(subscription.AsaasSubscriptionId, new AsaasSubscriptionUpdateRequest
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
        if (!string.IsNullOrWhiteSpace(subscription.AsaasSubscriptionId))
        {
            if (!_asaas.IsConfigured)
                throw new PaymentUnavailableException();
            // O Asaas remove as cobrancas pendentes da assinatura.
            await _asaas.DeleteSubscriptionAsync(subscription.AsaasSubscriptionId);
        }

        var now = UtcNow;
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

        if (!string.IsNullOrWhiteSpace(pending.AsaasSubscriptionId))
        {
            if (!_asaas.IsConfigured)
                throw new PaymentUnavailableException();
            await _asaas.DeleteSubscriptionAsync(pending.AsaasSubscriptionId);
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
    public async Task<CardSummaryInfo> UpdateCardAsync(long agentId, long userId, CreditCardInfo? card, CreditCardHolderInfo? holder,
        string? remoteIp, CancellationToken cancellationToken = default)
    {
        var agent = await LoadOwnedAsync(agentId, userId);
        if (!_asaas.IsConfigured)
            throw new PaymentUnavailableException();

        var subscription = await _subscriptions.GetActiveByAgentAsync(agent.AgentId);
        if (subscription == null || subscription.PaymentMethod != PaymentMethod.CreditCard
            || string.IsNullOrWhiteSpace(subscription.AsaasSubscriptionId))
            throw new ArgumentException(NoCardSubscriptionMessage);
        if (card == null || holder == null)
            throw new ArgumentException(TokenCheckoutService.CardRequiredMessage);
        if (string.IsNullOrWhiteSpace(remoteIp))
            throw new ArgumentException(TokenCheckoutService.RemoteIpMessage);

        var request = new AsaasSubscriptionCreditCardRequest
        {
            CreditCard = PaymentCardRules.ToAsaas(card),
            CreditCardHolderInfo = PaymentCardRules.ToAsaas(holder),
            RemoteIp = remoteIp
        };
        var typedLast4 = PaymentApplyService.Last4(card.Number);

        AsaasSubscriptionInfo updated;
        try
        {
            updated = await _asaas.UpdateSubscriptionCreditCardAsync(subscription.AsaasSubscriptionId, request, cancellationToken);
        }
        catch (AsaasException ex) when (ex.IsCardRefused)
        {
            _logger.LogInformation("Cartao recusado na troca do cartao da assinatura {SubscriptionId}.", subscription.AgentSubscriptionId);
            throw new PaymentRefusedException(null);
        }
        catch (AsaasException ex) when (ex.IsBadRequest)
        {
            _logger.LogWarning("Troca do cartao da assinatura {SubscriptionId} recusada: codigos {Codes}.",
                subscription.AgentSubscriptionId, string.Join(",", ex.ErrorCodes));
            throw new ArgumentException(TokenCheckoutService.CardDataMessage);
        }
        finally
        {
            // O cartao so vive nesta requisicao.
            request.CreditCard = null;
            request.CreditCardHolderInfo = null;
        }

        subscription.CardBrand = PaymentApplyService.Truncate(updated.CreditCard?.CreditCardBrand, 20);
        subscription.CardLast4 = PaymentApplyService.Last4(updated.CreditCard?.CreditCardNumber) ?? typedLast4;
        await _subscriptions.UpdateAsync(subscription);

        _logger.LogInformation("Cartao da assinatura {SubscriptionId} do agente {AgentId} trocado.", subscription.AgentSubscriptionId, agent.AgentId);
        return new CardSummaryInfo { Brand = subscription.CardBrand, Last4 = subscription.CardLast4 };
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
            if (!string.IsNullOrWhiteSpace(previous.AsaasSubscriptionId))
                await _asaas.DeleteSubscriptionAsync(previous.AsaasSubscriptionId);
            previous.Status = AgentSubscriptionStatus.Replaced;
            previous.ScheduledPlanKey = null;
            previous.ScheduledBillingCycle = null;
            previous.CanceledAt = now;
            await _subscriptions.UpdateAsync(previous);
            await CancelPendingPurchasesAsync(previous.AgentSubscriptionId, now);
        }

        // Uma assinatura cancelada ainda no periodo pago deixa de levar o agente ao Gratuito.
        foreach (var ending in (await _subscriptions.ListByAgentAsync(agent.AgentId))
                     .Where(s => s.Status == AgentSubscriptionStatus.Canceled && s.EndsAt != null))
        {
            ending.EndsAt = null;
            await _subscriptions.UpdateAsync(ending);
        }

        subscription.Status = AgentSubscriptionStatus.Active;
        subscription.NextDueDate = NextDueDate(payment.DueDate, subscription.BillingCycle)
            ?? DateOnly.FromDateTime(EmailFormatting.ToBrasilia(agent.PlanRenewsAt));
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

    public async Task OnRenewalPaidAsync(AgentPurchase purchase, Agent agent, AsaasPaymentInfo payment, DateTime now)
    {
        var subscription = (purchase.AgentSubscriptionId is { } id ? await _subscriptions.GetByIdAsync(id) : null)
            ?? throw new InvalidOperationException("Assinatura da renovacao nao encontrada.");

        var target = _policy.Catalog.Find(purchase.ToPlanKey) ?? _policy.Catalog.Find(subscription.PlanKey) ?? _policy.Get(agent);
        var cycle = purchase.BillingCycle ?? subscription.BillingCycle;

        // O novo periodo comeca no fim do anterior (as datas acompanham os vencimentos do Asaas); um periodo ja
        // vencido ha mais de um ciclo recomeca agora.
        var start = agent.PlanRenewsAt;
        if (Agent.RenewalFor(start, cycle) <= now)
            start = now;

        await PlanChangeApplier.ApplyAsync(_agents, _planChanges, _balances, agent, target, cycle, start, purchase.UserId, now,
            alwaysRecordHistory: false);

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
        subscription.NextDueDate = NextDueDate(payment.DueDate, cycle)
            ?? DateOnly.FromDateTime(EmailFormatting.ToBrasilia(agent.PlanRenewsAt));
        if (payment.CreditCard != null)
        {
            var last4 = PaymentApplyService.Last4(payment.CreditCard.CreditCardNumber);
            if (last4 != null)
            {
                subscription.CardBrand = PaymentApplyService.Truncate(payment.CreditCard.CreditCardBrand, 20);
                subscription.CardLast4 = last4;
            }
        }
        await _subscriptions.UpdateAsync(subscription);

        _logger.LogInformation("Renovacao {PurchaseId} da assinatura {SubscriptionId} aplicada ao agente {AgentId}: {Plan} ({Cycle}) ate {RenewsAt:o}.",
            purchase.AgentPurchaseId, subscription.AgentSubscriptionId, agent.AgentId, target.Key, cycle.ToKey(), agent.PlanRenewsAt);
    }

    public async Task AfterSubscriptionPurchasePaidAsync(AgentPurchase purchase, Agent agent, DateTime now)
    {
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

        var existing = await _purchases.GetByAsaasPaymentIdAsync(remote.Id);
        if (existing != null)
            return existing;

        var subscription = await FindSubscriptionAsync(remote.Subscription ?? payment.Subscription, remote.ExternalReference);
        if (subscription == null)
            return null;

        var purchases = await _purchases.ListBySubscriptionAsync(subscription.AgentSubscriptionId);

        // Primeira cobranca de uma assinatura pendente: a compra foi gravada antes de a cobranca existir.
        if (subscription.Status is AgentSubscriptionStatus.Pending or AgentSubscriptionStatus.Failed)
        {
            var first = purchases.FirstOrDefault(p => p.Type != PurchaseType.Renewal && string.IsNullOrWhiteSpace(p.AsaasPaymentId));
            if (first == null)
                return null;
            first.AsaasPaymentId = remote.Id;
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
            AsaasPaymentId = remote.Id,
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

        subscription.Status = AgentSubscriptionStatus.Overdue;
        subscription.OverdueSince = PaymentApplyService.ParseDate(payment.DueDate) ?? purchase.DueDate ?? TodayBrasilia;
        subscription.OverdueNotices = 1;
        await _subscriptions.UpdateAsync(subscription);

        _logger.LogWarning("Assinatura {SubscriptionId} do agente {AgentId} em atraso desde {OverdueSince} (compra {PurchaseId}).",
            subscription.AgentSubscriptionId, subscription.AgentId, subscription.OverdueSince, purchase.AgentPurchaseId);

        var agent = purchase.Agent ?? await _agents.GetByIdAsync(subscription.AgentId);
        if (agent != null)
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
        if (!string.IsNullOrWhiteSpace(subscription.AsaasSubscriptionId))
            await _asaas.DeleteSubscriptionAsync(subscription.AsaasSubscriptionId);
        MarkCanceled(subscription, now, agent.PlanRenewsAt > now ? agent.PlanRenewsAt : now);
        await _subscriptions.UpdateAsync(subscription);
        await CancelPendingPurchasesAsync(subscription.AgentSubscriptionId, now);

        _logger.LogWarning("Assinatura {SubscriptionId} do agente {AgentId} cancelada pelo estorno da compra {PurchaseId}.",
            subscription.AgentSubscriptionId, agent.AgentId, purchase.AgentPurchaseId);
    }

    // ---------- Rotina diaria (T044) ----------

    /// <summary>
    /// Assinatura em atraso: segundo aviso com OverdueSecondNoticeDays e, com OverdueGraceDays, Gratuito (configuracoes
    /// guardadas), assinatura apagada no Asaas e Canceled, e email plan-expired. Devolve true se mudou algo.
    /// </summary>
    public async Task<bool> ProcessOverdueAsync(AgentSubscription subscription)
    {
        if (subscription.Status != AgentSubscriptionStatus.Overdue || subscription.OverdueSince is not { } since)
            return false;

        var agent = subscription.Agent ?? await _agents.GetByIdAsync(subscription.AgentId);
        if (agent == null)
            return false;

        var daysLate = TodayBrasilia.DayNumber - since.DayNumber;
        if (daysLate >= Math.Max(1, _settings.OverdueGraceDays))
        {
            if (!string.IsNullOrWhiteSpace(subscription.AsaasSubscriptionId))
                await _asaas.DeleteSubscriptionAsync(subscription.AsaasSubscriptionId);

            var now = UtcNow;
            var fromName = _policy.Get(agent).Name;
            await _unitOfWork.ExecuteInTransactionAsync(async () =>
            {
                // Processada: sem ends_at, a rotina de fim de assinatura nao a pega de novo.
                MarkCanceled(subscription, now, null);
                await _subscriptions.UpdateAsync(subscription);
                await CancelPendingPurchasesAsync(subscription.AgentSubscriptionId, now);
                await MoveToFreeAsync(agent, now);
            });

            _logger.LogWarning("Assinatura {SubscriptionId} com {Days} dias de atraso encerrada; agente {AgentId} no Gratuito.",
                subscription.AgentSubscriptionId, daysLate, agent.AgentId);
            await NotifyExpiredAsync(agent, fromName, PlanExpiredReason.Overdue);
            return true;
        }

        var notices = subscription.OverdueNotices;
        var expected = daysLate >= Math.Max(1, _settings.OverdueSecondNoticeDays) ? 2 : 1;
        if (notices >= expected)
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
        return PlanChangeApplier.ApplyAsync(_agents, _planChanges, _balances, agent, free, agent.BillingCycle, now, null, now);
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
            if (await _purchases.TryUpdateStatusAsync(pending.AgentPurchaseId, PurchasePaymentStatus.Pending, PurchasePaymentStatus.Canceled, now))
                pending.PaymentStatus = PurchasePaymentStatus.Canceled;
        }
    }

    private async Task TryDeleteRemoteAsync(AgentSubscription subscription)
    {
        if (string.IsNullOrWhiteSpace(subscription.AsaasSubscriptionId) || !_asaas.IsConfigured)
            return;
        try
        {
            await _asaas.DeleteSubscriptionAsync(subscription.AsaasSubscriptionId);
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
            var byId = await _subscriptions.GetByAsaasIdAsync(asaasSubscriptionId);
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
        if (!string.IsNullOrWhiteSpace(subscription.AsaasSubscriptionId))
            return string.Equals(subscription.AsaasSubscriptionId, asaasSubscriptionId, StringComparison.Ordinal) ? subscription : null;
        if (string.IsNullOrWhiteSpace(asaasSubscriptionId))
            return null;

        subscription.AsaasSubscriptionId = asaasSubscriptionId.Length > 40 ? asaasSubscriptionId[..40] : asaasSubscriptionId;
        await _subscriptions.UpdateAsync(subscription);
        return subscription;
    }

    /// <summary>Proximo vencimento: o vencimento da cobranca paga mais um ciclo.</summary>
    internal static DateOnly? NextDueDate(string? paidDueDate, BillingCycle cycle)
    {
        var due = PaymentApplyService.ParseDate(paidDueDate);
        if (due is not { } date)
            return null;
        return cycle == BillingCycle.Annual ? date.AddYears(1) : date.AddMonths(1);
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
            if (owner == null || subscription.OverdueSince is not { } since)
                return;
            var plan = _policy.Catalog.Find(subscription.PlanKey) ?? _policy.Get(agent);
            _emails.EnqueuePaymentOverdue(owner, agent, plan.Name, amount, subscription.BillingCycle, since,
                since.AddDays(Math.Max(0, _settings.OverdueGraceDays)));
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
