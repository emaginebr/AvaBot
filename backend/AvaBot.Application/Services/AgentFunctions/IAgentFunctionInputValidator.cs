namespace AvaBot.Application.Services.AgentFunctions;

/// <summary>
/// Valida um DTO de entrada com os mesmos validators do painel (FluentValidation, registrados na API).
/// Invalido: ArgumentException com as mensagens unidas por "; ", como o MCP ja respondia.
/// </summary>
public interface IAgentFunctionInputValidator
{
    Task ValidateAsync<T>(T info, CancellationToken cancellationToken = default);
}
