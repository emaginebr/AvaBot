using FluentValidation;
using AvaBot.Application.Services.Chat;
using AvaBot.DTO;

namespace AvaBot.API.Validators;

/// <summary>Feature 040: teto diario entre 1% e 100% da cota mensal, ou nulo para voltar ao padrao.</summary>
public class ChatProtectionUpdateInfoValidator : AbstractValidator<ChatProtectionUpdateInfo>
{
    public ChatProtectionUpdateInfoValidator()
    {
        RuleFor(x => x.DailyCapPercent)
            .InclusiveBetween(ChatProtectionService.MinCapPercent, ChatProtectionService.MaxCapPercent)
            .When(x => x.DailyCapPercent.HasValue)
            .WithMessage($"O teto diário deve ficar entre {ChatProtectionService.MinCapPercent}% e {ChatProtectionService.MaxCapPercent}%.");
    }
}
