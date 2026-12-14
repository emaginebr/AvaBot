using AvaBot.Application.Services.Email;
using Xunit;
using Moq;
using AutoMapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using AvaBot.API.Controllers;
using AvaBot.Application.Profiles;
using AvaBot.Application.Services;
using AvaBot.Domain.Enums;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Tests.API.Controllers;

public class SessionControllerTest
{
    private readonly Mock<IChatSessionRepository<ChatSession>> _sessionRepoMock;
    private readonly Mock<IChatMessageRepository<ChatMessage>> _messageRepoMock;
    private readonly Mock<IAgentRepository<Agent>> _agentRepoMock;
    private readonly IMapper _mapper;
    private const long OwnerId = 7;
    private readonly SessionController _sut;
    // Feature 033: conta congelada (plano pago vencido); por padrao, nao congelada.
    private readonly Mock<AvaBot.Application.Services.Plans.IAgentFreezeService> _freezeMock = new();

    public SessionControllerTest()
    {
        _sessionRepoMock = new Mock<IChatSessionRepository<ChatSession>>();
        _messageRepoMock = new Mock<IChatMessageRepository<ChatMessage>>();
        _agentRepoMock = new Mock<IAgentRepository<Agent>>();

        var expr = new MapperConfigurationExpression();
        expr.AddProfile<ChatSessionProfile>();
        expr.AddProfile<ChatMessageProfile>();
        expr.AddProfile<AgentProfile>();
        _mapper = new MapperConfiguration(expr, NullLoggerFactory.Instance).CreateMapper();

        var agentService = new AgentService(_agentRepoMock.Object, new Mock<ISecretProtector>().Object, _mapper, Mock.Of<IEmailNotificationService>(),
            Microsoft.Extensions.Options.Options.Create(new AvaBot.DTO.Settings.AvaBotModelsSettings()), AvaBot.Tests.API.Controllers.ControllerTestHelpers.PlanPolicy(), Mock.Of<AvaBot.Infra.Interfaces.Repository.IAgentPlanChangeRepository<AvaBot.Domain.Models.AgentPlanChange>>());

        var chunkRepositoryMock = new Mock<IKnowledgeChunkRepository>();
        var openAIMock = new Mock<IAiService>();
        var searchService = new SearchService(chunkRepositoryMock.Object);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();
        var powerBIToolProvider = new PowerBIToolProvider(
            new Mock<IAgentPowerBIConfigRepository<AgentPowerBIConfig>>().Object,
            new Mock<IPowerBIDatasetRepository<PowerBIDataset>>().Object,
            new Mock<IPowerBIQueryLogRepository<PowerBIQueryLog>>().Object,
            new Mock<IPowerBIClient>().Object,
            new Mock<ISecretProtector>().Object,
            config,
            NullLogger<PowerBIToolProvider>.Instance);
        var chatService = new ChatService(searchService, openAIMock.Object, _sessionRepoMock.Object, _messageRepoMock.Object, _agentRepoMock.Object, powerBIToolProvider, config, NullLogger<ChatService>.Instance);

        var sessionQuery = new SessionQueryService(_agentRepoMock.Object, _sessionRepoMock.Object, _messageRepoMock.Object,
            new Mock<ITelegramChatRepository<TelegramChat>>().Object, _mapper);

        _freezeMock.Setup(f => f.GetAsync(It.IsAny<Agent>())).ReturnsAsync(AvaBot.Application.Services.Plans.AgentFreezeState.NotFrozen);
        var chat = new AvaBot.Tests.Application.Services.ChatProtection.ChatTestFactory();
        _sut = new SessionController(_sessionRepoMock.Object, _messageRepoMock.Object, agentService, chatService, sessionQuery, _mapper,
            chat.RateLimiter(), chat.BlockService(), chat.AgentLimits(), _freezeMock.Object).WithUser(OwnerId);

        // Por padrao os agentes 1 e 10 sao do usuario do token; o 99 nao e.
        _agentRepoMock.Setup(r => r.GetByIdAsync(1, OwnerId)).ReturnsAsync(new Agent { AgentId = 1, OwnerUserId = OwnerId });
        _agentRepoMock.Setup(r => r.GetByIdAsync(10, OwnerId)).ReturnsAsync(new Agent { AgentId = 10, OwnerUserId = OwnerId });
        _agentRepoMock.Setup(r => r.GetByIdAsync(99, OwnerId)).ReturnsAsync((Agent?)null);
        // Sessoes 1 e 10 pertencem a agentes do usuario; a 50 pertence ao agente 99.
        _sessionRepoMock.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(new ChatSession { ChatSessionId = 1, AgentId = 1 });
        _sessionRepoMock.Setup(r => r.GetByIdAsync(10)).ReturnsAsync(new ChatSession { ChatSessionId = 10, AgentId = 10 });
        _sessionRepoMock.Setup(r => r.GetByIdAsync(50)).ReturnsAsync(new ChatSession { ChatSessionId = 50, AgentId = 99 });
    }

