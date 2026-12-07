using FluentValidation;
using Microsoft.Extensions.Options;
using AvaBot.Application.Services.Plans;
using AvaBot.DTO;
using AvaBot.DTO.Settings;

namespace AvaBot.API.Validators;

/// <summary>
/// Cadastro do agente (painel e criar_agente do MCP). Feature 028: plano ativo e ciclo obrigatorios;
/// nos planos sem personalizacao (Gratuito) o nome nao e exigido, porque o agente nasce "Ava".
/// </summary>
public class AgentInsertInfoValidator : AbstractValidator<AgentInsertInfo>
{
    public AgentInsertInfoValidator(IOptions<PlansSettings> plans)
    {
        var catalog = plans.Value.OrDefault();

        RuleFor(x => x.PlanKey)
            .Must(key => catalog.Find(key)?.Active == true)
            .WithMessage(AgentPlanService.PlanRequiredMessage);

        RuleFor(x => x.BillingCycle)
            .Must(cycle => PlanEnumNames.ParseBillingCycle(cycle) != null)
            .WithMessage(AgentPlanService.BillingCycleRequiredMessage);

        When(x => catalog.Find(x.PlanKey)?.CustomBranding != false, () =>
        {
            RuleFor(x => x.Name)
                .NotEmpty().WithMessage("Nome e obrigatorio")
                .MaximumLength(260).WithMessage("Nome deve ter no maximo 260 caracteres");
        });
    }
}
