using AvaBot.Application.Services.AiConfig;
using AvaBot.Application.Services.Email;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Settings;
using AvaBot.Infra.Interfaces.Repository;
using Microsoft.Extensions.Logging;

namespace AvaBot.Application.Services.Plans;

/// <summary>
/// Catalogo, plano do agente, previa e troca de plano (feature 028, research R2/R7). Nao ha cobranca:
/// a troca vale na hora e nao apaga configuracao (FR-007, FR-010).
/// </summary>
public class AgentPlanService
{
    public const string PlanRequiredMessage = "Escolha um plano.";
    public const string BillingCycleRequiredMessage = "Escolha mensal ou anual.";
    public const int HistoryLimit = 50;

    private readonly IAgentRepository<Agent> _agents;
    private readonly IAgentPlanChangeRepository<AgentPlanChange> _planChanges;
    private readonly IAgentTokenBalanceRepository<AgentTokenBalance> _balances;
    private readonly IAgentImageRepository<AgentImage> _images;
    private readonly IAgentPlanPolicy _policy;
    private readonly AgentPurchaseService _purchases;
    private readonly IUserRepository<User> _users;
    private readonly IEmailNotificationService _emails;
    private readonly ILogger<AgentPlanService> _logger;
    private readonly Func<DateTime> _utcNow;
    private readonly IUnitOfWork? _unitOfWork;

    public AgentPlanService(
        IAgentRepository<Agent> agents,
        IAgentPlanChangeRepository<AgentPlanChange> planChanges,
        IAgentTokenBalanceRepository<AgentTokenBalance> balances,
        IAgentImageRepository<AgentImage> images,
        IAgentPlanPolicy policy,
        AgentPurchaseService purchases,
        IUserRepository<User> users,
        IEmailNotificationService emails,
        ILogger<AgentPlanService> logger,
        IUnitOfWork? unitOfWork = null)
        : this(agents, planChanges, balances, images, policy, purchases, users, emails, logger, () => DateTime.UtcNow, unitOfWork) { }

    public AgentPlanService(
        IAgentRepository<Agent> agents,
        IAgentPlanChangeRepository<AgentPlanChange> planChanges,
        IAgentTokenBalanceRepository<AgentTokenBalance> balances,
        IAgentImageRepository<AgentImage> images,
        IAgentPlanPolicy policy,
        AgentPurchaseService purchases,
        IUserRepository<User> users,
        IEmailNotificationService emails,
        ILogger<AgentPlanService> logger,
        Func<DateTime> utcNow,
        IUnitOfWork? unitOfWork = null)
    {
        _agents = agents;
        _planChanges = planChanges;
        _balances = balances;
        _images = images;
        _policy = policy;
        _purchases = purchases;
        _users = users;
        _emails = emails;
        _logger = logger;
        _utcNow = utcNow;
        _unitOfWork = unitOfWork;
    }

    public PlanCatalogInfo GetCatalog() => new()
    {
        Plans = _policy.Catalog.Active.Select(ToPlanInfo).ToList(),
        TokenPacks = _policy.Catalog.TokenPacks.Where(t => t > 0).Distinct().OrderBy(t => t).ToList()
    };

    public static PlanInfo ToPlanInfo(PlanDefinition plan) => new()
    {
        Key = plan.Key,
        Name = plan.Name,
        MonthlyPrice = plan.MonthlyPrice,
        AnnualDiscountPercent = plan.AnnualDiscountPercent,
        AnnualMonthlyPrice = plan.AnnualMonthlyPrice,
        AnnualTotalPrice = plan.AnnualTotalPrice,
        MonthlyTokens = plan.MonthlyTokens,
        CustomBranding = plan.CustomBranding,
        Telegram = plan.Telegram,
        Whatsapp = plan.Whatsapp,
        PowerBI = plan.PowerBI,
        Mcp = plan.Mcp
    };

    /// <summary>Plano do agente para qualquer membro (FR-008: so o dono troca).</summary>
    public async Task<AgentPlanInfo> GetAsync(long agentId, long userId)
    {
        var agent = await LoadAsync(agentId, userId);
        return await ToInfoAsync(agent, userId);
    }

