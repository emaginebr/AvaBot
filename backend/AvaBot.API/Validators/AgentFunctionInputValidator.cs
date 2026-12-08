using FluentValidation;
using AvaBot.Application.Services.AgentFunctions;

namespace AvaBot.API.Validators;

/// <summary>
/// Implementacao do IAgentFunctionInputValidator com os validators do painel (FluentValidation). Invalido:
/// ArgumentException com as mensagens unidas por "; ", o mesmo texto que o MCP ja devolvia.
/// </summary>
public class AgentFunctionInputValidator : IAgentFunctionInputValidator
{
    private readonly IServiceProvider _services;

    public AgentFunctionInputValidator(IServiceProvider services)
    {
        _services = services;
    }

    public async Task ValidateAsync<T>(T info, CancellationToken cancellationToken = default)
    {
        var validator = _services.GetService<IValidator<T>>();
        if (validator == null) return;

        var validation = await validator.ValidateAsync(info, cancellationToken);
        if (!validation.IsValid)
            throw new ArgumentException(string.Join("; ", validation.Errors.Select(e => e.ErrorMessage)));
    }
}
