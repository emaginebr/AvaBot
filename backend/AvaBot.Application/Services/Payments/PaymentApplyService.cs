using Microsoft.Extensions.Logging;
using AvaBot.Application.Services.Email;
using AvaBot.Application.Services.Plans;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Asaas;
using AvaBot.DTO.Settings;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Application.Services.Payments;

/// <summary>
/// Nucleo da feature 032 (T017): aplica, marca ou reverte uma compra a partir da situacao da cobranca no Asaas.
/// Usado pelo aviso (webhook), pela consulta da tela, pelo checkout do cartao e pela conciliacao. Garantias:
/// - aplica uma unica vez (UPDATE atomico de applied_at, numa transacao com o credito ou o plano);
/// - so libera com a situacao CONFIRMED/RECEIVED vinda do Asaas e com o valor igual ao cobrado (senao, Review);
/// - o email vai para a fila depois do commit, e uma falha dele nunca desfaz nada.
/// Os logs registram so ids, situacao e valor.
/// </summary>
public class PaymentApplyService
{
    private readonly IAgentPurchaseRepository<AgentPurchase> _purchases;
    private readonly IAgentRepository<Agent> _agents;
    private readonly IUserRepository<User> _users;
    private readonly ITokenLotService _tokenLots;
    private readonly TokenPackService _tokenPacks;
    private readonly AgentPlanService _plans;
    private readonly ISubscriptionPaymentHook _subscriptions;
    private readonly IEmailNotificationService _emails;
    private readonly IUnitOfWork _unitOfWork;
    private readonly SavedCardService _savedCards;
    private readonly TimeProvider _time;
    private readonly ILogger<PaymentApplyService> _logger;

    public PaymentApplyService(
        IAgentPurchaseRepository<AgentPurchase> purchases,
        IAgentRepository<Agent> agents,
        IUserRepository<User> users,
        ITokenLotService tokenLots,
        TokenPackService tokenPacks,
        AgentPlanService plans,
        ISubscriptionPaymentHook subscriptions,
        IEmailNotificationService emails,
        IUnitOfWork unitOfWork,
        SavedCardService savedCards,
        TimeProvider time,
        ILogger<PaymentApplyService> logger)
    {
        _purchases = purchases;
        _agents = agents;
        _users = users;
        _tokenLots = tokenLots;
        _tokenPacks = tokenPacks;
        _plans = plans;
        _subscriptions = subscriptions;
        _emails = emails;
        _unitOfWork = unitOfWork;
        _savedCards = savedCards;
        _time = time;
        _logger = logger;
    }

    private DateTime UtcNow => _time.GetUtcNow().UtcDateTime;

    /// <summary>
    /// Leva a compra para a situacao da cobranca no Asaas (research R7). <paramref name="remote"/> deve vir de
    /// GetPaymentAsync (ou da resposta da criacao); nulo ou apagada = cancelada. <paramref name="eventName"/> e o
    /// aviso que motivou a consulta (a recusa do cartao so chega pelo evento). Devolve o outcome do aviso.
    /// </summary>
    public async Task<string> SyncAsync(AgentPurchase purchase, AsaasPaymentInfo? remote, string? eventName = null)
    {
        if (remote == null || remote.Deleted)
            return await MarkAsync(purchase, PurchasePaymentStatus.Canceled) ? PaymentEventOutcomes.Applied : PaymentEventOutcomes.Ignored;

        if (AsaasPaymentStatus.IsPaid(remote.Status))
            return await ApplyAsync(purchase, remote);

        if (AsaasPaymentStatus.IsReversed(remote.Status))
            return await RevertAsync(purchase) ? PaymentEventOutcomes.Applied : PaymentEventOutcomes.Ignored;

        if (AsaasWebhookEvents.IsRefusal(eventName))
            return await MarkAsync(purchase, PurchasePaymentStatus.Refused) ? PaymentEventOutcomes.Applied : PaymentEventOutcomes.Ignored;

        if (remote.Status == AsaasPaymentStatus.OVERDUE && purchase.PaymentStatus == PurchasePaymentStatus.Pending)
        {
            // Renovacao vencida: a assinatura fica em atraso (parte B). Avulso: PIX ou boleto expirado.
            if (purchase.Type == PurchaseType.Renewal)
                return await _subscriptions.OnRenewalOverdueAsync(purchase, remote, UtcNow) ? PaymentEventOutcomes.Applied : PaymentEventOutcomes.Ignored;
            return await MarkAsync(purchase, PurchasePaymentStatus.Expired) ? PaymentEventOutcomes.Applied : PaymentEventOutcomes.Ignored;
        }

        return PaymentEventOutcomes.Ignored;
    }

