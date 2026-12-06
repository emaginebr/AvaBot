---
name: dotnet-asaas
description: "Integração de pagamentos com o Asaas (https://asaas.com) em .NET 8 pela API REST v3, com escolha de ambiente Sandbox ou Produção por configuração: AsaasSettings via IOptions (validado na subida, recusa chave de sandbox em produção e vice-versa), DTOs camelCase, IAsaasAppService/AsaasAppService com IHttpClientFactory, clientes, cobranças PIX/boleto/cartão (com tokenização), QR Code PIX, linha digitável, estorno, assinaturas, webhook com asaas-access-token e idempotência, tratamento de 400/401/403/404/429/5xx e testes. Use para receber pagamentos via Asaas num projeto .NET seguindo Clean Architecture."
allowed-tools: Read, Grep, Glob, Bash, Write, Edit, Task
user-invocable: true
---

# dotnet-asaas — pagamentos com Asaas em .NET (Sandbox ou Produção)

A integração é feita **direto na API REST v3** do Asaas, sem SDK de terceiros. Padrão baseado na
implementação do Anjoo (`AsaasOptions`, `AsaasPaymentGateway`, `AsaasWebhookController`) e encaixado nas
camadas da skill `dotnet-architecture` (DTO → Infra.Interfaces → Infra → Application → API; o Domain só
usa a interface).

## Entrada

Contexto opcional em `$ARGUMENTS` (ex.: "só PIX", "cartão de crédito", "assinatura mensal", "produção").
Sem argumentos, implemente cliente + cobrança (PIX, boleto e cartão) + webhook (seções 1–9) em
**Sandbox**, e use no caso pedido.

## 0. Antes de começar

1. Leia a solução (`{Project}.DTO`, `.Infra.Interfaces`, `.Infra`, `.Application`, `.API`), o
   `Startup.cs` e como o projeto trata erros. Se já houver integração de pagamento, **evolua-a** em vez
   de duplicar.
2. Contas são **separadas por ambiente**: crie a conta de testes em `https://sandbox.asaas.com` e gere a
   chave de API lá (começa com `$aact_hmlg_`). A conta de produção (`https://www.asaas.com`) gera chaves
   `$aact_prod_`. Uma chave **não** funciona no outro ambiente.
3. Para cartão de crédito em produção, a conta precisa estar aprovada e com cartão habilitado. Dados de
   cartão nunca são gravados nem logados (seção 10).

## 1. Referência rápida da API

| Item | Valor |
|---|---|
| Base URL Sandbox | `https://api-sandbox.asaas.com/v3/` |
| Base URL Produção | `https://api.asaas.com/v3/` |
| Auth | header `access_token: {chave}` (não é `Authorization: Bearer`) |
| User-Agent | **obrigatório** (contas novas recusam requisição sem ele): use o nome da aplicação |
| JSON | **camelCase** (`cpfCnpj`, `billingType`, `dueDate`, `externalReference`) |
| Datas / valores | `yyyy-MM-dd`; valores em reais com 2 casas (`decimal`) |
| Clientes | `POST customers` · `GET customers?cpfCnpj=` · `GET customers/{id}` |
| Cobrança | `POST payments` (`billingType`: `PIX`, `BOLETO`, `CREDIT_CARD`, `UNDEFINED`) · `GET payments/{id}` · `DELETE payments/{id}` |
| PIX | `GET payments/{id}/pixQrCode` → `{ encodedImage, payload, expirationDate }` |
| Boleto | `GET payments/{id}/identificationField` → `{ identificationField, nossoNumero, barCode }`; PDF em `bankSlipUrl` |
| Cartão | na própria cobrança (`creditCard` + `creditCardHolderInfo` + `remoteIp`) ou `POST creditCard/tokenizeCreditCard` |
| Estorno | `POST payments/{id}/refund` `{ value?, description? }` |
| Assinatura | `POST subscriptions` (`cycle`: `WEEKLY`, `MONTHLY`, `YEARLY`...) · `DELETE subscriptions/{id}` |
| Webhook | POST na sua URL com header `asaas-access-token`; corpo `{ id, event, dateCreated, payment }` |
| Erros | `400` `{ errors: [{ code, description }] }` · `401` chave inválida/ambiente errado · `403` sem permissão · `404` · `429` limite · `5xx` |

Status da cobrança: `PENDING`, `AWAITING_RISK_ANALYSIS`, `CONFIRMED` (cartão aprovado, ainda não
liquidado), `RECEIVED` (dinheiro recebido), `RECEIVED_IN_CASH`, `OVERDUE`, `REFUND_REQUESTED`,
`REFUND_IN_PROGRESS`, `REFUNDED`, `CHARGEBACK_REQUESTED`, `CHARGEBACK_DISPUTE`,
`AWAITING_CHARGEBACK_REVERSAL`, `DUNNING_REQUESTED`, `DUNNING_RECEIVED`.

> Endpoints e campos seguem a documentação pública (`https://docs.asaas.com`). Antes de ir para
> produção, valide cada fluxo no Sandbox — e confira a documentação se um campo for recusado.

## 2. DTO — `{Project}.DTO`

### `Settings/AsaasSettings.cs`

