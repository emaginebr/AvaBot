using Microsoft.EntityFrameworkCore;
using AvaBot.Domain.Models;
using AvaBot.Infra.Context;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Infra.Repository;

public class AgentFunctionLogRepository : IAgentFunctionLogRepository<AgentFunctionLog>
{
    private readonly AvaBotContext _context;

    public AgentFunctionLogRepository(AvaBotContext context)
    {
        _context = context;
    }

    public async Task InsertAsync(AgentFunctionLog log)
    {
        if (log.CreatedAt == default)
            log.CreatedAt = DateTime.UtcNow;
        _context.AgentFunctionLogs.Add(log);
        await _context.SaveChangesAsync();
        // Solta a entidade: o registro nao deve ser regravado por um SaveChanges posterior do mesmo escopo.
        _context.Entry(log).State = EntityState.Detached;
    }

    public async Task<(List<AgentFunctionLog> Items, int Total)> ListPageAsync(long agentId, int page, int pageSize, DateTime since)
    {
        var query = _context.AgentFunctionLogs.AsNoTracking()
            .Where(l => l.AgentId == agentId && l.CreatedAt >= since);

        var total = await query.CountAsync();
        var items = await query
            .Include(l => l.Token)
            .Include(l => l.User)
            .OrderByDescending(l => l.CreatedAt)
            .ThenByDescending(l => l.AgentFunctionLogId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return (items, total);
    }

    public async Task<int> DeleteOlderThanAsync(DateTime cutoff)
    {
        return await _context.AgentFunctionLogs
            .Where(l => l.CreatedAt < cutoff)
            .ExecuteDeleteAsync();
    }
}
