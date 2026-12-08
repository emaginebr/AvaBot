using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using AvaBot.Application.Services;
using AvaBot.Application.Services.AgentFunctions;
using AvaBot.Application.Services.AgentFunctions.Functions;
using AvaBot.Domain.Enums;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;
using AvaBot.Tests.API.Controllers;

namespace AvaBot.Tests.Application.Services.AgentFunctions.Functions;

/// <summary>
/// Conversas, logs BI e pergunta de teste (antes ConversationToolsTest). O agente vem do contexto: uma sessao
/// de outro agente responde como inexistente, mesmo que o dono seja o mesmo (FR-004).
/// </summary>
public class ConversationFunctionsTest
{
    private const long AgentId = AgentFunctionTestContext.AgentId;
    private readonly AgentFunctionTestContext _ctx = new();
    private readonly Mock<IChatSessionRepository<ChatSession>> _sessionRepoMock = new();
    private readonly Mock<IChatMessageRepository<ChatMessage>> _messageRepoMock = new();
    private readonly Mock<IPowerBIQueryLogRepository<PowerBIQueryLog>> _queryLogRepoMock = new();
    private readonly Mock<IAiService> _aiMock = new();

    public ConversationFunctionsTest()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();
        var protectorMock = new Mock<ISecretProtector>();
        var clientMock = new Mock<IPowerBIClient>();
        var configRepoMock = new Mock<IAgentPowerBIConfigRepository<AgentPowerBIConfig>>();
        var datasetRepoMock = new Mock<IPowerBIDatasetRepository<PowerBIDataset>>();
        var telegramRepoMock = new Mock<ITelegramChatRepository<TelegramChat>>();
        telegramRepoMock.Setup(r => r.GetSessionIdsAsync(It.IsAny<IEnumerable<long>>())).ReturnsAsync(new HashSet<long>());

        _ctx.Services.AddSingleton(new SessionQueryService(_ctx.Agents.Object, _sessionRepoMock.Object, _messageRepoMock.Object,
            telegramRepoMock.Object, _ctx.Mapper));
        _ctx.Services.AddSingleton(new PowerBIService(_ctx.Agents.Object, configRepoMock.Object, datasetRepoMock.Object, _queryLogRepoMock.Object,
            clientMock.Object, protectorMock.Object, new PowerBISchemaBuilder(clientMock.Object), NullLogger<PowerBIService>.Instance,
            ControllerTestHelpers.PlanPolicy()));
        var toolProvider = new PowerBIToolProvider(configRepoMock.Object, datasetRepoMock.Object, _queryLogRepoMock.Object, clientMock.Object,
            protectorMock.Object, config, NullLogger<PowerBIToolProvider>.Instance);
        _ctx.Services.AddSingleton(new ChatService(new SearchService(new Mock<IKnowledgeChunkRepository>().Object), _aiMock.Object,
            _sessionRepoMock.Object, _messageRepoMock.Object, _ctx.Agents.Object, toolProvider, config, NullLogger<ChatService>.Instance));

