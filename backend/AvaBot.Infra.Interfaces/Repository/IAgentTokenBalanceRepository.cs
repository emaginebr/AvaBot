namespace AvaBot.Infra.Interfaces.Repository;

/// <summary>
/// Estatistica do mes do calendario (Brasilia) por agente: consumo e mensagens bloqueadas (feature 027). Feature 033
/// (research R7): o saldo passou para os lotes de tokens; quota_tokens e gravado como 0 e nao e lido.
/// </summary>
public interface IAgentTokenBalanceRepository<T> where T : class
{
    /// <summary>Cria a linha do mes, se ainda nao existir (ON CONFLICT DO NOTHING). A cota e sempre 0 (feature 033).</summary>
    Task EnsurePeriodAsync(long agentId, DateOnly periodStart, long quotaTokens);

    Task<T?> GetAsync(long agentId, DateOnly periodStart);

    /// <summary>Soma ao consumo do mes e devolve o consumo e a cota depois do debito (nulo sem a linha).</summary>
    Task<TokenBalanceAfterDebit?> AddUsedAsync(long agentId, DateOnly periodStart, long tokens);

    Task IncrementBlockedAsync(long agentId, DateOnly periodStart);
}

/// <summary>Consumo e cota do mes logo depois de um debito.</summary>
public sealed record TokenBalanceAfterDebit(long UsedTokens, long QuotaTokens);
