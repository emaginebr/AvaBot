using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Settings;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;
using AvaBot.Infra.Repository;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AvaBot.Application.Services.AiConfig;

/// <summary>
/// Cota mensal de tokens dos modelos da AvaBot (feature 027, research R5). O mes e o do horario de
/// Brasilia; a linha do mes nasce na primeira consulta com a cota configurada, entao a virada do mes
/// renova o saldo sem job.
/// </summary>
public class TokenQuotaService : ITokenQuotaService
{
    /// <summary>Abaixo desta fracao do saldo, o status vira "low".</summary>
    public const double LowBalanceFraction = 0.10;

    private readonly IAgentTokenBalanceRepository<AgentTokenBalance> _repository;
    private readonly AvaBotModelsSettings _settings;
    private readonly ILogger<TokenQuotaService> _logger;
    private readonly Func<DateTime> _utcNow;

    public TokenQuotaService(
        IAgentTokenBalanceRepository<AgentTokenBalance> repository,
        IOptions<AvaBotModelsSettings> settings,
        ILogger<TokenQuotaService> logger)
        : this(repository, settings, logger, () => DateTime.UtcNow) { }

    public TokenQuotaService(
        IAgentTokenBalanceRepository<AgentTokenBalance> repository,
        IOptions<AvaBotModelsSettings> settings,
        ILogger<TokenQuotaService> logger,
        Func<DateTime> utcNow)
    {
        _repository = repository;
        _settings = settings.Value;
        _logger = logger;
        _utcNow = utcNow;
    }

    public static DateOnly PeriodStartFor(DateTime utcNow)
    {
        var local = utcNow.AddHours(AiUsageRepository.BrasiliaOffsetHours);
        return new DateOnly(local.Year, local.Month, 1);
    }

    private long Quota => _settings.MonthlyTokenQuota > 0 ? _settings.MonthlyTokenQuota : AvaBotModelsSettings.DEFAULT_MONTHLY_TOKEN_QUOTA;

    private async Task<AgentTokenBalance> LoadAsync(long agentId, DateOnly period)
    {
        await _repository.EnsurePeriodAsync(agentId, period, Quota);
        return await _repository.GetAsync(agentId, period)
            ?? new AgentTokenBalance { AgentId = agentId, PeriodStart = period, QuotaTokens = Quota };
    }

    public async Task EnsureAvailableAsync(long agentId, CancellationToken cancellationToken = default)
    {
        var period = PeriodStartFor(_utcNow());
        var balance = await LoadAsync(agentId, period);
        if (balance.UsedTokens < balance.QuotaTokens)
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
            await _repository.EnsurePeriodAsync(agentId, period, Quota);
            await _repository.AddUsedAsync(agentId, period, tokens);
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
        var balance = await LoadAsync(agentId, period);
        var remaining = balance.QuotaTokens - balance.UsedTokens;

        return new TokenQuotaInfo
        {
            AppliesToAgent = appliesToAgent,
            PeriodStart = period.ToString("yyyy-MM-dd"),
            RenewsAt = period.AddMonths(1).ToString("yyyy-MM-dd"),
            QuotaTokens = balance.QuotaTokens,
            UsedTokens = balance.UsedTokens,
            RemainingTokens = Math.Max(0, remaining),
            BlockedMessages = balance.BlockedMessages,
            Status = remaining <= 0
                ? "exhausted"
                : remaining < balance.QuotaTokens * LowBalanceFraction ? "low" : "ok"
        };
    }
}
