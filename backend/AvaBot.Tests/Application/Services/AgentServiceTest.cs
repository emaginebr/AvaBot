using AvaBot.Application.Services.Email;
using Xunit;
using Moq;
using AutoMapper;
using AvaBot.Application.Profiles;
using AvaBot.Application.Services;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;
using AvaBot.DTO.Settings;
using Microsoft.Extensions.Options;

namespace AvaBot.Tests.Application.Services;

public class AgentServiceTest
{
    private readonly Mock<IAgentRepository<Agent>> _repositoryMock;
    private readonly IMapper _mapper;
    private const long OwnerId = 7;
    private readonly AgentService _sut;

    public AgentServiceTest()
    {
        _repositoryMock = new Mock<IAgentRepository<Agent>>();
        var expr = new MapperConfigurationExpression();
        expr.AddProfile<AgentProfile>();
        _mapper = new MapperConfiguration(expr, Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance).CreateMapper();
        _sut = CreateSut(new AvaBotModelsSettings());
    }

    private AgentService CreateSut(AvaBotModelsSettings avabotModels)
    {
        return new AgentService(_repositoryMock.Object, new Mock<ISecretProtector>().Object, _mapper,
            Mock.Of<IEmailNotificationService>(), Options.Create(avabotModels));
    }

    [Fact]
    public async Task GetAllAsync_ShouldReturnAllAgents()
    {
        // Arrange
        var agents = new List<Agent>
        {
            new() { AgentId = 1, Name = "Agent 1", Slug = "agent-1" },
            new() { AgentId = 2, Name = "Agent 2", Slug = "agent-2" }
        };
        _repositoryMock.Setup(r => r.GetAllByMemberAsync(OwnerId)).ReturnsAsync(agents);

        // Act
        var result = await _sut.GetAllAsync(OwnerId);

        // Assert
        Assert.Equal(2, result.Count);
    }

    [Fact]
    public async Task GetBySlugAsync_ShouldReturnAgent_WhenSlugExists()
    {
        // Arrange
        var agent = new Agent { AgentId = 1, Slug = "test-slug" };
        _repositoryMock.Setup(r => r.GetBySlugAsync("test-slug")).ReturnsAsync(agent);

        // Act
        var result = await _sut.GetBySlugAsync("test-slug");

        // Assert
        Assert.NotNull(result);
        Assert.Equal("test-slug", result.Slug);
    }

