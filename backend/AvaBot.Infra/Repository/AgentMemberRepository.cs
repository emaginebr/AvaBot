using Microsoft.EntityFrameworkCore;
using AvaBot.Domain.Models;
using AvaBot.Infra.Context;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Infra.Repository;

public class AgentMemberRepository : IAgentMemberRepository<AgentMember>
{
    private readonly AvaBotContext _context;

    public AgentMemberRepository(AvaBotContext context)
    {
        _context = context;
    }

    public async Task<bool> IsMemberAsync(long agentId, long userId)
    {
        return await _context.AgentMembers.AnyAsync(m => m.AgentId == agentId && m.UserId == userId);
    }

    public async Task<List<AgentMember>> ListByAgentAsync(long agentId)
    {
        return await _context.AgentMembers
            .Include(m => m.User)
            .Where(m => m.AgentId == agentId)
            .OrderBy(m => m.CreatedAt)
            .ToListAsync();
    }

    public async Task<AgentMember> AddAsync(AgentMember member)
    {
        member.CreatedAt = DateTime.UtcNow;
        _context.AgentMembers.Add(member);
        await _context.SaveChangesAsync();
        return member;
    }

    public async Task<bool> RemoveAsync(long agentId, long userId)
    {
        var removed = await _context.AgentMembers
            .Where(m => m.AgentId == agentId && m.UserId == userId)
            .ExecuteDeleteAsync();
        return removed > 0;
    }
}
