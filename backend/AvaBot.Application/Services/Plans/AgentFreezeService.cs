using AvaBot.Application.Services.Payments;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Application.Services.Plans;

/// <summary>Situacao de congelamento de um agente e a data de vencimento exibida.</summary>
public sealed record AgentFreezeState(bool Frozen, DateOnly? ExpiresOn)
{
    public static readonly AgentFreezeState NotFrozen = new(false, null);

    /// <summary>dd/MM/yyyy do vencimento (vazio sem data).</summary>
    public string ExpiresOnText => ExpiresOn?.ToString("dd/MM/yyyy") ?? string.Empty;
}

/// <summary>
/// Congelamento consultado pelos canais (feature 033, research R4). A regra fica no IAgentPlanPolicy.IsFrozen; aqui
/// so se carrega a assinatura, e so quando precisa: plano Gratuito ou periodo em dia respondem sem ir ao banco.
/// Feature 035 (research R5): com o periodo vencido, aplica antes a renovacao com downgrade ja paga que aguardava o
/// vencimento (IScheduledRenewalApplier), para nao haver janela entre o vencimento e a proxima conciliacao.
/// </summary>
public interface IAgentFreezeService
{
    Task<AgentFreezeState> GetAsync(Agent agent);
}

public class AgentFreezeService : IAgentFreezeService
{
    /// <summary>Visitante (site, widget, chat-config): a mesma resposta do agente suspenso.</summary>
    public const string UnavailableMessage = "Agente temporariamente indisponivel";

    /// <summary>Codigo do evento de erro do WebSocket com a conta congelada.</summary>
    public const string FrozenErrorCode = "plan_expired";

    private readonly IAgentSubscriptionRepository<AgentSubscription> _subscriptions;
    private readonly IAgentPlanPolicy _policy;
    private readonly TimeProvider _time;
    // Feature 035: sem ele (testes antigos), nada e aplicado aqui; a conciliacao aplica.
    private readonly IScheduledRenewalApplier? _renewals;

    public AgentFreezeService(IAgentSubscriptionRepository<AgentSubscription> subscriptions, IAgentPlanPolicy policy, TimeProvider time,
        IScheduledRenewalApplier? renewals = null)
    {
        _subscriptions = subscriptions;
        _policy = policy;
        _time = time;
        _renewals = renewals;
    }

    /// <summary>Chat do painel: "O plano deste agente venceu em {dd/MM/yyyy}. Pague para reativar."</summary>
    public static string PanelMessage(AgentFreezeState state) =>
        $"O plano deste agente venceu em {state.ExpiresOnText}. Pague para reativar.";

    /// <summary>MCP: "O plano do agente venceu em {dd/MM/yyyy}. O dono precisa pagar para reativar."</summary>
    public static string McpMessage(AgentFreezeState state) =>
        $"O plano do agente venceu em {state.ExpiresOnText}. O dono precisa pagar para reativar.";

    public async Task<AgentFreezeState> GetAsync(Agent agent)
    {
        var now = _time.GetUtcNow().UtcDateTime;
        if (!AgentPlanPolicy.IsPaidPlan(agent.PlanKey) || agent.PlanRenewsAt > now)
            return AgentFreezeState.NotFrozen;

        // Renovacao paga aguardando o vencimento: aplica agora e o periodo novo ja esta em dia.
        if (_renewals != null && await _renewals.ApplyDueForAgentAsync(agent, now)
            && (!AgentPlanPolicy.IsPaidPlan(agent.PlanKey) || agent.PlanRenewsAt > now))
            return AgentFreezeState.NotFrozen;

        var subscription = await CurrentAsync(_subscriptions, agent.AgentId);
        return _policy.IsFrozen(agent, subscription, now)
            ? new AgentFreezeState(true, PlanPeriod.ExpiresOn(agent.PlanRenewsAt))
            : AgentFreezeState.NotFrozen;
    }

    /// <summary>
    /// Assinatura que decide o congelamento: a ativa ou em atraso ou, sem ela, a cancelada que ainda espera o fim do
    /// periodo (ends_at preenchido). Nula sem nenhuma das duas.
    /// </summary>
    public static async Task<AgentSubscription?> CurrentAsync(IAgentSubscriptionRepository<AgentSubscription> subscriptions, long agentId)
    {
        var all = await subscriptions.ListByAgentAsync(agentId);
        return all.FirstOrDefault(s => s.Status is AgentSubscriptionStatus.Active or AgentSubscriptionStatus.Overdue)
            ?? all.FirstOrDefault(s => s.Status == AgentSubscriptionStatus.Canceled && s.EndsAt != null);
    }
}
