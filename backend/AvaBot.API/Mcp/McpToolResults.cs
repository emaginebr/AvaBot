using System.Text.Json;
using ModelContextProtocol.Protocol;
using AvaBot.Application.Services.AgentFunctions;

namespace AvaBot.API.Mcp;

/// <summary>
/// Monta o CallToolResult das ferramentas: sucesso com o DTO em texto e em structuredContent;
/// erro com a mensagem em portugues (isError = true), sem o prefixo generico do SDK.
/// </summary>
public static class McpToolResults
{
    public static CallToolResult Ok<T>(T dto)
    {
        var json = JsonSerializer.Serialize(dto, McpJson.Options);
        return new CallToolResult
        {
            IsError = false,
            Content = [new TextContentBlock { Text = json }],
            StructuredContent = JsonSerializer.SerializeToElement(dto, McpJson.Options)
        };
    }

    public static CallToolResult Error(string message)
    {
        return new CallToolResult
        {
            IsError = true,
            Content = [new TextContentBlock { Text = message }]
        };
    }

    /// <summary>
    /// Converte o resultado do AgentFunctionRunner. A falha do modelo na pergunta de teste leva junto o
    /// resultado parcial (rodadas concluidas), num segundo bloco de texto.
    /// </summary>
    public static CallToolResult From(AgentFunctionResult result)
    {
        if (result.Success)
            return Ok(result.Data);

        var message = result.ErrorMessage ?? "Erro ao executar a ferramenta.";
        if (result.ErrorDetails == null)
            return Error(message);

        return new CallToolResult
        {
            IsError = true,
            Content =
            [
                new TextContentBlock { Text = message },
                new TextContentBlock { Text = JsonSerializer.Serialize(result.ErrorDetails, McpJson.Options) }
            ]
        };
    }
}
