using AvaBot.Infra.Repository;
using AvaBot.Infra.Interfaces.Repository;
using System.Runtime.CompilerServices;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.AppServices;
using Microsoft.Extensions.Logging;

namespace AvaBot.Infra.AppServices;

/// <summary>
/// Roteador de IA dos agentes (feature 027, research R1). A cada chamada:
/// <list type="number">
/// <item>resolve a conexao do agente (modelos da AvaBot ou proprios);</item>
/// <item>no modo AvaBot, confere o saldo do mes antes da primeira rodada (research R5);</item>
/// <item>delega ao adaptador do formato (OpenAI-compatible ou Anthropic-compatible);</item>
/// <item>a cada rodada, registra o consumo (feature 026) e, no modo AvaBot, debita a cota.</item>
/// </list>
/// </summary>
public class AiService : IAiService
{
    private readonly IAiConnectionResolver _resolver;
    private readonly IReadOnlyDictionary<AiApiFormat, IAiProtocolClient> _clients;
    private readonly ITokenQuotaService _quota;
    private readonly IAiUsageRecorder<AiUsageRecord> _usageRecorder;
    private readonly ILogger<AiService> _logger;
    private readonly IAgentDailyUsageRepository? _dailyUsage;

    public AiService(
        IAiConnectionResolver resolver,
        IEnumerable<IAiProtocolClient> clients,
        ITokenQuotaService quota,
        IAiUsageRecorder<AiUsageRecord> usageRecorder,
        ILogger<AiService> logger,
        IAgentDailyUsageRepository? dailyUsage = null)
    {
        _dailyUsage = dailyUsage;
        _resolver = resolver;
        _clients = clients.ToDictionary(c => c.Format);
        _quota = quota;
        _usageRecorder = usageRecorder;
        _logger = logger;
    }

    /// <summary>Tipos de uso que consomem a cota dos modelos da AvaBot (FR-016/FR-021).</summary>
    public static bool IsMetered(AiUsageType type) =>
        type is AiUsageType.Chat or AiUsageType.SearchRewrite or AiUsageType.AgentTest;

    public async Task<string> ChatCompletionAsync(
        long agentId, AiUsageContext usage, string systemPrompt, List<ChatCompletionMessage> messages,
        CancellationToken cancellationToken = default, ChatCompletionTrace? trace = null)
    {
        var (client, request) = await PrepareAsync(agentId, usage, systemPrompt, messages, null, null, 0, trace, cancellationToken);
        return await client.CompleteAsync(request, cancellationToken);
    }

    public async Task<string> ChatCompletionWithToolsAsync(
        long agentId, AiUsageContext usage, string systemPrompt, List<ChatCompletionMessage> messages,
        IReadOnlyList<ChatToolDefinition> tools, Func<ChatToolCall, CancellationToken, Task<string>> toolExecutor, int maxToolCalls,
        CancellationToken cancellationToken = default, ChatCompletionTrace? trace = null)
    {
        var (client, request) = await PrepareAsync(agentId, usage, systemPrompt, messages, tools, toolExecutor, maxToolCalls, trace, cancellationToken);
        return await client.CompleteAsync(request, cancellationToken);
    }

    public async IAsyncEnumerable<string> StreamChatCompletionAsync(
        long agentId, AiUsageContext usage, string systemPrompt, List<ChatCompletionMessage> messages,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var (client, request) = await PrepareAsync(agentId, usage, systemPrompt, messages, null, null, 0, null, cancellationToken);
        await foreach (var token in client.StreamAsync(request, cancellationToken).WithCancellation(cancellationToken))
            yield return token;
    }

