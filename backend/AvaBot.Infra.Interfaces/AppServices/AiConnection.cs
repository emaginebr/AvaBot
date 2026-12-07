using AvaBot.DTO;

namespace AvaBot.Infra.Interfaces.AppServices;

/// <summary>
/// Conexao com o provedor, montada a cada consulta (feature 027, data-model). Nunca e guardada em
/// campo: a chave so vive durante a chamada. <see cref="ToString"/> nunca inclui a chave.
/// </summary>
public sealed class AiConnection
{
    public AiMode Mode { get; init; }
    public AiProvider Provider { get; init; }
    public AiApiFormat Format { get; init; }
    public string BaseUrl { get; init; } = string.Empty;
    public string Model { get; init; } = string.Empty;
    public string ApiKey { get; init; } = string.Empty;
    /// <summary>
    /// Raciocinio do modelo (enable_thinking do Qwen). Nulo: nao envia nada e vale o padrao do
    /// provedor (modelos proprios). Os modelos da AvaBot sempre definem o valor.
    /// </summary>
    public bool? EnableThinking { get; init; }

    /// <summary>So a API oficial da Anthropic aceita o fallback server-side em recusas (research R2).</summary>
    public bool IsOfficialClaude => Provider == AiProvider.Claude && Format == AiApiFormat.AnthropicCompatible;

    public override string ToString() => $"{Mode.ToKey()}/{Provider.ToKey()}/{Format.ToKey()} {Model} @ {BaseUrl}";
}

/// <summary>Usage de uma rodada, informado pelo adaptador de protocolo. Nulo = provedor nao informou.</summary>
public sealed class AiRoundUsage
{
    public int? InputTokens { get; init; }
    public int? OutputTokens { get; init; }
    public int? CachedInputTokens { get; init; }
    public int? ReasoningTokens { get; init; }
    public long DurationMs { get; init; }
}

/// <summary>Resultado do teste de conexao (feature 027, FR-010) ou do diagnostico de chave.</summary>
public class AiConnectionCheckResult
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
}
