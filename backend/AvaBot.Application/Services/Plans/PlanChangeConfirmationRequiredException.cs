using AvaBot.DTO;

namespace AvaBot.Application.Services.Plans;

/// <summary>
/// Troca de plano que desliga recursos em uso sem confirmacao (feature 028, FR-009). A API responde 409
/// com os recursos em dados.lostFeatures.
/// </summary>
public class PlanChangeConfirmationRequiredException : InvalidOperationException
{
    public const string ErrorCode = "plan_change_confirmation_required";

    public IReadOnlyList<PlanFeature> LostFeatures { get; }

    public PlanChangeConfirmationRequiredException(IReadOnlyList<PlanFeature> lostFeatures)
        : base(BuildMessage(lostFeatures))
    {
        LostFeatures = lostFeatures;
    }

    /// <summary>"Confirme a troca: {lista} serão desligados." (contracts/api.md).</summary>
    public static string BuildMessage(IReadOnlyList<PlanFeature> lostFeatures)
    {
        var labels = lostFeatures.Select(f => f.Label()).ToList();
        var list = labels.Count <= 1
            ? string.Join(string.Empty, labels)
            : $"{string.Join(", ", labels.Take(labels.Count - 1))} e {labels[^1]}";
        return $"Confirme a troca: {list} serão desligados.";
    }

    public PlanChangeConfirmationInfo ToInfo() => new()
    {
        LostFeatures = LostFeatures.Select(f => f.ToKey()).ToList()
    };
}
