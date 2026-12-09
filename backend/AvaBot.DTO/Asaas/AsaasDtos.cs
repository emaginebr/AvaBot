using System.Text.Json.Serialization;

namespace AvaBot.DTO.Asaas;

// Feature 032: DTOs da API REST v3 do Asaas (skill dotnet-asaas, secao 2). JSON camelCase; nulos nao sao
// enviados. Os objetos de cartao sobrescrevem ToString() para nunca aparecerem num log ou numa excecao.

public static class AsaasBillingType
{
    public const string PIX = "PIX";
    public const string BOLETO = "BOLETO";
    public const string CREDIT_CARD = "CREDIT_CARD";
}

public static class AsaasCycle
{
    public const string MONTHLY = "MONTHLY";
    public const string YEARLY = "YEARLY";
}

public static class AsaasPaymentStatus
{
    public const string PENDING = "PENDING";
    public const string AWAITING_RISK_ANALYSIS = "AWAITING_RISK_ANALYSIS";
    public const string CONFIRMED = "CONFIRMED";
    public const string RECEIVED = "RECEIVED";
    public const string RECEIVED_IN_CASH = "RECEIVED_IN_CASH";
    public const string OVERDUE = "OVERDUE";
    public const string REFUND_REQUESTED = "REFUND_REQUESTED";
    public const string REFUND_IN_PROGRESS = "REFUND_IN_PROGRESS";
    public const string REFUNDED = "REFUNDED";
    public const string CHARGEBACK_REQUESTED = "CHARGEBACK_REQUESTED";
    public const string CHARGEBACK_DISPUTE = "CHARGEBACK_DISPUTE";

    /// <summary>Pago para o produto: cartao confirmado ou dinheiro recebido.</summary>
    public static bool IsPaid(string? status) => status is CONFIRMED or RECEIVED or RECEIVED_IN_CASH;

    /// <summary>Estornado ou contestado (research R7): reverte o que foi liberado.</summary>
    public static bool IsReversed(string? status) => status is REFUNDED or CHARGEBACK_REQUESTED or CHARGEBACK_DISPUTE;
}

/// <summary>Eventos de cobranca tratados (research R7).</summary>
public static class AsaasWebhookEvents
{
    public const string PAYMENT_CREATED = "PAYMENT_CREATED";
    public const string PAYMENT_CONFIRMED = "PAYMENT_CONFIRMED";
    public const string PAYMENT_RECEIVED = "PAYMENT_RECEIVED";
    public const string PAYMENT_OVERDUE = "PAYMENT_OVERDUE";
    public const string PAYMENT_DELETED = "PAYMENT_DELETED";
    public const string PAYMENT_REFUNDED = "PAYMENT_REFUNDED";
    public const string PAYMENT_CHARGEBACK_REQUESTED = "PAYMENT_CHARGEBACK_REQUESTED";
    public const string PAYMENT_CREDIT_CARD_CAPTURE_REFUSED = "PAYMENT_CREDIT_CARD_CAPTURE_REFUSED";
    public const string PAYMENT_REPROVED_BY_RISK_ANALYSIS = "PAYMENT_REPROVED_BY_RISK_ANALYSIS";

    public static bool IsRefusal(string? evt) => evt is PAYMENT_CREDIT_CARD_CAPTURE_REFUSED or PAYMENT_REPROVED_BY_RISK_ANALYSIS;
}

public class AsaasCustomerRequest
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>So digitos.</summary>
    [JsonPropertyName("cpfCnpj")]
    public string CpfCnpj { get; set; } = string.Empty;

    [JsonPropertyName("email")]
    public string? Email { get; set; }

    /// <summary>Id do usuario no AvaBot ("user:{id}").</summary>
    [JsonPropertyName("externalReference")]
    public string? ExternalReference { get; set; }

    /// <summary>true: o Asaas nao avisa o pagador; quem avisa e o AvaBot (research R6).</summary>
    [JsonPropertyName("notificationDisabled")]
    public bool? NotificationDisabled { get; set; }

    public override string ToString() => "***";
}

public class AsaasCustomerInfo
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("deleted")]
    public bool Deleted { get; set; }
}

public class AsaasListResponse<T>
{
    [JsonPropertyName("hasMore")]
    public bool HasMore { get; set; }

