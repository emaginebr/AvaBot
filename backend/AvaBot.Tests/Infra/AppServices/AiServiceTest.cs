using Xunit;
using Moq;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.AppServices;
using AvaBot.Infra.Interfaces.AppServices;
using Microsoft.Extensions.Logging.Abstractions;

namespace AvaBot.Tests.Infra.AppServices;

public class AiServiceTest
{
    private const long AgentId = 9;

    private readonly Mock<IAiConnectionResolver> _resolverMock = new();
    private readonly Mock<IAiProtocolClient> _openAIClientMock = new();
    private readonly Mock<IAiProtocolClient> _anthropicClientMock = new();
    private readonly Mock<ITokenQuotaService> _quotaMock = new();
    private readonly Mock<IAiUsageRecorder<AiUsageRecord>> _recorderMock = new();
    private readonly List<AiUsageRecord> _recorded = new();
    private readonly List<string> _calls = new();
    private readonly AiService _sut;

    private static readonly List<ChatCompletionMessage> Messages = new() { new() { Role = "user", Content = "Oi" } };

    public AiServiceTest()
    {
        _openAIClientMock.SetupGet(c => c.Format).Returns(AiApiFormat.OpenAICompatible);
        _anthropicClientMock.SetupGet(c => c.Format).Returns(AiApiFormat.AnthropicCompatible);
        _recorderMock.Setup(r => r.Record(It.IsAny<AiUsageRecord>())).Callback<AiUsageRecord>(_recorded.Add);
        _quotaMock.Setup(q => q.EnsureAvailableAsync(AgentId, It.IsAny<CancellationToken>()))
            .Callback(() => _calls.Add("ensure"))
            .Returns(Task.CompletedTask);

        _sut = new AiService(
            _resolverMock.Object,
            new[] { _openAIClientMock.Object, _anthropicClientMock.Object },
            _quotaMock.Object,
            _recorderMock.Object,
            NullLogger<AiService>.Instance);
    }

    private static AiConnection Connection(AiMode mode, AiApiFormat format = AiApiFormat.OpenAICompatible, AiProvider provider = AiProvider.Qwen) => new()
    {
        Mode = mode,
        Provider = provider,
        Format = format,
        BaseUrl = "https://example.test",
        Model = "modelo-x",
        ApiKey = "k"
    };

    private void ArrangeConnection(AiConnection connection) =>
        _resolverMock.Setup(r => r.ResolveAsync(AgentId)).ReturnsAsync(connection);

    /// <summary>O cliente "responde" com as rodadas dadas, chamando OnRound para cada uma.</summary>
    private void ArrangeCompletion(Mock<IAiProtocolClient> client, params AiRoundUsage[] rounds)
    {
        client.Setup(c => c.CompleteAsync(It.IsAny<AiChatRequest>(), It.IsAny<CancellationToken>()))
            .Returns(async (AiChatRequest request, CancellationToken _) =>
            {
                _calls.Add("client");
                foreach (var round in rounds)
                    await request.OnRound(round);
                return "resposta";
            });
    }

    private void ArrangeStream(Mock<IAiProtocolClient> client, params AiRoundUsage[] rounds)
    {
        client.Setup(c => c.StreamAsync(It.IsAny<AiChatRequest>(), It.IsAny<CancellationToken>()))
            .Returns((AiChatRequest request, CancellationToken _) => Stream(request, rounds));
    }

    private async IAsyncEnumerable<string> Stream(AiChatRequest request, AiRoundUsage[] rounds)
    {
        _calls.Add("client");
        yield return "res";
        foreach (var round in rounds)
            await request.OnRound(round);
        yield return "posta";
    }

    private static async Task<string> ConsumeAsync(IAsyncEnumerable<string> tokens)
    {
        var text = string.Empty;
        await foreach (var token in tokens)
            text += token;
        return text;
    }

    private static AiUsageContext Usage(AiUsageType type) => new() { Type = type, Channel = AiUsageChannel.Web, ChatSessionId = 3 };

    // ---------- Roteamento ----------

