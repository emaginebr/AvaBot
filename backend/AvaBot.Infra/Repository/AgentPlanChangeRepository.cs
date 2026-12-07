using Microsoft.EntityFrameworkCore;
using AvaBot.Domain.Models;
using AvaBot.Infra.Context;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Infra.Repository;

public class AgentPlanChangeRepository : IAgentPlanChangeRepository<AgentPlanChange>
{
    private readonly AvaBotContext _context;

    public AgentPlanChangeRepository(AvaBotContext context)
    {
        _context = context;
    }

    public async Task<AgentPlanChange> AddAsync(AgentPlanChange change)
    {
        if (change.CreatedAt == default)
            change.CreatedAt = DateTime.UtcNow;
        _context.AgentPlanChanges.Add(change);
        await _context.SaveChangesAsync();
        return change;
    }

    public async Task<List<AgentPlanChange>> ListByAgentAsync(long agentId, int limit)
    {
        return await _context.AgentPlanChanges.AsNoTracking()
            .Include(c => c.ChangedBy)
            .Where(c => c.AgentId == agentId)
            .OrderByDescending(c => c.CreatedAt)
            .ThenByDescending(c => c.AgentPlanChangeId)
            .Take(limit)
            .ToListAsync();
    }
}
