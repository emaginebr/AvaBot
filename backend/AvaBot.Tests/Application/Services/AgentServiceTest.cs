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
    private readonly Mock<IAgentPlanChangeRepository<AgentPlanChange>> _planChangesMock = new();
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
            Mock.Of<IEmailNotificationService>(), Options.Create(avabotModels), AvaBot.Tests.API.Controllers.ControllerTestHelpers.PlanPolicy(), _planChangesMock.Object);
    }

    /// <summary>Cadastro valido no Max mensal (feature 028: plano e ciclo obrigatorios).</summary>
    private static AgentInsertInfo MaxInsert(string name) =>
        new() { Name = name, PlanKey = PlanKeys.Max, BillingCycle = "monthly" };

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
            CollectName = true,
            PlanKey = PlanKeys.Max,
            BillingCycle = "monthly"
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
        var info = new AgentInsertInfo { Name = "Duplicate", PlanKey = PlanKeys.Max, BillingCycle = "monthly" };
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
        var info = new AgentInsertInfo { Name = "Agente de Atenção", PlanKey = PlanKeys.Max, BillingCycle = "monthly" };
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

        var agent = await _sut.CreateAsync(MaxInsert("Novo"), OwnerId);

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

        var agent = await _sut.CreateAsync(MaxInsert("Novo"), OwnerId);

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

        var agent = await _sut.CreateAsync(MaxInsert("Novo"), OwnerId, "  Voce atende a loja.  ");

        Assert.Equal(AiMode.AvaBot, agent.AiMode);
        Assert.Equal("Voce atende a loja.", agent.SystemPrompt);
    }

    [Fact]
    public async Task CreateAsync_ShouldUseTheConfiguredDefaultPrompt_WhenTheEnvironmentOverridesIt()
    {
        ArrangeCreate();
        var sut = CreateSut(new AvaBotModelsSettings { DefaultSystemPrompt = " Prompt do ambiente " });

        var agent = await sut.CreateAsync(MaxInsert("Novo"), OwnerId, "   ");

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

    // ---------- Plano na criacao (feature 028, T027) ----------

    [Theory]
    [InlineData("Minha Loja")]
    [InlineData("")]
    public async Task CreateAsync_ShouldNameTheAgentAva_WhenThePlanIsFree(string name)
    {
        ArrangeCreate();

        var agent = await _sut.CreateAsync(new AgentInsertInfo { Name = name, PlanKey = PlanKeys.Free, BillingCycle = "monthly" }, OwnerId);

        Assert.Equal("Ava", agent.Name);
        Assert.Equal("ava", agent.Slug);
        Assert.Equal(PlanKeys.Free, agent.PlanKey);
    }

    [Fact]
    public async Task CreateAsync_ShouldSuffixTheAvaSlug_WhenAnotherFreeAgentExists()
    {
        _repositoryMock.Setup(r => r.SlugExistsAsync("ava", null)).ReturnsAsync(true);
        _repositoryMock.Setup(r => r.SlugExistsAsync("ava-2", null)).ReturnsAsync(false);
        _repositoryMock.Setup(r => r.CreateAsync(It.IsAny<Agent>())).ReturnsAsync((Agent a) => a);

        var agent = await _sut.CreateAsync(new AgentInsertInfo { Name = "Outra", PlanKey = PlanKeys.Free, BillingCycle = "annual" }, OwnerId);

        Assert.Equal("Ava", agent.Name);
        Assert.Equal("ava-2", agent.Slug);
    }

    [Fact]
    public async Task CreateAsync_ShouldKeepTheChosenName_WhenThePlanHasCustomBranding()
    {
        ArrangeCreate();

        var agent = await _sut.CreateAsync(new AgentInsertInfo { Name = "Loja Azul", PlanKey = PlanKeys.Basic, BillingCycle = "monthly" }, OwnerId);

        Assert.Equal("Loja Azul", agent.Name);
        Assert.Equal("loja-azul", agent.Slug);
    }

    [Fact]
    public async Task CreateAsync_ShouldRenewInOneMonth_WhenTheCycleIsMonthly()
    {
        ArrangeCreate();
        var before = DateTime.UtcNow;

        var agent = await _sut.CreateAsync(new AgentInsertInfo { Name = "Loja", PlanKey = PlanKeys.Pro, BillingCycle = "monthly" }, OwnerId);

        Assert.Equal(BillingCycle.Monthly, agent.BillingCycle);
        Assert.InRange(agent.PlanStartedAt, before, DateTime.UtcNow);
        Assert.Equal(agent.PlanStartedAt.AddMonths(1), agent.PlanRenewsAt);
    }

    [Fact]
    public async Task CreateAsync_ShouldRenewInOneYear_WhenTheCycleIsAnnual()
    {
        ArrangeCreate();

        var agent = await _sut.CreateAsync(new AgentInsertInfo { Name = "Loja", PlanKey = PlanKeys.Basic, BillingCycle = "annual" }, OwnerId);

        Assert.Equal(BillingCycle.Annual, agent.BillingCycle);
        Assert.Equal(agent.PlanStartedAt.AddYears(1), agent.PlanRenewsAt);
    }

    [Fact]
    public async Task CreateAsync_ShouldRecordTheCreatedHistory_WithTheUser()
    {
        ArrangeCreate();
        _repositoryMock.Setup(r => r.CreateAsync(It.IsAny<Agent>())).ReturnsAsync((Agent a) => { a.AgentId = 31; return a; });
        AgentPlanChange? change = null;
        _planChangesMock.Setup(r => r.AddAsync(It.IsAny<AgentPlanChange>()))
            .Callback<AgentPlanChange>(c => change = c)
            .ReturnsAsync((AgentPlanChange c) => c);

        var agent = await _sut.CreateAsync(new AgentInsertInfo { Name = "Loja", PlanKey = PlanKeys.Business, BillingCycle = "annual" }, OwnerId);

        Assert.NotNull(change);
        Assert.Equal(31, change!.AgentId);
        Assert.Null(change.FromPlanKey);
        // Feature 032 (R10): o plano pago pedido vira Gratuito ate a assinatura ser paga.
        Assert.Equal(PlanKeys.Free, change.ToPlanKey);
        Assert.Equal(BillingCycle.Annual, change.BillingCycle);
        Assert.Equal(OwnerId, change.ChangedByUserId);
        Assert.Equal(PlanChangeReason.Created, change.Reason);
        Assert.Equal(agent.PlanStartedAt, change.CreatedAt);
    }

    [Fact]
    public async Task CreateAsync_ShouldStoreTheFreePlan_WhenAPaidPlanIsRequested()
    {
        ArrangeCreate();

        var agent = await _sut.CreateAsync(new AgentInsertInfo { Name = "Loja", PlanKey = PlanKeys.Business, BillingCycle = "annual" }, OwnerId);

        // Feature 032 (R10): nada pago sem pagamento; o nome pedido fica guardado.
        Assert.Equal(PlanKeys.Free, agent.PlanKey);
        Assert.Equal(BillingCycle.Annual, agent.BillingCycle);
        Assert.Equal("Loja", agent.Name);
    }

    [Theory]
    [InlineData(PlanKeys.Business, "annual", true)]
    [InlineData(PlanKeys.Basic, "monthly", true)]
    [InlineData(PlanKeys.Free, "monthly", false)]
    [InlineData("platinum", "monthly", false)]
    [InlineData(PlanKeys.Pro, "weekly", false)]
    public void RequiresPaymentFor_ShouldReturnThePaidPlanAndCycle(string planKey, string cycle, bool expected)
    {
        var info = _sut.RequiresPaymentFor(new AgentInsertInfo { Name = "Loja", PlanKey = planKey, BillingCycle = cycle });

        if (!expected)
        {
            Assert.Null(info);
            return;
        }
        Assert.NotNull(info);
        Assert.True(info!.RequiresPayment);
        Assert.Equal(planKey, info.PlanKey);
        Assert.Equal(cycle, info.BillingCycle);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("platinum")]
    public async Task CreateAsync_ShouldRefuseWithoutSaving_WhenThePlanIsMissingOrUnknown(string? planKey)
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _sut.CreateAsync(new AgentInsertInfo { Name = "Loja", PlanKey = planKey, BillingCycle = "monthly" }, OwnerId));

        Assert.Equal("Escolha um plano.", ex.Message);
        _repositoryMock.Verify(r => r.CreateAsync(It.IsAny<Agent>()), Times.Never);
        _planChangesMock.Verify(r => r.AddAsync(It.IsAny<AgentPlanChange>()), Times.Never);
    }

    [Fact]
    public async Task CreateAsync_ShouldRefuse_WhenThePlanIsInactive()
    {
        var catalog = PlansSettings.CreateDefault();
        catalog.Find(PlanKeys.Pro)!.Active = false;
        var sut = new AgentService(_repositoryMock.Object, new Mock<ISecretProtector>().Object, _mapper, Mock.Of<IEmailNotificationService>(),
            Options.Create(new AvaBotModelsSettings()),
            new AvaBot.Application.Services.Plans.AgentPlanPolicy(Options.Create(catalog),
                Microsoft.Extensions.Logging.Abstractions.NullLogger<AvaBot.Application.Services.Plans.AgentPlanPolicy>.Instance),
            _planChangesMock.Object);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            sut.CreateAsync(new AgentInsertInfo { Name = "Loja", PlanKey = PlanKeys.Pro, BillingCycle = "monthly" }, OwnerId));

        Assert.Equal("Escolha um plano.", ex.Message);
        _repositoryMock.Verify(r => r.CreateAsync(It.IsAny<Agent>()), Times.Never);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("weekly")]
    public async Task CreateAsync_ShouldRefuse_WhenTheCycleIsMissingOrUnknown(string? cycle)
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _sut.CreateAsync(new AgentInsertInfo { Name = "Loja", PlanKey = PlanKeys.Max, BillingCycle = cycle }, OwnerId));

        Assert.Equal("Escolha mensal ou anual.", ex.Message);
        _repositoryMock.Verify(r => r.CreateAsync(It.IsAny<Agent>()), Times.Never);
    }

    [Theory]
    [InlineData("123:TOKEN", null)]
    [InlineData(null, "Meu Bot")]
    public async Task CreateAsync_ShouldRefuseTheTelegramFields_WhenThePlanHasNoTelegram(string? token, string? botName)
    {
        var ex = await Assert.ThrowsAsync<AvaBot.Application.Services.Plans.PlanFeatureUnavailableException>(() =>
            _sut.CreateAsync(new AgentInsertInfo { Name = "Loja", PlanKey = PlanKeys.Basic, BillingCycle = "monthly", TelegramBotToken = token, TelegramBotName = botName }, OwnerId));

        Assert.Equal(PlanFeature.Telegram, ex.Feature);
        _repositoryMock.Verify(r => r.CreateAsync(It.IsAny<Agent>()), Times.Never);
    }

    [Fact]
    public async Task CreateAsync_ShouldAcceptTheTelegramToken_WhenThePlanHasTelegram()
    {
        ArrangeCreate();

        var agent = await _sut.CreateAsync(new AgentInsertInfo { Name = "Loja", PlanKey = PlanKeys.Pro, BillingCycle = "monthly", TelegramBotToken = "123:TOKEN" }, OwnerId);

        Assert.Equal("123:TOKEN", agent.TelegramBotToken);
        Assert.False(string.IsNullOrEmpty(agent.TelegramWebhookSecret));
    }

    // ---------- Edicao conforme o plano (feature 028, T040) ----------

    private Agent FreeAgent(string name = "Ava") => new()
    {
        AgentId = 40,
        OwnerUserId = OwnerId,
        Name = name,
        Slug = Slugify(name),
        PlanKey = PlanKeys.Free,
        Status = 1
    };

    private static string Slugify(string name) => AgentService.Slugify(name);

    [Fact]
    public async Task UpdateAsync_ShouldRefuseWithoutSaving_WhenAFreeAgentIsRenamed()
    {
        _repositoryMock.Setup(r => r.GetByIdAsync(40, OwnerId)).ReturnsAsync(FreeAgent());

        var ex = await Assert.ThrowsAsync<AvaBot.Application.Services.Plans.PlanFeatureUnavailableException>(() =>
            _sut.UpdateAsync(40, new AgentInsertInfo { Name = "Loja Azul" }, OwnerId));

        Assert.Equal(PlanFeature.CustomBranding, ex.Feature);
        Assert.Equal("O plano Gratuito não permite alterar o nome nem a imagem do agente.", ex.Message);
        _repositoryMock.Verify(r => r.UpdateAsync(It.IsAny<Agent>()), Times.Never);
    }

    [Theory]
    [InlineData("Ava")]
    [InlineData("Loja Antiga")]
    public async Task UpdateAsync_ShouldKeepTheStoredName_WhenAFreeAgentSendsAvaOrTheSameName(string sentName)
    {
        // Agente que desceu para o Gratuito guarda o nome antigo (FR-010) e o painel mostra "Ava".
        var agent = FreeAgent("Loja Antiga");
        _repositoryMock.Setup(r => r.GetByIdAsync(40, OwnerId)).ReturnsAsync(agent);
        _repositoryMock.Setup(r => r.UpdateAsync(It.IsAny<Agent>())).ReturnsAsync((Agent a) => a);

        var updated = await _sut.UpdateAsync(40, new AgentInsertInfo { Name = sentName, Description = "nova" }, OwnerId);

        Assert.Equal("Loja Antiga", updated!.Name);
        Assert.Equal("loja-antiga", updated.Slug);
        Assert.Equal("nova", updated.Description);
        _repositoryMock.Verify(r => r.SlugExistsAsync(It.IsAny<string>(), It.IsAny<long?>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAsync_ShouldRefuseTheTelegramFields_WhenThePlanHasNoTelegram()
    {
        var agent = FreeAgent();
        agent.PlanKey = PlanKeys.Basic;
        _repositoryMock.Setup(r => r.GetByIdAsync(40, OwnerId)).ReturnsAsync(agent);

        var ex = await Assert.ThrowsAsync<AvaBot.Application.Services.Plans.PlanFeatureUnavailableException>(() =>
            _sut.UpdateAsync(40, new AgentInsertInfo { Name = "Ava", TelegramBotToken = "123:TOKEN" }, OwnerId));

        Assert.Equal(PlanFeature.Telegram, ex.Feature);
        _repositoryMock.Verify(r => r.UpdateAsync(It.IsAny<Agent>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAsync_ShouldAcceptTheStoredTelegramFields_WhenThePlanHasNoTelegram()
    {
        // Depois de descer de plano, o token fica guardado e o painel o reenvia sem mudar.
        var agent = FreeAgent();
        agent.PlanKey = PlanKeys.Basic;
        agent.TelegramBotName = "Bot";
        agent.TelegramBotToken = "123:TOKEN";
        _repositoryMock.Setup(r => r.GetByIdAsync(40, OwnerId)).ReturnsAsync(agent);
        _repositoryMock.Setup(r => r.UpdateAsync(It.IsAny<Agent>())).ReturnsAsync((Agent a) => a);

        var updated = await _sut.UpdateAsync(40, new AgentInsertInfo { Name = "Ava", TelegramBotName = "Bot", TelegramBotToken = "123:TOKEN", Description = "x" }, OwnerId);

        Assert.Equal("123:TOKEN", updated!.TelegramBotToken);
        Assert.Equal("x", updated.Description);
    }

    [Fact]
    public async Task UpdateAsync_ShouldKeepTheSavedTelegramToken_WhenTheTokenIsSentEmpty()
    {
        // A API nunca devolve o token: o painel manda vazio quando o usuario nao troca.
        var agent = ExistingAgentWithSecrets();
        agent.PlanKey = PlanKeys.Max;
        _repositoryMock.Setup(r => r.GetByIdAsync(12, OwnerId)).ReturnsAsync(agent);
        _repositoryMock.Setup(r => r.UpdateAsync(It.IsAny<Agent>())).ReturnsAsync((Agent a) => a);

        var updated = await _sut.UpdateAsync(12, new AgentInsertInfo { Name = "Suporte Loja", TelegramBotToken = null }, OwnerId);

        Assert.Equal("123:TOKEN", updated!.TelegramBotToken);
        Assert.Equal("WEBHOOK", updated.TelegramWebhookSecret);
    }

    [Fact]
    public async Task UpdateAsync_ShouldRemoveTheTelegramToken_OnlyWhenAsked()
    {
        var agent = ExistingAgentWithSecrets();
        agent.PlanKey = PlanKeys.Max;
        _repositoryMock.Setup(r => r.GetByIdAsync(12, OwnerId)).ReturnsAsync(agent);
        _repositoryMock.Setup(r => r.UpdateAsync(It.IsAny<Agent>())).ReturnsAsync((Agent a) => a);

        var updated = await _sut.UpdateAsync(12, new AgentInsertInfo { Name = "Suporte Loja", RemoveTelegramBotToken = true }, OwnerId);

        Assert.Null(updated!.TelegramBotToken);
    }

    [Fact]
    public async Task UpdateAsync_ShouldReplaceTheTelegramToken_WhenANewOneIsSent()
    {
        var agent = ExistingAgentWithSecrets();
        agent.PlanKey = PlanKeys.Max;
        _repositoryMock.Setup(r => r.GetByIdAsync(12, OwnerId)).ReturnsAsync(agent);
        _repositoryMock.Setup(r => r.UpdateAsync(It.IsAny<Agent>())).ReturnsAsync((Agent a) => a);

        var updated = await _sut.UpdateAsync(12, new AgentInsertInfo { Name = "Suporte Loja", TelegramBotToken = " 999:NOVO " }, OwnerId);

        Assert.Equal("999:NOVO", updated!.TelegramBotToken);
        Assert.Equal("WEBHOOK", updated.TelegramWebhookSecret);
    }

    [Fact]
    public async Task UpdateProfileAsync_ShouldRefuseWithoutSaving_WhenAFreeAgentIsRenamed()
    {
        _repositoryMock.Setup(r => r.GetByIdAsync(40, OwnerId)).ReturnsAsync(FreeAgent());

        await Assert.ThrowsAsync<AvaBot.Application.Services.Plans.PlanFeatureUnavailableException>(() =>
            _sut.UpdateProfileAsync(40, new AgentProfileUpdateInfo { Name = "Loja Azul" }, OwnerId));

        _repositoryMock.Verify(r => r.UpdateAsync(It.IsAny<Agent>()), Times.Never);
    }

    [Fact]
    public async Task UpdateProfileAsync_ShouldIgnoreTheName_WhenAFreeAgentSendsAva()
    {
        var agent = FreeAgent("Loja Antiga");
        _repositoryMock.Setup(r => r.GetByIdAsync(40, OwnerId)).ReturnsAsync(agent);
        _repositoryMock.Setup(r => r.UpdateAsync(It.IsAny<Agent>())).ReturnsAsync((Agent a) => a);

        var updated = await _sut.UpdateProfileAsync(40, new AgentProfileUpdateInfo { Name = "Ava", Description = "d" }, OwnerId);

        Assert.Equal("Loja Antiga", updated.Name);
        Assert.Equal("d", updated.Description);
    }

    [Fact]
    public async Task UpdateProfileAsync_ShouldRefuseTheBotName_WhenThePlanHasNoTelegram()
    {
        var agent = FreeAgent();
        agent.PlanKey = PlanKeys.Basic;
        _repositoryMock.Setup(r => r.GetByIdAsync(40, OwnerId)).ReturnsAsync(agent);

        var ex = await Assert.ThrowsAsync<AvaBot.Application.Services.Plans.PlanFeatureUnavailableException>(() =>
            _sut.UpdateProfileAsync(40, new AgentProfileUpdateInfo { TelegramBotName = "Bot Novo" }, OwnerId));

        Assert.Equal(PlanFeature.Telegram, ex.Feature);
    }

    [Theory]
    [InlineData(PlanKeys.Free, "Ava")]
    [InlineData(PlanKeys.Basic, "Loja Antiga")]
    public void EffectiveName_ShouldFollowThePlan(string planKey, string expected)
    {
        var agent = FreeAgent("Loja Antiga");
        agent.PlanKey = planKey;

        Assert.Equal(expected, _sut.EffectiveName(agent));
    }
}
