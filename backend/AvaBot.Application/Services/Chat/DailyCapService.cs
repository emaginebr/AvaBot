using Microsoft.Extensions.Options;
using AvaBot.Application.Services.Plans;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Settings;
using AvaBot.Infra.Interfaces.Repository;
using AvaBot.Infra.Repository;

namespace AvaBot.Application.Services.Chat;

/// <summary>
/// Feature 040 (US4): teto diario do canal publico (site, widget, Telegram e WhatsApp), em tokens: uma fracao da cota
/// mensal do plano, inclusive no modo de chave propria. O painel e o MCP nao entram no teto.
/// </summary>
public class DailyCapService
{
    private readonly IAgentDailyUsageRepository _usage;
    private readonly IAgentPlanPolicy _plans;
    private readonly ChatLimitsSettings _limits;
    private readonly Func<DateTime> _utcNow;

    public DailyCapService(IAgentDailyUsageRepository usage, IAgentPlanPolicy plans, IOptions<ChatLimitsSettings> limits)
        : this(usage, plans, limits, () => DateTime.UtcNow) { }

    public DailyCapService(IAgentDailyUsageRepository usage, IAgentPlanPolicy plans, IOptions<ChatLimitsSettings> limits, Func<DateTime> utcNow)
    {
        _usage = usage;
        _plans = plans;
        _limits = limits.Value;
        _utcNow = utcNow;
    }

    public int DefaultPercent => Math.Clamp(_limits.DefaultDailyCapPercent, 1, 100);

    public int PercentFor(Agent agent) => agent.DailyPublicCapPercent is { } percent ? Math.Clamp((int)percent, 1, 100) : DefaultPercent;

    /// <summary>
    /// Teto em tokens. Planos sem cota mensal (Gratuito e Basic, que usam tokens avulsos ou chave propria) usam como
    /// base ChatLimits:CapBaseTokensWithoutPlanQuota, para o canal publico nao ficar fechado.
    /// </summary>
    public long CapTokensFor(Agent agent)
    {
        var monthly = _plans.Get(agent).MonthlyTokens;
        var basis = monthly > 0 ? monthly : Math.Max(0, _limits.CapBaseTokensWithoutPlanQuota);
        return basis * PercentFor(agent) / 100;
    }

    public DateOnly Today => BrasiliaDay.For(_utcNow());

    public DateTime ResetAtUtc => BrasiliaDay.NextMidnightUtc(_utcNow());

    public async Task<(bool Reached, long CapTokens)> CheckAsync(Agent agent)
    {
        var cap = CapTokensFor(agent);
        var used = await _usage.GetPublicTokensAsync(agent.AgentId, Today);
        return (used >= cap, cap);
    }

    public async Task<ChatProtectionInfo> GetInfoAsync(Agent agent, bool canEdit)
    {
        var cap = CapTokensFor(agent);
        var used = await _usage.GetPublicTokensAsync(agent.AgentId, Today);
        return new ChatProtectionInfo
        {
            DailyCapPercent = PercentFor(agent),
            IsDefaultCap = agent.DailyPublicCapPercent == null,
            DefaultCapPercent = DefaultPercent,
            DailyCapTokens = cap,
            TodayPublicTokens = used,
            CapReachedToday = used >= cap,
            CanEdit = canEdit
        };
    }
}
