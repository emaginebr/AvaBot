using AvaBot.Application.Services.Email;
using AutoMapper;
using FluentValidation;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using AvaBot.API.Mcp;
using AvaBot.API.Mcp.Tools;
using AvaBot.API.Validators;
using AvaBot.Application.Profiles;
using AvaBot.Application.Services;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Tests.API.Mcp;

public class AgentToolsTest
{
    private const long OwnerId = McpTestContext.UserId;
    private readonly Mock<IAgentRepository<Agent>> _repoMock = new();
    private readonly McpCaller _caller = new(OwnerId, McpTestContext.KeyId, "Claude");
    private readonly AgentTools _sut;

    public AgentToolsTest()
    {
        var expr = new MapperConfigurationExpression();
        expr.AddProfile<AgentProfile>();
        expr.AddProfile<McpProfile>();
        IMapper mapper = new MapperConfiguration(expr, NullLoggerFactory.Instance).CreateMapper();

        var agentService = new AgentService(_repoMock.Object, new Mock<ISecretProtector>().Object, mapper, Mock.Of<IEmailNotificationService>(),
            Microsoft.Extensions.Options.Options.Create(new AvaBot.DTO.Settings.AvaBotModelsSettings()), AvaBot.Tests.API.Controllers.ControllerTestHelpers.PlanPolicy(), Mock.Of<AvaBot.Infra.Interfaces.Repository.IAgentPlanChangeRepository<AvaBot.Domain.Models.AgentPlanChange>>());
        IValidator<AgentInsertInfo> validator = new AgentInsertInfoValidator(Microsoft.Extensions.Options.Options.Create(AvaBot.DTO.Settings.PlansSettings.CreateDefault()));

        var aiConfig = AvaBot.Tests.API.Controllers.ControllerTestHelpers.AiConfigService(
            _repoMock.Object, new AvaBot.DTO.Settings.AvaBotModelsSettings { Provider = AiProvider.Qwen, Model = "qwen-plus" });

        _sut = new AgentTools(agentService, aiConfig, validator, mapper, new AvaBot.API.Mcp.McpAgentAccess(agentService, AvaBot.Tests.API.Controllers.ControllerTestHelpers.PlanPolicy()), AvaBot.Tests.API.Controllers.ControllerTestHelpers.PlanPolicy(), NullLogger<AgentTools>.Instance);
    }

    private void ArrangeCreate(Action<Agent>? capture = null)
    {
        _repoMock.Setup(r => r.SlugExistsAsync(It.IsAny<string>(), It.IsAny<long?>())).ReturnsAsync(false);
        _repoMock.Setup(r => r.CreateAsync(It.IsAny<Agent>()))
            .Callback<Agent>(a => capture?.Invoke(a))
            .ReturnsAsync((Agent a) => { a.AgentId = 20; return a; });
    }

    private static string? Aviso(ModelContextProtocol.Protocol.CallToolResult result)
    {
        using var doc = System.Text.Json.JsonDocument.Parse(McpTestContext.Text(result));
        return doc.RootElement.TryGetProperty("aviso", out var aviso) && aviso.ValueKind == System.Text.Json.JsonValueKind.String
            ? aviso.GetString()
            : null;
    }

    private static Agent AgentWithSecrets(long id = 12) => new()
    {
        AgentId = id,
        OwnerUserId = OwnerId,
        Name = "Suporte Loja",
        Slug = "suporte-loja",
        SystemPrompt = "prompt",
        ChatModel = "gpt-4o",
        Status = 1,
        AiApiKeyEncrypted = "ENC-sk-live",
        TelegramBotToken = "123:TOKEN",
        WhatsappToken = "WPP"
    };

