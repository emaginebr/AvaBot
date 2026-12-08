using System.Text.Json;
using Microsoft.Extensions.Logging;
using AvaBot.Application.Services.Plans;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Application.Services.AgentFunctions;

/// <summary>Resultado de uma funcao do agente, para o adaptador (MCP ou chat do painel) montar a resposta.</summary>
public sealed class AgentFunctionResult
{
    public bool Success { get; init; }
    public object? Data { get; init; }
    public string? ErrorMessage { get; init; }
    /// <summary>plan_feature_unavailable quando o plano nao inclui o recurso; nulo nos demais erros.</summary>
    public string? ErrorCode { get; init; }
    /// <summary>Parcial que acompanha o erro (ex.: rodadas concluidas do testar_agente).</summary>
    public object? ErrorDetails { get; init; }

    public static AgentFunctionResult Ok(object data) => new() { Success = true, Data = data };

    public static AgentFunctionResult Fail(string message, string? code = null, object? details = null) =>
        new() { Success = false, ErrorMessage = message, ErrorCode = code, ErrorDetails = details };
}

/// <summary>
/// Executa uma funcao do catalogo com as regras comuns as duas origens (research R3, R4, R7): funcao
/// disponivel na origem, guarda de credenciais, agente acessivel a quem age, MCP e recurso no plano,
/// acao exclusiva do dono, mapa de erros e registro de uso (sem argumentos nem resultado).
/// </summary>
public class AgentFunctionRunner
{
    public const string NotFoundMessage = "Agente nao encontrado";

    public static string UnavailableMessage(string name) => $"Funcao indisponivel: {name}";

    private readonly AgentService _agentService;
    private readonly IAgentPlanPolicy _planPolicy;
    private readonly IAgentFunctionLogRepository<AgentFunctionLog> _logRepository;
    private readonly ILogger<AgentFunctionRunner> _logger;

    public AgentFunctionRunner(
        AgentService agentService,
        IAgentPlanPolicy planPolicy,
        IAgentFunctionLogRepository<AgentFunctionLog> logRepository,
        ILogger<AgentFunctionRunner> logger)
    {
        _agentService = agentService;
        _planPolicy = planPolicy;
        _logRepository = logRepository;
        _logger = logger;
    }

    public static bool IsAvailable(IAgentFunction function, AgentFunctionSource source) =>
        source == AgentFunctionSource.Token ? function.AvailableToToken : function.AvailableToPanel;

    public async Task<AgentFunctionResult> RunAsync(IAgentFunction function, AgentFunctionContext context, JsonElement args, CancellationToken cancellationToken = default)
    {
        AgentFunctionResult result;

        if (!IsAvailable(function, context.Source))
        {
            result = AgentFunctionResult.Fail(UnavailableMessage(function.Name));
        }
        else if (AgentFunctionSecretGuard.FindForbiddenKey(args) is { } forbidden)
        {
            result = AgentFunctionResult.Fail(AgentFunctionSecretGuard.RefusalMessage(forbidden));
        }
        else
        {
            result = await ExecuteAsync(function, context, args, cancellationToken);
        }

        await WriteLogAsync(function, context, result);
        return result;
    }

    private async Task<AgentFunctionResult> ExecuteAsync(IAgentFunction function, AgentFunctionContext context, JsonElement args, CancellationToken cancellationToken)
    {
        try
        {
            // Agente atual e acessivel a quem age: o dono (token) ou a pessoa do painel, que precisa continuar membro.
            var agent = await _agentService.GetAccessibleByIdAsync(context.AgentId, context.ActingUserId)
                ?? throw new KeyNotFoundException(NotFoundMessage);
            context = context with { Agent = agent };

            _planPolicy.Ensure(agent, PlanFeature.Mcp);
            if (function.RequiredFeature is { } feature && feature != PlanFeature.Mcp)
                _planPolicy.Ensure(agent, feature);

            if (function.OwnerOnly && !context.IsOwner)
                throw new AgentOwnerRequiredException(AgentOwnerRequiredException.OwnerOnlyMessage);

            var data = await function.ExecuteAsync(context, args, cancellationToken);
            return AgentFunctionResult.Ok(data);
        }
        catch (AgentTestFailedException ex)
        {
            return AgentFunctionResult.Fail(ex.Message, details: ex.PartialResult);
        }
        catch (PlanFeatureUnavailableException ex)
        {
            return AgentFunctionResult.Fail(ex.Message, PlanFeatureUnavailableException.ErrorCode);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            if (!AgentFunctionErrors.IsKnown(ex))
                _logger.LogError(ex, "Erro inesperado na funcao do agente {Function} (agentId={AgentId})", function.Name, context.AgentId);

            return AgentFunctionResult.Fail(AgentFunctionErrors.ToMessage(ex, function.Name));
        }
    }

    // FR-015: uma linha por funcao. Falha ao gravar o registro nunca derruba a funcao.
    private async Task WriteLogAsync(IAgentFunction function, AgentFunctionContext context, AgentFunctionResult result)
    {
        try
        {
            var error = result.ErrorMessage;
            if (error != null && error.Length > AgentFunctionLog.ErrorMessageMaxLength)
                error = error[..AgentFunctionLog.ErrorMessageMaxLength];

            var name = function.Name.Length > AgentFunctionLog.FunctionNameMaxLength
                ? function.Name[..AgentFunctionLog.FunctionNameMaxLength]
                : function.Name;

            await _logRepository.InsertAsync(new AgentFunctionLog
            {
                AgentId = context.AgentId,
                FunctionName = name,
                Source = context.Source,
                AgentMcpTokenId = context.Source == AgentFunctionSource.Token ? context.TokenId : null,
                UserId = context.Source == AgentFunctionSource.Panel ? context.ActingUserId : null,
                Success = result.Success,
                ErrorMessage = result.Success ? null : error,
                CreatedAt = DateTime.UtcNow
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Falha ao gravar o registro de uso da funcao {Function} (agentId={AgentId}): {Error}",
                function.Name, context.AgentId, ex.Message);
        }
    }
}
