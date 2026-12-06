using Microsoft.EntityFrameworkCore;
using AvaBot.Domain.Enums;
using AvaBot.Domain.Models;
using AvaBot.Infra.Context;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Infra.Repository;

public class AgentInviteRepository : IAgentInviteRepository<AgentInvite>
{
    private readonly AvaBotContext _context;

    public AgentInviteRepository(AvaBotContext context)
    {
        _context = context;
    }

    public async Task<AgentInvite?> GetByTokenHashAsync(string tokenHash)
    {
        return await _context.AgentInvites
            .Include(i => i.Agent)
            .Include(i => i.InvitedBy)
            .FirstOrDefaultAsync(i => i.TokenHash == tokenHash);
    }

    public async Task<AgentInvite?> GetPendingAsync(long agentId, string email)
    {
        return await _context.AgentInvites
            .Include(i => i.InvitedBy)
            .FirstOrDefaultAsync(i => i.AgentId == agentId && i.Email == email && i.Status == AgentInviteStatus.Pending);
    }

    public async Task<List<AgentInvite>> ListPendingByAgentAsync(long agentId, DateTime now)
    {
        return await _context.AgentInvites
            .Include(i => i.InvitedBy)
            .Where(i => i.AgentId == agentId && i.Status == AgentInviteStatus.Pending && i.ExpiresAt > now)
            .OrderByDescending(i => i.CreatedAt)
            .ToListAsync();
    }

    public async Task<AgentInvite?> GetByIdAsync(long agentId, long inviteId)
    {
        return await _context.AgentInvites
            .FirstOrDefaultAsync(i => i.AgentId == agentId && i.AgentInviteId == inviteId);
    }

    public async Task<AgentInvite> AddAsync(AgentInvite invite)
    {
        invite.CreatedAt = DateTime.UtcNow;
        invite.UpdatedAt = invite.CreatedAt;
        _context.AgentInvites.Add(invite);
        await _context.SaveChangesAsync();
        return invite;
    }

    public async Task<AgentInvite> UpdateAsync(AgentInvite invite)
    {
        invite.UpdatedAt = DateTime.UtcNow;
        // So o convite: Update() marcaria tambem o agente e os usuarios carregados.
        var entry = _context.Entry(invite);
        if (entry.State == EntityState.Detached)
            entry.State = EntityState.Modified;
        await _context.SaveChangesAsync();
        return invite;
    }
}
