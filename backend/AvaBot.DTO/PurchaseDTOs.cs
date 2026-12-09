using System.Text.Json.Serialization;

namespace AvaBot.DTO;

// Feature 031: historico de compras de planos e tokens (contracts/api.md). Feature 032: a compra passa a
// ter a situacao real do pagamento no Asaas (data-model.md).

/// <summary>Tipo da compra (research R4). Valores novos entram no fim.</summary>
public enum PurchaseType
{
    Upgrade = 1,
    Downgrade = 2,
    CycleChange = 3,
    TokenPack = 4,
    /// <summary>Feature 032: renovacao paga de uma assinatura.</summary>
    Renewal = 5
}

/// <summary>
/// Situacao do pagamento da compra (feature 032, data-model). Transicoes: Pending -> Paid | Refused | Expired |
/// Canceled | Review; Paid -> Refunded. Valores novos entram no fim.
/// </summary>
public enum PurchasePaymentStatus
{
    /// <summary>Compras antigas (feature 031), downgrade e cancelamento.</summary>
    NotCharged = 1,
    /// <summary>Aguardando pagamento.</summary>
    Pending = 2,
    /// <summary>Confirmado e aplicado (applied_at preenchido).</summary>
    Paid = 3,
    /// <summary>Cartao recusado ou reprovado na analise de risco.</summary>
    Refused = 4,
    /// <summary>PIX ou boleto vencido sem pagamento.</summary>
    Expired = 5,
    /// <summary>Cancelado pelo dono ou apagado no Asaas.</summary>
    Canceled = 6,
    /// <summary>Estornado ou chargeback.</summary>
    Refunded = 7,
    /// <summary>Valor diferente do cobrado; revisao manual.</summary>
    Review = 8
}

/// <summary>Valores do JSON dos enums de compra.</summary>
public static class PurchaseEnumNames
{
    public const string DefaultCurrency = "BRL";

    public static string ToKey(this PurchaseType type) => type switch
    {
        PurchaseType.Upgrade => "upgrade",
        PurchaseType.Downgrade => "downgrade",
        PurchaseType.CycleChange => "cycle_change",
        PurchaseType.TokenPack => "token_pack",
        PurchaseType.Renewal => "renewal",
        _ => type.ToString().ToLowerInvariant()
    };

    public static PurchaseType? ParsePurchaseType(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "upgrade" => PurchaseType.Upgrade,
        "downgrade" => PurchaseType.Downgrade,
        "cycle_change" => PurchaseType.CycleChange,
        "token_pack" => PurchaseType.TokenPack,
        "renewal" => PurchaseType.Renewal,
        _ => null
    };

    public static string ToKey(this PurchasePaymentStatus status) => status switch
    {
        PurchasePaymentStatus.NotCharged => "not_charged",
        PurchasePaymentStatus.Pending => "pending",
        PurchasePaymentStatus.Paid => "paid",
        PurchasePaymentStatus.Refused => "refused",
        PurchasePaymentStatus.Expired => "expired",
        PurchasePaymentStatus.Canceled => "canceled",
        PurchasePaymentStatus.Refunded => "refunded",
        PurchasePaymentStatus.Review => "review",
        _ => status.ToString().ToLowerInvariant()
    };

    public static PurchasePaymentStatus? ParsePaymentStatus(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "not_charged" => PurchasePaymentStatus.NotCharged,
        "pending" => PurchasePaymentStatus.Pending,
        "paid" => PurchasePaymentStatus.Paid,
        "refused" => PurchasePaymentStatus.Refused,
        "expired" => PurchasePaymentStatus.Expired,
        "canceled" => PurchasePaymentStatus.Canceled,
        "refunded" => PurchasePaymentStatus.Refunded,
        "review" => PurchasePaymentStatus.Review,
        _ => null
    };
}

public class AgentPurchaseInfo
{
    [JsonPropertyName("agentPurchaseId")]
    public long AgentPurchaseId { get; set; }

    [JsonPropertyName("agentId")]
    public long AgentId { get; set; }

    [JsonPropertyName("agentName")]
    public string AgentName { get; set; } = string.Empty;