```csharp
namespace {Project}.DTO.Settings;

public enum AsaasEnvironment
{
    Sandbox = 0,
    Production = 1
}

public class AsaasSettings
{
    public const string SECTION_NAME = "Asaas";
    public const string SANDBOX_API_URL = "https://api-sandbox.asaas.com/v3/";
    public const string PRODUCTION_API_URL = "https://api.asaas.com/v3/";
    public const string SANDBOX_KEY_PREFIX = "$aact_hmlg_";
    public const string PRODUCTION_KEY_PREFIX = "$aact_prod_";

    /// <summary>Sandbox (padrão, seguro) ou Production. Define a URL quando ApiUrl está vazio.</summary>
    public AsaasEnvironment Environment { get; set; } = AsaasEnvironment.Sandbox;

    /// <summary>Chave de API do ambiente escolhido. Só em secrets/env, nunca no Git.</summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>Opcional: sobrescreve a URL do ambiente (ex.: proxy). Vazio = URL padrão do ambiente.</summary>
    public string? ApiUrl { get; set; }

    /// <summary>Token que o Asaas envia no header asaas-access-token de cada webhook.</summary>
    public string WebhookToken { get; set; } = string.Empty;

    /// <summary>Identifica a aplicação no header User-Agent (obrigatório no Asaas).</summary>
    public string UserAgent { get; set; } = "{Project}";

    public int TimeoutSeconds { get; set; } = 30;

    public bool IsProduction => Environment == AsaasEnvironment.Production;

    public string ResolveApiUrl()
    {
        var url = string.IsNullOrWhiteSpace(ApiUrl)
            ? (IsProduction ? PRODUCTION_API_URL : SANDBOX_API_URL)
            : ApiUrl.Trim();
        return url.EndsWith('/') ? url : url + "/";
    }

    /// <summary>Erros de configuração. As mensagens nomeiam o item, nunca o valor.</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(ApiKey))
            errors.Add("Asaas:ApiKey é obrigatório (use a variável Asaas__ApiKey ou user-secrets).");
        else if (IsProduction && ApiKey.StartsWith(SANDBOX_KEY_PREFIX, StringComparison.Ordinal))
            errors.Add("Asaas:ApiKey é uma chave de Sandbox e Asaas:Environment = Production.");
        else if (!IsProduction && ApiKey.StartsWith(PRODUCTION_KEY_PREFIX, StringComparison.Ordinal))
            errors.Add("Asaas:ApiKey é uma chave de Produção e Asaas:Environment = Sandbox.");

        if (string.IsNullOrWhiteSpace(WebhookToken))
            errors.Add("Asaas:WebhookToken é obrigatório (use a variável Asaas__WebhookToken).");
        if (!Uri.TryCreate(ResolveApiUrl(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            errors.Add("Asaas:ApiUrl deve ser um endereço HTTPS.");
        if (TimeoutSeconds <= 0)
            errors.Add("Asaas:TimeoutSeconds deve ser maior que zero.");
        return errors;
    }
}
```

### `Asaas/AsaasDtos.cs`

