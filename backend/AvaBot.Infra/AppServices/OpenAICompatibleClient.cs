using System.ClientModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.AppServices;
using OpenAI;
using OpenAI.Chat;
using AvaChatToolCall = AvaBot.Infra.Interfaces.AppServices.ChatToolCall;

namespace AvaBot.Infra.AppServices;

/// <summary>
/// Adaptador OpenAI-compatible (feature 027, research R1): OpenAI e Qwen no modo "compativel com
/// OpenAI", pelo OpenAI SDK com o endpoint da conexao. Extraido do antigo OpenAIService, com o mesmo
/// comportamento de streaming, loop de ferramentas, rastreamento e usage por rodada (feature 026).
/// </summary>
public class OpenAICompatibleClient : IAiProtocolClient
{
    public AiApiFormat Format => AiApiFormat.OpenAICompatible;

    // A credencial e usada so durante a chamada: nenhum cliente fica guardado em campo.
    private static ChatClient CreateChatClient(AiConnection connection)
    {
        var options = new OpenAIClientOptions();
        if (!string.IsNullOrWhiteSpace(connection.BaseUrl))
            options.Endpoint = new Uri(connection.BaseUrl);

        return new OpenAIClient(new ApiKeyCredential(connection.ApiKey), options).GetChatClient(connection.Model);
    }

    public async Task<string> CompleteAsync(AiChatRequest request, CancellationToken cancellationToken = default)
    {
        var chatClient = CreateChatClient(request.Connection);
        var chatMessages = BuildChatMessages(request.SystemPrompt, request.Messages);
        var trace = request.Trace;
        var executedToolCalls = 0;

        try
        {
            while (true)
            {
                var forceFinalAnswer = request.HasTools && executedToolCalls >= request.MaxToolCalls;
                var options = WithOutputLimit(WithThinking(
                    request.HasTools ? BuildToolOptions(request.Tools!, forceFinalAnswer) : null, request.Connection));
                var round = StartRound(trace, chatMessages, toolsOffered: request.HasTools, toolChoiceNone: forceFinalAnswer);

                var stopwatch = Stopwatch.StartNew();
                ChatTokenUsage? tokens = null;
                ClientResult<ChatCompletion> result;
                try
                {
                    result = await chatClient.CompleteChatAsync(chatMessages, options, cancellationToken);
                    stopwatch.Stop();
                    tokens = result.Value.Usage;
                }
                finally
                {
                    await request.OnRound(ToRoundUsage(tokens, stopwatch.ElapsedMilliseconds));
                }

                var completion = result.Value;
                CompleteRound(round, completion, stopwatch.ElapsedMilliseconds);

                if (!request.HasTools || completion.FinishReason != ChatFinishReason.ToolCalls || completion.ToolCalls.Count == 0)
                    return ContentText(completion.Content);

                chatMessages.Add(new AssistantChatMessage(completion.ToolCalls));

                foreach (var toolCall in completion.ToolCalls)
                {
                    executedToolCalls++;

                    var toolStopwatch = Stopwatch.StartNew();
                    var toolResult = await ExecuteToolAsync(request.ToolExecutor!, toolCall, cancellationToken);
                    toolStopwatch.Stop();

                    var traced = round?.ToolCalls.Find(c => c.Id == toolCall.Id);
                    if (traced != null)
                    {
                        traced.Result = toolResult;
                        traced.DurationMs = toolStopwatch.ElapsedMilliseconds;
                    }

                    chatMessages.Add(new ToolChatMessage(toolCall.Id, toolResult));
                }
            }
        }
        catch (Exception ex) when (trace != null && !cancellationToken.IsCancellationRequested)
        {
            trace.Error = ex.Message;
            throw;
        }
    }

