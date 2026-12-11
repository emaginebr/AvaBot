using Microsoft.EntityFrameworkCore;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Context;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Infra.Repository;

public class AgentSubscriptionRepository : IAgentSubscriptionRepository<AgentSubscription>
{
    private readonly AvaBotContext _context;

    public AgentSubscriptionRepository(AvaBotContext context)
    {
        _context = context;
    }

    public Task<AgentSubscription?> GetByIdAsync(long agentSubscriptionId) =>
        _context.AgentSubscriptions.FirstOrDefaultAsync(s => s.AgentSubscriptionId == agentSubscriptionId);

    public Task<AgentSubscription?> GetActiveByAgentAsync(long agentId) =>
        _context.AgentSubscriptions
            .Where(s => s.AgentId == agentId
                && (s.Status == AgentSubscriptionStatus.Active || s.Status == AgentSubscriptionStatus.Overdue))
            .OrderByDescending(s => s.AgentSubscriptionId)
            .FirstOrDefaultAsync();

    public Task<AgentSubscription?> GetPendingByAgentAsync(long agentId) =>
        _context.AgentSubscriptions
            .Where(s => s.AgentId == agentId && s.Status == AgentSubscriptionStatus.Pending)
            .OrderByDescending(s => s.AgentSubscriptionId)
            .FirstOrDefaultAsync();

    public Task<AgentSubscription?> GetByGatewayIdAsync(string gatewaySubscriptionId) =>
        _context.AgentSubscriptions.FirstOrDefaultAsync(s => s.GatewaySubscriptionId == gatewaySubscriptionId);

    public async Task<AgentSubscription> AddAsync(AgentSubscription subscription)
    {
        var now = DateTime.UtcNow;
        if (subscription.CreatedAt == default)
            subscription.CreatedAt = now;
        subscription.UpdatedAt = now;
        _context.AgentSubscriptions.Add(subscription);
        await _context.SaveChangesAsync();
        return subscription;
    }

    public async Task<AgentSubscription> UpdateAsync(AgentSubscription subscription)
    {
        subscription.UpdatedAt = DateTime.UtcNow;
        // So a propria linha: Update() marcaria tambem o agente carregado (navegacao) como alterado.
        var entry = _context.Entry(subscription);
        if (entry.State == EntityState.Detached)
            entry.State = EntityState.Modified;
        await _context.SaveChangesAsync();
        return subscription;
    }

    public Task<List<AgentSubscription>> ListOverdueAsync(DateOnly today) =>
        _context.AgentSubscriptions
            .Include(s => s.Agent)
            .Where(s => s.Status == AgentSubscriptionStatus.Overdue && s.OverdueSince != null && s.OverdueSince <= today)
            .OrderBy(s => s.OverdueSince)
            .ToListAsync();

    public Task<List<AgentSubscription>> ListCanceledEndingAsync(DateTime now) =>
        _context.AgentSubscriptions
            .Include(s => s.Agent)
            .Where(s => s.Status == AgentSubscriptionStatus.Canceled && s.EndsAt != null && s.EndsAt <= now)
            .OrderBy(s => s.EndsAt)
            .ToListAsync();

    public Task<List<AgentSubscription>> ListByAgentAsync(long agentId) =>
        _context.AgentSubscriptions
            .Where(s => s.AgentId == agentId)
            .OrderByDescending(s => s.AgentSubscriptionId)
            .ToListAsync();

    public Task<List<AgentSubscription>> ListCurrentAsync() =>
        _context.AgentSubscriptions
            .Include(s => s.Agent)
            .Where(s => (s.Status == AgentSubscriptionStatus.Active || s.Status == AgentSubscriptionStatus.Overdue)
                && s.GatewaySubscriptionId != null)
            .OrderBy(s => s.AgentSubscriptionId)
            .ToListAsync();

    public Task<List<long>> ListAgentIdsWithoutSubscriptionAsync(string freePlanKey, DateTime renewsBefore) =>
        _context.Agents
            .Where(a => a.PlanKey != freePlanKey && a.PlanRenewsAt <= renewsBefore
                && !_context.AgentSubscriptions.Any(s => s.AgentId == a.AgentId
                    && (s.Status == AgentSubscriptionStatus.Active
                        || s.Status == AgentSubscriptionStatus.Overdue
                        || (s.Status == AgentSubscriptionStatus.Canceled && s.EndsAt != null))))
            .OrderBy(a => a.PlanRenewsAt)
            .Select(a => a.AgentId)
            .ToListAsync();
}
