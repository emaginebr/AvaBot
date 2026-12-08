namespace AvaBot.Infra.Interfaces.Repository;

/// <summary>Historico de compras dos agentes (feature 031).</summary>
public interface IAgentPurchaseRepository<T> where T : class
{
    Task<T> AddAsync(T purchase);

    /// <summary>Uma pagina do agente, mais recentes primeiro, com Agent e User carregados, e o total.</summary>
    Task<(List<T> Items, int Total)> ListByAgentAsync(long agentId, int page, int pageSize);

    /// <summary>Uma pagina dos agentes informados, mais recentes primeiro, com Agent e User carregados, e o total.</summary>
    Task<(List<T> Items, int Total)> ListByAgentsAsync(IReadOnlyCollection<long> agentIds, int page, int pageSize);
}
