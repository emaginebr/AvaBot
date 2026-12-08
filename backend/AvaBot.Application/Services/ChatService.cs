using AvaBot.Application.Services.AgentFunctions;
using AvaBot.Domain.Enums;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AvaBot.Application.Services;

public class ChatService
{
    private readonly SearchService _searchService;
    private readonly IAiService _aiService;
    private readonly IChatSessionRepository<ChatSession> _sessionRepository;
    private readonly IChatMessageRepository<ChatMessage> _messageRepository;
    private readonly IAgentRepository<Agent> _agentRepository;
    private readonly PowerBIToolProvider _powerBIToolProvider;
    private readonly AgentFunctionToolProvider? _agentFunctionToolProvider;
    private readonly ILogger<ChatService> _logger;
    private readonly int _maxHistoryMessages;
    private readonly int _maxToolCallsPerMessage;

    public ChatService(
        SearchService searchService,
        IAiService aiService,
        IChatSessionRepository<ChatSession> sessionRepository,
        IChatMessageRepository<ChatMessage> messageRepository,
        IAgentRepository<Agent> agentRepository,
        PowerBIToolProvider powerBIToolProvider,
        IConfiguration configuration,
        ILogger<ChatService> logger,
        AgentFunctionToolProvider? agentFunctionToolProvider = null)
    {
        _searchService = searchService;
        _aiService = aiService;
        _sessionRepository = sessionRepository;
        _messageRepository = messageRepository;
        _agentRepository = agentRepository;
        _powerBIToolProvider = powerBIToolProvider;
        // Feature 029: funcoes do agente no chat do painel (opcional para quem monta o servico sem DI).
        _agentFunctionToolProvider = agentFunctionToolProvider;
        _logger = logger;
        _maxHistoryMessages = int.TryParse(configuration["Chat:MaxHistoryMessages"], out var maxHistory) ? maxHistory : 20;
        _maxToolCallsPerMessage = int.TryParse(configuration["PowerBI:MaxToolCallsPerMessage"], out var maxToolCalls) ? maxToolCalls : 5;
    }

    /// <param name="panelUserId">
    /// Feature 029: pessoa logada da conversa do painel (so POST sessions com o canal painel). E o que libera
    /// as funcoes do agente e exige o JWT no WebSocket; nos demais canais fica nulo.
    /// </param>
    public async Task<ChatSession> CreateSessionAsync(long agentId, string? userName, string? userEmail, string? userPhone, AiUsageChannel? channel = null, long? panelUserId = null)
    {
        var session = new ChatSession
        {
            AgentId = agentId,
            Channel = channel,
            PanelUserId = channel == AiUsageChannel.Panel ? panelUserId : null,
            UserName = userName,
            UserEmail = userEmail,
            UserPhone = userPhone,
            ResumeToken = Guid.NewGuid().ToString("N")
        };
        return await _sessionRepository.CreateAsync(session);
    }

    public async Task<ChatSession?> GetSessionByIdAsync(long sessionId)
    {
        return await _sessionRepository.GetByIdAsync(sessionId);
    }

    public async Task<ChatMessage> SaveMessageAsync(long sessionId, SenderType senderType, string content)
    {
        var message = new ChatMessage
        {
            ChatSessionId = sessionId,
            SenderType = senderType,
            Content = content
        };
        return await _messageRepository.CreateAsync(message);
    }

