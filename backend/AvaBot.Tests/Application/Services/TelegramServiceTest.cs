using AutoMapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Telegram.Bot.Types;
using Xunit;
using AvaBot.Application.Profiles;
using AvaBot.Application.Services;
using AvaBot.Application.Services.Email;
using AvaBot.Application.Services.Plans;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Tests.Application.Services;

/// <summary>
/// Endereço do webhook do Telegram por ambiente (feature 024): vem de Telegram:WebhookBaseUrl, para
/// que um bot configurado em homologação não registre o webhook em produção.
/// </summary>
public class TelegramServiceTest
{
    private static IConfiguration Config(string? webhookBaseUrl)
    {
        var values = new Dictionary<string, string?>();
        if (webhookBaseUrl is not null) values["Telegram:WebhookBaseUrl"] = webhookBaseUrl;
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    [Fact]
    public void BuildWebhookUrl_ShouldUseTheConfiguredBaseUrl()
    {
        var url = TelegramService.BuildWebhookUrl(Config("https://homolog.avabot.net/api/telegram"), "slug-x");

        Assert.Equal("https://homolog.avabot.net/api/telegram/slug-x/webhook", url);
    }

    [Fact]
    public void BuildWebhookUrl_ShouldKeepTheProductionUrl_WhenNotConfigured()
    {
        var url = TelegramService.BuildWebhookUrl(Config(null), "slug-x");

        Assert.Equal("https://avabot.net/api/telegram/slug-x/webhook", url);
    }

    [Fact]
    public void BuildWebhookUrl_ShouldIgnoreTrailingSlash()
    {
        var url = TelegramService.BuildWebhookUrl(Config("https://homolog.avabot.net/api/telegram/"), "slug-x");

        Assert.Equal("https://homolog.avabot.net/api/telegram/slug-x/webhook", url);
    }

    // ---------- Plano sem Telegram (feature 028, T040) ----------

    private const long OwnerId = 7;

    private sealed class Context
    {
        public Mock<IAgentRepository<Agent>> Agents { get; } = new();
        public Mock<ITelegramChatRepository<TelegramChat>> Chats { get; } = new(MockBehavior.Strict);
        public Mock<IChatSessionRepository<ChatSession>> Sessions { get; } = new(MockBehavior.Strict);
        public TelegramService Sut { get; }
        public Mock<IAgentFreezeService> Freeze { get; } = new();

        public Context()
        {
            var expr = new MapperConfigurationExpression();
            expr.AddProfile<AgentProfile>();
            IMapper mapper = new MapperConfiguration(expr, NullLoggerFactory.Instance).CreateMapper();
            var config = Config(null);
            var protector = new Mock<ISecretProtector>();
            var policy = AvaBot.Tests.API.Controllers.ControllerTestHelpers.PlanPolicy();
            var agentService = new AgentService(Agents.Object, protector.Object, mapper, Mock.Of<IEmailNotificationService>(),
                Microsoft.Extensions.Options.Options.Create(new AvaBot.DTO.Settings.AvaBotModelsSettings()), policy,
                Mock.Of<IAgentPlanChangeRepository<AgentPlanChange>>());
            var toolProvider = new PowerBIToolProvider(
                new Mock<IAgentPowerBIConfigRepository<AgentPowerBIConfig>>().Object,
                new Mock<IPowerBIDatasetRepository<PowerBIDataset>>().Object,
                new Mock<IPowerBIQueryLogRepository<PowerBIQueryLog>>().Object, new Mock<IPowerBIClient>().Object, protector.Object, config,
                NullLogger<PowerBIToolProvider>.Instance);
            var chatService = new ChatService(new SearchService(new Mock<IKnowledgeChunkRepository>().Object), new Mock<IAiService>(MockBehavior.Strict).Object,
                Sessions.Object, new Mock<IChatMessageRepository<ChatMessage>>(MockBehavior.Strict).Object, Agents.Object, toolProvider, config,
                NullLogger<ChatService>.Instance);

            Freeze.Setup(f => f.GetAsync(It.IsAny<Agent>())).ReturnsAsync(AgentFreezeState.NotFrozen);
            Sut = new TelegramService(Chats.Object, Sessions.Object, Agents.Object, chatService, agentService, config,
                NullLogger<TelegramService>.Instance, policy, Freeze.Object);
        }
    }

    private static Agent BotAgent(string planKey, string? token = "123456:ABCDEF") => new()
    {
        AgentId = 9,
        OwnerUserId = OwnerId,
        Name = "Loja",
        Slug = "loja",
        Status = 1,
        PlanKey = planKey,
        TelegramBotToken = token,
        TelegramWebhookSecret = "SECRET"
    };

    private static Update TextUpdate(string text) => new()
    {
        Id = 1,
        Message = new Message
        {
            Id = 10,
            Text = text,
            Date = DateTime.UtcNow,
            Chat = new Chat { Id = 555, Type = Telegram.Bot.Types.Enums.ChatType.Private },
            From = new Telegram.Bot.Types.User { Id = 555, FirstName = "Maria" }
        }
    };

    [Theory]
    [InlineData("free")]
    [InlineData("basic")]
    [InlineData("desconhecido")]
    public async Task ProcessUpdateAsync_ShouldIgnoreTheMessageSilently_WhenThePlanHasNoTelegram(string planKey)
    {
        var ctx = new Context();
        var agent = BotAgent(planKey);

        var ex = await Record.ExceptionAsync(() => ctx.Sut.ProcessUpdateAsync(agent, TextUpdate("oi")));

        Assert.Null(ex);
        // Mocks estritos: nenhuma sessao, chat ou mensagem tocados.
        ctx.Chats.VerifyNoOtherCalls();
        ctx.Sessions.VerifyNoOtherCalls();
        Assert.Equal("123456:ABCDEF", agent.TelegramBotToken);
    }

    [Fact]
    public async Task ProcessUpdateAsync_ShouldIgnoreTheStartCommand_WhenThePlanHasNoTelegram()
    {
        var ctx = new Context();

        await ctx.Sut.ProcessUpdateAsync(BotAgent("basic"), TextUpdate("/start"));

        ctx.Chats.VerifyNoOtherCalls();
        ctx.Sessions.VerifyNoOtherCalls();
    }

    public static TheoryData<string, Func<TelegramService, Task>> ConfigOperations() => new()
    {
        { "setup", s => s.SetupWebhookAsync(9, OwnerId) },
        { "info", s => s.GetWebhookInfoAsync(9, OwnerId) },
        { "regenerate", s => s.RegenerateWebhookSecretAsync(9, OwnerId) }
    };

    [Theory]
    [MemberData(nameof(ConfigOperations))]
    public async Task ConfigOperations_ShouldRefuseWithThePlanMessage_WhenThePlanHasNoTelegram(string operation, Func<TelegramService, Task> act)
    {
        var ctx = new Context();
        var agent = BotAgent("basic");
        ctx.Agents.Setup(r => r.GetByIdAsync(9, OwnerId)).ReturnsAsync(agent);

        var ex = await Assert.ThrowsAsync<PlanFeatureUnavailableException>(() => act(ctx.Sut));

        Assert.False(string.IsNullOrEmpty(operation));
        Assert.Equal(PlanFeature.Telegram, ex.Feature);
        Assert.Equal("O plano Basic não inclui o Telegram. Disponível a partir do plano Pro.", ex.Message);
        Assert.Equal("SECRET", agent.TelegramWebhookSecret);
        ctx.Agents.Verify(r => r.UpdateAsync(It.IsAny<Agent>()), Times.Never);
    }

    [Theory]
    [MemberData(nameof(ConfigOperations))]
    public async Task ConfigOperations_ShouldPassThePlanCheck_WhenThePlanIncludesTelegram(string operation, Func<TelegramService, Task> act)
    {
        // Sem token configurado a operacao para antes de chamar o Telegram: prova que o plano liberou.
        var ctx = new Context();
        ctx.Agents.Setup(r => r.GetByIdAsync(9, OwnerId)).ReturnsAsync(BotAgent("pro", token: null));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => act(ctx.Sut));

        Assert.False(string.IsNullOrEmpty(operation));
        Assert.Equal("Agente nao possui TelegramBotToken configurado", ex.Message);
    }

