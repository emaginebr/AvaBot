namespace AvaBot.Infra.Interfaces.Repository;

/// <summary>
/// Saldo mensal de tokens por agente (feature 027) e saldo avulso (feature 028). Debitos, creditos e
/// bloqueios sao UPDATEs atomicos.
/// </summary>
public interface IAgentTokenBalanceRepository<T> where T : class
{
    /// <summary>Cria a linha do mes com a cota dada, se ainda nao existir (ON CONFLICT DO NOTHING).</summary>
    Task EnsurePeriodAsync(long agentId, DateOnly periodStart, long quotaTokens);

    Task<T?> GetAsync(long agentId, DateOnly periodStart);

    /// <summary>Soma ao consumo do mes e devolve o consumo e a cota depois do debito (nulo sem a linha).</summary>
    Task<TokenBalanceAfterDebit?> AddUsedAsync(long agentId, DateOnly periodStart, long tokens);

    Task IncrementBlockedAsync(long agentId, DateOnly periodStart);

    /// <summary>Feature 028: a cota do mes passa a ser a do plano (troca de plano); o consumo fica.</summary>
    Task SetQuotaAsync(long agentId, DateOnly periodStart, long quotaTokens);

    /// <summary>Feature 028: plano e saldo avulso do agente, lidos sem rastreamento.</summary>
    Task<AgentQuotaState?> GetAgentQuotaStateAsync(long agentId);

    /// <summary>Feature 028: soma ao saldo avulso (pacote).</summary>
    Task AddExtraAsync(long agentId, long tokens);

    /// <summary>Feature 028: tira do saldo avulso o que excedeu a cota mensal.</summary>
    Task DebitExtraAsync(long agentId, long tokens);
}

/// <summary>Consumo e cota do mes logo depois de um debito.</summary>
public sealed record TokenBalanceAfterDebit(long UsedTokens, long QuotaTokens);

/// <summary>Plano e saldo avulso de um agente (feature 028).</summary>
public sealed record AgentQuotaState(string PlanKey, long ExtraTokenBalance);
