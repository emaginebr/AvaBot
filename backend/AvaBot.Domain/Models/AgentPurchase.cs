using AvaBot.DTO;

namespace AvaBot.Domain.Models;

/// <summary>
/// Compra do agente (feature 031): uma linha por troca de plano ou pacote de tokens, com os valores da
/// epoca. Nada e cobrado nesta fase (PaymentStatus = NotCharged).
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

    public Agent? Agent { get; set; }
    public User? User { get; set; }
}
