using FluentValidation;
using AvaBot.Application.Services.Payments;
using AvaBot.DTO;

namespace AvaBot.API.Validators;

/// <summary>Titular do cartao (feature 032, T031). Mensagens fixas, sem {PropertyValue}; CascadeMode.Stop.</summary>
public class CreditCardHolderInfoValidator : AbstractValidator<CreditCardHolderInfo>
{
    public const string NameMessage = "Informe o nome do titular do cartão.";
    public const string EmailMessage = "Informe um email válido para o titular do cartão.";
    public const string PostalCodeMessage = "Informe um CEP válido com 8 dígitos.";
    public const string AddressNumberMessage = "Informe o número do endereço do titular.";
    public const string PhoneMessage = "Informe um telefone válido com DDD.";

    public CreditCardHolderInfoValidator()
    {
        ClassLevelCascadeMode = CascadeMode.Stop;
        RuleLevelCascadeMode = CascadeMode.Stop;

        RuleFor(x => x.Name)
            .Must(v => !string.IsNullOrWhiteSpace(v) && v.Trim().Length <= 100)
            .WithMessage(NameMessage);
        RuleFor(x => x.Email)
            .NotEmpty().WithMessage(EmailMessage)
            .MaximumLength(260).WithMessage(EmailMessage)
            .EmailAddress().WithMessage(EmailMessage);
        RuleFor(x => x.CpfCnpj)
            .Must(CpfCnpj.IsValid)
            .WithMessage(CpfCnpj.InvalidMessage);
        RuleFor(x => x.PostalCode)
            .Must(PaymentCardRules.IsValidPostalCode)
            .WithMessage(PostalCodeMessage);
        RuleFor(x => x.AddressNumber)
            .Must(v => !string.IsNullOrWhiteSpace(v) && v.Trim().Length <= 10)
            .WithMessage(AddressNumberMessage);
        RuleFor(x => x.Phone)
            .Must(PaymentCardRules.IsValidPhone)
            .WithMessage(PhoneMessage);
    }
}