    public async Task<AgentTestResultInfo> TestMessageAsync(
        long agentId,
        string systemPrompt,
        string userMessage,
        AiUsageChannel channel,
        IReadOnlyList<AgentTestMessageInfo>? history = null)
    {
        // Teste do agente: todas as consultas (inclusive a reescrita) contam como AgentTest (feature 026).
        var usage = new AiUsageContext { Type = AiUsageType.AgentTest, Channel = channel };

        var agent = await _agentRepository.GetByIdAsync(agentId);
        var toolset = agent != null
            ? await _powerBIToolProvider.GetToolsetAsync(agent, null, userMessage)
            : null;

        // Mesmo corte de historico do chat real (Chat:MaxHistoryMessages): ficam as mais recentes.
        var allHistory = (history ?? Array.Empty<AgentTestMessageInfo>())
            .Select(m => new ChatMessage
            {
                SenderType = m.Role == "assistant" ? SenderType.Assistant : SenderType.User,
                Content = m.Content
            })
            .ToList();
        var historyOmittedCount = Math.Max(0, allHistory.Count - _maxHistoryMessages);
        var recentHistory = allHistory.Skip(historyOmittedCount).ToList();

        var searchQuery = await BuildSearchQueryAsync(agentId, usage, recentHistory, userMessage);
        var chunks = await _searchService.SearchAsync(agentId, searchQuery);
        var fullSystemPrompt = BuildFullSystemPrompt(systemPrompt, null, toolset != null, null, null);
        var messages = BuildMessages(recentHistory, chunks, userMessage);

        var toolCallBudget = toolset == null
            ? _maxToolCallsPerMessage
            : Math.Max(_maxToolCallsPerMessage, toolset.ModelToolCallBudget);

        // Rastreamento por rodada: base do relatorio de calibracao (feature 015).
        var trace = new ChatCompletionTrace();

        AgentTestResultInfo BuildResult(string response) => new()
        {
            SearchQuery = searchQuery,
            SearchResults = chunks,
            SystemPrompt = fullSystemPrompt,
            Messages = messages.Select(m => new AgentTestMessageInfo { Role = m.Role, Content = m.Content }).ToList(),
            AssistantResponse = response,
            PowerBIQueries = toolset?.ExecutedQueries ?? new List<AgentTestPowerBIQueryInfo>(),
            // Feature 027: modelo efetivo da conexao (AvaBot ou proprio), lido do rastreamento.
            ChatModel = trace.Model ?? string.Empty,
            PowerBIAvailable = toolset != null,
            PowerBIDatasets = toolset?.DatasetNames.ToList() ?? new List<string>(),
            MaxQueryAttempts = toolset?.MaxQueryAttempts,
            HistoryOmittedCount = historyOmittedCount,
            Trace = MapTrace(trace)
        };

        string response;

        try
        {
            response = toolset == null
                ? await _aiService.ChatCompletionAsync(agentId, usage, fullSystemPrompt, messages, trace: trace)
                : await _aiService.ChatCompletionWithToolsAsync(
                    agentId, usage, fullSystemPrompt, messages,
                    toolset.Definitions, toolset.ExecuteAsync, toolCallBudget, trace: trace);
        }
        catch (Exception ex) when (trace.Rounds.Count > 0 && ex is not OperationCanceledException && !AiServiceUnavailable.Is(ex))
        {
            // Com ao menos uma rodada registrada, o parcial vale para o diagnostico (research R5).
            trace.Error ??= ex.Message;
            throw new AgentTestFailedException(ex.Message, BuildResult(string.Empty), ex);
        }

        return BuildResult(response);
    }

    private static AgentTestTraceInfo MapTrace(ChatCompletionTrace trace) => new()
    {
        Error = trace.Error,
        Rounds = trace.Rounds.Select(r => new AgentTestTraceRoundInfo
        {
            Number = r.Number,
            Messages = r.Messages.Select(m => new AgentTestTraceMessageInfo
            {
                Role = m.Role,
                Content = m.Content,
                ToolCalls = m.ToolCalls?.Select(MapToolCall).ToList(),
                ToolCallId = m.ToolCallId
            }).ToList(),
            ToolsOffered = r.ToolsOffered,
            ToolChoiceNone = r.ToolChoiceNone,
            FinishReason = r.FinishReason,
            ResponseText = r.ResponseText,
            ToolCalls = r.ToolCalls.Select(MapToolCall).ToList(),
            InputTokens = r.InputTokens,
            OutputTokens = r.OutputTokens,
            DurationMs = r.DurationMs
        }).ToList()
    };

    private static AgentTestTraceToolCallInfo MapToolCall(ChatTraceToolCall call) => new()
    {
        Id = call.Id,
        Name = call.Name,
        ArgumentsJson = call.ArgumentsJson,
        Result = call.Result,
        DurationMs = call.DurationMs
    };

