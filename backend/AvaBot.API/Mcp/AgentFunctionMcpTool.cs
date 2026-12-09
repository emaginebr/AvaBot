using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using AvaBot.Application.Services;
using AvaBot.Application.Services.AgentFunctions;
using AvaBot.Application.Services.Plans;
using AvaBot.DTO;

namespace AvaBot.API.Mcp;

/// <summary>
/// Uma ferramenta MCP por funcao do catalogo (feature 029, research R1). O agente vem do token, nunca dos
/// argumentos; a funcao age com o dono do agente (sempre membro, research R3) e passa pelo AgentFunctionRunner
/// (plano, recurso, registro de uso, erros). A resposta mantem o formato de McpToolResults.
/// </summary>
public sealed class AgentFunctionMcpTool : McpServerTool
{
    private readonly IAgentFunction _function;

    public AgentFunctionMcpTool(IAgentFunction function)
    {
        _function = function;

        using var schema = JsonDocument.Parse(function.ParametersJsonSchema);
        ProtocolTool = new Tool
        {
            Name = function.Name,
            Title = function.Title,
            Description = function.Description,
            InputSchema = schema.RootElement.Clone(),
            Annotations = new ToolAnnotations
            {
                Title = function.Title,
                ReadOnlyHint = function.ReadOnly,
                // So faz sentido para ferramentas que alteram; as irreversiveis sao marcadas como destrutivas.
                DestructiveHint = function.ReadOnly ? null : function.Irreversible,
                IdempotentHint = function.Idempotent,
                OpenWorldHint = false
            }
        };
    }

    public IAgentFunction Function => _function;

    public override Tool ProtocolTool { get; }

    public override IReadOnlyList<object> Metadata { get; } = Array.Empty<object>();

    public override async ValueTask<CallToolResult> InvokeAsync(RequestContext<CallToolRequestParams> request, CancellationToken cancellationToken = default)
    {
        var caller = McpCaller.From(request);
        var services = request.Services
            ?? throw new InvalidOperationException("Servicos indisponiveis na requisicao MCP.");

        var agent = await services.GetRequiredService<AgentService>().GetByIdAsync(caller.AgentId);
        if (agent == null)
            return McpToolResults.Error(AgentFunctionRunner.NotFoundMessage);

        // Feature 033 (research R4): com a conta congelada, nenhuma ferramenta roda pelo token do agente.
        var freeze = services.GetService<IAgentFreezeService>();
        if (freeze != null && await freeze.GetAsync(agent) is { Frozen: true } frozen)
            return McpToolResults.Error(AgentFreezeService.McpMessage(frozen));

        var context = new AgentFunctionContext
        {
            Agent = agent,
            // Research R3: o token age com o dono do agente; sem dono, o runner responde "nao encontrado".
            ActingUserId = agent.OwnerUserId ?? 0,
            Source = AgentFunctionSource.Token,
            TokenId = caller.TokenId,
            TokenName = caller.TokenName,
            Services = services
        };

        var args = ToJson(request.Params?.Arguments);
        var result = await services.GetRequiredService<AgentFunctionRunner>().RunAsync(_function, context, args, cancellationToken);
        return McpToolResults.From(result);
    }

    private static JsonElement ToJson(IDictionary<string, JsonElement>? arguments)
    {
        if (arguments == null || arguments.Count == 0)
            return JsonSerializer.SerializeToElement(new Dictionary<string, JsonElement>());

        return JsonSerializer.SerializeToElement(arguments);
    }
}
