using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using AvaBot.Application.Services;
using AvaBot.Application.Services.AgentFunctions;
using AvaBot.Domain.Enums;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;
using AvaBot.Tests.Application.Services.AgentFunctions;

namespace AvaBot.Tests.Application.Services;

/// <summary>
/// Funcoes do agente no laco de ferramentas do ChatService (feature 029, T043): so na sessao gravada do
/// painel, com membro e plano com MCP; combinadas com o Power BI quando os dois existem.
/// </summary>
public class ChatServiceAgentFunctionsTest
{
    private const long AgentId = AgentFunctionTestContext.AgentId;
    private const long SessionId = AgentFunctionTestContext.PanelSessionId;

    private readonly AgentFunctionTestContext _ctx = new();
    private readonly Mock<IAiService> _aiMock = new();
    private readonly Mock<IChatSessionRepository<ChatSession>> _sessionRepoMock = new();
    private readonly Mock<IChatMessageRepository<ChatMessage>> _messageRepoMock = new();
    private readonly Mock<IKnowledgeChunkRepository> _chunkRepoMock = new();
    private readonly Mock<IAgentPowerBIConfigRepository<AgentPowerBIConfig>> _configRepoMock = new();
    private readonly Mock<IPowerBIDatasetRepository<PowerBIDataset>> _datasetRepoMock = new();
    private readonly Mock<ISecretProtector> _protectorMock = new();
    private readonly ChatService _sut;

    private string? _prompt;
    private IReadOnlyList<ChatToolDefinition>? _tools;
    private Func<ChatToolCall, CancellationToken, Task<string>>? _executor;
    private int _maxToolCalls;

