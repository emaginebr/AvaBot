using AvaBot.DTO;

namespace AvaBot.Domain.Models;

/// <summary>
/// Registro de uso das funcoes do agente (feature 029, FR-015): uma linha por funcao executada pelo
/// token ou pelo chat do painel. Nao guarda argumentos nem resultado (podem ter conteudo de documentos).
/// </summary>
public class AgentFunctionLog
{
    public const int FunctionNameMaxLength = 80;
    public const int ErrorMessageMaxLength = 500;

    public long AgentFunctionLogId { get; set; }
    public long AgentId { get; set; }
    public string FunctionName { get; set; } = string.Empty;
    public AgentFunctionSource Source { get; set; } = AgentFunctionSource.Token;
    public long? AgentMcpTokenId { get; set; }
    /// <summary>Pessoa do chat do painel; nulo nas chamadas pelo token.</summary>
    public long? UserId { get; set; }
    public bool Success { get; set; }
    public string? ErrorMessage { get; set; }
    public DateTime CreatedAt { get; set; }

    public Agent? Agent { get; set; }
    public AgentMcpToken? Token { get; set; }
    public User? User { get; set; }
}
