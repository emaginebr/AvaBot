using AvaBot.Domain.Models;
using AvaBot.Infra.Interfaces.AppServices;
using OpenAI.Chat;
using OpenAI.Embeddings;

namespace AvaBot.Infra.AppServices;

/// <summary>
/// Converte o usage devolvido pela OpenAI num <see cref="AiUsageRecord"/> (feature 026).
/// Usage ausente vira tokens nulos: nunca zero nem estimativa (FR-007).
/// </summary>
public static class OpenAIUsageMapper
{
    public const string ProviderName = "openai";
    public const string ChatOperation = "chat";
    public const string EmbeddingOperation = "embedding";

    public static AiUsageRecord FromChat(long agentId, AiUsageContext usage, string model, ChatTokenUsage? tokens, long durationMs)
    {
        var record = Create(agentId, usage, model, ChatOperation, durationMs);
        if (tokens != null)
        {
            record.InputTokens = tokens.InputTokenCount;
            record.OutputTokens = tokens.OutputTokenCount;
            record.CachedInputTokens = tokens.InputTokenDetails?.CachedTokenCount;
            record.ReasoningTokens = tokens.OutputTokenDetails?.ReasoningTokenCount;
        }
        return record;
    }

    public static AiUsageRecord FromEmbedding(long agentId, AiUsageContext usage, string model, EmbeddingTokenUsage? tokens, long durationMs)
    {
        var record = Create(agentId, usage, model, EmbeddingOperation, durationMs);
        if (tokens != null)
        {
            record.InputTokens = tokens.InputTokenCount;
            // Embedding nao tem saida: zero aqui e um valor conhecido.
            record.OutputTokens = 0;
        }
        return record;
    }

    private static AiUsageRecord Create(long agentId, AiUsageContext usage, string model, string operation, long durationMs) => new()
    {
        AgentId = agentId,
        ChatSessionId = usage.ChatSessionId,
        UsageType = usage.Type,
        Channel = usage.Channel,
        Provider = ProviderName,
        Model = model.Length > 120 ? model[..120] : model,
        Operation = operation,
        DurationMs = (int)Math.Min(durationMs, int.MaxValue),
        CreatedAt = DateTime.UtcNow
    };
}
