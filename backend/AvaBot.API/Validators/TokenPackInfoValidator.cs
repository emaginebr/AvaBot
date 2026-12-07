using FluentValidation;
using Microsoft.Extensions.Options;
using AvaBot.Application.Services.Plans;
using AvaBot.DTO;
using AvaBot.DTO.Settings;

namespace AvaBot.API.Validators;

/// <summary>Pacote de tokens avulsos (feature 028): so os valores de Plans:TokenPacks.</summary>
public class TokenPackInfoValidator : AbstractValidator<TokenPackInsertInfo>
{
    public TokenPackInfoValidator(IOptions<PlansSettings> plans)
    {
        var packs = plans.Value.OrDefault().TokenPacks;

        RuleFor(x => x.Tokens)
            .Must(tokens => tokens > 0 && packs.Contains(tokens))
            .WithMessage(TokenPackService.InvalidPackMessage);
    }
}
