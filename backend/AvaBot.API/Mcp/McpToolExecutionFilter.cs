using System.Diagnostics;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using AvaBot.API.Auth;

namespace AvaBot.API.Mcp;

/// <summary>
/// Envolve cada tools/call: cronometra, converte excecoes que escaparem da ferramenta em isError com
/// mensagem em portugues e escreve a linha de auditoria. Nunca loga o conteudo dos argumentos nem o token.
/// </summary>
public static class McpToolExecutionFilter
{
    public const string AuditCategory = "AvaBot.API.Mcp.Audit";

    public static McpRequestFilter<CallToolRequestParams, CallToolResult> Create(ILogger? fixedLogger = null)
    {
        return next => async (context, cancellationToken) =>
        {
            var toolName = context.Params?.Name ?? "?";
            var logger = fixedLogger ?? ResolveLogger(context);
            var stopwatch = Stopwatch.StartNew();
            CallToolResult? result = null;

            try
            {
                result = await next(context, cancellationToken);
                return result;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                if (!McpErrorMapper.IsKnown(ex))
                    logger.LogError(ex, "Erro inesperado ao executar a ferramenta MCP {Tool}", toolName);

                result = McpToolResults.Error(McpErrorMapper.ToMessage(ex, toolName));
                return result;
            }
            finally
            {
                stopwatch.Stop();
                WriteAudit(logger, context, toolName, result?.IsError != true, stopwatch.ElapsedMilliseconds);
            }
        };
    }

    private static ILogger ResolveLogger(RequestContext<CallToolRequestParams> context)
    {
        var factory = context.Services?.GetService<ILoggerFactory>();
        return factory?.CreateLogger(AuditCategory) ?? Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
    }

    private static void WriteAudit(ILogger logger, RequestContext<CallToolRequestParams> context, string toolName, bool success, long durationMs)
    {
        var level = IsReadOnly(context) ? LogLevel.Debug : LogLevel.Information;
        if (!logger.IsEnabled(level)) return;

        var user = context.User;
        var agentId = user?.FindFirst(ClaimsPrincipalExtensions.McpAgentIdClaim)?.Value ?? "-";
        var tokenId = user?.FindFirst(ClaimsPrincipalExtensions.McpTokenIdClaim)?.Value ?? "-";

        logger.Log(level, "MCP tool={Tool} agentId={AgentId} mcpTokenId={TokenId} sucesso={Success} durationMs={Duration}",
            toolName, agentId, tokenId, success, durationMs);
    }

    private static bool IsReadOnly(RequestContext<CallToolRequestParams> context)
    {
        return context.MatchedPrimitive is McpServerTool tool && tool.ProtocolTool.Annotations?.ReadOnlyHint == true;
    }
}