    [Fact]
    public async Task CriarAgente_ShouldNeverFillSecretFields_AndCreateTheAgent()
    {
        Agent? created = null;
        _repoMock.Setup(r => r.SlugExistsAsync(It.IsAny<string>(), It.IsAny<long?>())).ReturnsAsync(false);
        _repoMock.Setup(r => r.CreateAsync(It.IsAny<Agent>()))
            .Callback<Agent>(a => created = a)
            .ReturnsAsync((Agent a) => { a.AgentId = 20; return a; });

        var result = await _sut.CriarAgenteAsync(_caller, new AgentMcpCreateInfo { Plano = PlanKeys.Max, Name = "Suporte Loja", SystemPrompt = "Responda so sobre trocas", CollectEmail = true });

        Assert.NotEqual(true, result.IsError);
        Assert.NotNull(created);
        Assert.Null(created!.AiApiKeyEncrypted);
        Assert.Null(created.TelegramBotToken);
        Assert.Null(created.TelegramWebhookSecret);
        Assert.Equal(OwnerId, created.OwnerUserId);
        // Feature 027: nasce nos modelos da AvaBot com o prompt informado pelo MCP.
        Assert.Equal(AiMode.AvaBot, created.AiMode);
        Assert.Equal("Responda so sobre trocas", created.SystemPrompt);
        Assert.True(created.CollectEmail);
        var text = McpTestContext.Text(result);
        Assert.Contains("\"agentId\":20", text);
        Assert.Contains("\"hasAiApiKey\":false", text);
        Assert.Contains("\"aiMode\":\"avabot\"", text);
        Assert.Contains("\"aiModel\":\"qwen-plus\"", text);
    }

    [Fact]
    public async Task CriarAgente_ShouldReturnTheValidatorMessages_WhenTheNameIsEmpty()
    {
        var result = await _sut.CriarAgenteAsync(_caller, new AgentMcpCreateInfo { Plano = PlanKeys.Max, Name = "", SystemPrompt = "" });

        Assert.True(result.IsError);
        Assert.Equal("Nome e obrigatorio", McpTestContext.Text(result));
        _repoMock.Verify(r => r.CreateAsync(It.IsAny<Agent>()), Times.Never);
    }

    [Fact]
    public async Task ObterAgente_ShouldReturnNotFound_ForAnUnknownOrForeignId()
    {
        _repoMock.Setup(r => r.GetByIdAsync(999, OwnerId)).ReturnsAsync((Agent?)null);

        var result = await _sut.ObterAgenteAsync(_caller, 999);

        Assert.True(result.IsError);
        Assert.Equal("Agente nao encontrado", McpTestContext.Text(result));
    }

    [Fact]
    public async Task ObterAgente_ShouldReturnIndicatorsOnly_NeverTokens()
    {
        _repoMock.Setup(r => r.GetByIdAsync(12, OwnerId)).ReturnsAsync(AgentWithSecrets());

        var result = await _sut.ObterAgenteAsync(_caller, 12);

        Assert.NotEqual(true, result.IsError);
        var text = McpTestContext.Text(result);
        Assert.Contains("\"hasAiApiKey\":true", text);
        Assert.Contains("\"telegramBotConfigured\":true", text);
        Assert.Contains("\"whatsappConfigured\":true", text);
        Assert.DoesNotContain("ENC-sk-live", text);
        Assert.DoesNotContain("123:TOKEN", text);
        Assert.DoesNotContain("WPP", text);
        Assert.DoesNotContain("telegramBotToken", text);
        Assert.NotNull(result.StructuredContent);
    }

    [Fact]
    public async Task ListarAgentes_ShouldMapActiveFromStatus()
    {
        _repoMock.Setup(r => r.GetAllByMemberAsync(OwnerId)).ReturnsAsync(
        [
            AgentWithSecrets(1),
            new Agent { AgentId = 2, Name = "Inativo", Slug = "inativo", Status = 0, ChatModel = "gpt-4o" }
        ]);

        var result = await _sut.ListarAgentesAsync(_caller);

        var text = McpTestContext.Text(result);
        Assert.Contains("\"agentId\":1,\"name\":\"Suporte Loja\"", text);
        Assert.Contains("\"active\":true", text);
        Assert.Contains("\"active\":false", text);
        Assert.DoesNotContain("systemPrompt", text);
    }

    [Fact]
    public async Task AtualizarAgente_ShouldUpdatePartially_AndKeepSecrets()
    {
        var agent = AgentWithSecrets();
        _repoMock.Setup(r => r.GetByIdAsync(12, OwnerId)).ReturnsAsync(agent);
        _repoMock.Setup(r => r.UpdateAsync(It.IsAny<Agent>())).ReturnsAsync((Agent a) => a);

        var result = await _sut.AtualizarAgenteAsync(_caller, 12, new AgentProfileUpdateInfo { Description = "mais formal" });

        Assert.NotEqual(true, result.IsError);
        Assert.Equal("mais formal", agent.Description);
        Assert.Equal("prompt", agent.SystemPrompt);
        Assert.Equal("ENC-sk-live", agent.AiApiKeyEncrypted);
        Assert.Equal("123:TOKEN", agent.TelegramBotToken);
    }

