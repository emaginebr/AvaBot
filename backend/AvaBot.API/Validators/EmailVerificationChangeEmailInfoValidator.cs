using FluentValidation;
using AvaBot.DTO;

namespace AvaBot.API.Validators;

/// <summary>Feature 036: e-mail novo de uma conta pendente.</summary>
public class EmailVerificationChangeEmailInfoValidator : AbstractValidator<EmailVerificationChangeEmailInfo>
{
    public EmailVerificationChangeEmailInfoValidator()
    {
        RuleFor(x => x.Email)
            .NotEmpty().WithMessage("Informe o e-mail")
            .MaximumLength(260).WithMessage("E-mail deve ter no máximo 260 caracteres")
            .EmailAddress().WithMessage("E-mail inválido");
    }
}
