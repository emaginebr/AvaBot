namespace AvaBot.Infra.Interfaces.Repository;

/// <summary>Saldo mensal de tokens por agente (feature 027). Debitos e bloqueios sao UPDATEs atomicos.</summary>
public interface IAgentTokenBalanceRepository<T> where T : class
{
    /// <summary>Cria a linha do mes com a cota dada, se ainda nao existir (ON CONFLICT DO NOTHING).</summary>
    Task EnsurePeriodAsync(long agentId, DateOnly periodStart, long quotaTokens);

    Task<T?> GetAsync(long agentId, DateOnly periodStart);

    Task AddUsedAsync(long agentId, DateOnly periodStart, long tokens);

    Task IncrementBlockedAsync(long agentId, DateOnly periodStart);
}