    public async IAsyncEnumerable<string> StreamAsync(
        AiChatRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var chatClient = CreateChatClient(request.Connection);
        var chatMessages = BuildChatMessages(request.SystemPrompt, request.Messages);
        var executedToolCalls = 0;

        while (true)
        {
            // Ao atingir o limite, a proxima rodada vai sem tools (ToolChoice = none), forcando a resposta final.
            var options = WithOutputLimit(WithThinking(
                request.HasTools ? BuildToolOptions(request.Tools!, executedToolCalls >= request.MaxToolCalls) : null,
                request.Connection));
            var pending = new List<PendingToolCall>();
            ChatFinishReason? finishReason = null;

            var streamingResult = chatClient.CompleteChatStreamingAsync(chatMessages, options, cancellationToken);

            // O SDK 2.10 pede include_usage em todo streaming: o usage chega no ultimo pedaco.
            // O finally cobre tambem o cancelamento: sem o pedaco final, os tokens ficam nulos.
            var stopwatch = Stopwatch.StartNew();
            ChatTokenUsage? tokens = null;
            try
            {
                await foreach (var update in streamingResult.WithCancellation(cancellationToken))
                {
                    if (update.Usage != null)
                        tokens = update.Usage;

                    if (update.FinishReason.HasValue)
                        finishReason = update.FinishReason;

                    foreach (var part in update.ContentUpdate)
                    {
                        if (!string.IsNullOrEmpty(part.Text))
                            yield return part.Text;
                    }

                    foreach (var toolCallUpdate in update.ToolCallUpdates)
                        AccumulateToolCall(pending, toolCallUpdate);
                }
            }
            finally
            {
                await request.OnRound(ToRoundUsage(tokens, stopwatch.ElapsedMilliseconds));
            }

            if (!request.HasTools || finishReason != ChatFinishReason.ToolCalls || pending.Count == 0)
                break;

            var toolCalls = new List<OpenAI.Chat.ChatToolCall>();
            foreach (var entry in pending)
            {
                if (string.IsNullOrWhiteSpace(entry.Name)) continue;

                toolCalls.Add(OpenAI.Chat.ChatToolCall.CreateFunctionToolCall(
                    entry.Id,
                    entry.Name,
                    BinaryData.FromString(entry.Arguments.Length > 0 ? entry.Arguments.ToString() : "{}")));
            }

            if (toolCalls.Count == 0)
                break;

            chatMessages.Add(new AssistantChatMessage(toolCalls));

            foreach (var toolCall in toolCalls)
            {
                executedToolCalls++;
                var toolResult = await ExecuteToolAsync(request.ToolExecutor!, toolCall, cancellationToken);
                chatMessages.Add(new ToolChatMessage(toolCall.Id, toolResult));
            }
        }
    }

    public async Task<AiConnectionCheckResult> TestAsync(
        AiConnection connection, bool withTools, Func<AiRoundUsage, Task> onRound, CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();
        ChatTokenUsage? tokens = null;
        try
        {
            var chatClient = CreateChatClient(connection);
            var options = WithThinking(new ChatCompletionOptions(), connection)!;
            if (withTools)
                options.Tools.Add(ChatTool.CreateFunctionTool(TestTool.Name, TestTool.Description, BinaryData.FromString(TestTool.Schema)));

            var result = await chatClient.CompleteChatAsync(
                new List<OpenAI.Chat.ChatMessage> { new UserChatMessage(TestTool.Prompt) }, options, cancellationToken);
            tokens = result.Value.Usage;
            return new AiConnectionCheckResult { Success = true, Message = $"Conexão bem-sucedida com {connection.Model}." };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // O corpo da resposta do provedor nao e repassado: a mensagem nao ecoa nada externo.
            return new AiConnectionCheckResult { Success = false, Message = AiErrorMessages.From(ex, withTools) };
        }
        finally
        {
            await onRound(ToRoundUsage(tokens, stopwatch.ElapsedMilliseconds));
        }
    }

    private static AiRoundUsage ToRoundUsage(ChatTokenUsage? tokens, long durationMs) => new()
    {
        InputTokens = tokens?.InputTokenCount,
        OutputTokens = tokens?.OutputTokenCount,
        CachedInputTokens = tokens?.InputTokenDetails?.CachedTokenCount,
        ReasoningTokens = tokens?.OutputTokenDetails?.ReasoningTokenCount,
        DurationMs = durationMs
    };

