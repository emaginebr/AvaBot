using AvaBot.DTO;

namespace AvaBot.Domain.Models;

/// <summary>
/// Compra do agente (feature 031): uma linha por troca de plano ou pacote de tokens, com os valores da
/// epoca. Feature 032: a compra paga tem a cobranca no provedor de pagamentos e so e aplicada uma vez (AppliedAt). Nenhum
/// dado do cartao alem da bandeira e do final.
/// </summary>
public class AgentPurchase
{
    public long AgentPurchaseId { get; set; }
    public long AgentId { get; set; }
    public PurchaseType Type { get; set; }
    /// <summary>Nulos em TokenPack.</summary>
    public string? FromPlanKey { get; set; }
    public string? FromPlanName { get; set; }
    public string? ToPlanKey { get; set; }
    public string? ToPlanName { get; set; }
    /// <summary>Ciclo do plano novo; nulo em TokenPack.</summary>
    public BillingCycle? BillingCycle { get; set; }
    /// <summary>So em TokenPack.</summary>
    public long? Tokens { get; set; }
    /// <summary>Valor da epoca; nulo nos tokens e na carga inicial.</summary>
    public decimal? Amount { get; set; }
    public string Currency { get; set; } = PurchaseEnumNames.DefaultCurrency;
    public PurchasePaymentStatus PaymentStatus { get; set; } = PurchasePaymentStatus.NotCharged;
    /// <summary>Quem fez; nulo se o usuario nao existe mais.</summary>
    public long? UserId { get; set; }
    public DateTime CreatedAt { get; set; }

    // ---------- Feature 032: pagamento ----------
    /// <summary>Nulo nas compras sem cobranca.</summary>
    public PaymentMethod? PaymentMethod { get; set; }
    /// <summary>Id da cobranca no provedor de pagamentos.</summary>
    public string? GatewayPaymentId { get; set; }
    /// <summary>Assinatura do plano a que a compra pertence (primeira cobranca ou renovacao).</summary>
    public long? AgentSubscriptionId { get; set; }
    /// <summary>Vencimento da cobranca.</summary>
    public DateOnly? DueDate { get; set; }
    /// <summary>Data da confirmacao do pagamento.</summary>
    public DateTime? PaidAt { get; set; }
    /// <summary>Bandeira do cartao (ex.: VISA).</summary>
    public string? CardBrand { get; set; }
    /// <summary>Os 4 ultimos digitos do cartao. Nada mais do cartao e gravado.</summary>
    public string? CardLast4 { get; set; }
    /// <summary>Ultima consulta da situacao no provedor de pagamentos (limite de 1 a cada 30 s).</summary>
    public DateTime? StatusCheckedAt { get; set; }
    /// <summary>Quando o credito ou o plano foi aplicado. Garante que se aplica uma vez so.</summary>
    public DateTime? AppliedAt { get; set; }

    // ---------- Feature 034: cartao salvo ----------
    /// <summary>Compra paga com o cartao salvo da conta (FR-013). Bandeira e final continuam em CardBrand/CardLast4.</summary>
    public bool PaidWithSavedCard { get; set; }
    /// <summary>
    /// A compra salvou o cartao da conta (saveCard aceito, aprovado ou pendente; research R10). Se ela fechar sem
    /// pagamento, o cartao salvo e apagado enquanto ainda for o dela (SavedCardService.ForgetSavedByPurchaseAsync).
    /// </summary>
    public bool SavedCardOnPurchase { get; set; }

    // ---------- Feature 035: credito proporcional e downgrade no fim do periodo ----------
    /// <summary>
    /// Preco cheio do plano novo (upgrade ou troca para anual cobrados na hora). Nulo nas demais. Amount continua sendo
    /// o valor cobrado: max(ListAmount - ProrationCredit, minimo de cobranca).
    /// </summary>
    public decimal? ListAmount { get; set; }
    /// <summary>Credito dos dias restantes do periodo pago em vigor (research R2). Nulo quando ListAmount e nulo.</summary>
    public decimal? ProrationCredit { get; set; }
    /// <summary>
    /// Renovacao com downgrade (ou anual para mensal) paga antes do vencimento (research R5): fica paga com AppliedAt
    /// nulo e e aplicada neste instante (= plan_renews_at da epoca) pela conciliacao ou pelo AgentFreezeService.
    /// </summary>
    public DateTime? ApplyAt { get; set; }

    /// <summary>Paga e ainda aguardando o fim do periodo para ser aplicada.</summary>
    public bool IsAwaitingApply =>
        ApplyAt != null && AppliedAt == null && PaymentStatus == PurchasePaymentStatus.Paid;

    public Agent? Agent { get; set; }
    public User? User { get; set; }
    public AgentSubscription? Subscription { get; set; }
}
