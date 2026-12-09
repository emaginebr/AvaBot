using Microsoft.Extensions.Options;
using AvaBot.DTO.Settings;

namespace AvaBot.Application.Services.Payments;

/// <summary>
/// Validacao da secao Payments na subida (feature 033, research R11): o periodo do plano, o numero de periodos do
/// anual e a validade dos tokens comprados precisam ser maiores que zero.
/// </summary>
public class PaymentsSettingsValidator : IValidateOptions<PaymentsSettings>
{
    public ValidateOptionsResult Validate(string? name, PaymentsSettings options)
    {
        var errors = new List<string>();
        if (options.PlanPeriodDays <= 0)
            errors.Add("Payments:PlanPeriodDays deve ser maior que zero.");
        if (options.AnnualPeriods <= 0)
            errors.Add("Payments:AnnualPeriods deve ser maior que zero.");
        if (options.PurchasedTokenValidityHours <= 0)
            errors.Add("Payments:PurchasedTokenValidityHours deve ser maior que zero.");
        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
