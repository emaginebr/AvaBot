using Microsoft.EntityFrameworkCore;
using AvaBot.Infra.Context;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Infra.Repository;

/// <summary>Feature 040: upserts atomicos em avabot_agent_daily_usage.</summary>
public class AgentDailyUsageRepository : IAgentDailyUsageRepository
{
    private readonly AvaBotContext _context;

    public AgentDailyUsageRepository(AvaBotContext context)
    {
        _context = context;
    }

    public async Task AddPublicTokensAsync(long agentId, DateOnly day, long tokens)
    {
        await _context.Database.ExecuteSqlInterpolatedAsync($@"
            INSERT INTO avabot_agent_daily_usage (agent_id, day, public_tokens)
            VALUES ({agentId}, {day}, {tokens})
            ON CONFLICT (agent_id, day) DO UPDATE SET public_tokens = avabot_agent_daily_usage.public_tokens + EXCLUDED.public_tokens");
    }

    public async Task<long> GetPublicTokensAsync(long agentId, DateOnly day) =>
        await _context.AgentDailyUsages.AsNoTracking()
            .Where(u => u.AgentId == agentId && u.Day == day)
            .Select(u => u.PublicTokens)
            .FirstOrDefaultAsync();

    public async Task<bool> TryMarkNotifiedAsync(long agentId, DateOnly day, DailyNotice notice)
    {
        await _context.Database.ExecuteSqlInterpolatedAsync($@"
            INSERT INTO avabot_agent_daily_usage (agent_id, day, public_tokens)
            VALUES ({agentId}, {day}, 0)
            ON CONFLICT (agent_id, day) DO NOTHING");

        var now = DateTime.UtcNow;
        // Uma coluna por aviso; o nome vem do enum (nunca de entrada externa).
        var affected = notice switch
        {
            DailyNotice.LowBalance => await _context.Database.ExecuteSqlInterpolatedAsync($@"
                UPDATE avabot_agent_daily_usage SET low_balance_notified_at = {now}
                WHERE agent_id = {agentId} AND day = {day} AND low_balance_notified_at IS NULL"),
            DailyNotice.Exhausted => await _context.Database.ExecuteSqlInterpolatedAsync($@"
                UPDATE avabot_agent_daily_usage SET exhausted_notified_at = {now}
                WHERE agent_id = {agentId} AND day = {day} AND exhausted_notified_at IS NULL"),
            _ => await _context.Database.ExecuteSqlInterpolatedAsync($@"
                UPDATE avabot_agent_daily_usage SET daily_cap_notified_at = {now}
                WHERE agent_id = {agentId} AND day = {day} AND daily_cap_notified_at IS NULL")
        };
        return affected == 1;
    }
}
