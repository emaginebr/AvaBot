using AvaBot.DTO;

namespace AvaBot.Application.Services.Plans;

/// <summary>
/// Feature 032 (T042, research R6): upgrade, troca de mensal para anual ou plano pago sem assinatura so mudam com
/// pagamento. A API responde 402 com dados.requiresPayment, e o painel usa POST agents/{id}/subscription.
/// </summary>
public class PaymentRequiredException : Exception
{
    public const string DefaultMessage = "Esta troca precisa de pagamento. Assine o plano escolhido.";
    public const string ErrorCode = "payment_required";

    public RequiresPaymentInfo Info { get; }

    public PaymentRequiredException(string planKey, BillingCycle cycle) : base(DefaultMessage)
    {
        Info = new RequiresPaymentInfo { RequiresPayment = true, PlanKey = planKey, BillingCycle = cycle.ToKey() };
    }
}
