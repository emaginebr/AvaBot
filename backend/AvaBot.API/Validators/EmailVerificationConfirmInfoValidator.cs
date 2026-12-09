using FluentValidation;
using AvaBot.Domain.Models;
using AvaBot.DTO;

namespace AvaBot.API.Validators;

/// <summary>Feature 036: o codigo tem exatamente 6 digitos.</summary>
public class EmailVerificationConfirmInfoValidator : AbstractValidator<EmailVerificationConfirmInfo>
{
    public EmailVerificationConfirmInfoValidator()
    {
        RuleFor(x => x.Code)
            .NotEmpty().WithMessage("Informe o código")
            .Must(EmailVerificationCode.HasExpectedFormat).WithMessage("O código tem 6 dígitos");
    }
}