    [Fact]
    public async Task GetSessions_ShouldReturnOk_WithPaginatedResult()
    {
        // Arrange
        var sessions = new List<ChatSession>
        {
            new() { ChatSessionId = 1, AgentId = 10, UserName = "User" }
        };
        _sessionRepoMock.Setup(r => r.GetByAgentIdAsync(10, 1, 20)).ReturnsAsync(sessions);
        _sessionRepoMock.Setup(r => r.CountByAgentIdAsync(10)).ReturnsAsync(1);
        _messageRepoMock.Setup(r => r.CountBySessionIdAsync(1)).ReturnsAsync(5);

        // Act
        var result = await _sut.GetSessions(10);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        var response = Assert.IsType<Result<PaginatedResult<ChatSessionInfo>>>(okResult.Value);
        Assert.True(response.Sucesso);
        Assert.Single(response.Dados!.Items);
        Assert.Equal(5, response.Dados.Items[0].MessageCount);
    }

    [Fact]
    public async Task GetSessions_ShouldCapPageSize_At100()
    {
        // Arrange
        _sessionRepoMock.Setup(r => r.GetByAgentIdAsync(1, 1, 100)).ReturnsAsync(new List<ChatSession>());
        _sessionRepoMock.Setup(r => r.CountByAgentIdAsync(1)).ReturnsAsync(0);

        // Act
        var result = await _sut.GetSessions(1, maxPage: 500);

        // Assert
        _sessionRepoMock.Verify(r => r.GetByAgentIdAsync(1, 1, 100), Times.Once);
    }

    [Fact]
    public async Task GetMessages_ShouldReturnOk_WithPaginatedMessages()
    {
        // Arrange
        var messages = new List<ChatMessage>
        {
            new() { ChatMessageId = 1, ChatSessionId = 10, SenderType = SenderType.User, Content = "Hello" },
            new() { ChatMessageId = 2, ChatSessionId = 10, SenderType = SenderType.Assistant, Content = "Hi" }
        };
        _messageRepoMock.Setup(r => r.GetBySessionIdAsync(10, 1, 50)).ReturnsAsync(messages);
        _messageRepoMock.Setup(r => r.CountBySessionIdAsync(10)).ReturnsAsync(2);

        // Act
        var result = await _sut.GetMessages(10);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        var response = Assert.IsType<Result<PaginatedResult<ChatMessageInfo>>>(okResult.Value);
        Assert.True(response.Sucesso);
        Assert.Equal(2, response.Dados!.Items.Count);
    }