    // ---------- Rastreamento (teste de agente / calibracao) ----------

    // A rodada guarda uma copia das mensagens: a lista do loop continua crescendo depois.
    private static ChatTraceRound? StartRound(
        ChatCompletionTrace? trace, List<OpenAI.Chat.ChatMessage> chatMessages, bool toolsOffered, bool toolChoiceNone)
    {
        if (trace == null)
            return null;

        var round = new ChatTraceRound
        {
            Number = trace.Rounds.Count + 1,
            Messages = chatMessages.Select(ToTraceMessage).ToList(),
            ToolsOffered = toolsOffered,
            ToolChoiceNone = toolChoiceNone
        };

        trace.Rounds.Add(round);
        return round;
    }

    private static void CompleteRound(ChatTraceRound? round, ChatCompletion completion, long durationMs)
    {
        if (round == null)
            return;

        round.DurationMs = durationMs;
        round.FinishReason = FinishReasonText(completion.FinishReason);

        var text = ContentText(completion.Content);
        round.ResponseText = string.IsNullOrEmpty(text) ? null : text;
        round.ToolCalls = completion.ToolCalls.Select(ToTraceToolCall).ToList();
        round.InputTokens = completion.Usage?.InputTokenCount;
        round.OutputTokens = completion.Usage?.OutputTokenCount;
    }

    private static ChatTraceMessage ToTraceMessage(OpenAI.Chat.ChatMessage message) => message switch
    {
        SystemChatMessage system => new ChatTraceMessage { Role = "system", Content = ContentText(system.Content) },
        UserChatMessage user => new ChatTraceMessage { Role = "user", Content = ContentText(user.Content) },
        AssistantChatMessage assistant => new ChatTraceMessage
        {
            Role = "assistant",
            Content = ContentText(assistant.Content),
            ToolCalls = assistant.ToolCalls.Count > 0 ? assistant.ToolCalls.Select(ToTraceToolCall).ToList() : null
        },
        ToolChatMessage tool => new ChatTraceMessage
        {
            Role = "tool",
            Content = ContentText(tool.Content),
            ToolCallId = tool.ToolCallId
        },
        _ => new ChatTraceMessage { Role = "unknown", Content = ContentText(message.Content) }
    };

    private static ChatTraceToolCall ToTraceToolCall(OpenAI.Chat.ChatToolCall toolCall) => new()
    {
        Id = toolCall.Id,
        Name = toolCall.FunctionName,
        ArgumentsJson = toolCall.FunctionArguments?.ToString() ?? "{}"
    };

    private static string ContentText(ChatMessageContent? content) =>
        content == null
            ? string.Empty
            : string.Concat(content.Where(p => p.Kind == ChatMessageContentPartKind.Text).Select(p => p.Text));

    private static string FinishReasonText(ChatFinishReason reason) => reason switch
    {
        ChatFinishReason.Stop => "stop",
        ChatFinishReason.Length => "length",
        ChatFinishReason.ContentFilter => "content_filter",
        ChatFinishReason.ToolCalls => "tool_calls",
        ChatFinishReason.FunctionCall => "function_call",
        _ => reason.ToString().ToLowerInvariant()
    };

    private static List<OpenAI.Chat.ChatMessage> BuildChatMessages(string systemPrompt, List<ChatCompletionMessage> messages)
    {
        var chatMessages = new List<OpenAI.Chat.ChatMessage>
        {
            new SystemChatMessage(systemPrompt)
        };

        foreach (var msg in messages)
        {
            if (msg.Role == "user")
                chatMessages.Add(new UserChatMessage(msg.Content));
            else if (msg.Role == "assistant")
                chatMessages.Add(new AssistantChatMessage(msg.Content));
            else if (msg.Role == "system")
                chatMessages.Add(new SystemChatMessage(msg.Content));
        }

        return chatMessages;
    }

