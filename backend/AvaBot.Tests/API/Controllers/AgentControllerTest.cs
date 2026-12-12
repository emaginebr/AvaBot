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
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Tests.API.Controllers;

public class AgentControllerTest
{
    private readonly Mock<IAgentRepository<Agent>> _repositoryMock;
    private readonly IMapper _mapper;
    private readonly AgentService _agentService;
    private readonly SearchService _searchService;
    private readonly ChatService _chatService;
    private const long OwnerId = 7;
    private readonly AgentController _sut;

    public AgentControllerTest()
    {
        _repositoryMock = new Mock<IAgentRepository<Agent>>();
        var expr = new MapperConfigurationExpression();
        expr.AddProfile<AgentProfile>();
        _mapper = new MapperConfiguration(expr, NullLoggerFactory.Instance).CreateMapper();
        var chunkRepositoryMock = new Mock<IKnowledgeChunkRepository>();
        var openAIMock = new Mock<IAiService>();
        _agentService = new AgentService(_repositoryMock.Object, new Mock<ISecretProtector>().Object, _mapper, Mock.Of<IEmailNotificationService>(),
            Microsoft.Extensions.Options.Options.Create(new AvaBot.DTO.Settings.AvaBotModelsSettings()), AvaBot.Tests.API.Controllers.ControllerTestHelpers.PlanPolicy(), Mock.Of<AvaBot.Infra.Interfaces.Repository.IAgentPlanChangeRepository<AvaBot.Domain.Models.AgentPlanChange>>());
        _searchService = new SearchService(chunkRepositoryMock.Object);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();
        var powerBIToolProvider = new PowerBIToolProvider(
            new Mock<IAgentPowerBIConfigRepository<AgentPowerBIConfig>>().Object,
            new Mock<IPowerBIDatasetRepository<PowerBIDataset>>().Object,
            new Mock<IPowerBIQueryLogRepository<PowerBIQueryLog>>().Object,
            new Mock<IPowerBIClient>().Object,
            new Mock<ISecretProtector>().Object,
            config,
            NullLogger<PowerBIToolProvider>.Instance);
        _chatService = new ChatService(
            _searchService, openAIMock.Object,
            new Mock<IChatSessionRepository<ChatSession>>().Object,
            new Mock<IChatMessageRepository<ChatMessage>>().Object,
            _repositoryMock.Object,
            powerBIToolProvider,
            config, NullLogger<ChatService>.Instance);
        _sut = new AgentController(_agentService, _searchService, _chatService, ControllerTestHelpers.AiConfigService(_repositoryMock.Object),
            ControllerTestHelpers.ImageService(_repositoryMock.Object), ControllerTestHelpers.PlanPolicy(),
            new AvaBot.API.Validators.AgentInsertInfoValidator(Microsoft.Extensions.Options.Options.Create(AvaBot.DTO.Settings.PlansSettings.CreateDefault())), _mapper).WithUser(OwnerId);
    }

    [Fact]
    public async Task GetAll_ShouldReturnOk_WithAgentList()
    {
        var agents = new List<Agent>
        {
            new() { AgentId = 1, Name = "Agent 1", Slug = "agent-1", SystemPrompt = "Prompt" }
        };
        _repositoryMock.Setup(r => r.GetAllByMemberAsync(OwnerId)).ReturnsAsync(agents);

        var result = await _sut.GetAll();

        var okResult = Assert.IsType<OkObjectResult>(result);
        var response = Assert.IsType<Result<List<AgentInfo>>>(okResult.Value);
        Assert.True(response.Sucesso);
        Assert.Single(response.Dados!);
    }

    [Fact]
    public async Task GetAll_ShouldMarkOwnedAndSharedAgents()
    {
        var owner = new User { UserId = 99, Name = "Ana" };
        var agents = new List<Agent>
        {
            new() { AgentId = 1, Name = "Meu", Slug = "meu", SystemPrompt = "P", OwnerUserId = OwnerId },
            new() { AgentId = 2, Name = "Compartilhado", Slug = "comp", SystemPrompt = "P", OwnerUserId = 99, Owner = owner }
        };
        _repositoryMock.Setup(r => r.GetAllByMemberAsync(OwnerId)).ReturnsAsync(agents);

        var result = await _sut.GetAll();

        var response = Assert.IsType<Result<List<AgentInfo>>>(Assert.IsType<OkObjectResult>(result).Value);
        Assert.True(response.Dados![0].IsOwner);
        Assert.False(response.Dados[1].IsOwner);
        Assert.Equal("Ana", response.Dados[1].OwnerName);
    }