    /// <summary>O que a troca faria, sem trocar. So o dono.</summary>
    public async Task<PlanPreviewInfo> PreviewAsync(long agentId, long userId, string? planKey, string? billingCycle)
    {
        var agent = await LoadOwnedAsync(agentId, userId);
        var target = RequireActivePlan(planKey);
        if (!string.IsNullOrWhiteSpace(billingCycle))
            RequireCycle(billingCycle);

        var current = _policy.Get(agent);
        var lost = await LostFeaturesAsync(agent, current, target);
        var used = await UsedThisMonthAsync(agent.AgentId);

        return new PlanPreviewInfo
        {
            LostFeatures = lost.Select(f => f.ToKey()).ToList(),
            NewMonthlyTokens = target.MonthlyTokens,
            MonthlyRemainingAfter = Math.Max(0, target.MonthlyTokens - used),
            IsDowngrade = target.Order < current.Order
        };
    }

    /// <summary>Troca o plano e/ou o ciclo. So o dono; exige confirmacao quando desliga recursos em uso.</summary>
    public async Task<AgentPlanInfo> ChangeAsync(long agentId, long userId, AgentPlanChangeInfo info)
    {
        var agent = await LoadOwnedAsync(agentId, userId);
        var target = RequireActivePlan(info.PlanKey);
        var cycle = RequireCycle(info.BillingCycle);

        if (agent.PlanKey == target.Key && agent.BillingCycle == cycle)
            return await ToInfoAsync(agent, userId);

        var current = _policy.Get(agent);
        var lost = await LostFeaturesAsync(agent, current, target);
        if (lost.Count > 0 && !info.Confirm)
            throw new PlanChangeConfirmationRequiredException(lost);

        var fromKey = agent.PlanKey;
        var fromCycle = agent.BillingCycle;
        var planChanged = fromKey != target.Key;
        var now = _utcNow();

        // Feature 031 (research R6): agente, historico, cota e compra numa transacao so; uma falha em qualquer
        // passo desfaz a troca inteira, para o historico de compras ficar completo.
        AgentPurchase purchase = null!;
        await InTransactionAsync(async () =>
        {
            // So plano, ciclo e datas: Telegram, WhatsApp, Power BI, nome e imagem ficam guardados (FR-010).
            agent.PlanKey = target.Key;
            agent.BillingCycle = cycle;
            agent.PlanStartedAt = now;
            agent.PlanRenewsAt = Agent.RenewalFor(now, cycle);
            await _agents.UpdateAsync(agent);

            await _planChanges.AddAsync(new AgentPlanChange
            {
                AgentId = agent.AgentId,
                FromPlanKey = fromKey,
                ToPlanKey = target.Key,
                BillingCycle = cycle,
                ChangedByUserId = userId,
                Reason = PlanChangeReason.Changed,
                CreatedAt = now
            });

            // A cota do mes corrente passa a ser a do plano novo; o consumo do mes fica (research R7).
            if (planChanged)
                await _balances.SetQuotaAsync(agent.AgentId, TokenQuotaService.PeriodStartFor(now), Math.Max(0, target.MonthlyTokens));

            purchase = await _purchases.RecordPlanChangeAsync(agent, current, target, fromCycle, cycle, userId, now);
        });

        // O email vai para a fila so depois da confirmacao, e nunca derruba nada.
        await NotifyPlanChangedAsync(agent, purchase, current, target, userId);

        _logger.LogInformation("Plano do agente {AgentId} trocado de {From} para {To} ({Cycle}) pelo usuario {UserId}.",
            agent.AgentId, fromKey, target.Key, cycle.ToKey(), userId);

        return await ToInfoAsync(agent, userId);
    }

    private Task InTransactionAsync(Func<Task> work) =>
        _unitOfWork == null ? work() : _unitOfWork.ExecuteInTransactionAsync(work);

    /// <summary>
    /// Recursos do plano atual que o novo nao tem e que o agente usa (data-model, "Troca"): Telegram com
    /// token, WhatsApp com sessao, Power BI ligado, nome ou imagem proprios e, sempre, o MCP.
    /// </summary>
    public async Task<List<PlanFeature>> LostFeaturesAsync(Agent agent, PlanDefinition current, PlanDefinition target)
    {
        var lost = new List<PlanFeature>();
        foreach (var feature in PlanEnumNames.AllFeatures)
        {
            if (!current.Has(feature) || target.Has(feature))
                continue;

            var inUse = feature switch
            {
                PlanFeature.CustomBranding => !string.Equals(agent.Name, PlanKeys.DefaultAgentName, StringComparison.Ordinal)
                    || !string.IsNullOrEmpty(agent.ImagePreset)
                    || await _images.GetHashAsync(agent.AgentId) != null,
                PlanFeature.Telegram => !string.IsNullOrEmpty(agent.TelegramBotToken),
                PlanFeature.Whatsapp => !string.IsNullOrEmpty(agent.WhatsappToken),
                PlanFeature.PowerBI => agent.PowerBIEnabled,
                PlanFeature.Mcp => true,
                _ => false
            };

            if (inUse)
                lost.Add(feature);
        }

        return lost;
    }

