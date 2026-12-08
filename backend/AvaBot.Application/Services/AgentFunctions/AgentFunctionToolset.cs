using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using AvaBot.Application.Services.Plans;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.AppServices;

namespace AvaBot.Application.Services.AgentFunctions;

/// <summary>Andamento de uma funcao no chat do painel, para o WebSocket mostrar o que o agente esta fazendo.</summary>
public sealed record AgentFunctionEvent(string Name, string Status)
{
    public const string Running = "running";
    public const string Done = "done";
    public const string Error = "error";
}

/// <summary>Toolset do agente para uma mensagem, ou a linha do prompt quando o plano nao inclui o MCP.</summary>
public sealed record AgentFunctionToolsetResult(AgentFunctionToolset? Toolset, string? PromptNotice)
{
    public static readonly AgentFunctionToolsetResult None = new(null, null);
}

/// <summary>
/// As funcoes do agente no chat do painel (feature 029, FR-009): definicoes para o laco de ferramentas do
/// ChatService e execucao pelo runner com a origem Panel e a pessoa da sessao. Irreversiveis passam pela
/// confirmacao imposta no servidor (research R6).
/// </summary>
public sealed class AgentFunctionToolset
{
    public const int DefaultMaxCallsPerMessage = 8;

    public const string PromptAddendum =
        "GESTAO DO AGENTE: Esta conversa e com um membro da equipe no painel do AvaBot, e voce tem funcoes para administrar a si mesmo (este agente): base de conhecimento, conversas, configuracoes, modelos de IA, Telegram, WhatsApp e Power BI, conforme o plano.\n" +
        "- Use as funcoes quando a pessoa pedir informacoes ou alteracoes de gestao do agente; para as demais perguntas, responda normalmente com a base de conhecimento.\n" +
        "- Isso inclui o seu proprio prompt de sistema: leia com obter_modelos_ia e altere com atualizar_modelos_ia (systemPrompt). Ao melhorar o prompt, mostre a proposta, aplique quando a pessoa pedir e confirme o que mudou. Nunca diga que nao tem acesso as suas configuracoes: estas funcoes sao o acesso.\n" +
        "- As funcoes operam sempre este agente; nao existe outro agente nesta conversa.\n" +
        "- Alteracoes irreversiveis (remover documento, remover contato do WhatsApp, rejeitar solicitacao de acesso do WhatsApp, desvincular dataset do Power BI) devolvem requiresConfirmation com um resumo e NAO sao executadas: mostre o resumo, peca confirmacao e so chame a funcao de novo, com os mesmos argumentos, depois que a pessoa confirmar na mensagem seguinte. Se ela mudar de assunto ou nao confirmar, nao execute.\n" +
        "- Consultas e alteracoes reversiveis sao executadas direto; diga o que foi feito.\n" +
        "- Voce nunca le nem grava credenciais (chaves de API, segredos e tokens); se forem necessarias, oriente a pessoa a informa-las nas telas do painel.\n" +
        "- Se uma funcao devolver erro, explique o motivo com base na mensagem de erro.";

    private static readonly JsonSerializerOptions ModelJson = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly Dictionary<string, IAgentFunction> _functions;
    private readonly AgentFunctionRunner _runner;
    private readonly AgentFunctionConfirmations _confirmations;
    private readonly AgentFunctionContext _context;
    private readonly int _turn;
    private readonly Func<AgentFunctionEvent, Task>? _onEvent;
    private readonly ILogger _logger;
    private int _calls;

    public AgentFunctionToolset(
        IEnumerable<IAgentFunction> functions,
        AgentFunctionRunner runner,
        AgentFunctionConfirmations confirmations,
        AgentFunctionContext context,
        int turn,
        int maxCalls,
        Func<AgentFunctionEvent, Task>? onEvent,
        ILogger logger)
    {
        _functions = functions.ToDictionary(f => f.Name, StringComparer.Ordinal);
        _runner = runner;
        _confirmations = confirmations;
        _context = context;
        _turn = turn;
        _onEvent = onEvent;
        _logger = logger;
        MaxCalls = maxCalls > 0 ? maxCalls : DefaultMaxCallsPerMessage;

        Definitions = _functions.Values
            .Select(f => new ChatToolDefinition
            {
                Name = f.Name,
                Description = f.Description,
                ParametersJsonSchema = f.ParametersJsonSchema
            })
            .ToList();
    }

    public IReadOnlyList<ChatToolDefinition> Definitions { get; }

    /// <summary>Limite de funcoes do agente por mensagem (AgentFunctions:MaxCallsPerMessage, padrao 8).</summary>
    public int MaxCalls { get; }

    public string SystemPromptAddendum => PromptAddendum;

    public bool Handles(string name) => _functions.ContainsKey(name);

    public static string ConfirmationInstruction =>
        "Nada foi executado. Mostre o resumo a pessoa e peca confirmacao; so chame esta funcao de novo, com os mesmos argumentos, depois que ela confirmar na mensagem seguinte.";

    public async Task<string> ExecuteAsync(ChatToolCall toolCall, CancellationToken cancellationToken)
    {
        if (!_functions.TryGetValue(toolCall.Name, out var function))
            return ErrorJson($"Funcao desconhecida: {toolCall.Name}");

        if (Interlocked.Increment(ref _calls) > MaxCalls)
            return ErrorJson($"Limite de {MaxCalls} funcoes por mensagem atingido. Responda com o que ja foi obtido.");

        JsonElement args;
        try
        {
            using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(toolCall.ArgumentsJson) ? "{}" : toolCall.ArgumentsJson);
            args = document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return ErrorJson("Argumentos invalidos: envie um objeto JSON.");
        }

