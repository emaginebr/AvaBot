using Xunit;
using Moq;
using AvaBot.Application.Services;
using AvaBot.Domain.Enums;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace AvaBot.Tests.Application.Services;

public class ChatServiceTest
{
    private const long AgentId = 1;
    private const long SessionId = 2;

    private readonly Mock<SearchService> _searchServiceMock;
    private readonly Mock<IKnowledgeChunkRepository> _chunkRepositoryMock;
    private readonly Mock<IAiService> _aiServiceMock;
    private readonly Mock<IChatSessionRepository<ChatSession>> _sessionRepoMock;
    private readonly Mock<IChatMessageRepository<ChatMessage>> _messageRepoMock;
    private readonly Mock<IAgentRepository<Agent>> _agentRepoMock;
    private readonly Mock<IAgentPowerBIConfigRepository<AgentPowerBIConfig>> _configRepoMock;
    private readonly Mock<IPowerBIDatasetRepository<PowerBIDataset>> _datasetRepoMock;
    private readonly Mock<IPowerBIQueryLogRepository<PowerBIQueryLog>> _queryLogRepoMock;
    private readonly Mock<IPowerBIClient> _powerBIClientMock;
    private readonly Mock<ISecretProtector> _secretProtectorMock;
    private readonly IConfiguration _configuration;
    private readonly ChatService _sut;

    public ChatServiceTest()
    {
        _chunkRepositoryMock = new Mock<IKnowledgeChunkRepository>();
        _aiServiceMock = new Mock<IAiService>();
        _searchServiceMock = new Mock<SearchService>(_chunkRepositoryMock.Object);
        _sessionRepoMock = new Mock<IChatSessionRepository<ChatSession>>();
        _messageRepoMock = new Mock<IChatMessageRepository<ChatMessage>>();
        _agentRepoMock = new Mock<IAgentRepository<Agent>>();
        _configRepoMock = new Mock<IAgentPowerBIConfigRepository<AgentPowerBIConfig>>();
        _datasetRepoMock = new Mock<IPowerBIDatasetRepository<PowerBIDataset>>();
        _queryLogRepoMock = new Mock<IPowerBIQueryLogRepository<PowerBIQueryLog>>();
        _powerBIClientMock = new Mock<IPowerBIClient>();
        _secretProtectorMock = new Mock<ISecretProtector>();

        var configData = new Dictionary<string, string?>
        {
            { "Chat:MaxHistoryMessages", "10" },
            { "PowerBI:MaxToolCallsPerMessage", "5" },
            { "PowerBI:MaxRows", "100" },
            { "PowerBI:QueryTimeoutSeconds", "30" }
        };
        _configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(configData)
            .Build();

        // Provider real: o que muda entre os cenarios e a flag do agente e o conteo do repositorio.
        var toolProvider = new PowerBIToolProvider(
            _configRepoMock.Object,
            _datasetRepoMock.Object,
            _queryLogRepoMock.Object,
            _powerBIClientMock.Object,
            _secretProtectorMock.Object,
            _configuration,
            NullLogger<PowerBIToolProvider>.Instance);

        _sut = new ChatService(
            _searchServiceMock.Object,
            _aiServiceMock.Object,
            _sessionRepoMock.Object,
            _messageRepoMock.Object,
            _agentRepoMock.Object,
            toolProvider,
            _configuration,
            NullLogger<ChatService>.Instance);
    }

    [Fact]
    public async Task CreateSessionAsync_ShouldCreateSession_WithCorrectProperties()
    {
        // Arrange
        _sessionRepoMock.Setup(r => r.CreateAsync(It.IsAny<ChatSession>()))
            .ReturnsAsync((ChatSession s) => s);

        // Act
        var result = await _sut.CreateSessionAsync(1, "John", "john@test.com", "123456");

        // Assert
        Assert.Equal(1, result.AgentId);
        Assert.Equal("John", result.UserName);
        Assert.Equal("john@test.com", result.UserEmail);
        Assert.Equal("123456", result.UserPhone);
        _sessionRepoMock.Verify(r => r.CreateAsync(It.IsAny<ChatSession>()), Times.Once);
    }

    [Fact]
    public async Task SaveMessageAsync_ShouldCreateMessage_WithCorrectSenderType()
    {
        // Arrange
        _messageRepoMock.Setup(r => r.CreateAsync(It.IsAny<ChatMessage>()))
            .ReturnsAsync((ChatMessage m) => m);

        // Act
        var result = await _sut.SaveMessageAsync(1, SenderType.User, "Hello");

        // Assert
        Assert.Equal(1, result.ChatSessionId);
        Assert.Equal(SenderType.User, result.SenderType);
        Assert.Equal("Hello", result.Content);
    }

    [Fact]
    public async Task EndSessionAsync_ShouldSetEndedAt_WhenSessionExists()
    {
        // Arrange
        var session = new ChatSession { ChatSessionId = 1, EndedAt = null };
        _sessionRepoMock.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(session);
        _sessionRepoMock.Setup(r => r.UpdateAsync(It.IsAny<ChatSession>()))
            .ReturnsAsync((ChatSession s) => s);

        // Act
        await _sut.EndSessionAsync(1);

        // Assert
        Assert.NotNull(session.EndedAt);
        _sessionRepoMock.Verify(r => r.UpdateAsync(It.Is<ChatSession>(s => s.EndedAt != null)), Times.Once);
    }