    public async IAsyncEnumerable<string> StreamChatCompletionWithToolsAsync(
        long agentId, AiUsageContext usage, string systemPrompt, List<ChatCompletionMessage> messages,
        IReadOnlyList<ChatToolDefinition> tools, Func<ChatToolCall, CancellationToken, Task<string>> toolExecutor, int maxToolCalls,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var (client, request) = await PrepareAsync(agentId, usage, systemPrompt, messages, tools, toolExecutor, maxToolCalls, null, cancellationToken);
        await foreach (var token in client.StreamAsync(request, cancellationToken).WithCancellation(cancellationToken))
            yield return token;
    }

    public async Task<AiConnectionCheckResult> TestConnectionAsync(
        long agentId, AiConnection connection, bool withTools, CancellationToken cancellationToken = default)
    {
        // FR-010: o teste nunca passa pela cota; o consumo fica registrado como teste do agente.
        var usage = new AiUsageContext { Type = AiUsageType.AgentTest, Channel = AiUsageChannel.Panel };
        return await ClientFor(connection).TestAsync(
            connection,
            withTools,
            round =>
            {
                Record(agentId, usage, connection, round);
                return Task.CompletedTask;
            },
            cancellationToken);
    }

    private async Task<(IAiProtocolClient Client, AiChatRequest Request)> PrepareAsync(
        long agentId, AiUsageContext usage, string systemPrompt, List<ChatCompletionMessage> messages,
        IReadOnlyList<ChatToolDefinition>? tools, Func<ChatToolCall, CancellationToken, Task<string>>? toolExecutor,
        int maxToolCalls, ChatCompletionTrace? trace, CancellationToken cancellationToken)
    {
        var connection = await _resolver.ResolveAsync(agentId);
        var metered = connection.Mode == AiMode.AvaBot && IsMetered(usage.Type);

        // Sem saldo, o provedor nem e chamado (FR-017).
        if (metered)
            await _quota.EnsureAvailableAsync(agentId, cancellationToken);

        if (trace != null)
        {
            trace.Provider = connection.Provider.ToKey();
            trace.Model = connection.Model;
        }

        var request = new AiChatRequest
        {
            Connection = connection,
            SystemPrompt = systemPrompt,
            Messages = messages,
            Tools = tools,
            ToolExecutor = toolExecutor,
            MaxToolCalls = maxToolCalls,
            Trace = trace,
            OnRound = async round =>
            {
                Record(agentId, usage, connection, round);
                // Debito imediato: a proxima mensagem ja ve o saldo novo (SC-004). Nunca lanca.
                var tokens = AiUsageMapper.BillableTokens(round);
                if (metered && tokens > 0)
                    await _quota.DebitAsync(agentId, tokens);
                // Feature 040 (US4): consumo do canal publico no dia, em qualquer modo (inclusive chave propria).
                if (tokens > 0 && IsMetered(usage.Type) && AiUsageChannelNames.IsPublic(usage.Channel))
                    await AddPublicTokensAsync(agentId, tokens);
            }
        };

        return (ClientFor(connection), request);
    }

    private async Task AddPublicTokensAsync(long agentId, long tokens)
    {
        if (_dailyUsage == null)
            return;
        try
        {
            await _dailyUsage.AddPublicTokensAsync(agentId, BrasiliaDay.For(DateTime.UtcNow), tokens);
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Consumo publico do dia nao gravado (agentId={AgentId}): {Error}", agentId, ex.GetType().Name);
        }
    }

    private IAiProtocolClient ClientFor(AiConnection connection) =>
        _clients.TryGetValue(connection.Format, out var client)
            ? client
            : throw new InvalidOperationException($"Sem adaptador para o formato {connection.Format}.");

    // Feature 026: o registro de consumo nunca derruba nem atrasa a consulta. O log nao leva texto.
    private void Record(long agentId, AiUsageContext usage, AiConnection connection, AiRoundUsage round)
    {
        try
        {
            _usageRecorder.Record(AiUsageMapper.FromRound(agentId, usage, connection, round));
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Consumo de IA nao registrado (agentId={AgentId}): {Error}", agentId, ex.GetType().Name);
        }
    }
}
