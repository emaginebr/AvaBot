namespace AvaBot.Infra.Interfaces.Repository;

/// <summary>Membros de um agente (feature 023).</summary>
public interface IAgentMemberRepository<T> where T : class
{
    Task<bool> IsMemberAsync(long agentId, long userId);
    /// <summary>Membros do agente com o usuario carregado, o mais antigo primeiro.</summary>
    Task<List<T>> ListByAgentAsync(long agentId);
    Task<T> AddAsync(T member);
    /// <summary>Remove o vinculo; devolve false se ele nao existia.</summary>
    Task<bool> RemoveAsync(long agentId, long userId);
}
