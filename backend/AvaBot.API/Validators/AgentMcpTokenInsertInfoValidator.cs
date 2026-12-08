using FluentValidation;
using AvaBot.Application.Services;
using AvaBot.DTO;

namespace AvaBot.API.Validators;

/// <summary>Nome do token MCP do agente: 1 a 100 caracteres (FR-001, contracts/api.md).</summary>
public class AgentMcpTokenInsertInfoValidator : AbstractValidator<AgentMcpTokenInsertInfo>
{
    public AgentMcpTokenInsertInfoValidator()
    {
        RuleFor(x => x.Name)
            .Must(n => !string.IsNullOrWhiteSpace(n) && n.Trim().Length <= AgentMcpTokenService.MaxNameLength)
            .WithMessage(AgentMcpTokenService.InvalidNameMessage);
    }
}
