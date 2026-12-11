using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Settings;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Application.Services.Plans;

/// <summary>
/// Historico de compras dos agentes (feature 031, research R1/R3/R4/R7): grava uma linha por troca de
/// plano ou pacote de tokens e lista por agente ou pela conta. Feature 032: as compras pagas sao criadas pelo
/// checkout (TokenCheckoutService) e o historico mostra a situacao real do pagamento.
/// </summary>
public class AgentPurchaseService
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 50;

    private readonly IAgentPurchaseRepository<AgentPurchase> _purchases;
    private readonly IAgentRepository<Agent> _agents;

    public AgentPurchaseService(IAgentPurchaseRepository<AgentPurchase> purchases, IAgentRepository<Agent> agents)
    {
        _purchases = purchases;
        _agents = agents;
    }

    /// <summary>Upgrade/downgrade pela ordem dos planos (R4); mesmo plano = troca de ciclo.</summary>
    public static PurchaseType Classify(PlanDefinition from, PlanDefinition to, BillingCycle fromCycle, BillingCycle toCycle)
    {
        if (!string.Equals(from.Key, to.Key, StringComparison.Ordinal))
        {
            if (to.Order > from.Order) return PurchaseType.Upgrade;
            if (to.Order < from.Order) return PurchaseType.Downgrade;
        }

        // Mesmo plano (ou ordem igual): so o ciclo muda.
        return PurchaseType.CycleChange;
    }

    /// <summary>Valor da epoca (R3): mensal = MonthlyPrice; anual = AnnualTotalPrice; Gratuito = 0.</summary>
    public static decimal Amount(PlanDefinition plan, BillingCycle cycle)
    {
        if (plan.Key == PlanKeys.Free || plan.MonthlyPrice <= 0)
            return 0m;
        return cycle == BillingCycle.Annual ? plan.AnnualTotalPrice : plan.MonthlyPrice;
    }

    public async Task<AgentPurchase> RecordPlanChangeAsync(Agent agent, PlanDefinition from, PlanDefinition to,
        BillingCycle fromCycle, BillingCycle toCycle, long userId, DateTime now)
    {
        var purchase = new AgentPurchase
        {
            AgentId = agent.AgentId,
            Type = Classify(from, to, fromCycle, toCycle),
            FromPlanKey = from.Key,
            FromPlanName = from.Name,
            ToPlanKey = to.Key,
            ToPlanName = to.Name,
            BillingCycle = toCycle,
            Tokens = null,
            Amount = Amount(to, toCycle),
            Currency = PurchaseEnumNames.DefaultCurrency,
            PaymentStatus = PurchasePaymentStatus.NotCharged,
            UserId = userId,
            CreatedAt = now
        };
        return await _purchases.AddAsync(purchase);
    }

    /// <summary>Pacote de tokens: sem valor nesta fase (Q2 = B).</summary>
    public async Task<AgentPurchase> RecordTokenPackAsync(Agent agent, long tokens, long userId, DateTime now)
    {
        var purchase = new AgentPurchase
        {
            AgentId = agent.AgentId,
            Type = PurchaseType.TokenPack,
            Tokens = tokens,
            Amount = null,
            Currency = PurchaseEnumNames.DefaultCurrency,
            PaymentStatus = PurchasePaymentStatus.NotCharged,
            UserId = userId,
            CreatedAt = now
        };
        return await _purchases.AddAsync(purchase);
    }

    /// <summary>
    /// Feature 035 (research R5): a renovacao paga que aguarda o fim do periodo (apply_at mais proximo), para a pagina
    /// "Plano". Nula sem nenhuma.
    /// </summary>
    public async Task<AgentPurchase?> GetAwaitingApplyAsync(long agentId) =>
        (await _purchases.ListAwaitingApplyByAgentAsync(agentId))?.FirstOrDefault();

    /// <summary>Compras do agente. Qualquer membro; quem nao e membro recebe KeyNotFoundException (404).</summary>
    public async Task<AgentPurchaseListInfo> ListByAgentAsync(long agentId, long userId, int page, int pageSize)
    {
        var agent = await _agents.GetByIdAsync(agentId, userId)
            ?? throw new KeyNotFoundException("Agente nao encontrado");

        (page, pageSize) = Normalize(page, pageSize);
        var (items, total) = await _purchases.ListByAgentAsync(agent.AgentId, page, pageSize);
        return ToList(items, total, page, pageSize, userId);
    }

    /// <summary>
    /// Compras de todos os agentes de que o usuario e membro hoje. Um agentId fora dessa lista devolve uma
    /// lista vazia (nao 404, para nao revelar ids).
    /// </summary>
    public async Task<AgentPurchaseListInfo> ListForUserAsync(long userId, long? agentId, int page, int pageSize)
    {
        (page, pageSize) = Normalize(page, pageSize);

        var agents = await _agents.GetAllByMemberAsync(userId);
        var ids = agents.Select(a => a.AgentId).ToList();
        if (agentId.HasValue)
            ids = ids.Contains(agentId.Value) ? new List<long> { agentId.Value } : new List<long>();

        if (ids.Count == 0)
            return ToList(new List<AgentPurchase>(), 0, page, pageSize, userId);

        var (items, total) = await _purchases.ListByAgentsAsync(ids, page, pageSize);
        return ToList(items, total, page, pageSize, userId);
    }

    /// <summary>page &gt;= 1; pageSize entre 1 e 50, com padrao 20.</summary>
    public static (int Page, int PageSize) Normalize(int page, int pageSize) =>
        (Math.Max(page, 1), pageSize < 1 ? DefaultPageSize : Math.Min(pageSize, MaxPageSize));

    /// <summary>
    /// Item do historico. Feature 032: forma, cartao (bandeira e final), vencimento, data do pagamento; canReopen
    /// para PIX ou boleto pendente; canCancel so para o dono (<paramref name="userId"/>) numa compra pendente.
    /// </summary>
    public static AgentPurchaseInfo ToInfo(AgentPurchase purchase, long? userId = null) => new()
    {
        AgentPurchaseId = purchase.AgentPurchaseId,
        AgentId = purchase.AgentId,
        AgentName = purchase.Agent?.Name ?? string.Empty,
        Type = purchase.Type.ToKey(),
        FromPlan = purchase.FromPlanName,
        ToPlan = purchase.ToPlanName,
        BillingCycle = purchase.BillingCycle?.ToKey(),
        Tokens = purchase.Tokens,
        Amount = purchase.Amount,
        Currency = purchase.Currency,
        ListAmount = purchase.ListAmount,
        ProrationCredit = purchase.ProrationCredit,
        ScheduledApplyAt = purchase.IsAwaitingApply ? purchase.ApplyAt : null,
        PaymentStatus = purchase.PaymentStatus.ToKey(),
        PaymentMethod = purchase.PaymentMethod?.ToKey(),
        Card = string.IsNullOrWhiteSpace(purchase.CardLast4) && string.IsNullOrWhiteSpace(purchase.CardBrand)
            ? null
            : new CardSummaryInfo { Brand = purchase.CardBrand, Last4 = purchase.CardLast4 },
        PaidWithSavedCard = purchase.PaidWithSavedCard,
        DueDate = purchase.DueDate,
        PaidAt = purchase.PaidAt,
        CanReopen = purchase.PaymentStatus == PurchasePaymentStatus.Pending
            && purchase.PaymentMethod is DTO.PaymentMethod.Pix or DTO.PaymentMethod.Boleto
            && !string.IsNullOrWhiteSpace(purchase.GatewayPaymentId),
        CanCancel = purchase.PaymentStatus == PurchasePaymentStatus.Pending
            && purchase.Type != PurchaseType.Renewal
            && userId != null
            && purchase.Agent?.OwnerUserId == userId,
        CreatedBy = purchase.User?.Name,
        CreatedAt = purchase.CreatedAt
    };

    private static AgentPurchaseListInfo ToList(List<AgentPurchase> items, int total, int page, int pageSize, long? userId = null) => new()
    {
        Items = items.Select(p => ToInfo(p, userId)).ToList(),
        Page = page,
        PageSize = pageSize,
        Total = total
    };
}
