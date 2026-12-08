using FluentValidation;
using ModelContextProtocol;
using AvaBot.Application.Services.AgentFunctions;

namespace AvaBot.API.Mcp;

/// <summary>
/// Converte as excecoes que escaparem de uma ferramenta nas mensagens em portugues que o assistente le. As
/// funcoes do agente ja chegam mapeadas pelo AgentFunctionRunner; aqui ficam os casos so do MCP.
/// </summary>
public static class McpErrorMapper
{
    public static string InternalErrorMessage(string toolName) => AgentFunctionErrors.InternalErrorMessage(toolName);

    public static bool IsKnown(Exception ex) => AgentFunctionErrors.IsKnown(ex)
        || ex is ValidationException or McpException;

    public static string ToMessage(Exception ex, string toolName) => ex switch
    {
        ValidationException validation => string.Join("; ", validation.Errors.Select(e => e.ErrorMessage)),
        McpException => ex.Message,
        _ => AgentFunctionErrors.ToMessage(ex, toolName)
    };
}