    public async IAsyncEnumerable<string> ProcessMessageAsync(
        long agentId,
        long sessionId,
        string systemPrompt,
        string userMessage,
        AiUsageChannel channel,
        Func<AgentFunctionEvent, Task>? onFunctionEvent = null,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        // Feature 026: o consumo de cada consulta fica ligado ao canal e a conversa.
        var usage = new AiUsageContext { Type = AiUsageType.Chat, Channel = channel, ChatSessionId = sessionId };
        var rewriteUsage = new AiUsageContext { Type = AiUsageType.SearchRewrite, Channel = channel, ChatSessionId = sessionId };

        var session = await _sessionRepository.GetByIdAsync(sessionId);
        var recentMessages = await _messageRepository.GetRecentBySessionIdAsync(sessionId, _maxHistoryMessages);

        await SaveMessageAsync(sessionId, SenderType.User, userMessage);

        var agent = await _agentRepository.GetByIdAsync(agentId);
        var toolset = agent != null
            ? await _powerBIToolProvider.GetToolsetAsync(agent, sessionId, userMessage)
            : null;

        // Feature 029 (research R5): as funcoes do agente dependem da SESSAO GRAVADA (canal painel com a pessoa
        // logada), nunca do canal informado na URL; conversas publicas nunca as recebem.
        var agentFunctions = agent != null && _agentFunctionToolProvider != null
            ? await _agentFunctionToolProvider.GetToolsetAsync(agent, session, onFunctionEvent)
            : AgentFunctionToolsetResult.None;
        var agentToolset = agentFunctions.Toolset;

        var searchQuery = await BuildSearchQueryAsync(agentId, rewriteUsage, recentMessages, userMessage, cancellationToken);
        var chunks = await _searchService.SearchAsync(agentId, searchQuery);
        var fullSystemPrompt = BuildFullSystemPrompt(systemPrompt, session, toolset != null, agentToolset, agentFunctions.PromptNotice);
        var messages = BuildMessages(recentMessages, chunks, userMessage);

        LogRequest(fullSystemPrompt, chunks, messages, userMessage);

        // D3: o limite geral de tools nao pode cortar o orcamento BI depois da leitura de schema.
        var toolCallBudget = toolset == null
            ? _maxToolCallsPerMessage
            : Math.Max(_maxToolCallsPerMessage, toolset.ModelToolCallBudget);

        // R8: as funcoes do agente somam o proprio limite (AgentFunctions:MaxCallsPerMessage) ao do Power BI.
        if (agentToolset != null)
            toolCallBudget = toolset == null ? agentToolset.MaxCalls : toolCallBudget + agentToolset.MaxCalls;

        var toolDefinitions = new List<ChatToolDefinition>();
        if (toolset != null) toolDefinitions.AddRange(toolset.Definitions);
        if (agentToolset != null)
            toolDefinitions.AddRange(agentToolset.Definitions.Where(d => toolDefinitions.All(e => e.Name != d.Name)));

        Task<string> ExecuteToolAsync(ChatToolCall call, CancellationToken ct) =>
            agentToolset != null && agentToolset.Handles(call.Name)
                ? agentToolset.ExecuteAsync(call, ct)
                : toolset != null
                    ? toolset.ExecuteAsync(call, ct)
                    : Task.FromResult($"{{\"error\":\"Ferramenta desconhecida: {call.Name}\"}}");

        var fullResponse = string.Empty;

        if (toolDefinitions.Count == 0)
        {
            await foreach (var token in _aiService.StreamChatCompletionAsync(agentId, usage, fullSystemPrompt, messages, cancellationToken))
            {
                fullResponse += token;
                yield return token;
            }
        }
        else
        {
            await foreach (var token in _aiService.StreamChatCompletionWithToolsAsync(
                agentId, usage, fullSystemPrompt, messages,
                toolDefinitions, ExecuteToolAsync, toolCallBudget, cancellationToken))
            {
                fullResponse += token;
                yield return token;
            }
        }

        _logger.LogInformation(
            "\n┌─── OPENAI RESPONSE ──────────────────────────────────────┐\n" +
            "{Response}\n" +
            "└─────────────────────────────────────────────────────────┘\n",
            fullResponse);

        await SaveMessageAsync(sessionId, SenderType.Assistant, fullResponse);
    }

