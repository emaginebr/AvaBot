using System.Text.Json.Serialization;

namespace AvaBot.DTO;

// Feature 032: pagamento de planos e tokens pelo provedor de pagamentos (contracts/api.md). Os dados do cartao so passam pela
// requisicao: as classes de cartao sobrescrevem ToString() com "***" e nunca sao gravadas, logadas ou devolvidas.

/// <summary>Forma de pagamento (research R5: sem debito). Valores novos entram no fim.</summary>
public enum PaymentMethod
{
    Pix = 1,
    Boleto = 2,
    CreditCard = 3
}

/// <summary>Situacao da assinatura do plano (data-model). Valores novos entram no fim.</summary>
public enum AgentSubscriptionStatus
{
    /// <summary>Criada, aguardando o primeiro pagamento.</summary>
    Pending = 1,
    Active = 2,
    Overdue = 3,
    Canceled = 4,
    /// <summary>Trocada por outra (upgrade confirmado).</summary>
    Replaced = 5,
    /// <summary>Primeiro pagamento recusado, expirado ou cancelado.</summary>
    Failed = 6
}

/// <summary>Valores do JSON dos enums de pagamento.</summary>
public static class PaymentEnumNames
{
    public const string Pix = "pix";
    public const string Boleto = "boleto";
    public const string CreditCard = "credit_card";

    public static string ToKey(this PaymentMethod method) => method switch
    {
        PaymentMethod.Pix => Pix,
        PaymentMethod.Boleto => Boleto,
        PaymentMethod.CreditCard => CreditCard,
        _ => method.ToString().ToLowerInvariant()
    };

    public static PaymentMethod? ParsePaymentMethod(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        Pix => PaymentMethod.Pix,
        Boleto => PaymentMethod.Boleto,
        CreditCard => PaymentMethod.CreditCard,
        _ => null
    };

    /// <summary>PIX, boleto, cartao de credito (textos dos emails).</summary>
    public static string Label(this PaymentMethod method) => method switch
    {
        PaymentMethod.Pix => "PIX",
        PaymentMethod.Boleto => "boleto",
        PaymentMethod.CreditCard => "cartão de crédito",
        _ => method.ToString()
    };

    public static string ToKey(this AgentSubscriptionStatus status) => status switch
    {
        AgentSubscriptionStatus.Pending => "pending",
        AgentSubscriptionStatus.Active => "active",
        AgentSubscriptionStatus.Overdue => "overdue",
        AgentSubscriptionStatus.Canceled => "canceled",
        AgentSubscriptionStatus.Replaced => "replaced",
        AgentSubscriptionStatus.Failed => "failed",
        _ => status.ToString().ToLowerInvariant()
    };

    public static AgentSubscriptionStatus? ParseSubscriptionStatus(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "pending" => AgentSubscriptionStatus.Pending,
        "active" => AgentSubscriptionStatus.Active,
        "overdue" => AgentSubscriptionStatus.Overdue,
        "canceled" => AgentSubscriptionStatus.Canceled,
        "replaced" => AgentSubscriptionStatus.Replaced,
        "failed" => AgentSubscriptionStatus.Failed,
        _ => null
    };
}

/// <summary>Corpo de pagamento comum (contracts/api.md).</summary>
public class PaymentInfo
{
    /// <summary>pix | boleto | credit_card.</summary>
    [JsonPropertyName("method")]
    public string? Method { get; set; }

    /// <summary>Obrigatorio so se o usuario ainda nao tiver um guardado.</summary>
    [JsonPropertyName("cpfCnpj")]
    public string? CpfCnpj { get; set; }

    /// <summary>So em credit_card.</summary>
    [JsonPropertyName("creditCard")]
    public CreditCardInfo? CreditCard { get; set; }

    /// <summary>So em credit_card.</summary>
    [JsonPropertyName("creditCardHolder")]
    public CreditCardHolderInfo? CreditCardHolder { get; set; }

