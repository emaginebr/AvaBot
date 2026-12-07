namespace AvaBot.Infra.Interfaces.Repository;

/// <summary>Pacotes de tokens avulsos (feature 028, FR-018). O saldo fica em avabot_agents.</summary>
public interface IAgentTokenPackRepository<T> where T : class
{
    Task<T> AddAsync(T pack);

    /// <summary>Mais recentes primeiro, com quem adicionou carregado.</summary>
    Task<List<T>> ListByAgentAsync(long agentId, int limit);
}