```csharp
using System.Text.Json.Serialization;

namespace {Project}.DTO.Asaas;

public static class AsaasBillingType
{
    public const string PIX = "PIX";
    public const string BOLETO = "BOLETO";
    public const string CREDIT_CARD = "CREDIT_CARD";
    /// <summary>O pagador escolhe a forma na fatura (invoiceUrl)</summary>
    public const string UNDEFINED = "UNDEFINED";
}

public static class AsaasPaymentStatus
{
    public const string PENDING = "PENDING";
    public const string CONFIRMED = "CONFIRMED";
    public const string RECEIVED = "RECEIVED";
    public const string RECEIVED_IN_CASH = "RECEIVED_IN_CASH";
    public const string OVERDUE = "OVERDUE";
    public const string REFUNDED = "REFUNDED";

    /// <summary>Pago para fins do produto (cartão confirmado ou dinheiro recebido)</summary>
    public static bool IsPaid(string? status) =>
        status is CONFIRMED or RECEIVED or RECEIVED_IN_CASH;
}

public class AsaasCustomerRequest
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>Só dígitos</summary>
    [JsonPropertyName("cpfCnpj")]
    public string CpfCnpj { get; set; } = string.Empty;

    [JsonPropertyName("email")]
    public string? Email { get; set; }

    [JsonPropertyName("mobilePhone")]
    public string? MobilePhone { get; set; }

    [JsonPropertyName("postalCode")]
    public string? PostalCode { get; set; }

    [JsonPropertyName("addressNumber")]
    public string? AddressNumber { get; set; }

    /// <summary>Id do usuário/cliente no seu sistema</summary>
    [JsonPropertyName("externalReference")]
    public string? ExternalReference { get; set; }

    /// <summary>true = o Asaas não envia email/SMS de cobrança ao pagador</summary>
    [JsonPropertyName("notificationDisabled")]
    public bool? NotificationDisabled { get; set; }
}

public class AsaasCustomerInfo
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("cpfCnpj")]
    public string? CpfCnpj { get; set; }

    [JsonPropertyName("externalReference")]
    public string? ExternalReference { get; set; }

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

public class AsaasCreditCardInfo
{
    [JsonPropertyName("holderName")]
    public string HolderName { get; set; } = string.Empty;

    [JsonPropertyName("number")]
    public string Number { get; set; } = string.Empty;

    [JsonPropertyName("expiryMonth")]
    public string ExpiryMonth { get; set; } = string.Empty;

    /// <summary>4 dígitos</summary>
    [JsonPropertyName("expiryYear")]
    public string ExpiryYear { get; set; } = string.Empty;

    [JsonPropertyName("ccv")]
    public string Ccv { get; set; } = string.Empty;
}

public class AsaasCreditCardHolderInfo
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

    [JsonPropertyName("addressComplement")]
    public string? AddressComplement { get; set; }

    [JsonPropertyName("phone")]
    public string? Phone { get; set; }

    [JsonPropertyName("mobilePhone")]
    public string? MobilePhone { get; set; }
}

public class AsaasDiscountInfo
{
    [JsonPropertyName("value")]
    public decimal Value { get; set; }

    [JsonPropertyName("dueDateLimitDays")]
    public int DueDateLimitDays { get; set; }

    /// <summary>FIXED ou PERCENTAGE</summary>
    [JsonPropertyName("type")]
    public string Type { get; set; } = "FIXED";
}

public class AsaasPercentInfo
{
    /// <summary>Percentual (juros: ao mês; multa: sobre o valor)</summary>
    [JsonPropertyName("value")]
    public decimal Value { get; set; }
}

public class AsaasPaymentRequest
{
    [JsonPropertyName("customer")]
    public string Customer { get; set; } = string.Empty;

    [JsonPropertyName("billingType")]
    public string BillingType { get; set; } = AsaasBillingType.PIX;

    [JsonPropertyName("value")]
    public decimal Value { get; set; }

    /// <summary>yyyy-MM-dd</summary>
    [JsonPropertyName("dueDate")]
    public string DueDate { get; set; } = string.Empty;

    [JsonPropertyName("description")]
    public string? Description { get; set; }

    /// <summary>Id do pedido no seu sistema: é como o webhook volta para o pedido</summary>
    [JsonPropertyName("externalReference")]
    public string? ExternalReference { get; set; }

    /// <summary>Parcelamento no cartão/boleto (com TotalValue ou InstallmentValue)</summary>
    [JsonPropertyName("installmentCount")]
    public int? InstallmentCount { get; set; }

    [JsonPropertyName("totalValue")]
    public decimal? TotalValue { get; set; }

    [JsonPropertyName("discount")]
    public AsaasDiscountInfo? Discount { get; set; }

    [JsonPropertyName("interest")]
    public AsaasPercentInfo? Interest { get; set; }

    [JsonPropertyName("fine")]
    public AsaasPercentInfo? Fine { get; set; }

    // --- Cartão (BillingType = CREDIT_CARD): ou CreditCard + HolderInfo, ou CreditCardToken ---
    [JsonPropertyName("creditCard")]
    public AsaasCreditCardInfo? CreditCard { get; set; }

    [JsonPropertyName("creditCardHolderInfo")]
    public AsaasCreditCardHolderInfo? CreditCardHolderInfo { get; set; }

    [JsonPropertyName("creditCardToken")]
    public string? CreditCardToken { get; set; }

    /// <summary>IP do comprador: obrigatório em cartão</summary>
    [JsonPropertyName("remoteIp")]
    public string? RemoteIp { get; set; }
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

    [JsonPropertyName("netValue")]
    public decimal? NetValue { get; set; }

    [JsonPropertyName("dueDate")]
    public string? DueDate { get; set; }

    [JsonPropertyName("paymentDate")]
    public string? PaymentDate { get; set; }

    [JsonPropertyName("externalReference")]
    public string? ExternalReference { get; set; }

    /// <summary>Fatura do Asaas (pagador escolhe a forma / vê o comprovante)</summary>
    [JsonPropertyName("invoiceUrl")]
    public string? InvoiceUrl { get; set; }

    [JsonPropertyName("bankSlipUrl")]
    public string? BankSlipUrl { get; set; }

    [JsonPropertyName("transactionReceiptUrl")]
    public string? TransactionReceiptUrl { get; set; }

    [JsonPropertyName("creditCard")]
    public AsaasCreditCardResult? CreditCard { get; set; }

    [JsonPropertyName("deleted")]
    public bool Deleted { get; set; }
}

public class AsaasCreditCardResult
{
    /// <summary>Últimos 4 dígitos</summary>
    [JsonPropertyName("creditCardNumber")]
    public string? CreditCardNumber { get; set; }

    [JsonPropertyName("creditCardBrand")]
    public string? CreditCardBrand { get; set; }

    /// <summary>Token para cobranças futuras sem pedir o cartão de novo (pode ser gravado)</summary>
    [JsonPropertyName("creditCardToken")]
    public string? CreditCardToken { get; set; }
}

public class AsaasTokenizeCardRequest
{
    [JsonPropertyName("customer")]
    public string Customer { get; set; } = string.Empty;

    [JsonPropertyName("creditCard")]
    public AsaasCreditCardInfo CreditCard { get; set; } = new();

    [JsonPropertyName("creditCardHolderInfo")]
    public AsaasCreditCardHolderInfo CreditCardHolderInfo { get; set; } = new();

    [JsonPropertyName("remoteIp")]
    public string RemoteIp { get; set; } = string.Empty;
}

public class AsaasPixQrCodeInfo
{
    /// <summary>PNG em Base64 (use em &lt;img src="data:image/png;base64,..."&gt;)</summary>
    [JsonPropertyName("encodedImage")]
    public string? EncodedImage { get; set; }

    /// <summary>PIX copia e cola</summary>
    [JsonPropertyName("payload")]
    public string? Payload { get; set; }

    [JsonPropertyName("expirationDate")]
    public string? ExpirationDate { get; set; }
}

public class AsaasBoletoInfo
{
    /// <summary>Linha digitável</summary>
    [JsonPropertyName("identificationField")]
    public string? IdentificationField { get; set; }

    [JsonPropertyName("nossoNumero")]
    public string? NossoNumero { get; set; }

    [JsonPropertyName("barCode")]
    public string? BarCode { get; set; }
}

public class AsaasRefundRequest
{
    /// <summary>Nulo = estorno total</summary>
    [JsonPropertyName("value")]
    public decimal? Value { get; set; }

    [JsonPropertyName("description")]
    public string? Description { get; set; }
}

public class AsaasSubscriptionRequest
{
    [JsonPropertyName("customer")]
    public string Customer { get; set; } = string.Empty;

    [JsonPropertyName("billingType")]
    public string BillingType { get; set; } = AsaasBillingType.CREDIT_CARD;

    [JsonPropertyName("value")]
    public decimal Value { get; set; }

    /// <summary>yyyy-MM-dd da primeira cobrança</summary>
    [JsonPropertyName("nextDueDate")]
    public string NextDueDate { get; set; } = string.Empty;

    /// <summary>WEEKLY, BIWEEKLY, MONTHLY, BIMONTHLY, QUARTERLY, SEMIANNUALLY, YEARLY</summary>
    [JsonPropertyName("cycle")]
    public string Cycle { get; set; } = "MONTHLY";

    [JsonPropertyName("description")]
    public string? Description { get; set; }

    [JsonPropertyName("externalReference")]
    public string? ExternalReference { get; set; }

    [JsonPropertyName("creditCard")]
    public AsaasCreditCardInfo? CreditCard { get; set; }

    [JsonPropertyName("creditCardHolderInfo")]
    public AsaasCreditCardHolderInfo? CreditCardHolderInfo { get; set; }

    [JsonPropertyName("creditCardToken")]
    public string? CreditCardToken { get; set; }

    [JsonPropertyName("remoteIp")]
    public string? RemoteIp { get; set; }
}

public class AsaasSubscriptionInfo
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("status")]
    public string? Status { get; set; }

    [JsonPropertyName("nextDueDate")]
    public string? NextDueDate { get; set; }

    [JsonPropertyName("externalReference")]
    public string? ExternalReference { get; set; }
}

public class AsaasWebhookEvent
{
    /// <summary>evt_...: chave de idempotência (o Asaas pode reenviar o mesmo evento)</summary>
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    /// <summary>PAYMENT_CREATED, PAYMENT_CONFIRMED, PAYMENT_RECEIVED, PAYMENT_OVERDUE, PAYMENT_REFUNDED, PAYMENT_DELETED...</summary>
    [JsonPropertyName("event")]
    public string Event { get; set; } = string.Empty;

    [JsonPropertyName("dateCreated")]
    public string? DateCreated { get; set; }

    [JsonPropertyName("payment")]
    public AsaasPaymentInfo? Payment { get; set; }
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
```

