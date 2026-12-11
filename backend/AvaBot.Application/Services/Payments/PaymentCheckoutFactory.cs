using System.Globalization;
using Microsoft.Extensions.Logging;
using AvaBot.Application.Services.Email;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Asaas;
using AvaBot.Infra.Interfaces.AppServices;

namespace AvaBot.Application.Services.Payments;

/// <summary>
/// Monta o PaymentCheckoutInfo de uma compra (contracts/api.md). O QR Code do PIX e a linha digitavel do boleto
/// nao sao guardados: sao lidos do Asaas na hora, so enquanto a compra esta pendente (research R8).
/// </summary>
public class PaymentCheckoutFactory
{
    public const string PaidMessage = "Pagamento confirmado.";
    public const string PixPendingMessage = "Assim que o pagamento for confirmado, esta tela atualiza sozinha.";
    public const string BoletoPendingMessage = "A compensação leva até 3 dias úteis.";
    public const string CardPendingMessage = "Pagamento em análise. Assim que for confirmado, esta tela atualiza sozinha.";
    public const string ExpiredMessage = "Este pagamento expirou. Gere um novo.";
    public const string CanceledMessage = "Pagamento cancelado.";
    public const string RefundedMessage = "Pagamento estornado.";
    public const string ReviewMessage = "Pagamento em revisão. Fale com o suporte.";
    public const string NotChargedMessage = "Sem cobrança.";
    public const string DisplayUnavailableMessage = "Não foi possível carregar os dados do pagamento agora. Tente de novo em instantes.";

    private readonly IAsaasAppService _asaas;
    private readonly ILogger<PaymentCheckoutFactory> _logger;

    public PaymentCheckoutFactory(IAsaasAppService asaas, ILogger<PaymentCheckoutFactory> logger)
    {
        _asaas = asaas;
        _logger = logger;
    }

    /// <summary>
    /// Situacao, valor e resumo do cartao; com a compra pendente, o PIX ou o boleto lidos do Asaas.
    /// <paramref name="remote"/> evita reler a cobranca quando o chamador ja a tem (bankSlipUrl do boleto).
    /// </summary>
    public async Task<PaymentCheckoutInfo> BuildAsync(AgentPurchase purchase, AsaasPaymentInfo? remote = null,
        string? message = null, CancellationToken cancellationToken = default)
    {
        var info = new PaymentCheckoutInfo
        {
            PurchaseId = purchase.AgentPurchaseId,
            Status = purchase.PaymentStatus.ToKey(),
            Method = purchase.PaymentMethod?.ToKey(),
            Amount = purchase.Amount ?? 0m,
            Currency = purchase.Currency,
            Card = string.IsNullOrWhiteSpace(purchase.CardLast4) && string.IsNullOrWhiteSpace(purchase.CardBrand)
                ? null
                : new CardSummaryInfo { Brand = purchase.CardBrand, Last4 = purchase.CardLast4 },
            Message = message ?? DefaultMessage(purchase)
        };

        var canDisplay = purchase.PaymentStatus == PurchasePaymentStatus.Pending
            && !string.IsNullOrWhiteSpace(purchase.GatewayPaymentId)
            && _asaas.IsConfigured;
        if (!canDisplay)
            return info;

        try
        {
            if (purchase.PaymentMethod == PaymentMethod.Pix)
            {
                var qr = await _asaas.GetPixQrCodeAsync(purchase.GatewayPaymentId!, cancellationToken);
                info.Pix = new PixDisplayInfo
                {
                    QrCodeImage = qr.EncodedImage,
                    Payload = qr.Payload,
                    ExpiresAt = ParseAsaasDateTime(qr.ExpirationDate)
                };
            }
            else if (purchase.PaymentMethod == PaymentMethod.Boleto)
            {
                var boleto = await _asaas.GetBoletoAsync(purchase.GatewayPaymentId!, cancellationToken);
                var slipUrl = remote?.BankSlipUrl
                    ?? (await _asaas.GetPaymentAsync(purchase.GatewayPaymentId!, cancellationToken))?.BankSlipUrl;
                info.Boleto = new BoletoDisplayInfo
                {
                    IdentificationField = boleto.IdentificationField,
                    // Feature 038: o endereco do PDF fica no servidor; o painel baixa por GET purchases/{id}/boleto.
                    PdfAvailable = !string.IsNullOrEmpty(slipUrl),
                    DueDate = purchase.DueDate
                };
            }
        }
        catch (AsaasException ex)
        {
            _logger.LogWarning("Dados de exibicao da cobranca {PaymentId} (compra {PurchaseId}) indisponiveis: {Status}",
                purchase.GatewayPaymentId, purchase.AgentPurchaseId, (int?)ex.StatusCode);
            info.Message = DisplayUnavailableMessage;
        }

        return info;
    }

    public static string DefaultMessage(AgentPurchase purchase) => purchase.PaymentStatus switch
    {
        PurchasePaymentStatus.Paid => PaidMessage,
        PurchasePaymentStatus.Pending => purchase.PaymentMethod switch
        {
            PaymentMethod.Boleto => BoletoPendingMessage,
            PaymentMethod.CreditCard => CardPendingMessage,
            _ => PixPendingMessage
        },
        PurchasePaymentStatus.Refused => PaymentRefusedException.DefaultMessage,
        PurchasePaymentStatus.Expired => ExpiredMessage,
        PurchasePaymentStatus.Canceled => CanceledMessage,
        PurchasePaymentStatus.Refunded => RefundedMessage,
        PurchasePaymentStatus.Review => ReviewMessage,
        _ => NotChargedMessage
    };

    /// <summary>"2026-12-09 23:59:59" (horario de Brasilia, como o Asaas devolve) em UTC.</summary>
    internal static DateTime? ParseAsaasDateTime(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        var formats = new[] { "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd'T'HH:mm:ss", "yyyy-MM-dd" };
        return DateTime.TryParseExact(value.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local)
            ? DateTime.SpecifyKind(EmailFormatting.FromBrasilia(local), DateTimeKind.Utc)
            : null;
    }
}