    /// <summary>
    /// Envia enable_thinking (extensao do Qwen, fora do schema da OpenAI) quando a conexao define o
    /// raciocinio. Sem definicao, as opcoes ficam como vieram.
    /// </summary>
    /// <summary>Feature 040 (FR-015): mesmo teto de resposta por rodada em todos os provedores.</summary>
    internal static ChatCompletionOptions WithOutputLimit(ChatCompletionOptions? options)
    {
        options ??= new ChatCompletionOptions();
        options.MaxOutputTokenCount = AiLimits.MaxOutputTokens;
        return options;
    }

    internal static ChatCompletionOptions? WithThinking(ChatCompletionOptions? options, AiConnection connection)
    {
        if (connection.EnableThinking is not { } enabled)
            return options;

        options ??= new ChatCompletionOptions();
#pragma warning disable SCME0001 // JsonPatch: unico jeito de enviar campo fora do schema no SDK 2.10
        options.Patch.Set("$.enable_thinking"u8, enabled);
#pragma warning restore SCME0001
        return options;
    }

    private static ChatCompletionOptions BuildToolOptions(IReadOnlyList<ChatToolDefinition> tools, bool forceFinalAnswer)
    {
        var options = new ChatCompletionOptions();

        foreach (var tool in tools)
        {
            options.Tools.Add(ChatTool.CreateFunctionTool(
                tool.Name,
                tool.Description,
                BinaryData.FromString(tool.ParametersJsonSchema)));
        }

        if (forceFinalAnswer)
            options.ToolChoice = ChatToolChoice.CreateNoneChoice();

        return options;
    }

    private static async Task<string> ExecuteToolAsync(
        Func<AvaChatToolCall, CancellationToken, Task<string>> toolExecutor,
        OpenAI.Chat.ChatToolCall toolCall,
        CancellationToken cancellationToken)
    {
        return await ToolExecution.RunAsync(
            toolExecutor,
            new AvaChatToolCall
            {
                Id = toolCall.Id,
                Name = toolCall.FunctionName,
                ArgumentsJson = toolCall.FunctionArguments?.ToString() ?? "{}"
            },
            cancellationToken);
    }

    // O StreamingChatToolCallUpdate do SDK 2.10 nao expoe Index, entao a acumulacao usa o ToolCallId:
    // um id novo abre uma chamada e os updates seguintes completam a chamada em aberto.
    private static void AccumulateToolCall(List<PendingToolCall> pending, StreamingChatToolCallUpdate update)
    {
        PendingToolCall? target = null;

        if (!string.IsNullOrEmpty(update.ToolCallId))
            target = pending.Find(p => p.Id == update.ToolCallId);

        target ??= pending.Count > 0 && string.IsNullOrEmpty(update.ToolCallId)
            ? pending[^1]
            : null;

        if (target == null)
        {
            target = new PendingToolCall { Id = update.ToolCallId ?? string.Empty };
            pending.Add(target);
        }

        if (!string.IsNullOrEmpty(update.FunctionName))
            target.Name = update.FunctionName;

        var arguments = update.FunctionArgumentsUpdate?.ToString();
        if (!string.IsNullOrEmpty(arguments))
            target.Arguments.Append(arguments);
    }

    private sealed class PendingToolCall
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public StringBuilder Arguments { get; } = new();
    }
}

/// <summary>Execucao de ferramenta comum aos adaptadores: erro vira payload para o modelo corrigir.</summary>
internal static class ToolExecution
{
    public static async Task<string> RunAsync(
        Func<AvaChatToolCall, CancellationToken, Task<string>> toolExecutor,
        AvaChatToolCall call,
        CancellationToken cancellationToken)
    {
        try
        {
            return await toolExecutor(call, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // O erro vira payload para o modelo corrigir a consulta sem quebrar a conversa.
            return JsonSerializer.Serialize(new Dictionary<string, string> { ["error"] = ex.Message });
        }
    }
}

/// <summary>Ferramenta e pergunta usadas no teste de conexao (FR-010).</summary>
internal static class TestTool
{
    public const string Prompt = "Responda apenas: ok";
    public const string Name = "verificar_conexao";
    public const string Description = "Ferramenta de verificacao; nao precisa ser chamada.";
    public const string Schema = "{\"type\":\"object\",\"properties\":{},\"additionalProperties\":false}";
}
