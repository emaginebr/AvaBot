using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Settings;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Application.Services.Plans;

/// <summary>
/// Lotes de tokens com validade (feature 033, research R5): criacao na confirmacao do pagamento (pacote ou periodo
/// do plano), revogacao no estorno e no upgrade, e a tabela da pagina "Tokens de IA". Criacao e revogacao rodam
/// dentro da transacao do chamador (PaymentApplyService, AgentPlanService, SubscriptionService).
/// </summary>
public interface ITokenLotService
{
    PaymentsSettings Settings { get; }

    /// <summary>Periodo aberto pela confirmacao (PlanPeriod.Compute com o fim da cobertura atual do agente).</summary>
    PlanPeriodResult ComputePeriod(Agent agent, BillingCycle cycle, bool isReplacement, DateTime confirmedAtUtc);

    /// <summary>Lote de um pacote pago: valido por PurchasedTokenValidityHours a partir da confirmacao.</summary>
    Task<AgentTokenLot?> CreatePurchaseLotAsync(AgentPurchase purchase, DateTime confirmedAtUtc);

    /// <summary>Um lote por subperiodo, com a quota do plano; nenhum quando MonthlyTokens = 0. Devolve quantos gravou.</summary>
    Task<int> CreatePlanLotsAsync(Agent agent, AgentPurchase? purchase, PlanDefinition plan, PlanPeriodResult period, DateTime nowUtc);

    /// <summary>Upgrade ou troca para o anual: revoga (Replaced) os lotes do plano ativos ou a liberar.</summary>
    Task<int> ReplacePlanLotsAsync(long agentId, DateTime nowUtc);

    /// <summary>Estorno: do pacote (Refund) ou do pagamento do plano (PlanRefund), so os lotes daquela compra.</summary>
    Task<int> RevokeForRefundAsync(AgentPurchase purchase, DateTime nowUtc);

    /// <summary>Saldo valido (soma do restante dos lotes ativos).</summary>
    Task<long> GetAvailableTokensAsync(long agentId, DateTime nowUtc);

    /// <summary>Tabela de lotes para qualquer membro (404 "Agente nao encontrado" para quem nao e).</summary>
    Task<TokenLotPage> ListAsync(long agentId, long userId, int page, int pageSize);
}

