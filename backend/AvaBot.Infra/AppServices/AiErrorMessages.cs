using System.ClientModel;
using Anthropic.Exceptions;

namespace AvaBot.Infra.AppServices;

/// <summary>
/// Mensagens amigaveis do teste de conexao (feature 027, contracts/api.md). Nunca repassam o corpo da
/// resposta do provedor nem a chave.
/// </summary>
public static class AiErrorMessages
{
    public const string KeyRejected = "Chave recusada pelo provedor.";
    public const string Forbidden = "A chave não tem permissão para usar este modelo.";
    public const string ModelNotFound = "Modelo não encontrado.";
    public const string RateLimited = "O provedor limitou as requisições agora. Tente novamente em instantes.";
    public const string Unreachable = "URL inacessível.";
    public const string Timeout = "O provedor não respondeu dentro do tempo esperado.";
    public const string ToolsUnsupported = "Este modelo não suporta ferramentas.";
    public const string Generic = "O provedor recusou a chamada. Confira o modelo e a URL.";

    public static string From(Exception ex, bool withTools) => ex switch
    {
        AnthropicUnauthorizedException => KeyRejected,
        AnthropicForbiddenException => Forbidden,
        AnthropicNotFoundException => ModelNotFound,
        AnthropicRateLimitException => RateLimited,
        AnthropicBadRequestException => withTools ? ToolsUnsupported + " Ou: " + Generic : Generic,
        AnthropicIOException => Unreachable,
        ClientResultException cre => FromStatus(cre.Status, withTools),
        HttpRequestException => Unreachable,
        UriFormatException => Unreachable,
        TaskCanceledException => Timeout,
        _ => Generic
    };

    private static string FromStatus(int status, bool withTools) => status switch
    {
        401 => KeyRejected,
        403 => Forbidden,
        404 => ModelNotFound,
        429 => RateLimited,
        400 when withTools => ToolsUnsupported + " Ou: " + Generic,
        0 => Unreachable,
        _ => Generic
    };
}
