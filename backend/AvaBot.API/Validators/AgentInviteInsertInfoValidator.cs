using FluentValidation;
using AvaBot.DTO;

namespace AvaBot.API.Validators;

public class AgentInviteInsertInfoValidator : AbstractValidator<AgentInviteInsertInfo>
{
    public AgentInviteInsertInfoValidator()
    {
        RuleFor(x => (x.Email ?? string.Empty).Trim())
            .NotEmpty().WithMessage("Informe o email da pessoa convidada")
            .EmailAddress().WithMessage("Informe um email válido")
            .MaximumLength(260).WithMessage("O email deve ter no máximo 260 caracteres")
            .OverridePropertyName("email");
    }
}