public class TokenLotService : ITokenLotService
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 50;

    private readonly IAgentTokenLotRepository<AgentTokenLot> _lots;
    private readonly IAgentRepository<Agent> _agents;
    private readonly PaymentsSettings _settings;
    private readonly TimeProvider _time;
    private readonly ILogger<TokenLotService> _logger;

    public TokenLotService(
        IAgentTokenLotRepository<AgentTokenLot> lots,
        IAgentRepository<Agent> agents,
        IOptions<PaymentsSettings> settings,
        TimeProvider time,
        ILogger<TokenLotService> logger)
    {
        _lots = lots;
        _agents = agents;
        _settings = settings.Value;
        _time = time;
        _logger = logger;
    }

    public PaymentsSettings Settings => _settings;

    public PlanPeriodResult ComputePeriod(Agent agent, BillingCycle cycle, bool isReplacement, DateTime confirmedAtUtc)
    {
        // Sem plano pago em vigor, nao ha cobertura a respeitar: o periodo comeca na confirmacao.
        DateTime? paidUntil = AgentPlanPolicy.IsPaidPlan(agent.PlanKey) ? agent.PlanRenewsAt : null;
        return PlanPeriod.Compute(confirmedAtUtc, paidUntil, cycle, isReplacement, _settings);
    }

    public async Task<AgentTokenLot?> CreatePurchaseLotAsync(AgentPurchase purchase, DateTime confirmedAtUtc)
    {
        var tokens = purchase.Tokens ?? 0;
        if (tokens <= 0)
            throw new ArgumentException(TokenPackService.InvalidPackMessage);

        var lot = new AgentTokenLot
        {
            AgentId = purchase.AgentId,
            Source = TokenLotSource.Purchase,
            AgentPurchaseId = purchase.AgentPurchaseId == 0 ? null : purchase.AgentPurchaseId,
            TokensGranted = tokens,
            StartsAt = confirmedAtUtc,
            ExpiresAt = confirmedAtUtc.AddHours(Math.Max(1, _settings.PurchasedTokenValidityHours)),
            CreatedAt = confirmedAtUtc
        };
        var inserted = await _lots.AddRangeAsync(new[] { lot });

        _logger.LogInformation("Lote de {Tokens} tokens comprados criado para o agente {AgentId} (compra {PurchaseId}), valido ate {ExpiresAt:o}{Duplicate}.",
            tokens, purchase.AgentId, purchase.AgentPurchaseId, lot.ExpiresAt, inserted == 0 ? " (ja existia)" : string.Empty);
        return lot;
    }

    public async Task<int> CreatePlanLotsAsync(Agent agent, AgentPurchase? purchase, PlanDefinition plan, PlanPeriodResult period, DateTime nowUtc)
    {
        if (plan.MonthlyTokens <= 0)
            return 0;

        var purchaseId = purchase == null || purchase.AgentPurchaseId == 0 ? (long?)null : purchase.AgentPurchaseId;
        var lots = period.SubPeriods.Select(p => new AgentTokenLot
        {
            AgentId = agent.AgentId,
            Source = TokenLotSource.Plan,
            AgentPurchaseId = purchaseId,
            PlanKey = Truncate(plan.Key, 40),
            PlanName = Truncate(plan.Name, 80),
            TokensGranted = plan.MonthlyTokens,
            StartsAt = p.StartUtc,
            ExpiresAt = p.EndUtc,
            CreatedAt = nowUtc
        }).ToList();

        var inserted = await _lots.AddRangeAsync(lots);
        _logger.LogInformation("{Inserted} de {Count} lotes do plano {Plan} criados para o agente {AgentId} (compra {PurchaseId}), de {Start:o} a {End:o}.",
            inserted, lots.Count, plan.Key, agent.AgentId, purchaseId, period.StartUtc, period.EndUtc);
        return inserted;
    }

    public async Task<int> ReplacePlanLotsAsync(long agentId, DateTime nowUtc)
    {
        var revoked = await _lots.RevokePlanLotsAsync(agentId, TokenLotRevokeReason.Replaced, nowUtc);
        if (revoked > 0)
            _logger.LogInformation("{Count} lotes do plano do agente {AgentId} substituidos.", revoked, agentId);
        return revoked;
    }

    public async Task<int> RevokeForRefundAsync(AgentPurchase purchase, DateTime nowUtc)
    {
        var reason = purchase.Type == PurchaseType.TokenPack ? TokenLotRevokeReason.Refund : TokenLotRevokeReason.PlanRefund;
        var revoked = await _lots.RevokeByPurchaseAsync(purchase.AgentPurchaseId, reason, nowUtc);
        _logger.LogWarning("{Count} lotes da compra {PurchaseId} (agente {AgentId}) retirados pelo estorno.", revoked, purchase.AgentPurchaseId, purchase.AgentId);
        return revoked;
    }

    public async Task<long> GetAvailableTokensAsync(long agentId, DateTime nowUtc) =>
        (await _lots.GetAvailableAsync(agentId, nowUtc)).AvailableTokens;

    public async Task<TokenLotPage> ListAsync(long agentId, long userId, int page, int pageSize)
    {
        var agent = await _agents.GetByIdAsync(agentId, userId)
            ?? throw new KeyNotFoundException("Agente nao encontrado");

        page = Math.Max(page, 1);
        pageSize = pageSize < 1 ? DefaultPageSize : Math.Min(pageSize, MaxPageSize);

        var now = _time.GetUtcNow().UtcDateTime;
        var (items, total) = await _lots.ListAsync(agent.AgentId, now, page, pageSize);
        return new TokenLotPage
        {
            Items = items.Select(l => ToInfo(l, now)).ToList(),
            Page = page,
            PageSize = pageSize,
            Total = total
        };
    }

    /// <summary>
    /// Linha da tabela com a situacao derivada (data-model.md). Recebidos = usados + restantes + expirados + retirados.
    /// </summary>
    public static TokenLotInfo ToInfo(AgentTokenLot lot, DateTime nowUtc)
    {
        var status = lot.StatusAt(nowUtc);
        var used = Math.Min(lot.TokensUsed, lot.TokensGranted);
        var unused = lot.TokensGranted - used;
        return new TokenLotInfo
        {
            LotId = lot.LotId,
            Source = lot.Source.ToKey(),
            PlanName = lot.Source == TokenLotSource.Plan ? lot.PlanName : null,
            TokensGranted = lot.TokensGranted,
            TokensUsed = used,
            TokensRemaining = status is TokenLotEnumNames.Active or TokenLotEnumNames.Scheduled ? unused : 0,
            TokensExpired = status == TokenLotEnumNames.Expired ? unused : 0,
            TokensRevoked = status is TokenLotEnumNames.Refunded or TokenLotEnumNames.Replaced ? unused : 0,
            StartsAt = lot.StartsAt,
            ExpiresAt = lot.ExpiresAt,
            Status = status,
            ExpiringSoon = status == TokenLotEnumNames.Active && lot.ExpiresAt - nowUtc <= TimeSpan.FromDays(AgentTokenLot.ExpiringSoonDays),
            AgentPurchaseId = lot.AgentPurchaseId
        };
    }

    private static string? Truncate(string? value, int max) =>
        string.IsNullOrEmpty(value) ? value : value.Length <= max ? value : value[..max];
}
