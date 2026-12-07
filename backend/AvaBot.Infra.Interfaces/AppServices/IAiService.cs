namespace AvaBot.Infra.Interfaces.AppServices;

/// <summary>
/// Servico de IA dos agentes (feature 027; antes IOpenAIService). Resolve a conexao do agente (modelos
/// da AvaBot ou proprios), aplica a cota mensal e registra o consumo de cada rodada.
/// O modelo vem da conexao resolvida; quem chama nao escolhe modelo.
/// </summary>
public interface IAiService
{
    Task<string> ChatCompletionAsync(long agentId, AiUsageContext usage, string systemPrompt, List<ChatCompletionMessage> messages, CancellationToken cancellationToken = default, ChatCompletionTrace? trace = null);
    IAsyncEnumerable<string> StreamChatCompletionAsync(long agentId, AiUsageContext usage, string systemPrompt, List<ChatCompletionMessage> messages, CancellationToken cancellationToken = default);
    IAsyncEnumerable<string> StreamChatCompletionWithToolsAsync(long agentId, AiUsageContext usage, string systemPrompt, List<ChatCompletionMessage> messages, IReadOnlyList<ChatToolDefinition> tools, Func<ChatToolCall, CancellationToken, Task<string>> toolExecutor, int maxToolCalls, CancellationToken cancellationToken = default);
    Task<string> ChatCompletionWithToolsAsync(long agentId, AiUsageContext usage, string systemPrompt, List<ChatCompletionMessage> messages, IReadOnlyList<ChatToolDefinition> tools, Func<ChatToolCall, CancellationToken, Task<string>> toolExecutor, int maxToolCalls, CancellationToken cancellationToken = default, ChatCompletionTrace? trace = null);

    /// <summary>Testa uma conexao sem passar pela cota (FR-010); o consumo entra como teste do agente.</summary>
    Task<AiConnectionCheckResult> TestConnectionAsync(long agentId, AiConnection connection, bool withTools, CancellationToken cancellationToken = default);
}

public class ChatCompletionMessage
{
    public string Role { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
}

public class ChatToolDefinition
{
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string ParametersJsonSchema { get; set; } = string.Empty;
}

public class ChatToolCall
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string ArgumentsJson { get; set; } = string.Empty;
}
