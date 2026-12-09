using AvaBot.DTO;

namespace AvaBot.Infra.Interfaces.Repository;

/// <summary>
/// Lotes de tokens com validade (feature 033, research R5/R6). Valido = nao revogado, starts_at &lt;= agora &lt;
/// expires_at e com restante. O debito trava os lotes do agente (SELECT ... FOR UPDATE) numa transacao.
/// </summary>
public interface IAgentTokenLotRepository<T> where T : class
{
    /// <summary>
    /// Grava os lotes. Um lote que ja existe para a mesma compra e o mesmo inicio (indice unico
    /// ux_agent_token_lots_purchase_start) e ignorado: a mesma confirmacao aplicada duas vezes nao duplica.
    /// Devolve quantos foram gravados.
    /// </summary>
    Task<int> AddRangeAsync(IReadOnlyCollection<T> lots);

    /// <summary>Saldo valido por origem, proxima expiracao e proximo lote do plano a liberar.</summary>
    Task<TokenLotAvailability> GetAvailableAsync(long agentId, DateTime nowUtc);

    /// <summary>Ha algum lote valido com restante.</summary>
    Task<bool> HasAvailableAsync(long agentId, DateTime nowUtc);

    /// <summary>
    /// Debita dos lotes validos pela expiracao mais proxima (expires_at, source, lot_id), numa transacao com
    /// FOR UPDATE. Devolve o excedente perdoado (o que nao coube nos lotes); o saldo nunca fica negativo.
    /// </summary>
    Task<long> DebitAsync(long agentId, long tokens, DateTime nowUtc);

    /// <summary>
    /// Lotes para a tabela, do inicio mais recente para o mais antigo, sem os lotes que ainda nao foram liberados
    /// (a liberar, ou revogados antes de comecar).
    /// </summary>
    Task<(List<T> Items, int Total)> ListAsync(long agentId, DateTime nowUtc, int page, int pageSize);

    /// <summary>Revoga os lotes ainda nao vencidos e nao revogados gerados pela compra. Devolve quantos.</summary>
    Task<int> RevokeByPurchaseAsync(long agentPurchaseId, TokenLotRevokeReason reason, DateTime nowUtc);

    /// <summary>Revoga os lotes do plano do agente ativos ou a liberar. Devolve quantos.</summary>
    Task<int> RevokePlanLotsAsync(long agentId, TokenLotRevokeReason reason, DateTime nowUtc);
}

/// <summary>Saldo valido de um agente num instante (feature 033).</summary>
public sealed record TokenLotAvailability(
    long PlanTokens,
    long PurchasedTokens,
    DateTime? NextExpiresAt,
    long NextExpiresTokens,
    DateTime? NextPlanCreditAt,
    long NextPlanCreditTokens)
{
    public static readonly TokenLotAvailability Empty = new(0, 0, null, 0, null, 0);

    public long AvailableTokens => PlanTokens + PurchasedTokens;
}
