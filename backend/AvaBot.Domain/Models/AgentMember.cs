namespace AvaBot.Domain.Models;

/// <summary>
/// Usuario com acesso total a um agente (feature 023). O dono (Agent.OwnerUserId) sempre e membro.
/// </summary>
public class AgentMember
{
    public long AgentId { get; set; }
    public long UserId { get; set; }
    public long? InvitedByUserId { get; set; }
    public DateTime CreatedAt { get; set; }

    public Agent? Agent { get; set; }
    public User? User { get; set; }
    public User? InvitedBy { get; set; }
}
