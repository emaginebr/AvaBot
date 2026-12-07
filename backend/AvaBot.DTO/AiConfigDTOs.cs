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

public class TokenQuotaInfo
{
    /// <summary>Falso no modo proprio: a cota nao bloqueia, os numeros sao so informativos.</summary>
    [JsonPropertyName("appliesToAgent")]
    public bool AppliesToAgent { get; set; }

    [JsonPropertyName("periodStart")]
    public string PeriodStart { get; set; } = string.Empty;

    [JsonPropertyName("renewsAt")]
    public string RenewsAt { get; set; } = string.Empty;

    /// <summary>Igual a monthlyQuotaTokens (mantido para o frontend atual).</summary>
    [JsonPropertyName("quotaTokens")]
    public long QuotaTokens { get; set; }

    /// <summary>Igual a monthlyUsedTokens (mantido para o frontend atual).</summary>
    [JsonPropertyName("usedTokens")]
    public long UsedTokens { get; set; }

    // Feature 028: cota mensal do plano e saldo avulso separados (contracts/api.md).
    [JsonPropertyName("monthlyQuotaTokens")]
    public long MonthlyQuotaTokens { get; set; }

    [JsonPropertyName("monthlyUsedTokens")]
    public long MonthlyUsedTokens { get; set; }

    [JsonPropertyName("monthlyRemainingTokens")]
    public long MonthlyRemainingTokens { get; set; }

    /// <summary>Saldo de tokens avulsos; pode ficar negativo pela margem da resposta em andamento.</summary>
    [JsonPropertyName("extraTokens")]
    public long ExtraTokens { get; set; }

    /// <summary>Mensal restante + avulso.</summary>
    [JsonPropertyName("remainingTokens")]
    public long RemainingTokens { get; set; }

    [JsonPropertyName("blockedMessages")]
    public int BlockedMessages { get; set; }

    /// <summary>ok | low (abaixo de 10% da cota mensal, sem avulso) | exhausted.</summary>
    [JsonPropertyName("status")]
    public string Status { get; set; } = "ok";
}

public class AiConnectionTestResultInfo
{
    [JsonPropertyName("success")]
    public bool Success { get; set; }

    [JsonPropertyName("message")]
    public string Message { get; set; } = string.Empty;
}