    /// <summary>
    /// Feature 034: salvar o cartao para as proximas compras (consentimento explicito). So com credit_card e cartao
    /// aberto. O cartao so e salvo se o pagamento for aprovado.
    /// </summary>
    [JsonPropertyName("saveCard")]
    public bool SaveCard { get; set; }

    /// <summary>Feature 034: pagar com o cartao salvo da conta. Com true, creditCard e creditCardHolder vazios.</summary>
    [JsonPropertyName("useSavedCard")]
    public bool UseSavedCard { get; set; }

    public override string ToString() => $"PaymentInfo({Method}, saveCard={SaveCard}, useSavedCard={UseSavedCard})";
}

/// <summary>Cartao (numero, nome, validade e CCV). Nunca gravado, logado nem devolvido.</summary>
public sealed class CreditCardInfo
{
    [JsonPropertyName("holderName")]
    public string? HolderName { get; set; }

    [JsonPropertyName("number")]
    public string? Number { get; set; }

    /// <summary>01 a 12.</summary>
    [JsonPropertyName("expiryMonth")]
    public string? ExpiryMonth { get; set; }

    /// <summary>4 digitos (2 tambem sao aceitos).</summary>
    [JsonPropertyName("expiryYear")]
    public string? ExpiryYear { get; set; }

    [JsonPropertyName("ccv")]
    public string? Ccv { get; set; }

    public override string ToString() => "***";
}

/// <summary>Titular do cartao. Vai em cada pagamento com cartao e nao e guardado (research R11).</summary>
public sealed class CreditCardHolderInfo
{
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("email")]
    public string? Email { get; set; }

    [JsonPropertyName("cpfCnpj")]
    public string? CpfCnpj { get; set; }

    [JsonPropertyName("postalCode")]
    public string? PostalCode { get; set; }

    [JsonPropertyName("addressNumber")]
    public string? AddressNumber { get; set; }

    [JsonPropertyName("phone")]
    public string? Phone { get; set; }

    public override string ToString() => "***";
}

/// <summary>POST agents/{id}/token-packs (feature 032).</summary>
public class TokenPackPurchaseInfo : TokenPackInsertInfo
{
    [JsonPropertyName("payment")]
    public PaymentInfo? Payment { get; set; }

    public override string ToString() => $"TokenPackPurchaseInfo({Tokens})";
}

/// <summary>Resposta de pagamento (contracts/api.md).</summary>
public class PaymentCheckoutInfo
{
    [JsonPropertyName("purchaseId")]
    public long PurchaseId { get; set; }

    /// <summary>pending | paid | refused | expired | canceled | refunded | review.</summary>
    [JsonPropertyName("status")]
    public string Status { get; set; } = "pending";

    /// <summary>pix | boleto | credit_card.</summary>
    [JsonPropertyName("method")]
    public string? Method { get; set; }

    [JsonPropertyName("amount")]
    public decimal Amount { get; set; }

    [JsonPropertyName("currency")]
    public string Currency { get; set; } = PurchaseEnumNames.DefaultCurrency;

