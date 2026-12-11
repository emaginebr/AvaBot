namespace AvaBot.Domain.Models;

/// <summary>
/// Aviso do provedor de pagamentos ja recebido (feature 032, research R7): a idempotencia e o indice unico em GatewayEventId. O
/// corpo do aviso nao e gravado (traz nome, CPF e email do pagador).
/// </summary>
public class PaymentEvent
{
    public long PaymentEventId { get; set; }
    /// <summary>Id do evento no provedor de pagamentos.</summary>
    public string GatewayEventId { get; set; } = string.Empty;
    /// <summary>Ex.: PAYMENT_RECEIVED.</summary>
    public string Event { get; set; } = string.Empty;
    public string? GatewayPaymentId { get; set; }
    /// <summary>applied, ignored, duplicate, unknown_payment, amount_mismatch ou error.</summary>
    public string Outcome { get; set; } = PaymentEventOutcomes.Received;
    public DateTime ReceivedAt { get; set; }
}

/// <summary>Resultados gravados em avabot_payment_events.</summary>
public static class PaymentEventOutcomes
{
    public const string Received = "received";
    public const string Applied = "applied";
    public const string Ignored = "ignored";
    public const string Duplicate = "duplicate";
    public const string UnknownPayment = "unknown_payment";
    public const string AmountMismatch = "amount_mismatch";
    public const string Error = "error";
}
