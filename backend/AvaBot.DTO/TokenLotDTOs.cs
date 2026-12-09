using System.Text.Json.Serialization;

namespace AvaBot.DTO;

// Feature 033: lotes de tokens com validade (data-model.md, contracts/api.md).

/// <summary>Origem do lote (coluna source). Valores novos entram no fim.</summary>
public enum TokenLotSource
{
    Plan = 1,
    Purchase = 2
}

/// <summary>Motivo da revogacao do lote (coluna revoke_reason). Valores novos entram no fim.</summary>
public enum TokenLotRevokeReason
{
    /// <summary>Estorno do pacote comprado.</summary>
    Refund = 1,
    /// <summary>Substituido por upgrade ou troca de mensal para anual.</summary>
    Replaced = 2,
    /// <summary>Estorno do pagamento do plano.</summary>
    PlanRefund = 3
}

/// <summary>Valores do JSON dos lotes.</summary>
public static class TokenLotEnumNames
{
    public const string Active = "active";
    public const string Exhausted = "exhausted";
    public const string Expired = "expired";
    public const string Refunded = "refunded";
    public const string Replaced = "replaced";
    public const string Scheduled = "scheduled";

    public static string ToKey(this TokenLotSource source) => source switch
    {
        TokenLotSource.Plan => "plan",
        TokenLotSource.Purchase => "purchase",
        _ => source.ToString().ToLowerInvariant()
    };
}

/// <summary>Um lote na tabela da pagina "Tokens de IA" (GET agents/{id}/token-lots).</summary>
public class TokenLotInfo
{
    [JsonPropertyName("lotId")]
    public long LotId { get; set; }

    /// <summary>plan | purchase.</summary>
    [JsonPropertyName("source")]
    public string Source { get; set; } = string.Empty;

    /// <summary>Nome do plano da epoca (so nos lotes do plano).</summary>
    [JsonPropertyName("planName")]
    public string? PlanName { get; set; }

    [JsonPropertyName("tokensGranted")]
    public long TokensGranted { get; set; }

    [JsonPropertyName("tokensUsed")]
    public long TokensUsed { get; set; }

    [JsonPropertyName("tokensRemaining")]
    public long TokensRemaining { get; set; }

    [JsonPropertyName("tokensExpired")]
    public long TokensExpired { get; set; }

    [JsonPropertyName("tokensRevoked")]
    public long TokensRevoked { get; set; }

    [JsonPropertyName("startsAt")]
    public DateTime StartsAt { get; set; }

    [JsonPropertyName("expiresAt")]
    public DateTime ExpiresAt { get; set; }

    /// <summary>active | exhausted | expired | refunded | replaced.</summary>
    [JsonPropertyName("status")]
    public string Status { get; set; } = TokenLotEnumNames.Active;

    /// <summary>Ativo e expira em ate 7 dias (FR-013).</summary>
    [JsonPropertyName("expiringSoon")]
    public bool ExpiringSoon { get; set; }

    [JsonPropertyName("agentPurchaseId")]
    public long? AgentPurchaseId { get; set; }
}

public class TokenLotPage
{
    [JsonPropertyName("items")]
    public List<TokenLotInfo> Items { get; set; } = new();

    [JsonPropertyName("page")]
    public int Page { get; set; }

    [JsonPropertyName("pageSize")]
    public int PageSize { get; set; }

    [JsonPropertyName("total")]
    public int Total { get; set; }
}

/// <summary>Proxima expiracao do saldo: o lote ativo que vence primeiro e o restante dele.</summary>
public class TokenNextExpirationInfo
{
    [JsonPropertyName("expiresAt")]
    public DateTime ExpiresAt { get; set; }

    [JsonPropertyName("tokens")]
    public long Tokens { get; set; }
}

/// <summary>Proximo lote do plano a liberar (plano anual).</summary>
public class TokenNextPlanCreditInfo
{
    [JsonPropertyName("startsAt")]
    public DateTime StartsAt { get; set; }

    [JsonPropertyName("tokens")]
    public long Tokens { get; set; }
}
