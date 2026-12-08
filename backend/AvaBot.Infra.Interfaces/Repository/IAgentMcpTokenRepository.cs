namespace AvaBot.Infra.Interfaces.Repository;

/// <summary>Tokens de acesso MCP do agente (feature 029).</summary>
public interface IAgentMcpTokenRepository<T> where T : class
{
    /// <summary>Token ativo pelo hash SHA-256 do valor em claro, com o agente carregado; nulo se revogado ou inexistente.</summary>
    Task<T?> GetActiveByHashAsync(string tokenHash);

    /// <summary>Tokens do agente: ativos primeiro, depois revogados, mais recentes primeiro; com quem criou carregado.</summary>
    Task<List<T>> ListByAgentAsync(long agentId, int limit);

    Task<int> CountActiveAsync(long agentId);

    /// <summary>Token pelo id, filtrado pelo agente: id de outro agente responde como inexistente.</summary>
    Task<T?> GetByIdAsync(long agentId, long tokenId);

    Task<T> InsertAsync(T token);

    Task<T> UpdateAsync(T token);

    /// <summary>Grava o ultimo uso so se estiver vazio ou mais antigo que o intervalo (no maximo 1x/min).</summary>
    Task TouchLastUsedAsync(long tokenId, DateTime now, TimeSpan minInterval);
}