    [Fact]
    public async Task DefinirAgenteAtivo_ShouldReturnTheAgentWithActiveFalse()
    {
        var agent = AgentWithSecrets();
        _repoMock.Setup(r => r.GetByIdAsync(12, OwnerId)).ReturnsAsync(agent);
        _repoMock.Setup(r => r.UpdateAsync(It.IsAny<Agent>())).ReturnsAsync((Agent a) => a);

        var result = await _sut.DefinirAgenteAtivoAsync(_caller, 12, false);

        Assert.Contains("\"active\":false", McpTestContext.Text(result));
        Assert.Equal(0, agent.Status);
    }

    [Fact]
    public async Task DefinirAgenteAtivo_ShouldReturnToolError_WhenCallerIsNotTheOwner()
    {
        var agent = AgentWithSecrets();
        agent.OwnerUserId = 99;
        _repoMock.Setup(r => r.GetByIdAsync(12, OwnerId)).ReturnsAsync(agent);

        var result = await _sut.DefinirAgenteAtivoAsync(_caller, 12, false);

        Assert.True(result.IsError);
        Assert.Contains("Só o dono do agente pode suspendê-lo", McpTestContext.Text(result));
        Assert.Equal(1, agent.Status);
    }

    [Fact]
    public void ServerInstructions_ShouldSayAgentsAreNotDeleted_AndOnlyOwnerSuspends()
    {
        Assert.DoesNotContain("a exclusao e feita pelo usuario no painel", McpServerInstructions.Text);
        Assert.Contains("suspender", McpServerInstructions.Text);
    }

    [Fact]
    public void AgentTools_ShouldNotExposeAnyDeleteTool()
    {
        var toolNames = typeof(AgentTools).GetMethods()
            .Select(m => m.GetCustomAttributes(typeof(ModelContextProtocol.Server.McpServerToolAttribute), false)
                .OfType<ModelContextProtocol.Server.McpServerToolAttribute>().FirstOrDefault()?.Name)
            .Where(n => n != null)
            .ToList();

        Assert.Equal(5, toolNames.Count);
        Assert.DoesNotContain(toolNames, n => n!.Contains("excluir") || n.Contains("remover") || n.Contains("deletar") || n.Contains("delete"));
    }

