using AvaBot.Domain.Models;

namespace AvaBot.Application.Services.Payments;

/// <summary>
/// Feature 035 (research R5): aplica as renovacoes com downgrade (ou anual para mensal) pagas antes do vencimento, que
/// ficaram aguardando apply_at. Implementado pelo SubscriptionService; fica numa interface para o AgentFreezeService
/// (que os canais usam) nao depender do SubscriptionService inteiro.
/// </summary>
public interface IScheduledRenewalApplier
{
    /// <summary>
    /// Aplica todas as compras pagas com apply_at &lt;= nowUtc e applied_at nulo (conciliacao). Idempotente: cada
    /// compra e reivindicada pelo UPDATE atomico de applied_at. Devolve quantas aplicou. Nunca lanca por uma compra.
    /// </summary>
    Task<int> ApplyDueScheduledRenewalsAsync(DateTime nowUtc, CancellationToken cancellationToken = default);

    /// <summary>
    /// Aplica, de forma preguicosa, a renovacao vencida do agente antes de decidir que ele esta congelado. O plano, o
    /// ciclo e as datas do <paramref name="agent"/> informado sao atualizados. Devolve true se aplicou alguma.
    /// </summary>
    Task<bool> ApplyDueForAgentAsync(Agent agent, DateTime nowUtc);
}
