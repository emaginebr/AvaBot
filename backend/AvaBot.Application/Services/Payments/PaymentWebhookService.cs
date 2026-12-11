using Microsoft.Extensions.Logging;
using AvaBot.Domain.Models;
using AvaBot.DTO.Asaas;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Application.Services.Payments;

/// <summary>
/// Avisos do Asaas (feature 032, research R7, T018):
/// - idempotente pelo id do aviso (avabot_payment_events);
/// - localiza a compra pela cobranca (ou pelo externalReference "purchase:{id}");
/// - confere a cobranca no Asaas (GetPaymentAsync) antes de liberar qualquer coisa;
/// - nunca lanca: qualquer erro vira outcome "error" (a conciliacao tenta de novo).
/// O corpo do aviso nunca e logado nem gravado.
/// </summary>
public class PaymentWebhookService
{
    public const string PurchaseReferencePrefix = "purchase:";
    private const int MaxEventIdLength = 60;

    private readonly IPaymentEventRepository _events;
    private readonly IAgentPurchaseRepository<AgentPurchase> _purchases;
    private readonly IAsaasAppService _asaas;
    private readonly PaymentApplyService _apply;
    private readonly ISubscriptionPaymentHook _subscriptions;
    private readonly TimeProvider _time;
    private readonly ILogger<PaymentWebhookService> _logger;

    public PaymentWebhookService(
        IPaymentEventRepository events,
        IAgentPurchaseRepository<AgentPurchase> purchases,
        IAsaasAppService asaas,
        PaymentApplyService apply,
        ISubscriptionPaymentHook subscriptions,
        TimeProvider time,
        ILogger<PaymentWebhookService> logger)
    {
        _events = events;
        _purchases = purchases;
        _asaas = asaas;
        _apply = apply;
        _subscriptions = subscriptions;
        _time = time;
        _logger = logger;
    }

    /// <summary>Trata um aviso e devolve o outcome gravado. Nunca lanca.</summary>
    public async Task<string> HandleAsync(AsaasWebhookEvent? evt, CancellationToken cancellationToken = default)
    {
        if (evt == null || string.IsNullOrWhiteSpace(evt.Id) || string.IsNullOrWhiteSpace(evt.Event)
            || evt.Id.Length > MaxEventIdLength || evt.Event.Length > MaxEventIdLength)
        {
            _logger.LogWarning("Aviso do Asaas sem id ou evento valido: ignorado.");
            return PaymentEventOutcomes.Ignored;
        }

        var paymentId = string.IsNullOrWhiteSpace(evt.Payment?.Id) ? null : evt.Payment!.Id.Trim();
        if (paymentId is { Length: > 40 })
            paymentId = paymentId[..40];

        bool isNew;
        try
        {
            isNew = await _events.TryAddAsync(evt.Id, evt.Event, paymentId, PaymentEventOutcomes.Received, _time.GetUtcNow().UtcDateTime);
        }
        catch (Exception ex)
        {
            _logger.LogError("Erro ao registrar o aviso {EventId} ({Event}): {Error}", evt.Id, evt.Event, ex.GetType().Name);
            return PaymentEventOutcomes.Error;
        }

        if (!isNew)
        {
            _logger.LogInformation("Aviso {EventId} ({Event}, cobranca {PaymentId}) repetido: ignorado.", evt.Id, evt.Event, paymentId);
            return PaymentEventOutcomes.Duplicate;
        }

        string outcome;
        try
        {
            outcome = await ProcessAsync(evt, paymentId, cancellationToken);
        }
        catch (Exception ex)
        {
            // So o tipo: a mensagem de uma excecao nunca e logada aqui.
            _logger.LogError("Erro ao processar o aviso {EventId} ({Event}, cobranca {PaymentId}): {Error}",
                evt.Id, evt.Event, paymentId, ex.GetType().Name);
            outcome = PaymentEventOutcomes.Error;
        }

        try
        {
            await _events.UpdateOutcomeAsync(evt.Id, outcome);
        }
        catch (Exception ex)
        {
            _logger.LogError("Erro ao gravar o resultado do aviso {EventId}: {Error}", evt.Id, ex.GetType().Name);
        }

        _logger.LogInformation("Aviso {EventId} ({Event}, cobranca {PaymentId}): {Outcome}.", evt.Id, evt.Event, paymentId, outcome);
        return outcome;
    }

    private async Task<string> ProcessAsync(AsaasWebhookEvent evt, string? paymentId, CancellationToken cancellationToken)
    {
        if (paymentId == null || !evt.Event.StartsWith("PAYMENT_", StringComparison.Ordinal))
            return PaymentEventOutcomes.Ignored;

        var purchase = await _purchases.GetByGatewayPaymentIdAsync(paymentId)
            ?? await FindByReferenceAsync(evt.Payment?.ExternalReference, paymentId);

        if (purchase == null)
        {
            // Cobranca de assinatura sem compra: primeira cobranca ainda nao associada ou renovacao gerada pelo Asaas.
            if (string.IsNullOrWhiteSpace(evt.Payment?.Subscription)
                || evt.Event == AsaasWebhookEvents.PAYMENT_DELETED)
                return PaymentEventOutcomes.UnknownPayment;
            purchase = await _subscriptions.ResolveSubscriptionPurchaseAsync(evt.Event, evt.Payment!, cancellationToken);
            if (purchase == null)
                return PaymentEventOutcomes.UnknownPayment;
        }

        // Nunca confia so no corpo: a situacao e o valor vem do Asaas.
        var remote = await _asaas.GetPaymentAsync(paymentId, cancellationToken);
        if (remote != null && !string.Equals(remote.Id, paymentId, StringComparison.Ordinal))
            return PaymentEventOutcomes.UnknownPayment;

        return await _apply.SyncAsync(purchase, remote, evt.Event);
    }

    /// <summary>
    /// "purchase:{id}" de uma compra sem cobranca gravada (queda entre criar a cobranca e gravar o id): associa a
    /// cobranca a compra. Uma compra com outra cobranca nao e tocada.
    /// </summary>
    private async Task<AgentPurchase?> FindByReferenceAsync(string? externalReference, string paymentId)
    {
        if (string.IsNullOrWhiteSpace(externalReference)
            || !externalReference.StartsWith(PurchaseReferencePrefix, StringComparison.Ordinal)
            || !long.TryParse(externalReference[PurchaseReferencePrefix.Length..], out var purchaseId))
            return null;

        var purchase = await _purchases.GetByIdAsync(purchaseId);
        if (purchase == null)
            return null;
        if (!string.IsNullOrWhiteSpace(purchase.GatewayPaymentId))
            return string.Equals(purchase.GatewayPaymentId, paymentId, StringComparison.Ordinal) ? purchase : null;

        purchase.GatewayPaymentId = paymentId;
        await _purchases.UpdateAsync(purchase);
        _logger.LogInformation("Cobranca {PaymentId} associada a compra {PurchaseId} pelo externalReference.", paymentId, purchase.AgentPurchaseId);
        return purchase;
    }
}
