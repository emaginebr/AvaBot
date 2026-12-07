using System.Globalization;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.Repository;
using AvaBot.Infra.Repository;

namespace AvaBot.Application.Services.AiUsage;

/// <summary>
/// Monta o resumo de consumo do dashboard (feature 026): o banco devolve as somas por dia de
/// Brasilia, agente e tipo; aqui sao separados o periodo atual e o anterior e preenchidos os dias vazios.
/// </summary>
public class AiUsageQueryService
{
    public static readonly int[] AllowedPeriods = { 7, 14, 30 };
    public const int BrasiliaOffsetHours = AiUsageRepository.BrasiliaOffsetHours;

    private readonly IAiUsageRepository<AiUsageRecord> _repository;

    public AiUsageQueryService(IAiUsageRepository<AiUsageRecord> repository)
    {
        _repository = repository;
    }

    public static bool IsAllowedPeriod(int days) => AllowedPeriods.Contains(days);

    public async Task<TokenUsageSummaryInfo> GetSummaryAsync(long userId, int days, DateTime nowUtc)
    {
        if (!IsAllowedPeriod(days))
            throw new ArgumentOutOfRangeException(nameof(days), "Periodo invalido. Use 7, 14 ou 30 dias.");

        var today = nowUtc.AddHours(BrasiliaOffsetHours).Date;
        var from = today.AddDays(-(days - 1));
        var previousFrom = from.AddDays(-days);

        // Inicio do dia local anterior em UTC ate o momento da consulta.
        var fromUtc = previousFrom.AddHours(-BrasiliaOffsetHours);
        var aggregates = await _repository.GetDailyAggregatesAsync(userId, fromUtc, nowUtc);

        var current = aggregates.Where(a => a.Day >= from && a.Day <= today).ToList();
        var previous = aggregates.Where(a => a.Day >= previousFrom && a.Day < from).ToList();

        var input = current.Sum(a => a.InputTokens);
        var output = current.Sum(a => a.OutputTokens);
        var total = input + output;
        var previousTotal = previous.Sum(a => a.InputTokens + a.OutputTokens);

        var byDay = current.GroupBy(a => a.Day).ToDictionary(g => g.Key, g => g.ToList());
        var daily = Enumerable.Range(0, days).Select(i =>
        {
            var day = from.AddDays(i);
            var items = byDay.TryGetValue(day, out var list) ? list : new List<AiUsageDailyAggregate>();
            var dayInput = items.Sum(a => a.InputTokens);
            var dayOutput = items.Sum(a => a.OutputTokens);
            return new TokenUsageDayInfo
            {
                Date = FormatDate(day),
                InputTokens = dayInput,
                OutputTokens = dayOutput,
                TotalTokens = dayInput + dayOutput,
                Requests = items.Sum(a => a.Requests)
            };
        }).ToList();

        var byAgent = current
            .GroupBy(a => a.AgentId)
            .Select(g => new TokenUsageAgentInfo
            {
                AgentId = g.Key,
                AgentName = g.First().AgentName,
                TotalTokens = g.Sum(a => a.InputTokens + a.OutputTokens),
            })
            .Where(a => a.TotalTokens > 0)
            .OrderByDescending(a => a.TotalTokens)
            .ThenBy(a => a.AgentName)
            .ToList();
        byAgent.ForEach(a => a.Share = Share(a.TotalTokens, total));

        var byType = current
            .GroupBy(a => a.UsageType)
            .Select(g => new TokenUsageTypeInfo
            {
                Type = TypeName(g.Key),
                TotalTokens = g.Sum(a => a.InputTokens + a.OutputTokens)
            })
            .Where(t => t.TotalTokens > 0)
            .OrderByDescending(t => t.TotalTokens)
            .ToList();
        byType.ForEach(t => t.Share = Share(t.TotalTokens, total));

        return new TokenUsageSummaryInfo
        {
            Days = days,
            From = FormatDate(from),
            To = FormatDate(today),
            Total = new TokenUsageTotalInfo
            {
                InputTokens = input,
                OutputTokens = output,
                TotalTokens = total,
                Requests = current.Sum(a => a.Requests)
            },
            PreviousTotalTokens = previousTotal,
            ChangeRatio = previousTotal > 0 ? (double)(total - previousTotal) / previousTotal : null,
            Daily = daily,
            ByAgent = byAgent,
            ByType = byType
        };
    }

    /// <summary>Nome camelCase do tipo de uso no contrato (chat, searchRewrite, agentTest, knowledgeIngestion).</summary>
    public static string TypeName(AiUsageType type)
    {
        var name = type.ToString();
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    private static double Share(long part, long total) => total > 0 ? (double)part / total : 0;

    private static string FormatDate(DateTime day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
