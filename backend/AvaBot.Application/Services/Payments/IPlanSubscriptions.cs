using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Settings;

namespace AvaBot.Application.Services.Payments;

/// <summary>
/// O que a troca de plano do painel (AgentPlanService.ChangeAsync, T042) usa da assinatura. Implementado pelo
/// SubscriptionService; fica numa interface para o AgentPlanService nao criar dependencia circular.
/// </summary>
public interface IPlanSubscriptions
{
    /// <summary>A assinatura Active ou Overdue do agente, ou nulo.</summary>
    Task<AgentSubscription?> GetCurrentAsync(long agentId);

    /// <summary>
    /// Downgrade pago ou troca de anual para mensal (T041): grava o agendamento e atualiza o valor e o ciclo no Asaas
    /// (updatePendingPayments=false). O plano e o ciclo atuais da assinatura limpam o agendamento.
    /// </summary>
    Task ScheduleChangeAsync(Agent agent, AgentSubscription subscription, PlanDefinition target, BillingCycle cycle);

    /// <summary>
    /// Cancelamento (T041): apaga a assinatura no Asaas, marca Canceled com ends_at = plan_renews_at, cancela as
    /// compras pendentes e avisa o dono. O plano continua ate ends_at. Feature 033: com a conta congelada (periodo ja
    /// vencido), o agente vai na hora para o Gratuito.
    /// </summary>
    Task CancelAsync(Agent agent, AgentSubscription subscription, long userId);

    /// <summary>
    /// Feature 033: compra a pagar do agente (a renovacao em aberto da assinatura atual ou a primeira cobranca de uma
    /// assinatura pendente), para o botao "Pagar agora" da conta congelada. Nula sem compra pendente.
    /// </summary>
    Task<long?> GetPendingPurchaseIdAsync(long agentId);
}