## 3. Infra.Interfaces — `AppServices/IAsaasAppService.cs`

```csharp
using {Project}.DTO.Asaas;

namespace {Project}.Infra.Interfaces.AppServices;

public interface IAsaasAppService
{
    // Clientes
    Task<AsaasCustomerInfo> CreateCustomerAsync(AsaasCustomerRequest request, CancellationToken cancellationToken = default);
    Task<AsaasCustomerInfo?> FindCustomerByCpfCnpjAsync(string cpfCnpj, CancellationToken cancellationToken = default);

    // Cobranças
    Task<AsaasPaymentInfo> CreatePaymentAsync(AsaasPaymentRequest request, CancellationToken cancellationToken = default);
    Task<AsaasPaymentInfo?> GetPaymentAsync(string paymentId, CancellationToken cancellationToken = default);
    Task<AsaasPixQrCodeInfo> GetPixQrCodeAsync(string paymentId, CancellationToken cancellationToken = default);
    Task<AsaasBoletoInfo> GetBoletoAsync(string paymentId, CancellationToken cancellationToken = default);
    Task<AsaasPaymentInfo> RefundPaymentAsync(string paymentId, AsaasRefundRequest? request = null, CancellationToken cancellationToken = default);
    Task DeletePaymentAsync(string paymentId, CancellationToken cancellationToken = default);

    // Cartão
    Task<AsaasCreditCardResult> TokenizeCreditCardAsync(AsaasTokenizeCardRequest request, CancellationToken cancellationToken = default);

    // Assinaturas
    Task<AsaasSubscriptionInfo> CreateSubscriptionAsync(AsaasSubscriptionRequest request, CancellationToken cancellationToken = default);
    Task DeleteSubscriptionAsync(string subscriptionId, CancellationToken cancellationToken = default);
}
```

E a exceção (em `{Project}.DTO` ou no projeto de exceções do padrão do projeto):

```csharp
using System.Net;

public class AsaasException : Exception
{
    public HttpStatusCode? StatusCode { get; }
    /// <summary>Códigos do Asaas (ex.: invalid_cpfCnpj, invalid_creditCard). Nunca a descrição crua no log.</summary>
    public IReadOnlyList<string> ErrorCodes { get; }

    public AsaasException(string message, HttpStatusCode? statusCode = null,
        IReadOnlyList<string>? errorCodes = null, Exception? inner = null)
        : base(message, inner)
    {
        StatusCode = statusCode;
        ErrorCodes = errorCodes ?? Array.Empty<string>();
    }

    /// <summary>Rede, timeout, 429 e 5xx: vale tentar de novo (em background)</summary>
    public bool IsTransient => StatusCode is null || StatusCode == (HttpStatusCode)429 || (int)StatusCode >= 500;

    /// <summary>401/403: chave errada, chave de outro ambiente ou sem permissão — erro de implantação</summary>
    public bool IsMisconfigured => StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden;
}
```

## 4. Infra — `AppServices/AsaasAppService.cs`

