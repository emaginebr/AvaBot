using AvaBot.DTO;

namespace AvaBot.Domain.Models;

/// <summary>Historico de planos do agente (feature 028, FR-011): uma linha por escolha ou troca.</summary>
public class AgentPlanChange
{
    public long AgentPlanChangeId { get; set; }
    public long AgentId { get; set; }
    /// <summary>Nulo na criacao do agente.</summary>
    public string? FromPlanKey { get; set; }
    public string ToPlanKey { get; set; } = string.Empty;
    public BillingCycle BillingCycle { get; set; } = BillingCycle.Monthly;
    /// <summary>Nulo na migracao.</summary>
    public long? ChangedByUserId { get; set; }
    public PlanChangeReason Reason { get; set; } = PlanChangeReason.Changed;
    public DateTime CreatedAt { get; set; }

    public Agent? Agent { get; set; }
    public User? ChangedBy { get; set; }
}
