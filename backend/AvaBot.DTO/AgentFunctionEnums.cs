namespace AvaBot.DTO;

/// <summary>Origem de uma funcao do agente executada (feature 029). Valores novos entram no fim.</summary>
public enum AgentFunctionSource
{
    /// <summary>Assistente externo conectado ao MCP com o token do agente.</summary>
    Token = 1,
    /// <summary>O proprio agente, na conversa do painel (chat flutuante do dashboard).</summary>
    Panel = 2
}

public static class AgentFunctionSourceNames
{
    /// <summary>Valor no JSON: token ou panel.</summary>
    public static string ToKey(this AgentFunctionSource source) => source == AgentFunctionSource.Panel ? "panel" : "token";
}
