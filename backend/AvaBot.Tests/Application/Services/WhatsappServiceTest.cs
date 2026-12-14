using AvaBot.Application.Services.Email;
using System.Text.Json;
using AutoMapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using AvaBot.Application.Profiles;
using AvaBot.Application.Services;
using AvaBot.Domain.Enums;
using AvaBot.Domain.Models;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Tests.Application.Services;

/// <summary>
/// Ordem do webhook com o controle de acesso (feature 018, contracts/whatsapp-webhook-flow.md §1).
/// ChatService e concreto: "chegou na IA" e verificado pela criacao da sessao (IChatSessionRepository.CreateAsync),
/// que acontece antes de qualquer chamada ao modelo. O erro seguinte (modelo nao configurado) e engolido pelo webhook.
/// </summary>
public class WhatsappServiceTest
{
    private const string Slug = "suporte";
    private readonly Mock<IWppConnectService> _wppMock = new();
    private readonly Mock<IAgentRepository<Agent>> _agentRepoMock = new();
    private readonly Mock<IChatSessionRepository<ChatSession>> _sessionRepoMock = new();
    private readonly Mock<IAiService> _openAIMock = new();
    private readonly WhatsappAccessTestContext _access = new();
    private readonly WhatsappService _sut;
    // Feature 033: conta congelada (plano pago vencido); por padrao, nao congelada.
    private readonly Mock<AvaBot.Application.Services.Plans.IAgentFreezeService> _freezeMock = new();
    private readonly Agent _agent = new()
    {
        AgentId = WhatsappAccessTestContext.AgentId,
        Name = "Suporte",
        Slug = Slug,
        Status = 1,
        WhatsappToken = "token",
        ChatModel = "gpt-4o",
        SystemPrompt = "Voce e um assistente."
    };

    public WhatsappServiceTest()
    {
        var expr = new MapperConfigurationExpression();
        expr.AddProfile<AgentProfile>();
        IMapper mapper = new MapperConfiguration(expr, NullLoggerFactory.Instance).CreateMapper();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();
        var chunkRepositoryMock = new Mock<IKnowledgeChunkRepository>();
        var protectorMock = new Mock<ISecretProtector>();

        var agentService = new AgentService(_agentRepoMock.Object, protectorMock.Object, mapper, Mock.Of<IEmailNotificationService>(),
            Microsoft.Extensions.Options.Options.Create(new AvaBot.DTO.Settings.AvaBotModelsSettings()), AvaBot.Tests.API.Controllers.ControllerTestHelpers.PlanPolicy(), Mock.Of<AvaBot.Infra.Interfaces.Repository.IAgentPlanChangeRepository<AvaBot.Domain.Models.AgentPlanChange>>());
        var toolProvider = new PowerBIToolProvider(
            new Mock<IAgentPowerBIConfigRepository<AgentPowerBIConfig>>().Object,
            new Mock<IPowerBIDatasetRepository<PowerBIDataset>>().Object,
            new Mock<IPowerBIQueryLogRepository<PowerBIQueryLog>>().Object, new Mock<IPowerBIClient>().Object, protectorMock.Object, config,
            NullLogger<PowerBIToolProvider>.Instance);
        var chatService = new ChatService(new SearchService(chunkRepositoryMock.Object), _openAIMock.Object, _sessionRepoMock.Object,
            new Mock<IChatMessageRepository<ChatMessage>>().Object, _agentRepoMock.Object, toolProvider, config, NullLogger<ChatService>.Instance);

        _agentRepoMock.Setup(r => r.GetBySlugAsync(Slug)).ReturnsAsync(_agent);
        _wppMock.Setup(w => w.GetStatusAsync(Slug)).ReturnsAsync("CONNECTED");
        _sessionRepoMock.Setup(r => r.CreateAsync(It.IsAny<ChatSession>())).ReturnsAsync((ChatSession s) => { s.ChatSessionId = 1; return s; });

        _sut = new WhatsappService(_wppMock.Object, _agentRepoMock.Object, agentService, chatService, _access.Service, config,
            NullLogger<WhatsappService>.Instance, AvaBot.Tests.API.Controllers.ControllerTestHelpers.PlanPolicy(), _freezeMock.Object);
        _freezeMock.Setup(f => f.GetAsync(It.IsAny<Agent>())).ReturnsAsync(AvaBot.Application.Services.Plans.AgentFreezeState.NotFrozen);
    }