```csharp
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using {Project}.DTO.Asaas;
using {Project}.DTO.Settings;
using {Project}.Infra.Interfaces.AppServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace {Project}.Infra.AppServices;

public class AsaasAppService : IAsaasAppService
{
    public const string HTTP_CLIENT_NAME = "Asaas";

    private static readonly JsonSerializerOptions JSON_OPTIONS = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNameCaseInsensitive = true
    };

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly AsaasSettings _settings;
    private readonly ILogger<AsaasAppService> _logger;

    public AsaasAppService(IHttpClientFactory httpClientFactory, IOptions<AsaasSettings> settings,
        ILogger<AsaasAppService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _settings = settings.Value;
        _logger = logger;
    }

    // ---------- Clientes ----------

    public Task<AsaasCustomerInfo> CreateCustomerAsync(AsaasCustomerRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        request.CpfCnpj = OnlyDigits(request.CpfCnpj);
        return SendAsync<AsaasCustomerInfo>(HttpMethod.Post, "customers", request, cancellationToken);
    }

    public async Task<AsaasCustomerInfo?> FindCustomerByCpfCnpjAsync(string cpfCnpj, CancellationToken cancellationToken = default)
    {
        var list = await SendAsync<AsaasListResponse<AsaasCustomerInfo>>(HttpMethod.Get,
            $"customers?cpfCnpj={Uri.EscapeDataString(OnlyDigits(cpfCnpj))}", null, cancellationToken);
        return list.Data.FirstOrDefault(c => !c.Deleted);
    }

    // ---------- Cobranças ----------

    public async Task<AsaasPaymentInfo> CreatePaymentAsync(AsaasPaymentRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.BillingType == AsaasBillingType.CREDIT_CARD && string.IsNullOrWhiteSpace(request.RemoteIp))
            throw new ArgumentException("RemoteIp é obrigatório em cobrança no cartão.", nameof(request));

        var payment = await SendAsync<AsaasPaymentInfo>(HttpMethod.Post, "payments", request, cancellationToken);
        // Nunca logar o request: pode conter número do cartão/CCV
        _logger.LogInformation("Asaas ({Environment}) criou a cobrança {PaymentId} ({BillingType}) com status {Status}",
            _settings.Environment, payment.Id, payment.BillingType, payment.Status);
        return payment;
    }

    public async Task<AsaasPaymentInfo?> GetPaymentAsync(string paymentId, CancellationToken cancellationToken = default)
    {
        try
        {
            return await SendAsync<AsaasPaymentInfo>(HttpMethod.Get, $"payments/{Escape(paymentId)}", null, cancellationToken);
        }
        catch (AsaasException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public Task<AsaasPixQrCodeInfo> GetPixQrCodeAsync(string paymentId, CancellationToken cancellationToken = default)
        => SendAsync<AsaasPixQrCodeInfo>(HttpMethod.Get, $"payments/{Escape(paymentId)}/pixQrCode", null, cancellationToken);

    public Task<AsaasBoletoInfo> GetBoletoAsync(string paymentId, CancellationToken cancellationToken = default)
        => SendAsync<AsaasBoletoInfo>(HttpMethod.Get, $"payments/{Escape(paymentId)}/identificationField", null, cancellationToken);

    public Task<AsaasPaymentInfo> RefundPaymentAsync(string paymentId, AsaasRefundRequest? request = null, CancellationToken cancellationToken = default)
        => SendAsync<AsaasPaymentInfo>(HttpMethod.Post, $"payments/{Escape(paymentId)}/refund",
            request ?? new AsaasRefundRequest(), cancellationToken);

    public async Task DeletePaymentAsync(string paymentId, CancellationToken cancellationToken = default)
        => await SendAsync<JsonElement>(HttpMethod.Delete, $"payments/{Escape(paymentId)}", null, cancellationToken);

    // ---------- Cartão ----------

    public Task<AsaasCreditCardResult> TokenizeCreditCardAsync(AsaasTokenizeCardRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return SendAsync<AsaasCreditCardResult>(HttpMethod.Post, "creditCard/tokenizeCreditCard", request, cancellationToken);
    }

    // ---------- Assinaturas ----------

    public Task<AsaasSubscriptionInfo> CreateSubscriptionAsync(AsaasSubscriptionRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return SendAsync<AsaasSubscriptionInfo>(HttpMethod.Post, "subscriptions", request, cancellationToken);
    }

    public async Task DeleteSubscriptionAsync(string subscriptionId, CancellationToken cancellationToken = default)
        => await SendAsync<JsonElement>(HttpMethod.Delete, $"subscriptions/{Escape(subscriptionId)}", null, cancellationToken);

    // ---------- HTTP ----------

    private async Task<T> SendAsync<T>(HttpMethod method, string path, object? payload, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_settings.ApiKey))
            throw new AsaasException("Asaas__ApiKey não configurado.");

        var client = _httpClientFactory.CreateClient(HTTP_CLIENT_NAME);
        using var request = new HttpRequestMessage(method, path);
        if (payload != null)
            request.Content = JsonContent.Create(payload, payload.GetType(), options: JSON_OPTIONS);
        // Chave por requisição: nunca alterar DefaultRequestHeaders de um HttpClient compartilhado
        request.Headers.TryAddWithoutValidation("access_token", _settings.ApiKey.Trim());

        HttpResponseMessage response;
        try
        {
            response = await client.SendAsync(request, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            throw new AsaasException($"Asaas indisponível: {ex.Message}", inner: ex);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
                throw await BuildExceptionAsync(response, cancellationToken);

            if (typeof(T) == typeof(JsonElement) && response.Content.Headers.ContentLength == 0)
                return default!;

            var body = await response.Content.ReadFromJsonAsync<T>(JSON_OPTIONS, cancellationToken);
            return body ?? throw new AsaasException($"Asaas: resposta vazia em {method} {path}.", response.StatusCode);
        }
    }

    private async Task<AsaasException> BuildExceptionAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var status = response.StatusCode;
        AsaasErrorResponse? error = null;
        try
        {
            error = await response.Content.ReadFromJsonAsync<AsaasErrorResponse>(JSON_OPTIONS, cancellationToken);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            // corpo vazio ou não-JSON
        }

        var codes = error?.Errors?.Select(e => e.Code).Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c!).ToList()
            ?? new List<string>();
        // A descrição do Asaas é exibível ao usuário (ex.: "CPF inválido"), mas pode ecoar dados pessoais: não logar
        var description = error?.Errors?.FirstOrDefault()?.Description;

        _logger.LogWarning("Asaas ({Environment}) respondeu HTTP {Status} com códigos {Codes}",
            _settings.Environment, (int)status, string.Join(",", codes));

        return status switch
        {
            HttpStatusCode.Unauthorized => new AsaasException(
                $"Asaas: chave de API inválida ou de outro ambiente (Environment = {_settings.Environment}).", status, codes),
            HttpStatusCode.Forbidden => new AsaasException(
                "Asaas: sem permissão para esta operação (verifique a conta e as permissões da chave).", status, codes),
            HttpStatusCode.NotFound => new AsaasException("Asaas: recurso não encontrado.", status, codes),
            (HttpStatusCode)429 => new AsaasException("Asaas: limite de requisições atingido.", status, codes),
            HttpStatusCode.BadRequest => new AsaasException($"Asaas: {description ?? "dados inválidos."}", status, codes),
            _ => new AsaasException($"Asaas: HTTP {(int)status}.", status, codes)
        };
    }

    private static string Escape(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
            throw new ArgumentException("Id do Asaas vazio.", nameof(id));
        return Uri.EscapeDataString(id.Trim());
    }

    private static string OnlyDigits(string value) => new(value.Where(char.IsDigit).ToArray());
}
```

