using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Settings;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Application.Services.Plans;

/// <summary>
/// Gravacao de uma troca de plano (features 028/031/032/033): agente (plano, ciclo e datas) e historico. Compartilhada
/// pela troca do painel (AgentPlanService) e pelas assinaturas (renovacao e volta ao Gratuito), sem abrir transacao:
/// o chamador decide. So plano, ciclo e datas mudam; Telegram, WhatsApp, Power BI, nome e imagem ficam guardados
/// (FR-010). Feature 033 (research R7): a cota do mes saiu; os tokens do plano viram lotes (TokenLotService).
/// </summary>
internal static class PlanChangeApplier
{
    /// <param name="startedAt">Inicio do novo periodo (feature 033: o inicio do PlanPeriod no plano pago).</param>
    /// <param name="renewsAt">
    /// Fim da cobertura paga (feature 033: o fim do PlanPeriod). Nulo no Gratuito: um mes ou um ano apos o inicio,
    /// como na criacao do agente.
    /// </param>
    /// <param name="alwaysRecordHistory">Falso: so grava o historico quando o plano ou o ciclo mudam.</param>
    public static async Task ApplyAsync(
        IAgentRepository<Agent> agents,
        IAgentPlanChangeRepository<AgentPlanChange> planChanges,
        Agent agent, PlanDefinition target, BillingCycle cycle, DateTime startedAt, long? userId, DateTime now,
        bool alwaysRecordHistory = true, DateTime? renewsAt = null)
    {
        var fromKey = agent.PlanKey;
        var fromCycle = agent.BillingCycle;
        var planChanged = fromKey != target.Key;

        agent.PlanKey = target.Key;
        agent.BillingCycle = cycle;
        agent.PlanStartedAt = startedAt;
        agent.PlanRenewsAt = renewsAt ?? Agent.RenewalFor(startedAt, cycle);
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
    }
}
