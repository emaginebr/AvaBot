using System.ComponentModel;
using AutoMapper;
using FluentValidation;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using AvaBot.Application.Services;
using AvaBot.Application.Services.AiConfig;
using AvaBot.Application.Services.Plans;
using AvaBot.Domain.Models;
using AvaBot.DTO;

namespace AvaBot.API.Mcp.Tools;

/// <summary>
/// Ferramentas de agentes (contrato mcp-tools.md #2–#6). Nao existe ferramenta de exclusao (FR-008) e
/// nenhuma aceita chave de API ou token (FR-010): o guarda de segredos recusa a chamada antes daqui.
/// </summary>
[McpServerToolType]
public sealed class AgentTools
{
    public const string NotFoundMessage = "Agente nao encontrado";

    public const string InvalidCycleMessage = "Ciclo invalido: use mensal ou anual.";

    private readonly AgentService _agentService;
    private readonly AgentAiConfigService _aiConfigService;
    private readonly IValidator<AgentInsertInfo> _insertValidator;
    private readonly IMapper _mapper;
    private readonly McpAgentAccess _access;
    private readonly IAgentPlanPolicy _planPolicy;
    private readonly ILogger<AgentTools> _logger;

    public AgentTools(
        AgentService agentService,
        AgentAiConfigService aiConfigService,
        IValidator<AgentInsertInfo> insertValidator,
        IMapper mapper,
        McpAgentAccess access,
        IAgentPlanPolicy planPolicy,
        ILogger<AgentTools> logger)
    {
        _agentService = agentService;
        _aiConfigService = aiConfigService;
        _insertValidator = insertValidator;
        _mapper = mapper;
        _access = access;
        _planPolicy = planPolicy;
        _logger = logger;
    }

    private T Effective<T>(T info, Agent agent) where T : AgentMcpSummaryInfo
    {
        _aiConfigService.ApplyEffective(info);
        _planPolicy.Apply(info, agent);
        return info;
    }

    /// <summary>Aviso de contracts/api.md quando o plano escolhido nao inclui o MCP.</summary>
    public static string NoMcpWarning(string planName) =>
        $"Agente criado no plano {planName}, que não inclui o MCP: gerencie pelo painel.";

    /// <summary>"mensal"/"anual" (MCP) ou "monthly"/"annual"; vazio = mensal.</summary>
    public static string? ParseCycle(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        null or "" or "mensal" or "monthly" => BillingCycle.Monthly.ToKey(),
        "anual" or "annual" => BillingCycle.Annual.ToKey(),
        _ => null
    };

    [McpServerTool(Name = "listar_agentes", Title = "Listar agentes", ReadOnly = true, Idempotent = true)]
    [Description("Lista os agentes da conta com id, nome, endereco (slug), modo e modelo de IA (modelos da AvaBot ou proprios), se esta ativo, se ha chave de API configurada (sem o valor), se o Power BI esta ligado, o nome do bot do Telegram, o plano (key e nome) e se o plano inclui o MCP (mcp). So os agentes com mcp = true podem ser operados pelas demais ferramentas. Use obter_agente para ver o prompt e os detalhes.")]
    public Task<CallToolResult> ListarAgentes(RequestContext<CallToolRequestParams> context)
        => ListarAgentesAsync(McpCaller.From(context));

    public Task<CallToolResult> ListarAgentesAsync(McpCaller caller) => McpToolResults.RunAsync(_logger, "listar_agentes", async () =>
    {
        var agents = await _agentService.GetAllAsync(caller.UserId);
        return agents.Select(a => Effective(_mapper.Map<AgentMcpSummaryInfo>(a), a)).ToList();
    });

    [McpServerTool(Name = "obter_agente", Title = "Obter agente", ReadOnly = true, Idempotent = true)]
    [Description("Detalhes de um agente da conta: nome, slug, descricao, prompt de sistema, modo e modelo de IA, situacao, opcoes de coleta, nome do bot do Telegram e indicadores de credenciais (configurada ou nao, nunca o valor). Agente de outra conta ou inexistente responde 'Agente nao encontrado'.")]
    public Task<CallToolResult> ObterAgente(
        RequestContext<CallToolRequestParams> context,
        [Description("Id do agente (veja listar_agentes).")] long agentId)
        => ObterAgenteAsync(McpCaller.From(context), agentId);

    public Task<CallToolResult> ObterAgenteAsync(McpCaller caller, long agentId) => McpToolResults.RunAsync(_logger, "obter_agente", async () =>
    {
        var agent = await _access.ResolveAsync(agentId, caller);
        return Effective(_mapper.Map<AgentMcpInfo>(agent), agent);
    });

