using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Settings;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AvaBot.Application.Services.Plans;

/// <summary>Regras do plano num lugar so (feature 028, research R3).</summary>
public interface IAgentPlanPolicy
{
    PlansSettings Catalog { get; }

    /// <summary>Plano efetivo do agente; chave desconhecida vale como Gratuito.</summary>
    PlanDefinition Get(Agent agent);

    /// <summary>Plano pela chave; chave desconhecida vale como Gratuito.</summary>
    PlanDefinition Get(string? planKey);

    bool Has(Agent agent, PlanFeature feature);

    /// <summary>Lanca PlanFeatureUnavailableException quando o plano nao inclui o recurso.</summary>
    void Ensure(Agent agent, PlanFeature feature);

    /// <summary>"Ava" sem customBranding; senao, o nome escolhido (research R5).</summary>
    string EffectiveName(Agent agent);

    PlanFeaturesInfo Features(Agent agent);

    /// <summary>Preenche plano, ciclo, nome exibido e recursos do AgentInfo (imageUrl fica com o AgentImageService).</summary>
    void Apply(AgentInfo info, Agent agent);

    /// <summary>Preenche plano e MCP do resumo do agente no MCP.</summary>
    void Apply(AgentMcpSummaryInfo info, Agent agent);

    /// <summary>
    /// Feature 033 (research R4): conta congelada = plano pago, periodo vencido (PlanRenewsAt &lt;= agora) e assinatura
    /// nao cancelada (Active, Overdue ou sem assinatura). <paramref name="subscription"/> e a assinatura atual do
    /// agente: a ativa ou em atraso ou, sem ela, a cancelada que ainda espera o fim do periodo.
    /// </summary>
    bool IsFrozen(Agent agent, AgentSubscription? subscription, DateTime nowUtc);
}

public class AgentPlanPolicy : IAgentPlanPolicy
{
    private readonly PlansSettings _catalog;
    private readonly ILogger<AgentPlanPolicy> _logger;

    public AgentPlanPolicy(IOptions<PlansSettings> settings, ILogger<AgentPlanPolicy> logger)
    {
        _catalog = settings.Value.OrDefault();
        _logger = logger;
    }

    public PlansSettings Catalog => _catalog;

    public PlanDefinition Get(Agent agent)
    {
        var plan = _catalog.Find(agent.PlanKey);
        if (plan != null) return plan;

        // Configuracao quebrada: nunca liberar mais do que o devido (research R1).
        _logger.LogError("Plano desconhecido '{PlanKey}' no agente {AgentId}; aplicando as regras do Gratuito.", agent.PlanKey, agent.AgentId);
        return Free(_catalog);
    }

    public PlanDefinition Get(string? planKey)
    {
        var plan = _catalog.Find(planKey);
        if (plan != null) return plan;

        _logger.LogError("Plano desconhecido '{PlanKey}'; aplicando as regras do Gratuito.", planKey);
        return Free(_catalog);
    }

    public bool Has(Agent agent, PlanFeature feature) => Get(agent).Has(feature);

    public void Ensure(Agent agent, PlanFeature feature)
    {
        var plan = Get(agent);
        if (plan.Has(feature)) return;
        throw new PlanFeatureUnavailableException(feature, plan, _catalog.MinimumPlanFor(feature));
    }

    public string EffectiveName(Agent agent) =>
        Has(agent, PlanFeature.CustomBranding) ? agent.Name : PlanKeys.DefaultAgentName;

    public PlanFeaturesInfo Features(Agent agent) => ToFeatures(Get(agent));

    public void Apply(AgentInfo info, Agent agent)
    {
        var plan = Get(agent);
        info.PlanKey = agent.PlanKey;
        info.PlanName = plan.Name;
        info.BillingCycle = agent.BillingCycle.ToKey();
        info.DisplayName = plan.CustomBranding ? agent.Name : PlanKeys.DefaultAgentName;
        info.Features = ToFeatures(plan);
    }

    public void Apply(AgentMcpSummaryInfo info, Agent agent)
    {
        var plan = Get(agent);
        info.Plano = new AgentMcpPlanInfo { Key = agent.PlanKey, Nome = plan.Name };
        info.Mcp = plan.Mcp;
    }

    public bool IsFrozen(Agent agent, AgentSubscription? subscription, DateTime nowUtc) =>
        IsPaidPlan(agent.PlanKey)
        && agent.PlanRenewsAt <= nowUtc
        && subscription?.Status != AgentSubscriptionStatus.Canceled;

    /// <summary>Plano pago: qualquer chave diferente do Gratuito.</summary>
    public static bool IsPaidPlan(string? planKey) =>
        !string.IsNullOrWhiteSpace(planKey) && !string.Equals(planKey.Trim(), PlanKeys.Free, StringComparison.Ordinal);

    public static PlanFeaturesInfo ToFeatures(PlanDefinition plan) => new()
    {
        CustomBranding = plan.CustomBranding,
        Telegram = plan.Telegram,
        Whatsapp = plan.Whatsapp,
        PowerBI = plan.PowerBI,
        Mcp = plan.Mcp
    };

    private static PlanDefinition Free(PlansSettings catalog) =>
        catalog.Find(PlanKeys.Free) ?? new PlanDefinition { Key = PlanKeys.Free, Name = "Gratuito", Active = true };

    /// <summary>
    /// Checagem sem DI, lendo o catalogo da configuracao (usada onde o servico so tem IConfiguration,
    /// como o PowerBIToolProvider). Mesma regra: chave desconhecida vale como Gratuito.
    /// </summary>
    public static bool Allows(IConfiguration configuration, Agent agent, PlanFeature feature)
    {
        var catalog = (configuration.GetSection(PlansSettings.SectionName).Get<PlansSettings>() ?? new PlansSettings()).OrDefault();
        var plan = catalog.Find(agent.PlanKey) ?? Free(catalog);
        return plan.Has(feature);
    }
}