    [Fact]
    public async Task GetBySlug_ShouldReturnNotFound_WhenAgentNotExists()
    {
        _repositoryMock.Setup(r => r.GetBySlugAsync("nonexistent")).ReturnsAsync((Agent?)null);

        var result = await _sut.GetBySlug("nonexistent");

        Assert.IsType<NotFoundObjectResult>(result);
    }

    [Fact]
    public async Task GetBySlug_ShouldReturnOk_WhenAgentExists()
    {
        var agent = new Agent { AgentId = 1, Slug = "test", Name = "Test" };
        _repositoryMock.Setup(r => r.GetBySlugAsync("test")).ReturnsAsync(agent);

        var result = await _sut.GetBySlug("test");

        var okResult = Assert.IsType<OkObjectResult>(result);
        var response = Assert.IsType<Result<AgentChatConfigInfo>>(okResult.Value);
        Assert.True(response.Sucesso);
        Assert.Equal("test", response.Dados!.Slug);
    }

    [Fact]
    public async Task GetBySlug_ShouldNeverExposeCredentialsOrInternalData_BecauseTheRouteIsAnonymous()
    {
        var agent = new Agent
        {
            AgentId = 1, Slug = "test", Name = "Nome Escolhido", OwnerUserId = 9, PlanKey = "max",
            TelegramBotName = "MeuBot_bot", TelegramBotToken = "123456:SEGREDO-TELEGRAM",
            TelegramWebhookSecret = "SEGREDO-WEBHOOK", WhatsappToken = "SEGREDO-WPP",
            AiApiKeyEncrypted = "SEGREDO-IA", SystemPrompt = "PROMPT-INTERNO"
        };
        _repositoryMock.Setup(r => r.GetBySlugAsync("test")).ReturnsAsync(agent);

        var okResult = Assert.IsType<OkObjectResult>(await _sut.GetBySlug("test"));
        var json = System.Text.Json.JsonSerializer.Serialize(okResult.Value);

        foreach (var secret in new[] { "SEGREDO-TELEGRAM", "SEGREDO-WEBHOOK", "SEGREDO-WPP", "SEGREDO-IA", "PROMPT-INTERNO" })
            Assert.DoesNotContain(secret, json);
        foreach (var key in new[] { "telegramBotToken", "telegramWebhookSecret", "whatsappToken", "planKey", "ownerName", "systemPrompt" })
            Assert.DoesNotContain(key, json);
    }

    [Fact]
    public void AgentInfo_ShouldCarryOnlyPresenceFlags_ForTheIntegrationCredentials()
    {
        var agent = new Agent
        {
            AgentId = 1, Slug = "test", Name = "Test",
            TelegramBotToken = "123456:SEGREDO-TELEGRAM", TelegramWebhookSecret = "SEGREDO-WEBHOOK", WhatsappToken = "SEGREDO-WPP"
        };

        var info = _mapper.Map<AgentInfo>(agent);
        var json = System.Text.Json.JsonSerializer.Serialize(info);

        Assert.True(info.HasTelegramBotToken);
        Assert.True(info.HasTelegramWebhookSecret);
        Assert.True(info.HasWhatsappToken);
        foreach (var secret in new[] { "SEGREDO-TELEGRAM", "SEGREDO-WEBHOOK", "SEGREDO-WPP" })
            Assert.DoesNotContain(secret, json);
    }

    [Fact]
    public async Task GetChatConfig_ShouldReturnNotFound_WhenAgentNotExists()
    {
        _repositoryMock.Setup(r => r.GetBySlugAsync("missing")).ReturnsAsync((Agent?)null);
        Assert.IsType<NotFoundObjectResult>(await _sut.GetChatConfig("missing"));
    }

    [Fact]
    public async Task GetChatConfig_ShouldReturnFailure_WhenAgentInactive()
    {
        var agent = new Agent { AgentId = 1, Slug = "inactive", Status = 0 };
        _repositoryMock.Setup(r => r.GetBySlugAsync("inactive")).ReturnsAsync(agent);

        var result = await _sut.GetChatConfig("inactive");

        var okResult = Assert.IsType<OkObjectResult>(result);
        var response = Assert.IsType<Result<object>>(okResult.Value);
        Assert.False(response.Sucesso);
    }