    [Fact]
    public async Task ChatCompletionAsync_ShouldRouteToTheClientOfTheConnectionFormat()
    {
        ArrangeConnection(Connection(AiMode.Own, AiApiFormat.AnthropicCompatible, AiProvider.Claude));
        ArrangeCompletion(_anthropicClientMock);

        var result = await _sut.ChatCompletionAsync(AgentId, Usage(AiUsageType.Chat), "prompt", Messages);

        Assert.Equal("resposta", result);
        _anthropicClientMock.Verify(c => c.CompleteAsync(It.IsAny<AiChatRequest>(), It.IsAny<CancellationToken>()), Times.Once);
        _openAIClientMock.Verify(c => c.CompleteAsync(It.IsAny<AiChatRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task StreamChatCompletionAsync_ShouldRouteToTheOpenAICompatibleClient()
    {
        ArrangeConnection(Connection(AiMode.Own, AiApiFormat.OpenAICompatible, AiProvider.OpenAI));
        ArrangeStream(_openAIClientMock);

        var text = await ConsumeAsync(_sut.StreamChatCompletionAsync(AgentId, Usage(AiUsageType.Chat), "prompt", Messages));

        Assert.Equal("resposta", text);
        _anthropicClientMock.Verify(c => c.StreamAsync(It.IsAny<AiChatRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ChatCompletionWithToolsAsync_ShouldPassThePromptMessagesToolsAndConnection()
    {
        var connection = Connection(AiMode.Own);
        ArrangeConnection(connection);
        AiChatRequest? sent = null;
        _openAIClientMock.Setup(c => c.CompleteAsync(It.IsAny<AiChatRequest>(), It.IsAny<CancellationToken>()))
            .Callback<AiChatRequest, CancellationToken>((r, _) => sent = r)
            .ReturnsAsync("ok");
        var tools = new List<ChatToolDefinition> { new() { Name = "consultar" } };
        Func<ChatToolCall, CancellationToken, Task<string>> executor = (_, _) => Task.FromResult("{}");

        await _sut.ChatCompletionWithToolsAsync(AgentId, Usage(AiUsageType.Chat), "prompt", Messages, tools, executor, 6);

        Assert.NotNull(sent);
        Assert.Same(connection, sent!.Connection);
        Assert.Equal("prompt", sent.SystemPrompt);
        Assert.Same(Messages, sent.Messages);
        Assert.Same(tools, sent.Tools);
        Assert.Equal(6, sent.MaxToolCalls);
        Assert.True(sent.HasTools);
    }

    [Fact]
    public async Task ChatCompletionAsync_ShouldFillTheTraceWithTheEffectiveProviderAndModel()
    {
        ArrangeConnection(Connection(AiMode.AvaBot));
        ArrangeCompletion(_openAIClientMock);
        var trace = new ChatCompletionTrace();

        await _sut.ChatCompletionAsync(AgentId, Usage(AiUsageType.AgentTest), "prompt", Messages, trace: trace);

        Assert.Equal("qwen", trace.Provider);
        Assert.Equal("modelo-x", trace.Model);
    }

    // ---------- Cota (modo AvaBot) ----------

    [Theory]
    [InlineData(AiUsageType.Chat)]
    [InlineData(AiUsageType.SearchRewrite)]
    [InlineData(AiUsageType.AgentTest)]
    public async Task ChatCompletionAsync_ShouldCheckTheBalanceFirstAndDebitEachRound_InAvaBotMode(AiUsageType type)
    {
        ArrangeConnection(Connection(AiMode.AvaBot));
        ArrangeCompletion(_openAIClientMock,
            new AiRoundUsage { InputTokens = 100, OutputTokens = 30 },
            new AiRoundUsage { InputTokens = 200, OutputTokens = null });

        await _sut.ChatCompletionAsync(AgentId, Usage(type), "prompt", Messages);

        Assert.Equal(new[] { "ensure", "client" }, _calls);
        _quotaMock.Verify(q => q.EnsureAvailableAsync(AgentId, It.IsAny<CancellationToken>()), Times.Once);
        _quotaMock.Verify(q => q.DebitAsync(AgentId, 130), Times.Once);
        _quotaMock.Verify(q => q.DebitAsync(AgentId, 200), Times.Once);
        _quotaMock.Verify(q => q.DebitAsync(It.IsAny<long>(), It.IsAny<long>()), Times.Exactly(2));
    }

    [Fact]
    public async Task StreamChatCompletionWithToolsAsync_ShouldCheckAndDebit_InAvaBotMode()
    {
        ArrangeConnection(Connection(AiMode.AvaBot));
        ArrangeStream(_openAIClientMock, new AiRoundUsage { InputTokens = 50, OutputTokens = 5 });

        await ConsumeAsync(_sut.StreamChatCompletionWithToolsAsync(
            AgentId, Usage(AiUsageType.Chat), "prompt", Messages,
            new List<ChatToolDefinition>(), (_, _) => Task.FromResult(""), 3));

        Assert.Equal(new[] { "ensure", "client" }, _calls);
        _quotaMock.Verify(q => q.DebitAsync(AgentId, 55), Times.Once);
    }

    [Fact]
    public async Task ChatCompletionAsync_ShouldNotDebit_WhenTheRoundHasNoTokens()
    {
        ArrangeConnection(Connection(AiMode.AvaBot));
        ArrangeCompletion(_openAIClientMock, new AiRoundUsage());

        await _sut.ChatCompletionAsync(AgentId, Usage(AiUsageType.Chat), "prompt", Messages);

        _quotaMock.Verify(q => q.DebitAsync(It.IsAny<long>(), It.IsAny<long>()), Times.Never);
        Assert.Single(_recorded);
    }

    [Fact]
    public async Task ChatCompletionAsync_ShouldNotTouchTheQuota_InOwnMode()
    {
        ArrangeConnection(Connection(AiMode.Own));
        ArrangeCompletion(_openAIClientMock, new AiRoundUsage { InputTokens = 100, OutputTokens = 30 });

        await _sut.ChatCompletionAsync(AgentId, Usage(AiUsageType.Chat), "prompt", Messages);

        _quotaMock.Verify(q => q.EnsureAvailableAsync(It.IsAny<long>(), It.IsAny<CancellationToken>()), Times.Never);
        _quotaMock.Verify(q => q.DebitAsync(It.IsAny<long>(), It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task ChatCompletionAsync_ShouldNotTouchTheQuota_ForKnowledgeIngestion()
    {
        ArrangeConnection(Connection(AiMode.AvaBot));
        ArrangeCompletion(_openAIClientMock, new AiRoundUsage { InputTokens = 100, OutputTokens = 30 });

        await _sut.ChatCompletionAsync(AgentId, new AiUsageContext { Type = AiUsageType.KnowledgeIngestion }, "prompt", Messages);

        _quotaMock.Verify(q => q.EnsureAvailableAsync(It.IsAny<long>(), It.IsAny<CancellationToken>()), Times.Never);
        _quotaMock.Verify(q => q.DebitAsync(It.IsAny<long>(), It.IsAny<long>()), Times.Never);
    }

    [Theory]
    [InlineData(AiUsageType.Chat, true)]
    [InlineData(AiUsageType.SearchRewrite, true)]
    [InlineData(AiUsageType.AgentTest, true)]
    [InlineData(AiUsageType.KnowledgeIngestion, false)]
    public void IsMetered_ShouldOnlyCountChatRewriteAndTest(AiUsageType type, bool expected)
    {
        Assert.Equal(expected, AiService.IsMetered(type));
    }

    [Fact]
    public async Task ChatCompletionAsync_ShouldPropagateQuotaExceeded_WithoutCallingTheClient()
    {
        ArrangeConnection(Connection(AiMode.AvaBot));
        ArrangeCompletion(_openAIClientMock);
        _quotaMock.Setup(q => q.EnsureAvailableAsync(AgentId, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TokenQuotaExceededException(AgentId));

        await Assert.ThrowsAsync<TokenQuotaExceededException>(
            () => _sut.ChatCompletionAsync(AgentId, Usage(AiUsageType.Chat), "prompt", Messages));

        _openAIClientMock.Verify(c => c.CompleteAsync(It.IsAny<AiChatRequest>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Empty(_recorded);
    }

    [Fact]
    public async Task StreamChatCompletionAsync_ShouldPropagateQuotaExceeded_WithoutCallingTheClient()
    {
        ArrangeConnection(Connection(AiMode.AvaBot));
        ArrangeStream(_openAIClientMock);
        _quotaMock.Setup(q => q.EnsureAvailableAsync(AgentId, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TokenQuotaExceededException(AgentId));

        await Assert.ThrowsAsync<TokenQuotaExceededException>(
            () => ConsumeAsync(_sut.StreamChatCompletionAsync(AgentId, Usage(AiUsageType.Chat), "prompt", Messages)));

        _openAIClientMock.Verify(c => c.StreamAsync(It.IsAny<AiChatRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ChatCompletionAsync_ShouldPropagateNotConfigured_FromTheResolver()
    {
        _resolverMock.Setup(r => r.ResolveAsync(AgentId)).ThrowsAsync(new AvaBotModelsNotConfiguredException());

        await Assert.ThrowsAsync<AvaBotModelsNotConfiguredException>(
            () => _sut.ChatCompletionAsync(AgentId, Usage(AiUsageType.Chat), "prompt", Messages));

        _openAIClientMock.Verify(c => c.CompleteAsync(It.IsAny<AiChatRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // ---------- Teste de conexao ----------

    [Theory]
    [InlineData(AiMode.AvaBot)]
    [InlineData(AiMode.Own)]
    public async Task TestConnectionAsync_ShouldNeverTouchTheQuota_AndRecordAsAgentTest(AiMode mode)
    {
        var connection = Connection(mode);
        _openAIClientMock
            .Setup(c => c.TestAsync(connection, true, It.IsAny<Func<AiRoundUsage, Task>>(), It.IsAny<CancellationToken>()))
            .Returns(async (AiConnection _, bool _, Func<AiRoundUsage, Task> onRound, CancellationToken _) =>
            {
                await onRound(new AiRoundUsage { InputTokens = 10, OutputTokens = 2 });
                return new AiConnectionCheckResult { Success = true, Message = "ok" };
            });

        var result = await _sut.TestConnectionAsync(AgentId, connection, withTools: true);

        Assert.True(result.Success);
        _resolverMock.Verify(r => r.ResolveAsync(It.IsAny<long>()), Times.Never);
        _quotaMock.Verify(q => q.EnsureAvailableAsync(It.IsAny<long>(), It.IsAny<CancellationToken>()), Times.Never);
        _quotaMock.Verify(q => q.DebitAsync(It.IsAny<long>(), It.IsAny<long>()), Times.Never);
        var record = Assert.Single(_recorded);
        Assert.Equal(AiUsageType.AgentTest, record.UsageType);
        Assert.Equal(AiUsageChannel.Panel, record.Channel);
        Assert.Equal(mode, record.AiMode);
    }

    // ---------- Registro de consumo ----------

    [Fact]
    public async Task ChatCompletionAsync_ShouldRecordEachRoundWithTheModeAndProviderOfTheConnection()
    {
        ArrangeConnection(Connection(AiMode.Own, AiApiFormat.AnthropicCompatible, AiProvider.Claude));
        ArrangeCompletion(_anthropicClientMock,
            new AiRoundUsage { InputTokens = 100, OutputTokens = 30, DurationMs = 40 },
            new AiRoundUsage { InputTokens = 120, OutputTokens = 10, DurationMs = 50 });

        await _sut.ChatCompletionAsync(AgentId, Usage(AiUsageType.Chat), "prompt", Messages);

        Assert.Equal(2, _recorded.Count);
        Assert.All(_recorded, r =>
        {
            Assert.Equal(AgentId, r.AgentId);
            Assert.Equal(AiMode.Own, r.AiMode);
            Assert.Equal("claude", r.Provider);
            Assert.Equal("modelo-x", r.Model);
            Assert.Equal(AiUsageType.Chat, r.UsageType);
            Assert.Equal(AiUsageChannel.Web, r.Channel);
            Assert.Equal(3, r.ChatSessionId);
        });
        Assert.Equal(new int?[] { 100, 120 }, _recorded.Select(r => r.InputTokens));
    }

    [Fact]
    public async Task ChatCompletionAsync_ShouldStillAnswerAndDebit_WhenTheRecorderFails()
    {
        ArrangeConnection(Connection(AiMode.AvaBot));
        ArrangeCompletion(_openAIClientMock, new AiRoundUsage { InputTokens = 1, OutputTokens = 1 });
        _recorderMock.Setup(r => r.Record(It.IsAny<AiUsageRecord>())).Throws(new InvalidOperationException("fila cheia"));

        var result = await _sut.ChatCompletionAsync(AgentId, Usage(AiUsageType.Chat), "prompt", Messages);

        Assert.Equal("resposta", result);
        _quotaMock.Verify(q => q.DebitAsync(AgentId, 2), Times.Once);
    }
}