    /// <summary>Recursos do plano de destino que a origem nao tem.</summary>
    public static List<PlanFeature> GainedFeatures(PlanDefinition current, PlanDefinition target) =>
        PlanEnumNames.AllFeatures.Where(f => target.Has(f) && !current.Has(f)).ToList();

    /// <summary>Recursos do plano de origem que o destino nao tem (em uso ou nao).</summary>
    public static List<PlanFeature> RemovedFeatures(PlanDefinition current, PlanDefinition target) =>
        PlanEnumNames.AllFeatures.Where(f => current.Has(f) && !target.Has(f)).ToList();

    // Email so para o dono (Q1 = A). Hoje o dono e quem troca. Nunca lanca.
    private async Task NotifyPlanChangedAsync(Agent agent, AgentPurchase purchase, PlanDefinition current, PlanDefinition target, long actorUserId)
    {
        try
        {
            var ownerId = agent.OwnerUserId ?? actorUserId;
            var owner = agent.Owner?.UserId == ownerId ? agent.Owner : await _users.GetByIdAsync(ownerId);
            if (owner == null)
                return;
            var actor = actorUserId == owner.UserId ? owner : await _users.GetByIdAsync(actorUserId);

            _emails.EnqueuePlanChanged(owner, agent, purchase, current, target,
                GainedFeatures(current, target), RemovedFeatures(current, target), actor?.Name ?? owner.Name);
        }
        catch (Exception ex)
        {
            _logger.LogError("Erro ao preparar o email de troca de plano do agente {AgentId}: {Error}", agent.AgentId, ex.GetType().Name);
        }
    }

    private async Task<long> UsedThisMonthAsync(long agentId)
    {
        var balance = await _balances.GetAsync(agentId, TokenQuotaService.PeriodStartFor(_utcNow()));
        return balance?.UsedTokens ?? 0;
    }

    private PlanDefinition RequireActivePlan(string? planKey)
    {
        var plan = _policy.Catalog.Find(planKey);
        if (plan == null || !plan.Active)
            throw new InvalidOperationException(PlanRequiredMessage);
        return plan;
    }

    private static BillingCycle RequireCycle(string? billingCycle) =>
        PlanEnumNames.ParseBillingCycle(billingCycle)
            ?? throw new InvalidOperationException(BillingCycleRequiredMessage);

    private async Task<Agent> LoadAsync(long agentId, long userId) =>
        await _agents.GetByIdAsync(agentId, userId)
            ?? throw new KeyNotFoundException("Agente nao encontrado");

    private async Task<Agent> LoadOwnedAsync(long agentId, long userId)
    {
        var agent = await LoadAsync(agentId, userId);
        if (agent.OwnerUserId != userId)
            throw new AgentOwnerRequiredException(AgentOwnerRequiredException.OwnerOnlyMessage);
        return agent;
    }

    private async Task<AgentPlanInfo> ToInfoAsync(Agent agent, long userId)
    {
        var plan = _policy.Get(agent);
        var catalogPlan = _policy.Catalog.Find(agent.PlanKey);
        var history = await _planChanges.ListByAgentAsync(agent.AgentId, HistoryLimit);

        return new AgentPlanInfo
        {
            PlanKey = agent.PlanKey,
            PlanName = plan.Name,
            BillingCycle = agent.BillingCycle.ToKey(),
            StartedAt = agent.PlanStartedAt,
            RenewsAt = agent.PlanRenewsAt,
            CanChange = agent.OwnerUserId == userId,
            PlanActive = catalogPlan?.Active == true,
            Plan = catalogPlan != null ? ToPlanInfo(catalogPlan) : null,
            History = history.Select(h => new AgentPlanHistoryInfo
            {
                FromPlanKey = h.FromPlanKey,
                ToPlanKey = h.ToPlanKey,
                BillingCycle = h.BillingCycle.ToKey(),
                Reason = h.Reason.ToKey(),
                ChangedBy = h.ChangedBy?.Name,
                CreatedAt = h.CreatedAt
            }).ToList()
        };
    }
}