    [Fact]
    public async Task GetChatConfig_ShouldReturnConfig_WhenAgentActive()
    {
        var agent = new Agent
        {
            AgentId = 1, Slug = "active", Name = "Active Agent", Status = 1,
            CollectName = true, CollectEmail = true, CollectPhone = false
        };
        _repositoryMock.Setup(r => r.GetBySlugAsync("active")).ReturnsAsync(agent);

        var result = await _sut.GetChatConfig("active");

        var okResult = Assert.IsType<OkObjectResult>(result);
        var response = Assert.IsType<Result<AgentChatConfigInfo>>(okResult.Value);
        Assert.True(response.Sucesso);
        Assert.True(response.Dados!.CollectName);
    }

    [Fact]
    public async Task Create_ShouldReturnCreated_WithAutoGeneratedSlug()
    {
        var info = new AgentInsertInfo { Name = "New Agent", PlanKey = PlanKeys.Max, BillingCycle = "monthly" };
        _repositoryMock.Setup(r => r.SlugExistsAsync("new-agent", null)).ReturnsAsync(false);
        _repositoryMock.Setup(r => r.CreateAsync(It.IsAny<Agent>()))
            .ReturnsAsync((Agent a) => { a.AgentId = 1; return a; });

        var result = await _sut.Create(info);

        var createdResult = Assert.IsType<CreatedResult>(result);
        var response = Assert.IsType<Result<AgentInfo>>(createdResult.Value);
        Assert.True(response.Sucesso);
        Assert.Equal("new-agent", response.Dados!.Slug);
    }

    [Fact]
    public async Task Update_ShouldReturnNotFound_WhenAgentNotExists()
    {
        _repositoryMock.Setup(r => r.GetByIdAsync(999, OwnerId)).ReturnsAsync((Agent?)null);

        var result = await _sut.Update(999, new AgentInsertInfo { Name = "X" });

        Assert.IsType<NotFoundObjectResult>(result);
    }

    [Fact]
    public async Task Update_ShouldReturnOk_WhenAgentExists()
    {
        var existing = new Agent { AgentId = 1, Name = "Old", Slug = "old" };
        _repositoryMock.Setup(r => r.GetByIdAsync(1, OwnerId)).ReturnsAsync(existing);
        _repositoryMock.Setup(r => r.SlugExistsAsync("new-name", 1L)).ReturnsAsync(false);
        _repositoryMock.Setup(r => r.UpdateAsync(It.IsAny<Agent>())).ReturnsAsync((Agent a) => a);

        var result = await _sut.Update(1, new AgentInsertInfo { Name = "New Name" });

        var okResult = Assert.IsType<OkObjectResult>(result);
        var response = Assert.IsType<Result<AgentInfo>>(okResult.Value);
        Assert.True(response.Sucesso);
        Assert.Equal("new-name", response.Dados!.Slug);
    }

    [Fact]
    public async Task Create_ShouldStoreTheOwnerFromTheToken()
    {
        Agent? created = null;
        _repositoryMock.Setup(r => r.SlugExistsAsync("mine", null)).ReturnsAsync(false);
        _repositoryMock.Setup(r => r.CreateAsync(It.IsAny<Agent>()))
            .Callback<Agent>(a => created = a)
            .ReturnsAsync((Agent a) => { a.AgentId = 1; return a; });

        await _sut.Create(new AgentInsertInfo { Name = "Mine", PlanKey = PlanKeys.Max, BillingCycle = "monthly" });

        Assert.Equal(OwnerId, created!.OwnerUserId);
    }

    [Fact]
    public async Task Update_ShouldReturnNotFound_WhenAgentBelongsToAnotherOwner()
    {
        // FR-011: mesma resposta de agente inexistente
        _repositoryMock.Setup(r => r.GetByIdAsync(5, OwnerId)).ReturnsAsync((Agent?)null);

        var result = await _sut.Update(5, new AgentInsertInfo { Name = "X" });

        var notFound = Assert.IsType<NotFoundObjectResult>(result);
        Assert.Equal("Agente nao encontrado", Assert.IsType<Result<object>>(notFound.Value).Mensagem);
    }