    [Fact]
    public async Task GetMessages_ShouldCapPageSize_At200()
    {
        // Arrange
        _messageRepoMock.Setup(r => r.GetBySessionIdAsync(1, 1, 200)).ReturnsAsync(new List<ChatMessage>());
        _messageRepoMock.Setup(r => r.CountBySessionIdAsync(1)).ReturnsAsync(0);

        // Act
        var result = await _sut.GetMessages(1, maxPage: 999);

        // Assert
        _messageRepoMock.Verify(r => r.GetBySessionIdAsync(1, 1, 200), Times.Once);
    }
    [Fact]
    public async Task GetSessions_ShouldReturnNotFound_WhenAgentBelongsToAnotherOwner()
    {
        var result = await _sut.GetSessions(99);

        var notFound = Assert.IsType<NotFoundObjectResult>(result);
        Assert.Equal("Agente nao encontrado", Assert.IsType<Result<object>>(notFound.Value).Mensagem);
        _sessionRepoMock.Verify(r => r.GetByAgentIdAsync(It.IsAny<long>(), It.IsAny<int>(), It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public async Task GetMessages_ShouldReturnNotFound_WhenTheSessionBelongsToAnotherOwnersAgent()
    {
        var result = await _sut.GetMessages(50);

        var notFound = Assert.IsType<NotFoundObjectResult>(result);
        Assert.Equal("Sessao nao encontrada", Assert.IsType<Result<object>>(notFound.Value).Mensagem);
        _messageRepoMock.Verify(r => r.GetBySessionIdAsync(It.IsAny<long>(), It.IsAny<int>(), It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public async Task GetMessages_ShouldReturnNotFound_WhenTheSessionDoesNotExist()
    {
        _sessionRepoMock.Setup(r => r.GetByIdAsync(404)).ReturnsAsync((ChatSession?)null);

        Assert.IsType<NotFoundObjectResult>(await _sut.GetMessages(404));
    }

    // ---------- Sessao do painel (feature 029, research R5) ----------

    private ChatSession? _createdSession;

    private void ArrangeStart(string slug = "loja", long memberId = OwnerId)
    {
        var agent = new Agent { AgentId = 10, OwnerUserId = OwnerId, Name = "Loja", Slug = slug, Status = 1 };
        _agentRepoMock.Setup(r => r.GetBySlugAsync(slug)).ReturnsAsync(agent);
        _agentRepoMock.Setup(r => r.GetBySlugAsync(slug, memberId)).ReturnsAsync(agent);
        _sessionRepoMock.Setup(r => r.CreateAsync(It.IsAny<ChatSession>()))
            .Callback<ChatSession>(s => _createdSession = s)
            .ReturnsAsync((ChatSession s) => { s.ChatSessionId = 77; return s; });
    }

    [Fact]
    public async Task StartSession_Panel_ShouldRecordThePanelUser()
    {
        ArrangeStart();

        var result = await _sut.StartSession("loja", new ChatSessionStartInfo { Channel = "panel" });

        Assert.IsType<CreatedResult>(result);
        var session = _createdSession;
        Assert.NotNull(session);
        Assert.Equal(OwnerId, session!.PanelUserId);
        Assert.Equal(AiUsageChannel.Panel, session.Channel);
        Assert.Equal(10, session.AgentId);
    }

    [Fact]
    public async Task StartSession_Panel_ShouldReturn401_WithoutALoggedUser()
    {
        ArrangeStart();
        _sut.WithoutUser();

        var result = await _sut.StartSession("loja", new ChatSessionStartInfo { Channel = "panel" });

        Assert.IsType<UnauthorizedObjectResult>(result);
        _sessionRepoMock.Verify(r => r.CreateAsync(It.IsAny<ChatSession>()), Times.Never);
    }

    [Fact]
    public async Task StartSession_Panel_ShouldReturnNotFound_WhenTheUserIsNotAMember()
    {
        ArrangeStart(memberId: 555);

        var result = await _sut.StartSession("loja", new ChatSessionStartInfo { Channel = "panel" });

        Assert.IsType<NotFoundObjectResult>(result);
        _sessionRepoMock.Verify(r => r.CreateAsync(It.IsAny<ChatSession>()), Times.Never);
    }

    [Theory]
    [InlineData("web")]
    [InlineData("widget")]
    [InlineData(null)]
    public async Task StartSession_Public_ShouldNotRecordAPanelUser_EvenWhenLoggedIn(string? channel)
    {
        ArrangeStart();

        var result = await _sut.StartSession("loja", new ChatSessionStartInfo { Channel = channel });

        Assert.IsType<CreatedResult>(result);
        Assert.Null(_createdSession!.PanelUserId);
    }

    // ---------- Conta congelada (feature 033, T038) ----------

    private void ArrangeFrozen() =>
        _freezeMock.Setup(f => f.GetAsync(It.IsAny<Agent>()))
            .ReturnsAsync(new AvaBot.Application.Services.Plans.AgentFreezeState(true, new DateOnly(2026, 12, 4)));

    [Theory]
    [InlineData("web")]
    [InlineData("widget")]
    [InlineData(null)]
    public async Task StartSession_Public_ShouldRefuseLikeASuspendedAgent_WhenFrozen(string? channel)
    {
        ArrangeStart();
        ArrangeFrozen();

        var result = await _sut.StartSession("loja", new ChatSessionStartInfo { Channel = channel });

        var bad = Assert.IsType<BadRequestObjectResult>(result);
        var body = Assert.IsType<Result<object>>(bad.Value);
        Assert.False(body.Sucesso);
        Assert.Equal("Agente temporariamente indisponivel", body.Mensagem);
        _sessionRepoMock.Verify(r => r.CreateAsync(It.IsAny<ChatSession>()), Times.Never);
    }

    [Fact]
    public async Task StartSession_Panel_ShouldStillOpen_WhenFrozen_ForTheWarningToComeThroughTheWebSocket()
    {
        ArrangeStart();
        ArrangeFrozen();

        var result = await _sut.StartSession("loja", new ChatSessionStartInfo { Channel = "panel" });

        Assert.IsType<CreatedResult>(result);
        Assert.Equal(OwnerId, _createdSession!.PanelUserId);
    }

    [Fact]
    public async Task StartSession_Public_ShouldOpen_WhenNotFrozen()
    {
        ArrangeStart();

        Assert.IsType<CreatedResult>(await _sut.StartSession("loja", new ChatSessionStartInfo { Channel = "web" }));
        _freezeMock.Verify(f => f.GetAsync(It.Is<Agent>(a => a.AgentId == 10)), Times.Once);
    }

    [Fact]
    public async Task ResumeSession_ShouldRefuse_WhenFrozen()
    {
        ArrangeStart();
        ArrangeFrozen();

        var result = await _sut.ResumeSession("loja", "token-de-retomada");

        var bad = Assert.IsType<BadRequestObjectResult>(result);
        Assert.Equal("Agente temporariamente indisponivel", Assert.IsType<Result<object>>(bad.Value).Mensagem);
        _sessionRepoMock.Verify(r => r.GetByResumeTokenAsync(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task ResumeSession_ShouldResume_WhenNotFrozen()
    {
        ArrangeStart();
        _sessionRepoMock.Setup(r => r.GetByResumeTokenAsync("token-de-retomada"))
            .ReturnsAsync(new ChatSession { ChatSessionId = 77, AgentId = 10, ResumeToken = "token-de-retomada" });
        _messageRepoMock.Setup(r => r.GetLastBySessionIdAsync(77, 10)).ReturnsAsync(new List<ChatMessage>());

        Assert.IsType<OkObjectResult>(await _sut.ResumeSession("loja", "token-de-retomada"));
    }
}