## 5. Application — DI (`Startup.cs`)

```csharp
services.AddOptions<AsaasSettings>()
    .Bind(configuration.GetSection(AsaasSettings.SECTION_NAME))
    .Validate(s => s.Validate().Count == 0, "Configuração do Asaas inválida (veja os logs da subida).")
    .ValidateOnStart();

services.AddHttpClient(AsaasAppService.HTTP_CLIENT_NAME, (sp, client) =>
{
    var settings = sp.GetRequiredService<IOptions<AsaasSettings>>().Value;
    client.BaseAddress = new Uri(settings.ResolveApiUrl());
    client.Timeout = TimeSpan.FromSeconds(settings.TimeoutSeconds);
    client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
    client.DefaultRequestHeaders.UserAgent.ParseAdd(settings.UserAgent);
});

services.AddScoped<IAsaasAppService, AsaasAppService>();
```

Para mostrar **quais** itens falharam (sem os valores), troque o `.Validate(...)` por um
`IValidateOptions<AsaasSettings>` que devolva `ValidateOptionsResult.Fail(settings.Validate())`.

Ao subir, registre o ambiente — nunca a chave:

```csharp
logger.LogInformation("Asaas em {Environment} ({ApiUrl})", settings.Environment, settings.ResolveApiUrl());
```

Se pagamento for opcional no produto (feature desligável), troque o `ValidateOnStart` por validação só
quando a feature estiver ligada — mas **nunca** deixe a integração ativa e silenciosamente sem chave.

## 6. Configuração — Sandbox ou Produção

`appsettings.json` (versionado, **sem segredos**, padrão Sandbox):

```json
"Asaas": {
  "Environment": "Sandbox",
  "ApiKey": "",
  "ApiUrl": "",
  "WebhookToken": "",
  "UserAgent": "{Project}",
  "TimeoutSeconds": 30
}
```

`appsettings.Production.json`:

```json
"Asaas": {
  "Environment": "Production"
}
```

| Variável | Obrigatória | Descrição |
|---|---|---|
| `Asaas__Environment` | Não | `Sandbox` (padrão) ou `Production` |
| `Asaas__ApiKey` | Sim | `$aact_hmlg_...` no Sandbox, `$aact_prod_...` em Produção. Só em secrets/env |
| `Asaas__WebhookToken` | Sim | Token definido ao cadastrar o webhook no painel. Só em secrets/env |
| `Asaas__ApiUrl` | Não | Sobrescreve a URL do ambiente (vazio = padrão) |
| `Asaas__UserAgent` / `Asaas__TimeoutSeconds` | Não | Padrão: nome do projeto e 30 s |

- Desenvolvimento: `dotnet user-secrets set "Asaas:ApiKey" "$aact_hmlg_..."` (no PowerShell, use aspas
  simples por causa do `$`).
- Ambientes por `dotnet-env`. No cluster (`k8s-deploy`): secrets `<APP>_ASAAS_API_KEY` →
  `Asaas__ApiKey` e `<APP>_ASAAS_WEBHOOK_TOKEN` → `Asaas__WebhookToken`; via SSH (`deploy-prod`):
  variáveis no `.env.prod.example`.
- Homologação/staging usam **Sandbox**; só o ambiente de produção usa `Production`. A validação da
  seção 2 impede misturar chave e ambiente.

