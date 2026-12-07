using AvaBot.DTO;

namespace AvaBot.Infra.Interfaces.Repository;

/// <summary>Registros de consumo de tokens (feature 026).</summary>
public interface IAiUsageRepository<T> where T : class
{
    Task CreateManyAsync(IReadOnlyList<T> records);

    /// <summary>
    /// Somas por dia de Brasilia (UTC-3), agente e tipo de uso, de created_at em [fromUtc, toUtc),
    /// so dos agentes de que o usuario e membro.
    /// </summary>
    Task<List<AiUsageDailyAggregate>> GetDailyAggregatesAsync(long userId, DateTime fromUtc, DateTime toUtc);
}

public class AiUsageDailyAggregate
{
    public DateTime Day { get; set; }
    public long AgentId { get; set; }
    public string AgentName { get; set; } = string.Empty;
    public AiUsageType UsageType { get; set; }
    public long InputTokens { get; set; }
    public long OutputTokens { get; set; }
    public int Requests { get; set; }
}
