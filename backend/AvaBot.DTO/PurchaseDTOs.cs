using System.Text.Json.Serialization;

namespace AvaBot.DTO;

// Feature 031: historico de compras de planos e tokens (contracts/api.md). Nada e cobrado nesta fase.

/// <summary>Tipo da compra (research R4). Valores novos entram no fim.</summary>
public enum PurchaseType
{
    Upgrade = 1,
    Downgrade = 2,
    CycleChange = 3,
    TokenPack = 4
}

/// <summary>Situacao do pagamento da compra. Nesta fase, sempre NotCharged.</summary>
public enum PurchasePaymentStatus
{
    NotCharged = 1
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
        _ => type.ToString().ToLowerInvariant()
    };

    public static PurchaseType? ParsePurchaseType(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "upgrade" => PurchaseType.Upgrade,
        "downgrade" => PurchaseType.Downgrade,
        "cycle_change" => PurchaseType.CycleChange,
        "token_pack" => PurchaseType.TokenPack,
        _ => null
    };

    public static string ToKey(this PurchasePaymentStatus status) => status switch
    {
        PurchasePaymentStatus.NotCharged => "not_charged",
        _ => status.ToString().ToLowerInvariant()
    };

    public static PurchasePaymentStatus? ParsePaymentStatus(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "not_charged" => PurchasePaymentStatus.NotCharged,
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

    /// <summary>upgrade | downgrade | cycle_change | token_pack.</summary>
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

    /// <summary>not_charged nesta fase.</summary>
    [JsonPropertyName("paymentStatus")]
    public string PaymentStatus { get; set; } = "not_charged";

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