## 7. API — webhook (`Controllers/AsaasWebhookController.cs`)

No painel do Asaas (Integrações → Webhooks), cadastre a URL pública HTTPS
`https://{api}/api/webhooks/asaas`, o **token de autenticação** (= `Asaas__WebhookToken`), a versão da
API v3 e os eventos de cobrança. Repita no Sandbox e na Produção (são contas diferentes).

```csharp
using System.Security.Cryptography;
using System.Text;
using {Project}.DTO.Asaas;
using {Project}.DTO.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace {Project}.API.Controllers;

/// <summary>Avisos do Asaas. Público (o Asaas não tem o JWT): a credencial é o header asaas-access-token.</summary>
[ApiController]
[Route("api/webhooks/asaas")]
[AllowAnonymous]
public class AsaasWebhookController : ControllerBase
{
    private const string TOKEN_HEADER = "asaas-access-token";

    private readonly IPaymentWebhookService _webhookService;
    private readonly AsaasSettings _settings;

    public AsaasWebhookController(IPaymentWebhookService webhookService, IOptions<AsaasSettings> settings)
    {
        _webhookService = webhookService;
        _settings = settings.Value;
    }

    [HttpPost]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Receive([FromBody] AsaasWebhookEvent body, CancellationToken cancellationToken)
    {
        if (!IsAuthentic(Request.Headers[TOKEN_HEADER].ToString()))
            return Unauthorized();

        await _webhookService.HandleAsync(body, cancellationToken);
        return Ok();
    }

    private bool IsAuthentic(string? presented)
    {
        var expected = _settings.WebhookToken;
        if (string.IsNullOrEmpty(expected) || string.IsNullOrEmpty(presented))
            return false;
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(presented), Encoding.UTF8.GetBytes(expected));
    }
}
```

Regras do webhook (Domain, `PaymentWebhookService`):

- **Idempotência:** grave o `body.Id` (`evt_...`) com índice único; evento já visto → retorne `200` sem
  fazer nada. O Asaas reenvia eventos e a ordem não é garantida.
- **Não confie só no corpo:** para eventos que liberam algo (`PAYMENT_CONFIRMED`, `PAYMENT_RECEIVED`),
  confira com `GetPaymentAsync(payment.Id)` o status e o valor antes de liberar o pedido.
- Localize o pedido por `payment.ExternalReference` e verifique se `Value` bate com o pedido.
- **Responda rápido e com 2xx.** Erro de negócio (pedido não encontrado, evento ignorado) também é `200`
  — registre e siga. Respostas não-2xx repetidas **pausam a fila** de webhooks no Asaas (reative no
  painel). Processamento pesado vai para fila/worker.
- Não logue o corpo: traz nome, CPF/CNPJ e email do pagador.

| Evento | Ação típica |
|---|---|
| `PAYMENT_CONFIRMED` | Cartão aprovado: libera o pedido (o dinheiro cai depois) |
| `PAYMENT_RECEIVED` | PIX/boleto pago (ou cartão liquidado): libera/concilia |
| `PAYMENT_OVERDUE` | Vencida: notificar, cancelar reserva |
| `PAYMENT_REFUNDED` / `PAYMENT_DELETED` | Estornada / removida: reverter o pedido |
| `PAYMENT_CHARGEBACK_REQUESTED` | Chargeback: bloquear e avisar o suporte |

## 8. Uso no Domain

O Domain monta a cobrança e chama a interface; nunca chama HTTP direto.

```csharp
public class CheckoutService : ICheckoutService
{
    private readonly IAsaasAppService _asaas;

    public CheckoutService(IAsaasAppService asaas) => _asaas = asaas;

    public async Task<PixCheckoutInfo> CreatePixAsync(Order order, User user, CancellationToken cancellationToken = default)
    {
        // 1. Cliente: reaproveite o AsaasCustomerId gravado no usuário; senão, busque por CPF ou crie
        var customerId = user.AsaasCustomerId
            ?? (await _asaas.FindCustomerByCpfCnpjAsync(user.CpfCnpj, cancellationToken))?.Id
            ?? (await _asaas.CreateCustomerAsync(new AsaasCustomerRequest
            {
                Name = user.Name,
                CpfCnpj = user.CpfCnpj,
                Email = user.Email,
                ExternalReference = user.Id.ToString()
            }, cancellationToken)).Id;
        // grave customerId em user.AsaasCustomerId

        // 2. Cobrança com externalReference = id do pedido (é como o webhook volta ao pedido)
        var payment = await _asaas.CreatePaymentAsync(new AsaasPaymentRequest
        {
            Customer = customerId,
            BillingType = AsaasBillingType.PIX,
            Value = order.Total,
            DueDate = DateTime.UtcNow.AddDays(1).ToString("yyyy-MM-dd"),
            Description = $"Pedido {order.Number}",
            ExternalReference = order.Id.ToString()
        }, cancellationToken);
        // grave payment.Id em order.AsaasPaymentId ANTES de devolver ao cliente

        // 3. QR Code
        var qr = await _asaas.GetPixQrCodeAsync(payment.Id, cancellationToken);
        return new PixCheckoutInfo(payment.Id, qr.EncodedImage, qr.Payload, qr.ExpirationDate, payment.InvoiceUrl);
    }
}
```

