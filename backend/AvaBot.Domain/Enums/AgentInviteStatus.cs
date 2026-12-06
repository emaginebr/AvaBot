namespace AvaBot.Domain.Enums;

/// <summary>Situacao gravada do convite. "Expirado" e derivado (pendente com expires_at vencido).</summary>
public enum AgentInviteStatus
{
    Pending = 1,
    Accepted = 2,
    Cancelled = 3
}
