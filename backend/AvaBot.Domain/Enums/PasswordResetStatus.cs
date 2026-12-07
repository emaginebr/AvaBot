namespace AvaBot.Domain.Enums;

/// <summary>Situacao gravada do link de recuperacao. "Vencido" e derivado (pendente com expires_at vencido).</summary>
public enum PasswordResetStatus
{
    Pending = 1,
    Used = 2,
    Cancelled = 3
}
