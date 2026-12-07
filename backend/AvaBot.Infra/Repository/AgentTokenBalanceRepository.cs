using Microsoft.EntityFrameworkCore;
using AvaBot.Domain.Models;
using AvaBot.Infra.Context;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Infra.Repository;

/// <summary>
/// Saldo mensal de tokens (feature 027, research R5). Criacao com ON CONFLICT DO NOTHING e debitos
/// com UPDATE atomico: duas respostas simultaneas nunca perdem um debito.
/// </summary>
public class AgentTokenBalanceRepository : IAgentTokenBalanceRepository<AgentTokenBalance>
{
    private readonly AvaBotContext _context;

    public AgentTokenBalanceRepository(AvaBotContext context)
    {
        _context = context;
    }

    public async Task EnsurePeriodAsync(long agentId, DateOnly periodStart, long quotaTokens)
    {
        await _context.Database.ExecuteSqlInterpolatedAsync($@"
            INSERT INTO avabot_agent_token_balances (agent_id, period_start, quota_tokens, used_tokens, blocked_messages, updated_at)
            VALUES ({agentId}, {periodStart}, {quotaTokens}, 0, 0, {DateTime.UtcNow})
            ON CONFLICT (agent_id, period_start) DO NOTHING");
    }

    public Task<AgentTokenBalance?> GetAsync(long agentId, DateOnly periodStart) =>
        _context.AgentTokenBalances.AsNoTracking()
            .FirstOrDefaultAsync(b => b.AgentId == agentId && b.PeriodStart == periodStart);

    public async Task AddUsedAsync(long agentId, DateOnly periodStart, long tokens)
    {
        var now = DateTime.UtcNow;
        await _context.AgentTokenBalances
            .Where(b => b.AgentId == agentId && b.PeriodStart == periodStart)
            .ExecuteUpdateAsync(s => s
                .SetProperty(b => b.UsedTokens, b => b.UsedTokens + tokens)
                .SetProperty(b => b.UpdatedAt, now));
    }

    public async Task IncrementBlockedAsync(long agentId, DateOnly periodStart)
    {
        var now = DateTime.UtcNow;
        await _context.AgentTokenBalances
            .Where(b => b.AgentId == agentId && b.PeriodStart == periodStart)
            .ExecuteUpdateAsync(s => s
                .SetProperty(b => b.BlockedMessages, b => b.BlockedMessages + 1)
                .SetProperty(b => b.UpdatedAt, now));
    }
}
