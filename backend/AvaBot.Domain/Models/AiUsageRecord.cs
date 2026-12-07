using AvaBot.DTO;

namespace AvaBot.Domain.Models;

/// <summary>
/// Consumo de uma consulta (rodada) ao provedor de IA (feature 026). So numeros e identificadores:
/// nunca o texto da pergunta, da resposta ou das instrucoes. Tokens nulos = provedor nao informou.
/// </summary>
public class AiUsageRecord
{
    public long AiUsageId { get; set; }
    public long AgentId { get; set; }
    public long? ChatSessionId { get; set; }
    public AiUsageType UsageType { get; set; }
    public AiUsageChannel? Channel { get; set; }
    /// <summary>Feature 027: modelos da AvaBot ou do proprio usuario.</summary>
    public AiMode AiMode { get; set; } = AiMode.Own;
    public string Provider { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public string Operation { get; set; } = string.Empty;
    public int? InputTokens { get; set; }
    public int? OutputTokens { get; set; }
    public int? CachedInputTokens { get; set; }
    public int? ReasoningTokens { get; set; }
    public int DurationMs { get; set; }
    public DateTime CreatedAt { get; set; }

    public Agent? Agent { get; set; }
    public ChatSession? ChatSession { get; set; }
}
