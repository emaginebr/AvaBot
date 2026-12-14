using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Anthropic;
using Anthropic.Models.Messages;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.AppServices;
using AvaChatToolCall = AvaBot.Infra.Interfaces.AppServices.ChatToolCall;

namespace AvaBot.Infra.AppServices;

/// <summary>
/// Adaptador Anthropic-compatible (feature 027, research R2): Claude e Qwen no modo "compativel com
/// Claude", pela Messages API com o SDK oficial `Anthropic`. Mesmo contrato do adaptador OpenAI:
/// streaming token a token, loop de ferramentas, rastreamento e usage por rodada.
/// </summary>
public class AnthropicCompatibleClient : IAiProtocolClient
{
    /// <summary>Teto de saida por rodada (respostas de chat, nao documentos longos); o mesmo dos demais provedores.</summary>
    public const int MaxOutputTokens = AiLimits.MaxOutputTokens;

    /// <summary>Texto devolvido quando o modelo recusa responder (stop_reason "refusal").</summary>
    public const string RefusalMessage = "Não posso ajudar com esse pedido.";

    public AiApiFormat Format => AiApiFormat.AnthropicCompatible;

    // A credencial e usada so durante a chamada: nenhum cliente fica guardado em campo.
    private static AnthropicClient CreateClient(AiConnection connection)
    {
        var client = new AnthropicClient { ApiKey = connection.ApiKey };
        return string.IsNullOrWhiteSpace(connection.BaseUrl)
            ? client
            : new AnthropicClient { ApiKey = connection.ApiKey, BaseUrl = connection.BaseUrl };
    }

