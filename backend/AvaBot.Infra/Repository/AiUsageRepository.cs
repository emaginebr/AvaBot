using Microsoft.EntityFrameworkCore;
using AvaBot.Domain.Models;
using AvaBot.Infra.Context;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Infra.Repository;

public class AiUsageRepository : IAiUsageRepository<AiUsageRecord>
{
    /// <summary>America/Sao_Paulo e UTC-3 fixo desde o fim do horario de verao (2019).</summary>
    public const int BrasiliaOffsetHours = -3;

    private readonly AvaBotContext _context;

    public AiUsageRepository(AvaBotContext context)
    {
        _context = context;
    }

    public async Task CreateManyAsync(IReadOnlyList<AiUsageRecord> records)
    {
        if (records.Count == 0) return;
        _context.AiUsageRecords.AddRange(records);
        await _context.SaveChangesAsync();
    }

    public async Task<List<AiUsageDailyAggregate>> GetDailyAggregatesAsync(long userId, DateTime fromUtc, DateTime toUtc)
    {
        // O GROUP BY roda no banco sobre o indice (agent_id, created_at): so voltam as somas (research R8).
        var rows = await _context.AiUsageRecords
            .Where(u => u.CreatedAt >= fromUtc && u.CreatedAt < toUtc)
            .Where(u => _context.AgentMembers.Any(m => m.AgentId == u.AgentId && m.UserId == userId))
            .GroupBy(u => new
            {
                Day = u.CreatedAt.AddHours(BrasiliaOffsetHours).Date,
                u.AgentId,
                AgentName = u.Agent!.Name,
                u.UsageType
            })
            .Select(g => new
            {
                g.Key.Day,
                g.Key.AgentId,
                g.Key.AgentName,
                g.Key.UsageType,
                InputTokens = g.Sum(u => (long)(u.InputTokens ?? 0)),
                OutputTokens = g.Sum(u => (long)(u.OutputTokens ?? 0)),
                Requests = g.Count()
            })
            .ToListAsync();

        return rows.Select(r => new AiUsageDailyAggregate
        {
            Day = r.Day,
            AgentId = r.AgentId,
            AgentName = r.AgentName,
            UsageType = r.UsageType,
            InputTokens = r.InputTokens,
            OutputTokens = r.OutputTokens,
            Requests = r.Requests
        }).ToList();
    }
}
