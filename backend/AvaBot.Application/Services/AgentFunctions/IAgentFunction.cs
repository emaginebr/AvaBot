using System.Text.Json;
using AvaBot.DTO;

namespace AvaBot.Application.Services.AgentFunctions;

/// <summary>
/// Uma funcao do agente (feature 029, research R1): a mesma definicao serve ao servidor MCP (token do
/// agente) e ao chat do painel (o proprio agente). Nenhuma funcao recebe o agente: ele vem do contexto.
/// </summary>
public interface IAgentFunction
{
    /// <summary>Nome estavel (o mesmo das ferramentas MCP anteriores, ex.: listar_documentos).</summary>
    string Name { get; }
    string Title { get; }
    string Description { get; }
    /// <summary>JSON Schema (type object) dos parametros, sem agentId.</summary>
    string ParametersJsonSchema { get; }
    bool ReadOnly { get; }
    bool Idempotent { get; }
    /// <summary>Alteracao sem volta (FR-011): no chat do painel exige confirmacao; no MCP vira destructiveHint.</summary>
    bool Irreversible { get; }
    /// <summary>Recurso do plano exigido alem do MCP (Telegram, WhatsApp, Power BI).</summary>
    PlanFeature? RequiredFeature { get; }
    /// <summary>So o dono do agente executa (FR-008).</summary>
    bool OwnerOnly { get; }
    bool AvailableToToken { get; }
    bool AvailableToPanel { get; }

    /// <summary>Resumo da acao mostrado na confirmacao do chat do painel (so funcoes irreversiveis).</summary>
    Task<string> DescribeAsync(AgentFunctionContext context, JsonElement args, CancellationToken cancellationToken);

    /// <summary>Executa a funcao e devolve o DTO de saida (o mesmo das ferramentas MCP anteriores).</summary>
    Task<object> ExecuteAsync(AgentFunctionContext context, JsonElement args, CancellationToken cancellationToken);
}

/// <summary>Definicao de funcao por delegate: cada grupo (Functions/*) declara as suas com inicializadores.</summary>
public sealed class AgentFunction : IAgentFunction
{
    public required string Name { get; init; }
    public required string Title { get; init; }
    public required string Description { get; init; }
    public string ParametersJsonSchema { get; init; } = AgentFunctionSchema.Empty;
    public bool ReadOnly { get; init; }
    public bool Idempotent { get; init; }
    public bool Irreversible { get; init; }
    public PlanFeature? RequiredFeature { get; init; }
    public bool OwnerOnly { get; init; }
    public bool AvailableToToken { get; init; } = true;
    public bool AvailableToPanel { get; init; } = true;

    public required Func<AgentFunctionContext, AgentFunctionArgs, CancellationToken, Task<object>> Handler { get; init; }

    /// <summary>Opcional; sem ele o resumo e o titulo da funcao.</summary>
    public Func<AgentFunctionContext, AgentFunctionArgs, CancellationToken, Task<string>>? Summary { get; init; }

    public Task<object> ExecuteAsync(AgentFunctionContext context, JsonElement args, CancellationToken cancellationToken)
        => Handler(context, new AgentFunctionArgs(args), cancellationToken);

    public async Task<string> DescribeAsync(AgentFunctionContext context, JsonElement args, CancellationToken cancellationToken)
    {
        if (Summary == null) return Title;

        try
        {
            return await Summary(context, new AgentFunctionArgs(args), cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // O resumo e so texto para a pessoa; um id invalido aparece na execucao.
            return Title;
        }
    }

    public override string ToString() => Name;
}
