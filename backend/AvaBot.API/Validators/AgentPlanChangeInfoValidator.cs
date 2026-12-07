using FluentValidation;
using Microsoft.Extensions.Options;
using AvaBot.Application.Services.Plans;
using AvaBot.DTO;
using AvaBot.DTO.Settings;

namespace AvaBot.API.Validators;

/// <summary>Troca de plano (feature 028): plano ativo e ciclo obrigatorios.</summary>
public class AgentPlanChangeInfoValidator : AbstractValidator<AgentPlanChangeInfo>
{
    public AgentPlanChangeInfoValidator(IOptions<PlansSettings> plans)
    {
        var catalog = plans.Value.OrDefault();

        RuleFor(x => x.PlanKey)
            .Must(key => catalog.Find(key)?.Active == true)
            .WithMessage(AgentPlanService.PlanRequiredMessage);

        RuleFor(x => x.BillingCycle)
            .Must(cycle => PlanEnumNames.ParseBillingCycle(cycle) != null)
            .WithMessage(AgentPlanService.BillingCycleRequiredMessage);
    }
}