    public async Task<string> CompleteAsync(AiChatRequest request, CancellationToken cancellationToken = default)
    {
        var client = CreateClient(request.Connection);
        var (system, messages) = BuildMessages(request.SystemPrompt, request.Messages);
        var trace = request.Trace;
        var executedToolCalls = 0;

        try
        {
            while (true)
            {
                var forceFinalAnswer = request.HasTools && executedToolCalls >= request.MaxToolCalls;
                var parameters = BuildParams(request, system, messages, forceFinalAnswer);
                var round = StartRound(trace, system, messages, request.HasTools, forceFinalAnswer);

                var stopwatch = Stopwatch.StartNew();
                Message? response = null;
                try
                {
                    response = await client.Messages.Create(parameters, cancellationToken);
                    stopwatch.Stop();
                }
                finally
                {
                    await request.OnRound(ToRoundUsage(response?.Usage, stopwatch.ElapsedMilliseconds));
                }

                var text = ResponseText(response.Content);
                var toolUses = response.Content
                    .Select(b => b.TryPickToolUse(out var tu) ? tu : null)
                    .Where(tu => tu != null)
                    .Cast<ToolUseBlock>()
                    .ToList();
                var stopReason = response.StopReason?.Raw() ?? string.Empty;

                if (round != null)
                {
                    round.DurationMs = stopwatch.ElapsedMilliseconds;
                    round.FinishReason = stopReason;
                    round.ResponseText = string.IsNullOrEmpty(text) ? null : text;
                    round.ToolCalls = toolUses.Select(ToTraceToolCall).ToList();
                    round.InputTokens = (int?)response.Usage?.InputTokens;
                    round.OutputTokens = (int?)response.Usage?.OutputTokens;
                }

                if (stopReason == "refusal")
                    return string.IsNullOrWhiteSpace(text) ? RefusalMessage : text;

                if (!request.HasTools || stopReason != "tool_use" || toolUses.Count == 0)
                    return text;

                messages.Add(new AssistantMessageParam { Content = EchoBlocks(response.Content) });

                var results = new List<ContentBlockParam>();
                foreach (var toolUse in toolUses)
                {
                    executedToolCalls++;
                    var toolStopwatch = Stopwatch.StartNew();
                    var result = await ToolExecution.RunAsync(request.ToolExecutor!, ToCall(toolUse.ID, toolUse.Name, InputJson(toolUse.Input)), cancellationToken);
                    toolStopwatch.Stop();

                    var traced = round?.ToolCalls.Find(c => c.Id == toolUse.ID);
                    if (traced != null)
                    {
                        traced.Result = result;
                        traced.DurationMs = toolStopwatch.ElapsedMilliseconds;
                    }

                    results.Add(new ToolResultBlockParam { ToolUseID = toolUse.ID, Content = result });
                }

                messages.Add(new UserMessageParam { Content = results });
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
        var client = CreateClient(request.Connection);
        var (system, messages) = BuildMessages(request.SystemPrompt, request.Messages);
        var executedToolCalls = 0;

        while (true)
        {
            var parameters = BuildParams(request, system, messages, request.HasTools && executedToolCalls >= request.MaxToolCalls);
            var blocks = new SortedDictionary<long, StreamedBlock>();
            string? stopReason = null;
            long? inputTokens = null, outputTokens = null, cachedTokens = null;
            var anyText = false;

            // Usage: entrada no message_start, saida acumulada no message_delta (research R2).
            var stopwatch = Stopwatch.StartNew();
            try
            {
                await foreach (var streamEvent in client.Messages.CreateStreaming(parameters, cancellationToken).WithCancellation(cancellationToken))
                {
                    if (streamEvent.TryPickStart(out var start))
                    {
                        inputTokens = start.Message.Usage.InputTokens;
                        cachedTokens = start.Message.Usage.CacheReadInputTokens;
                        outputTokens = start.Message.Usage.OutputTokens;
                    }
                    else if (streamEvent.TryPickContentBlockStart(out var blockStart))
                    {
                        var block = new StreamedBlock();
                        if (blockStart.ContentBlock.TryPickToolUse(out var tu))
                        {
                            block.Kind = BlockKind.ToolUse;
                            block.ToolId = tu.ID;
                            block.ToolName = tu.Name;
                        }
                        else if (blockStart.ContentBlock.TryPickThinking(out var th))
                        {
                            block.Kind = BlockKind.Thinking;
                            block.Text.Append(th.Thinking);
                            block.Signature = th.Signature;
                        }
                        else if (blockStart.ContentBlock.TryPickRedactedThinking(out var rt))
                        {
                            block.Kind = BlockKind.RedactedThinking;
                            block.Signature = rt.Data;
                        }
                        else if (blockStart.ContentBlock.TryPickText(out var tx))
                        {
                            block.Kind = BlockKind.Text;
                            block.Text.Append(tx.Text);
                        }
                        blocks[blockStart.Index] = block;
                    }
                    else if (streamEvent.TryPickContentBlockDelta(out var delta))
                    {
                        if (!blocks.TryGetValue(delta.Index, out var block))
                            blocks[delta.Index] = block = new StreamedBlock { Kind = BlockKind.Text };

                        if (delta.Delta.TryPickText(out var textDelta))
                        {
                            block.Text.Append(textDelta.Text);
                            if (!string.IsNullOrEmpty(textDelta.Text))
                            {
                                anyText = true;
                                yield return textDelta.Text;
                            }
                        }
                        else if (delta.Delta.TryPickInputJson(out var jsonDelta))
                            block.Text.Append(jsonDelta.PartialJson);
                        else if (delta.Delta.TryPickThinking(out var thinkingDelta))
                            block.Text.Append(thinkingDelta.Thinking);
                        else if (delta.Delta.TryPickSignature(out var signatureDelta))
                            block.Signature = (block.Signature ?? string.Empty) + signatureDelta.Signature;
                    }
                    else if (streamEvent.TryPickDelta(out var messageDelta))
                    {
                        stopReason = messageDelta.Delta.StopReason?.Raw();
                        outputTokens = messageDelta.Usage.OutputTokens;
                        if (messageDelta.Usage.InputTokens is { } deltaInput)
                            inputTokens = deltaInput;
                    }
                }
            }
            finally
            {
                await request.OnRound(new AiRoundUsage
                {
                    InputTokens = (int?)inputTokens,
                    OutputTokens = (int?)outputTokens,
                    CachedInputTokens = (int?)cachedTokens,
                    DurationMs = stopwatch.ElapsedMilliseconds
                });
            }

            if (stopReason == "refusal")
            {
                if (!anyText)
                    yield return RefusalMessage;
                break;
            }

            var toolBlocks = blocks.Values.Where(b => b.Kind == BlockKind.ToolUse && !string.IsNullOrEmpty(b.ToolName)).ToList();
            if (!request.HasTools || stopReason != "tool_use" || toolBlocks.Count == 0)
                break;

            messages.Add(new AssistantMessageParam { Content = EchoStreamed(blocks.Values) });

            var results = new List<ContentBlockParam>();
            foreach (var block in toolBlocks)
            {
                executedToolCalls++;
                var argumentsJson = block.Text.Length > 0 ? block.Text.ToString() : "{}";
                var result = await ToolExecution.RunAsync(request.ToolExecutor!, ToCall(block.ToolId!, block.ToolName!, argumentsJson), cancellationToken);
                results.Add(new ToolResultBlockParam { ToolUseID = block.ToolId!, Content = result });
            }

            messages.Add(new UserMessageParam { Content = results });
        }
    }

    public async Task<AiConnectionCheckResult> TestAsync(
        AiConnection connection, bool withTools, Func<AiRoundUsage, Task> onRound, CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();
        Usage? usage = null;
        try
        {
            var client = CreateClient(connection);
            var parameters = new MessageCreateParams
            {
                Model = connection.Model,
                MaxTokens = 64,
                Messages = [new UserMessageParam { Content = TestTool.Prompt }],
                Tools = withTools ? [ToTool(new ChatToolDefinition { Name = TestTool.Name, Description = TestTool.Description, ParametersJsonSchema = TestTool.Schema })] : null
            };
            var response = await client.Messages.Create(parameters, cancellationToken);
            usage = response.Usage;
            return new AiConnectionCheckResult { Success = true, Message = $"Conexão bem-sucedida com {connection.Model}." };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new AiConnectionCheckResult { Success = false, Message = AiErrorMessages.From(ex, withTools) };
        }
        finally
        {
            await onRound(ToRoundUsage(usage, stopwatch.ElapsedMilliseconds));
        }
    }

    // ---------- Montagem da requisicao ----------

    private static MessageCreateParams BuildParams(
        AiChatRequest request, string system, List<MessageParam> messages, bool forceFinalAnswer)
    {
        var connection = request.Connection;
        return new MessageCreateParams
        {
            Model = connection.Model,
            MaxTokens = MaxOutputTokens,
            System = system,
            Messages = messages.ToList(),
            Tools = request.HasTools ? request.Tools!.Select(ToTool).ToList() : null,
            // Ao atingir o limite, a rodada segue com as ferramentas declaradas (o historico tem tool_use),
            // mas proibidas: o modelo tem de responder com texto.
            ToolChoice = request.HasTools && forceFinalAnswer ? new ToolChoiceNone() : null,
            // Respostas de atendimento: esforco baixo no Claude oficial. Endpoints compativeis (Qwen)
            // podem nao conhecer output_config, entao so vai para a API da Anthropic.
            OutputConfig = connection.IsOfficialClaude ? new OutputConfig { Effort = Effort.Low } : null
        };
    }

    private static ToolUnion ToTool(ChatToolDefinition definition)
    {
        var properties = new Dictionary<string, JsonElement>();
        List<string>? required = null;

        using var schema = JsonDocument.Parse(string.IsNullOrWhiteSpace(definition.ParametersJsonSchema) ? "{}" : definition.ParametersJsonSchema);
        if (schema.RootElement.TryGetProperty("properties", out var props) && props.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in props.EnumerateObject())
                properties[prop.Name] = prop.Value.Clone();
        }
        if (schema.RootElement.TryGetProperty("required", out var req) && req.ValueKind == JsonValueKind.Array)
            required = req.EnumerateArray().Select(e => e.GetString() ?? string.Empty).Where(s => s.Length > 0).ToList();

        return new Tool
        {
            Name = definition.Name,
            Description = definition.Description,
            InputSchema = new() { Properties = properties, Required = required }
        };
    }

    /// <summary>
    /// A Messages API nao tem papel "system" no meio da conversa: o contexto da base (mensagem de
    /// sistema do ChatService) vai para o fim do system prompt. Turnos seguidos do mesmo papel sao unidos.
    /// </summary>
    internal static (string System, List<MessageParam> Messages) BuildMessages(string systemPrompt, List<ChatCompletionMessage> source)
    {
        var system = new StringBuilder(systemPrompt);
        var turns = new List<(string Role, StringBuilder Text)>();

        foreach (var msg in source)
        {
            if (msg.Role == "system")
            {
                system.Append("\n\n").Append(msg.Content);
                continue;
            }

            if (msg.Role != "user" && msg.Role != "assistant") continue;
            if (string.IsNullOrWhiteSpace(msg.Content)) continue;

            if (turns.Count > 0 && turns[^1].Role == msg.Role)
                turns[^1].Text.Append("\n\n").Append(msg.Content);
            else
                turns.Add((msg.Role, new StringBuilder(msg.Content)));
        }

        // A conversa precisa comecar pelo usuario.
        while (turns.Count > 0 && turns[0].Role == "assistant")
            turns.RemoveAt(0);

        var messages = turns
            .Select(t => t.Role == "user"
                ? (MessageParam)new UserMessageParam { Content = t.Text.ToString() }
                : new AssistantMessageParam { Content = t.Text.ToString() })
            .ToList();

        return (system.ToString(), messages);
    }

    /// <summary>Reconstroi os blocos da resposta como parametros (sem .ToParam() no SDK C#).</summary>
    private static List<ContentBlockParam> EchoBlocks(IReadOnlyList<ContentBlock> content)
    {
        var blocks = new List<ContentBlockParam>();
        foreach (var block in content)
        {
            if (block.TryPickText(out var text))
            {
                if (!string.IsNullOrEmpty(text.Text))
                    blocks.Add(new TextBlockParam { Text = text.Text });
            }
            else if (block.TryPickThinking(out var thinking))
                // A assinatura volta intacta: a API recusa blocos de raciocinio alterados.
                blocks.Add(new ThinkingBlockParam { Thinking = thinking.Thinking, Signature = thinking.Signature });
            else if (block.TryPickRedactedThinking(out var redacted))
                blocks.Add(new RedactedThinkingBlockParam { Data = redacted.Data });
            else if (block.TryPickToolUse(out var toolUse))
                blocks.Add(new ToolUseBlockParam { ID = toolUse.ID, Name = toolUse.Name, Input = toolUse.Input });
        }
        return blocks;
    }

    private static List<ContentBlockParam> EchoStreamed(IEnumerable<StreamedBlock> streamed)
    {
        var blocks = new List<ContentBlockParam>();
        foreach (var block in streamed)
        {
            switch (block.Kind)
            {
                case BlockKind.Text when block.Text.Length > 0:
                    blocks.Add(new TextBlockParam { Text = block.Text.ToString() });
                    break;
                case BlockKind.Thinking:
                    blocks.Add(new ThinkingBlockParam { Thinking = block.Text.ToString(), Signature = block.Signature ?? string.Empty });
                    break;
                case BlockKind.RedactedThinking:
                    blocks.Add(new RedactedThinkingBlockParam { Data = block.Signature ?? string.Empty });
                    break;
                case BlockKind.ToolUse when !string.IsNullOrEmpty(block.ToolName):
                    blocks.Add(new ToolUseBlockParam { ID = block.ToolId!, Name = block.ToolName!, Input = ParseInput(block.Text.ToString()) });
                    break;
            }
        }
        return blocks;
    }

    private static Dictionary<string, JsonElement> ParseInput(string json)
    {
        var input = new Dictionary<string, JsonElement>();
        if (string.IsNullOrWhiteSpace(json)) return input;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind == JsonValueKind.Object)
                foreach (var prop in doc.RootElement.EnumerateObject())
                    input[prop.Name] = prop.Value.Clone();
        }
        catch (JsonException)
        {
            // Entrada truncada: segue vazia; a ferramenta devolve o erro ao modelo.
        }
        return input;
    }

    private static string InputJson(IReadOnlyDictionary<string, JsonElement> input) => JsonSerializer.Serialize(input);

    private static AvaChatToolCall ToCall(string id, string name, string argumentsJson) => new()
    {
        Id = id,
        Name = name,
        ArgumentsJson = argumentsJson
    };

    private static string ResponseText(IReadOnlyList<ContentBlock> content) =>
        string.Concat(content.Select(b => b.TryPickText(out var t) ? t.Text : string.Empty));

    private static AiRoundUsage ToRoundUsage(Usage? usage, long durationMs) => new()
    {
        InputTokens = (int?)usage?.InputTokens,
        OutputTokens = (int?)usage?.OutputTokens,
        CachedInputTokens = (int?)usage?.CacheReadInputTokens,
        DurationMs = durationMs
    };

    // ---------- Rastreamento ----------

    private static ChatTraceRound? StartRound(
        ChatCompletionTrace? trace, string system, List<MessageParam> messages, bool toolsOffered, bool toolChoiceNone)
    {
        if (trace == null) return null;

        var traced = new List<ChatTraceMessage> { new() { Role = "system", Content = system } };
        traced.AddRange(messages.Select(ToTraceMessage));

        var round = new ChatTraceRound
        {
            Number = trace.Rounds.Count + 1,
            Messages = traced,
            ToolsOffered = toolsOffered,
            ToolChoiceNone = toolChoiceNone
        };
        trace.Rounds.Add(round);
        return round;
    }

    private static ChatTraceMessage ToTraceMessage(MessageParam message)
    {
        var role = message.Role.Raw() == "assistant" ? "assistant" : "user";
        if (message.Content.TryPickString(out var text))
            return new ChatTraceMessage { Role = role, Content = text };

        var content = new StringBuilder();
        List<ChatTraceToolCall>? toolCalls = null;
        string? toolCallId = null;

        if (message.Content.TryPickContentBlockParams(out var blocks))
        {
            foreach (var block in blocks)
            {
                if (block.TryPickText(out var t))
                    content.Append(t.Text);
                else if (block.TryPickToolUse(out var tu))
                    (toolCalls ??= new()).Add(new ChatTraceToolCall { Id = tu.ID, Name = tu.Name, ArgumentsJson = InputJson(tu.Input) });
                else if (block.TryPickToolResult(out var tr))
                {
                    toolCallId = tr.ToolUseID;
                    if (tr.Content != null && tr.Content.TryPickString(out var resultText))
                        content.Append(resultText);
                }
            }
        }

        return new ChatTraceMessage
        {
            Role = toolCallId != null ? "tool" : role,
            Content = content.ToString(),
            ToolCalls = toolCalls,
            ToolCallId = toolCallId
        };
    }

    private static ChatTraceToolCall ToTraceToolCall(ToolUseBlock toolUse) => new()
    {
        Id = toolUse.ID,
        Name = toolUse.Name,
        ArgumentsJson = InputJson(toolUse.Input)
    };

    private enum BlockKind { Text, Thinking, RedactedThinking, ToolUse }

    private sealed class StreamedBlock
    {
        public BlockKind Kind { get; set; }
        public StringBuilder Text { get; } = new();
        public string? Signature { get; set; }
        public string? ToolId { get; set; }
        public string? ToolName { get; set; }
    }
}
