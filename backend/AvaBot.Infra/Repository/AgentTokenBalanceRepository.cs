using Microsoft.EntityFrameworkCore;
using AvaBot.Domain.Models;
using AvaBot.Infra.Context;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Infra.Repository;

/// <summary>
/// Saldo mensal de tokens (feature 027, research R5) e saldo avulso (feature 028, research R8).
/// Criacao com ON CONFLICT DO NOTHING e debitos com UPDATE atomico: duas respostas simultaneas nunca
/// perdem um debito.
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

    public async Task<TokenBalanceAfterDebit?> AddUsedAsync(long agentId, DateOnly periodStart, long tokens)
    {
        // UPDATE ... RETURNING num comando so: o consumo devolvido e o deste debito, mesmo com
        // respostas simultaneas. Sem composicao (so ToList), o EF executa o SQL como esta.
        var rows = await _context.Database.SqlQuery<DebitRow>($@"
            UPDATE avabot_agent_token_balances
               SET used_tokens = used_tokens + {tokens}, updated_at = {DateTime.UtcNow}
             WHERE agent_id = {agentId} AND period_start = {periodStart}
            RETURNING used_tokens AS ""UsedTokens"", quota_tokens AS ""QuotaTokens""")
            .ToListAsync();

        var row = rows.FirstOrDefault();
        return row == null ? null : new TokenBalanceAfterDebit(row.UsedTokens, row.QuotaTokens);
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

    public async Task SetQuotaAsync(long agentId, DateOnly periodStart, long quotaTokens)
    {
        await EnsurePeriodAsync(agentId, periodStart, quotaTokens);
        var now = DateTime.UtcNow;
        await _context.AgentTokenBalances
            .Where(b => b.AgentId == agentId && b.PeriodStart == periodStart)
            .ExecuteUpdateAsync(s => s
                .SetProperty(b => b.QuotaTokens, quotaTokens)
                .SetProperty(b => b.UpdatedAt, now));
    }

    public async Task<AgentQuotaState?> GetAgentQuotaStateAsync(long agentId)
    {
        var row = await _context.Agents.AsNoTracking()
            .Where(a => a.AgentId == agentId)
            .Select(a => new { a.PlanKey, a.ExtraTokenBalance })
            .FirstOrDefaultAsync();
        return row == null ? null : new AgentQuotaState(row.PlanKey, row.ExtraTokenBalance);
    }

    public async Task AddExtraAsync(long agentId, long tokens)
    {
        await _context.Agents
            .Where(a => a.AgentId == agentId)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.ExtraTokenBalance, a => a.ExtraTokenBalance + tokens));
    }

    public async Task DebitExtraAsync(long agentId, long tokens)
    {
        await _context.Agents
            .Where(a => a.AgentId == agentId)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.ExtraTokenBalance, a => a.ExtraTokenBalance - tokens));
    }

    private sealed class DebitRow
    {
        public long UsedTokens { get; set; }
        public long QuotaTokens { get; set; }
    }
}
