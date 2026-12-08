using AvaBot.Application.Services.AiConfig;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Settings;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Application.Services.Plans;

/// <summary>
/// Gravacao de uma troca de plano (features 028/031/032): agente (plano, ciclo e datas), historico e cota do mes.
/// Compartilhada pela troca do painel (AgentPlanService) e pelas assinaturas (renovacao e volta ao Gratuito), sem
/// abrir transacao: o chamador decide. So plano, ciclo e datas mudam; Telegram, WhatsApp, Power BI, nome e imagem
/// ficam guardados (FR-010).
/// </summary>
internal static class PlanChangeApplier
{
    /// <param name="startedAt">Inicio do novo periodo (a troca usa agora; a renovacao, o fim do periodo anterior).</param>
    /// <param name="alwaysRecordHistory">Falso: so grava o historico quando o plano ou o ciclo mudam.</param>
    public static async Task ApplyAsync(
        IAgentRepository<Agent> agents,
        IAgentPlanChangeRepository<AgentPlanChange> planChanges,
        IAgentTokenBalanceRepository<AgentTokenBalance> balances,
        Agent agent, PlanDefinition target, BillingCycle cycle, DateTime startedAt, long? userId, DateTime now,
        bool alwaysRecordHistory = true)
    {
        var fromKey = agent.PlanKey;
        var fromCycle = agent.BillingCycle;
        var planChanged = fromKey != target.Key;

        agent.PlanKey = target.Key;
        agent.BillingCycle = cycle;
        agent.PlanStartedAt = startedAt;
        agent.PlanRenewsAt = Agent.RenewalFor(startedAt, cycle);
        await agents.UpdateAsync(agent);

        if (alwaysRecordHistory || planChanged || fromCycle != cycle)
        {
            await planChanges.AddAsync(new AgentPlanChange
            {
                AgentId = agent.AgentId,
                FromPlanKey = fromKey,
                ToPlanKey = target.Key,
                BillingCycle = cycle,
                ChangedByUserId = userId,
                Reason = PlanChangeReason.Changed,
                CreatedAt = now
            });
        }

        // A cota do mes corrente passa a ser a do plano novo; o consumo do mes fica (research R7 da feature 028).
        if (planChanged)
            await balances.SetQuotaAsync(agent.AgentId, TokenQuotaService.PeriodStartFor(now), Math.Max(0, target.MonthlyTokens));
    }
}
