using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Asaas;

namespace AvaBot.Application.Services.Payments;

/// <summary>
/// Ponto de extensao das assinaturas (feature 032, T038-T044) chamado pelo PaymentApplyService e pelo
/// PaymentWebhookService. Implementado pelo SubscriptionService. Fica numa interface para o PaymentApplyService nao
/// depender do SubscriptionService (que nao depende de volta do AgentPlanService nem do PaymentApplyService).
/// </summary>
public interface ISubscriptionPaymentHook
{
    /// <summary>
    /// Dentro da transacao de ApplyAsync, logo depois de o plano da compra ser aplicado (ApplyPaidChangeAsync), quando
    /// a compra tem AgentSubscriptionId (primeira cobranca). T039: assinatura Active, next_due_date, a anterior
    /// apagada no Asaas e marcada Replaced. Uma excecao desfaz tudo (a compra continua pendente).
    /// </summary>
    Task OnPlanPurchasePaidAsync(AgentPurchase purchase, Agent agent, AsaasPaymentInfo payment, DateTime now);

    /// <summary>
    /// Dentro da transacao de ApplyAsync: renovacao paga (PurchaseType.Renewal). T040: estende as datas, aplica o
    /// downgrade agendado, ajusta a cota, volta a assinatura para Active. Uma excecao desfaz tudo.
    /// Feature 035 (research R5): o downgrade (ou anual para mensal) pago antes do vencimento nao e aplicado: a compra
    /// recebe apply_at = plan_renews_at, applied_at volta a nulo e o retorno e false. True quando aplicou.
    /// </summary>
    Task<bool> OnRenewalPaidAsync(AgentPurchase purchase, Agent agent, AsaasPaymentInfo payment, DateTime now);

    /// <summary>Depois do commit de uma compra de assinatura paga (emails da renovacao). Nunca deve lancar.</summary>
    Task AfterSubscriptionPurchasePaidAsync(AgentPurchase purchase, Agent agent, DateTime now);

    /// <summary>
    /// Aviso de uma cobranca de assinatura sem compra no AvaBot. A cobranca e relida no Asaas (nunca so o corpo do
    /// aviso). Primeira cobranca de uma assinatura pendente: associa a compra ja gravada. Cobranca nova de uma
    /// assinatura Active/Overdue (PAYMENT_CREATED de renovacao, T040): grava a compra Pending do tipo Renewal e manda
    /// o email payment-pending (PIX e boleto). Devolve a compra, ou nulo quando a assinatura nao e conhecida.
    /// </summary>
    Task<AgentPurchase?> ResolveSubscriptionPurchaseAsync(string eventName, AsaasPaymentInfo payment, CancellationToken cancellationToken);

    /// <summary>A compra pendente virou Refused, Expired ou Canceled (T038/T041: assinatura pendente vira Failed).</summary>
    Task OnPurchaseClosedAsync(AgentPurchase purchase, PurchasePaymentStatus status, DateTime now);

    /// <summary>Renovacao vencida (OVERDUE). T040/T044: assinatura Overdue e email. Devolve true se tratou.</summary>
    Task<bool> OnRenewalOverdueAsync(AgentPurchase purchase, AsaasPaymentInfo payment, DateTime now);

    /// <summary>
    /// Dentro da transacao de RevertAsync: estorno de uma compra de plano ou renovacao (R7): cancela a assinatura
    /// com ends_at = plan_renews_at e avisa o dono.
    /// </summary>
    Task OnPlanRefundedAsync(AgentPurchase purchase, Agent agent, DateTime now);
}
