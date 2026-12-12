using System.Text.RegularExpressions;
using FluentValidation;
using Microsoft.Extensions.Options;
using AvaBot.Application.Services;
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
    // Feature 039: mensagens da aparencia do widget (data-model.md).
    public const string InvalidColorMessage = "Cor inválida. Use o formato #RRGGBB.";
    public const string InvalidAvatarStyleMessage = "Estilo do avatar inválido.";
    public const string GreetingTooLongMessage = "A mensagem do balão deve ter até 120 caracteres.";

    private static readonly Regex ColorPattern = new("^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled);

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

        // Feature 039: aparencia do widget. Nulo = manter; cor/mensagem vazias = voltar ao padrao.
        RuleFor(x => x.WidgetColor)
            .Must(color => string.IsNullOrWhiteSpace(color) || ColorPattern.IsMatch(color.Trim()))
            .WithMessage(InvalidColorMessage);

        RuleFor(x => x.WidgetAvatarStyle)
            .Must(style => style == null || style is >= 1 and <= 3)
            .WithMessage(InvalidAvatarStyleMessage);

        RuleFor(x => x.WidgetGreeting)
            .Must(greeting => greeting == null || greeting.Trim().Length <= AgentWidgetAppearance.MaxGreetingLength)
            .WithMessage(GreetingTooLongMessage);
    }
}
