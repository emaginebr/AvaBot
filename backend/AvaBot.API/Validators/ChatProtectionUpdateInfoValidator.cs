using FluentValidation;
using AvaBot.Application.Services.Chat;
using AvaBot.DTO;

namespace AvaBot.API.Validators;

/// <summary>Feature 040/041: teto diario (1% a 100%) e limites do atendimento dentro da faixa; nulo = padrao.</summary>
public class ChatProtectionUpdateInfoValidator : AbstractValidator<ChatProtectionUpdateInfo>
{
    public ChatProtectionUpdateInfoValidator()
    {
        RuleFor(x => x.DailyCapPercent)
            .InclusiveBetween(ChatProtectionService.MinCapPercent, ChatProtectionService.MaxCapPercent)
            .When(x => x.DailyCapPercent.HasValue)
            .WithMessage($"O teto diário deve ficar entre {ChatProtectionService.MinCapPercent}% e {ChatProtectionService.MaxCapPercent}%.");

        Limit(x => x.QuestionsPerMinute, AgentChatLimits.QuestionsPerMinute);
        Limit(x => x.QuestionsPerSession, AgentChatLimits.QuestionsPerSession);
        Limit(x => x.SessionsPerHourPerOrigin, AgentChatLimits.SessionsPerHourPerOrigin);
        Limit(x => x.ConnectionsPerOrigin, AgentChatLimits.ConnectionsPerOrigin);
        Limit(x => x.MessagesPerMinutePerContact, AgentChatLimits.MessagesPerMinutePerContact);
    }

    private void Limit(System.Linq.Expressions.Expression<Func<ChatProtectionUpdateInfo, int?>> field, string key)
    {
        var definition = AgentChatLimits.Find(key);
        RuleFor(field)
            .InclusiveBetween(definition.Min, definition.Max)
            .When(x => field.Compile()(x).HasValue)
            .WithMessage(AgentChatLimits.RangeMessage(definition));
    }
}
