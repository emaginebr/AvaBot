using FluentValidation;
using AvaBot.Application.Services.Payments;
using AvaBot.DTO;

namespace AvaBot.API.Validators;

/// <summary>
/// Corpo de pagamento comum (feature 032, contracts/api.md): forma, CPF/CNPJ opcional e, no cartao, cartao e
/// titular. Mensagens fixas, sem {PropertyValue}; CascadeMode.Stop.
/// </summary>
public class PaymentInfoValidator : AbstractValidator<PaymentInfo>
{
    public PaymentInfoValidator() : this(TimeProvider.System) { }

    public PaymentInfoValidator(TimeProvider time)
    {
        ClassLevelCascadeMode = CascadeMode.Stop;
        RuleLevelCascadeMode = CascadeMode.Stop;

        RuleFor(x => x.Method)
            .Must(m => PaymentEnumNames.ParsePaymentMethod(m) != null)
            .WithMessage(TokenCheckoutService.PaymentMethodRequiredMessage);

        // Obrigatorio so se a conta ainda nao tiver um (o servico confere).
        RuleFor(x => x.CpfCnpj)
            .Must(CpfCnpj.IsValid)
            .When(x => !string.IsNullOrWhiteSpace(x.CpfCnpj))
            .WithMessage(CpfCnpj.InvalidMessage);

        When(x => PaymentEnumNames.ParsePaymentMethod(x.Method) == PaymentMethod.CreditCard, () =>
        {
            RuleFor(x => x.CreditCard)
                .NotNull().WithMessage(TokenCheckoutService.CardRequiredMessage)
                .SetValidator(new CreditCardInfoValidator(time)!);
            RuleFor(x => x.CreditCardHolder)
                .NotNull().WithMessage(TokenCheckoutService.CardRequiredMessage)
                .SetValidator(new CreditCardHolderInfoValidator()!);
        });
    }
}