    // ---------- Conta congelada (feature 033, T038) ----------

    [Theory]
    [InlineData("oi")]
    [InlineData("/start")]
    public async Task ProcessUpdateAsync_ShouldIgnoreTheMessageSilently_WhenFrozen(string text)
    {
        var ctx = new Context();
        var agent = BotAgent("pro");
        ctx.Freeze.Setup(f => f.GetAsync(agent)).ReturnsAsync(new AgentFreezeState(true, new DateOnly(2026, 12, 4)));

        var ex = await Record.ExceptionAsync(() => ctx.Sut.ProcessUpdateAsync(agent, TextUpdate(text)));

        Assert.Null(ex);
        // Mocks estritos: nenhuma sessao nem chat tocados; a configuracao fica guardada.
        ctx.Chats.VerifyNoOtherCalls();
        ctx.Sessions.VerifyNoOtherCalls();
        ctx.Freeze.Verify(f => f.GetAsync(agent), Times.Once);
        Assert.Equal("123456:ABCDEF", agent.TelegramBotToken);
    }

    [Fact]
    public async Task ProcessUpdateAsync_ShouldNotEvenCheckTheFreeze_WhenThePlanHasNoTelegram()
    {
        var ctx = new Context();

        await ctx.Sut.ProcessUpdateAsync(BotAgent("basic"), TextUpdate("oi"));

        ctx.Freeze.Verify(f => f.GetAsync(It.IsAny<Agent>()), Times.Never);
    }
}
