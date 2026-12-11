using Microsoft.Extensions.Logging;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Asaas;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Application.Services.Payments;

/// <summary>
/// Tela de pagamento (feature 032, T020, research R8): situacao da compra para os membros do agente e
/// cancelamento pelo dono. A situacao vem do banco (aviso ou conciliacao); com a compra pendente ha mais de 1
/// minuto, consulta o Asaas, no maximo uma vez a cada 30 segundos por compra.
/// </summary>
public class PaymentQueryService
{
    public const string PurchaseNotFoundMessage = "Compra não encontrada";
    public const string OnlyPendingMessage = "Só é possível cancelar um pagamento pendente.";
    public const string RenewalCancelMessage = "A cobrança de renovação é cancelada pela assinatura.";
    public const string AlreadyPaidMessage = "O pagamento já foi confirmado.";
    public static readonly TimeSpan RefreshAfter = TimeSpan.FromMinutes(1);
    public static readonly TimeSpan RefreshThrottle = TimeSpan.FromSeconds(30);

    private readonly IAgentPurchaseRepository<AgentPurchase> _purchases;
    private readonly IAgentRepository<Agent> _agents;
    private readonly IAsaasAppService _asaas;
    private readonly PaymentApplyService _apply;
    private readonly PaymentCheckoutFactory _checkout;
    private readonly TimeProvider _time;
    private readonly ILogger<PaymentQueryService> _logger;

    public PaymentQueryService(
        IAgentPurchaseRepository<AgentPurchase> purchases,
        IAgentRepository<Agent> agents,
        IAsaasAppService asaas,
        PaymentApplyService apply,
        PaymentCheckoutFactory checkout,
        TimeProvider time,
        ILogger<PaymentQueryService> logger)
    {
        _purchases = purchases;
        _agents = agents;
        _asaas = asaas;
        _apply = apply;
        _checkout = checkout;
        _time = time;
        _logger = logger;
    }

    /// <summary>Pagamento da compra. Qualquer membro do agente; quem nao e membro recebe KeyNotFoundException (404).</summary>
    public async Task<PaymentCheckoutInfo> GetAsync(long purchaseId, long userId, CancellationToken cancellationToken = default)
    {
        var (purchase, _) = await LoadAsync(purchaseId, userId);
        var now = _time.GetUtcNow().UtcDateTime;

        AsaasPaymentInfo? remote = null;
        if (ShouldRefresh(purchase, now))
        {
            purchase.StatusCheckedAt = now;
            await _purchases.UpdateAsync(purchase);
            try
            {
                remote = await _asaas.GetPaymentAsync(purchase.GatewayPaymentId!, cancellationToken);
                await _apply.SyncAsync(purchase, remote);
            }
            catch (AsaasException ex)
            {
                _logger.LogWarning("Consulta da cobranca {PaymentId} (compra {PurchaseId}) falhou: {Status}",
                    purchase.GatewayPaymentId, purchase.AgentPurchaseId, (int?)ex.StatusCode);
            }
        }

        return await _checkout.BuildAsync(purchase, remote, cancellationToken: cancellationToken);
    }

    /// <summary>
    /// Cancela uma compra pendente: apaga a cobranca no Asaas e marca Canceled. So o dono. Se o pagamento ja foi
    /// confirmado, aplica e devolve a compra paga.
    /// </summary>
    public async Task<PaymentCheckoutInfo> CancelAsync(long purchaseId, long userId, CancellationToken cancellationToken = default)
    {
        var (purchase, agent) = await LoadAsync(purchaseId, userId);
        if (agent.OwnerUserId != userId)
            throw new AgentOwnerRequiredException(AgentOwnerRequiredException.OwnerOnlyMessage);
        if (purchase.PaymentStatus != PurchasePaymentStatus.Pending)
            throw new InvalidOperationException(OnlyPendingMessage);
        if (purchase.Type == PurchaseType.Renewal)
            throw new InvalidOperationException(RenewalCancelMessage);

        if (!string.IsNullOrWhiteSpace(purchase.GatewayPaymentId))
        {
            if (!_asaas.IsConfigured)
                throw new PaymentUnavailableException();
            try
            {
                var remote = await _asaas.GetPaymentAsync(purchase.GatewayPaymentId, cancellationToken);
                if (remote != null && AsaasPaymentStatus.IsPaid(remote.Status))
                {
                    await _apply.SyncAsync(purchase, remote);
                    return await _checkout.BuildAsync(purchase, remote, AlreadyPaidMessage, cancellationToken);
                }
                if (remote != null && !remote.Deleted)
                    await _asaas.DeletePaymentAsync(purchase.GatewayPaymentId, cancellationToken);
            }
            catch (AsaasException ex)
            {
                _logger.LogWarning("Cancelamento da cobranca {PaymentId} (compra {PurchaseId}) falhou: {Status}",
                    purchase.GatewayPaymentId, purchase.AgentPurchaseId, (int?)ex.StatusCode);
                throw new PaymentUnavailableException();
            }
        }

        await _apply.MarkAsync(purchase, PurchasePaymentStatus.Canceled);
        _logger.LogInformation("Compra {PurchaseId} cancelada pelo usuario {UserId}.", purchase.AgentPurchaseId, userId);
        return await _checkout.BuildAsync(purchase, cancellationToken: cancellationToken);
    }

    private bool ShouldRefresh(AgentPurchase purchase, DateTime now) =>
        purchase.PaymentStatus == PurchasePaymentStatus.Pending
        && !string.IsNullOrWhiteSpace(purchase.GatewayPaymentId)
        && _asaas.IsConfigured
        && now - purchase.CreatedAt >= RefreshAfter
        && (purchase.StatusCheckedAt == null || now - purchase.StatusCheckedAt.Value >= RefreshThrottle);

    private async Task<(AgentPurchase Purchase, Agent Agent)> LoadAsync(long purchaseId, long userId)
    {
        var purchase = await _purchases.GetByIdAsync(purchaseId)
            ?? throw new KeyNotFoundException(PurchaseNotFoundMessage);
        // Mesmo 404 para compra inexistente e para quem nao e membro (nao revela ids).
        var agent = await _agents.GetByIdAsync(purchase.AgentId, userId)
            ?? throw new KeyNotFoundException(PurchaseNotFoundMessage);
        return (purchase, agent);
    }
}
