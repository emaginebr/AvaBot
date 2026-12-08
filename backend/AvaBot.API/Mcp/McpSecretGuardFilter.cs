using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using AvaBot.Application.Services.AgentFunctions;

namespace AvaBot.API.Mcp;

/// <summary>
/// Guarda de segredos (FR-014): qualquer chamada cujos argumentos tragam um campo de credencial e recusada por
/// inteiro, antes de a ferramenta rodar, para que nada seja gravado. A lista e a mensagem sao as do
/// AgentFunctionSecretGuard, que o runner tambem aplica no chat do painel.
/// </summary>
public static class McpSecretGuardFilter
{
    public static IReadOnlySet<string> ForbiddenKeys => AgentFunctionSecretGuard.ForbiddenKeys;

    public static string RefusalMessage(string fieldName) => AgentFunctionSecretGuard.RefusalMessage(fieldName);

    public static string? FindForbiddenKey(IDictionary<string, System.Text.Json.JsonElement>? arguments) =>
        AgentFunctionSecretGuard.FindForbiddenKey(arguments?.Keys);

    public static McpRequestFilter<CallToolRequestParams, CallToolResult> Create()
    {
        return next => async (context, cancellationToken) =>
        {
            var forbidden = FindForbiddenKey(context.Params?.Arguments);
            if (forbidden != null)
                return McpToolResults.Error(RefusalMessage(forbidden));

            return await next(context, cancellationToken);
        };
    }
}
