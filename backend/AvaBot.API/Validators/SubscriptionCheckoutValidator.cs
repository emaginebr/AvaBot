using FluentValidation;
using Microsoft.Extensions.Options;
using AvaBot.Application.Services.Payments;
using AvaBot.Application.Services.Plans;
using AvaBot.DTO;
using AvaBot.DTO.Settings;

namespace AvaBot.API.Validators;

/// <summary>
/// POST agents/{id}/subscription (feature 032, T046): plano pago e ativo, ciclo e corpo de pagamento valido. Mensagens
/// fixas, sem {PropertyValue}; CascadeMode.Stop.
/// </summary>
public class SubscriptionCheckoutValidator : AbstractValidator<SubscriptionCheckoutInfo>
{
    public SubscriptionCheckoutValidator(IOptions<PlansSettings> plans) : this(plans, TimeProvider.System) { }

    public SubscriptionCheckoutValidator(IOptions<PlansSettings> plans, TimeProvider time)
    {
        ClassLevelCascadeMode = CascadeMode.Stop;
        RuleLevelCascadeMode = CascadeMode.Stop;

        var catalog = plans.Value.OrDefault();

        RuleFor(x => x.PlanKey)
            .Must(key => catalog.Find(key) is { Active: true } plan && plan.Key != PlanKeys.Free && plan.MonthlyPrice > 0)
            .WithMessage(SubscriptionCheckoutService.PaidPlanRequiredMessage);
        RuleFor(x => x.BillingCycle)
            .Must(cycle => PlanEnumNames.ParseBillingCycle(cycle) != null)
            .WithMessage(AgentPlanService.BillingCycleRequiredMessage);
        RuleFor(x => x.Payment)
            .NotNull().WithMessage(TokenPackPurchaseValidator.PaymentRequiredMessage)
            .SetValidator(new PaymentInfoValidator(time)!);
    }
}

/// <summary>PUT agents/{id}/subscription/card (feature 032, T046): cartao e titular validos. Mensagens fixas.</summary>
public class SubscriptionCardUpdateValidator : AbstractValidator<SubscriptionCardUpdateInfo>
{
    public SubscriptionCardUpdateValidator() : this(TimeProvider.System) { }

    public SubscriptionCardUpdateValidator(TimeProvider time)
    {
        ClassLevelCascadeMode = CascadeMode.Stop;
        RuleLevelCascadeMode = CascadeMode.Stop;

        RuleFor(x => x.CreditCard)
            .NotNull().WithMessage(TokenCheckoutService.CardRequiredMessage)
            .SetValidator(new CreditCardInfoValidator(time)!);
        RuleFor(x => x.CreditCardHolder)
            .NotNull().WithMessage(TokenCheckoutService.CardRequiredMessage)
            .SetValidator(new CreditCardHolderInfoValidator()!);
    }
}
