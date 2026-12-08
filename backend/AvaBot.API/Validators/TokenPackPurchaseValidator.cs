using FluentValidation;
using Microsoft.Extensions.Options;
using AvaBot.Application.Services.Plans;
using AvaBot.DTO;
using AvaBot.DTO.Settings;

namespace AvaBot.API.Validators;

/// <summary>POST agents/{id}/token-packs (feature 032): pacote do catalogo e corpo de pagamento valido.</summary>
public class TokenPackPurchaseValidator : AbstractValidator<TokenPackPurchaseInfo>
{
    public const string PaymentRequiredMessage = "Informe os dados do pagamento.";

    public TokenPackPurchaseValidator(IOptions<PlansSettings> plans)
    {
        ClassLevelCascadeMode = CascadeMode.Stop;
        RuleLevelCascadeMode = CascadeMode.Stop;

        var packs = plans.Value.OrDefault().TokenPacks;

        RuleFor(x => x.Tokens)
            .Must(tokens => tokens > 0 && packs.Contains(tokens))
            .WithMessage(TokenPackService.InvalidPackMessage);
        RuleFor(x => x.Payment)
            .NotNull().WithMessage(PaymentRequiredMessage)
            .SetValidator(new PaymentInfoValidator()!);
    }
}
