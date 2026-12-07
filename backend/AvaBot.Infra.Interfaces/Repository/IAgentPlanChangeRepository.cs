namespace AvaBot.Infra.Interfaces.Repository;

/// <summary>Historico de planos do agente (feature 028, FR-011).</summary>
public interface IAgentPlanChangeRepository<T> where T : class
{
    Task<T> AddAsync(T change);

    /// <summary>Mais recentes primeiro, com o usuario que trocou carregado.</summary>
    Task<List<T>> ListByAgentAsync(long agentId, int limit);
}