    [Fact]
    public async Task Search_ShouldReturnNotFound_WhenAgentBelongsToAnotherOwner()
    {
        _repositoryMock.Setup(r => r.GetByIdAsync(5, OwnerId)).ReturnsAsync((Agent?)null);

        var result = await _sut.Search(5, "pergunta");

        var notFound = Assert.IsType<NotFoundObjectResult>(result);
        Assert.Equal("Agente nao encontrado", Assert.IsType<Result<object>>(notFound.Value).Mensagem);
    }

    [Fact]
    public async Task GetAll_ShouldReturnUnauthorized_WhenTheTokenHasNoUserId()
    {
        var result = await _sut.WithoutUser().GetAll();

        Assert.IsType<UnauthorizedObjectResult>(result);
    }

    // --- Suspensao so pelo dono; exclusao removida (feature 023) ---

    [Fact]
    public async Task Suspend_ShouldReturnOk_ForOwner()
    {
        var agent = new Agent { AgentId = 1, Status = 1, Name = "A", Slug = "a", OwnerUserId = OwnerId };
        _repositoryMock.Setup(r => r.GetByIdAsync(1, OwnerId)).ReturnsAsync(agent);
        _repositoryMock.Setup(r => r.UpdateAsync(It.IsAny<Agent>())).ReturnsAsync((Agent a) => a);

        var response = Assert.IsType<Result<AgentInfo>>(Assert.IsType<OkObjectResult>(await _sut.Suspend(1)).Value);
        Assert.Equal(0, response.Dados!.Status);

        response = Assert.IsType<Result<AgentInfo>>(Assert.IsType<OkObjectResult>(await _sut.Reactivate(1)).Value);
        Assert.Equal(1, response.Dados!.Status);
    }

    [Fact]
    public async Task Suspend_ShouldReturnForbidden_ForMemberWhoIsNotOwner()
    {
        var agent = new Agent { AgentId = 1, Status = 1, Name = "A", Slug = "a", OwnerUserId = 99 };
        _repositoryMock.Setup(r => r.GetByIdAsync(1, OwnerId)).ReturnsAsync(agent);

        Assert.Equal(403, Assert.IsType<ObjectResult>(await _sut.Suspend(1)).StatusCode);
        Assert.Equal(403, Assert.IsType<ObjectResult>(await _sut.Reactivate(1)).StatusCode);
        Assert.Equal(1, agent.Status);
    }

    [Fact]
    public async Task Suspend_ShouldReturnNotFound_ForNonMember()
    {
        _repositoryMock.Setup(r => r.GetByIdAsync(999, OwnerId)).ReturnsAsync((Agent?)null);

        Assert.IsType<NotFoundObjectResult>(await _sut.Suspend(999));
    }

    [Fact]
    public void AgentController_ShouldNotExposeAnyDeleteEndpoint()
    {
        var deletes = typeof(AgentController).GetMethods()
            .Where(m => m.GetCustomAttributes(typeof(Microsoft.AspNetCore.Mvc.HttpDeleteAttribute), false).Length > 0);
        Assert.Empty(deletes);
    }

    // ---------- Conta congelada (feature 033, T038) ----------

    [Fact]
    public async Task GetChatConfig_ShouldAnswerLikeASuspendedAgent_WhenFrozen()
    {
        var agent = new Agent { AgentId = 1, Slug = "active", Name = "Active Agent", Status = 1, PlanKey = "pro" };
        _repositoryMock.Setup(r => r.GetBySlugAsync("active")).ReturnsAsync(agent);
        var freeze = new Mock<AvaBot.Application.Services.Plans.IAgentFreezeService>();
        freeze.Setup(f => f.GetAsync(agent)).ReturnsAsync(new AvaBot.Application.Services.Plans.AgentFreezeState(true, new DateOnly(2026, 12, 4)));
        var sut = new AgentController(_agentService, _searchService, _chatService, ControllerTestHelpers.AiConfigService(_repositoryMock.Object),
            ControllerTestHelpers.ImageService(_repositoryMock.Object), ControllerTestHelpers.PlanPolicy(),
            new AvaBot.API.Validators.AgentInsertInfoValidator(Microsoft.Extensions.Options.Options.Create(AvaBot.DTO.Settings.PlansSettings.CreateDefault())),
            _mapper, freeze.Object);

        var result = await sut.GetChatConfig("active");

        var ok = Assert.IsType<OkObjectResult>(result);
        var response = Assert.IsType<Result<object>>(ok.Value);
        Assert.False(response.Sucesso);
        Assert.Equal("Agente temporariamente indisponivel", response.Mensagem);
    }
    // ---------- Aparencia do widget (feature 039, T014) ----------