    [JsonPropertyName("totalCount")]
    public int TotalCount { get; set; }

    [JsonPropertyName("data")]
    public List<T> Data { get; set; } = new();
}

/// <summary>Cartao enviado ao Asaas. Nunca gravado, logado nem devolvido.</summary>
public sealed class AsaasCreditCardInfo
{
    [JsonPropertyName("holderName")]
    public string HolderName { get; set; } = string.Empty;

    [JsonPropertyName("number")]
    public string Number { get; set; } = string.Empty;

    [JsonPropertyName("expiryMonth")]
    public string ExpiryMonth { get; set; } = string.Empty;

    /// <summary>4 digitos.</summary>
    [JsonPropertyName("expiryYear")]
    public string ExpiryYear { get; set; } = string.Empty;

    [JsonPropertyName("ccv")]
    public string Ccv { get; set; } = string.Empty;

    public override string ToString() => "***";
}

/// <summary>Titular do cartao. Nunca gravado nem logado.</summary>
public sealed class AsaasCreditCardHolderInfo
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("email")]
    public string Email { get; set; } = string.Empty;

    [JsonPropertyName("cpfCnpj")]
    public string CpfCnpj { get; set; } = string.Empty;

    [JsonPropertyName("postalCode")]
    public string PostalCode { get; set; } = string.Empty;

    [JsonPropertyName("addressNumber")]
    public string AddressNumber { get; set; } = string.Empty;

    [JsonPropertyName("phone")]
    public string? Phone { get; set; }

    [JsonPropertyName("mobilePhone")]
    public string? MobilePhone { get; set; }

    public override string ToString() => "***";
}

public class AsaasPaymentRequest
{
    [JsonPropertyName("customer")]
    public string Customer { get; set; } = string.Empty;

    [JsonPropertyName("billingType")]
    public string BillingType { get; set; } = AsaasBillingType.PIX;

    [JsonPropertyName("value")]
    public decimal Value { get; set; }

    /// <summary>yyyy-MM-dd.</summary>
    [JsonPropertyName("dueDate")]
    public string DueDate { get; set; } = string.Empty;

    [JsonPropertyName("description")]
    public string? Description { get; set; }

    /// <summary>"purchase:{id}": e como o aviso volta para a compra.</summary>
    [JsonPropertyName("externalReference")]
    public string? ExternalReference { get; set; }

    [JsonPropertyName("creditCard")]
    public AsaasCreditCardInfo? CreditCard { get; set; }

    [JsonPropertyName("creditCardHolderInfo")]
    public AsaasCreditCardHolderInfo? CreditCardHolderInfo { get; set; }

    /// <summary>Feature 034: token do cartao salvo, no lugar de creditCard + creditCardHolderInfo. Nunca logado.</summary>
    [JsonPropertyName("creditCardToken")]
    public string? CreditCardToken { get; set; }

    /// <summary>IP do comprador: obrigatorio no cartao.</summary>
    [JsonPropertyName("remoteIp")]
    public string? RemoteIp { get; set; }

    public override string ToString() => $"AsaasPaymentRequest({BillingType}, creditCardToken={AsaasTokenMask.Mask(CreditCardToken)})";
}

/// <summary>Mascara do creditCardToken nos ToString() (feature 034, research R6).</summary>
public static class AsaasTokenMask
{
    public static string Mask(string? token) => string.IsNullOrEmpty(token) ? "-" : "***";
}

/// <summary>
/// POST creditCard/tokenizeCreditCard (feature 034, research R1): gera o token do cartao para o cliente. Nunca
/// gravado, logado nem devolvido.
/// </summary>
public sealed class AsaasTokenizeRequest
{
    [JsonPropertyName("customer")]
    public string Customer { get; set; } = string.Empty;

    [JsonPropertyName("creditCard")]
    public AsaasCreditCardInfo? CreditCard { get; set; }

    [JsonPropertyName("creditCardHolderInfo")]
    public AsaasCreditCardHolderInfo? CreditCardHolderInfo { get; set; }

    /// <summary>IP do comprador: obrigatorio.</summary>
    [JsonPropertyName("remoteIp")]
    public string? RemoteIp { get; set; }

    public override string ToString() => "AsaasTokenizeRequest(***)";
}

