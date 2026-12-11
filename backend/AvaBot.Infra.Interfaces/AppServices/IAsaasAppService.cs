using AvaBot.DTO.Asaas;

namespace AvaBot.Infra.Interfaces.AppServices;

/// <summary>
/// Cliente da API REST v3 do Asaas (feature 032, skill dotnet-asaas). Toda falha vira AsaasException (mensagem
/// fixa). Sem chave configurada, lanca AsaasException.NotConfigured sem chamar a rede.
/// </summary>
public interface IAsaasAppService
{
    /// <summary>Pagamento ligado (ha Asaas:ApiKey).</summary>
    bool IsConfigured { get; }

    // Clientes
    Task<AsaasCustomerInfo?> FindCustomerByCpfCnpjAsync(string cpfCnpj, CancellationToken cancellationToken = default);
    Task<AsaasCustomerInfo> CreateCustomerAsync(AsaasCustomerRequest request, CancellationToken cancellationToken = default);

    // Cobrancas
    Task<AsaasPaymentInfo> CreatePaymentAsync(AsaasPaymentRequest request, CancellationToken cancellationToken = default);
    /// <summary>Nulo quando a cobranca nao existe (404).</summary>
    Task<AsaasPaymentInfo?> GetPaymentAsync(string paymentId, CancellationToken cancellationToken = default);
    /// <summary>Apaga a cobranca. Uma cobranca que ja nao existe (404) conta como apagada.</summary>
    Task DeletePaymentAsync(string paymentId, CancellationToken cancellationToken = default);
    Task<AsaasPixQrCodeInfo> GetPixQrCodeAsync(string paymentId, CancellationToken cancellationToken = default);
    /// <summary>
    /// Linha digitavel do boleto. O endereco do PDF (AsaasPaymentInfo.BankSlipUrl) fica so no servidor: o PDF e baixado
    /// por DownloadBankSlipAsync e entregue pela propria API (feature 038).
    /// </summary>
    Task<AsaasBoletoInfo> GetBoletoAsync(string paymentId, CancellationToken cancellationToken = default);
    /// <summary>
    /// Feature 038 (research R1): baixa o PDF do boleto (AsaasPaymentInfo.BankSlipUrl). So aceita URL https em asaas.com
    /// ou *.asaas.com (protecao contra SSRF), ate 5 MB e comecando com %PDF; nao envia a chave de API. Devolve
    /// <c>null</c> quando a URL nao e permitida, a cobranca/arquivo nao existe (404) ou o arquivo nao e um PDF valido.
    /// Rede, timeout, 401/403/429/5xx viram AsaasException (transitoria nos casos de rede, 429 e 5xx). A URL nunca e
    /// logada.
    /// </summary>
    Task<byte[]?> DownloadBankSlipAsync(string bankSlipUrl, CancellationToken cancellationToken = default);

    // Cartao (feature 034)
    /// <summary>
    /// POST creditCard/tokenizeCreditCard: gera o token do cartao para o cliente. Exige RemoteIp. O corpo e a resposta
    /// nunca sao logados; o token so e devolvido ao chamador.
    /// </summary>
    Task<AsaasTokenizeResult> TokenizeCreditCardAsync(AsaasTokenizeRequest request, CancellationToken cancellationToken = default);

    // Assinaturas
    Task<AsaasSubscriptionInfo> CreateSubscriptionAsync(AsaasSubscriptionRequest request, CancellationToken cancellationToken = default);
    /// <summary>GET subscriptions/{id} (feature 033: conferir o nextDueDate na conciliacao). 404 devolve nulo.</summary>
    Task<AsaasSubscriptionInfo?> GetSubscriptionAsync(string subscriptionId, CancellationToken cancellationToken = default);
    /// <summary>PUT subscriptions/{id}.</summary>
    Task<AsaasSubscriptionInfo> UpdateSubscriptionAsync(string subscriptionId, AsaasSubscriptionUpdateRequest request, CancellationToken cancellationToken = default);
    /// <summary>Apaga a assinatura e as cobrancas pendentes dela. 404 conta como apagada.</summary>
    Task DeleteSubscriptionAsync(string subscriptionId, CancellationToken cancellationToken = default);
    /// <summary>GET subscriptions/{id}/payments.</summary>
    Task<AsaasListResponse<AsaasPaymentInfo>> ListSubscriptionPaymentsAsync(string subscriptionId, CancellationToken cancellationToken = default);
    /// <summary>PUT subscriptions/{id}/creditCard: troca o cartao das proximas cobrancas.</summary>
    Task<AsaasSubscriptionInfo> UpdateSubscriptionCreditCardAsync(string subscriptionId, AsaasSubscriptionCreditCardRequest request, CancellationToken cancellationToken = default);
}
