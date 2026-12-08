using FluentValidation;
using AvaBot.Application.Services.Payments;
using AvaBot.DTO;

namespace AvaBot.API.Validators;

/// <summary>
/// Cartao de credito (feature 032, T031). Mensagens fixas, sem {PropertyValue}: o valor nunca volta na resposta.
/// Para na primeira falha (CascadeMode.Stop).
/// </summary>
public class CreditCardInfoValidator : AbstractValidator<CreditCardInfo>
{
    public const string HolderNameMessage = "Informe o nome impresso no cartão.";
    public const string NumberMessage = "Número do cartão inválido.";
    public const string MonthMessage = "Mês de validade inválido.";
    public const string YearMessage = "Ano de validade inválido.";
    public const string ExpiredMessage = "Validade do cartão vencida.";
    public const string CcvMessage = "Código de segurança inválido.";

    public CreditCardInfoValidator() : this(TimeProvider.System) { }

    public CreditCardInfoValidator(TimeProvider time)
    {
        ClassLevelCascadeMode = CascadeMode.Stop;
        RuleLevelCascadeMode = CascadeMode.Stop;

        RuleFor(x => x.HolderName)
            .Must(v => !string.IsNullOrWhiteSpace(v) && v.Trim().Length <= 100)
            .WithMessage(HolderNameMessage);
        RuleFor(x => x.Number)
            .Must(PaymentCardRules.IsValidNumber)
            .WithMessage(NumberMessage);
        RuleFor(x => x.ExpiryMonth)
            .Must(v => PaymentCardRules.ParseMonth(v) != null)
            .WithMessage(MonthMessage);
        RuleFor(x => x.ExpiryYear)
            .Must(v => PaymentCardRules.ParseYear(v) != null)
            .WithMessage(YearMessage);
        RuleFor(x => x)
            .Must(c => PaymentCardRules.IsNotExpired(c.ExpiryMonth, c.ExpiryYear, time.GetUtcNow().UtcDateTime))
            .WithName("expiry")
            .WithMessage(ExpiredMessage);
        RuleFor(x => x.Ccv)
            .Must(PaymentCardRules.IsValidCcv)
            .WithMessage(CcvMessage);
    }
}
