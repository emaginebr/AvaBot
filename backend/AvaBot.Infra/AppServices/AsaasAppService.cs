using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using AvaBot.DTO.Asaas;
using AvaBot.DTO.Settings;
using AvaBot.Infra.Interfaces.AppServices;

namespace AvaBot.Infra.AppServices;

/// <summary>
/// Cliente da API REST v3 do Asaas (feature 032, skill dotnet-asaas, secao 4). Header access_token por
/// requisicao, JSON camelCase sem nulos. Nunca loga corpo de requisicao nem de resposta: so o metodo, a rota
/// sem query, o status e os ids. As excecoes tem mensagens fixas.
/// </summary>
public class AsaasAppService : IAsaasAppService
{
    public const string HTTP_CLIENT_NAME = "Asaas";
    public const string RemoteIpRequiredMessage = "O IP do comprador é obrigatório no pagamento com cartão.";

    private static readonly JsonSerializerOptions JSON_OPTIONS = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNameCaseInsensitive = true
    };

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly AsaasSettings _settings;
    private readonly ILogger<AsaasAppService> _logger;

    public AsaasAppService(IHttpClientFactory httpClientFactory, IOptions<AsaasSettings> settings, ILogger<AsaasAppService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _settings = settings.Value;
        _logger = logger;
    }

    public bool IsConfigured => _settings.IsConfigured;

    // ---------- Clientes ----------

    public async Task<AsaasCustomerInfo?> FindCustomerByCpfCnpjAsync(string cpfCnpj, CancellationToken cancellationToken = default)
    {
        var digits = OnlyDigits(cpfCnpj);
        if (digits.Length == 0)
            throw new ArgumentException("CPF ou CNPJ vazio.", nameof(cpfCnpj));

        var list = await SendAsync<AsaasListResponse<AsaasCustomerInfo>>(HttpMethod.Get,
            $"customers?cpfCnpj={Uri.EscapeDataString(digits)}", null, cancellationToken);
        return list.Data.FirstOrDefault(c => !c.Deleted && !string.IsNullOrWhiteSpace(c.Id));
    }

    public async Task<AsaasCustomerInfo> CreateCustomerAsync(AsaasCustomerRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        request.CpfCnpj = OnlyDigits(request.CpfCnpj);
        var customer = await SendAsync<AsaasCustomerInfo>(HttpMethod.Post, "customers", request, cancellationToken);
        _logger.LogInformation("Asaas ({Environment}) criou o cliente {CustomerId}", _settings.Environment, customer.Id);
        return customer;
    }

    // ---------- Cobrancas ----------

    public async Task<AsaasPaymentInfo> CreatePaymentAsync(AsaasPaymentRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.BillingType == AsaasBillingType.CREDIT_CARD && string.IsNullOrWhiteSpace(request.RemoteIp))
            throw new ArgumentException(RemoteIpRequiredMessage, nameof(request));

        var payment = await SendAsync<AsaasPaymentInfo>(HttpMethod.Post, "payments", request, cancellationToken);
        _logger.LogInformation("Asaas ({Environment}) criou a cobrança {PaymentId} ({BillingType}, {Value}) com status {Status}",
            _settings.Environment, payment.Id, payment.BillingType, payment.Value, payment.Status);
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

    public async Task DeletePaymentAsync(string paymentId, CancellationToken cancellationToken = default)
    {
        try
        {
            await SendAsync<JsonElement>(HttpMethod.Delete, $"payments/{Escape(paymentId)}", null, cancellationToken);
        }
        catch (AsaasException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            // ja nao existe: conta como apagada
        }
    }

    public Task<AsaasPixQrCodeInfo> GetPixQrCodeAsync(string paymentId, CancellationToken cancellationToken = default)
        => SendAsync<AsaasPixQrCodeInfo>(HttpMethod.Get, $"payments/{Escape(paymentId)}/pixQrCode", null, cancellationToken);

    public Task<AsaasBoletoInfo> GetBoletoAsync(string paymentId, CancellationToken cancellationToken = default)
        => SendAsync<AsaasBoletoInfo>(HttpMethod.Get, $"payments/{Escape(paymentId)}/identificationField", null, cancellationToken);

    // ---------- Assinaturas ----------

    public async Task<AsaasSubscriptionInfo> CreateSubscriptionAsync(AsaasSubscriptionRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.BillingType == AsaasBillingType.CREDIT_CARD && request.CreditCard != null && string.IsNullOrWhiteSpace(request.RemoteIp))
            throw new ArgumentException(RemoteIpRequiredMessage, nameof(request));

        var subscription = await SendAsync<AsaasSubscriptionInfo>(HttpMethod.Post, "subscriptions", request, cancellationToken);
        _logger.LogInformation("Asaas ({Environment}) criou a assinatura {SubscriptionId} ({BillingType}, {Cycle}, {Value})",
            _settings.Environment, subscription.Id, subscription.BillingType, subscription.Cycle, subscription.Value);
        return subscription;
    }

    public async Task<AsaasSubscriptionInfo?> GetSubscriptionAsync(string subscriptionId, CancellationToken cancellationToken = default)
    {
        try
        {
            return await SendAsync<AsaasSubscriptionInfo>(HttpMethod.Get, $"subscriptions/{Escape(subscriptionId)}", null, cancellationToken);
        }
        catch (AsaasException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

        public Task<AsaasSubscriptionInfo> UpdateSubscriptionAsync(string subscriptionId, AsaasSubscriptionUpdateRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return SendAsync<AsaasSubscriptionInfo>(HttpMethod.Put, $"subscriptions/{Escape(subscriptionId)}", request, cancellationToken);
    }

    public async Task DeleteSubscriptionAsync(string subscriptionId, CancellationToken cancellationToken = default)
    {
        try
        {
            await SendAsync<JsonElement>(HttpMethod.Delete, $"subscriptions/{Escape(subscriptionId)}", null, cancellationToken);
        }
        catch (AsaasException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            // ja nao existe: conta como apagada
        }
    }

    public Task<AsaasListResponse<AsaasPaymentInfo>> ListSubscriptionPaymentsAsync(string subscriptionId, CancellationToken cancellationToken = default)
        => SendAsync<AsaasListResponse<AsaasPaymentInfo>>(HttpMethod.Get, $"subscriptions/{Escape(subscriptionId)}/payments", null, cancellationToken);

    public Task<AsaasSubscriptionInfo> UpdateSubscriptionCreditCardAsync(string subscriptionId, AsaasSubscriptionCreditCardRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.RemoteIp))
            throw new ArgumentException(RemoteIpRequiredMessage, nameof(request));
        return SendAsync<AsaasSubscriptionInfo>(HttpMethod.Put, $"subscriptions/{Escape(subscriptionId)}/creditCard", request, cancellationToken);
    }

    // ---------- Cartao (feature 034) ----------

    public async Task<AsaasTokenizeResult> TokenizeCreditCardAsync(AsaasTokenizeRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.RemoteIp))
            throw new ArgumentException(RemoteIpRequiredMessage, nameof(request));

        var result = await SendAsync<AsaasTokenizeResult>(HttpMethod.Post, "creditCard/tokenizeCreditCard", request, cancellationToken);
        // So a bandeira: nunca o token, o corpo da requisicao nem o da resposta.
        _logger.LogInformation("Asaas ({Environment}) tokenizou um cartão {Brand} do cliente {CustomerId}",
            _settings.Environment, result.CreditCardBrand, request.Customer);
        return result;
    }

    // ---------- HTTP ----------

    private async Task<T> SendAsync<T>(HttpMethod method, string path, object? payload, CancellationToken cancellationToken)
    {
        if (!_settings.IsConfigured)
            throw AsaasException.NotConfigured();

        var route = RouteForLog(path);
        var client = _httpClientFactory.CreateClient(HTTP_CLIENT_NAME);
        using var request = new HttpRequestMessage(method, path);
        if (payload != null)
            request.Content = JsonContent.Create(payload, payload.GetType(), options: JSON_OPTIONS);
        // Chave por requisicao: nunca em DefaultRequestHeaders de um HttpClient compartilhado.
        request.Headers.TryAddWithoutValidation("access_token", _settings.ApiKey.Trim());

        HttpResponseMessage response;
        try
        {
            response = await client.SendAsync(request, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Asaas ({Environment}) {Method} {Route} falhou: {Error}", _settings.Environment, method, route, ex.GetType().Name);
            throw new AsaasException("Asaas indisponível no momento.", inner: ex);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
                throw await BuildExceptionAsync(method, route, response, cancellationToken);

            _logger.LogDebug("Asaas ({Environment}) {Method} {Route} -> {Status}", _settings.Environment, method, route, (int)response.StatusCode);

            if (typeof(T) == typeof(JsonElement) && response.Content.Headers.ContentLength == 0)
                return default!;

            T? body;
            try
            {
                body = await response.Content.ReadFromJsonAsync<T>(JSON_OPTIONS, cancellationToken);
            }
            catch (Exception ex) when (ex is JsonException or NotSupportedException)
            {
                throw new AsaasException("Asaas: resposta inválida.", response.StatusCode);
            }

            return body ?? throw new AsaasException("Asaas: resposta vazia.", response.StatusCode);
        }
    }

    private async Task<AsaasException> BuildExceptionAsync(HttpMethod method, string route, HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var status = response.StatusCode;
        AsaasErrorResponse? error = null;
        try
        {
            error = await response.Content.ReadFromJsonAsync<AsaasErrorResponse>(JSON_OPTIONS, cancellationToken);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            // corpo vazio ou nao-JSON
        }

        // So os codigos: a descricao do Asaas pode ecoar dados pessoais.
        var codes = error?.Errors?.Select(e => e.Code).Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c!).ToList()
            ?? new List<string>();

        _logger.LogWarning("Asaas ({Environment}) {Method} {Route} respondeu HTTP {Status} com códigos {Codes}",
            _settings.Environment, method, route, (int)status, string.Join(",", codes));

        return status switch
        {
            HttpStatusCode.Unauthorized => new AsaasException("Asaas: chave de API inválida ou de outro ambiente.", status, codes),
            HttpStatusCode.Forbidden => new AsaasException("Asaas: sem permissão para esta operação.", status, codes),
            HttpStatusCode.NotFound => new AsaasException("Asaas: recurso não encontrado.", status, codes),
            (HttpStatusCode)429 => new AsaasException("Asaas: limite de requisições atingido.", status, codes),
            HttpStatusCode.BadRequest => new AsaasException("Asaas: dados recusados.", status, codes),
            _ => new AsaasException($"Asaas: HTTP {(int)status}.", status, codes)
        };
    }

    /// <summary>Rota sem a query (a busca de cliente leva o CPF na query).</summary>
    private static string RouteForLog(string path)
    {
        var query = path.IndexOf('?');
        return query >= 0 ? path[..query] : path;
    }

    private static string Escape(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
            throw new ArgumentException("Id do Asaas vazio.", nameof(id));
        return Uri.EscapeDataString(id.Trim());
    }

    private static string OnlyDigits(string? value) => new((value ?? string.Empty).Where(char.IsAsciiDigit).ToArray());
}
