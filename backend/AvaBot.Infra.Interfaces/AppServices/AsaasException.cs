using System.Net;

namespace AvaBot.Infra.Interfaces.AppServices;

/// <summary>
/// Qualquer falha do Asaas (feature 032, skill dotnet-asaas). A mensagem e sempre fixa: nunca traz o corpo da
/// resposta, a descricao do Asaas (pode ecoar dados pessoais), a chave nem dados do cartao.
/// </summary>
public class AsaasException : Exception
{
    public const string NotConfiguredMessage = "Asaas: pagamento desligado (Asaas__ApiKey não configurado).";
    public const string CardRefusedCode = "invalid_creditCard";

    public HttpStatusCode? StatusCode { get; }

    /// <summary>Codigos do Asaas (ex.: invalid_cpfCnpj, invalid_creditCard). Nunca a descricao.</summary>
    public IReadOnlyList<string> ErrorCodes { get; }

    /// <summary>Sem chave: a rede nao foi chamada.</summary>
    public bool IsNotConfigured { get; }

    public AsaasException(string message, HttpStatusCode? statusCode = null,
        IReadOnlyList<string>? errorCodes = null, Exception? inner = null, bool notConfigured = false)
        : base(message, inner)
    {
        StatusCode = statusCode;
        ErrorCodes = errorCodes ?? Array.Empty<string>();
        IsNotConfigured = notConfigured;
    }

    public static AsaasException NotConfigured() => new(NotConfiguredMessage, notConfigured: true);

    /// <summary>Rede, timeout, 429 e 5xx: vale tentar de novo (em segundo plano).</summary>
    public bool IsTransient => !IsNotConfigured
        && (StatusCode is null || StatusCode == (HttpStatusCode)429 || (int)StatusCode >= 500);

    /// <summary>Sem chave, ou 401/403 (chave errada, de outro ambiente ou sem permissao): erro de implantacao.</summary>
    public bool IsMisconfigured => IsNotConfigured || StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden;

    /// <summary>400 com dados recusados (validacao do Asaas).</summary>
    public bool IsBadRequest => StatusCode == HttpStatusCode.BadRequest;

    /// <summary>400 de recusa do cartao (invalid_creditCard): o emissor nao autorizou.</summary>
    public bool IsCardRefused => IsBadRequest
        && ErrorCodes.Any(c => string.Equals(c, CardRefusedCode, StringComparison.OrdinalIgnoreCase));

    /// <summary>O cliente (cus_...) nao existe mais neste ambiente.</summary>
    public bool IsInvalidCustomer => StatusCode == HttpStatusCode.NotFound
        || (IsBadRequest && ErrorCodes.Any(c => string.Equals(c, "invalid_customer", StringComparison.OrdinalIgnoreCase)));
}