    private string BuildFullSystemPrompt(string systemPrompt, ChatSession? session, bool hasPowerBITools, AgentFunctionToolset? agentToolset, string? agentFunctionsNotice)
    {
        var hasDataTools = hasPowerBITools || agentToolset != null;

        var contextRule = hasDataTools
            ? "\n\nIMPORTANTE: Responda SOMENTE com base no contexto fornecido, no historico desta conversa ou nos dados retornados pelas ferramentas. Se nao encontrar informacao relevante, informe que nao possui essa informacao."
            : "\n\nIMPORTANTE: Responda SOMENTE com base no contexto fornecido ou no historico desta conversa. Se nao encontrar informacao relevante, informe que nao possui essa informacao.";

        // Perguntas de continuacao ("Quais sao?", "E sobre isso?") so fazem sentido com o historico;
        // sem esta regra o modelo trata cada mensagem como isolada e pede para o usuario repetir.
        contextRule += "\n\nHISTORICO: As mensagens anteriores fazem parte da mesma conversa. Use-as para entender perguntas curtas ou de continuacao (ex.: \"Quais sao?\", \"E sobre isso?\", \"e o segundo?\") e responda no mesmo assunto, sem pedir que o usuario repita a pergunta.";

        var formattingRule = hasDataTools
            ? "\n\nFORMATACAO: Responda usando Markdown. Use **negrito** para termos importantes, listas com - ou 1. para enumerar itens, e paragrafos bem estruturados. NAO use titulos ou cabecalhos (nada de # ou ##). NAO use tabelas. Mantenha a resposta clara, objetiva e bem formatada."
            : "\n\nFORMATACAO: Responda usando Markdown. Use **negrito** para termos importantes, listas com - ou 1. para enumerar itens, e paragrafos bem estruturados. NAO use titulos ou cabecalhos (nada de # ou ##). Mantenha a resposta clara, objetiva e bem formatada.";

        var fullSystemPrompt = systemPrompt + contextRule + formattingRule;

        // O modelo nao sabe a data: sem ela, "ultimos 5 anos", "desde 2022" e "ate o mes atual"
        // sao calculados a partir do ano do treinamento (calibracao 015).
        fullSystemPrompt += $"\n\nDATA DE HOJE: {DateTime.Now:yyyy-MM-dd} (ano corrente: {DateTime.Now:yyyy}).";

        if (hasPowerBITools)
            fullSystemPrompt += "\n\n" + PowerBIToolset.PromptAddendum;

        // Feature 029: gestao do proprio agente no chat do painel (ou a explicacao do plano sem MCP).
        if (agentToolset != null)
            fullSystemPrompt += "\n\n" + agentToolset.SystemPromptAddendum;
        else if (!string.IsNullOrEmpty(agentFunctionsNotice))
            fullSystemPrompt += "\n\n" + agentFunctionsNotice;

        var userInfo = BuildUserInfoContext(session);
        if (!string.IsNullOrEmpty(userInfo))
            fullSystemPrompt += $"\n\nINFORMACOES DO USUARIO NA SESSAO:\n{userInfo}";

        return fullSystemPrompt;
    }

    /// <summary>Instrucao da chamada que reescreve a mensagem como pergunta completa para a busca.</summary>
    public const string SearchRewritePrompt =
        "Voce reescreve a ultima mensagem de uma conversa como uma pergunta completa e independente, " +
        "usada SOMENTE para buscar trechos numa base de conhecimento. Use a conversa para resolver " +
        "referencias, respostas curtas e escolhas de opcoes (ex.: \"1\", \"sim\", \"quais sao?\", \"e o segundo?\") " +
        "e corrija erros de digitacao. Mantenha nomes, siglas e termos tecnicos. Se a mensagem ja for " +
        "completa ou mudar de assunto, devolva-a sem acrescentar o assunto anterior. Responda apenas com " +
        "a pergunta reescrita, em uma linha, sem aspas e sem explicacoes. Nao responda a pergunta.";

    private const int RewriteHistoryMessages = 6;
    private const int RewriteMessageMaxChars = 800;
    private const int RewriteResultMaxChars = 400;

    /// <summary>
    /// Texto da busca na base. Sem historico, e a propria mensagem. Com historico, o modelo do agente
    /// reescreve a mensagem como pergunta completa: sozinhas, continuacoes como "Quais sao?", "Quero
    /// sim" ou "1" casam trechos genericos (ou tabelas, no caso de numeros) e o assunto some da resposta.
    /// Se a reescrita falhar, cai na heuristica <see cref="BuildFallbackSearchQuery"/>.
    /// </summary>
    private async Task<string> BuildSearchQueryAsync(
        long agentId,
        AiUsageContext usage,
        IReadOnlyList<ChatMessage> history,
        string userMessage,
        CancellationToken cancellationToken = default)
    {
        if (history.Count == 0) return userMessage;

        try
        {
            var transcript = string.Join("\n", history
                .TakeLast(RewriteHistoryMessages)
                .Select(m => $"{(m.SenderType == SenderType.User ? "Usuario" : "Assistente")}: {Truncate(m.Content, RewriteMessageMaxChars)}"));

            var request = new List<ChatCompletionMessage>
            {
                new()
                {
                    Role = "user",
                    Content = $"Conversa:\n{transcript}\n\nUltima mensagem do usuario: {userMessage}\n\nPergunta reescrita:"
                }
            };

            var rewritten = (await _aiService.ChatCompletionAsync(
                    agentId, usage, SearchRewritePrompt, request, cancellationToken))
                ?.Trim().Trim('"', '“', '”').Trim();

            if (!string.IsNullOrWhiteSpace(rewritten))
            {
                rewritten = Truncate(rewritten.ReplaceLineEndings(" "), RewriteResultMaxChars);
                _logger.LogInformation(
                    "[Chat] Busca reescrita - AgentId={AgentId}, Mensagem=\"{Message}\", Busca=\"{Query}\"",
                    agentId, Truncate(userMessage, 100), rewritten);
                return rewritten;
            }

            _logger.LogWarning("[Chat] Reescrita da busca veio vazia - AgentId={AgentId}", agentId);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && !AiServiceUnavailable.Is(ex))
        {
            _logger.LogWarning(ex, "[Chat] Reescrita da busca falhou - AgentId={AgentId}", agentId);
        }

        return BuildFallbackSearchQuery(history, userMessage);
    }