    [McpServerTool(Name = "criar_agente", Title = "Criar agente", ReadOnly = false, Idempotent = false)]
    [Description("Cria um agente na conta com plano (obrigatorio: free, basic, pro, business, business_bi ou max), ciclo (mensal ou anual, padrao mensal), nome e, opcionalmente, prompt de sistema (vazio usa o prompt padrao), descricao, opcoes de coleta de dados do visitante e nome do bot do Telegram (so em planos com Telegram). No plano free o agente se chama Ava e o nome enviado e ignorado. Nao ha cobranca: o plano vale na hora. O agente nasce nos modelos da AvaBot; para mudar modelo ou prompt use atualizar_modelos_ia. O slug e gerado a partir do nome. Se o plano nao inclui o MCP, o agente e criado mas nao podera ser operado por estas ferramentas. Nao aceita chave de API nem tokens; esses campos sao recusados e nada e gravado. Devolve o agente criado.")]
    public Task<CallToolResult> CriarAgente(
        RequestContext<CallToolRequestParams> context,
        [Description("Plano do agente: free, basic, pro, business, business_bi ou max (veja os planos no painel).")] string plano,
        [Description("Nome do agente (obrigatorio, ate 260 caracteres; ignorado no plano free).")] string name,
        [Description("Prompt de sistema (opcional; vazio usa o prompt padrao da AvaBot).")] string? systemPrompt = null,
        [Description("Descricao curta exibida no painel e no chat.")] string? description = null,
        [Description("Pedir o nome do visitante antes da conversa (padrao false).")] bool? collectName = null,
        [Description("Pedir o e-mail do visitante antes da conversa (padrao false).")] bool? collectEmail = null,
        [Description("Pedir o telefone do visitante antes da conversa (padrao false).")] bool? collectPhone = null,
        [Description("Nome de exibicao do bot do Telegram (nao e o token).")] string? telegramBotName = null,
        [Description("Ciclo de cobranca: mensal ou anual (padrao mensal).")] string? ciclo = null)
        => CriarAgenteAsync(McpCaller.From(context), new AgentMcpCreateInfo
        {
            Plano = plano,
            Ciclo = ciclo,
            Name = name,
            SystemPrompt = systemPrompt,
            Description = description,
            CollectName = collectName,
            CollectEmail = collectEmail,
            CollectPhone = collectPhone,
            TelegramBotName = telegramBotName
        });

    public Task<CallToolResult> CriarAgenteAsync(McpCaller caller, AgentMcpCreateInfo info) => McpToolResults.RunAsync(_logger, "criar_agente", async () =>
    {
        // Monta o DTO do painel sem nenhum campo de segredo (openAIApiKey, telegramBotToken ficam nulos).
        var cycle = ParseCycle(info.Ciclo) ?? throw new ArgumentException(InvalidCycleMessage);
        var insert = new AgentInsertInfo
        {
            Name = info.Name?.Trim() ?? string.Empty,
            Description = info.Description,
            CollectName = info.CollectName ?? false,
            CollectEmail = info.CollectEmail ?? false,
            CollectPhone = info.CollectPhone ?? false,
            TelegramBotName = info.TelegramBotName,
            PlanKey = info.Plano?.Trim().ToLowerInvariant(),
            BillingCycle = cycle
        };

        var validation = await _insertValidator.ValidateAsync(insert);
        if (!validation.IsValid)
            throw new ValidationException(validation.Errors);

        var agent = await _agentService.CreateAsync(insert, caller.UserId, info.SystemPrompt);
        var result = Effective(_mapper.Map<AgentMcpInfo>(agent), agent);
        if (!result.Mcp)
            result.Aviso = NoMcpWarning(result.Plano.Nome);
        return result;
    });

    [McpServerTool(Name = "atualizar_agente", Title = "Atualizar agente", ReadOnly = false, Idempotent = true)]
    [Description("Atualizacao parcial de um agente da conta: informe so os campos que mudam (nome, descricao, opcoes de coleta, nome do bot do Telegram); os demais sao mantidos. Prompt de sistema e modelo ficam em atualizar_modelos_ia. Renomear regenera o slug. Nao aceita chave de API nem tokens; esses campos sao recusados e nada e gravado. Credenciais, situacao (ativo/inativo) e Power BI nao sao alterados por esta ferramenta.")]
    public Task<CallToolResult> AtualizarAgente(
        RequestContext<CallToolRequestParams> context,
        [Description("Id do agente.")] long agentId,
        [Description("Novo nome (ate 260 caracteres).")] string? name = null,
        [Description("Nova descricao.")] string? description = null,
        [Description("Pedir o nome do visitante.")] bool? collectName = null,
        [Description("Pedir o e-mail do visitante.")] bool? collectEmail = null,
        [Description("Pedir o telefone do visitante.")] bool? collectPhone = null,
        [Description("Nome de exibicao do bot do Telegram (nao e o token).")] string? telegramBotName = null)
        => AtualizarAgenteAsync(McpCaller.From(context), agentId, new AgentProfileUpdateInfo
        {
            Name = name,
            Description = description,
            CollectName = collectName,
            CollectEmail = collectEmail,
            CollectPhone = collectPhone,
            TelegramBotName = telegramBotName
        });

    public Task<CallToolResult> AtualizarAgenteAsync(McpCaller caller, long agentId, AgentProfileUpdateInfo info) => McpToolResults.RunAsync(_logger, "atualizar_agente", async () =>
    {
        await _access.ResolveAsync(agentId, caller);
        var agent = await _agentService.UpdateProfileAsync(agentId, info, caller.UserId);
        return Effective(_mapper.Map<AgentMcpInfo>(agent), agent);
    });

    [McpServerTool(Name = "definir_agente_ativo", Title = "Suspender ou reativar agente", ReadOnly = false, Idempotent = true)]
    [Description("Suspende (active = false) ou reativa (active = true) um agente. So o dono do agente pode; para os demais membros a ferramenta devolve erro. Um agente suspenso deixa de atender no site, no widget, no Telegram e no WhatsApp, mas mantem documentos, conversas, configuracoes e membros. Agentes nao sao excluidos.")]
    public Task<CallToolResult> DefinirAgenteAtivo(
        RequestContext<CallToolRequestParams> context,
        [Description("Id do agente.")] long agentId,
        [Description("true para reativar, false para suspender.")] bool active)
        => DefinirAgenteAtivoAsync(McpCaller.From(context), agentId, active);

    public Task<CallToolResult> DefinirAgenteAtivoAsync(McpCaller caller, long agentId, bool active) => McpToolResults.RunAsync(_logger, "definir_agente_ativo", async () =>
    {
        await _access.ResolveAsync(agentId, caller);
        var agent = await _agentService.SetActiveAsync(agentId, active, caller.UserId);
        return Effective(_mapper.Map<AgentMcpInfo>(agent), agent);
    });
}