    /// <summary>upgrade | downgrade | cycle_change | token_pack | renewal.</summary>
    [JsonPropertyName("type")]
    public string Type { get; set; } = "upgrade";

    /// <summary>Nome do plano de origem guardado na compra; nulo nos tokens.</summary>
    [JsonPropertyName("fromPlan")]
    public string? FromPlan { get; set; }

    /// <summary>Nome do plano de destino guardado na compra; nulo nos tokens.</summary>
    [JsonPropertyName("toPlan")]
    public string? ToPlan { get; set; }

    /// <summary>monthly | annual; nulo nos tokens.</summary>
    [JsonPropertyName("billingCycle")]
    public string? BillingCycle { get; set; }

    [JsonPropertyName("tokens")]
    public long? Tokens { get; set; }

    /// <summary>Valor da epoca; nulo nos tokens e na carga inicial ("—" na tela).</summary>
    [JsonPropertyName("amount")]
    public decimal? Amount { get; set; }

    [JsonPropertyName("currency")]
    public string Currency { get; set; } = PurchaseEnumNames.DefaultCurrency;

    /// <summary>Feature 035: preco cheio do plano no upgrade ou na troca para anual; nulo nas demais.</summary>
    [JsonPropertyName("listAmount")]
    public decimal? ListAmount { get; set; }

    /// <summary>Feature 035: credito do plano anterior descontado (amount = valor cobrado); nulo nas demais.</summary>
    [JsonPropertyName("prorationCredit")]
    public decimal? ProrationCredit { get; set; }

    /// <summary>
    /// Feature 035: renovacao paga aguardando o fim do periodo ("Paga, vale a partir de {data}"); nulo quando ja foi
    /// aplicada ou nao e o caso.
    /// </summary>
    [JsonPropertyName("scheduledApplyAt")]
    public DateTime? ScheduledApplyAt { get; set; }

    /// <summary>not_charged | pending | paid | refused | expired | canceled | refunded | review.</summary>
    [JsonPropertyName("paymentStatus")]
    public string PaymentStatus { get; set; } = "not_charged";

    /// <summary>Feature 032: pix | boleto | credit_card; nulo nas compras sem cobranca.</summary>
    [JsonPropertyName("paymentMethod")]
    public string? PaymentMethod { get; set; }

    /// <summary>Feature 032: bandeira e final do cartao; nulo fora do cartao.</summary>
    [JsonPropertyName("card")]
    public CardSummaryInfo? Card { get; set; }

    /// <summary>Feature 034: compra paga com o cartao salvo da conta (a forma continua "Cartao •••• {final}").</summary>
    [JsonPropertyName("paidWithSavedCard")]
    public bool PaidWithSavedCard { get; set; }

    /// <summary>Feature 032: vencimento da cobranca.</summary>
    [JsonPropertyName("dueDate")]
    public DateOnly? DueDate { get; set; }

    /// <summary>Feature 032: data da confirmacao do pagamento.</summary>
    [JsonPropertyName("paidAt")]
    public DateTime? PaidAt { get; set; }

    /// <summary>Feature 032: PIX ou boleto pendente (o painel reabre o pagamento).</summary>
    [JsonPropertyName("canReopen")]
    public bool CanReopen { get; set; }

    /// <summary>Feature 032: compra pendente e quem pergunta e o dono.</summary>
    [JsonPropertyName("canCancel")]
    public bool CanCancel { get; set; }

    /// <summary>Nome de quem fez; nulo se o usuario nao existe mais.</summary>
    [JsonPropertyName("createdBy")]
    public string? CreatedBy { get; set; }

    [JsonPropertyName("createdAt")]
    public DateTime CreatedAt { get; set; }
}

public class AgentPurchaseListInfo
{
    [JsonPropertyName("items")]
    public List<AgentPurchaseInfo> Items { get; set; } = new();

    [JsonPropertyName("page")]
    public int Page { get; set; }

    [JsonPropertyName("pageSize")]
    public int PageSize { get; set; }

    [JsonPropertyName("total")]
    public int Total { get; set; }
}
