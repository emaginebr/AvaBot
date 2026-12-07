using Microsoft.EntityFrameworkCore;
using AvaBot.Domain.Models;
using AvaBot.Infra.Context;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Infra.Repository;

public class AgentTokenPackRepository : IAgentTokenPackRepository<AgentTokenPack>
{
    private readonly AvaBotContext _context;

    public AgentTokenPackRepository(AvaBotContext context)
    {
        _context = context;
    }

    public async Task<AgentTokenPack> AddAsync(AgentTokenPack pack)
    {
        if (pack.CreatedAt == default)
            pack.CreatedAt = DateTime.UtcNow;
        _context.AgentTokenPacks.Add(pack);
        await _context.SaveChangesAsync();
        return pack;
    }

    public async Task<List<AgentTokenPack>> ListByAgentAsync(long agentId, int limit)
    {
        return await _context.AgentTokenPacks.AsNoTracking()
            .Include(p => p.AddedBy)
            .Where(p => p.AgentId == agentId)
            .OrderByDescending(p => p.CreatedAt)
            .ThenByDescending(p => p.AgentTokenPackId)
            .Take(limit)
            .ToListAsync();
    }
}
