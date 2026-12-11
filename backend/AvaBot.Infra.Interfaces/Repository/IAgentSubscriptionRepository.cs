namespace AvaBot.Infra.Interfaces.Repository;

/// <summary>Assinaturas dos planos dos agentes (feature 032).</summary>
public interface IAgentSubscriptionRepository<T> where T : class
{
    Task<T?> GetByIdAsync(long agentSubscriptionId);

    /// <summary>A assinatura Active ou Overdue do agente (no maximo uma).</summary>
    Task<T?> GetActiveByAgentAsync(long agentId);

    /// <summary>A assinatura Pending mais recente do agente.</summary>
    Task<T?> GetPendingByAgentAsync(long agentId);

    Task<T?> GetByGatewayIdAsync(string gatewaySubscriptionId);

    Task<T> AddAsync(T subscription);

    Task<T> UpdateAsync(T subscription);

    /// <summary>Assinaturas Overdue com overdue_since ate hoje, com o agente carregado.</summary>
    Task<List<T>> ListOverdueAsync(DateOnly today);

    /// <summary>Assinaturas Canceled com ends_at ja passado, com o agente carregado.</summary>
    Task<List<T>> ListCanceledEndingAsync(DateTime now);

    /// <summary>Todas as assinaturas do agente, mais recentes primeiro (poucas por agente).</summary>
    Task<List<T>> ListByAgentAsync(long agentId);

    /// <summary>Assinaturas Active ou Overdue com assinatura no provedor de pagamentos (conciliacao das renovacoes).</summary>
    Task<List<T>> ListCurrentAsync();

    /// <summary>
    /// Ids dos agentes em plano pago (plan_key diferente de <paramref name="freePlanKey"/>) com plan_renews_at
    /// ate <paramref name="renewsBefore"/> e sem assinatura Active, Overdue ou Canceled com ends_at pendente
    /// (research R9).
    /// </summary>
    Task<List<long>> ListAgentIdsWithoutSubscriptionAsync(string freePlanKey, DateTime renewsBefore);
}