    private static JsonElement Payload(string from, string body = "oi", string type = "chat", bool isGroup = false, string? author = null)
    {
        var json = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["event"] = "onmessage",
            ["session"] = Slug,
            ["timestamp"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 60,
            ["from"] = from,
            ["author"] = author,
            ["type"] = type,
            ["body"] = body,
            ["isGroupMsg"] = isGroup,
            ["sender"] = new Dictionary<string, object?> { ["pushname"] = "Maria" }
        });
        return JsonDocument.Parse(json).RootElement;
    }

    private void VerifyReachedChat(Times times) => _sessionRepoMock.Verify(r => r.CreateAsync(It.IsAny<ChatSession>()), times);

    [Fact]
    public async Task ModeAll_ShouldGoStraightToChat_WithoutAccessChecks()
    {
        await _sut.ProcessWebhookAsync(Slug, Payload("5511987654321@c.us"));

        VerifyReachedChat(Times.Once());
        _access.Contacts.VerifyNoOtherCalls();
        _wppMock.Verify(w => w.GetPhoneByLidAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task ModeAll_UnsupportedType_ShouldStillSendTheTypeRejection()
    {
        await _sut.ProcessWebhookAsync(Slug, Payload("5511987654321@c.us", "", "ptt"));

        _wppMock.Verify(w => w.SendMessageAsync(Slug, "5511987654321", "Desculpe, eu so consigo processar mensagens de texto."), Times.Once);
        VerifyReachedChat(Times.Never());
    }

    [Fact]
    public async Task Restricted_Unauthorized_ShouldSendOffer_AndNeverReachChat()
    {
        _agent.WhatsappAccessMode = WhatsappAccessMode.Restricted;

        await _sut.ProcessWebhookAsync(Slug, Payload("5511987654321@c.us"));

        _wppMock.Verify(w => w.SendMessageAsync(Slug, "5511987654321", WhatsappAccessDefaults.OfferMessage), Times.Once);
        VerifyReachedChat(Times.Never());
        _openAIMock.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Restricted_Ignore_ShouldSendNothing()
    {
        _agent.WhatsappAccessMode = WhatsappAccessMode.Restricted;
        _access.ArrangeState("5511987654321@c.us", _access.Time.UtcNow.AddMinutes(-5), _access.Time.UtcNow.AddMinutes(-5));

        await _sut.ProcessWebhookAsync(Slug, Payload("5511987654321@c.us", "oi de novo"));

        _wppMock.Verify(w => w.SendMessageAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        VerifyReachedChat(Times.Never());
    }

    [Fact]
    public async Task Restricted_AuthorizedContact_ShouldReachChat()
    {
        _agent.WhatsappAccessMode = WhatsappAccessMode.Restricted;
        _access.Contacts.Setup(c => c.FindBySenderAsync(_agent.AgentId, "551187654321", "5511987654321@c.us"))
            .ReturnsAsync(new WhatsappContact { WhatsappContactId = 1, Name = "Ana", WhatsappId = "5511987654321@c.us" });

        await _sut.ProcessWebhookAsync(Slug, Payload("5511987654321@c.us"));

        VerifyReachedChat(Times.Once());
    }

    [Fact]
    public async Task Restricted_UnsupportedTypeFromUnauthorized_ShouldGetOffer_NotTypeRejection()
    {
        _agent.WhatsappAccessMode = WhatsappAccessMode.Restricted;

        await _sut.ProcessWebhookAsync(Slug, Payload("5511987654321@c.us", "", "ptt"));

        _wppMock.Verify(w => w.SendMessageAsync(Slug, "5511987654321", WhatsappAccessDefaults.OfferMessage), Times.Once);
        _wppMock.Verify(w => w.SendMessageAsync(Slug, It.IsAny<string>(), "Desculpe, eu so consigo processar mensagens de texto."), Times.Never);
    }

    [Fact]
    public async Task Restricted_LidSender_ShouldResolvePhoneBeforeEvaluating()
    {
        _agent.WhatsappAccessMode = WhatsappAccessMode.Restricted;
        _wppMock.Setup(w => w.GetPhoneByLidAsync(Slug, "998877@lid")).ReturnsAsync("5511987654321");
        _access.Contacts.Setup(c => c.FindBySenderAsync(_agent.AgentId, "551187654321", "998877@lid"))
            .ReturnsAsync(new WhatsappContact { WhatsappContactId = 1, Name = "Ana", PhoneMatchKey = "551187654321" });

        await _sut.ProcessWebhookAsync(Slug, Payload("998877@lid"));

        _wppMock.Verify(w => w.GetPhoneByLidAsync(Slug, "998877@lid"), Times.Once);
        VerifyReachedChat(Times.Once());
    }

    [Fact]
    public async Task Restricted_GroupMention_ShouldCheckTheAuthor_AndIgnoreUnauthorized()
    {
        _agent.WhatsappAccessMode = WhatsappAccessMode.Restricted;
        _wppMock.Setup(w => w.GetBotLidAsync(Slug, "120363@g.us")).ReturnsAsync("bot@lid");
        var json = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["event"] = "onmessage",
            ["timestamp"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 60,
            ["from"] = "120363@g.us",
            ["author"] = "5511987654321@c.us",
            ["type"] = "chat",
            ["body"] = "@bot oi",
            ["isGroupMsg"] = true,
            ["mentionedJidList"] = new[] { "bot@lid" }
        });

        await _sut.ProcessWebhookAsync(Slug, JsonDocument.Parse(json).RootElement);

        _access.Contacts.Verify(c => c.FindBySenderAsync(_agent.AgentId, "551187654321", "5511987654321@c.us"), Times.Once);
        _wppMock.Verify(w => w.SendMessageAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        VerifyReachedChat(Times.Never());
    }

    // ---- Inicio de sessao (pareamento por QR Code) ----

    private const long OwnerId = 7;

    private void ArrangeOwnedAgent() =>
        _agentRepoMock.Setup(r => r.GetBySlugAsync(Slug, OwnerId)).ReturnsAsync(_agent);

    [Theory]
    [InlineData("INITIALIZING")]
    [InlineData("QRCODE")]
    [InlineData("CLOSING")]
    [InlineData("CONNECTED")]
    public async Task StartSession_WhenSessionIsAlreadyRunning_ShouldNotCloseNorStartAgain(string status)
    {
        ArrangeOwnedAgent();
        _wppMock.Setup(w => w.GetSessionStateAsync(Slug)).ReturnsAsync(new WppSessionState(status, status == "QRCODE" ? "data:image/png;base64,QR" : null));

        var result = await _sut.StartSessionAsync(Slug, OwnerId);

        Assert.Equal(status, result.Status);
        Assert.Equal(status == "CONNECTED", result.IsConnected);
        Assert.Equal(status == "QRCODE" ? "data:image/png;base64,QR" : null, result.QrCode);
        _wppMock.Verify(w => w.CloseSessionAsync(It.IsAny<string>()), Times.Never);
        _wppMock.Verify(w => w.StartSessionAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task StartSession_WhenSessionIsClosed_ShouldStartWithoutClosingFirst()
    {
        ArrangeOwnedAgent();
        _wppMock.Setup(w => w.GetSessionStateAsync(Slug)).ReturnsAsync(new WppSessionState("CLOSED", null));
        _wppMock.Setup(w => w.GenerateTokenAsync(Slug)).ReturnsAsync("novo-token");

        var result = await _sut.StartSessionAsync(Slug, OwnerId);

        Assert.Equal("INITIALIZING", result.Status);
        _wppMock.Verify(w => w.CloseSessionAsync(It.IsAny<string>()), Times.Never);
        // Feature 040 (US2): a URL registrada leva o segredo novo, gravado no agente.
        _agentRepoMock.Verify(r => r.UpdateAsync(It.Is<Agent>(a =>
            a.WhatsappToken == "novo-token" && a.WhatsappWebhookSecret != null && a.WhatsappWebhookSecret.Length >= 43)), Times.Once);
        _wppMock.Verify(w => w.StartSessionAsync(Slug, It.Is<string>(url =>
            url.StartsWith($"http://localhost:5000/whatsapp/{Slug}/webhook?token=") && url.Length > 60)), Times.Once);
    }

    [Fact]
    public async Task StartSession_ShouldGenerateANewWebhookSecret_EachTime()
    {
        ArrangeOwnedAgent();
        _wppMock.Setup(w => w.GetSessionStateAsync(Slug)).ReturnsAsync(new WppSessionState("CLOSED", null));
        _wppMock.Setup(w => w.GenerateTokenAsync(Slug)).ReturnsAsync("novo-token");
        var urls = new List<string>();
        _wppMock.Setup(w => w.StartSessionAsync(Slug, It.IsAny<string>())).Callback<string, string>((_, url) => urls.Add(url)).Returns(Task.CompletedTask);

        await _sut.StartSessionAsync(Slug, OwnerId);
        await _sut.StartSessionAsync(Slug, OwnerId);

        Assert.Equal(2, urls.Count);
        Assert.NotEqual(urls[0], urls[1]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("errado")]
    public async Task IsWebhookAuthorized_ShouldRefuse_WithoutTheAgentSecret(string? token)
    {
        _agentRepoMock.Setup(r => r.GetBySlugAsync(Slug)).ReturnsAsync(new Agent { AgentId = 1, Slug = Slug, WhatsappWebhookSecret = "segredo-certo" });

        Assert.False(await _sut.IsWebhookAuthorizedAsync(Slug, token));
    }

    [Fact]
    public async Task IsWebhookAuthorized_ShouldRefuse_WhenTheAgentHasNoSecret()
    {
        _agentRepoMock.Setup(r => r.GetBySlugAsync(Slug)).ReturnsAsync(new Agent { AgentId = 1, Slug = Slug });

        Assert.False(await _sut.IsWebhookAuthorizedAsync(Slug, "qualquer"));
    }

    [Fact]
    public async Task IsWebhookAuthorized_ShouldAccept_TheAgentSecret()
    {
        _agentRepoMock.Setup(r => r.GetBySlugAsync(Slug)).ReturnsAsync(new Agent { AgentId = 1, Slug = Slug, WhatsappWebhookSecret = "segredo-certo" });

        Assert.True(await _sut.IsWebhookAuthorizedAsync(Slug, "segredo-certo"));
    }

    [Theory]
    [InlineData("5511987654321@c.us", "****4321")]
    [InlineData("123", "****")]
    [InlineData(null, "")]
    public void MaskPhone_ShouldKeepOnlyTheLastFourDigits(string? phone, string expected) =>
        Assert.Equal(expected, WhatsappService.MaskPhone(phone));

    [Fact]
    public async Task StartSession_WhenStatusCannotBeRead_ShouldTreatAsClosedAndStart()
    {
        ArrangeOwnedAgent();
        _wppMock.Setup(w => w.GetSessionStateAsync(Slug)).ThrowsAsync(new HttpRequestException("401"));
        _wppMock.Setup(w => w.GenerateTokenAsync(Slug)).ReturnsAsync("novo-token");

        await _sut.StartSessionAsync(Slug, OwnerId);

        _wppMock.Verify(w => w.StartSessionAsync(Slug, It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task StartSession_WhenSessionIsInError_ShouldCleanUpBeforeStarting()
    {
        ArrangeOwnedAgent();
        _wppMock.Setup(w => w.GetSessionStateAsync(Slug)).ReturnsAsync(new WppSessionState("ERROR", null));
        _wppMock.Setup(w => w.GenerateTokenAsync(Slug)).ReturnsAsync("novo-token");
        var calls = new List<string>();
        _wppMock.Setup(w => w.CloseSessionAsync(Slug)).Callback(() => calls.Add("close")).Returns(Task.CompletedTask);
        _wppMock.Setup(w => w.StartSessionAsync(Slug, It.IsAny<string>())).Callback(() => calls.Add("start")).Returns(Task.CompletedTask);

        await _sut.StartSessionAsync(Slug, OwnerId);

        Assert.Equal(new[] { "close", "start" }, calls);
    }

    [Fact]
    public async Task StartSession_ConcurrentClicks_ShouldStartOnlyOnce()
    {
        ArrangeOwnedAgent();
        var started = false;
        _wppMock.Setup(w => w.GetSessionStateAsync(Slug))
            .ReturnsAsync(() => new WppSessionState(started ? "INITIALIZING" : "CLOSED", null));
        _wppMock.Setup(w => w.GenerateTokenAsync(Slug)).ReturnsAsync("novo-token");
        _wppMock.Setup(w => w.StartSessionAsync(Slug, It.IsAny<string>()))
            .Returns(async () => { await Task.Delay(50); started = true; });

        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => _sut.StartSessionAsync(Slug, OwnerId)));

        _wppMock.Verify(w => w.StartSessionAsync(Slug, It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task GetStatus_WhilePairing_ShouldReturnTheCurrentQrCode()
    {
        ArrangeOwnedAgent();
        _wppMock.Setup(w => w.GetSessionStateAsync(Slug)).ReturnsAsync(new WppSessionState("QRCODE", "data:image/png;base64,QR2"));

        var result = await _sut.GetStatusAsync(Slug, OwnerId);

        Assert.Equal("QRCODE", result.Status);
        Assert.False(result.IsConnected);
        Assert.Equal("data:image/png;base64,QR2", result.QrCode);
    }

    // ---------- Plano sem WhatsApp (feature 028, T040) ----------

    [Theory]
    [InlineData("free")]
    [InlineData("basic")]
    [InlineData("pro")]
    public async Task ProcessWebhookAsync_ShouldIgnoreTheMessage_WhenThePlanHasNoWhatsapp(string planKey)
    {
        _agent.PlanKey = planKey;

        await _sut.ProcessWebhookAsync(Slug, Payload("5511987654321@c.us"));

        VerifyReachedChat(Times.Never());
        _wppMock.Verify(w => w.SendMessageAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        _access.Contacts.VerifyNoOtherCalls();
        // A configuracao fica guardada (FR-010).
        Assert.Equal("token", _agent.WhatsappToken);
    }

    [Fact]
    public async Task ProcessWebhookAsync_ShouldIgnoreEvenTheTypeRejection_WhenThePlanHasNoWhatsapp()
    {
        _agent.PlanKey = "basic";

        await _sut.ProcessWebhookAsync(Slug, Payload("5511987654321@c.us", "", "ptt"));

        _wppMock.Verify(w => w.SendMessageAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task ProcessWebhookAsync_ShouldReachChat_WhenThePlanIncludesWhatsapp()
    {
        _agent.PlanKey = "business";

        await _sut.ProcessWebhookAsync(Slug, Payload("5511987654321@c.us"));

        VerifyReachedChat(Times.Once());
    }

    public static TheoryData<string, Func<WhatsappService, Task>> ConfigOperations() => new()
    {
        { "start-session", s => s.StartSessionAsync(Slug, OwnerId) },
        { "qrcode", s => s.GetQrCodeAsync(Slug, OwnerId) },
        { "status", s => s.GetStatusAsync(Slug, OwnerId) },
        { "disconnect", s => s.DisconnectAsync(Slug, OwnerId) }
    };

    [Theory]
    [MemberData(nameof(ConfigOperations))]
    public async Task ConfigOperations_ShouldRefuseWithoutCallingWppConnect_WhenThePlanHasNoWhatsapp(string operation, Func<WhatsappService, Task> act)
    {
        _agent.PlanKey = "pro";
        ArrangeOwnedAgent();

        var ex = await Assert.ThrowsAsync<AvaBot.Application.Services.Plans.PlanFeatureUnavailableException>(() => act(_sut));

        Assert.Equal(AvaBot.DTO.PlanFeature.Whatsapp, ex.Feature);
        Assert.Equal("O plano Pro não inclui o WhatsApp. Disponível a partir do plano Business.", ex.Message);
        Assert.False(string.IsNullOrEmpty(operation));
        _wppMock.Verify(w => w.StartSessionAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        _wppMock.Verify(w => w.GetQrCodeAsync(It.IsAny<string>()), Times.Never);
        _wppMock.Verify(w => w.GetSessionStateAsync(It.IsAny<string>()), Times.Never);
        _wppMock.Verify(w => w.LogoutSessionAsync(It.IsAny<string>()), Times.Never);
    }

    // ---------- Conta congelada (feature 033, T038) ----------

    [Theory]
    [InlineData("chat")]
    [InlineData("ptt")]
    public async Task ProcessWebhookAsync_ShouldIgnoreTheMessage_WhenFrozen(string type)
    {
        _agent.PlanKey = "business";
        _freezeMock.Setup(f => f.GetAsync(_agent))
            .ReturnsAsync(new AvaBot.Application.Services.Plans.AgentFreezeState(true, new DateOnly(2026, 12, 4)));

        await _sut.ProcessWebhookAsync(Slug, Payload("5511987654321@c.us", type == "chat" ? "oi" : "", type));

        VerifyReachedChat(Times.Never());
        _wppMock.Verify(w => w.SendMessageAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        _access.Contacts.VerifyNoOtherCalls();
        _openAIMock.VerifyNoOtherCalls();
        Assert.Equal("token", _agent.WhatsappToken);
    }

    [Fact]
    public async Task ProcessWebhookAsync_Restricted_ShouldNotOfferAccess_WhenFrozen()
    {
        _agent.PlanKey = "business";
        _agent.WhatsappAccessMode = WhatsappAccessMode.Restricted;
        _freezeMock.Setup(f => f.GetAsync(_agent))
            .ReturnsAsync(new AvaBot.Application.Services.Plans.AgentFreezeState(true, new DateOnly(2026, 12, 4)));

        await _sut.ProcessWebhookAsync(Slug, Payload("5511987654321@c.us"));

        _wppMock.Verify(w => w.SendMessageAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        _access.Contacts.VerifyNoOtherCalls();
    }
}
