using Microsoft.EntityFrameworkCore;
using AvaBot.Domain.Models;
using AvaBot.Infra.Context;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Infra.Repository;

public class AgentPurchaseRepository : IAgentPurchaseRepository<AgentPurchase>
{
    private readonly AvaBotContext _context;

    public AgentPurchaseRepository(AvaBotContext context)
    {
        _context = context;
    }

    public async Task<AgentPurchase> AddAsync(AgentPurchase purchase)
    {
        if (purchase.CreatedAt == default)
            purchase.CreatedAt = DateTime.UtcNow;
        _context.AgentPurchases.Add(purchase);
        await _context.SaveChangesAsync();
        return purchase;
    }

    public Task<(List<AgentPurchase> Items, int Total)> ListByAgentAsync(long agentId, int page, int pageSize) =>
        PageAsync(_context.AgentPurchases.AsNoTracking().Where(p => p.AgentId == agentId), page, pageSize);

    public async Task<(List<AgentPurchase> Items, int Total)> ListByAgentsAsync(IReadOnlyCollection<long> agentIds, int page, int pageSize)
    {
        if (agentIds.Count == 0)
            return (new List<AgentPurchase>(), 0);

        var ids = agentIds.Distinct().ToList();
        return await PageAsync(_context.AgentPurchases.AsNoTracking().Where(p => ids.Contains(p.AgentId)), page, pageSize);
    }

    private static async Task<(List<AgentPurchase> Items, int Total)> PageAsync(IQueryable<AgentPurchase> query, int page, int pageSize)
    {
        var total = await query.CountAsync();
        var items = await query
            .Include(p => p.Agent)
            .Include(p => p.User)
            .OrderByDescending(p => p.CreatedAt)
            .ThenByDescending(p => p.AgentPurchaseId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return (items, total);
    }
}