- **Boleto:** `BillingType = BOLETO` → devolva `BankSlipUrl` e `GetBoletoAsync` (linha digitável).
- **Cartão:** `BillingType = CREDIT_CARD` com `CreditCard` + `CreditCardHolderInfo` + `RemoteIp`
  (IP real do comprador: `HttpContext.Connection.RemoteIpAddress`, considerando `X-Forwarded-For`
  atrás de proxy). Resposta `CONFIRMED` = aprovado; `400` com `ErrorCodes` = recusado/dado inválido.
  Grave `payment.CreditCard.CreditCardToken` para cobranças futuras (`CreditCardToken` no lugar do cartão).
- **Checkout do Asaas (sem tocar em cartão):** `BillingType = UNDEFINED` e redirecione para
  `InvoiceUrl` — o pagador escolhe PIX/boleto/cartão na página do Asaas. Reduz o escopo PCI.
- **Assinatura:** `CreateSubscriptionAsync`; cada cobrança gerada chega no webhook com `payment.Subscription`.
- **Idempotência na criação:** antes de criar outra cobrança para o mesmo pedido, verifique se já existe
  `order.AsaasPaymentId` (e o status dela) — evita cobrança duplicada em retry/duplo clique.
- **Valores:** sempre `decimal` arredondado a 2 casas; nunca `double`.

## 9. Testar no Sandbox

- Pagamento de PIX/boleto no Sandbox: na tela da cobrança no painel do Sandbox use a opção de
  **confirmar/simular pagamento** — dispara `PAYMENT_RECEIVED` no webhook.
- Cartão: use os números de cartão de teste da documentação do Asaas (seção *Sandbox*); cartões
  reais não funcionam no Sandbox.
- Webhook local: exponha a API com um túnel HTTPS (ex.: `cloudflared tunnel --url http://localhost:5000`
  ou ngrok) e cadastre essa URL no webhook da conta Sandbox.
- E-mails/SMS de cobrança no Sandbox não são entregues de verdade; use `NotificationDisabled = true` se o
  produto notifica o pagador por conta própria.

## 10. Testes (via `qa-developer` / `dotnet-test`)

Use um `HttpMessageHandler` falso e `IHttpClientFactory` mockado retornando
`new HttpClient(handler) { BaseAddress = new Uri(settings.ResolveApiUrl()) }`.

- `AsaasSettings`: `Sandbox` → `api-sandbox.asaas.com/v3/`; `Production` → `api.asaas.com/v3/`;
  `ApiUrl` sobrescreve; chave `$aact_hmlg_` com `Production` e `$aact_prod_` com `Sandbox` → erro;
  chave/token vazios → erro; mensagens **não** contêm o valor da chave.
- Requisição: header `access_token` presente; sem `Authorization`; JSON camelCase sem nulos;
  `POST {url}payments`; CPF enviado só com dígitos.
- Cartão sem `RemoteIp` → `ArgumentException` sem chamar o handler.
- Chave vazia → `AsaasException` sem chamar o handler.
- `400` com `errors[].code` → `ErrorCodes`; `401`/`403` → `IsMisconfigured`; `429`/`5xx`/timeout →
  `IsTransient`; `GET payments/{id}` com `404` → `null`.
- Webhook: token errado/ausente → `401` e serviço não chamado; token certo → `200`; mesmo `evt_` duas
  vezes → processado uma vez.
- Integração real (opcional, ignorada sem `Asaas__ApiKey` de Sandbox no ambiente): criar cliente,
  cobrança PIX e ler o QR Code. **Nunca** rodar testes contra Produção.

## 11. Proibido

- Chave ou token fixos no código ou no `appsettings*.json` versionado.
- Chave de Produção em desenvolvimento/homologação, ou testes automatizados contra Produção.
- Gravar, logar ou devolver número de cartão completo ou CCV (PCI-DSS). Pode gravar: últimos 4 dígitos,
  bandeira e `creditCardToken`.
- Logar a chave, o corpo do webhook ou dados pessoais (CPF, email); logue ids (`pay_`, `cus_`, `evt_`).
- `new HttpClient()` por chamada, ou chave em `DefaultRequestHeaders` de cliente compartilhado.
- Liberar pedido só pelo retorno do front-end ou pelo corpo do webhook sem conferir status/valor.
- Webhook sem validar `asaas-access-token`, sem idempotência, ou respondendo erro para evento ignorado.
- `double`/`float` para dinheiro; reenviar automaticamente um `400`.

## Checklist

- [ ] `AsaasSettings` com `Environment` (`Sandbox` padrão / `Production`) + seção `Asaas` nos `appsettings*.json` (sem segredos)
- [ ] Validação na subida: chave/token presentes, chave compatível com o ambiente, URL HTTPS
- [ ] DTOs camelCase com nulos ignorados; valores `decimal`, datas `yyyy-MM-dd`
- [ ] `IAsaasAppService` em Infra.Interfaces; `AsaasAppService` em Infra com `IHttpClientFactory`
- [ ] `AddHttpClient("Asaas")` com `BaseAddress` do ambiente, timeout e `User-Agent`; header `access_token`
- [ ] Erros 400/401/403/404/429/5xx/timeout mapeados para `AsaasException`
- [ ] `AsaasCustomerId` no usuário e `AsaasPaymentId` no pedido; `externalReference` = id do pedido
- [ ] Webhook com `asaas-access-token` (tempo constante), idempotência por `evt_`, conferência de status/valor, sempre 2xx
- [ ] Webhook cadastrado no painel do Sandbox **e** da Produção
- [ ] `Asaas__ApiKey` e `Asaas__WebhookToken` só em secrets (pipeline/cluster)
- [ ] Testes com handler falso + fluxo validado no Sandbox
