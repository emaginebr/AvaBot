namespace AvaBot.Domain.Models;

/// <summary>
/// Feature 041 (FR-012): uma alteracao de limite do atendimento ou do teto diario de um agente. Valor nulo = padrao.
/// </summary>
public class AgentSecurityChange
{
    public long SecurityChangeId { get; set; }
    public long AgentId { get; set; }
    public long UserId { get; set; }
    public string Setting { get; set; } = "";
    public int? OldValue { get; set; }
    public int? NewValue { get; set; }
    public DateTime CreatedAt { get; set; }

    public virtual Agent Agent { get; set; } = null!;
}
