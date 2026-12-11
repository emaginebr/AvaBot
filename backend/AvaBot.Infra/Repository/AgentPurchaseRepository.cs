using Microsoft.EntityFrameworkCore;
using AvaBot.Domain.Models;
using AvaBot.DTO;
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

    // ---------- Feature 032: pagamento ----------

    public Task<AgentPurchase?> GetByIdAsync(long agentPurchaseId) =>
        _context.AgentPurchases
            .Include(p => p.Agent)
            .FirstOrDefaultAsync(p => p.AgentPurchaseId == agentPurchaseId);

    public Task<AgentPurchase?> GetByGatewayPaymentIdAsync(string gatewayPaymentId) =>
        _context.AgentPurchases
            .Include(p => p.Agent)
            .FirstOrDefaultAsync(p => p.GatewayPaymentId == gatewayPaymentId);

    public async Task<AgentPurchase> UpdateAsync(AgentPurchase purchase)
    {
        // So a propria linha: Update() marcaria tambem o agente carregado (navegacao) como alterado.
        var entry = _context.Entry(purchase);
        if (entry.State == EntityState.Detached)
            entry.State = EntityState.Modified;
        await _context.SaveChangesAsync();
        return purchase;
    }

    public Task<List<AgentPurchase>> ListPendingAsync(DateTime olderThan, int limit) =>
        _context.AgentPurchases
            .Include(p => p.Agent)
            .Where(p => p.PaymentStatus == PurchasePaymentStatus.Pending && p.GatewayPaymentId != null && p.CreatedAt < olderThan)
            .OrderBy(p => p.CreatedAt)
            .Take(limit)
            .ToListAsync();

    public Task<AgentPurchase?> GetPendingTokenPackAsync(long agentId, long tokens) =>
        _context.AgentPurchases
            .Include(p => p.Agent)
            .Where(p => p.AgentId == agentId && p.Type == PurchaseType.TokenPack && p.Tokens == tokens
                && p.PaymentStatus == PurchasePaymentStatus.Pending)
            .OrderByDescending(p => p.CreatedAt)
            .FirstOrDefaultAsync();

    public Task<List<AgentPurchase>> ListBySubscriptionAsync(long agentSubscriptionId) =>
        _context.AgentPurchases
            .Include(p => p.Agent)
            .Where(p => p.AgentSubscriptionId == agentSubscriptionId)
            .OrderByDescending(p => p.AgentPurchaseId)
            .ToListAsync();

    public async Task<bool> TryMarkAppliedAsync(long agentPurchaseId, DateTime appliedAt)
    {
        // UPDATE atomico: com duas confirmacoes ao mesmo tempo, a segunda espera a trava da linha e, depois do
        // commit da primeira, nao encontra mais applied_at nulo.
        var rows = await _context.AgentPurchases
            .Where(p => p.AgentPurchaseId == agentPurchaseId && p.AppliedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.AppliedAt, appliedAt));
        return rows == 1;
    }

    public async Task<bool> TryUpdateStatusAsync(long agentPurchaseId, PurchasePaymentStatus from, PurchasePaymentStatus to, DateTime checkedAt)
    {
        var rows = await _context.AgentPurchases
            .Where(p => p.AgentPurchaseId == agentPurchaseId && p.PaymentStatus == from)
            .ExecuteUpdateAsync(s => s
                .SetProperty(p => p.PaymentStatus, to)
                .SetProperty(p => p.StatusCheckedAt, checkedAt));
        return rows == 1;
    }

    // ---------- Feature 035 ----------

    public async Task DeferApplyAsync(long agentPurchaseId, DateTime applyAt)
    {
        await _context.AgentPurchases
            .Where(p => p.AgentPurchaseId == agentPurchaseId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(p => p.AppliedAt, (DateTime?)null)
                .SetProperty(p => p.ApplyAt, applyAt));
    }

    public Task<List<AgentPurchase>> ListDueScheduledAsync(DateTime nowUtc, int limit) =>
        _context.AgentPurchases
            .Include(p => p.Agent)
            .Where(p => p.AppliedAt == null && p.ApplyAt != null && p.ApplyAt <= nowUtc
                && p.PaymentStatus == PurchasePaymentStatus.Paid)
            .OrderBy(p => p.ApplyAt)
            .ThenBy(p => p.AgentPurchaseId)
            .Take(limit)
            .ToListAsync();

    public Task<List<AgentPurchase>> ListAwaitingApplyByAgentAsync(long agentId) =>
        _context.AgentPurchases
            .Include(p => p.Agent)
            .Where(p => p.AgentId == agentId && p.AppliedAt == null && p.ApplyAt != null
                && p.PaymentStatus == PurchasePaymentStatus.Paid)
            .OrderBy(p => p.ApplyAt)
            .ThenBy(p => p.AgentPurchaseId)
            .ToListAsync();

    public Task<AgentPurchase?> GetLastAppliedPlanPurchaseAsync(long agentId) =>
        _context.AgentPurchases
            .AsNoTracking()
            .Where(p => p.AgentId == agentId && p.Type != PurchaseType.TokenPack && p.AppliedAt != null
                && p.PaymentStatus == PurchasePaymentStatus.Paid && p.Amount > 0)
            .OrderByDescending(p => p.AppliedAt)
            .ThenByDescending(p => p.AgentPurchaseId)
            .FirstOrDefaultAsync();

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
