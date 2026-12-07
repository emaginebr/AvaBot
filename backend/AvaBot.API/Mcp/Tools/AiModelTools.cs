using System.ComponentModel;
using FluentValidation;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using AvaBot.Application.Services.AiConfig;
using AvaBot.DTO;

namespace AvaBot.API.Mcp.Tools;

/// <summary>
/// Modelos de IA do agente pelo MCP (feature 027, contracts/api.md). A chave de API nunca passa por
/// aqui: o guarda de segredos recusa o campo e o servico ignora qualquer chave.
/// </summary>
[McpServerToolType]
public sealed class AiModelTools
{
    private readonly AgentAiConfigService _service;
    private readonly IValidator<AgentAiConfigUpdateInfo> _validator;
    private readonly McpAgentAccess _access;
    private readonly ILogger<AiModelTools> _logger;

    public AiModelTools(AgentAiConfigService service, IValidator<AgentAiConfigUpdateInfo> validator, McpAgentAccess access, ILogger<AiModelTools> logger)
    {
        _service = service;
        _validator = validator;
        _access = access;
        _logger = logger;
    }

    [McpServerTool(Name = "obter_modelos_ia", Title = "Obter modelos de IA", ReadOnly = true, Idempotent = true)]
    [Description("Configuracao de IA de um agente: prompt de sistema, modo (avabot = modelos da AvaBot, own = modelos proprios), provedor (openai, qwen, claude), modelo, tipo de URL do Qwen (openai ou anthropic), URL, se ha chave salva (nunca o valor) e o saldo de tokens do mes (a cota so bloqueia no modo avabot).")]
    public Task<CallToolResult> ObterModelosIa(
        RequestContext<CallToolRequestParams> context,
        [Description("Id do agente.")] long agentId)
        => ObterModelosIaAsync(McpCaller.From(context), agentId);

    public Task<CallToolResult> ObterModelosIaAsync(McpCaller caller, long agentId) =>
        McpToolResults.RunAsync(_logger, "obter_modelos_ia", async () =>
        {
            await _access.ResolveAsync(agentId, caller);
            return await _service.GetAsync(agentId, caller.UserId);
        });

    [McpServerTool(Name = "atualizar_modelos_ia", Title = "Atualizar modelos de IA", ReadOnly = false, Idempotent = true)]
    [Description("Atualiza o prompt de sistema e o modelo de IA de um agente. Informe so o que muda. mode: avabot ou own. Com own, informe provider (openai, qwen, claude) e model; no Qwen, apiFormat (openai ou anthropic) e, se quiser, baseUrl https. Nao aceita chave de API: mudar para modelos proprios exige chave ja salva do mesmo provedor; sem ela, o usuario informa a chave no painel, em Modelos de IA.")]
    public Task<CallToolResult> AtualizarModelosIa(
        RequestContext<CallToolRequestParams> context,
        [Description("Id do agente.")] long agentId,
        [Description("Novo prompt de sistema (ate 20.000 caracteres).")] string? systemPrompt = null,
        [Description("avabot (modelos da AvaBot) ou own (modelos proprios).")] string? mode = null,
        [Description("Provedor no modo own: openai, qwen ou claude.")] string? provider = null,
        [Description("Modelo da lista do provedor (veja obter_modelos_ia).")] string? model = null,
        [Description("So Qwen: openai (compativel com OpenAI) ou anthropic (compativel com Claude).")] string? apiFormat = null,
        [Description("So Qwen: URL https propria; vazio usa a padrao.")] string? baseUrl = null)
        => AtualizarModelosIaAsync(McpCaller.From(context), agentId, new AgentAiConfigUpdateInfo
        {
            SystemPrompt = systemPrompt,
            Mode = mode,
            Provider = provider,
            Model = model,
            ApiFormat = apiFormat,
            BaseUrl = baseUrl
        });

    public Task<CallToolResult> AtualizarModelosIaAsync(McpCaller caller, long agentId, AgentAiConfigUpdateInfo info) =>
        McpToolResults.RunAsync(_logger, "atualizar_modelos_ia", async () =>
        {
            await _access.ResolveAsync(agentId, caller);
            info.ApiKey = null;
            info.RemoveApiKey = false;
            await _validator.ValidateAndThrowAsync(info);
            return await _service.UpdateAsync(agentId, info, caller.UserId, allowKey: false);
        });
}