        try
        {
            if (function.Irreversible && _context.ChatSessionId is { } sessionId
                && !_confirmations.TryConsume(sessionId, _turn, function.Name, args))
            {
                var summary = await function.DescribeAsync(_context, args, cancellationToken);
                return JsonSerializer.Serialize(new
                {
                    requiresConfirmation = true,
                    summary,
                    instrucao = ConfirmationInstruction
                }, ModelJson);
            }

            await NotifyAsync(function.Name, AgentFunctionEvent.Running);
            var result = await _runner.RunAsync(function, _context, args, cancellationToken);
            await NotifyAsync(function.Name, result.Success ? AgentFunctionEvent.Done : AgentFunctionEvent.Error);

            return result.Success
                ? JsonSerializer.Serialize(result.Data, ModelJson)
                : ErrorJson(result.ErrorMessage ?? AgentFunctionErrors.InternalErrorMessage(function.Name), result.ErrorCode);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Nunca lancar para o laco de ferramentas: a conversa continua.
            _logger.LogError(ex, "Erro inesperado na funcao do agente {Function} no chat do painel", function.Name);
            return ErrorJson(AgentFunctionErrors.InternalErrorMessage(function.Name));
        }
    }

    private async Task NotifyAsync(string name, string status)
    {
        if (_onEvent == null) return;

        try
        {
            await _onEvent(new AgentFunctionEvent(name, status));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // O aviso de andamento e so visual; a funcao segue.
            _logger.LogDebug("Falha ao avisar o andamento da funcao {Function}: {Error}", name, ex.Message);
        }
    }

    private static string ErrorJson(string message, string? code = null) =>
        JsonSerializer.Serialize(new { error = message, code }, ModelJson);
}

/// <summary>
/// Monta o toolset do agente para uma mensagem do chat do painel (research R5): so quando a SESSAO GRAVADA e
/// do canal painel com PanelUserId (nunca pelo parametro channel da URL), a pessoa continua membro e o plano
/// inclui o MCP. Conversas publicas nunca recebem as funcoes (FR-013).
/// </summary>
public class AgentFunctionToolProvider
{
    public const string MaxCallsConfigKey = "AgentFunctions:MaxCallsPerMessage";

    private readonly AgentFunctionCatalog _catalog;
    private readonly AgentFunctionRunner _runner;
    private readonly AgentFunctionConfirmations _confirmations;
    private readonly AgentService _agentService;
    private readonly IAgentPlanPolicy _planPolicy;
    private readonly IServiceProvider _services;
    private readonly ILogger<AgentFunctionToolProvider> _logger;
    private readonly int _maxCalls;

    public AgentFunctionToolProvider(
        AgentFunctionCatalog catalog,
        AgentFunctionRunner runner,
        AgentFunctionConfirmations confirmations,
        AgentService agentService,
        IAgentPlanPolicy planPolicy,
        IServiceProvider services,
        IConfiguration configuration,
        ILogger<AgentFunctionToolProvider> logger)
    {
        _catalog = catalog;
        _runner = runner;
        _confirmations = confirmations;
        _agentService = agentService;
        _planPolicy = planPolicy;
        _services = services;
        _logger = logger;
        _maxCalls = int.TryParse(configuration[MaxCallsConfigKey], out var max) && max > 0
            ? max
            : AgentFunctionToolset.DefaultMaxCallsPerMessage;
    }

    public static bool IsPanelSession(ChatSession? session, long agentId) =>
        session != null
        && session.Channel == AiUsageChannel.Panel
        && session.PanelUserId.HasValue
        && session.AgentId == agentId;

    public async Task<AgentFunctionToolsetResult> GetToolsetAsync(Agent agent, ChatSession? session, Func<AgentFunctionEvent, Task>? onEvent = null)
    {
        if (!IsPanelSession(session, agent.AgentId))
            return AgentFunctionToolsetResult.None;

        var userId = session!.PanelUserId!.Value;
        var member = await _agentService.GetAccessibleByIdAsync(agent.AgentId, userId);
        if (member == null)
        {
            _logger.LogInformation("Chat do painel sem funcoes: usuario {UserId} nao e mais membro do agente {AgentId}", userId, agent.AgentId);
            return AgentFunctionToolsetResult.None;
        }

        // FR-010: sem MCP no plano o chat so conversa, e o modelo sabe explicar o motivo.
        if (!_planPolicy.Has(member, PlanFeature.Mcp))
            return new AgentFunctionToolsetResult(null, NoPlanNotice(member));

        var functions = _catalog.ForPanel()
            .Where(f => f.RequiredFeature == null || _planPolicy.Has(member, f.RequiredFeature.Value))
            .ToList();

        var context = new AgentFunctionContext
        {
            Agent = member,
            ActingUserId = userId,
            Source = AgentFunctionSource.Panel,
            UserName = session.UserName,
            ChatSessionId = session.ChatSessionId,
            Services = _services
        };

        var turn = _confirmations.BeginTurn(session.ChatSessionId);
        var toolset = new AgentFunctionToolset(functions, _runner, _confirmations, context, turn, _maxCalls, onEvent, _logger);
        return new AgentFunctionToolsetResult(toolset, null);
    }

    private string NoPlanNotice(Agent agent)
    {
        var plan = _planPolicy.Get(agent);
        var message = PlanFeatureUnavailableException.BuildMessage(PlanFeature.Mcp, plan, _planPolicy.Catalog.MinimumPlanFor(PlanFeature.Mcp));
        return "GESTAO DO AGENTE: Esta conversa e com um membro da equipe no painel do AvaBot, mas voce nao tem funcoes de gestao nesta conversa. " +
            message + " Se a pessoa pedir acoes de gestao do agente (documentos, conversas, configuracoes), explique que a gestao pelo chat exige um plano com o MCP e cite o plano minimo; a gestao continua disponivel nas telas do painel.";
    }
}
