using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;
using AvaBot.Application.Services.Email;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Settings;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Tests.Application.Services.Email;

/// <summary>Feature 025: destinatarios e campos de cada email.</summary>
public class EmailNotificationServiceTest
{
    private readonly Mock<IUserRepository<User>> _users = new();
    private readonly Mock<IAgentMemberRepository<AgentMember>> _members = new();
    private readonly Mock<IMailerSendAppService> _mailerSend = new();
    private readonly EmailQueue _queue = new(NullLogger<EmailQueue>.Instance);
    private readonly EmailNotificationService _sut;

    private static readonly User Owner = new() { UserId = 7, Name = "Ana", Email = "ana@x.com", Status = 1 };
    private static readonly User Member = new() { UserId = 8, Name = "Bia", Email = "bia@x.com", Status = 1 };
    private static readonly User Inactive = new() { UserId = 9, Name = "Caio", Email = "caio@x.com", Status = 0 };
    private readonly Agent _agent = new() { AgentId = 12, Name = "Suporte", OwnerUserId = 7 };

    public EmailNotificationServiceTest()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["App:PublicUrl"] = "https://homolog.avabot.net"
        }).Build();
        var links = new EmailLinkBuilder(config);
        var dispatcher = new EmailDispatcher(_mailerSend.Object, new EmailTemplateRenderer(config, links),
            Options.Create(new MailerSendSettings()), NullLogger<EmailDispatcher>.Instance);
        _users.Setup(u => u.GetByIdAsync(7)).ReturnsAsync(Owner);
        _users.Setup(u => u.GetByIdAsync(8)).ReturnsAsync(Member);
        _sut = new EmailNotificationService(_queue, dispatcher, links, _users.Object, _members.Object,
            NullLogger<EmailNotificationService>.Instance);
    }

    private List<EmailMessage> Drain()
    {
        var list = new List<EmailMessage>();
        while (_queue.Reader.TryRead(out var message))
            list.Add(message);
        return list;
    }

    [Fact]
    public async Task AgentSuspended_ShouldSendOneEmailPerActiveMember()
    {
        _members.Setup(m => m.ListByAgentAsync(12)).ReturnsAsync(new List<AgentMember>
        {
            new() { AgentId = 12, UserId = 7, User = Owner },
            new() { AgentId = 12, UserId = 8, User = Member },
            new() { AgentId = 12, UserId = 9, User = Inactive }
        });

        await _sut.NotifyAgentStatusChangedAsync(_agent, 7, active: false, DateTime.UtcNow);

        var messages = Drain();
        Assert.Equal(new[] { "ana@x.com", "bia@x.com" }, messages.Select(m => m.ToEmail));
        Assert.All(messages, m =>
        {
            Assert.Equal(EmailTemplate.AgentSuspended, m.Template);
            Assert.Equal("Suporte", m.Fields["agentName"]);
            Assert.Equal("Ana", m.Fields["actorName"]);
            Assert.Equal("https://homolog.avabot.net/admin/settings", m.Fields["settingsUrl"]);
        });
    }

    [Fact]
    public async Task AgentReactivated_ShouldUseReactivatedTemplate()
    {
        _members.Setup(m => m.ListByAgentAsync(12)).ReturnsAsync(new List<AgentMember> { new() { UserId = 7, User = Owner } });

        await _sut.NotifyAgentStatusChangedAsync(_agent, 7, active: true, DateTime.UtcNow);

        Assert.Equal(EmailTemplate.AgentReactivated, Assert.Single(Drain()).Template);
    }

    [Fact]
    public async Task AgentStatus_ShouldNotThrow_WhenRepositoryFails()
    {
        _members.Setup(m => m.ListByAgentAsync(12)).ThrowsAsync(new InvalidOperationException("banco fora"));

        await _sut.NotifyAgentStatusChangedAsync(_agent, 7, active: false, DateTime.UtcNow);

        Assert.Empty(Drain());
    }

    [Fact]
    public async Task MemberRemoved_ShouldGoToRemovedMember()
    {
        await _sut.NotifyMemberRemovedAsync(_agent, 8, 7);

        var message = Assert.Single(Drain());
        Assert.Equal(EmailTemplate.MemberRemoved, message.Template);
        Assert.Equal("bia@x.com", message.ToEmail);
        Assert.Equal("Ana", message.Fields["actorName"]);
    }

    [Fact]
    public async Task MemberLeft_ShouldGoToOwner()
    {
        await _sut.NotifyMemberLeftAsync(_agent, 8);

        var message = Assert.Single(Drain());
        Assert.Equal(EmailTemplate.MemberLeft, message.Template);
        Assert.Equal("ana@x.com", message.ToEmail);
        Assert.Equal("Bia", message.Fields["memberName"]);
        Assert.Equal("https://homolog.avabot.net/admin/members", message.Fields["membersUrl"]);
    }

    [Fact]
    public void PasswordReset_ShouldPutTokenInLinkFragment()
    {
        _sut.EnqueuePasswordReset(Owner, "avabot_pwd_abc", 60);

        var message = Assert.Single(Drain());
        Assert.Equal("https://homolog.avabot.net/redefinir-senha#avabot_pwd_abc", message.Fields["resetUrl"]);
        Assert.Equal("60", message.Fields["validityMinutes"]);
        Assert.Equal(7, message.UserId);
    }

    [Fact]
    public void Enqueue_ShouldSkipInactiveAccounts()
    {
        _sut.EnqueueWelcome(Inactive);
        _sut.EnqueueInviteAccepted(Inactive, Member, "Suporte");

        Assert.Empty(Drain());
    }

    [Fact]
    public async Task AgentInvite_ShouldReturnDisabled_WhenSendingIsOff()
    {
        var outcome = await _sut.SendAgentInviteAsync("nova@x.com", "Suporte", "Ana", "avabot_inv_abc", DateTime.UtcNow.AddDays(7));

        Assert.Equal(EmailSendOutcome.Disabled, outcome);
        Assert.Empty(Drain());
    }

    // ---------- Feature 031: troca de plano e compra de tokens ----------

    // 2026-12-08 13:00 UTC = 10:00 em Brasilia.
    private static readonly DateTime PurchasedAt = new(2026, 12, 8, 13, 0, 0, DateTimeKind.Utc);
    private static readonly PlansSettings Catalog = PlansSettings.CreateDefault();

    private static PlanDefinition Plan(string key) => Catalog.Find(key)!;

    private static AgentPurchase PlanPurchase(PurchaseType type, string from, string to, BillingCycle cycle, decimal? amount) => new()
    {
        AgentId = 12,
        Type = type,
        FromPlanKey = from,
        FromPlanName = Plan(from).Name,
        ToPlanKey = to,
        ToPlanName = Plan(to).Name,
        BillingCycle = cycle,
        Amount = amount,
        CreatedAt = PurchasedAt
    };

    [Fact]
    public void PlanChanged_ShouldSendOneEmailToTheOwner_WithTheUpgradeFields()
    {
        var purchase = PlanPurchase(PurchaseType.Upgrade, PlanKeys.Basic, PlanKeys.Business, BillingCycle.Monthly, 990m);

        _sut.EnqueuePlanChanged(Owner, _agent, purchase, Plan(PlanKeys.Basic), Plan(PlanKeys.Business),
            new[] { PlanFeature.Telegram, PlanFeature.Whatsapp, PlanFeature.Mcp }, Array.Empty<PlanFeature>(), "Ana");

        var message = Assert.Single(Drain());
        Assert.Equal(EmailTemplate.PlanChanged, message.Template);
        Assert.Equal("ana@x.com", message.ToEmail);
        Assert.Equal(7, message.UserId);
        Assert.Equal("Ana", message.Fields["userName"]);
        Assert.Equal("Suporte", message.Fields["agentName"]);
        Assert.Equal("Upgrade de plano", message.Fields["changeLabel"]);
        Assert.Equal("Basic", message.Fields["fromPlan"]);
        Assert.Equal("Business", message.Fields["toPlan"]);
        Assert.Equal("mensal", message.Fields["cycleLabel"]);
        Assert.Equal("R$ 990,00 por mês", message.Fields["amountLabel"]);
        Assert.Equal("Recursos liberados: Telegram, WhatsApp e MCP.", message.Fields["featuresSummary"]);
        Assert.Equal("Ana", message.Fields["actorName"]);
        Assert.Equal("08/12/2026 às 10:00", message.Fields["changedAt"]);
        Assert.Equal("https://homolog.avabot.net/admin/plan", message.Fields["planUrl"]);
        Assert.Equal("https://homolog.avabot.net/admin/purchases", message.Fields["purchasesUrl"]);
        Assert.All(EmailTemplate.PlanChanged.RequiredFields(), f => Assert.True(message.Fields.ContainsKey(f), f));
    }

    [Fact]
    public void PlanChanged_ShouldDescribeTheAnnualCycle_AndTheAnnualTotal()
    {
        var purchase = PlanPurchase(PurchaseType.CycleChange, PlanKeys.Business, PlanKeys.Business, BillingCycle.Annual, 9504m);

        _sut.EnqueuePlanChanged(Owner, _agent, purchase, Plan(PlanKeys.Business), Plan(PlanKeys.Business),
            Array.Empty<PlanFeature>(), Array.Empty<PlanFeature>(), "Ana");

        var message = Assert.Single(Drain());
        Assert.Equal("Troca de ciclo", message.Fields["changeLabel"]);
        Assert.Equal("anual (20% de desconto)", message.Fields["cycleLabel"]);
        Assert.Equal("R$ 9.504,00 por ano", message.Fields["amountLabel"]);
        Assert.Equal("Os recursos do plano não mudam.", message.Fields["featuresSummary"]);
    }

    [Fact]
    public void PlanChanged_ShouldDescribeTheLostFeatures_OnADowngradeToFree()
    {
        var purchase = PlanPurchase(PurchaseType.Downgrade, PlanKeys.Pro, PlanKeys.Free, BillingCycle.Monthly, 0m);

        _sut.EnqueuePlanChanged(Owner, _agent, purchase, Plan(PlanKeys.Pro), Plan(PlanKeys.Free),
            Array.Empty<PlanFeature>(), new[] { PlanFeature.CustomBranding, PlanFeature.Telegram }, "Ana");

        var message = Assert.Single(Drain());
        Assert.Equal("Downgrade de plano", message.Fields["changeLabel"]);
        Assert.Equal("Gratuito", message.Fields["toPlan"]);
        Assert.Equal("Gratuito", message.Fields["amountLabel"]);
        Assert.Equal("Recursos desligados: Nome e imagem personalizados e Telegram. "
            + "As configurações continuam guardadas e voltam se você mudar de plano de novo.", message.Fields["featuresSummary"]);
    }

    [Fact]
    public void PlanChanged_ShouldFallBackToTheOwnerName_WhenTheActorIsBlank()
    {
        var purchase = PlanPurchase(PurchaseType.Upgrade, PlanKeys.Basic, PlanKeys.Pro, BillingCycle.Monthly, 490m);

        _sut.EnqueuePlanChanged(Owner, _agent, purchase, Plan(PlanKeys.Basic), Plan(PlanKeys.Pro),
            Array.Empty<PlanFeature>(), Array.Empty<PlanFeature>(), " ");

        Assert.Equal("Ana", Assert.Single(Drain()).Fields["actorName"]);
    }

    [Fact]
    public void PlanAndTokens_ShouldSkipAnInactiveOwner()
    {
        var purchase = PlanPurchase(PurchaseType.Upgrade, PlanKeys.Basic, PlanKeys.Pro, BillingCycle.Monthly, 490m);

        _sut.EnqueuePlanChanged(Inactive, _agent, purchase, Plan(PlanKeys.Basic), Plan(PlanKeys.Pro),
            Array.Empty<PlanFeature>(), Array.Empty<PlanFeature>(), "Caio");
        _sut.EnqueueTokensPurchased(Inactive, _agent, 1_000_000, 1_000_000, "Caio", PurchasedAt);

        Assert.Empty(Drain());
    }

    [Fact]
    public void PlanChanged_ShouldNotThrow_WhenThePlanIsMissing()
    {
        var purchase = new AgentPurchase { AgentId = 12, Type = PurchaseType.Upgrade, CreatedAt = PurchasedAt };

        var ex = Record.Exception(() => _sut.EnqueuePlanChanged(Owner, _agent, purchase, null!, null!,
            Array.Empty<PlanFeature>(), Array.Empty<PlanFeature>(), "Ana"));

        Assert.Null(ex);
        Assert.Empty(Drain());
    }

    [Fact]
    public void TokensPurchased_ShouldSendOneEmailToTheOwner_WithTheTokensAndTheBalance()
    {
        _sut.EnqueueTokensPurchased(Owner, _agent, 5_000_000, 6_000_000, "Ana", PurchasedAt);

        var message = Assert.Single(Drain());
        Assert.Equal(EmailTemplate.TokensPurchased, message.Template);
        Assert.Equal("ana@x.com", message.ToEmail);
        Assert.Equal(7, message.UserId);
        Assert.Equal("Ana", message.Fields["userName"]);
        Assert.Equal("Suporte", message.Fields["agentName"]);
        Assert.Equal("5.000.000 tokens", message.Fields["tokensLabel"]);
        Assert.Equal("6.000.000 tokens", message.Fields["balanceLabel"]); // feature 033: saldo valido, sem "avulsos"
        Assert.Equal("Ana", message.Fields["actorName"]);
        Assert.Equal("08/12/2026 às 10:00", message.Fields["purchasedAt"]);
        Assert.Equal("https://homolog.avabot.net/admin/plan", message.Fields["planUrl"]);
        Assert.Equal("https://homolog.avabot.net/admin/purchases", message.Fields["purchasesUrl"]);
        Assert.All(EmailTemplate.TokensPurchased.RequiredFields(), f => Assert.True(message.Fields.ContainsKey(f), f));
    }

    [Fact]
    public void TokensPurchased_ShouldNeverShowANegativeBalance()
    {
        _sut.EnqueueTokensPurchased(Owner, _agent, 1_000_000, -5, "Ana", PurchasedAt);

        Assert.Equal("0 tokens", Assert.Single(Drain()).Fields["balanceLabel"]);
    }

    // ---------- Rotulos ----------

    [Theory]
    [InlineData(PurchaseType.Upgrade, "Upgrade de plano")]
    [InlineData(PurchaseType.Downgrade, "Downgrade de plano")]
    [InlineData(PurchaseType.CycleChange, "Troca de ciclo")]
    public void ChangeLabel_ShouldNameTheChange(PurchaseType type, string expected)
    {
        Assert.Equal(expected, EmailNotificationService.ChangeLabel(type));
    }

    [Fact]
    public void CycleLabel_ShouldShowTheDiscountOfThePlan()
    {
        Assert.Equal("mensal", EmailNotificationService.CycleLabel(Plan(PlanKeys.Basic), BillingCycle.Monthly));
        Assert.Equal("anual (20% de desconto)", EmailNotificationService.CycleLabel(Plan(PlanKeys.Basic), BillingCycle.Annual));
        Assert.Equal("anual (12,5% de desconto)",
            EmailNotificationService.CycleLabel(new PlanDefinition { AnnualDiscountPercent = 12.5m }, BillingCycle.Annual));
        Assert.Equal("anual", EmailNotificationService.CycleLabel(Plan(PlanKeys.Free), BillingCycle.Annual));
    }

    [Theory]
    [InlineData("990", BillingCycle.Monthly, "R$ 990,00 por mês")]
    [InlineData("9504", BillingCycle.Annual, "R$ 9.504,00 por ano")]
    [InlineData("1152", BillingCycle.Annual, "R$ 1.152,00 por ano")]
    [InlineData("0", BillingCycle.Monthly, "Gratuito")]
    [InlineData("0", BillingCycle.Annual, "Gratuito")]
    [InlineData(null, BillingCycle.Monthly, "—")]
    public void AmountLabel_ShouldFormatInPtBr(string? amount, BillingCycle cycle, string expected)
    {
        decimal? value = amount == null ? null : decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(expected, EmailNotificationService.AmountLabel(value, cycle));
    }

    [Fact]
    public void FeaturesSummary_ShouldCombineGainedAndLost()
    {
        Assert.Equal("Recursos liberados: Power BI.",
            EmailNotificationService.FeaturesSummary(new[] { PlanFeature.PowerBI }, Array.Empty<PlanFeature>()));
        Assert.Equal("Recursos liberados: WhatsApp e MCP. Recursos desligados: Telegram. "
            + "As configurações continuam guardadas e voltam se você mudar de plano de novo.",
            EmailNotificationService.FeaturesSummary(new[] { PlanFeature.Whatsapp, PlanFeature.Mcp }, new[] { PlanFeature.Telegram }));
        Assert.Equal("Os recursos do plano não mudam.",
            EmailNotificationService.FeaturesSummary(Array.Empty<PlanFeature>(), Array.Empty<PlanFeature>()));
    }

    [Fact]
    public void FeaturesSummary_ShouldUseThePtBrNames()
    {
        var all = new[] { PlanFeature.CustomBranding, PlanFeature.Telegram, PlanFeature.Whatsapp, PlanFeature.PowerBI, PlanFeature.Mcp };

        Assert.Equal("Recursos liberados: Nome e imagem personalizados, Telegram, WhatsApp, Power BI e MCP.",
            EmailNotificationService.FeaturesSummary(all, Array.Empty<PlanFeature>()));
    }
}