/// <summary>
/// Resposta da tokenizacao: o final, a bandeira e o token. O token so e gravado cifrado (ISecretProtector) e nunca
/// aparece em log, excecao ou resposta da API.
/// </summary>
public sealed class AsaasTokenizeResult
{
    /// <summary>Ultimos 4 digitos.</summary>
    [JsonPropertyName("creditCardNumber")]
    public string? CreditCardNumber { get; set; }

    [JsonPropertyName("creditCardBrand")]
    public string? CreditCardBrand { get; set; }

    [JsonPropertyName("creditCardToken")]
    public string? CreditCardToken { get; set; }

    public override string ToString() => $"AsaasTokenizeResult({CreditCardBrand}, creditCardToken={AsaasTokenMask.Mask(CreditCardToken)})";
}

/// <summary>
/// Resultado do cartao devolvido pelo Asaas nas cobrancas e assinaturas. So a bandeira e o final: o creditCardToken
/// da resposta nao e lido de proposito. O token do cartao salvo (feature 034) vem so da tokenizacao
/// (AsaasTokenizeResult, research R1).
/// </summary>
public class AsaasCreditCardResult
{
    /// <summary>Ultimos 4 digitos.</summary>
    [JsonPropertyName("creditCardNumber")]
    public string? CreditCardNumber { get; set; }

    [JsonPropertyName("creditCardBrand")]
    public string? CreditCardBrand { get; set; }
}

public class AsaasPaymentInfo
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("customer")]
    public string? Customer { get; set; }

    [JsonPropertyName("subscription")]
    public string? Subscription { get; set; }

    [JsonPropertyName("billingType")]
    public string? BillingType { get; set; }

    [JsonPropertyName("status")]
    public string? Status { get; set; }

    [JsonPropertyName("value")]
    public decimal Value { get; set; }

    [JsonPropertyName("dueDate")]
    public string? DueDate { get; set; }

    [JsonPropertyName("paymentDate")]
    public string? PaymentDate { get; set; }

    [JsonPropertyName("confirmedDate")]
    public string? ConfirmedDate { get; set; }

    [JsonPropertyName("externalReference")]
    public string? ExternalReference { get; set; }

    /// <summary>PDF do boleto (para baixar; nao e uma pagina de pagamento).</summary>
    [JsonPropertyName("bankSlipUrl")]
    public string? BankSlipUrl { get; set; }

    [JsonPropertyName("creditCard")]
    public AsaasCreditCardResult? CreditCard { get; set; }

    [JsonPropertyName("deleted")]
    public bool Deleted { get; set; }
}

public class AsaasPixQrCodeInfo
{
    /// <summary>PNG em base64.</summary>
    [JsonPropertyName("encodedImage")]
    public string? EncodedImage { get; set; }

    /// <summary>PIX copia e cola.</summary>
    [JsonPropertyName("payload")]
    public string? Payload { get; set; }

    [JsonPropertyName("expirationDate")]
    public string? ExpirationDate { get; set; }
}

public class AsaasBoletoInfo
{
    /// <summary>Linha digitavel.</summary>
    [JsonPropertyName("identificationField")]
    public string? IdentificationField { get; set; }

    [JsonPropertyName("nossoNumero")]
    public string? NossoNumero { get; set; }

    [JsonPropertyName("barCode")]
    public string? BarCode { get; set; }
}

public class AsaasSubscriptionRequest
{
    [JsonPropertyName("customer")]
    public string Customer { get; set; } = string.Empty;

    [JsonPropertyName("billingType")]
    public string BillingType { get; set; } = AsaasBillingType.CREDIT_CARD;

    [JsonPropertyName("value")]
    public decimal Value { get; set; }

    /// <summary>yyyy-MM-dd da primeira cobranca.</summary>
    [JsonPropertyName("nextDueDate")]
    public string NextDueDate { get; set; } = string.Empty;

    /// <summary>MONTHLY ou YEARLY.</summary>
    [JsonPropertyName("cycle")]
    public string Cycle { get; set; } = AsaasCycle.MONTHLY;

    [JsonPropertyName("description")]
    public string? Description { get; set; }

    /// <summary>"agent-subscription:{id}".</summary>
    [JsonPropertyName("externalReference")]
    public string? ExternalReference { get; set; }

