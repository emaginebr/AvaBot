using AvaBot.DTO;
using AvaBot.DTO.Settings;

namespace AvaBot.Application.Services.Plans;

/// <summary>
/// Recurso fora do plano do agente (feature 028, research R3). A API responde 403 com o codigo
/// plan_feature_unavailable; o MCP devolve a mesma mensagem. Nao herda de InvalidOperationException
/// para nao virar 400 nos controllers que ja tratam essa excecao.
/// </summary>
public class PlanFeatureUnavailableException : Exception
{
    public const string ErrorCode = "plan_feature_unavailable";
    public const string FreeBrandingMessage = "O plano Gratuito não permite alterar o nome nem a imagem do agente.";

    public PlanFeature Feature { get; }
    public string CurrentPlanKey { get; }
    public string CurrentPlanName { get; }
    public string? RequiredPlanKey { get; }
    public string? RequiredPlanName { get; }

    public PlanFeatureUnavailableException(PlanFeature feature, PlanDefinition currentPlan, PlanDefinition? requiredPlan)
        : base(BuildMessage(feature, currentPlan, requiredPlan))
    {
        Feature = feature;
        CurrentPlanKey = currentPlan.Key;
        CurrentPlanName = currentPlan.Name;
        RequiredPlanKey = requiredPlan?.Key;
        RequiredPlanName = requiredPlan?.Name;
    }

    /// <summary>Mensagem unica de contracts/api.md, com a excecao do Gratuito para nome e imagem.</summary>
    public static string BuildMessage(PlanFeature feature, PlanDefinition currentPlan, PlanDefinition? requiredPlan)
    {
        if (feature == PlanFeature.CustomBranding && currentPlan.Key == PlanKeys.Free)
            return FreeBrandingMessage;

        var message = $"O plano {currentPlan.Name} não inclui {feature.Label()}.";
        return requiredPlan == null ? message : $"{message} Disponível a partir do plano {requiredPlan.Name}.";
    }

    public PlanFeatureUnavailableInfo ToInfo() => new()
    {
        Feature = Feature.ToKey(),
        CurrentPlan = CurrentPlanKey,
        RequiredPlan = RequiredPlanKey
    };
}
