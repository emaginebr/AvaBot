using Microsoft.EntityFrameworkCore;
using AvaBot.Domain.Models;
using AvaBot.Infra.Context;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Infra.Repository;

public class AgentMcpTokenRepository : IAgentMcpTokenRepository<AgentMcpToken>
{
    private readonly AvaBotContext _context;

    public AgentMcpTokenRepository(AvaBotContext context)
    {
        _context = context;
    }

    public async Task<AgentMcpToken?> GetActiveByHashAsync(string tokenHash)
    {
        return await _context.AgentMcpTokens.AsNoTracking()
            .Include(t => t.Agent)
            .FirstOrDefaultAsync(t => t.TokenHash == tokenHash && t.Status == AgentMcpToken.StatusActive);
    }

    public async Task<List<AgentMcpToken>> ListByAgentAsync(long agentId, int limit)
    {
        return await _context.AgentMcpTokens.AsNoTracking()
            .Include(t => t.CreatedBy)
            .Where(t => t.AgentId == agentId)
            .OrderByDescending(t => t.Status)
            .ThenByDescending(t => t.CreatedAt)
            .ThenByDescending(t => t.AgentMcpTokenId)
            .Take(limit)
            .ToListAsync();
    }

    public async Task<int> CountActiveAsync(long agentId)
    {
        return await _context.AgentMcpTokens.CountAsync(t => t.AgentId == agentId && t.Status == AgentMcpToken.StatusActive);
    }

    public async Task<AgentMcpToken?> GetByIdAsync(long agentId, long tokenId)
    {
        return await _context.AgentMcpTokens
            .Include(t => t.CreatedBy)
            .FirstOrDefaultAsync(t => t.AgentMcpTokenId == tokenId && t.AgentId == agentId);
    }

    public async Task<AgentMcpToken> InsertAsync(AgentMcpToken token)
    {
        if (token.CreatedAt == default)
            token.CreatedAt = DateTime.UtcNow;
        _context.AgentMcpTokens.Add(token);
        await _context.SaveChangesAsync();
        return token;
    }

    public async Task<AgentMcpToken> UpdateAsync(AgentMcpToken token)
    {
        // Marca so o token: agente e criador carregados nao sao tocados.
        _context.Entry(token).State = EntityState.Modified;
        await _context.SaveChangesAsync();
        return token;
    }

    public async Task TouchLastUsedAsync(long tokenId, DateTime now, TimeSpan minInterval)
    {
        var threshold = now - minInterval;
        await _context.AgentMcpTokens
            .Where(t => t.AgentMcpTokenId == tokenId && (t.LastUsedAt == null || t.LastUsedAt < threshold))
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.LastUsedAt, now));
    }
}
