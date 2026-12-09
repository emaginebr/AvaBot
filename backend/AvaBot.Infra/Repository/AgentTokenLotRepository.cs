using Microsoft.EntityFrameworkCore;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Context;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Infra.Repository;

/// <summary>
/// Lotes de tokens (feature 033, research R5/R6). O Postgres nao aceita FOR UPDATE com funcoes de janela, entao o
/// debito trava os lotes validos do agente, rateia em memoria e grava um UPDATE por lote, tudo numa transacao
/// curta: debitos simultaneos do mesmo agente (inclusive entre replicas) ficam em fila.
/// </summary>
public class AgentTokenLotRepository : IAgentTokenLotRepository<AgentTokenLot>
{
    private readonly AvaBotContext _context;

    public AgentTokenLotRepository(AvaBotContext context)
    {
        _context = context;
    }

    public async Task<int> AddRangeAsync(IReadOnlyCollection<AgentTokenLot> lots)
    {
        var inserted = 0;
        foreach (var lot in lots)
        {
            // ON CONFLICT no indice unico parcial: a mesma compra com o mesmo inicio nao duplica (idempotencia).
            inserted += await _context.Database.ExecuteSqlInterpolatedAsync($@"
                INSERT INTO avabot_agent_token_lots
                    (agent_id, source, agent_purchase_id, plan_key, plan_name, tokens_granted, tokens_used, starts_at, expires_at, created_at)
                VALUES
                    ({lot.AgentId}, {(int)lot.Source}, {lot.AgentPurchaseId}, {lot.PlanKey}, {lot.PlanName}, {lot.TokensGranted}, 0,
                     {lot.StartsAt}, {lot.ExpiresAt}, {lot.CreatedAt})
                ON CONFLICT (agent_purchase_id, starts_at) WHERE agent_purchase_id IS NOT NULL DO NOTHING");
        }
        return inserted;
    }

    public async Task<TokenLotAvailability> GetAvailableAsync(long agentId, DateTime nowUtc)
    {
        var active = await ValidLots(agentId, nowUtc)
            .OrderBy(l => l.ExpiresAt).ThenBy(l => l.Source).ThenBy(l => l.LotId)
            .Select(l => new { l.Source, l.ExpiresAt, Remaining = l.TokensGranted - l.TokensUsed })
            .ToListAsync();

        var nextPlan = await _context.AgentTokenLots.AsNoTracking()
            .Where(l => l.AgentId == agentId && l.Source == TokenLotSource.Plan && l.RevokedAt == null && l.StartsAt > nowUtc)
            .OrderBy(l => l.StartsAt).ThenBy(l => l.LotId)
            .Select(l => new { l.StartsAt, l.TokensGranted })
            .FirstOrDefaultAsync();

        var first = active.FirstOrDefault();
        DateTime? nextExpiresAt = first?.ExpiresAt;
        // Todos os lotes que vencem no mesmo instante do primeiro entram na "proxima expiracao".
        var nextExpiresTokens = first == null ? 0 : active.Where(l => l.ExpiresAt == first.ExpiresAt).Sum(l => l.Remaining);

        return new TokenLotAvailability(
            active.Where(l => l.Source == TokenLotSource.Plan).Sum(l => l.Remaining),
            active.Where(l => l.Source == TokenLotSource.Purchase).Sum(l => l.Remaining),
            nextExpiresAt,
            nextExpiresTokens,
            nextPlan?.StartsAt,
            nextPlan?.TokensGranted ?? 0);
    }

    public Task<bool> HasAvailableAsync(long agentId, DateTime nowUtc) => ValidLots(agentId, nowUtc).AnyAsync();

    public async Task<long> DebitAsync(long agentId, long tokens, DateTime nowUtc)
    {
        if (tokens <= 0)
            return 0;

        long forgiven = 0;
        if (_context.Database.CurrentTransaction != null)
            return await DebitCoreAsync(agentId, tokens, nowUtc);

        // Transacao propria: o FOR UPDATE so trava ate o commit.
        await using var transaction = await _context.Database.BeginTransactionAsync();
        forgiven = await DebitCoreAsync(agentId, tokens, nowUtc);
        await transaction.CommitAsync();
        return forgiven;
    }

    private async Task<long> DebitCoreAsync(long agentId, long tokens, DateTime nowUtc)
    {
        // SQL sem composicao (so ToList): o EF executa como esta, com o FOR UPDATE.
        var lots = await _context.Database.SqlQuery<LotRow>($@"
            SELECT lot_id AS ""LotId"", tokens_granted AS ""TokensGranted"", tokens_used AS ""TokensUsed""
              FROM avabot_agent_token_lots
             WHERE agent_id = {agentId}
               AND revoked_at IS NULL
               AND starts_at <= {nowUtc}
               AND expires_at > {nowUtc}
               AND tokens_used < tokens_granted
             ORDER BY expires_at, source, lot_id
               FOR UPDATE")
            .ToListAsync();

        var remaining = tokens;
        foreach (var lot in lots)
        {
            if (remaining <= 0)
                break;
            var take = Math.Min(remaining, lot.TokensGranted - lot.TokensUsed);
            if (take <= 0)
                continue;

            await _context.Database.ExecuteSqlInterpolatedAsync($@"
                UPDATE avabot_agent_token_lots
                   SET tokens_used = tokens_used + {take}
                 WHERE lot_id = {lot.LotId}");
            remaining -= take;
        }

        return Math.Max(0, remaining);
    }

    public async Task<(List<AgentTokenLot> Items, int Total)> ListAsync(long agentId, DateTime nowUtc, int page, int pageSize)
    {
        // Sem os lotes que nunca foram liberados: a liberar ou revogados antes do inicio.
        var query = _context.AgentTokenLots.AsNoTracking()
            .Where(l => l.AgentId == agentId && l.StartsAt <= (l.RevokedAt ?? nowUtc));

        var total = await query.CountAsync();
        var items = await query
            .OrderByDescending(l => l.StartsAt).ThenByDescending(l => l.LotId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();
        return (items, total);
    }

    public Task<int> RevokeByPurchaseAsync(long agentPurchaseId, TokenLotRevokeReason reason, DateTime nowUtc) =>
        _context.AgentTokenLots
            .Where(l => l.AgentPurchaseId == agentPurchaseId && l.RevokedAt == null && l.ExpiresAt > nowUtc)
            .ExecuteUpdateAsync(s => s
                .SetProperty(l => l.RevokedAt, nowUtc)
                .SetProperty(l => l.RevokeReason, reason));

    public Task<int> RevokePlanLotsAsync(long agentId, TokenLotRevokeReason reason, DateTime nowUtc) =>
        _context.AgentTokenLots
            .Where(l => l.AgentId == agentId && l.Source == TokenLotSource.Plan && l.RevokedAt == null && l.ExpiresAt > nowUtc)
            .ExecuteUpdateAsync(s => s
                .SetProperty(l => l.RevokedAt, nowUtc)
                .SetProperty(l => l.RevokeReason, reason));

    // ---------- Feature 035: credito proporcional do upgrade ----------

    public Task<AgentTokenLot?> GetCurrentPlanLotAsync(long agentId, DateTime nowUtc) =>
        _context.AgentTokenLots.AsNoTracking()
            .Where(l => l.AgentId == agentId && l.Source == TokenLotSource.Plan && l.RevokedAt == null
                && l.AgentPurchaseId != null && l.StartsAt <= nowUtc && l.ExpiresAt > nowUtc)
            .OrderByDescending(l => l.StartsAt)
            .ThenByDescending(l => l.LotId)
            .FirstOrDefaultAsync();

    public Task<List<AgentTokenLot>> ListPlanLotsByPurchaseAsync(long agentPurchaseId) =>
        _context.AgentTokenLots.AsNoTracking()
            .Where(l => l.AgentPurchaseId == agentPurchaseId && l.Source == TokenLotSource.Plan)
            .OrderBy(l => l.StartsAt)
            .ToListAsync();

    public Task<List<AgentTokenLot>> ListScheduledPlanLotsAsync(long agentId, DateTime nowUtc) =>
        _context.AgentTokenLots.AsNoTracking()
            .Where(l => l.AgentId == agentId && l.Source == TokenLotSource.Plan && l.RevokedAt == null
                && l.AgentPurchaseId != null && l.StartsAt > nowUtc)
            .OrderBy(l => l.StartsAt)
            .ToListAsync();

    private IQueryable<AgentTokenLot> ValidLots(long agentId, DateTime nowUtc) =>
        _context.AgentTokenLots.AsNoTracking()
            .Where(l => l.AgentId == agentId && l.RevokedAt == null && l.StartsAt <= nowUtc && l.ExpiresAt > nowUtc
                && l.TokensUsed < l.TokensGranted);

    private sealed class LotRow
    {
        public long LotId { get; set; }
        public long TokensGranted { get; set; }
        public long TokensUsed { get; set; }
    }
}