    [Fact]
    public async Task GetChatConfig_ShouldReturnTheDefaultAppearance_WhenTheAgentHasNoConfiguration()
    {
        var agent = new Agent { AgentId = 1, Slug = "plain", Name = "Plain", Status = 1 };
        _repositoryMock.Setup(r => r.GetBySlugAsync("plain")).ReturnsAsync(agent);

        var ok = Assert.IsType<OkObjectResult>(await _sut.GetChatConfig("plain"));
        var config = Assert.IsType<Result<AgentChatConfigInfo>>(ok.Value).Dados!;

        Assert.Equal("#3668fc", config.Color);
        Assert.Equal("large", config.AvatarStyle);
        Assert.False(config.AllowClose);
        Assert.Equal("Olá! Como posso ajudar?", config.Greeting);
    }

    [Fact]
    public async Task GetChatConfig_ShouldReturnTheSavedAppearance_WhenTheAgentIsConfigured()
    {
        var agent = new Agent
        {
            AgentId = 1, Slug = "styled", Name = "Styled", Status = 1,
            WidgetColor = "#0f766e", WidgetAvatarStyle = AvaBot.Domain.Enums.AgentWidgetAvatarStyle.Round,
            WidgetAllowClose = true, WidgetGreeting = "Oi! Quer ajuda com seu pedido?"
        };
        _repositoryMock.Setup(r => r.GetBySlugAsync("styled")).ReturnsAsync(agent);

        var ok = Assert.IsType<OkObjectResult>(await _sut.GetChatConfig("styled"));
        var config = Assert.IsType<Result<AgentChatConfigInfo>>(ok.Value).Dados!;

        Assert.Equal("#0f766e", config.Color);
        Assert.Equal("round", config.AvatarStyle);
        Assert.True(config.AllowClose);
        Assert.Equal("Oi! Quer ajuda com seu pedido?", config.Greeting);
    }

    [Theory]
    [InlineData(AvaBot.Domain.Enums.AgentWidgetAvatarStyle.Large, "large")]
    [InlineData(AvaBot.Domain.Enums.AgentWidgetAvatarStyle.Small, "small")]
    [InlineData(AvaBot.Domain.Enums.AgentWidgetAvatarStyle.Round, "round")]
    public async Task GetChatConfig_ShouldReturnTheAvatarStyleKey(AvaBot.Domain.Enums.AgentWidgetAvatarStyle style, string expected)
    {
        var agent = new Agent { AgentId = 1, Slug = "styled", Name = "Styled", Status = 1, WidgetAvatarStyle = style };
        _repositoryMock.Setup(r => r.GetBySlugAsync("styled")).ReturnsAsync(agent);

        var ok = Assert.IsType<OkObjectResult>(await _sut.GetChatConfig("styled"));

        Assert.Equal(expected, Assert.IsType<Result<AgentChatConfigInfo>>(ok.Value).Dados!.AvatarStyle);
    }