    [JsonPropertyName("pix")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PixDisplayInfo? Pix { get; set; }

    [JsonPropertyName("boleto")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BoletoDisplayInfo? Boleto { get; set; }

    [JsonPropertyName("card")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CardSummaryInfo? Card { get; set; }

    [JsonPropertyName("message")]
    public string? Message { get; set; }

    /// <summary>
    /// Feature 034: nulo sem saveCard; true se o cartao foi salvo; false se nao foi possivel salva-lo (a compra
    /// seguiu normalmente).
    /// </summary>
    [JsonPropertyName("cardSaved")]
    public bool? CardSaved { get; set; }

    /// <summary>Feature 034: mensagem do resultado de salvar o cartao; nulo sem saveCard.</summary>
    [JsonPropertyName("cardSavedMessage")]
    public string? CardSavedMessage { get; set; }
}

public class PixDisplayInfo
{
    /// <summary>PNG em base64.</summary>
    [JsonPropertyName("qrCodeImage")]
    public string? QrCodeImage { get; set; }

    /// <summary>PIX copia e cola.</summary>
    [JsonPropertyName("payload")]
    public string? Payload { get; set; }

    [JsonPropertyName("expiresAt")]
    public DateTime? ExpiresAt { get; set; }
}

public class BoletoDisplayInfo
{
    /// <summary>Linha digitavel.</summary>
    [JsonPropertyName("identificationField")]
    public string? IdentificationField { get; set; }

    /// <summary>Ha PDF para baixar em GET purchases/{id}/boleto.</summary>
    [JsonPropertyName("pdfAvailable")]
    public bool PdfAvailable { get; set; }

    [JsonPropertyName("dueDate")]
    public DateOnly? DueDate { get; set; }
}

/// <summary>So a bandeira e os 4 ultimos digitos.</summary>
public class CardSummaryInfo
{
    [JsonPropertyName("brand")]
    public string? Brand { get; set; }

    [JsonPropertyName("last4")]
    public string? Last4 { get; set; }

    /// <summary>Feature 034, so na troca do cartao da assinatura: nulo sem saveCard (omitido no JSON).</summary>
    [JsonPropertyName("cardSaved")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? CardSaved { get; set; }

    /// <summary>Feature 034, so na troca do cartao da assinatura: nulo sem saveCard (omitido no JSON).</summary>
    [JsonPropertyName("cardSavedMessage")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CardSavedMessage { get; set; }
}

/// <summary>
/// GET me/saved-card (feature 034): so a bandeira, o final e a data em que foi salvo. O token nunca sai da API.
/// </summary>
public class SavedCardInfo
{
    [JsonPropertyName("brand")]
    public string Brand { get; set; } = string.Empty;

    [JsonPropertyName("last4")]
    public string Last4 { get; set; } = string.Empty;

    [JsonPropertyName("createdAt")]
    public DateTime CreatedAt { get; set; }
}

/// <summary>Preco de um pacote de tokens (research R3).</summary>
public class TokenPackPriceInfo
{
    [JsonPropertyName("tokens")]
    public long Tokens { get; set; }

    [JsonPropertyName("priceUsd")]
    public decimal PriceUsd { get; set; }

    [JsonPropertyName("priceBrl")]
    public decimal PriceBrl { get; set; }

    [JsonPropertyName("available")]
    public bool Available { get; set; }

    [JsonPropertyName("unavailableReason")]
    public string? UnavailableReason { get; set; }
}

/// <summary>Pagamento ligado e formas aceitas (GET /plans).</summary>
public class PaymentsAvailabilityInfo
{
    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; }

    [JsonPropertyName("methods")]
    public List<string> Methods { get; set; } = new();

    [JsonPropertyName("minimumChargeBrl")]
    public decimal MinimumChargeBrl { get; set; }
}

/// <summary>GET/PUT me/billing-profile: CPF/CNPJ sempre mascarado.</summary>
public class BillingProfileInfo
{
    [JsonPropertyName("cpfCnpj")]
    public string? CpfCnpj { get; set; }

    [JsonPropertyName("hasCpfCnpj")]
    public bool HasCpfCnpj { get; set; }
}

public class BillingProfileUpdateInfo
{
    [JsonPropertyName("cpfCnpj")]
    public string? CpfCnpj { get; set; }

    public override string ToString() => "BillingProfileUpdateInfo(***)";
}

/// <summary>GET agents/{id}/subscription (contracts/api.md).</summary>
public class AgentSubscriptionInfo
{
    /// <summary>none | pending | active | overdue | canceled.</summary>
    [JsonPropertyName("status")]
    public string Status { get; set; } = "none";

    [JsonPropertyName("planKey")]
    public string? PlanKey { get; set; }

    [JsonPropertyName("planName")]
    public string? PlanName { get; set; }

    [JsonPropertyName("billingCycle")]
    public string? BillingCycle { get; set; }

    [JsonPropertyName("value")]
    public decimal? Value { get; set; }

    [JsonPropertyName("method")]
    public string? Method { get; set; }

    [JsonPropertyName("card")]
    public CardSummaryInfo? Card { get; set; }

    [JsonPropertyName("nextDueDate")]
    public DateOnly? NextDueDate { get; set; }

    [JsonPropertyName("endsAt")]
    public DateTime? EndsAt { get; set; }

    [JsonPropertyName("scheduledPlanKey")]
    public string? ScheduledPlanKey { get; set; }

    [JsonPropertyName("scheduledPlanName")]
    public string? ScheduledPlanName { get; set; }

    [JsonPropertyName("scheduledBillingCycle")]
    public string? ScheduledBillingCycle { get; set; }

    /// <summary>
    /// Compra pendente da assinatura: a primeira cobranca de uma assinatura pendente (upgrade em andamento) ou a
    /// renovacao a pagar. E o mesmo id de GET purchases/{id}/payment.
    /// </summary>
    [JsonPropertyName("pendingPurchaseId")]
    public long? PendingPurchaseId { get; set; }

    /// <summary>Vencimento da cobranca em atraso (so com status overdue).</summary>
    [JsonPropertyName("overdueSince")]
    public DateOnly? OverdueSince { get; set; }

    /// <summary>
    /// Feature 033 (research R4): plano pago vencido sem pagamento (substitui a tolerancia graceEndsAt da feature
    /// 032). O agente para em todos os canais ate o pagamento.
    /// </summary>
    [JsonPropertyName("frozen")]
    public bool Frozen { get; set; }

    /// <summary>Feature 035: renovacao paga aguardando o fim do periodo: quando passa a valer (nulo sem ela).</summary>
    [JsonPropertyName("pendingApplyAt")]
    public DateTime? PendingApplyAt { get; set; }

    /// <summary>Feature 035: nome do plano da renovacao paga aguardando.</summary>
    [JsonPropertyName("pendingPlanName")]
    public string? PendingPlanName { get; set; }
}

/// <summary>Dados do 409 de POST agents/{id}/subscription: assinatura pendente ou recursos que seriam desligados.</summary>
public class SubscriptionConflictInfo
{
    [JsonPropertyName("pendingPurchaseId")]
    public long? PendingPurchaseId { get; set; }

    [JsonPropertyName("lostFeatures")]
    public List<string> LostFeatures { get; set; } = new();
}

/// <summary>Resposta de PUT agents/{id}/subscription/card: so a bandeira e o final.</summary>
public class SubscriptionCardResultInfo
{
    [JsonPropertyName("card")]
    public CardSummaryInfo Card { get; set; } = new();
}

/// <summary>POST agents/{id}/subscription.</summary>
public class SubscriptionCheckoutInfo
{
    [JsonPropertyName("planKey")]
    public string? PlanKey { get; set; }

    /// <summary>monthly | annual.</summary>
    [JsonPropertyName("billingCycle")]
    public string? BillingCycle { get; set; }

    /// <summary>Obrigatorio quando a troca desliga recursos em uso (feature 028).</summary>
    [JsonPropertyName("confirm")]
    public bool Confirm { get; set; }

    [JsonPropertyName("payment")]
    public PaymentInfo? Payment { get; set; }

    public override string ToString() => $"SubscriptionCheckoutInfo({PlanKey}, {BillingCycle})";
}

/// <summary>PUT agents/{id}/subscription/card.</summary>
public class SubscriptionCardUpdateInfo
{
    [JsonPropertyName("creditCard")]
    public CreditCardInfo? CreditCard { get; set; }

    [JsonPropertyName("creditCardHolder")]
    public CreditCardHolderInfo? CreditCardHolder { get; set; }

    /// <summary>Feature 034: salvar o novo cartao (so com cartao aberto); salvo quando a troca da certo.</summary>
    [JsonPropertyName("saveCard")]
    public bool SaveCard { get; set; }

    /// <summary>Feature 034: usar o cartao salvo na assinatura. Com true, creditCard e creditCardHolder vazios.</summary>
    [JsonPropertyName("useSavedCard")]
    public bool UseSavedCard { get; set; }

    public override string ToString() => $"SubscriptionCardUpdateInfo(***, saveCard={SaveCard}, useSavedCard={UseSavedCard})";
}
