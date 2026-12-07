using AvaBot.DTO;
using AvaBot.DTO.Settings;
using Microsoft.Extensions.Options;

namespace AvaBot.Application.Services.Plans;

/// <summary>Validacao do catalogo na subida da API (feature 028, research R1): sem ele a API nao sobe.</summary>
public class PlansSettingsValidator : IValidateOptions<PlansSettings>
{
    public ValidateOptionsResult Validate(string? name, PlansSettings options)
    {
        var errors = new List<string>();

        if (options.Items.Count == 0)
            errors.Add("Plans:Items esta vazio.");

        if (options.Items.Any(p => string.IsNullOrWhiteSpace(p.Key)))
            errors.Add("Todo plano precisa de Key.");

        var duplicated = options.Items
            .Where(p => !string.IsNullOrWhiteSpace(p.Key))
            .GroupBy(p => p.Key.Trim(), StringComparer.Ordinal)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToList();
        if (duplicated.Count > 0)
            errors.Add($"Chaves de plano repetidas: {string.Join(", ", duplicated)}.");

        var unknown = options.Items
            .Where(p => !string.IsNullOrWhiteSpace(p.Key) && !PlanKeys.All.Contains(p.Key.Trim()))
            .Select(p => p.Key)
            .ToList();
        if (unknown.Count > 0)
            errors.Add($"Chaves de plano desconhecidas: {string.Join(", ", unknown)}.");

        foreach (var required in new[] { PlanKeys.Free, PlanKeys.Max })
        {
            var plan = options.Find(required);
            if (plan == null || !plan.Active)
                errors.Add($"O plano '{required}' precisa existir e estar ativo.");
        }

        foreach (var plan in options.Items)
        {
            if (string.IsNullOrWhiteSpace(plan.Name))
                errors.Add($"Plano '{plan.Key}': Name e obrigatorio.");
            if (plan.MonthlyPrice < 0)
                errors.Add($"Plano '{plan.Key}': MonthlyPrice nao pode ser negativo.");
            if (plan.MonthlyTokens < 0)
                errors.Add($"Plano '{plan.Key}': MonthlyTokens nao pode ser negativo.");
            if (plan.AnnualDiscountPercent < 0 || plan.AnnualDiscountPercent > 100)
                errors.Add($"Plano '{plan.Key}': AnnualDiscountPercent deve ficar entre 0 e 100.");
        }

        if (options.TokenPacks.Count == 0)
            errors.Add("Plans:TokenPacks esta vazio.");
        else if (options.TokenPacks.Any(t => t <= 0))
            errors.Add("Plans:TokenPacks so aceita valores positivos.");

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
