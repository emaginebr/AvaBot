using AvaBot.DTO;

namespace AvaBot.Infra.Interfaces.AppServices;

/// <summary>
/// Adaptador de protocolo (feature 027, research R1): OpenAI-compatible ou Anthropic-compatible.
/// Nao conhece agente nem cota; entrega o usage de cada rodada por <see cref="AiChatRequest.OnRound"/>.
/// </summary>
public interface IAiProtocolClient
{
    AiApiFormat Format { get; }

    /// <summary>Resposta completa; com ferramentas, roda o loop ate a resposta final.</summary>
    Task<string> CompleteAsync(AiChatRequest request, CancellationToken cancellationToken = default);

    /// <summary>Resposta em pedacos; com ferramentas, roda o loop e transmite o texto de cada rodada.</summary>
    IAsyncEnumerable<string> StreamAsync(AiChatRequest request, CancellationToken cancellationToken = default);

    /// <summary>Chamada minima para validar chave, modelo e URL (e ferramentas, se pedido).</summary>
    Task<AiConnectionCheckResult> TestAsync(AiConnection connection, bool withTools, Func<AiRoundUsage, Task> onRound, CancellationToken cancellationToken = default);
}

public sealed class AiChatRequest
{
    public required AiConnection Connection { get; init; }
    public required string SystemPrompt { get; init; }
    public required List<ChatCompletionMessage> Messages { get; init; }
    public IReadOnlyList<ChatToolDefinition>? Tools { get; init; }
    public Func<ChatToolCall, CancellationToken, Task<string>>? ToolExecutor { get; init; }
    public int MaxToolCalls { get; init; }
    public ChatCompletionTrace? Trace { get; init; }
    public required Func<AiRoundUsage, Task> OnRound { get; init; }

    public bool HasTools => Tools is { Count: > 0 } && ToolExecutor != null;
}
