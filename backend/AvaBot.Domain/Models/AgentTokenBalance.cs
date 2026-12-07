namespace AvaBot.Domain.Models;

/// <summary>
/// Saldo de tokens de um agente num mes (feature 027). A linha do mes nasce sob demanda com a cota
/// vigente; nao ha job de renovacao. Saldo = QuotaTokens - UsedTokens (pode ficar negativo: FR-019).
/// </summary>
public class AgentTokenBalance
{
    public long AgentId { get; set; }
    /// <summary>Dia 1 do mes, no horario de Brasilia.</summary>
    public DateOnly PeriodStart { get; set; }
    public long QuotaTokens { get; set; }
    public long UsedTokens { get; set; }
    public int BlockedMessages { get; set; }
    public DateTime UpdatedAt { get; set; }

    public Agent? Agent { get; set; }
}
