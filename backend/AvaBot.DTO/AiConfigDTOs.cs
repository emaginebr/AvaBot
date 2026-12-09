using System.Text.Json.Serialization;

namespace AvaBot.DTO;

// Feature 027: DTOs da tela "Modelos de IA" (contracts/api.md). Nenhum devolve chave de API.

public class AiCatalogInfo
{
    [JsonPropertyName("providers")]
    public List<AiCatalogProviderInfo> Providers { get; set; } = new();

    [JsonPropertyName("avabot")]
    public AiAvaBotModelInfo AvaBot { get; set; } = new();

    [JsonPropertyName("defaultSystemPrompt")]
    public string DefaultSystemPrompt { get; set; } = string.Empty;
}

public class AiCatalogProviderInfo
{
    [JsonPropertyName("provider")]
    public string Provider { get; set; } = string.Empty;

    [JsonPropertyName("label")]
    public string Label { get; set; } = string.Empty;

    [JsonPropertyName("models")]
    public List<string> Models { get; set; } = new();

    [JsonPropertyName("requiresApiFormat")]
    public bool RequiresApiFormat { get; set; }

    /// <summary>So no Qwen: URL padrao por formato ("openai" / "anthropic").</summary>
    [JsonPropertyName("defaultUrls")]
    public Dictionary<string, string>? DefaultUrls { get; set; }
}

public class AiAvaBotModelInfo
{
    [JsonPropertyName("provider")]
    public string Provider { get; set; } = string.Empty;

    [JsonPropertyName("providerLabel")]
    public string ProviderLabel { get; set; } = string.Empty;

    [JsonPropertyName("model")]
    public string Model { get; set; } = string.Empty;

    /// <summary>Falso quando falta a chave da AvaBot no ambiente.</summary>
    [JsonPropertyName("configured")]
    public bool Configured { get; set; }
}

public class AgentAiConfigInfo
{
    [JsonPropertyName("agentId")]
    public long AgentId { get; set; }

    [JsonPropertyName("systemPrompt")]
    public string SystemPrompt { get; set; } = string.Empty;

    [JsonPropertyName("mode")]
    public string Mode { get; set; } = "avabot";

    [JsonPropertyName("provider")]
    public string? Provider { get; set; }

    [JsonPropertyName("model")]
    public string? Model { get; set; }

    [JsonPropertyName("apiFormat")]
    public string? ApiFormat { get; set; }

    [JsonPropertyName("baseUrl")]
    public string? BaseUrl { get; set; }

    [JsonPropertyName("hasApiKey")]
    public bool HasApiKey { get; set; }

    [JsonPropertyName("quota")]
    public TokenQuotaInfo Quota { get; set; } = new();
}

public class AgentAiConfigUpdateInfo
{
    [JsonPropertyName("systemPrompt")]
    public string? SystemPrompt { get; set; }

    [JsonPropertyName("mode")]
    public string? Mode { get; set; }

    [JsonPropertyName("provider")]
    public string? Provider { get; set; }

    [JsonPropertyName("model")]
    public string? Model { get; set; }

    [JsonPropertyName("apiFormat")]
    public string? ApiFormat { get; set; }

    [JsonPropertyName("baseUrl")]
    public string? BaseUrl { get; set; }

    [JsonPropertyName("apiKey")]
    public string? ApiKey { get; set; }

    [JsonPropertyName("removeApiKey")]
    public bool RemoveApiKey { get; set; }
}

/// <summary>
/// Saldo de tokens dos modelos da AvaBot (feature 033, contracts/api.md): soma dos lotes validos, por origem, com a
/// proxima expiracao, o proximo credito do plano e a estatistica do mes do calendario.
/// </summary>
public class TokenQuotaInfo
{
    /// <summary>Falso no modo proprio: o saldo nao bloqueia, os numeros sao so informativos.</summary>
    [JsonPropertyName("appliesToAgent")]
    public bool AppliesToAgent { get; set; }

    /// <summary>Soma do restante dos lotes ativos (planTokens + purchasedTokens).</summary>
    [JsonPropertyName("availableTokens")]
    public long AvailableTokens { get; set; }

    [JsonPropertyName("planTokens")]
    public long PlanTokens { get; set; }

    [JsonPropertyName("purchasedTokens")]
    public long PurchasedTokens { get; set; }

    /// <summary>Lote ativo com o menor expiresAt e o restante dele; nulo sem lotes ativos.</summary>
    [JsonPropertyName("nextExpiration")]
    public TokenNextExpirationInfo? NextExpiration { get; set; }

    /// <summary>Proximo lote do plano a liberar (plano anual); nulo se nao houver.</summary>
    [JsonPropertyName("nextPlanCredit")]
    public TokenNextPlanCreditInfo? NextPlanCredit { get; set; }

    /// <summary>monthlyTokens do plano atual (0 no Gratuito e no Basic).</summary>
    [JsonPropertyName("planPeriodTokens")]
    public long PlanPeriodTokens { get; set; }

    /// <summary>Plano pago vencido sem pagamento (feature 033, research R4).</summary>
    [JsonPropertyName("frozen")]
    public bool Frozen { get; set; }

    /// <summary>ok | low (abaixo de 10% de planPeriodTokens) | exhausted.</summary>
    [JsonPropertyName("status")]
    public string Status { get; set; } = "ok";

    /// <summary>Consumo do mes do calendario (Brasilia).</summary>
    [JsonPropertyName("monthUsedTokens")]
    public long MonthUsedTokens { get; set; }

    [JsonPropertyName("blockedMessages")]
    public int BlockedMessages { get; set; }
}

public class AiConnectionTestResultInfo
{
    [JsonPropertyName("success")]
    public bool Success { get; set; }

    [JsonPropertyName("message")]
    public string Message { get; set; } = string.Empty;
}
