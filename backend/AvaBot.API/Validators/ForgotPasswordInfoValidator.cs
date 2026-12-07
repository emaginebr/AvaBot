using FluentValidation;
using AvaBot.DTO;

namespace AvaBot.API.Validators;

public class ForgotPasswordInfoValidator : AbstractValidator<ForgotPasswordInfo>
{
    public ForgotPasswordInfoValidator()
    {
        RuleFor(x => x.Email)
            .NotEmpty().WithMessage("Informe o email")
            .MaximumLength(260).WithMessage("Email deve ter no máximo 260 caracteres")
            .EmailAddress().WithMessage("Email inválido");
    }
}
