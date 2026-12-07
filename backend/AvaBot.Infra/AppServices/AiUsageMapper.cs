using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.AppServices;

namespace AvaBot.Infra.AppServices;

/// <summary>
/// Converte o usage de uma rodada num <see cref="AiUsageRecord"/> (features 026 e 027).
/// Usage ausente vira tokens nulos: nunca zero nem estimativa (FR-007 da 026).
/// </summary>
public static class AiUsageMapper
{
    public const string ChatOperation = "chat";

    public static AiUsageRecord FromRound(long agentId, AiUsageContext usage, AiConnection connection, AiRoundUsage round) => new()
    {
        AgentId = agentId,
        ChatSessionId = usage.ChatSessionId,
        UsageType = usage.Type,
        Channel = usage.Channel,
        AiMode = connection.Mode,
        Provider = connection.Provider.ToKey(),
        Model = connection.Model.Length > 120 ? connection.Model[..120] : connection.Model,
        Operation = ChatOperation,
        InputTokens = round.InputTokens,
        OutputTokens = round.OutputTokens,
        CachedInputTokens = round.CachedInputTokens,
        ReasoningTokens = round.ReasoningTokens,
        DurationMs = (int)Math.Min(round.DurationMs, int.MaxValue),
        CreatedAt = DateTime.UtcNow
    };

    /// <summary>Tokens que contam para a cota: entrada + saida informadas (nulo conta zero).</summary>
    public static long BillableTokens(AiRoundUsage round) => (long)(round.InputTokens ?? 0) + (round.OutputTokens ?? 0);
}
