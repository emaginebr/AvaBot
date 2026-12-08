using AvaBot.DTO;

namespace AvaBot.Application.Services.Email;

/// <summary>
/// Frase de pagamento dos emails de troca de plano e de compra de tokens (feature 032, research R12): substitui
/// a frase fixa da feature 031. Do cartao, so a bandeira e o final.
/// </summary>
public static class PaymentNotes
{
    /// <summary>Sem cobranca (downgrade, cancelamento, compras antigas).</summary>
    public const string NoCharge = "Nenhuma cobrança foi feita.";

    /// <summary>
    /// "Pagamento confirmado por PIX em 08/12/2026 15:30.", "Pagamento confirmado por boleto em …" ou
    /// "Pagamento confirmado no cartão VISA final 1234 em …".
    /// </summary>
    public static string Confirmed(PaymentMethod? method, string? cardBrand, string? cardLast4, DateTime paidAtUtc)
    {
        var when = EmailFormatting.FormatDateTimeCompact(paidAtUtc);
        return method switch
        {
            PaymentMethod.Pix => $"Pagamento confirmado por PIX em {when}.",
            PaymentMethod.Boleto => $"Pagamento confirmado por boleto em {when}.",
            PaymentMethod.CreditCard => $"Pagamento confirmado no {CardLabel(cardBrand, cardLast4)} em {when}.",
            _ => $"Pagamento confirmado em {when}."
        };
    }

    /// <summary>
    /// Cancelamento da assinatura (T041): "Assinatura cancelada. O plano Business continua até 08/01/2027; depois o
    /// agente passa para o Gratuito. Nenhuma nova cobrança será feita."
    /// </summary>
    public static string SubscriptionCanceled(string planName, DateTime endsAtUtc)
    {
        var date = EmailFormatting.ToBrasilia(endsAtUtc).ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture);
        return $"Assinatura cancelada. O plano {planName} continua até {date}; depois o agente passa para o Gratuito. Nenhuma nova cobrança será feita.";
    }

    private static string CardLabel(string? brand, string? last4)
    {
        var label = "cartão";
        if (!string.IsNullOrWhiteSpace(brand))
            label += " " + brand.Trim().ToUpperInvariant();
        if (!string.IsNullOrWhiteSpace(last4))
            label += " final " + last4.Trim();
        return label;
    }
}
