using Microsoft.Extensions.DependencyInjection;
using AvaBot.Domain.Models;
using AvaBot.DTO;

namespace AvaBot.Application.Services.AgentFunctions;

/// <summary>
/// Em nome de quem e sobre qual agente a funcao age (research R3). Pelo token, o usuario que age e o
/// dono do agente (sempre membro); no chat do painel, a pessoa logada da sessao. Os services do escopo
/// da requisicao sao resolvidos na execucao, o que mantem o catalogo sem dependencias.
/// </summary>
public sealed record AgentFunctionContext
{
    public required Agent Agent { get; init; }
    public required long ActingUserId { get; init; }
    public required AgentFunctionSource Source { get; init; }
    public required IServiceProvider Services { get; init; }

    public long? TokenId { get; init; }
    public string? TokenName { get; init; }
    /// <summary>Nome da pessoa do chat do painel.</summary>
    public string? UserName { get; init; }
    /// <summary>Sessao do chat do painel (nulo pelo token).</summary>
    public long? ChatSessionId { get; init; }

    public long AgentId => Agent.AgentId;

    public bool IsOwner => Agent.OwnerUserId.HasValue && Agent.OwnerUserId.Value == ActingUserId;

    public T Get<T>() where T : notnull => Services.GetRequiredService<T>();
}