    /// <summary>
    /// Aplica a compra paga uma unica vez: credita os tokens, aplica o plano ou a renovacao, e marca Paid. So com a
    /// cobranca CONFIRMED/RECEIVED e com o valor igual ao cobrado; valor diferente marca Review e nao libera.
    /// </summary>
    public async Task<string> ApplyAsync(AgentPurchase purchase, AsaasPaymentInfo remote)
    {
        if (purchase.AppliedAt != null || purchase.PaymentStatus is PurchasePaymentStatus.Paid or PurchasePaymentStatus.Refunded)
            return PaymentEventOutcomes.Ignored;
        if (!AsaasPaymentStatus.IsPaid(remote.Status))
            return PaymentEventOutcomes.Ignored;
        if (purchase.PaymentStatus == PurchasePaymentStatus.Review)
            return PaymentEventOutcomes.AmountMismatch;

        if (purchase.Amount is not { } expected || expected != remote.Value)
        {
            var now0 = UtcNow;
            if (await _purchases.TryUpdateStatusAsync(purchase.AgentPurchaseId, purchase.PaymentStatus, PurchasePaymentStatus.Review, now0))
            {
                purchase.PaymentStatus = PurchasePaymentStatus.Review;
                purchase.StatusCheckedAt = now0;
            }
            _logger.LogWarning("Compra {PurchaseId} (cobranca {PaymentId}) com valor divergente: esperado {Expected}, recebido {Received}. Em revisao.",
                purchase.AgentPurchaseId, remote.Id, purchase.Amount, remote.Value);
            return PaymentEventOutcomes.AmountMismatch;
        }

        var agent = purchase.Agent ?? await _agents.GetByIdAsync(purchase.AgentId)
            ?? throw new InvalidOperationException("Agente da compra nao encontrado.");
        var actorUserId = purchase.UserId ?? agent.OwnerUserId
            ?? throw new InvalidOperationException("Compra sem usuario.");
        var now = UtcNow;

        var claimed = false;
        var deferred = false;
        (PlanDefinition From, PlanDefinition To)? planChange = null;
        AgentTokenLot? tokenLot = null;
        await _unitOfWork.ExecuteInTransactionAsync(async () =>
        {
            claimed = await _purchases.TryMarkAppliedAsync(purchase.AgentPurchaseId, now);
            if (!claimed)
                return;

            switch (purchase.Type)
            {
                case PurchaseType.TokenPack:
                    // Feature 033 (FR-015): o pacote vira um lote valido por 720 h a partir da confirmacao.
                    await _tokenPacks.CreditAsync(agent.AgentId, purchase.Tokens ?? 0, actorUserId, now);
                    tokenLot = await _tokenLots.CreatePurchaseLotAsync(purchase, now);
                    break;
                case PurchaseType.Renewal:
                    // Feature 035 (research R5): downgrade pago antes do vencimento fica aguardando apply_at.
                    deferred = !await _subscriptions.OnRenewalPaidAsync(purchase, agent, remote, now);
                    break;
                default:
                    planChange = await _plans.ApplyPaidChangeAsync(agent, purchase, actorUserId, now);
                    if (purchase.AgentSubscriptionId != null)
                        await _subscriptions.OnPlanPurchasePaidAsync(purchase, agent, remote, now);
                    break;
            }

            purchase.PaymentStatus = PurchasePaymentStatus.Paid;
            purchase.PaidAt = now;
            purchase.AppliedAt = deferred ? null : now;
            purchase.StatusCheckedAt = now;
            if (remote.CreditCard != null && string.IsNullOrWhiteSpace(purchase.CardLast4))
            {
                purchase.CardBrand = Truncate(remote.CreditCard.CreditCardBrand, 20);
                purchase.CardLast4 = Last4(remote.CreditCard.CreditCardNumber);
            }
            purchase.DueDate ??= ParseDate(remote.DueDate);
            await _purchases.UpdateAsync(purchase);
        });

        if (!claimed)
        {
            _logger.LogInformation("Compra {PurchaseId} (cobranca {PaymentId}) ja aplicada por outra requisicao.", purchase.AgentPurchaseId, remote.Id);
            return PaymentEventOutcomes.Ignored;
        }

        _logger.LogInformation(deferred
                ? "Compra {PurchaseId} (cobranca {PaymentId}, {Type}, {Value}) paga; aplicacao no agente {AgentId} aguardando o vencimento."
                : "Compra {PurchaseId} (cobranca {PaymentId}, {Type}, {Value}) paga e aplicada ao agente {AgentId}.",
            purchase.AgentPurchaseId, remote.Id, purchase.Type, remote.Value, agent.AgentId);

        // Emails so depois do commit; nunca desfazem nada.
        var note = PaymentNotes.Confirmed(purchase.PaymentMethod, purchase.CardBrand, purchase.CardLast4, now);
        if (purchase.Type == PurchaseType.TokenPack)
            await NotifyTokensAsync(agent, purchase, actorUserId, now, note, tokenLot?.ExpiresAt);
        else if (planChange is { } change)
            await _plans.NotifyPaidPlanChangedAsync(agent, purchase, change.From, change.To, actorUserId, note);

        if (purchase.AgentSubscriptionId != null || purchase.Type == PurchaseType.Renewal)
        {
            try
            {
                await _subscriptions.AfterSubscriptionPurchasePaidAsync(purchase, agent, now);
            }
            catch (Exception ex)
            {
                _logger.LogError("Erro depois da compra de assinatura {PurchaseId}: {Error}", purchase.AgentPurchaseId, ex.GetType().Name);
            }
        }

        return PaymentEventOutcomes.Applied;
    }

