using Microsoft.EntityFrameworkCore;
using AvaBot.DTO;
using AvaBot.Infra.Context;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Infra.Repository;

/// <summary>Feature 040: contagem dos bloqueios em avabot_chat_blocks.</summary>
public class ChatBlockRepository : IChatBlockRepository
{
    private readonly AvaBotContext _context;

    public ChatBlockRepository(AvaBotContext context)
    {
        _context = context;
    }

    public async Task IncrementAsync(long agentId, DateOnly day, AiUsageChannel channel, string reason)
    {
        var channelValue = (int)channel;
        await _context.Database.ExecuteSqlInterpolatedAsync($@"
            INSERT INTO avabot_chat_blocks (agent_id, day, channel, reason, blocked_count)
            VALUES ({agentId}, {day}, {channelValue}, {reason}, 1)
            ON CONFLICT (agent_id, day, channel, reason) DO UPDATE SET blocked_count = avabot_chat_blocks.blocked_count + 1");
    }

    public async Task<List<ChatBlockCount>> ListAsync(long agentId, DateOnly fromDay, DateOnly toDay) =>
        await _context.ChatBlocks.AsNoTracking()
            .Where(b => b.AgentId == agentId && b.Day >= fromDay && b.Day <= toDay)
            .Select(b => new ChatBlockCount(b.Day, b.Channel, b.Reason, b.BlockedCount))
            .ToListAsync();
}
