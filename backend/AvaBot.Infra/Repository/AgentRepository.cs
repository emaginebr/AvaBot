using Microsoft.EntityFrameworkCore;
using AvaBot.Domain.Models;
using AvaBot.Infra.Context;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Infra.Repository;

public class AgentRepository : IAgentRepository<Agent>
{
    private readonly AvaBotContext _context;

    public AgentRepository(AvaBotContext context)
    {
        _context = context;
    }

    public async Task<List<Agent>> GetAllAsync()
    {
        return await _context.Agents.OrderByDescending(a => a.CreatedAt).ToListAsync();
    }

    public async Task<Agent?> GetByIdAsync(long id)
    {
        return await _context.Agents.FirstOrDefaultAsync(a => a.AgentId == id);
    }

    public async Task<Agent?> GetBySlugAsync(string slug)
    {
        return await _context.Agents.FirstOrDefaultAsync(a => a.Slug == slug);
    }

    public async Task<Agent> CreateAsync(Agent agent)
    {
        agent.CreatedAt = DateTime.UtcNow;
        agent.UpdatedAt = DateTime.UtcNow;
        // O dono e sempre membro (feature 023): gravado junto com o agente.
        if (agent.OwnerUserId.HasValue && !agent.Members.Any(m => m.UserId == agent.OwnerUserId.Value))
            agent.Members.Add(new AgentMember { UserId = agent.OwnerUserId.Value, CreatedAt = agent.CreatedAt });
        _context.Agents.Add(agent);
        await _context.SaveChangesAsync();
        return agent;
    }

    public async Task<Agent> UpdateAsync(Agent agent)
    {
        agent.UpdatedAt = DateTime.UtcNow;
        _context.Agents.Update(agent);
        await _context.SaveChangesAsync();
        return agent;
    }

    public async Task<bool> SlugExistsAsync(string slug, long? excludeId = null)
    {
        return await _context.Agents.AnyAsync(a => a.Slug == slug && (excludeId == null || a.AgentId != excludeId));
    }

    public async Task<Agent?> GetByTelegramBotTokenAsync(string token, long? excludeId = null)
    {
        return await _context.Agents.FirstOrDefaultAsync(a =>
            a.TelegramBotToken == token && (excludeId == null || a.AgentId != excludeId));
    }

    public async Task<Agent?> GetByWhatsappTokenAsync(string token, long? excludeId = null)
    {
        return await _context.Agents.FirstOrDefaultAsync(a =>
            a.WhatsappToken == token && (excludeId == null || a.AgentId != excludeId));
    }

    public async Task<List<Agent>> GetAllByMemberAsync(long userId)
    {
        return await _context.Agents
            .Include(a => a.Owner)
            .Where(a => a.Members.Any(m => m.UserId == userId))
            .OrderByDescending(a => a.CreatedAt)
            .ToListAsync();
    }

    public async Task<Agent?> GetByIdAsync(long id, long userId)
    {
        return await _context.Agents
            .Include(a => a.Owner)
            .FirstOrDefaultAsync(a => a.AgentId == id && a.Members.Any(m => m.UserId == userId));
    }

    public async Task<Agent?> GetBySlugAsync(string slug, long userId)
    {
        return await _context.Agents
            .Include(a => a.Owner)
            .FirstOrDefaultAsync(a => a.Slug == slug && a.Members.Any(m => m.UserId == userId));
    }
}