    /// <summary>
    /// Fecha uma compra pendente como Refused, Expired ou Canceled (atomico: so se ainda estiver Pending). Devolve
    /// true se mudou. Feature 034 (research R10): se a compra salvou o cartao (saved_card_on_purchase), o cartao salvo
    /// e apagado enquanto ainda for o dela (aviso de recusa ou reprovacao, conciliacao, cobranca cancelada).
    /// </summary>
    public async Task<bool> MarkAsync(AgentPurchase purchase, PurchasePaymentStatus status)
    {
        if (status is not (PurchasePaymentStatus.Refused or PurchasePaymentStatus.Expired or PurchasePaymentStatus.Canceled))
            throw new ArgumentOutOfRangeException(nameof(status));
        if (purchase.PaymentStatus != PurchasePaymentStatus.Pending)
            return false;

        var now = UtcNow;
        if (!await _purchases.TryUpdateStatusAsync(purchase.AgentPurchaseId, PurchasePaymentStatus.Pending, status, now))
            return false;
        purchase.PaymentStatus = status;
        purchase.StatusCheckedAt = now;

        _logger.LogInformation("Compra {PurchaseId} (cobranca {PaymentId}) marcada {Status}.",
            purchase.AgentPurchaseId, purchase.GatewayPaymentId, status.ToKey());

        if (purchase.SavedCardOnPurchase)
            await _savedCards.ForgetSavedByPurchaseAsync(purchase);

        try
        {
            await _subscriptions.OnPurchaseClosedAsync(purchase, status, now);
        }
        catch (Exception ex)
        {
            _logger.LogError("Erro ao fechar a assinatura da compra {PurchaseId}: {Error}", purchase.AgentPurchaseId, ex.GetType().Name);
        }
        return true;
    }

    /// <summary>
    /// Estorno ou chargeback de uma compra paga (research R7): marca Refunded e reverte. Feature 033: tokens retira o
    /// que resta do lote do pacote (Refund); plano retira os lotes do plano daquela compra (PlanRefund) e cancela a
    /// assinatura (parte B). O que ja foi consumido nao e cobrado de volta. Devolve true se mudou.
    /// </summary>
    public async Task<bool> RevertAsync(AgentPurchase purchase)
    {
        if (purchase.PaymentStatus != PurchasePaymentStatus.Paid)
            return false;

        var agent = purchase.Agent ?? await _agents.GetByIdAsync(purchase.AgentId)
            ?? throw new InvalidOperationException("Agente da compra nao encontrado.");
        var now = UtcNow;
        var changed = false;
        var revoked = 0;

        await _unitOfWork.ExecuteInTransactionAsync(async () =>
        {
            changed = await _purchases.TryUpdateStatusAsync(purchase.AgentPurchaseId, PurchasePaymentStatus.Paid, PurchasePaymentStatus.Refunded, now);
            if (!changed)
                return;

            revoked = await _tokenLots.RevokeForRefundAsync(purchase, now);
            if (purchase.Type != PurchaseType.TokenPack)
                await _subscriptions.OnPlanRefundedAsync(purchase, agent, now);
        });

        if (!changed)
            return false;

        purchase.PaymentStatus = PurchasePaymentStatus.Refunded;
        purchase.StatusCheckedAt = now;
        _logger.LogWarning("Compra {PurchaseId} (cobranca {PaymentId}, {Type}) estornada; {Revoked} lotes retirados do agente {AgentId}.",
            purchase.AgentPurchaseId, purchase.GatewayPaymentId, purchase.Type, revoked, agent.AgentId);
        return true;
    }

    // Email so para o dono. Nunca lanca.
    private async Task NotifyTokensAsync(Agent agent, AgentPurchase purchase, long actorUserId, DateTime now, string note, DateTime? validUntil)
    {
        try
        {
            var ownerId = agent.OwnerUserId ?? actorUserId;
            var owner = agent.Owner?.UserId == ownerId ? agent.Owner : await _users.GetByIdAsync(ownerId);
            if (owner == null)
                return;
            var actor = actorUserId == owner.UserId ? owner : await _users.GetByIdAsync(actorUserId);
            var available = await _tokenLots.GetAvailableTokensAsync(agent.AgentId, now);

            _emails.EnqueueTokensPurchased(owner, agent, purchase.Tokens ?? 0, available,
                actor?.Name ?? owner.Name, now, note, validUntil);
        }
        catch (Exception ex)
        {
            _logger.LogError("Erro ao preparar o email de compra de tokens do agente {AgentId}: {Error}", agent.AgentId, ex.GetType().Name);
        }
    }

    internal static string? Last4(string? cardNumber)
    {
        var digits = PaymentCardRules.Digits(cardNumber);
        return digits.Length == 0 ? null : digits.Length <= 4 ? digits : digits[^4..];
    }

    internal static string? Truncate(string? value, int max) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim().Length <= max ? value.Trim() : value.Trim()[..max];

    internal static DateOnly? ParseDate(string? value) =>
        DateOnly.TryParseExact(value?.Trim(), "yyyy-MM-dd", out var date) ? date : null;
}