    [Fact]
    public async Task EndSessionAsync_ShouldDoNothing_WhenSessionNotFound()
    {
        // Arrange
        _sessionRepoMock.Setup(r => r.GetByIdAsync(999)).ReturnsAsync((ChatSession?)null);

        // Act
        await _sut.EndSessionAsync(999);

        // Assert
        _sessionRepoMock.Verify(r => r.UpdateAsync(It.IsAny<ChatSession>()), Times.Never);
    }

    [Fact]
    public async Task ProcessMessageAsync_ShouldUseStreamWithoutTools_WhenPowerBIIsDisabled()
    {
        // Arrange
        ArrangeChatPipeline();
        _agentRepoMock.Setup(r => r.GetByIdAsync(AgentId))
            .ReturnsAsync(new Agent { AgentId = AgentId, PowerBIEnabled = false });

        _aiServiceMock
            .Setup(o => o.StreamChatCompletionAsync(
                AgentId, It.IsAny<AiUsageContext>(), It.IsAny<string>(), It.IsAny<List<ChatCompletionMessage>>(), It.IsAny<CancellationToken>()))
            .Returns(NoTokens);

        // Act
        await ConsumeAsync(_sut.ProcessMessageAsync(AgentId, SessionId, "Prompt", "Quanto exportamos?", AiUsageChannel.Web));

        // Assert (SC-005: sem a flag, o caminho executado e o atual)
        _aiServiceMock.Verify(o => o.StreamChatCompletionAsync(
            AgentId, It.IsAny<AiUsageContext>(), It.IsAny<string>(), It.IsAny<List<ChatCompletionMessage>>(), It.IsAny<CancellationToken>()), Times.Once);
        _aiServiceMock.Verify(o => o.StreamChatCompletionWithToolsAsync(
            It.IsAny<long>(), It.IsAny<AiUsageContext>(), It.IsAny<string>(), It.IsAny<List<ChatCompletionMessage>>(),
            It.IsAny<IReadOnlyList<ChatToolDefinition>>(), It.IsAny<Func<ChatToolCall, CancellationToken, Task<string>>>(),
            It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ProcessMessageAsync_ShouldUseStreamWithToolsAndPowerBIPrompt_WhenPowerBIIsEnabled()
    {
        // Arrange
        ArrangeChatPipeline();
        ArrangeAgentWithUsableDataset();

        string? capturedPrompt = null;
        long capturedAgentId = 0;

        _aiServiceMock
            .Setup(o => o.StreamChatCompletionWithToolsAsync(
                AgentId, It.IsAny<AiUsageContext>(), It.IsAny<string>(), It.IsAny<List<ChatCompletionMessage>>(),
                It.IsAny<IReadOnlyList<ChatToolDefinition>>(), It.IsAny<Func<ChatToolCall, CancellationToken, Task<string>>>(),
                It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .Returns((long agentId, AiUsageContext _, string systemPrompt, List<ChatCompletionMessage> messages,
                IReadOnlyList<ChatToolDefinition> tools, Func<ChatToolCall, CancellationToken, Task<string>> executor,
                int maxToolCalls, CancellationToken token) =>
            {
                capturedAgentId = agentId;
                capturedPrompt = systemPrompt;
                Assert.Equal(2, tools.Count);
                // D3/014: o teto do loop precisa caber o orcamento BI (5) mais a leitura de schema (1).
                Assert.Equal(6, maxToolCalls);
                return NoTokens();
            });

        // Act
        await ConsumeAsync(_sut.ProcessMessageAsync(AgentId, SessionId, "Prompt", "Quanto exportamos de tilapia em 2025?", AiUsageChannel.Web));

        // Assert
        _aiServiceMock.Verify(o => o.StreamChatCompletionAsync(
            It.IsAny<long>(), It.IsAny<AiUsageContext>(), It.IsAny<string>(), It.IsAny<List<ChatCompletionMessage>>(), It.IsAny<CancellationToken>()), Times.Never);

        Assert.Equal(AgentId, capturedAgentId);

        Assert.NotNull(capturedPrompt);
        Assert.Contains(PowerBIToolset.PromptAddendum, capturedPrompt);
        Assert.Contains("DADOS DO POWER BI", capturedPrompt);
        Assert.Contains("ou nos dados retornados pelas ferramentas", capturedPrompt);
    }

    // ---------- Teste de agente: rastreamento (feature 015) ----------

    private void SetupToolCompletion(Func<ChatCompletionTrace?, string> behavior)
    {
        _aiServiceMock
            .Setup(o => o.ChatCompletionWithToolsAsync(
                AgentId, It.IsAny<AiUsageContext>(), It.IsAny<string>(), It.IsAny<List<ChatCompletionMessage>>(),
                It.IsAny<IReadOnlyList<ChatToolDefinition>>(), It.IsAny<Func<ChatToolCall, CancellationToken, Task<string>>>(),
                It.IsAny<int>(), It.IsAny<CancellationToken>(), It.IsAny<ChatCompletionTrace?>()))
            .ReturnsAsync((long _, AiUsageContext _, string _, List<ChatCompletionMessage> _,
                IReadOnlyList<ChatToolDefinition> _, Func<ChatToolCall, CancellationToken, Task<string>> _,
                int _, CancellationToken _, ChatCompletionTrace? trace) => behavior(trace));
    }

    private static void AddRound(ChatCompletionTrace trace, string finishReason, ChatTraceToolCall? call = null)
    {
        var round = new ChatTraceRound
        {
            Number = trace.Rounds.Count + 1,
            Messages = new List<ChatTraceMessage>
            {
                new() { Role = "system", Content = "prompt" },
                new() { Role = "user", Content = "pergunta" }
            },
            ToolsOffered = true,
            FinishReason = finishReason,
            InputTokens = 100,
            OutputTokens = 10,
            DurationMs = 50
        };

        if (call != null)
            round.ToolCalls.Add(call);

        trace.Rounds.Add(round);
    }

    [Fact]
    public async Task TestMessageAsync_ShouldReturnMappedTraceAndPowerBIMetadata_WhenToolsetExists()
    {
        // Arrange
        ArrangeChatPipeline();
        ArrangeAgentWithUsableDataset();

        SetupToolCompletion(trace =>
        {
            Assert.NotNull(trace);
            // Feature 027: o AiService preenche o modelo efetivo no trace; o resultado o repassa.
            trace!.Model = "qwen-plus";
            AddRound(trace!, "tool_calls", new ChatTraceToolCall
            {
                Id = "call_1",
                Name = PowerBIToolset.QueryToolName,
                ArgumentsJson = "{\"dax\":\"EVALUATE 'T'\"}",
                Result = "{\"rows\":[]}",
                DurationMs = 20
            });
            AddRound(trace!, "stop");
            trace!.Rounds[^1].ResponseText = "resposta";
            return "resposta";
        });

        // Act
        var result = await _sut.TestMessageAsync(AgentId, "Prompt", "Quanto exportamos?", AiUsageChannel.Panel);

        // Assert
        Assert.Equal("resposta", result.AssistantResponse);
        Assert.Equal("qwen-plus", result.ChatModel);
        Assert.True(result.PowerBIAvailable);
        Assert.Equal(new[] { "Comercio Internacional" }, result.PowerBIDatasets);
        Assert.Equal(5, result.MaxQueryAttempts);
        Assert.Null(result.Trace.Error);
        Assert.Equal(2, result.Trace.Rounds.Count);

        var first = result.Trace.Rounds[0];
        Assert.Equal(1, first.Number);
        Assert.Equal("tool_calls", first.FinishReason);
        Assert.Equal(100, first.InputTokens);
        Assert.Equal(new[] { "system", "user" }, first.Messages.Select(m => m.Role));
        var call = Assert.Single(first.ToolCalls);
        Assert.Equal("{\"dax\":\"EVALUATE 'T'\"}", call.ArgumentsJson);
        Assert.Equal("{\"rows\":[]}", call.Result);
        Assert.Equal(20, call.DurationMs);
    }

    [Fact]
    public async Task TestMessageAsync_ShouldIncludeTodayInTheSystemPrompt()
    {
        // Arrange: sem a data o modelo calcula "ultimos N anos" a partir do ano do treinamento (015)
        ArrangeChatPipeline();
        _agentRepoMock.Setup(r => r.GetByIdAsync(AgentId))
            .ReturnsAsync(new Agent { AgentId = AgentId, PowerBIEnabled = false });

        _aiServiceMock
            .Setup(o => o.ChatCompletionAsync(
                AgentId, It.IsAny<AiUsageContext>(), It.IsAny<string>(), It.IsAny<List<ChatCompletionMessage>>(),
                It.IsAny<CancellationToken>(), It.IsAny<ChatCompletionTrace?>()))
            .ReturnsAsync("ok");

        // Act
        var result = await _sut.TestMessageAsync(AgentId, "Prompt", "Oi", AiUsageChannel.Panel);

        // Assert
        Assert.Contains($"DATA DE HOJE: {DateTime.Now:yyyy-MM-dd}", result.SystemPrompt);
    }

    [Fact]
    public async Task TestMessageAsync_ShouldReportNoPowerBI_WhenAgentHasNoTools()
    {
        // Arrange
        ArrangeChatPipeline();
        _agentRepoMock.Setup(r => r.GetByIdAsync(AgentId))
            .ReturnsAsync(new Agent { AgentId = AgentId, PowerBIEnabled = false });

        _aiServiceMock
            .Setup(o => o.ChatCompletionAsync(
                AgentId, It.IsAny<AiUsageContext>(), It.IsAny<string>(), It.IsAny<List<ChatCompletionMessage>>(),
                It.IsAny<CancellationToken>(), It.IsAny<ChatCompletionTrace?>()))
            .ReturnsAsync((long _, AiUsageContext _, string _, List<ChatCompletionMessage> _, CancellationToken _, ChatCompletionTrace? trace) =>
            {
                AddRound(trace!, "stop");
                return "ok";
            });

        // Act
        var result = await _sut.TestMessageAsync(AgentId, "Prompt", "Oi", AiUsageChannel.Panel);

        // Assert
        Assert.False(result.PowerBIAvailable);
        Assert.Empty(result.PowerBIDatasets);
        Assert.Null(result.MaxQueryAttempts);
        Assert.Single(result.Trace.Rounds);
    }

    [Fact]
    public async Task TestMessageAsync_ShouldThrowWithPartialResult_WhenModelFailsAfterARound()
    {
        // Arrange
        ArrangeChatPipeline();
        ArrangeAgentWithUsableDataset();

        SetupToolCompletion(trace =>
        {
            AddRound(trace!, "tool_calls");
            throw new InvalidOperationException("rate limit da OpenAI");
        });

        // Act
        var ex = await Assert.ThrowsAsync<AgentTestFailedException>(
            () => _sut.TestMessageAsync(AgentId, "Prompt", "Quanto exportamos?", AiUsageChannel.Panel));

        // Assert (research R5)
        Assert.Equal("rate limit da OpenAI", ex.Message);
        Assert.Equal(string.Empty, ex.PartialResult.AssistantResponse);
        Assert.Equal("rate limit da OpenAI", ex.PartialResult.Trace.Error);
        Assert.Single(ex.PartialResult.Trace.Rounds);
    }

    [Fact]
    public async Task TestMessageAsync_ShouldRethrowOriginal_WhenModelFailsBeforeAnyRound()
    {
        // Arrange: falha antes da primeira chamada (ex.: agente com modelos proprios sem chave)
        ArrangeChatPipeline();
        ArrangeAgentWithUsableDataset();

        SetupToolCompletion(_ => throw new MissingAiKeyException());

        // Act & Assert
        var ex = await Assert.ThrowsAsync<MissingAiKeyException>(
            () => _sut.TestMessageAsync(AgentId, "Prompt", "Quanto exportamos?", AiUsageChannel.Panel));
        Assert.Equal(MissingAiKeyException.DefaultMessage, ex.Message);
    }

    // ---------- IA indisponivel (feature 027) ----------

    [Fact]
    public async Task TestMessageAsync_ShouldPropagateQuotaExceeded_InsteadOfAgentTestFailed_WhenARoundWasTraced()
    {
        // Arrange: mesmo com rodada registrada, sem saldo nao vira falha de teste com parcial
        ArrangeChatPipeline();
        ArrangeAgentWithUsableDataset();

        SetupToolCompletion(trace =>
        {
            AddRound(trace!, "tool_calls");
            throw new TokenQuotaExceededException(AgentId);
        });

        // Act & Assert
        var ex = await Assert.ThrowsAsync<TokenQuotaExceededException>(
            () => _sut.TestMessageAsync(AgentId, "Prompt", "Quanto exportamos?", AiUsageChannel.Panel));
        Assert.True(AiServiceUnavailable.Is(ex));
    }

    [Fact]
    public async Task ProcessMessageAsync_ShouldPropagateQuotaExceeded_WhenTheSearchRewriteHasNoBalance()
    {
        // Arrange: a reescrita nao pode cair no plano B quando a IA esta indisponivel
        ArrangeChatPipeline();
        _messageRepoMock.Setup(r => r.GetRecentBySessionIdAsync(SessionId, 10)).ReturnsAsync(FollowUpConversation());
        CaptureStreamedMessages();
        _aiServiceMock
            .Setup(o => o.ChatCompletionAsync(
                AgentId, It.IsAny<AiUsageContext>(), ChatService.SearchRewritePrompt, It.IsAny<List<ChatCompletionMessage>>(),
                It.IsAny<CancellationToken>(), It.IsAny<ChatCompletionTrace?>()))
            .ThrowsAsync(new TokenQuotaExceededException(AgentId));

        // Act & Assert
        await Assert.ThrowsAsync<TokenQuotaExceededException>(
            () => ConsumeAsync(_sut.ProcessMessageAsync(AgentId, SessionId, "Prompt", "Quais são?", AiUsageChannel.Web)));
        _chunkRepositoryMock.Verify(e => e.TextSearchAsync(It.IsAny<long>(), It.IsAny<string>(), It.IsAny<int>()), Times.Never);
        _aiServiceMock.Verify(o => o.StreamChatCompletionAsync(
            It.IsAny<long>(), It.IsAny<AiUsageContext>(), It.IsAny<string>(), It.IsAny<List<ChatCompletionMessage>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task TestMessageAsync_ShouldPropagateQuotaExceeded_WhenTheSearchRewriteHasNoBalance()
    {
        // Arrange
        ArrangeChatPipeline();
        _agentRepoMock.Setup(r => r.GetByIdAsync(AgentId))
            .ReturnsAsync(new Agent { AgentId = AgentId, PowerBIEnabled = false });
        _aiServiceMock
            .Setup(o => o.ChatCompletionAsync(
                AgentId, It.IsAny<AiUsageContext>(), ChatService.SearchRewritePrompt, It.IsAny<List<ChatCompletionMessage>>(),
                It.IsAny<CancellationToken>(), It.IsAny<ChatCompletionTrace?>()))
            .ThrowsAsync(new TokenQuotaExceededException(AgentId));
        var history = new List<AgentTestMessageInfo>
        {
            new() { Role = "user", Content = "Quem é presidente" },
            new() { Role = "assistant", Content = "Eduardo Lobo." }
        };

        // Act & Assert
        await Assert.ThrowsAsync<TokenQuotaExceededException>(
            () => _sut.TestMessageAsync(AgentId, "Prompt", "Quais são?", AiUsageChannel.Panel, history));
    }

    [Fact]
    public async Task CreateSessionAsync_ShouldStoreTheChannel_WhenInformed()
    {
        // Arrange
        _sessionRepoMock.Setup(r => r.CreateAsync(It.IsAny<ChatSession>()))
            .ReturnsAsync((ChatSession s) => s);

        // Act
        var result = await _sut.CreateSessionAsync(1, "John", null, null, AiUsageChannel.Panel);

        // Assert
        Assert.Equal(AiUsageChannel.Panel, result.Channel);
    }

    [Fact]
    public async Task TestMessageAsync_ShouldSendHistoryBeforeTheQuestion_LikeARealConversation()
    {
        // Arrange
        ArrangeChatPipeline();
        _agentRepoMock.Setup(r => r.GetByIdAsync(AgentId))
            .ReturnsAsync(new Agent { AgentId = AgentId, PowerBIEnabled = false });

        List<ChatCompletionMessage>? sent = null;
        _aiServiceMock
            .Setup(o => o.ChatCompletionAsync(
                AgentId, It.IsAny<AiUsageContext>(), It.IsAny<string>(), It.IsAny<List<ChatCompletionMessage>>(),
                It.IsAny<CancellationToken>(), It.IsAny<ChatCompletionTrace?>()))
            .ReturnsAsync((long _, AiUsageContext _, string _, List<ChatCompletionMessage> messages, CancellationToken _, ChatCompletionTrace? _) =>
            {
                sent = messages;
                return "ok";
            });

        var history = new List<AgentTestMessageInfo>
        {
            new() { Role = "user", Content = "Qual foi o volume da tilápia em 2024?" },
            new() { Role = "assistant", Content = "Qual tilápia você quer considerar?" }
        };

        // Act
        var result = await _sut.TestMessageAsync(AgentId, "Prompt", "Todos os produtos", AiUsageChannel.Panel, history);

        // Assert (FR-021)
        Assert.NotNull(sent);
        Assert.Equal(new[] { "user", "assistant", "user" }, sent!.Select(m => m.Role));
        Assert.Equal("Qual tilápia você quer considerar?", sent[1].Content);
        Assert.Equal("Todos os produtos", sent[^1].Content);
        Assert.Equal(0, result.HistoryOmittedCount);
        Assert.Equal(3, result.Messages.Count);
    }

    [Fact]
    public async Task TestMessageAsync_ShouldKeepOnlyTheMostRecentHistory_WhenOverTheLimit()
    {
        // Arrange: limite Chat:MaxHistoryMessages = 10 no construtor
        ArrangeChatPipeline();
        _agentRepoMock.Setup(r => r.GetByIdAsync(AgentId))
            .ReturnsAsync(new Agent { AgentId = AgentId, PowerBIEnabled = false });

        List<ChatCompletionMessage>? sent = null;
        _aiServiceMock
            .Setup(o => o.ChatCompletionAsync(
                AgentId, It.IsAny<AiUsageContext>(), It.IsAny<string>(), It.IsAny<List<ChatCompletionMessage>>(),
                It.IsAny<CancellationToken>(), It.IsAny<ChatCompletionTrace?>()))
            .ReturnsAsync((long _, AiUsageContext _, string _, List<ChatCompletionMessage> messages, CancellationToken _, ChatCompletionTrace? _) =>
            {
                sent = messages;
                return "ok";
            });

        var history = Enumerable.Range(1, 14)
            .Select(i => new AgentTestMessageInfo { Role = i % 2 == 1 ? "user" : "assistant", Content = $"m{i}" })
            .ToList();

        // Act
        var result = await _sut.TestMessageAsync(AgentId, "Prompt", "pergunta", AiUsageChannel.Panel, history);

        // Assert
        Assert.Equal(4, result.HistoryOmittedCount);
        Assert.Equal("m5", sent![0].Content);
        Assert.Equal(11, sent.Count);
    }

    // Regressao: "Quem e presidente" -> "Quais sao?" chegava ao modelo como pergunta isolada e o
    // agente pedia para o usuario repetir. As tres verificacoes abaixo protegem a memoria da conversa.
    private static List<ChatMessage> FollowUpConversation() => new()
    {
        new() { ChatSessionId = SessionId, SenderType = SenderType.User, Content = "Quem é presidente" },
        new()
        {
            ChatSessionId = SessionId,
            SenderType = SenderType.Assistant,
            Content = "O presidente da ABIPESCA é Eduardo Lobo. Posso informar os demais membros da estrutura institucional."
        }
    };

    private List<ChatCompletionMessage>? CaptureStreamedMessages()
    {
        _agentRepoMock.Setup(r => r.GetByIdAsync(AgentId))
            .ReturnsAsync(new Agent { AgentId = AgentId, PowerBIEnabled = false });

        var captured = new List<ChatCompletionMessage>();
        _aiServiceMock
            .Setup(o => o.StreamChatCompletionAsync(
                AgentId, It.IsAny<AiUsageContext>(), It.IsAny<string>(), It.IsAny<List<ChatCompletionMessage>>(), It.IsAny<CancellationToken>()))
            .Callback((long _, AiUsageContext _, string _, List<ChatCompletionMessage> messages, CancellationToken _) => captured.AddRange(messages))
            .Returns(NoTokens);
        return captured;
    }

    [Fact]
    public async Task ProcessMessageAsync_ShouldSendSessionHistoryBeforeTheFollowUpQuestion()
    {
        // Arrange
        ArrangeChatPipeline();
        _messageRepoMock.Setup(r => r.GetRecentBySessionIdAsync(SessionId, 10)).ReturnsAsync(FollowUpConversation());
        var sent = CaptureStreamedMessages();

        // Act
        await ConsumeAsync(_sut.ProcessMessageAsync(AgentId, SessionId, "Prompt", "Quais são?", AiUsageChannel.Web));

        // Assert: historico da sessao, na ordem, e a pergunta atual por ultimo
        Assert.Equal(new[] { "user", "assistant", "user" }, sent!.Select(m => m.Role));
        Assert.Equal("Quem é presidente", sent[0].Content);
        Assert.Contains("Eduardo Lobo", sent[1].Content);
        Assert.Equal("Quais são?", sent[^1].Content);
    }

    // Sessao 160: "Quem e o predisente da Abipesca?" -> "Quero sim" -> menu "1 ou 2" -> "1". A busca
    // "Quero sim 1" trazia tabelas (o "1" casa com numeros) e o agente dizia nao ter a informacao.
    private static List<ChatMessage> Session160Conversation() => new()
    {
        new() { ChatSessionId = SessionId, SenderType = SenderType.User, Content = "Quem é o predisente da Abipesca?" },
        new() { ChatSessionId = SessionId, SenderType = SenderType.Assistant, Content = "O presidente da ABIPESCA é Eduardo Lobo. Posso dizer os demais responsáveis da estrutura institucional." },
        new() { ChatSessionId = SessionId, SenderType = SenderType.User, Content = "Quero sim" },
        new()
        {
            ChatSessionId = SessionId,
            SenderType = SenderType.Assistant,
            Content = "1) Todos os cargos da estrutura institucional (Diretor Executivo, Diretorias e Secretária Executiva) ou 2) Apenas a diretoria. Me diga 1 ou 2."
        }
    };

    private const string RewrittenQuestion = "Quais são todos os cargos da estrutura institucional da ABIPESCA?";

    private List<ChatCompletionMessage> ArrangeSearchRewrite(string rewritten)
    {
        var sent = new List<ChatCompletionMessage>();
        _aiServiceMock
            .Setup(o => o.ChatCompletionAsync(
                AgentId, It.IsAny<AiUsageContext>(), ChatService.SearchRewritePrompt, It.IsAny<List<ChatCompletionMessage>>(),
                It.IsAny<CancellationToken>(), It.IsAny<ChatCompletionTrace?>()))
            .Callback((long _, AiUsageContext _, string _, List<ChatCompletionMessage> messages, CancellationToken _, ChatCompletionTrace? _) => sent.AddRange(messages))
            .ReturnsAsync(rewritten);
        return sent;
    }

    [Fact]
    public async Task ProcessMessageAsync_ShouldSearchWithTheRewrittenQuestion_OnFollowUps()
    {
        // Arrange
        ArrangeChatPipeline();
        _messageRepoMock.Setup(r => r.GetRecentBySessionIdAsync(SessionId, 10)).ReturnsAsync(Session160Conversation());
        CaptureStreamedMessages();
        var rewriteRequest = ArrangeSearchRewrite(RewrittenQuestion);

        // Act
        await ConsumeAsync(_sut.ProcessMessageAsync(AgentId, SessionId, "Prompt", "1", AiUsageChannel.Web));

        // Assert: a reescrita recebe a conversa (com o menu de opcoes) e a busca usa a pergunta completa
        var request = Assert.Single(rewriteRequest);
        Assert.Contains("Diretor Executivo", request.Content);
        Assert.Contains("Ultima mensagem do usuario: 1", request.Content);
        _chunkRepositoryMock.Verify(e => e.TextSearchAsync(AgentId, RewrittenQuestion, It.IsAny<int>()), Times.Once);
    }

    [Fact]
    public async Task ProcessMessageAsync_ShouldStillAnswerTheOriginalMessage_AfterRewritingTheSearch()
    {
        // Arrange
        ArrangeChatPipeline();
        _messageRepoMock.Setup(r => r.GetRecentBySessionIdAsync(SessionId, 10)).ReturnsAsync(Session160Conversation());
        var sent = CaptureStreamedMessages();
        ArrangeSearchRewrite(RewrittenQuestion);

        // Act
        await ConsumeAsync(_sut.ProcessMessageAsync(AgentId, SessionId, "Prompt", "1", AiUsageChannel.Web));

        // Assert: a reescrita so vale para a busca; o modelo recebe o historico e a mensagem original
        Assert.Equal(new[] { "user", "assistant", "user", "assistant", "user" }, sent.Select(m => m.Role));
        Assert.Equal("1", sent[^1].Content);
    }

    [Fact]
    public async Task ProcessMessageAsync_ShouldFallBackToThePreviousQuestion_WhenTheRewriteFails()
    {
        // Arrange
        ArrangeChatPipeline();
        _messageRepoMock.Setup(r => r.GetRecentBySessionIdAsync(SessionId, 10)).ReturnsAsync(FollowUpConversation());
        CaptureStreamedMessages();
        _aiServiceMock
            .Setup(o => o.ChatCompletionAsync(
                AgentId, It.IsAny<AiUsageContext>(), ChatService.SearchRewritePrompt, It.IsAny<List<ChatCompletionMessage>>(),
                It.IsAny<CancellationToken>(), It.IsAny<ChatCompletionTrace?>()))
            .ThrowsAsync(new InvalidOperationException("OpenAI fora do ar"));

        // Act
        await ConsumeAsync(_sut.ProcessMessageAsync(AgentId, SessionId, "Prompt", "Quais são?", AiUsageChannel.Web));

        // Assert: a conversa segue, com a busca na pergunta anterior + a mensagem
        _chunkRepositoryMock.Verify(e => e.TextSearchAsync(AgentId, "Quem é presidente Quais são?", It.IsAny<int>()), Times.Once);
    }

    [Fact]
    public async Task ProcessMessageAsync_ShouldSearchOnlyTheMessage_WhenThereIsNoHistory()
    {
        // Arrange
        ArrangeChatPipeline();
        CaptureStreamedMessages();

        // Act
        await ConsumeAsync(_sut.ProcessMessageAsync(AgentId, SessionId, "Prompt", "Quem é presidente", AiUsageChannel.Web));

        // Assert: sem historico nao ha o que reescrever (nenhuma chamada extra ao modelo)
        _chunkRepositoryMock.Verify(e => e.TextSearchAsync(AgentId, "Quem é presidente", It.IsAny<int>()), Times.Once);
        _aiServiceMock.Verify(o => o.ChatCompletionAsync(
            It.IsAny<long>(), It.IsAny<AiUsageContext>(), ChatService.SearchRewritePrompt, It.IsAny<List<ChatCompletionMessage>>(),
            It.IsAny<CancellationToken>(), It.IsAny<ChatCompletionTrace?>()), Times.Never);
    }

    [Fact]
    public async Task ProcessMessageAsync_ShouldTellTheModelToUseTheConversationHistory()
    {
        // Arrange
        ArrangeChatPipeline();
        _messageRepoMock.Setup(r => r.GetRecentBySessionIdAsync(SessionId, 10)).ReturnsAsync(FollowUpConversation());
        _agentRepoMock.Setup(r => r.GetByIdAsync(AgentId))
            .ReturnsAsync(new Agent { AgentId = AgentId, PowerBIEnabled = false });

        string? prompt = null;
        _aiServiceMock
            .Setup(o => o.StreamChatCompletionAsync(
                AgentId, It.IsAny<AiUsageContext>(), It.IsAny<string>(), It.IsAny<List<ChatCompletionMessage>>(), It.IsAny<CancellationToken>()))
            .Callback((long _, AiUsageContext _, string systemPrompt, List<ChatCompletionMessage> _, CancellationToken _) => prompt = systemPrompt)
            .Returns(NoTokens);

        // Act
        await ConsumeAsync(_sut.ProcessMessageAsync(AgentId, SessionId, "Prompt", "Quais são?", AiUsageChannel.Web));

        // Assert
        Assert.NotNull(prompt);
        Assert.Contains("historico desta conversa", prompt);
        Assert.Contains("HISTORICO:", prompt);
    }

    [Fact]
    public async Task TestMessageAsync_ShouldSearchWithTheRewrittenQuestionAndReportIt()
    {
        // Arrange
        ArrangeChatPipeline();
        _agentRepoMock.Setup(r => r.GetByIdAsync(AgentId))
            .ReturnsAsync(new Agent { AgentId = AgentId, PowerBIEnabled = false });
        _aiServiceMock
            .Setup(o => o.ChatCompletionAsync(
                AgentId, It.IsAny<AiUsageContext>(), It.IsAny<string>(), It.IsAny<List<ChatCompletionMessage>>(),
                It.IsAny<CancellationToken>(), It.IsAny<ChatCompletionTrace?>()))
            .ReturnsAsync("ok");
        ArrangeSearchRewrite("\"Quem são os membros da estrutura institucional da ABIPESCA?\"\n");

        var history = new List<AgentTestMessageInfo>
        {
            new() { Role = "user", Content = "Quem é presidente" },
            new() { Role = "assistant", Content = "Eduardo Lobo." }
        };

        // Act
        var result = await _sut.TestMessageAsync(AgentId, "Prompt", "Quais são?", AiUsageChannel.Panel, history);

        // Assert: aspas e quebra de linha da reescrita saem; o teste mostra o texto pesquisado
        const string expected = "Quem são os membros da estrutura institucional da ABIPESCA?";
        Assert.Equal(expected, result.SearchQuery);
        Assert.Equal("ok", result.AssistantResponse);
        _chunkRepositoryMock.Verify(e => e.TextSearchAsync(AgentId, expected, It.IsAny<int>()), Times.Once);
    }

    // ---------- Consumo de tokens (feature 026) ----------

    [Fact]
    public async Task ProcessMessageAsync_ShouldTagTheAnswerWithChatChannelAndSession()
    {
        // Arrange
        ArrangeChatPipeline();
        CaptureStreamedMessages();

        // Act
        await ConsumeAsync(_sut.ProcessMessageAsync(AgentId, SessionId, "Prompt", "Oi", AiUsageChannel.Telegram));

        // Assert
        _aiServiceMock.Verify(o => o.StreamChatCompletionAsync(
            AgentId,
            It.Is<AiUsageContext>(u => u.Type == AiUsageType.Chat && u.Channel == AiUsageChannel.Telegram && u.ChatSessionId == SessionId),
            It.IsAny<string>(), It.IsAny<List<ChatCompletionMessage>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ProcessMessageAsync_ShouldTagTheSearchRewriteWithTheSameChannelAndSession()
    {
        // Arrange
        ArrangeChatPipeline();
        _messageRepoMock.Setup(r => r.GetRecentBySessionIdAsync(SessionId, 10)).ReturnsAsync(Session160Conversation());
        CaptureStreamedMessages();
        ArrangeSearchRewrite(RewrittenQuestion);

        // Act
        await ConsumeAsync(_sut.ProcessMessageAsync(AgentId, SessionId, "Prompt", "1", AiUsageChannel.Widget));

        // Assert
        _aiServiceMock.Verify(o => o.ChatCompletionAsync(
            AgentId,
            It.Is<AiUsageContext>(u => u.Type == AiUsageType.SearchRewrite && u.Channel == AiUsageChannel.Widget && u.ChatSessionId == SessionId),
            ChatService.SearchRewritePrompt, It.IsAny<List<ChatCompletionMessage>>(),
            It.IsAny<CancellationToken>(), It.IsAny<ChatCompletionTrace?>()), Times.Once);
    }

    [Fact]
    public async Task TestMessageAsync_ShouldTagEveryCallAsAgentTestWithoutSession()
    {
        // Arrange
        ArrangeChatPipeline();
        _agentRepoMock.Setup(r => r.GetByIdAsync(AgentId))
            .ReturnsAsync(new Agent { AgentId = AgentId, PowerBIEnabled = false });
        _aiServiceMock
            .Setup(o => o.ChatCompletionAsync(
                AgentId, It.IsAny<AiUsageContext>(), It.IsAny<string>(), It.IsAny<List<ChatCompletionMessage>>(),
                It.IsAny<CancellationToken>(), It.IsAny<ChatCompletionTrace?>()))
            .ReturnsAsync("ok");
        var history = new List<AgentTestMessageInfo>
        {
            new() { Role = "user", Content = "Quem é presidente" },
            new() { Role = "assistant", Content = "Eduardo Lobo." }
        };

        // Act
        await _sut.TestMessageAsync(AgentId, "Prompt", "Quais são?", AiUsageChannel.Mcp, history);

        // Assert: reescrita + resposta, ambas como teste do agente pelo MCP
        _aiServiceMock.Verify(o => o.ChatCompletionAsync(
            AgentId,
            It.Is<AiUsageContext>(u => u.Type == AiUsageType.AgentTest && u.Channel == AiUsageChannel.Mcp && u.ChatSessionId == null),
            It.IsAny<string>(), It.IsAny<List<ChatCompletionMessage>>(),
            It.IsAny<CancellationToken>(), It.IsAny<ChatCompletionTrace?>()), Times.Exactly(2));
        _aiServiceMock.Verify(o => o.ChatCompletionAsync(
            It.IsAny<long>(),
            It.Is<AiUsageContext>(u => u.Type != AiUsageType.AgentTest),
            It.IsAny<string>(), It.IsAny<List<ChatCompletionMessage>>(),
            It.IsAny<CancellationToken>(), It.IsAny<ChatCompletionTrace?>()), Times.Never);
    }

    private void ArrangeChatPipeline()
    {
        _sessionRepoMock.Setup(r => r.GetByIdAsync(SessionId)).ReturnsAsync(new ChatSession { ChatSessionId = SessionId });
        _messageRepoMock.Setup(r => r.GetRecentBySessionIdAsync(SessionId, It.IsAny<int>()))
            .ReturnsAsync(new List<ChatMessage>());
        _messageRepoMock.Setup(r => r.CreateAsync(It.IsAny<ChatMessage>()))
            .ReturnsAsync((ChatMessage m) => m);
        _chunkRepositoryMock.Setup(e => e.TextSearchAsync(AgentId, It.IsAny<string>(), It.IsAny<int>()))
            .ReturnsAsync(new List<string>());
    }

    private void ArrangeAgentWithUsableDataset()
    {
        var schema = new PowerBISchema
        {
            Tables = new List<PowerBISchemaTable>
            {
                new()
                {
                    Name = "Exportacoes",
                    Columns = new List<PowerBISchemaColumn>
                    {
                        new() { Name = "Data", DataType = "DateTime" }
                    }
                }
            }
        };

        _agentRepoMock.Setup(r => r.GetByIdAsync(AgentId))
            .ReturnsAsync(new Agent { AgentId = AgentId, PowerBIEnabled = true });

        _configRepoMock.Setup(r => r.GetByAgentIdAsync(AgentId))
            .ReturnsAsync(new AgentPowerBIConfig
            {
                AgentId = AgentId,
                TenantId = "tenant",
                ClientId = "client",
                ClientSecretEncrypted = "cipher"
            });

        _secretProtectorMock.Setup(p => p.Unprotect("cipher")).Returns("secret");

        _datasetRepoMock.Setup(r => r.GetByAgentIdAsync(AgentId))
            .ReturnsAsync(new List<PowerBIDataset>
            {
                new()
                {
                    PowerBIDatasetId = 10,
                    AgentId = AgentId,
                    Name = "Comercio Internacional",
                    ToolKey = "comercio_internacional",
                    WorkspaceId = "workspace",
                    DatasetId = "dataset",
                    SchemaJson = PowerBISchema.Serialize(schema),
                    SchemaStatus = PowerBISchemaStatus.Generated
                }
            });
    }

    private static async IAsyncEnumerable<string> NoTokens()
    {
        await Task.CompletedTask;
        yield break;
    }

    private static async Task ConsumeAsync(IAsyncEnumerable<string> tokens)
    {
        await foreach (var _ in tokens)
        {
        }
    }
}
