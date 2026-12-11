using AvaBot.DTO;

namespace AvaBot.Domain.Models;

/// <summary>
/// Assinatura recorrente do plano do agente no provedor de pagamentos (feature 032, research R6). No maximo uma Active ou
/// Overdue por agente. Do cartao, so a bandeira e o final: o proprio provedor guarda o cartao das renovacoes.
/// </summary>
public class AgentSubscription
{
    public long AgentSubscriptionId { get; set; }
    public long AgentId { get; set; }
    /// <summary>Id da assinatura no provedor de pagamentos; nulo ate a criacao la.</summary>
    public string? GatewaySubscriptionId { get; set; }
    public string PlanKey { get; set; } = string.Empty;
    public BillingCycle BillingCycle { get; set; } = BillingCycle.Monthly;
    /// <summary>Valor por periodo (mensal = MonthlyPrice; anual = AnnualTotalPrice).</summary>
    public decimal Value { get; set; }
    public PaymentMethod PaymentMethod { get; set; }
    public AgentSubscriptionStatus Status { get; set; } = AgentSubscriptionStatus.Pending;
    /// <summary>Downgrade agendado para a proxima renovacao.</summary>
    public string? ScheduledPlanKey { get; set; }
    public BillingCycle? ScheduledBillingCycle { get; set; }
    public string? CardBrand { get; set; }
    public string? CardLast4 { get; set; }
    public DateOnly? NextDueDate { get; set; }
    /// <summary>Vencimento da cobranca em atraso.</summary>
    public DateOnly? OverdueSince { get; set; }
    /// <summary>Avisos de atraso enviados (0, 1 ou 2).</summary>
    public int OverdueNotices { get; set; }
    /// <summary>Fim do periodo pago, depois de cancelada.</summary>
    public DateTime? EndsAt { get; set; }
    public DateTime? CanceledAt { get; set; }
    public long? CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public Agent? Agent { get; set; }
    public User? CreatedBy { get; set; }
}
