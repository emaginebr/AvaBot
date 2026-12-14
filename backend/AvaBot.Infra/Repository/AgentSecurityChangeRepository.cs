using AvaBot.Domain.Models;
using AvaBot.Infra.Context;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Infra.Repository;

/// <summary>Feature 041: grava as alteracoes em avabot_agent_security_changes.</summary>
public class AgentSecurityChangeRepository : IAgentSecurityChangeRepository<AgentSecurityChange>
{
    private readonly AvaBotContext _context;

    public AgentSecurityChangeRepository(AvaBotContext context)
    {
        _context = context;
    }

    public async Task AddRangeAsync(IReadOnlyCollection<AgentSecurityChange> changes)
    {
        if (changes.Count == 0)
            return;
        _context.AgentSecurityChanges.AddRange(changes);
        await _context.SaveChangesAsync();
    }
}