    [Fact]
    public async Task GetBySlugAsync_ShouldReturnNull_WhenSlugNotFound()
    {
        // Arrange
        _repositoryMock.Setup(r => r.GetBySlugAsync("nonexistent")).ReturnsAsync((Agent?)null);

        // Act
        var result = await _sut.GetBySlugAsync("nonexistent");

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task CreateAsync_ShouldGenerateSlugFromName()
    {
        // Arrange
        var info = new AgentInsertInfo
        {
            Name = "My Test Agent",
            CollectName = true
        };
        _repositoryMock.Setup(r => r.SlugExistsAsync("my-test-agent", null)).ReturnsAsync(false);
        _repositoryMock.Setup(r => r.CreateAsync(It.IsAny<Agent>()))
            .ReturnsAsync((Agent a) => a);

        // Act
        var result = await _sut.CreateAsync(info, OwnerId);

        // Assert
        Assert.Equal("My Test Agent", result.Name);
        Assert.Equal("my-test-agent", result.Slug);
        Assert.Equal(1, result.Status);
        Assert.Equal(OwnerId, result.OwnerUserId);
        Assert.True(result.CollectName);
    }

    [Fact]
    public async Task CreateAsync_ShouldAppendSuffix_WhenSlugExists()
    {
        // Arrange
        var info = new AgentInsertInfo { Name = "Duplicate" };
        _repositoryMock.Setup(r => r.SlugExistsAsync("duplicate", null)).ReturnsAsync(true);
        _repositoryMock.Setup(r => r.SlugExistsAsync("duplicate-2", null)).ReturnsAsync(false);
        _repositoryMock.Setup(r => r.CreateAsync(It.IsAny<Agent>()))
            .ReturnsAsync((Agent a) => a);

        // Act
        var result = await _sut.CreateAsync(info, OwnerId);

        // Assert
        Assert.Equal("duplicate-2", result.Slug);
    }

    [Fact]
    public async Task CreateAsync_ShouldHandleAccentsInName()
    {
        // Arrange
        var info = new AgentInsertInfo { Name = "Agente de Atenção" };
        _repositoryMock.Setup(r => r.SlugExistsAsync("agente-de-atencao", null)).ReturnsAsync(false);
        _repositoryMock.Setup(r => r.CreateAsync(It.IsAny<Agent>()))
            .ReturnsAsync((Agent a) => a);

        // Act
        var result = await _sut.CreateAsync(info, OwnerId);

        // Assert
        Assert.Equal("agente-de-atencao", result.Slug);
    }

    [Fact]
    public async Task UpdateAsync_ShouldReturnNull_WhenAgentNotFound()
    {
        // Arrange
        _repositoryMock.Setup(r => r.GetByIdAsync(999, OwnerId)).ReturnsAsync((Agent?)null);

        // Act
        var result = await _sut.UpdateAsync(999, new AgentInsertInfo { Name = "X" }, OwnerId);

        // Assert
        Assert.Null(result);
        _repositoryMock.Verify(r => r.UpdateAsync(It.IsAny<Agent>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAsync_ShouldRegenerateSlug_WhenNameChanges()
    {
        // Arrange
        var existing = new Agent { AgentId = 1, Name = "Old Name", Slug = "old-name" };
        _repositoryMock.Setup(r => r.GetByIdAsync(1, OwnerId)).ReturnsAsync(existing);
        _repositoryMock.Setup(r => r.SlugExistsAsync("new-name", 1L)).ReturnsAsync(false);
        _repositoryMock.Setup(r => r.UpdateAsync(It.IsAny<Agent>()))
            .ReturnsAsync((Agent a) => a);

        var info = new AgentInsertInfo { Name = "New Name" };

        // Act
        var result = await _sut.UpdateAsync(1, info, OwnerId);

        // Assert
        Assert.NotNull(result);
        Assert.Equal("New Name", result!.Name);
        Assert.Equal("new-name", result.Slug);
    }

    [Fact]
    public async Task UpdateAsync_ShouldKeepSlug_WhenNameUnchanged()
    {
        // Arrange
        var existing = new Agent { AgentId = 1, Name = "Same", Slug = "same" };
        _repositoryMock.Setup(r => r.GetByIdAsync(1, OwnerId)).ReturnsAsync(existing);
        _repositoryMock.Setup(r => r.UpdateAsync(It.IsAny<Agent>()))
            .ReturnsAsync((Agent a) => a);

        var info = new AgentInsertInfo { Name = "Same", Description = "Updated description" };

        // Act
        var result = await _sut.UpdateAsync(1, info, OwnerId);

        // Assert
        Assert.Equal("same", result!.Slug);
        _repositoryMock.Verify(r => r.SlugExistsAsync(It.IsAny<string>(), It.IsAny<long?>()), Times.Never);
    }

    // --- Isolamento por dono (feature 016) ---

    [Fact]
    public async Task UpdateAsync_ShouldReturnNull_WhenAgentBelongsToAnotherOwner()
    {
        _repositoryMock.Setup(r => r.GetByIdAsync(1, OwnerId)).ReturnsAsync((Agent?)null);

        var result = await _sut.UpdateAsync(1, new AgentInsertInfo { Name = "X" }, OwnerId);

        Assert.Null(result);
        _repositoryMock.Verify(r => r.UpdateAsync(It.IsAny<Agent>()), Times.Never);
        _repositoryMock.Verify(r => r.GetByIdAsync(1), Times.Never);
    }

    [Fact]
    public async Task GetAccessibleBySlugAsync_ShouldUseTheOwnerFilter()
    {
        _repositoryMock.Setup(r => r.GetBySlugAsync("meu", OwnerId)).ReturnsAsync(new Agent { AgentId = 1, Slug = "meu", OwnerUserId = OwnerId });
        _repositoryMock.Setup(r => r.GetBySlugAsync("alheio", OwnerId)).ReturnsAsync((Agent?)null);

        Assert.NotNull(await _sut.GetAccessibleBySlugAsync("meu", OwnerId));
        Assert.Null(await _sut.GetAccessibleBySlugAsync("alheio", OwnerId));
    }

    // --- Slugify static method tests ---

    [Theory]
    [InlineData("My Agent", "my-agent")]
    [InlineData("Agente de Atenção", "agente-de-atencao")]
    [InlineData("  Spaces  Everywhere  ", "spaces-everywhere")]
    [InlineData("UPPERCASE", "uppercase")]
    [InlineData("special!@#chars$%", "specialchars")]
    [InlineData("multiple---dashes", "multiple-dashes")]
    [InlineData("café latte", "cafe-latte")]
    public void Slugify_ShouldGenerateCorrectSlug(string input, string expected)
    {
        Assert.Equal(expected, AgentService.Slugify(input));
    }

    [Theory]
    [InlineData("")]
    [InlineData("!!!")]
    public void Slugify_ShouldReturnFallback_WhenEmptyResult(string input)
    {
        Assert.Equal("agent", AgentService.Slugify(input));
    }

    // ---------- UpdateProfileAsync / SetActiveAsync (MCP, feature 017) ----------

    private Agent ExistingAgentWithSecrets() => new()
    {
        AgentId = 12,
        OwnerUserId = OwnerId,
        Name = "Suporte Loja",
        Slug = "suporte-loja",
        SystemPrompt = "prompt antigo",
        ChatModel = "gpt-4o",
        Status = 1,
        AiApiKeyEncrypted = "ENC-sk-live",
        TelegramBotToken = "123:TOKEN",
        TelegramWebhookSecret = "WEBHOOK",
        WhatsappToken = "WPP",
        PowerBIEnabled = true
    };

    [Fact]
    public async Task UpdateProfileAsync_ShouldChangeOnlyTheGivenFields_AndKeepSecrets()
    {
        var agent = ExistingAgentWithSecrets();
        _repositoryMock.Setup(r => r.GetByIdAsync(12, OwnerId)).ReturnsAsync(agent);
        _repositoryMock.Setup(r => r.UpdateAsync(It.IsAny<Agent>())).ReturnsAsync((Agent a) => a);

        var updated = await _sut.UpdateProfileAsync(12, new AgentProfileUpdateInfo { Description = "descricao nova" }, OwnerId);

        Assert.Equal("descricao nova", updated.Description);
        // Feature 027: prompt e modelo saem do perfil e ficam na tela/ferramenta de Modelos de IA.
        Assert.Equal("prompt antigo", updated.SystemPrompt);
        Assert.Equal("Suporte Loja", updated.Name);
        Assert.Equal("suporte-loja", updated.Slug);
        Assert.Equal("gpt-4o", updated.ChatModel);
        Assert.Equal("ENC-sk-live", updated.AiApiKeyEncrypted);
        Assert.Equal("123:TOKEN", updated.TelegramBotToken);
        Assert.Equal("WEBHOOK", updated.TelegramWebhookSecret);
        Assert.Equal("WPP", updated.WhatsappToken);
        Assert.True(updated.PowerBIEnabled);
        Assert.Equal(1, updated.Status);
        Assert.Equal(OwnerId, updated.OwnerUserId);
        _repositoryMock.Verify(r => r.SlugExistsAsync(It.IsAny<string>(), It.IsAny<long?>()), Times.Never);
    }

    [Fact]
    public async Task UpdateProfileAsync_ShouldRegenerateTheSlug_WhenTheNameChanges()
    {
        var agent = ExistingAgentWithSecrets();
        _repositoryMock.Setup(r => r.GetByIdAsync(12, OwnerId)).ReturnsAsync(agent);
        _repositoryMock.Setup(r => r.SlugExistsAsync("atendimento", 12)).ReturnsAsync(false);
        _repositoryMock.Setup(r => r.UpdateAsync(It.IsAny<Agent>())).ReturnsAsync((Agent a) => a);

        var updated = await _sut.UpdateProfileAsync(12, new AgentProfileUpdateInfo { Name = " Atendimento " }, OwnerId);

        Assert.Equal("Atendimento", updated.Name);
        Assert.Equal("atendimento", updated.Slug);
        Assert.Equal("prompt antigo", updated.SystemPrompt);
    }

    [Fact]
    public async Task UpdateProfileAsync_ShouldThrow_WithoutSaving_WhenTheNameIsBlank()
    {
        _repositoryMock.Setup(r => r.GetByIdAsync(12, OwnerId)).ReturnsAsync(ExistingAgentWithSecrets());

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            _sut.UpdateProfileAsync(12, new AgentProfileUpdateInfo { Name = "   " }, OwnerId));

        Assert.Equal("Nome e obrigatorio", ex.Message);
        _repositoryMock.Verify(r => r.UpdateAsync(It.IsAny<Agent>()), Times.Never);
    }

    [Fact]
    public async Task UpdateProfileAsync_ShouldThrowNotFound_WhenTheAgentBelongsToAnotherOwner()
    {
        _repositoryMock.Setup(r => r.GetByIdAsync(12, 99)).ReturnsAsync((Agent?)null);

        var ex = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _sut.UpdateProfileAsync(12, new AgentProfileUpdateInfo { Description = "x" }, 99));

        Assert.Equal("Agente nao encontrado", ex.Message);
    }

    [Fact]
    public async Task SetActiveAsync_ShouldWriteStatusZero_AndBeIdempotentWhenReactivating()
    {
        var agent = ExistingAgentWithSecrets();
        _repositoryMock.Setup(r => r.GetByIdAsync(12, OwnerId)).ReturnsAsync(agent);
        _repositoryMock.Setup(r => r.UpdateAsync(It.IsAny<Agent>())).ReturnsAsync((Agent a) => a);

        var inactive = await _sut.SetActiveAsync(12, false, OwnerId);
        Assert.Equal(0, inactive.Status);

        var active = await _sut.SetActiveAsync(12, true, OwnerId);
        Assert.Equal(1, active.Status);

        var still = await _sut.SetActiveAsync(12, true, OwnerId);
        Assert.Equal(1, still.Status);
        _repositoryMock.Verify(r => r.UpdateAsync(It.IsAny<Agent>()), Times.Exactly(2));
    }

    [Fact]
    public async Task SetActiveAsync_ShouldThrowNotFound_WhenTheAgentBelongsToAnotherOwner()
    {
        _repositoryMock.Setup(r => r.GetByIdAsync(12, 99)).ReturnsAsync((Agent?)null);

        await Assert.ThrowsAsync<KeyNotFoundException>(() => _sut.SetActiveAsync(12, false, 99));
    }

    // ---------- Suspensao so pelo dono (feature 023) ----------

    [Fact]
    public async Task SuspendAndReactivate_ShouldChangeStatus_WhenCallerIsOwner()
    {
        var agent = ExistingAgentWithSecrets();
        _repositoryMock.Setup(r => r.GetByIdAsync(12, OwnerId)).ReturnsAsync(agent);
        _repositoryMock.Setup(r => r.UpdateAsync(It.IsAny<Agent>())).ReturnsAsync((Agent a) => a);

        Assert.Equal(0, (await _sut.SuspendAsync(12, OwnerId)).Status);
        Assert.Equal(1, (await _sut.ReactivateAsync(12, OwnerId)).Status);
    }

    [Fact]
    public async Task Suspend_ShouldRefuse_WhenCallerIsMemberButNotOwner()
    {
        const long memberId = 55;
        var agent = ExistingAgentWithSecrets();
        _repositoryMock.Setup(r => r.GetByIdAsync(12, memberId)).ReturnsAsync(agent);

        var ex = await Assert.ThrowsAsync<AgentOwnerRequiredException>(() => _sut.SuspendAsync(12, memberId));
        Assert.Equal(AgentOwnerRequiredException.SuspendMessage, ex.Message);
        Assert.Equal(1, agent.Status);
        _repositoryMock.Verify(r => r.UpdateAsync(It.IsAny<Agent>()), Times.Never);
    }

    [Fact]
    public async Task Create_ShouldMakeCallerTheOwner()
    {
        _repositoryMock.Setup(r => r.SlugExistsAsync(It.IsAny<string>(), It.IsAny<long?>())).ReturnsAsync(false);
        _repositoryMock.Setup(r => r.CreateAsync(It.IsAny<Agent>())).ReturnsAsync((Agent a) => a);

        var agent = await _sut.CreateAsync(new AgentInsertInfo { Name = "Novo" }, OwnerId);

        Assert.Equal(OwnerId, agent.OwnerUserId);
    }

    // ---------- Modelos de IA (feature 027) ----------

    private void ArrangeCreate()
    {
        _repositoryMock.Setup(r => r.SlugExistsAsync(It.IsAny<string>(), It.IsAny<long?>())).ReturnsAsync(false);
        _repositoryMock.Setup(r => r.CreateAsync(It.IsAny<Agent>())).ReturnsAsync((Agent a) => a);
    }

    [Fact]
    public async Task CreateAsync_ShouldStartInAvaBotModeWithTheDefaultPrompt_WhenNoPromptIsGiven()
    {
        ArrangeCreate();

        var agent = await _sut.CreateAsync(new AgentInsertInfo { Name = "Novo" }, OwnerId);

        Assert.Equal(AiMode.AvaBot, agent.AiMode);
        Assert.False(string.IsNullOrWhiteSpace(agent.SystemPrompt));
        Assert.Equal(DefaultSystemPromptText(), agent.SystemPrompt);
        Assert.Null(agent.AiProvider);
        Assert.Null(agent.AiApiKeyEncrypted);
    }

    [Fact]
    public async Task CreateAsync_ShouldUseTheGivenPrompt_Trimmed()
    {
        ArrangeCreate();

        var agent = await _sut.CreateAsync(new AgentInsertInfo { Name = "Novo" }, OwnerId, "  Voce atende a loja.  ");

        Assert.Equal(AiMode.AvaBot, agent.AiMode);
        Assert.Equal("Voce atende a loja.", agent.SystemPrompt);
    }

    [Fact]
    public async Task CreateAsync_ShouldUseTheConfiguredDefaultPrompt_WhenTheEnvironmentOverridesIt()
    {
        ArrangeCreate();
        var sut = CreateSut(new AvaBotModelsSettings { DefaultSystemPrompt = " Prompt do ambiente " });

        var agent = await sut.CreateAsync(new AgentInsertInfo { Name = "Novo" }, OwnerId, "   ");

        Assert.Equal("Prompt do ambiente", agent.SystemPrompt);
    }

    private static string DefaultSystemPromptText() =>
        AvaBot.Application.Services.AiConfig.DefaultSystemPrompt.Resolve(null);

    [Fact]
    public void AgentService_ShouldNotExposeAnyDeleteOperation()
    {
        var names = typeof(AgentService).GetMethods().Select(m => m.Name);
        Assert.DoesNotContain(names, n => n.StartsWith("Delete", StringComparison.Ordinal));
    }
}
