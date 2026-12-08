using AvaBot.DTO;

namespace AvaBot.Infra.Interfaces.Repository;

/// <summary>Historico de compras dos agentes (feature 031).</summary>
public interface IAgentPurchaseRepository<T> where T : class
{
    Task<T> AddAsync(T purchase);

    /// <summary>Uma pagina do agente, mais recentes primeiro, com Agent e User carregados, e o total.</summary>
    Task<(List<T> Items, int Total)> ListByAgentAsync(long agentId, int page, int pageSize);

    /// <summary>Uma pagina dos agentes informados, mais recentes primeiro, com Agent e User carregados, e o total.</summary>
    Task<(List<T> Items, int Total)> ListByAgentsAsync(IReadOnlyCollection<long> agentIds, int page, int pageSize);

    // ---------- Feature 032: pagamento ----------

    /// <summary>A compra (rastreada), com o agente carregado.</summary>
    Task<T?> GetByIdAsync(long agentPurchaseId);

    /// <summary>A compra da cobranca pay_... (rastreada), com o agente carregado.</summary>
    Task<T?> GetByAsaasPaymentIdAsync(string asaasPaymentId);

    Task<T> UpdateAsync(T purchase);

    /// <summary>Compras Pending com cobranca no Asaas criadas antes de olderThan, mais antigas primeiro.</summary>
    Task<List<T>> ListPendingAsync(DateTime olderThan, int limit);

    /// <summary>A compra Pending mais recente do mesmo pacote de tokens do agente.</summary>
    Task<T?> GetPendingTokenPackAsync(long agentId, long tokens);

    /// <summary>Compras de uma assinatura (primeira cobranca e renovacoes), mais recentes primeiro, com o agente.</summary>
    Task<List<T>> ListBySubscriptionAsync(long agentSubscriptionId);

    /// <summary>
    /// Marca a compra como aplicada com um UPDATE atomico (applied_at IS NULL). Devolve false se outra requisicao
    /// ja aplicou: e o que garante que o credito ou o plano entra uma vez so.
    /// </summary>
    Task<bool> TryMarkAppliedAsync(long agentPurchaseId, DateTime appliedAt);

    /// <summary>
    /// Troca a situacao do pagamento com um UPDATE atomico, so se ela ainda for <paramref name="from"/>. Devolve
    /// false se outra requisicao ja trocou (ex.: dois avisos de estorno ao mesmo tempo).
    /// </summary>
    Task<bool> TryUpdateStatusAsync(long agentPurchaseId, PurchasePaymentStatus from, PurchasePaymentStatus to, DateTime checkedAt);
}
