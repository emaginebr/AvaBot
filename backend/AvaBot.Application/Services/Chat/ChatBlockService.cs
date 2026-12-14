using Microsoft.Extensions.Logging;
using AvaBot.Domain.Enums;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.Repository;
using AvaBot.Infra.Repository;

namespace AvaBot.Application.Services.Chat;

/// <summary>Feature 040 (US6): contagem das recusas por dia, canal e motivo, e o resumo para o painel.</summary>
public class ChatBlockService
{
    public const int MaxDays = 90;

    private readonly IChatBlockRepository _blocks;
    private readonly ILogger<ChatBlockService> _logger;

    public ChatBlockService(IChatBlockRepository blocks, ILogger<ChatBlockService> logger)
    {
        _blocks = blocks;
        _logger = logger;
    }

    /// <summary>Registra uma recusa. Nunca lanca: a contagem nao pode derrubar a conversa.</summary>
    public async Task RecordAsync(long agentId, AiUsageChannel channel, ChatRefusalReason reason)
    {
        try
        {
            await _blocks.IncrementAsync(agentId, BrasiliaDay.For(DateTime.UtcNow), channel, reason.ToKey());
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Bloqueio nao contabilizado (agentId={AgentId}, motivo={Reason}): {Error}",
                agentId, reason.ToKey(), ex.GetType().Name);
        }
    }

    public async Task<ChatBlocksSummaryInfo> GetSummaryAsync(long agentId, int days)
    {
        days = Math.Clamp(days, 1, MaxDays);
        var today = BrasiliaDay.For(DateTime.UtcNow);
        var rows = await _blocks.ListAsync(agentId, today.AddDays(1 - days), today);
        return new ChatBlocksSummaryInfo
        {
            Days = days,
            Today = Summarize(rows.Where(r => r.Day == today)),
            Period = Summarize(rows)
        };
    }

    private static ChatBlocksPeriodInfo Summarize(IEnumerable<ChatBlockCount> rows)
    {
        var list = rows.ToList();
        return new ChatBlocksPeriodInfo
        {
            Total = list.Sum(r => r.Count),
            ByReason = list.GroupBy(r => r.Reason).ToDictionary(g => g.Key, g => g.Sum(r => r.Count)),
            ByChannel = list.GroupBy(r => AiUsageChannelNames.ToKey(r.Channel)!).ToDictionary(g => g.Key, g => g.Sum(r => r.Count))
        };
    }
}