    /// <summary>Plano B da reescrita: a ultima pergunta anterior do usuario + a mensagem atual.</summary>
    private static string BuildFallbackSearchQuery(IReadOnlyList<ChatMessage> history, string userMessage)
    {
        var previousQuestion = history.LastOrDefault(m => m.SenderType == SenderType.User)?.Content;
        return string.IsNullOrWhiteSpace(previousQuestion)
            ? userMessage
            : $"{previousQuestion.Trim()} {userMessage}";
    }

    private static string Truncate(string text, int maxChars) =>
        text.Length <= maxChars ? text : text[..maxChars] + "...";

    private static List<ChatCompletionMessage> BuildMessages(List<ChatMessage> history, List<string> chunks, string userMessage)
    {
        var messages = new List<ChatCompletionMessage>();

        foreach (var msg in history)
        {
            messages.Add(new ChatCompletionMessage
            {
                Role = msg.SenderType == SenderType.User ? "user" : "assistant",
                Content = msg.Content
            });
        }

        if (chunks.Count > 0)
        {
            var context = "Contexto relevante da base de conhecimento:\n\n" + string.Join("\n\n---\n\n", chunks);
            messages.Add(new ChatCompletionMessage { Role = "system", Content = context });
        }

        messages.Add(new ChatCompletionMessage { Role = "user", Content = userMessage });

        return messages;
    }

    private void LogRequest(string fullSystemPrompt, List<string> chunks, List<ChatCompletionMessage> messages, string userMessage)
    {
        _logger.LogInformation(
            "\n\n" +
            "╔══════════════════════════════════════════════════════════╗\n" +
            "║                    OPENAI REQUEST                       ║\n" +
            "╚══════════════════════════════════════════════════════════╝\n\n" +
            "┌─── SYSTEM PROMPT ───────────────────────────────────────┐\n" +
            "{SystemPrompt}\n" +
            "└─────────────────────────────────────────────────────────┘",
            fullSystemPrompt);

        _logger.LogInformation(
            "\n┌─── RAG CONTEXT ({ChunkCount} chunks) ─────────────────────────────┐\n" +
            "{Context}\n" +
            "└─────────────────────────────────────────────────────────┘",
            chunks.Count,
            chunks.Count > 0 ? string.Join("\n---\n", chunks.Select((c, i) => $"[Chunk {i + 1}] {(c.Length > 200 ? c[..200] + "..." : c)}")) : "(nenhum)");

        var historyMessages = messages.Take(messages.Count - 1).ToList();
        _logger.LogInformation(
            "\n┌─── HISTORICO ({MessageCount} mensagens) ──────────────────────────┐",
            historyMessages.Count);
        for (int i = 0; i < historyMessages.Count; i++)
        {
            var role = historyMessages[i].Role == "user" ? "USUARIO" : "ASSISTENTE";
            var preview = historyMessages[i].Content.Length > 300 ? historyMessages[i].Content[..300] + "..." : historyMessages[i].Content;
            _logger.LogInformation("  [{Index}] [{Role}] {Content}", i, role, preview);
        }
        _logger.LogInformation("└─────────────────────────────────────────────────────────┘");

        _logger.LogInformation(
            "\n┌─── ULTIMA MENSAGEM DO USUARIO ─────────────────────────────┐\n" +
            "{UserMessage}\n" +
            "└─────────────────────────────────────────────────────────┘\n",
            userMessage);
    }

    public async Task EndSessionAsync(long sessionId)
    {
        var session = await _sessionRepository.GetByIdAsync(sessionId);
        if (session != null)
        {
            session.EndedAt = DateTime.UtcNow;
            await _sessionRepository.UpdateAsync(session);
        }
    }

    private static string BuildUserInfoContext(ChatSession? session)
    {
        if (session == null) return "";

        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(session.UserName))
            parts.Add($"- Nome: {session.UserName}");
        if (!string.IsNullOrWhiteSpace(session.UserEmail))
            parts.Add($"- Email: {session.UserEmail}");
        if (!string.IsNullOrWhiteSpace(session.UserPhone))
            parts.Add($"- Telefone: {session.UserPhone}");

        return parts.Count > 0 ? string.Join("\n", parts) : "";
    }
}
