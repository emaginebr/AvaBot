using Microsoft.Extensions.Logging;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Application.Services.Payments;

/// <summary>Resultado do download do PDF do boleto (feature 038, contracts/api.md secao 1).</summary>
public enum BoletoDownloadStatus
{
    /// <summary>PDF baixado: Content e FileName preenchidos.</summary>
    Ok = 0,
    /// <summary>Compra inexistente ou o usuario nao e membro do agente (404, sem revelar ids).</summary>
    NotFound = 1,
    /// <summary>A compra nao e boleto ou nao tem cobranca (400).</summary>
    NoBoleto = 2,
    /// <summary>Pagamento desligado, cobranca sem PDF, falha, timeout, URL fora da lista ou arquivo invalido (503).</summary>
    Unavailable = 3
}

/// <summary>Resultado de <see cref="BoletoDownloadService.DownloadAsync"/>.</summary>
public sealed record BoletoDownloadResult(BoletoDownloadStatus Status, byte[]? Content = null, string? FileName = null)
{
    public static BoletoDownloadResult NotFound { get; } = new(BoletoDownloadStatus.NotFound);
    public static BoletoDownloadResult NoBoleto { get; } = new(BoletoDownloadStatus.NoBoleto);
    public static BoletoDownloadResult Unavailable { get; } = new(BoletoDownloadStatus.Unavailable);

    public static BoletoDownloadResult Ok(byte[] content, string fileName) => new(BoletoDownloadStatus.Ok, content, fileName);
}

/// <summary>
/// PDF do boleto entregue pela propria API (feature 038, research R1): o navegador nunca acessa o dominio do provedor
/// de pagamentos. Rele a cobranca (a URL do PDF e sempre a atual), baixa o arquivo pelo adaptador e devolve os bytes.
/// Nada e guardado. Os logs levam so o id da compra, o id da cobranca e o motivo, nunca a URL.
/// </summary>
public class BoletoDownloadService
{
    public const string NoBoletoMessage = "Esta compra não tem boleto.";
    public const string UnavailableMessage = "Boleto indisponível no momento. Tente de novo em instantes.";
    public const string UnavailableErrorCode = "boleto_unavailable";

    private readonly IAgentPurchaseRepository<AgentPurchase> _purchases;
    private readonly IAgentRepository<Agent> _agents;
    private readonly IAsaasAppService _asaas;
    private readonly ILogger<BoletoDownloadService> _logger;

    public BoletoDownloadService(
        IAgentPurchaseRepository<AgentPurchase> purchases,
        IAgentRepository<Agent> agents,
        IAsaasAppService asaas,
        ILogger<BoletoDownloadService> logger)
    {
        _purchases = purchases;
        _agents = agents;
        _asaas = asaas;
        _logger = logger;
    }

    public static string FileNameFor(long purchaseId) => $"boleto-{purchaseId}.pdf";

    /// <summary>PDF do boleto da compra. Qualquer membro do agente; quem nao e membro recebe NotFound.</summary>
    public async Task<BoletoDownloadResult> DownloadAsync(long purchaseId, long userId, CancellationToken cancellationToken = default)
    {
        var purchase = await _purchases.GetByIdAsync(purchaseId);
        if (purchase == null)
            return BoletoDownloadResult.NotFound;
        // Mesma checagem do PaymentQueryService: o agente so e encontrado para os membros dele.
        var agent = await _agents.GetByIdAsync(purchase.AgentId, userId);
        if (agent == null)
            return BoletoDownloadResult.NotFound;

        if (purchase.PaymentMethod != PaymentMethod.Boleto || string.IsNullOrWhiteSpace(purchase.GatewayPaymentId))
            return BoletoDownloadResult.NoBoleto;

        if (!_asaas.IsConfigured)
        {
            _logger.LogWarning("Boleto da compra {PurchaseId} indisponivel: pagamento desligado.", purchaseId);
            return BoletoDownloadResult.Unavailable;
        }

        try
        {
            var remote = await _asaas.GetPaymentAsync(purchase.GatewayPaymentId, cancellationToken);
            if (string.IsNullOrWhiteSpace(remote?.BankSlipUrl))
            {
                _logger.LogWarning("Boleto da compra {PurchaseId} (cobranca {PaymentId}) indisponivel: {Reason}.",
                    purchaseId, purchase.GatewayPaymentId, remote == null ? "cobranca nao encontrada" : "cobranca sem PDF");
                return BoletoDownloadResult.Unavailable;
            }

            var bytes = await _asaas.DownloadBankSlipAsync(remote.BankSlipUrl, cancellationToken);
            if (bytes == null)
            {
                _logger.LogWarning("Boleto da compra {PurchaseId} (cobranca {PaymentId}) indisponivel: arquivo recusado ou inexistente.",
                    purchaseId, purchase.GatewayPaymentId);
                return BoletoDownloadResult.Unavailable;
            }

            return BoletoDownloadResult.Ok(bytes, FileNameFor(purchaseId));
        }
        catch (AsaasException ex)
        {
            _logger.LogWarning("Boleto da compra {PurchaseId} (cobranca {PaymentId}) indisponivel: falha no provedor ({Status}).",
                purchaseId, purchase.GatewayPaymentId, (int?)ex.StatusCode);
            return BoletoDownloadResult.Unavailable;
        }
    }
}
