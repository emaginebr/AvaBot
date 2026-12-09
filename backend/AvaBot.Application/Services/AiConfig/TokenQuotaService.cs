using AvaBot.Application.Services.Plans;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;
using AvaBot.Infra.Repository;
using Microsoft.Extensions.Logging;

namespace AvaBot.Application.Services.AiConfig;

/// <summary>
/// Saldo de tokens dos modelos da AvaBot por lotes com validade (feature 033, research R6/R7):
/// - o saldo e a soma do restante dos lotes validos (nao revogados, ja liberados e nao vencidos);
/// - o consumo sai do lote que expira primeiro (o do plano antes do comprado na mesma data), com FOR UPDATE;
/// - o excedente de uma resposta que comecou com saldo e perdoado: o saldo nunca fica negativo;
/// - a linha do mes (avabot_agent_token_balances) fica so como estatistica: consumo e mensagens bloqueadas.
/// </summary>
public class TokenQuotaService : ITokenQuotaService
{
    /// <summary>Abaixo desta fracao da quota do periodo do plano, o status vira "low".</summary>
    public const double LowBalanceFraction = 0.10;

    private readonly IAgentTokenLotRepository<AgentTokenLot> _lots;
    private readonly IAgentTokenBalanceRepository<AgentTokenBalance> _balances;
    private readonly IAgentRepository<Agent> _agents;
    private readonly IAgentPlanPolicy _planPolicy;
    private readonly IAgentFreezeService _freeze;
    private readonly ILogger<TokenQuotaService> _logger;
    private readonly Func<DateTime> _utcNow;

    public TokenQuotaService(
        IAgentTokenLotRepository<AgentTokenLot> lots,
        IAgentTokenBalanceRepository<AgentTokenBalance> balances,
        IAgentRepository<Agent> agents,
        IAgentPlanPolicy planPolicy,
        IAgentFreezeService freeze,
        ILogger<TokenQuotaService> logger)
        : this(lots, balances, agents, planPolicy, freeze, logger, () => DateTime.UtcNow) { }

    public TokenQuotaService(
        IAgentTokenLotRepository<AgentTokenLot> lots,
        IAgentTokenBalanceRepository<AgentTokenBalance> balances,
        IAgentRepository<Agent> agents,
        IAgentPlanPolicy planPolicy,
        IAgentFreezeService freeze,
        ILogger<TokenQuotaService> logger,
        Func<DateTime> utcNow)
    {
        _lots = lots;
        _balances = balances;
        _agents = agents;
        _planPolicy = planPolicy;
        _freeze = freeze;
        _logger = logger;
        _utcNow = utcNow;
    }

    /// <summary>Dia 1 do mes do calendario de Brasilia (estatistica do mes).</summary>
    public static DateOnly PeriodStartFor(DateTime utcNow)
    {
        var local = utcNow.AddHours(AiUsageRepository.BrasiliaOffsetHours);
        return new DateOnly(local.Year, local.Month, 1);
    }

    public async Task EnsureAvailableAsync(long agentId, CancellationToken cancellationToken = default)
    {
        var now = _utcNow();
        if (await _lots.HasAvailableAsync(agentId, now))
            return;

        var period = PeriodStartFor(now);
        try
        {
            await _balances.EnsurePeriodAsync(agentId, period, 0);
            await _balances.IncrementBlockedAsync(agentId, period);
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Mensagem bloqueada nao contabilizada (agentId={AgentId}): {Error}", agentId, ex.GetType().Name);
        }

        _logger.LogWarning("Agente {AgentId} sem saldo de tokens valido.", agentId);
        throw new TokenQuotaExceededException(agentId);
    }

    public async Task DebitAsync(long agentId, long tokens)
    {
        if (tokens <= 0) return;
        var now = _utcNow();
        try
        {
            var forgiven = await _lots.DebitAsync(agentId, tokens, now);
            if (forgiven > 0)
                _logger.LogWarning("Excedente de {Forgiven} de {Tokens} tokens perdoado: o agente {AgentId} ficou sem lotes validos (FR-020).",
                    forgiven, tokens, agentId);
        }
        catch (Exception ex)
        {
            // O debito nunca derruba a resposta ja entregue; o registro em avabot_ai_usage continua valendo.
            _logger.LogWarning("Debito de {Tokens} tokens nao gravado (agentId={AgentId}): {Error}", tokens, agentId, ex.GetType().Name);
        }

        try
        {
            var period = PeriodStartFor(now);
            await _balances.EnsurePeriodAsync(agentId, period, 0);
            await _balances.AddUsedAsync(agentId, period, tokens);
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Consumo do mes nao somado (agentId={AgentId}): {Error}", agentId, ex.GetType().Name);
        }
    }

    public async Task<TokenQuotaInfo> GetStatusAsync(long agentId, bool appliesToAgent)
    {
        var now = _utcNow();
        var available = await _lots.GetAvailableAsync(agentId, now);
        var balance = await _balances.GetAsync(agentId, PeriodStartFor(now));

        var agent = await _agents.GetByIdAsync(agentId);
        var plan = _planPolicy.Get(agent?.PlanKey);
        var planPeriodTokens = Math.Max(0, plan.MonthlyTokens);
        var frozen = agent != null && (await _freeze.GetAsync(agent)).Frozen;

        return new TokenQuotaInfo
        {
            AppliesToAgent = appliesToAgent,
            AvailableTokens = available.AvailableTokens,
            PlanTokens = available.PlanTokens,
            PurchasedTokens = available.PurchasedTokens,
            NextExpiration = available.NextExpiresAt is { } expiresAt
                ? new TokenNextExpirationInfo { ExpiresAt = expiresAt, Tokens = available.NextExpiresTokens }
                : null,
            NextPlanCredit = available.NextPlanCreditAt is { } startsAt
                ? new TokenNextPlanCreditInfo { StartsAt = startsAt, Tokens = available.NextPlanCreditTokens }
                : null,
            PlanPeriodTokens = planPeriodTokens,
            Frozen = frozen,
            Status = StatusFor(available.AvailableTokens, planPeriodTokens),
            MonthUsedTokens = balance?.UsedTokens ?? 0,
            BlockedMessages = balance?.BlockedMessages ?? 0
        };
    }

    /// <summary>exhausted sem saldo; low abaixo de 10% da quota do periodo do plano; senao ok.</summary>
    public static string StatusFor(long availableTokens, long planPeriodTokens) =>
        availableTokens <= 0
            ? "exhausted"
            : planPeriodTokens > 0 && availableTokens < planPeriodTokens * LowBalanceFraction ? "low" : "ok";
}
