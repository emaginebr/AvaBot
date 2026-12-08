using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using AvaBot.Application.Services;
using AvaBot.Application.Services.AgentFunctions.Functions;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;
using AvaBot.Tests.API.Controllers;

namespace AvaBot.Tests.Application.Services.AgentFunctions.Functions;

/// <summary>Telegram e WhatsApp (antes ChannelToolsTest): nunca devolvem token nem segredo do webhook.</summary>
public class ChannelFunctionsTest
{
    private readonly AgentFunctionTestContext _ctx = new();
    private readonly Mock<IWppConnectService> _wppMock = new();

    public ChannelFunctionsTest()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();
        var sessionRepoMock = new Mock<IChatSessionRepository<ChatSession>>();
        var protectorMock = new Mock<ISecretProtector>();

        var toolProvider = new PowerBIToolProvider(
            new Mock<IAgentPowerBIConfigRepository<AgentPowerBIConfig>>().Object,
            new Mock<IPowerBIDatasetRepository<PowerBIDataset>>().Object,
            new Mock<IPowerBIQueryLogRepository<PowerBIQueryLog>>().Object,
            new Mock<IPowerBIClient>().Object, protectorMock.Object, config, NullLogger<PowerBIToolProvider>.Instance);
        var chatService = new ChatService(new SearchService(new Mock<IKnowledgeChunkRepository>().Object), new Mock<IAiService>().Object,
            sessionRepoMock.Object, new Mock<IChatMessageRepository<ChatMessage>>().Object, _ctx.Agents.Object, toolProvider, config,
            NullLogger<ChatService>.Instance);

        _ctx.Services.AddSingleton(new TelegramService(new Mock<ITelegramChatRepository<TelegramChat>>().Object, sessionRepoMock.Object,
            _ctx.Agents.Object, chatService, _ctx.AgentService, config, NullLogger<TelegramService>.Instance, ControllerTestHelpers.PlanPolicy()));
        _ctx.Services.AddSingleton(new WhatsappService(_wppMock.Object, _ctx.Agents.Object, _ctx.AgentService, chatService,
            new WhatsappAccessTestContext().Service, config, NullLogger<WhatsappService>.Instance, ControllerTestHelpers.PlanPolicy()));
    }

    private Agent ArrangeAgent(string? telegramToken, string planKey = PlanKeys.Max)
    {
        var agent = AgentFunctionTestContext.NewAgent(planKey);
        agent.Name = "Suporte";
        agent.Slug = "suporte";
        agent.TelegramBotName = "suporte_bot";
        agent.TelegramBotToken = telegramToken;
        agent.TelegramWebhookSecret = "SEGREDO";
        return _ctx.Arrange(agent);
    }

    [Fact]
    public async Task ObterTelegram_ShouldReportBotNotConfigured_WithoutCallingTelegram_WhenThereIsNoToken()
    {
        ArrangeAgent(null);

        var json = AgentFunctionTestContext.Json(await _ctx.RunAsync("obter_telegram"));

        Assert.Contains("\"botName\":\"suporte_bot\"", json);
        Assert.Contains("\"botConfigured\":false", json);
        Assert.Contains("\"webhookRegistered\":false", json);
        Assert.DoesNotContain("token", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("SEGREDO", json);
    }

    [Fact]
    public async Task RegistrarWebhookTelegram_ShouldGuideTheUser_WhenThereIsNoToken()
    {
        ArrangeAgent(null);

        var result = await _ctx.RunAsync("registrar_webhook_telegram");

        Assert.Equal(ChannelFunctions.MissingTokenMessage("Suporte"), AgentFunctionTestContext.Error(result));
    }

    [Fact]
    public async Task ObterTelegram_ShouldAnswerNotFound_WhenTheAgentIsNotAccessible()
    {
        var result = await _ctx.RunAsync("obter_telegram", agentId: 99);

        Assert.Equal("Agente nao encontrado", AgentFunctionTestContext.Error(result));
    }

    [Fact]
    public async Task ObterWhatsapp_ShouldReturnStatus_WithoutTheToken()
    {
        var agent = ArrangeAgent(null);
        agent.WhatsappToken = "WPP-TOKEN";
        _wppMock.Setup(w => w.GetSessionStateAsync("suporte")).ReturnsAsync(new WppSessionState("CONNECTED", null));

        var json = AgentFunctionTestContext.Json(await _ctx.RunAsync("obter_whatsapp"));

        Assert.Contains("\"status\":\"CONNECTED\"", json);
        Assert.Contains("\"isConnected\":true", json);
        Assert.DoesNotContain("WPP-TOKEN", json);
    }

    [Fact]
    public async Task ObterWhatsapp_ShouldReportNotStarted_WithoutCallingWppConnect_WhenThereIsNoSession()
    {
        ArrangeAgent(null);

        var json = AgentFunctionTestContext.Json(await _ctx.RunAsync("obter_whatsapp"));

        Assert.Contains($"\"status\":\"{ChannelFunctions.NotStartedStatus}\"", json);
        Assert.Contains("\"isConnected\":false", json);
        _wppMock.Verify(w => w.GetSessionStateAsync(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task ObterWhatsapp_ShouldTurnAWppConnectFailure_IntoAReadableMessage()
    {
        var agent = ArrangeAgent(null);
        agent.WhatsappToken = "WPP-TOKEN";
        _wppMock.Setup(w => w.GetSessionStateAsync("suporte")).ThrowsAsync(new HttpRequestException("connection refused"));

        var result = await _ctx.RunAsync("obter_whatsapp");

        Assert.Equal("Nao foi possivel consultar o WhatsApp: connection refused", AgentFunctionTestContext.Error(result));
    }

    // ---------- Plano (feature 028) ----------

    [Fact]
    public async Task ObterTelegram_ShouldRefuseWithTheMcpMessage_WhenTheAgentIsBasic()
    {
        ArrangeAgent("123:TOKEN", PlanKeys.Basic);

        var result = await _ctx.RunAsync("obter_telegram");

        Assert.Equal("O plano Basic não inclui o MCP. Disponível a partir do plano Business.", AgentFunctionTestContext.Error(result));
    }

    [Fact]
    public async Task ObterWhatsapp_ShouldRefuseWithoutCallingWppConnect_WhenTheAgentIsPro()
    {
        var agent = ArrangeAgent(null, PlanKeys.Pro);
        agent.WhatsappToken = "WPP-TOKEN";

        var result = await _ctx.RunAsync("obter_whatsapp");

        Assert.Contains("não inclui o MCP", AgentFunctionTestContext.Error(result));
        _wppMock.Verify(w => w.GetSessionStateAsync(It.IsAny<string>()), Times.Never);
    }
}