    public ChatServiceAgentFunctionsTest()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            { "Chat:MaxHistoryMessages", "10" },
            { "PowerBI:MaxToolCallsPerMessage", "5" },
            { "PowerBI:MaxRows", "100" },
            { "PowerBI:QueryTimeoutSeconds", "30" }
        }).Build();

        var powerBI = new PowerBIToolProvider(_configRepoMock.Object, _datasetRepoMock.Object,
            new Mock<IPowerBIQueryLogRepository<PowerBIQueryLog>>().Object, new Mock<IPowerBIClient>().Object,
            _protectorMock.Object, configuration, NullLogger<PowerBIToolProvider>.Instance);

        _sut = new ChatService(new SearchService(_chunkRepoMock.Object), _aiMock.Object, _sessionRepoMock.Object, _messageRepoMock.Object,
            _ctx.Agents.Object, powerBI, configuration, NullLogger<ChatService>.Instance, _ctx.ToolProvider());

        _messageRepoMock.Setup(r => r.GetRecentBySessionIdAsync(SessionId, It.IsAny<int>())).ReturnsAsync(new List<ChatMessage>());
        _messageRepoMock.Setup(r => r.CreateAsync(It.IsAny<ChatMessage>())).ReturnsAsync((ChatMessage m) => m);
        _chunkRepoMock.Setup(e => e.TextSearchAsync(AgentId, It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(new List<string>());

        _aiMock.Setup(o => o.StreamChatCompletionAsync(AgentId, It.IsAny<AiUsageContext>(), It.IsAny<string>(),
                It.IsAny<List<ChatCompletionMessage>>(), It.IsAny<CancellationToken>()))
            .Returns((long _, AiUsageContext _, string prompt, List<ChatCompletionMessage> _, CancellationToken _) =>
            {
                _prompt = prompt;
                return NoTokens();
            });
        _aiMock.Setup(o => o.StreamChatCompletionWithToolsAsync(AgentId, It.IsAny<AiUsageContext>(), It.IsAny<string>(),
                It.IsAny<List<ChatCompletionMessage>>(), It.IsAny<IReadOnlyList<ChatToolDefinition>>(),
                It.IsAny<Func<ChatToolCall, CancellationToken, Task<string>>>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .Returns((long _, AiUsageContext _, string prompt, List<ChatCompletionMessage> _, IReadOnlyList<ChatToolDefinition> tools,
                Func<ChatToolCall, CancellationToken, Task<string>> executor, int maxToolCalls, CancellationToken _) =>
            {
                _prompt = prompt;
                _tools = tools;
                _executor = executor;
                _maxToolCalls = maxToolCalls;
                return NoTokens();
            });
    }

    private void ArrangeSession(ChatSession session) =>
        _sessionRepoMock.Setup(r => r.GetByIdAsync(SessionId)).ReturnsAsync(session);

    private Task ProcessAsync(AiUsageChannel channel = AiUsageChannel.Panel) =>
        ConsumeAsync(_sut.ProcessMessageAsync(AgentId, SessionId, "Prompt", "Quais documentos eu tenho?", channel));

    private void VerifyNoToolLoop() =>
        _aiMock.Verify(o => o.StreamChatCompletionWithToolsAsync(It.IsAny<long>(), It.IsAny<AiUsageContext>(), It.IsAny<string>(),
            It.IsAny<List<ChatCompletionMessage>>(), It.IsAny<IReadOnlyList<ChatToolDefinition>>(),
            It.IsAny<Func<ChatToolCall, CancellationToken, Task<string>>>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);

    [Fact]
    public async Task PanelSession_OfAMember_WithMcp_ShouldOfferTheFunctions_WithoutTestarAgente()
    {
        _ctx.Arrange(PlanKeys.Business);
        ArrangeSession(AgentFunctionTestContext.PanelSession());

        await ProcessAsync();

        Assert.NotNull(_tools);
        var names = _tools!.Select(t => t.Name).ToList();
        Assert.Contains("listar_documentos", names);
        Assert.Contains("quem_sou_eu", names);
        Assert.DoesNotContain("testar_agente", names);
        Assert.Contains(AgentFunctionToolset.PromptAddendum, _prompt);
        Assert.DoesNotContain(PowerBIToolset.PromptAddendum, _prompt);
        Assert.Equal(AgentFunctionToolset.DefaultMaxCallsPerMessage, _maxToolCalls);
    }

    [Fact]
    public async Task PanelSession_ShouldDispatchTheCalls_ToTheAgentFunctions()
    {
        _ctx.Arrange(PlanKeys.Business);
        ArrangeSession(AgentFunctionTestContext.PanelSession());

        await ProcessAsync();
        var json = await _executor!(new ChatToolCall { Id = "1", Name = "quem_sou_eu", ArgumentsJson = "{}" }, CancellationToken.None);

        Assert.Contains("\"agente\"", json);
        Assert.Contains(AgentFunctionTestContext.PanelUserName, json);
        Assert.Equal(AgentFunctionSource.Panel, Assert.Single(_ctx.WrittenLogs).Source);
    }

    [Theory]
    [InlineData(PlanKeys.Free)]
    [InlineData(PlanKeys.Pro)]
    public async Task PanelSession_WithoutMcpInThePlan_ShouldOfferNoFunction_ButExplainThePlanInThePrompt(string planKey)
    {
        _ctx.Arrange(planKey);
        ArrangeSession(AgentFunctionTestContext.PanelSession());

        await ProcessAsync();

        VerifyNoToolLoop();
        Assert.NotNull(_prompt);
        Assert.Contains("GESTAO DO AGENTE", _prompt);
        Assert.Contains("não inclui o MCP", _prompt);
        Assert.Contains("Business", _prompt);
        Assert.DoesNotContain(AgentFunctionToolset.PromptAddendum, _prompt);
    }

    [Theory]
    [InlineData(AiUsageChannel.Web)]
    [InlineData(AiUsageChannel.Widget)]
    [InlineData(AiUsageChannel.Telegram)]
    [InlineData(AiUsageChannel.Whatsapp)]
    public async Task PublicSession_ShouldNeverOfferTheFunctions_NorThePlanNotice(AiUsageChannel channel)
    {
        _ctx.Arrange(PlanKeys.Max);
        ArrangeSession(new ChatSession { ChatSessionId = SessionId, AgentId = AgentId, Channel = channel });

        await ProcessAsync(channel);

        VerifyNoToolLoop();
        Assert.DoesNotContain("GESTAO DO AGENTE", _prompt);
    }

    [Fact]
    public async Task PanelChannelInTheUrl_ShouldNotUnlockTheFunctions_ForAPublicSession()
    {
        // R5: vale a sessao gravada, nunca o channel da URL do WebSocket.
        _ctx.Arrange(PlanKeys.Max);
        ArrangeSession(new ChatSession { ChatSessionId = SessionId, AgentId = AgentId, Channel = AiUsageChannel.Web });

        await ProcessAsync(AiUsageChannel.Panel);

        VerifyNoToolLoop();
        Assert.DoesNotContain("GESTAO DO AGENTE", _prompt);
    }

    [Fact]
    public async Task PanelSession_OfSomeoneWhoIsNoLongerAMember_ShouldOfferNoFunction()
    {
        _ctx.Arrange(PlanKeys.Max);
        ArrangeSession(AgentFunctionTestContext.PanelSession(panelUserId: 555));

        await ProcessAsync();

        VerifyNoToolLoop();
        Assert.DoesNotContain("GESTAO DO AGENTE", _prompt);
    }

    [Fact]
    public async Task PanelSession_WithPowerBI_ShouldCombineBothToolsets()
    {
        var agent = AgentFunctionTestContext.NewAgent(PlanKeys.Max);
        agent.PowerBIEnabled = true;
        _ctx.Arrange(agent);
        ArrangeUsableDataset();
        ArrangeSession(AgentFunctionTestContext.PanelSession());

        await ProcessAsync();

        var names = _tools!.Select(t => t.Name).ToList();
        Assert.Contains("listar_documentos", names);
        Assert.Contains("obter_powerbi", names);
        Assert.Equal(names.Count, names.Distinct().Count());
        var powerBITools = names.Count - _ctx.Catalog.ForPanel().Count;
        Assert.True(powerBITools > 0, "as ferramentas do dataset deveriam estar na lista");
        Assert.Contains(PowerBIToolset.PromptAddendum, _prompt);
        Assert.Contains(AgentFunctionToolset.PromptAddendum, _prompt);
        // Orcamento BI (5 + leitura de schema) somado ao das funcoes do agente (8).
        Assert.Equal(6 + AgentFunctionToolset.DefaultMaxCallsPerMessage, _maxToolCalls);

        var json = await _executor!(new ChatToolCall { Id = "1", Name = "quem_sou_eu", ArgumentsJson = "{}" }, CancellationToken.None);
        Assert.Contains("\"agente\"", json);
    }

    [Fact]
    public async Task PublicSession_WithPowerBI_ShouldOfferOnlyThePowerBITools()
    {
        var agent = AgentFunctionTestContext.NewAgent(PlanKeys.Max);
        agent.PowerBIEnabled = true;
        _ctx.Arrange(agent);
        ArrangeUsableDataset();
        ArrangeSession(new ChatSession { ChatSessionId = SessionId, AgentId = AgentId, Channel = AiUsageChannel.Web });

        await ProcessAsync(AiUsageChannel.Web);

        Assert.NotNull(_tools);
        Assert.DoesNotContain(_tools!, t => _ctx.Catalog.Find(t.Name) != null);
        Assert.Equal(6, _maxToolCalls);
        Assert.DoesNotContain(AgentFunctionToolset.PromptAddendum, _prompt);
    }

    [Fact]
    public async Task CreateSessionAsync_ShouldRecordThePanelUser_OnlyForThePanelChannel()
    {
        _sessionRepoMock.Setup(r => r.CreateAsync(It.IsAny<ChatSession>())).ReturnsAsync((ChatSession s) => s);

        var panel = await _sut.CreateSessionAsync(AgentId, "Ana", "ana@x.com", null, AiUsageChannel.Panel, 7);
        var web = await _sut.CreateSessionAsync(AgentId, "Visitante", null, null, AiUsageChannel.Web, 7);
        var legacy = await _sut.CreateSessionAsync(AgentId, "Visitante", null, null);

        Assert.Equal(7, panel.PanelUserId);
        Assert.Equal(AiUsageChannel.Panel, panel.Channel);
        Assert.Null(web.PanelUserId);
        Assert.Null(legacy.PanelUserId);
    }

    private void ArrangeUsableDataset()
    {
        var schema = new PowerBISchema
        {
            Tables = new List<PowerBISchemaTable>
            {
                new() { Name = "Exportacoes", Columns = new List<PowerBISchemaColumn> { new() { Name = "Data", DataType = "DateTime" } } }
            }
        };

        _configRepoMock.Setup(r => r.GetByAgentIdAsync(AgentId)).ReturnsAsync(new AgentPowerBIConfig
        {
            AgentId = AgentId, TenantId = "tenant", ClientId = "client", ClientSecretEncrypted = "cipher"
        });
        _protectorMock.Setup(p => p.Unprotect("cipher")).Returns("secret");
        _datasetRepoMock.Setup(r => r.GetByAgentIdAsync(AgentId)).ReturnsAsync(new List<PowerBIDataset>
        {
            new()
            {
                PowerBIDatasetId = 10, AgentId = AgentId, Name = "Comercio Internacional", ToolKey = "comercio_internacional",
                WorkspaceId = "workspace", DatasetId = "dataset", SchemaJson = PowerBISchema.Serialize(schema),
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
