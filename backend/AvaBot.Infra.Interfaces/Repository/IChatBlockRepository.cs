using AvaBot.DTO;

namespace AvaBot.Infra.Interfaces.Repository;

/// <summary>Bloqueios agregados de um agente: dia, canal, motivo e quantidade (feature 040).</summary>
public sealed record ChatBlockCount(DateOnly Day, AiUsageChannel Channel, string Reason, int Count);

/// <summary>Feature 040: contagem das perguntas e conexoes recusadas por dia, canal e motivo.</summary>
public interface IChatBlockRepository
{
    Task IncrementAsync(long agentId, DateOnly day, AiUsageChannel channel, string reason);

    Task<List<ChatBlockCount>> ListAsync(long agentId, DateOnly fromDay, DateOnly toDay);
}