        var agent = AgentFunctionTestContext.NewAgent();
        agent.Slug = "agente";
        _ctx.Arrange(agent);
    }

    [Fact]
    public async Task TestarAgente_ShouldRejectAnInvalidHistoryRole_WithTheControllerMessage_WithoutCallingTheModel()
    {
        var result = await _ctx.RunAsync("testar_agente", new
        {
            question = "pergunta",
            history = new[] { new { role = "system", content = "x" } }
        });

        Assert.Equal("Historico invalido: item 1 tem role 'system' (use 'user' ou 'assistant')", AgentFunctionTestContext.Error(result));
        _aiMock.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task TestarAgente_ShouldRejectAnEmptyHistoryItem()
    {
        var result = await _ctx.RunAsync("testar_agente", new
        {
            question = "pergunta",
            history = new[] { new { role = "user", content = "oi" }, new { role = "assistant", content = " " } }
        });

        Assert.Equal("Historico invalido: item 2 esta vazio", AgentFunctionTestContext.Error(result));
        _aiMock.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("  ")]
    [InlineData(null)]
    public async Task TestarAgente_ShouldRejectAnEmptyQuestion(string? question)
    {
        var result = await _ctx.RunAsync("testar_agente", new Dictionary<string, object?> { ["question"] = question });

        Assert.Equal(ConversationFunctions.QuestionRequiredMessage, AgentFunctionTestContext.Error(result));
    }

    [Fact]
    public async Task TestarAgente_ShouldAnswerNotFound_WhenTheAgentIsNotAccessible()
    {
        var result = await _ctx.RunAsync("testar_agente", new { question = "pergunta" }, agentId: 99);

        Assert.Equal("Agente nao encontrado", AgentFunctionTestContext.Error(result));
    }

    [Fact]
    public async Task TestarAgente_ShouldBeUnavailable_InThePanelChat()
    {
        var result = await _ctx.RunAsync("testar_agente", new { question = "pergunta" }, AgentFunctionSource.Panel);

        Assert.Equal(AgentFunctionRunner.UnavailableMessage("testar_agente"), AgentFunctionTestContext.Error(result));
        _aiMock.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ListarConsultasBi_ShouldRejectAnUnknownStatus()
    {
        var result = await _ctx.RunAsync("listar_consultas_bi", new { page = 1, pageSize = 20, status = "falha" });

        Assert.Equal("Status invalido. Use success, error ou timeout", AgentFunctionTestContext.Error(result));
    }

    [Fact]
    public async Task ListarConsultasBi_ShouldPassTheParsedStatus_ToTheService()
    {
        _queryLogRepoMock.Setup(r => r.GetPagedByAgentAsync(AgentId, 1, 20, (int)PowerBIQueryStatus.Error))
            .ReturnsAsync((new List<PowerBIQueryLog> { new() { PowerBIQueryLogId = 5, Status = PowerBIQueryStatus.Error, ErrorMessage = "boom" } }, 1));

        var result = await _ctx.RunAsync("listar_consultas_bi", new { page = 1, pageSize = 20, status = "error" });

        Assert.Contains("\"powerBIQueryLogId\":5", AgentFunctionTestContext.Json(result));
        _queryLogRepoMock.Verify(r => r.GetPagedByAgentAsync(AgentId, 1, 20, (int)PowerBIQueryStatus.Error), Times.Once);
    }

    [Fact]
    public async Task ListarSessoes_ShouldPassPageAndPageSize_OfTheContextAgent()
    {
        _sessionRepoMock.Setup(r => r.GetByAgentIdAsync(AgentId, 2, 10)).ReturnsAsync(new List<ChatSession>());
        _sessionRepoMock.Setup(r => r.CountByAgentIdAsync(AgentId)).ReturnsAsync(15);

        var json = AgentFunctionTestContext.Json(await _ctx.RunAsync("listar_sessoes", new { page = 2, pageSize = 10 }));

        Assert.Contains("\"total\":15", json);
        Assert.Contains("\"page\":2", json);
        Assert.Contains("\"maxPage\":2", json);
        _sessionRepoMock.Verify(r => r.GetByAgentIdAsync(AgentId, 2, 10), Times.Once);
    }

    [Fact]
    public async Task ListarSessoes_ShouldAcceptNumbersSentAsText()
    {
        _sessionRepoMock.Setup(r => r.GetByAgentIdAsync(AgentId, 3, 5)).ReturnsAsync(new List<ChatSession>());

        var result = await _ctx.RunAsync("listar_sessoes", new { page = "3", pageSize = "5" });

        Assert.True(result.Success, result.ErrorMessage);
        _sessionRepoMock.Verify(r => r.GetByAgentIdAsync(AgentId, 3, 5), Times.Once);
    }

    [Fact]
    public async Task ListarSessoes_ShouldRejectANonNumericPage()
    {
        var result = await _ctx.RunAsync("listar_sessoes", new { page = "primeira" });

        Assert.Equal(AgentFunctionArgs.InvalidMessage("page", "um numero inteiro"), AgentFunctionTestContext.Error(result));
    }

    [Fact]
    public async Task ListarMensagens_ShouldAnswerSessionNotFound_ForASessionOfAnotherAgentOfTheSameOwner()
    {
        // O dono tambem tem o agente 99, mas o token (ou o chat) opera so o agente 12.
        var other = AgentFunctionTestContext.NewAgent(agentId: 99);
        other.Slug = "outro";
        _ctx.Arrange(other);
        _sessionRepoMock.Setup(r => r.GetByIdAsync(50)).ReturnsAsync(new ChatSession { ChatSessionId = 50, AgentId = 99 });

        var result = await _ctx.RunAsync("listar_mensagens", new { sessionId = 50 });

        Assert.Equal("Sessao nao encontrada", AgentFunctionTestContext.Error(result));
        _messageRepoMock.Verify(r => r.GetBySessionIdAsync(It.IsAny<long>(), It.IsAny<int>(), It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public async Task ListarMensagens_ShouldRequireTheSessionId()
    {
        var result = await _ctx.RunAsync("listar_mensagens");

        Assert.Equal(AgentFunctionArgs.RequiredMessage("sessionId"), AgentFunctionTestContext.Error(result));
    }

    [Fact]
    public async Task ListarMensagens_ShouldReturnTheMessages_OfASessionOfTheContextAgent()
    {
        _sessionRepoMock.Setup(r => r.GetByIdAsync(40)).ReturnsAsync(new ChatSession { ChatSessionId = 40, AgentId = AgentId });
        _messageRepoMock.Setup(r => r.GetBySessionIdAsync(40, 1, 50)).ReturnsAsync(new List<ChatMessage>
        {
            new() { ChatMessageId = 1, ChatSessionId = 40, SenderType = SenderType.User, Content = "Oi" }
        });
        _messageRepoMock.Setup(r => r.CountBySessionIdAsync(40)).ReturnsAsync(1);

        var json = AgentFunctionTestContext.Json(await _ctx.RunAsync("listar_mensagens", new { sessionId = 40 }));

        Assert.Contains("Oi", json);
    }
}
