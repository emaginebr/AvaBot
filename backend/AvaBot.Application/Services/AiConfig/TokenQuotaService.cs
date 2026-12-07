using AvaBot.Application.Services.Plans;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;
using AvaBot.Infra.Repository;
using Microsoft.Extensions.Logging;

namespace AvaBot.Application.Services.AiConfig;

/// <summary>
/// Saldo de tokens dos modelos da AvaBot (feature 027, research R5; feature 028, research R7/R8).
/// A cota mensal vem do plano do agente; o mes e o do horario de Brasilia e a linha do mes nasce na
/// primeira consulta, entao a virada do mes renova o saldo sem job. O saldo avulso fica no agente,
/// nao expira e so e usado depois do mensal.
/// </summary>
public class TokenQuotaService : ITokenQuotaService
{
    /// <summary>Abaixo desta fracao da cota mensal (sem avulso), o status vira "low".</summary>
    public const double LowBalanceFraction = 0.10;

    private readonly IAgentTokenBalanceRepository<AgentTokenBalance> _repository;
    private readonly IAgentPlanPolicy _planPolicy;
    private readonly ILogger<TokenQuotaService> _logger;
    private readonly Func<DateTime> _utcNow;

    public TokenQuotaService(
        IAgentTokenBalanceRepository<AgentTokenBalance> repository,
        IAgentPlanPolicy planPolicy,
        ILogger<TokenQuotaService> logger)
        : this(repository, planPolicy, logger, () => DateTime.UtcNow) { }

    public TokenQuotaService(
        IAgentTokenBalanceRepository<AgentTokenBalance> repository,
        IAgentPlanPolicy planPolicy,
        ILogger<TokenQuotaService> logger,
        Func<DateTime> utcNow)
    {
        _repository = repository;
        _planPolicy = planPolicy;
        _logger = logger;
        _utcNow = utcNow;
    }

    public static DateOnly PeriodStartFor(DateTime utcNow)
    {
        var local = utcNow.AddHours(AiUsageRepository.BrasiliaOffsetHours);
        return new DateOnly(local.Year, local.Month, 1);
    }

    /// <summary>Plano (cota mensal) e saldo avulso do agente; agente inexistente vale como Gratuito sem avulso.</summary>
    private async Task<(long MonthlyQuota, long Extra)> LoadAgentAsync(long agentId)
    {
        var state = await _repository.GetAgentQuotaStateAsync(agentId);
        var plan = _planPolicy.Get(state?.PlanKey);
        return (Math.Max(0, plan.MonthlyTokens), state?.ExtraTokenBalance ?? 0);
    }

    private async Task<AgentTokenBalance> LoadBalanceAsync(long agentId, DateOnly period, long monthlyQuota)
    {
        await _repository.EnsurePeriodAsync(agentId, period, monthlyQuota);
        return await _repository.GetAsync(agentId, period)
            ?? new AgentTokenBalance { AgentId = agentId, PeriodStart = period, QuotaTokens = monthlyQuota };
    }

    public async Task EnsureAvailableAsync(long agentId, CancellationToken cancellationToken = default)
    {
        var period = PeriodStartFor(_utcNow());
        var (quota, extra) = await LoadAgentAsync(agentId);
        var balance = await LoadBalanceAsync(agentId, period, quota);
        if (balance.UsedTokens < balance.QuotaTokens || extra > 0)
            return;

        try
        {
            await _repository.IncrementBlockedAsync(agentId, period);
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Mensagem bloqueada nao contabilizada (agentId={AgentId}): {Error}", agentId, ex.GetType().Name);
        }

        _logger.LogWarning("Agente {AgentId} sem saldo de tokens no mes {Period}.", agentId, period);
        throw new TokenQuotaExceededException(agentId);
    }

    public async Task DebitAsync(long agentId, long tokens)
    {
        if (tokens <= 0) return;
        var period = PeriodStartFor(_utcNow());
        try
        {
            var (quota, _) = await LoadAgentAsync(agentId);
            await _repository.EnsurePeriodAsync(agentId, period, quota);
            var after = await _repository.AddUsedAsync(agentId, period, tokens);
            if (after == null) return;

            // O que passou da cota mensal sai do saldo avulso (FR-019).
            var excess = Math.Min(tokens, Math.Max(0, after.UsedTokens - after.QuotaTokens));
            if (excess > 0)
                await _repository.DebitExtraAsync(agentId, excess);
        }
        catch (Exception ex)
        {
            // O debito nunca derruba a resposta ja entregue; o registro em avabot_ai_usage continua valendo.
            _logger.LogWarning("Debito de {Tokens} tokens nao gravado (agentId={AgentId}): {Error}", tokens, agentId, ex.GetType().Name);
        }
    }

    public async Task<TokenQuotaInfo> GetStatusAsync(long agentId, bool appliesToAgent)
    {
        var period = PeriodStartFor(_utcNow());
        var (quota, extra) = await LoadAgentAsync(agentId);
        var balance = await LoadBalanceAsync(agentId, period, quota);
        var monthlyRemaining = Math.Max(0, balance.QuotaTokens - balance.UsedTokens);
        var remaining = monthlyRemaining + Math.Max(0, extra);

        return new TokenQuotaInfo
        {
            AppliesToAgent = appliesToAgent,
            PeriodStart = period.ToString("yyyy-MM-dd"),
            RenewsAt = period.AddMonths(1).ToString("yyyy-MM-dd"),
            QuotaTokens = balance.QuotaTokens,
            UsedTokens = balance.UsedTokens,
            MonthlyQuotaTokens = balance.QuotaTokens,
            MonthlyUsedTokens = balance.UsedTokens,
            MonthlyRemainingTokens = monthlyRemaining,
            ExtraTokens = extra,
            RemainingTokens = remaining,
            BlockedMessages = balance.BlockedMessages,
            Status = remaining <= 0
                ? "exhausted"
                : extra <= 0 && monthlyRemaining < balance.QuotaTokens * LowBalanceFraction ? "low" : "ok"
        };
    }
}