    [Fact]
    public async Task GetChatConfig_ShouldNeverExposePlanOwnerOrEmail_BecauseTheRouteIsAnonymous()
    {
        var owner = new User { UserId = 9, Name = "DONO-SECRETO", Email = "dono@secreto.com" };
        var agent = new Agent
        {
            AgentId = 1, Slug = "styled", Name = "Styled", Status = 1, OwnerUserId = 9, Owner = owner,
            PlanKey = "max", WidgetColor = "#0f766e"
        };
        _repositoryMock.Setup(r => r.GetBySlugAsync("styled")).ReturnsAsync(agent);

        var ok = Assert.IsType<OkObjectResult>(await _sut.GetChatConfig("styled"));
        var json = System.Text.Json.JsonSerializer.Serialize(ok.Value);

        Assert.Contains("\"color\"", json);
        foreach (var value in new[] { "DONO-SECRETO", "dono@secreto.com" })
            Assert.DoesNotContain(value, json);
        foreach (var key in new[] { "planKey", "billingCycle", "ownerName", "ownerUserId", "owner", "email", "members" })
            Assert.DoesNotContain($"\"{key}\"", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetChatConfig_ShouldSetPublicCacheOfOneMinute_OnSuccess()
    {
        var agent = new Agent { AgentId = 1, Slug = "active", Name = "Active", Status = 1 };
        _repositoryMock.Setup(r => r.GetBySlugAsync("active")).ReturnsAsync(agent);

        Assert.IsType<OkObjectResult>(await _sut.GetChatConfig("active"));

        Assert.Equal("public, max-age=60", _sut.Response.Headers.CacheControl.ToString());
    }

    [Fact]
    public async Task GetChatConfig_ShouldNotSetCache_WhenTheAgentIsSuspended()
    {
        var agent = new Agent { AgentId = 1, Slug = "inactive", Name = "Inactive", Status = 0 };
        _repositoryMock.Setup(r => r.GetBySlugAsync("inactive")).ReturnsAsync(agent);

        var ok = Assert.IsType<OkObjectResult>(await _sut.GetChatConfig("inactive"));

        Assert.False(Assert.IsType<Result<object>>(ok.Value).Sucesso);
        Assert.True(string.IsNullOrEmpty(_sut.Response.Headers.CacheControl.ToString()));
    }

    [Fact]
    public async Task GetChatConfig_ShouldNotSetCache_WhenTheAgentDoesNotExist()
    {
        _repositoryMock.Setup(r => r.GetBySlugAsync("missing")).ReturnsAsync((Agent?)null);

        Assert.IsType<NotFoundObjectResult>(await _sut.GetChatConfig("missing"));

        Assert.True(string.IsNullOrEmpty(_sut.Response.Headers.CacheControl.ToString()));
    }

    [Theory]
    [InlineData("azul", "Cor inválida. Use o formato #RRGGBB.")]
    [InlineData("#fff", "Cor inválida. Use o formato #RRGGBB.")]
    public async Task Update_ShouldReturnBadRequest_WhenTheWidgetColorIsInvalid(string color, string message)
    {
        var existing = new Agent { AgentId = 1, Name = "Old", Slug = "old" };
        _repositoryMock.Setup(r => r.GetByIdAsync(1, OwnerId)).ReturnsAsync(existing);

        var result = await _sut.Update(1, new AgentInsertInfo { Name = "Old", WidgetColor = color });

        var bad = Assert.IsType<BadRequestObjectResult>(result);
        var response = Assert.IsType<Result<object>>(bad.Value);
        Assert.False(response.Sucesso);
        Assert.Equal(message, response.Mensagem);
        _repositoryMock.Verify(r => r.UpdateAsync(It.IsAny<Agent>()), Times.Never);
    }

    [Fact]
    public async Task Update_ShouldReturnBadRequest_WhenTheAvatarStyleIsInvalid()
    {
        var result = await _sut.Update(1, new AgentInsertInfo { Name = "Old", WidgetAvatarStyle = 4 });

        var bad = Assert.IsType<BadRequestObjectResult>(result);
        Assert.Equal("Estilo do avatar inválido.", Assert.IsType<Result<object>>(bad.Value).Mensagem);
        _repositoryMock.Verify(r => r.UpdateAsync(It.IsAny<Agent>()), Times.Never);
    }

    [Fact]
    public async Task Update_ShouldReturnBadRequest_WhenTheGreetingIsTooLong()
    {
        var result = await _sut.Update(1, new AgentInsertInfo { Name = "Old", WidgetGreeting = new string('a', 121) });

        var bad = Assert.IsType<BadRequestObjectResult>(result);
        Assert.Equal("A mensagem do balão deve ter até 120 caracteres.", Assert.IsType<Result<object>>(bad.Value).Mensagem);
        _repositoryMock.Verify(r => r.UpdateAsync(It.IsAny<Agent>()), Times.Never);
    }

    [Fact]
    public async Task Update_ShouldNotRequirePlanOrCycle_BecauseOnlyTheAppearanceIsValidated()
    {
        var existing = new Agent { AgentId = 1, Name = "Old", Slug = "old" };
        _repositoryMock.Setup(r => r.GetByIdAsync(1, OwnerId)).ReturnsAsync(existing);
        _repositoryMock.Setup(r => r.SlugExistsAsync("old", 1L)).ReturnsAsync(false);
        _repositoryMock.Setup(r => r.UpdateAsync(It.IsAny<Agent>())).ReturnsAsync((Agent a) => a);

        var result = await _sut.Update(1, new AgentInsertInfo { Name = "Old", PlanKey = null, BillingCycle = null });

        Assert.IsType<OkObjectResult>(result);
    }

    [Fact]
    public async Task Update_ShouldSaveTheAppearance_AndReturnItInTheAgentInfo()
    {
        var existing = new Agent { AgentId = 1, Name = "Old", Slug = "old" };
        _repositoryMock.Setup(r => r.GetByIdAsync(1, OwnerId)).ReturnsAsync(existing);
        _repositoryMock.Setup(r => r.SlugExistsAsync("old", 1L)).ReturnsAsync(false);
        _repositoryMock.Setup(r => r.UpdateAsync(It.IsAny<Agent>())).ReturnsAsync((Agent a) => a);

        var result = await _sut.Update(1, new AgentInsertInfo
        {
            Name = "Old", WidgetColor = "#0F766E", WidgetAvatarStyle = 3, WidgetAllowClose = true,
            WidgetGreeting = "  Oi! Quer ajuda com seu pedido?  "
        });

        var ok = Assert.IsType<OkObjectResult>(result);
        var info = Assert.IsType<Result<AgentInfo>>(ok.Value).Dados!;
        Assert.Equal("#0f766e", info.WidgetColor);
        Assert.Equal(3, info.WidgetAvatarStyle);
        Assert.True(info.WidgetAllowClose);
        Assert.Equal("Oi! Quer ajuda com seu pedido?", info.WidgetGreeting);
        _repositoryMock.Verify(r => r.UpdateAsync(It.Is<Agent>(a =>
            a.WidgetColor == "#0f766e" && a.WidgetAvatarStyle == AvaBot.Domain.Enums.AgentWidgetAvatarStyle.Round
            && a.WidgetAllowClose && a.WidgetGreeting == "Oi! Quer ajuda com seu pedido?")), Times.Once);
    }

    [Fact]
    public async Task Update_ShouldKeepTheSavedAppearance_WhenTheBodyHasNoWidgetFields()
    {
        var existing = new Agent
        {
            AgentId = 1, Name = "Old", Slug = "old",
            WidgetColor = "#0f766e", WidgetAvatarStyle = AvaBot.Domain.Enums.AgentWidgetAvatarStyle.Small,
            WidgetAllowClose = true, WidgetGreeting = "Oi!"
        };
        _repositoryMock.Setup(r => r.GetByIdAsync(1, OwnerId)).ReturnsAsync(existing);
        _repositoryMock.Setup(r => r.SlugExistsAsync("old", 1L)).ReturnsAsync(false);
        _repositoryMock.Setup(r => r.UpdateAsync(It.IsAny<Agent>())).ReturnsAsync((Agent a) => a);

        var result = await _sut.Update(1, new AgentInsertInfo { Name = "Old" });

        var info = Assert.IsType<Result<AgentInfo>>(Assert.IsType<OkObjectResult>(result).Value).Dados!;
        Assert.Equal("#0f766e", info.WidgetColor);
        Assert.Equal(2, info.WidgetAvatarStyle);
        Assert.True(info.WidgetAllowClose);
        Assert.Equal("Oi!", info.WidgetGreeting);
    }

    [Fact]
    public async Task Update_ShouldResetColorAndGreetingToTheDefault_WhenSentEmpty()
    {
        var existing = new Agent { AgentId = 1, Name = "Old", Slug = "old", WidgetColor = "#0f766e", WidgetGreeting = "Oi!" };
        _repositoryMock.Setup(r => r.GetByIdAsync(1, OwnerId)).ReturnsAsync(existing);
        _repositoryMock.Setup(r => r.SlugExistsAsync("old", 1L)).ReturnsAsync(false);
        _repositoryMock.Setup(r => r.UpdateAsync(It.IsAny<Agent>())).ReturnsAsync((Agent a) => a);

        var result = await _sut.Update(1, new AgentInsertInfo { Name = "Old", WidgetColor = "", WidgetGreeting = "" });

        var info = Assert.IsType<Result<AgentInfo>>(Assert.IsType<OkObjectResult>(result).Value).Dados!;
        Assert.Null(info.WidgetColor);
        Assert.Null(info.WidgetGreeting);
    }
}