    [JsonPropertyName("creditCard")]
    public AsaasCreditCardInfo? CreditCard { get; set; }

    [JsonPropertyName("creditCardHolderInfo")]
    public AsaasCreditCardHolderInfo? CreditCardHolderInfo { get; set; }

    /// <summary>Feature 034: token do cartao salvo, no lugar de creditCard + creditCardHolderInfo. Nunca logado.</summary>
    [JsonPropertyName("creditCardToken")]
    public string? CreditCardToken { get; set; }

    [JsonPropertyName("remoteIp")]
    public string? RemoteIp { get; set; }

    public override string ToString() => $"AsaasSubscriptionRequest({BillingType}, creditCardToken={AsaasTokenMask.Mask(CreditCardToken)})";
}

/// <summary>PUT subscriptions/{id}: valor, ciclo e se as cobrancas ja geradas mudam junto.</summary>
public class AsaasSubscriptionUpdateRequest
{
    [JsonPropertyName("value")]
    public decimal? Value { get; set; }

    [JsonPropertyName("cycle")]
    public string? Cycle { get; set; }

    [JsonPropertyName("billingType")]
    public string? BillingType { get; set; }

    [JsonPropertyName("nextDueDate")]
    public string? NextDueDate { get; set; }

    [JsonPropertyName("description")]
    public string? Description { get; set; }

    /// <summary>false: as cobrancas pendentes ja geradas ficam com o valor antigo (downgrade agendado, R6).</summary>
    [JsonPropertyName("updatePendingPayments")]
    public bool? UpdatePendingPayments { get; set; }
}

/// <summary>PUT subscriptions/{id}/creditCard: troca o cartao das proximas cobrancas.</summary>
public sealed class AsaasSubscriptionCreditCardRequest
{
    [JsonPropertyName("creditCard")]
    public AsaasCreditCardInfo? CreditCard { get; set; }

    [JsonPropertyName("creditCardHolderInfo")]
    public AsaasCreditCardHolderInfo? CreditCardHolderInfo { get; set; }

    /// <summary>Feature 034: token do cartao salvo, no lugar de creditCard + creditCardHolderInfo. Nunca logado.</summary>
    [JsonPropertyName("creditCardToken")]
    public string? CreditCardToken { get; set; }

    [JsonPropertyName("remoteIp")]
    public string? RemoteIp { get; set; }

    public override string ToString() => $"AsaasSubscriptionCreditCardRequest(creditCardToken={AsaasTokenMask.Mask(CreditCardToken)})";
}

public class AsaasSubscriptionInfo
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    /// <summary>Cliente (cus_...) da assinatura. Feature 034 (research R10): o token do cartao so vale com ele.</summary>
    [JsonPropertyName("customer")]
    public string? Customer { get; set; }

    [JsonPropertyName("status")]
    public string? Status { get; set; }

    [JsonPropertyName("billingType")]
    public string? BillingType { get; set; }

    [JsonPropertyName("cycle")]
    public string? Cycle { get; set; }

    [JsonPropertyName("value")]
    public decimal Value { get; set; }

    [JsonPropertyName("nextDueDate")]
    public string? NextDueDate { get; set; }

    [JsonPropertyName("externalReference")]
    public string? ExternalReference { get; set; }

    [JsonPropertyName("creditCard")]
    public AsaasCreditCardResult? CreditCard { get; set; }

    [JsonPropertyName("deleted")]
    public bool Deleted { get; set; }
}

/// <summary>Aviso do Asaas. O corpo nao e logado nem gravado (traz nome, CPF e email do pagador).</summary>
public class AsaasWebhookEvent
{
    /// <summary>evt_...: chave de idempotencia.</summary>
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("event")]
    public string Event { get; set; } = string.Empty;

    [JsonPropertyName("dateCreated")]
    public string? DateCreated { get; set; }

    [JsonPropertyName("payment")]
    public AsaasPaymentInfo? Payment { get; set; }

    public override string ToString() => $"{Event} {Id}";
}

public class AsaasErrorItem
{
    [JsonPropertyName("code")]
    public string? Code { get; set; }

    [JsonPropertyName("description")]
    public string? Description { get; set; }
}

public class AsaasErrorResponse
{
    [JsonPropertyName("errors")]
    public List<AsaasErrorItem>? Errors { get; set; }
}
