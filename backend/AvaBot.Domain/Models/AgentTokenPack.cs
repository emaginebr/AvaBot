namespace AvaBot.Domain.Models;

/// <summary>Pacote de tokens avulsos adicionado ao agente (feature 028, FR-018). Sempre pelo dono.</summary>
public class AgentTokenPack
{
    public long AgentTokenPackId { get; set; }
    public long AgentId { get; set; }
    public long Tokens { get; set; }
    public long AddedByUserId { get; set; }
    public DateTime CreatedAt { get; set; }

    public Agent? Agent { get; set; }
    public User? AddedBy { get; set; }
}