    // ---------- criar_agente com plano (feature 028) ----------

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("platinum")]
    public async Task CriarAgente_ShouldReturnChooseAPlan_WithoutCreating_WhenThePlanIsMissingOrUnknown(string? plano)
    {
        var result = await _sut.CriarAgenteAsync(_caller, new AgentMcpCreateInfo { Plano = plano, Name = "Loja" });

        Assert.True(result.IsError);
        Assert.Contains("Escolha um plano.", McpTestContext.Text(result));
        _repoMock.Verify(r => r.CreateAsync(It.IsAny<Agent>()), Times.Never);
    }

    [Fact]
    public async Task CriarAgente_ShouldReturnInvalidCycle_WithoutCreating_WhenTheCycleIsUnknown()
    {
        var result = await _sut.CriarAgenteAsync(_caller, new AgentMcpCreateInfo { Plano = PlanKeys.Max, Name = "Loja", Ciclo = "semanal" });

        Assert.True(result.IsError);
        Assert.Equal(AgentTools.InvalidCycleMessage, McpTestContext.Text(result));
        _repoMock.Verify(r => r.CreateAsync(It.IsAny<Agent>()), Times.Never);
    }

    [Fact]
    public async Task CriarAgente_ShouldCreateWithoutWarning_WhenThePlanIncludesMcp()
    {
        Agent? created = null;
        ArrangeCreate(a => created = a);

        var result = await _sut.CriarAgenteAsync(_caller, new AgentMcpCreateInfo { Plano = " Business ", Name = "Loja", Ciclo = "anual" });

        Assert.NotEqual(true, result.IsError);
        Assert.Equal(PlanKeys.Business, created!.PlanKey);
        Assert.Equal(BillingCycle.Annual, created.BillingCycle);
        var text = McpTestContext.Text(result);
        Assert.Contains("\"mcp\":true", text);
        Assert.Contains("\"key\":\"business\"", text);
        Assert.Null(Aviso(result));
    }

    [Theory]
    [InlineData(PlanKeys.Free, "Gratuito")]
    [InlineData(PlanKeys.Basic, "Basic")]
    [InlineData(PlanKeys.Pro, "Pro")]
    public async Task CriarAgente_ShouldCreateAndWarn_WhenThePlanDoesNotIncludeMcp(string plano, string planName)
    {
        Agent? created = null;
        ArrangeCreate(a => created = a);

        var result = await _sut.CriarAgenteAsync(_caller, new AgentMcpCreateInfo { Plano = plano, Name = "Loja" });

        Assert.NotEqual(true, result.IsError);
        Assert.NotNull(created);
        Assert.Equal(plano, created!.PlanKey);
        Assert.Contains("\"mcp\":false", McpTestContext.Text(result));
        Assert.Equal(AgentTools.NoMcpWarning(planName), Aviso(result));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("mensal")]
    [InlineData("monthly")]
    public async Task CriarAgente_ShouldUseTheMonthlyCycle_WhenTheCycleIsOmittedOrMonthly(string? ciclo)
    {
        Agent? created = null;
        ArrangeCreate(a => created = a);

        await _sut.CriarAgenteAsync(_caller, new AgentMcpCreateInfo { Plano = PlanKeys.Max, Name = "Loja", Ciclo = ciclo });

        Assert.Equal(BillingCycle.Monthly, created!.BillingCycle);
    }

    [Fact]
    public async Task CriarAgente_ShouldNameTheAgentAva_WhenThePlanIsFree()
    {
        Agent? created = null;
        ArrangeCreate(a => created = a);

        var result = await _sut.CriarAgenteAsync(_caller, new AgentMcpCreateInfo { Plano = PlanKeys.Free, Name = "Nome Ignorado" });

        Assert.NotEqual(true, result.IsError);
        Assert.Equal("Ava", created!.Name);
        Assert.Equal("ava", created.Slug);
    }

    [Fact]
    public async Task ListarAgentes_ShouldShowThePlanAndTheMcpFlag()
    {
        _repoMock.Setup(r => r.GetAllByMemberAsync(OwnerId)).ReturnsAsync(
        [
            new Agent { AgentId = 1, Name = "A", Slug = "a", Status = 1, PlanKey = PlanKeys.Max },
            new Agent { AgentId = 2, Name = "B", Slug = "b", Status = 1, PlanKey = PlanKeys.Basic }
        ]);

        var result = await _sut.ListarAgentesAsync(_caller);

        var text = McpTestContext.Text(result);
        Assert.Contains("\"key\":\"max\"", text);
        Assert.Contains("\"key\":\"basic\"", text);
        Assert.Contains("\"mcp\":true", text);
        Assert.Contains("\"mcp\":false", text);
    }

    [Fact]
    public async Task ObterAgente_ShouldReturnThePlanMessage_WhenThePlanDoesNotIncludeMcp()
    {
        var agent = AgentWithSecrets();
        agent.PlanKey = PlanKeys.Basic;
        _repoMock.Setup(r => r.GetByIdAsync(12, OwnerId)).ReturnsAsync(agent);

        var result = await _sut.ObterAgenteAsync(_caller, 12);

        Assert.True(result.IsError);
        Assert.Equal("O plano Basic não inclui o MCP. Disponível a partir do plano Business.", McpTestContext.Text(result));
    }

    [Fact]
    public async Task AtualizarAgente_ShouldRefuseWithoutSaving_WhenThePlanDoesNotIncludeMcp()
    {
        var agent = AgentWithSecrets();
        agent.PlanKey = PlanKeys.Pro;
        _repoMock.Setup(r => r.GetByIdAsync(12, OwnerId)).ReturnsAsync(agent);

        var result = await _sut.AtualizarAgenteAsync(_caller, 12, new AgentProfileUpdateInfo { Description = "x" });

        Assert.True(result.IsError);
        Assert.Contains("não inclui o MCP", McpTestContext.Text(result));
        _repoMock.Verify(r => r.UpdateAsync(It.IsAny<Agent>()), Times.Never);
    }
}
