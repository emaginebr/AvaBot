using FluentValidation;
using AvaBot.DTO;

namespace AvaBot.API.Validators;

public class ResetPasswordInfoValidator : AbstractValidator<ResetPasswordInfo>
{
    public ResetPasswordInfoValidator()
    {
        // O formato do token e conferido no servico, com a mesma mensagem de link invalido.
        RuleFor(x => x.Token)
            .NotEmpty().WithMessage("Link inválido ou expirado. Peça um novo.");

        RuleFor(x => x.NewPassword)
            .NotEmpty().WithMessage("Nova senha deve ter ao menos 8 caracteres")
            .MinimumLength(8).WithMessage("Nova senha deve ter ao menos 8 caracteres")
            .MaximumLength(128).WithMessage("Nova senha deve ter no máximo 128 caracteres");
    }
}
