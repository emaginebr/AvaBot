using FluentValidation;
using AvaBot.Application.Services.Payments;
using AvaBot.DTO;

namespace AvaBot.API.Validators;

/// <summary>PUT me/billing-profile (feature 032): CPF ou CNPJ valido. Mensagem fixa, sem o valor.</summary>
public class BillingProfileValidator : AbstractValidator<BillingProfileUpdateInfo>
{
    public BillingProfileValidator()
    {
        RuleFor(x => x.CpfCnpj)
            .Must(CpfCnpj.IsValid)
            .WithMessage(CpfCnpj.InvalidMessage);
    }
}
