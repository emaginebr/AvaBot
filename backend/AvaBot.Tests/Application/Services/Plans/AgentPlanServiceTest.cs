using Xunit;
using Moq;
using AvaBot.Application.Services;
using AvaBot.Application.Services.Email;
using AvaBot.Application.Services.Payments;
using AvaBot.Application.Services.Plans;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Settings;
using AvaBot.Infra.Interfaces.Repository;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AvaBot.Tests.Application.Services.Plans;

public class AgentPlanServiceTest
{
    private const long AgentId = 12;
    private const long OwnerId = 7;
    private const long MemberId = 55;

    // 2026-12-07 15:00 UTC = 12:00 em Brasilia: periodo de dezembro.
    private static readonly DateTime Now = new(2026, 12, 7, 15, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly December = new(2026, 12, 1);

    private readonly Mock<IAgentRepository<Agent>> _agentsMock = new();
    private readonly Mock<IAgentPlanChangeRepository<AgentPlanChange>> _changesMock = new();
    private readonly Mock<IAgentTokenBalanceRepository<AgentTokenBalance>> _balancesMock = new();
    private readonly Mock<IAgentImageRepository<AgentImage>> _imagesMock = new();
    private readonly Mock<IAgentPurchaseRepository<AgentPurchase>> _purchasesMock = new();
    private readonly Mock<IUserRepository<User>> _usersMock = new();
    private readonly Mock<IEmailNotificationService> _emailsMock = new();
    private readonly Mock<IPlanSubscriptions> _subscriptionsMock = new();
    private readonly PlansSettings _catalog = PlansSettings.CreateDefault();
    private readonly AgentPlanService _sut;

    public AgentPlanServiceTest()
    {
        _sut = CreateSut(null);
        _purchasesMock.Setup(r => r.AddAsync(It.IsAny<AgentPurchase>())).ReturnsAsync((AgentPurchase p) => p);

        _agentsMock.Setup(r => r.UpdateAsync(It.IsAny<Agent>())).ReturnsAsync((Agent a) => a);
        _changesMock.Setup(r => r.AddAsync(It.IsAny<AgentPlanChange>())).ReturnsAsync((AgentPlanChange c) => c);
        _changesMock.Setup(r => r.ListByAgentAsync(AgentId, It.IsAny<int>())).ReturnsAsync(new List<AgentPlanChange>());
    }

    private AgentPlanService CreateSut(IUnitOfWork? unitOfWork)
    {
        var policy = new AgentPlanPolicy(Options.Create(_catalog), NullLogger<AgentPlanPolicy>.Instance);
        var purchases = new AgentPurchaseService(_purchasesMock.Object, _agentsMock.Object);
        return new AgentPlanService(_agentsMock.Object, _changesMock.Object, _balancesMock.Object, _imagesMock.Object, policy,
            purchases, _usersMock.Object, _emailsMock.Object, NullLogger<AgentPlanService>.Instance, () => Now, unitOfWork,
            _subscriptionsMock.Object);
    }

    /// <summary>Feature 032: assinatura ativa do agente no plano e ciclo informados.</summary>
    private AgentSubscription ArrangeSubscription(string planKey = PlanKeys.Max, BillingCycle cycle = BillingCycle.Monthly)
    {
        var subscription = new AgentSubscription
        {
            AgentSubscriptionId = 90,
            AgentId = AgentId,
            AsaasSubscriptionId = "sub_1",
            PlanKey = planKey,
            BillingCycle = cycle,
            Value = 2500m,
            PaymentMethod = PaymentMethod.CreditCard,
            Status = AgentSubscriptionStatus.Active
        };
        _subscriptionsMock.Setup(s => s.GetCurrentAsync(AgentId)).ReturnsAsync(subscription);
        _subscriptionsMock.Setup(s => s.ScheduleChangeAsync(It.IsAny<Agent>(), subscription, It.IsAny<PlanDefinition>(), It.IsAny<BillingCycle>()))
            .Callback<Agent, AgentSubscription, PlanDefinition, BillingCycle>((_, sub, target, cycle) =>
            {
                var clear = target.Key == sub.PlanKey && cycle == sub.BillingCycle;
                sub.ScheduledPlanKey = clear ? null : target.Key;
                sub.ScheduledBillingCycle = clear ? null : cycle;
            })
            .Returns(Task.CompletedTask);
        return subscription;
    }

    /// <summary>Agente Max com Telegram, WhatsApp, Power BI e nome proprio em uso.</summary>
    private Agent ArrangeAgent(string planKey = PlanKeys.Max, bool inUse = true, string name = "Loja Azul", long? ownerId = OwnerId)
    {
        var agent = new Agent
        {
            AgentId = AgentId,
            OwnerUserId = ownerId,
            Name = name,
            Slug = "loja-azul",
            Status = 1,
            PlanKey = planKey,
            BillingCycle = BillingCycle.Monthly,
            PlanStartedAt = Now.AddMonths(-2),
            PlanRenewsAt = Now.AddMonths(-1),
            TelegramBotName = inUse ? "bot" : null,
            TelegramBotToken = inUse ? "123:TOKEN" : null,
            TelegramWebhookSecret = inUse ? "SECRET" : null,
            WhatsappToken = inUse ? "WPP" : null,
            PowerBIEnabled = inUse
        };
        _agentsMock.Setup(r => r.GetByIdAsync(AgentId, OwnerId)).ReturnsAsync(agent);
        _agentsMock.Setup(r => r.GetByIdAsync(AgentId, MemberId)).ReturnsAsync(agent);
        return agent;
    }

    private void ArrangeUsed(long used) =>
        _balancesMock.Setup(r => r.GetAsync(AgentId, December)).ReturnsAsync(new AgentTokenBalance
        {
            AgentId = AgentId,
            PeriodStart = December,
            QuotaTokens = 10_000_000,
            UsedTokens = used
        });

    private static AgentPlanChangeInfo Change(string planKey, string cycle = "monthly", bool confirm = false) =>
        new() { PlanKey = planKey, BillingCycle = cycle, Confirm = confirm };

    // ---------- Catalogo ----------

    [Fact]
    public void GetCatalog_ShouldListOnlyActivePlans_InOrder_AndTheSortedPacks()
    {
        _catalog.Find(PlanKeys.Pro)!.Active = false;
        _catalog.Items.Reverse();
        _catalog.TokenPacks = new List<long> { 10_000_000, 1_000_000, 5_000_000, 1_000_000 };

        var catalog = _sut.GetCatalog();

        Assert.Equal(new[] { "free", "basic", "business", "business_bi", "max" }, catalog.Plans.Select(p => p.Key));
        Assert.Equal(new long[] { 1_000_000, 5_000_000, 10_000_000 }, catalog.TokenPacks);
        var basic = catalog.Plans.Single(p => p.Key == PlanKeys.Basic);
        Assert.Equal(120m, basic.MonthlyPrice);
        Assert.Equal(96m, basic.AnnualMonthlyPrice);
        Assert.Equal(1152m, basic.AnnualTotalPrice);
    }

    // ---------- GetAsync ----------

    [Fact]
    public async Task GetAsync_ShouldReturnThePlan_WithCanChangeOnlyForTheOwner()
    {
        ArrangeAgent(PlanKeys.Business);
        _changesMock.Setup(r => r.ListByAgentAsync(AgentId, AgentPlanService.HistoryLimit)).ReturnsAsync(new List<AgentPlanChange>
        {
            new() { FromPlanKey = "basic", ToPlanKey = "business", BillingCycle = BillingCycle.Annual, Reason = PlanChangeReason.Changed,
                ChangedBy = new User { Name = "Rodrigo" }, CreatedAt = Now },
            new() { FromPlanKey = null, ToPlanKey = "basic", Reason = PlanChangeReason.Migration, CreatedAt = Now.AddDays(-1) }
        });

        var owner = await _sut.GetAsync(AgentId, OwnerId);
        var member = await _sut.GetAsync(AgentId, MemberId);

        Assert.True(owner.CanChange);
        Assert.False(member.CanChange);
        Assert.Equal("business", owner.PlanKey);
        Assert.Equal("Business", owner.PlanName);
        Assert.Equal("monthly", owner.BillingCycle);
        Assert.True(owner.PlanActive);
        Assert.Equal(2, owner.History.Count);
        Assert.Equal("Rodrigo", owner.History[0].ChangedBy);
        Assert.Equal("changed", owner.History[0].Reason);
        Assert.Equal("annual", owner.History[0].BillingCycle);
        Assert.Null(owner.History[1].ChangedBy);
        Assert.Equal("migration", owner.History[1].Reason);
    }

    [Fact]
    public async Task GetAsync_ShouldReportPlanInactive_WhenTheCurrentPlanWasRetired()
    {
        ArrangeAgent(PlanKeys.Pro);
        _catalog.Find(PlanKeys.Pro)!.Active = false;

        var info = await _sut.GetAsync(AgentId, OwnerId);

        Assert.False(info.PlanActive);
        Assert.Equal("Pro", info.PlanName);
        // O catalogo publico nao traz o plano retirado: preco e tokens vem aqui.
        Assert.NotNull(info.Plan);
        Assert.Equal(490m, info.Plan!.MonthlyPrice);
        Assert.Equal(1_000_000, info.Plan.MonthlyTokens);
        Assert.True(info.Plan.Telegram);
    }

    [Fact]
    public async Task GetAsync_ShouldThrowNotFound_WhenTheCallerIsNotAMember()
    {
        _agentsMock.Setup(r => r.GetByIdAsync(AgentId, 99)).ReturnsAsync((Agent?)null);

        await Assert.ThrowsAsync<KeyNotFoundException>(() => _sut.GetAsync(AgentId, 99));
    }

    // ---------- Recursos perdidos (preview) ----------

    [Fact]
    public async Task PreviewAsync_ShouldListTelegramWhatsappPowerBIAndMcp_WhenGoingFromMaxToBasic()
    {
        ArrangeAgent();

        var preview = await _sut.PreviewAsync(AgentId, OwnerId, PlanKeys.Basic, "monthly");

        Assert.Equal(new[] { "telegram", "whatsapp", "powerBI", "mcp" }, preview.LostFeatures);
        Assert.True(preview.IsDowngrade);
        Assert.Equal(0, preview.NewMonthlyTokens);
    }

    [Fact]
    public async Task PreviewAsync_ShouldAlsoListCustomBranding_WhenGoingFromMaxToFree()
    {
        ArrangeAgent();

        var preview = await _sut.PreviewAsync(AgentId, OwnerId, PlanKeys.Free, null);

        Assert.Equal(new[] { "customBranding", "telegram", "whatsapp", "powerBI", "mcp" }, preview.LostFeatures);
    }

    [Fact]
    public async Task PreviewAsync_ShouldListCustomBranding_WhenOnlyTheImageIsCustom()
    {
        ArrangeAgent(PlanKeys.Basic, inUse: false, name: "Ava");
        _imagesMock.Setup(r => r.GetHashAsync(AgentId)).ReturnsAsync("abc123");

        var preview = await _sut.PreviewAsync(AgentId, OwnerId, PlanKeys.Free, "monthly");

        Assert.Equal(new[] { "customBranding" }, preview.LostFeatures);
    }

    [Fact]
    public async Task PreviewAsync_ShouldListCustomBranding_WhenOnlyAPresetImageIsChosen()
    {
        // Feature 030: a imagem pronta conta como uso de customBranding, sem imagem propria.
        var agent = ArrangeAgent(PlanKeys.Basic, inUse: false, name: "Ava");
        agent.ImagePreset = "bia";
        _imagesMock.Setup(r => r.GetHashAsync(AgentId)).ReturnsAsync((string?)null);

        var preview = await _sut.PreviewAsync(AgentId, OwnerId, PlanKeys.Free, "monthly");

        Assert.Equal(new[] { "customBranding" }, preview.LostFeatures);
    }

    [Fact]
    public async Task LostFeaturesAsync_ShouldCountThePresetImage_AsCustomBrandingInUse()
    {
        var agent = new Agent { AgentId = AgentId, Name = PlanKeys.DefaultAgentName, PlanKey = PlanKeys.Basic, ImagePreset = "ava" };

        var lost = await _sut.LostFeaturesAsync(agent, _catalog.Find(PlanKeys.Basic)!, _catalog.Find(PlanKeys.Free)!);

        Assert.Equal(new[] { PlanFeature.CustomBranding }, lost);
    }

    [Fact]
    public async Task ChangeAsync_ShouldKeepTheStoredPreset_WhenGoingDownToFree()
    {
        var agent = ArrangeAgent(PlanKeys.Basic, inUse: false, name: "Ava");
        agent.ImagePreset = "bia";

        var ex = await Assert.ThrowsAsync<PlanChangeConfirmationRequiredException>(() =>
            _sut.ChangeAsync(AgentId, OwnerId, Change(PlanKeys.Free)));
        Assert.Equal(new[] { PlanFeature.CustomBranding }, ex.LostFeatures);

        await _sut.ChangeAsync(AgentId, OwnerId, Change(PlanKeys.Free, confirm: true));

        Assert.Equal(PlanKeys.Free, agent.PlanKey);
        Assert.Equal("bia", agent.ImagePreset);
        _agentsMock.Verify(r => r.UpdateAsync(It.Is<Agent>(a => a.ImagePreset == "bia")), Times.Once);
        _imagesMock.Verify(r => r.DeleteAsync(It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task PreviewAsync_ShouldListNothing_WhenTheBasicAgentIsNamedAvaWithoutImage()
    {
        ArrangeAgent(PlanKeys.Basic, inUse: false, name: "Ava");

        var preview = await _sut.PreviewAsync(AgentId, OwnerId, PlanKeys.Free, "monthly");

        Assert.Empty(preview.LostFeatures);
    }

    [Fact]
    public async Task PreviewAsync_ShouldListOnlyMcp_WhenNoOtherFeatureIsInUse()
    {
        ArrangeAgent(inUse: false);

        var preview = await _sut.PreviewAsync(AgentId, OwnerId, PlanKeys.Basic, "monthly");

        Assert.Equal(new[] { "mcp" }, preview.LostFeatures);
    }

    [Fact]
    public async Task PreviewAsync_ShouldListNothing_WhenUpgrading()
    {
        ArrangeAgent(PlanKeys.Basic);

        var preview = await _sut.PreviewAsync(AgentId, OwnerId, PlanKeys.Max, "annual");

        Assert.Empty(preview.LostFeatures);
        Assert.False(preview.IsDowngrade);
        Assert.Equal(10_000_000, preview.NewMonthlyTokens);
    }

    [Theory]
    [InlineData(PlanKeys.Business, 1_000_000, 2_000_000)]
    [InlineData(PlanKeys.Pro, 1_000_000, 0)]
    [InlineData(PlanKeys.Pro, 4_000_000, 0)]
    [InlineData(PlanKeys.Basic, 10, 0)]
    public async Task PreviewAsync_ShouldComputeTheMonthlyRemaining_NeverNegative(string target, long used, long expected)
    {
        ArrangeAgent(inUse: false);
        ArrangeUsed(used);

        var preview = await _sut.PreviewAsync(AgentId, OwnerId, target, "monthly");

        Assert.Equal(expected, preview.MonthlyRemainingAfter);
    }

    [Fact]
    public async Task PreviewAsync_ShouldUseTheFullQuota_WhenThereIsNoMonthRow()
    {
        ArrangeAgent(PlanKeys.Basic, inUse: false);

        var preview = await _sut.PreviewAsync(AgentId, OwnerId, PlanKeys.Pro, "monthly");

        Assert.Equal(1_000_000, preview.MonthlyRemainingAfter);
    }

    [Fact]
    public async Task PreviewAsync_ShouldRefuse_WhenTheCallerIsNotTheOwner()
    {
        ArrangeAgent();

        var ex = await Assert.ThrowsAsync<AgentOwnerRequiredException>(() => _sut.PreviewAsync(AgentId, MemberId, PlanKeys.Basic, "monthly"));

        Assert.Equal("Só o dono do agente pode fazer isso.", ex.Message);
    }

    [Theory]
    [InlineData("platinum")]
    [InlineData(null)]
    public async Task PreviewAsync_ShouldRefuse_WhenThePlanIsUnknown(string? planKey)
    {
        ArrangeAgent();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => _sut.PreviewAsync(AgentId, OwnerId, planKey, "monthly"));

        Assert.Equal("Escolha um plano.", ex.Message);
    }

    [Fact]
    public async Task PreviewAsync_ShouldRefuse_WhenTheCycleIsInvalid()
    {
        ArrangeAgent();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => _sut.PreviewAsync(AgentId, OwnerId, PlanKeys.Basic, "weekly"));

        Assert.Equal("Escolha mensal ou anual.", ex.Message);
    }

    // ---------- Troca ----------

    [Fact]
    public async Task ChangeAsync_ShouldRequireConfirmationWithoutSaving_WhenFeaturesInUseWouldBeLost()
    {
        var agent = ArrangeAgent();
        ArrangeSubscription();

        var ex = await Assert.ThrowsAsync<PlanChangeConfirmationRequiredException>(() =>
            _sut.ChangeAsync(AgentId, OwnerId, Change(PlanKeys.Basic)));

        Assert.Equal(new[] { PlanFeature.Telegram, PlanFeature.Whatsapp, PlanFeature.PowerBI, PlanFeature.Mcp }, ex.LostFeatures);
        Assert.Equal("Confirme a troca: o Telegram, o WhatsApp, o Power BI e o MCP serão desligados.", ex.Message);
        Assert.Equal(new[] { "telegram", "whatsapp", "powerBI", "mcp" }, ex.ToInfo().LostFeatures);
        Assert.Equal(PlanKeys.Max, agent.PlanKey);
        _agentsMock.Verify(r => r.UpdateAsync(It.IsAny<Agent>()), Times.Never);
        _changesMock.Verify(r => r.AddAsync(It.IsAny<AgentPlanChange>()), Times.Never);
        _balancesMock.Verify(r => r.SetQuotaAsync(It.IsAny<long>(), It.IsAny<DateOnly>(), It.IsAny<long>()), Times.Never);
        _subscriptionsMock.Verify(r => r.ScheduleChangeAsync(It.IsAny<Agent>(), It.IsAny<AgentSubscription>(), It.IsAny<PlanDefinition>(), It.IsAny<BillingCycle>()), Times.Never);
    }

    [Fact]
    public async Task ChangeAsync_ShouldChangeThePlanDatesQuotaAndHistory_WhenConfirmed()
    {
        var agent = ArrangeAgent();
        AgentPlanChange? change = null;
        _changesMock.Setup(r => r.AddAsync(It.IsAny<AgentPlanChange>())).Callback<AgentPlanChange>(c => change = c)
            .ReturnsAsync((AgentPlanChange c) => c);

        // Feature 032: sem assinatura, so o Gratuito troca na hora.
        var info = await _sut.ChangeAsync(AgentId, OwnerId, Change(PlanKeys.Free, "annual", confirm: true));

        Assert.Equal(PlanKeys.Free, agent.PlanKey);
        Assert.Equal(BillingCycle.Annual, agent.BillingCycle);
        Assert.Equal(Now, agent.PlanStartedAt);
        Assert.Equal(Now.AddYears(1), agent.PlanRenewsAt);
        Assert.Equal("free", info.PlanKey);
        Assert.Equal("annual", info.BillingCycle);
        Assert.NotNull(change);
        Assert.Equal(PlanKeys.Max, change!.FromPlanKey);
        Assert.Equal(PlanKeys.Free, change.ToPlanKey);
        Assert.Equal(PlanChangeReason.Changed, change.Reason);
        Assert.Equal(OwnerId, change.ChangedByUserId);
        Assert.Equal(Now, change.CreatedAt);
        _balancesMock.Verify(r => r.SetQuotaAsync(AgentId, December, 0), Times.Once);
    }

    [Fact]
    public async Task ChangeAsync_ShouldRequirePaymentWithoutSaving_WhenUpgrading_EvenWithASubscription()
    {
        var agent = ArrangeAgent(PlanKeys.Basic);
        ArrangeSubscription(PlanKeys.Basic);

        var ex = await Assert.ThrowsAsync<PaymentRequiredException>(() => _sut.ChangeAsync(AgentId, OwnerId, Change(PlanKeys.Max)));

        Assert.True(ex.Info.RequiresPayment);
        Assert.Equal(PlanKeys.Max, ex.Info.PlanKey);
        Assert.Equal("monthly", ex.Info.BillingCycle);
        Assert.Equal(PlanKeys.Basic, agent.PlanKey);
        _agentsMock.Verify(r => r.UpdateAsync(It.IsAny<Agent>()), Times.Never);
        _purchasesMock.Verify(r => r.AddAsync(It.IsAny<AgentPurchase>()), Times.Never);
        _emailsMock.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ChangeAsync_ShouldRequirePayment_WhenGoingFromMonthlyToAnnual_EvenWithASubscription()
    {
        var agent = ArrangeAgent(PlanKeys.Business, inUse: false);
        ArrangeSubscription(PlanKeys.Business);

        var ex = await Assert.ThrowsAsync<PaymentRequiredException>(() => _sut.ChangeAsync(AgentId, OwnerId, Change(PlanKeys.Business, "annual")));

        Assert.Equal("annual", ex.Info.BillingCycle);
        Assert.Equal(BillingCycle.Monthly, agent.BillingCycle);
        _subscriptionsMock.Verify(r => r.ScheduleChangeAsync(It.IsAny<Agent>(), It.IsAny<AgentSubscription>(), It.IsAny<PlanDefinition>(), It.IsAny<BillingCycle>()), Times.Never);
    }

    [Fact]
    public async Task ChangeAsync_ShouldRequirePayment_WhenThePaidPlanHasNoSubscription()
    {
        var agent = ArrangeAgent();

        var ex = await Assert.ThrowsAsync<PaymentRequiredException>(() => _sut.ChangeAsync(AgentId, OwnerId, Change(PlanKeys.Basic, confirm: true)));

        Assert.Equal(PlanKeys.Basic, ex.Info.PlanKey);
        Assert.Equal(PlanKeys.Max, agent.PlanKey);
        _agentsMock.Verify(r => r.UpdateAsync(It.IsAny<Agent>()), Times.Never);
    }

    [Fact]
    public async Task ChangeAsync_ShouldScheduleAPaidDowngrade_WithoutChangingThePlanNow()
    {
        var agent = ArrangeAgent();
        var subscription = ArrangeSubscription();

        var info = await _sut.ChangeAsync(AgentId, OwnerId, Change(PlanKeys.Basic, confirm: true));

        _subscriptionsMock.Verify(r => r.ScheduleChangeAsync(agent, subscription, It.Is<PlanDefinition>(p => p.Key == PlanKeys.Basic), BillingCycle.Monthly), Times.Once);
        Assert.Equal(PlanKeys.Max, agent.PlanKey);
        Assert.Equal("max", info.PlanKey);
        Assert.NotNull(info.Scheduled);
        Assert.Equal("basic", info.Scheduled!.PlanKey);
        Assert.Equal("Basic", info.Scheduled.PlanName);
        Assert.Equal("monthly", info.Scheduled.BillingCycle);
        Assert.Equal(agent.PlanRenewsAt, info.Scheduled.EffectiveAt);
        _agentsMock.Verify(r => r.UpdateAsync(It.IsAny<Agent>()), Times.Never);
        _purchasesMock.Verify(r => r.AddAsync(It.IsAny<AgentPurchase>()), Times.Never);
        _emailsMock.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ChangeAsync_ShouldScheduleTheChangeFromAnnualToMonthly()
    {
        var agent = ArrangeAgent(PlanKeys.Business, inUse: false);
        agent.BillingCycle = BillingCycle.Annual;
        ArrangeSubscription(PlanKeys.Business, BillingCycle.Annual);

        var info = await _sut.ChangeAsync(AgentId, OwnerId, Change(PlanKeys.Business, "monthly"));

        Assert.Equal(BillingCycle.Annual, agent.BillingCycle);
        Assert.Equal("business", info.Scheduled!.PlanKey);
        Assert.Equal("monthly", info.Scheduled.BillingCycle);
    }

    [Fact]
    public async Task ChangeAsync_ShouldClearTheSchedule_WhenTheCurrentPlanIsChosenAgain()
    {
        var agent = ArrangeAgent();
        var subscription = ArrangeSubscription();
        subscription.ScheduledPlanKey = PlanKeys.Basic;
        subscription.ScheduledBillingCycle = BillingCycle.Monthly;

        var info = await _sut.ChangeAsync(AgentId, OwnerId, Change(PlanKeys.Max));

        _subscriptionsMock.Verify(r => r.ScheduleChangeAsync(agent, subscription, It.Is<PlanDefinition>(p => p.Key == PlanKeys.Max), BillingCycle.Monthly), Times.Once);
        Assert.Null(info.Scheduled);
    }

    [Fact]
    public async Task ChangeAsync_ShouldCancelTheSubscription_WhenGoingToFree()
    {
        var agent = ArrangeAgent();
        var subscription = ArrangeSubscription();

        var info = await _sut.ChangeAsync(AgentId, OwnerId, Change(PlanKeys.Free, confirm: true));

        _subscriptionsMock.Verify(r => r.CancelAsync(agent, subscription, OwnerId), Times.Once);
        // O plano continua ate o fim do periodo (a rotina diaria passa para o Gratuito).
        Assert.Equal(PlanKeys.Max, agent.PlanKey);
        Assert.Equal("max", info.PlanKey);
        _agentsMock.Verify(r => r.UpdateAsync(It.IsAny<Agent>()), Times.Never);
        _purchasesMock.Verify(r => r.AddAsync(It.IsAny<AgentPurchase>()), Times.Never);
    }

    [Fact]
    public async Task GetAsync_ShouldReturnTheScheduledChange()
    {
        var agent = ArrangeAgent();
        var subscription = ArrangeSubscription();
        subscription.ScheduledPlanKey = PlanKeys.Pro;
        subscription.ScheduledBillingCycle = BillingCycle.Annual;

        var info = await _sut.GetAsync(AgentId, MemberId);

        Assert.Equal("pro", info.Scheduled!.PlanKey);
        Assert.Equal("Pro", info.Scheduled.PlanName);
        Assert.Equal("annual", info.Scheduled.BillingCycle);
        Assert.Equal(agent.PlanRenewsAt, info.Scheduled.EffectiveAt);
    }

    [Fact]
    public async Task ApplyPaidChangeAsync_ShouldApplyThePlanOfThePurchase()
    {
        var agent = ArrangeAgent(PlanKeys.Basic);

        var (from, to) = await _sut.ApplyPaidChangeAsync(agent,
            new AgentPurchase { ToPlanKey = PlanKeys.Max, BillingCycle = BillingCycle.Annual }, OwnerId, Now);

        Assert.Equal(PlanKeys.Basic, from.Key);
        Assert.Equal(PlanKeys.Max, to.Key);
        Assert.Equal(PlanKeys.Max, agent.PlanKey);
        Assert.Equal(BillingCycle.Annual, agent.BillingCycle);
        Assert.Equal(Now.AddYears(1), agent.PlanRenewsAt);
        _balancesMock.Verify(r => r.SetQuotaAsync(AgentId, December, 10_000_000), Times.Once);
    }

    [Fact]
    public async Task ChangeAsync_ShouldChangeOnlyTheCycle_WithoutTouchingTheQuota()
    {
        var agent = ArrangeAgent(PlanKeys.Free, inUse: false, name: "Ava");
        AgentPlanChange? change = null;
        _changesMock.Setup(r => r.AddAsync(It.IsAny<AgentPlanChange>())).Callback<AgentPlanChange>(c => change = c)
            .ReturnsAsync((AgentPlanChange c) => c);

        await _sut.ChangeAsync(AgentId, OwnerId, Change(PlanKeys.Free, "annual"));

        Assert.Equal(PlanKeys.Free, agent.PlanKey);
        Assert.Equal(BillingCycle.Annual, agent.BillingCycle);
        Assert.Equal(Now.AddYears(1), agent.PlanRenewsAt);
        Assert.Equal(PlanKeys.Free, change!.FromPlanKey);
        Assert.Equal(PlanKeys.Free, change.ToPlanKey);
        Assert.Equal(BillingCycle.Annual, change.BillingCycle);
        Assert.Equal(PlanChangeReason.Changed, change.Reason);
        _balancesMock.Verify(r => r.SetQuotaAsync(It.IsAny<long>(), It.IsAny<DateOnly>(), It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task ChangeAsync_ShouldDoNothing_WhenThePlanAndTheCycleAreTheSame()
    {
        var agent = ArrangeAgent();
        var started = agent.PlanStartedAt;

        var info = await _sut.ChangeAsync(AgentId, OwnerId, Change(PlanKeys.Max));

        Assert.Equal("max", info.PlanKey);
        Assert.Equal(started, agent.PlanStartedAt);
        _agentsMock.Verify(r => r.UpdateAsync(It.IsAny<Agent>()), Times.Never);
        _changesMock.Verify(r => r.AddAsync(It.IsAny<AgentPlanChange>()), Times.Never);
    }

    [Fact]
    public async Task ChangeAsync_ShouldRefuseWithoutSaving_WhenTheCallerIsNotTheOwner()
    {
        var agent = ArrangeAgent(PlanKeys.Basic);

        var ex = await Assert.ThrowsAsync<AgentOwnerRequiredException>(() =>
            _sut.ChangeAsync(AgentId, MemberId, Change(PlanKeys.Max, confirm: true)));

        Assert.Equal(AgentOwnerRequiredException.OwnerOnlyMessage, ex.Message);
        Assert.Equal(PlanKeys.Basic, agent.PlanKey);
        _agentsMock.Verify(r => r.UpdateAsync(It.IsAny<Agent>()), Times.Never);
    }

    [Fact]
    public async Task ChangeAsync_ShouldRefuse_WhenTheAgentHasNoOwner()
    {
        ArrangeAgent(ownerId: null);

        await Assert.ThrowsAsync<AgentOwnerRequiredException>(() => _sut.ChangeAsync(AgentId, OwnerId, Change(PlanKeys.Basic, confirm: true)));
    }

    [Fact]
    public async Task ChangeAsync_ShouldRefuse_WhenTheTargetPlanWasRetired()
    {
        var agent = ArrangeAgent(PlanKeys.Basic);
        _catalog.Find(PlanKeys.Pro)!.Active = false;

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => _sut.ChangeAsync(AgentId, OwnerId, Change(PlanKeys.Pro)));

        Assert.Equal("Escolha um plano.", ex.Message);
        Assert.Equal(PlanKeys.Basic, agent.PlanKey);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("weekly")]
    public async Task ChangeAsync_ShouldRefuse_WhenTheCycleIsInvalid(string? cycle)
    {
        ArrangeAgent(PlanKeys.Basic);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _sut.ChangeAsync(AgentId, OwnerId, new AgentPlanChangeInfo { PlanKey = PlanKeys.Max, BillingCycle = cycle }));

        Assert.Equal("Escolha mensal ou anual.", ex.Message);
    }

    [Fact]
    public async Task ChangeAsync_ShouldKeepTelegramWhatsappPowerBIAndName_AfterGoingDownAndBackUp()
    {
        var agent = ArrangeAgent();

        await _sut.ChangeAsync(AgentId, OwnerId, Change(PlanKeys.Free, confirm: true));

        Assert.Equal(PlanKeys.Free, agent.PlanKey);
        Assert.Equal("123:TOKEN", agent.TelegramBotToken);
        Assert.Equal("bot", agent.TelegramBotName);
        Assert.Equal("SECRET", agent.TelegramWebhookSecret);
        Assert.Equal("WPP", agent.WhatsappToken);
        Assert.True(agent.PowerBIEnabled);
        Assert.Equal("Loja Azul", agent.Name);
        Assert.Equal("loja-azul", agent.Slug);

        // Feature 032: a volta ao plano pago so acontece com o pagamento confirmado.
        await _sut.ApplyPaidChangeAsync(agent, new AgentPurchase { ToPlanKey = PlanKeys.Max, BillingCycle = BillingCycle.Monthly }, OwnerId, Now);

        Assert.Equal(PlanKeys.Max, agent.PlanKey);
        Assert.Equal("123:TOKEN", agent.TelegramBotToken);
        Assert.Equal("WPP", agent.WhatsappToken);
        Assert.True(agent.PowerBIEnabled);
        Assert.Equal("Loja Azul", agent.Name);
        _imagesMock.Verify(r => r.DeleteAsync(It.IsAny<long>()), Times.Never);
        _balancesMock.Verify(r => r.SetQuotaAsync(AgentId, December, 0), Times.Once);
        _balancesMock.Verify(r => r.SetQuotaAsync(AgentId, December, 10_000_000), Times.Once);
    }

    // ---------- Compra e email (feature 031) ----------

    private static readonly User OwnerUser = new() { UserId = OwnerId, Name = "Rodrigo", Email = "rodrigo@x.com", Status = 1 };

    private void ArrangeOwnerUser() => _usersMock.Setup(r => r.GetByIdAsync(OwnerId)).ReturnsAsync(OwnerUser);

    [Fact]
    public async Task ChangeAsync_ShouldNotRecordNorEmail_WhenUpgradingWithoutPayment()
    {
        ArrangeAgent(PlanKeys.Basic, inUse: false);
        ArrangeOwnerUser();

        await Assert.ThrowsAsync<PaymentRequiredException>(() => _sut.ChangeAsync(AgentId, OwnerId, Change(PlanKeys.Business)));

        _purchasesMock.Verify(r => r.AddAsync(It.IsAny<AgentPurchase>()), Times.Never);
        _emailsMock.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ChangeAsync_ShouldRecordADowngrade_WithTheRemovedFeatures()
    {
        ArrangeAgent();
        ArrangeOwnerUser();
        AgentPurchase? saved = null;
        _purchasesMock.Setup(r => r.AddAsync(It.IsAny<AgentPurchase>())).Callback<AgentPurchase>(p => saved = p)
            .ReturnsAsync((AgentPurchase p) => p);
        IReadOnlyList<PlanFeature>? lost = null;
        _emailsMock.Setup(e => e.EnqueuePlanChanged(It.IsAny<User>(), It.IsAny<Agent>(), It.IsAny<AgentPurchase>(),
                It.IsAny<PlanDefinition>(), It.IsAny<PlanDefinition>(), It.IsAny<IReadOnlyList<PlanFeature>>(),
                It.IsAny<IReadOnlyList<PlanFeature>>(), It.IsAny<string>()))
            .Callback<User, Agent, AgentPurchase, PlanDefinition, PlanDefinition, IReadOnlyList<PlanFeature>, IReadOnlyList<PlanFeature>, string>(
                (_, _, _, _, _, _, l, _) => lost = l);

        await _sut.ChangeAsync(AgentId, OwnerId, Change(PlanKeys.Free, confirm: true));

        Assert.Equal(PurchaseType.Downgrade, saved!.Type);
        Assert.Equal("Max", saved.FromPlanName);
        Assert.Equal("Gratuito", saved.ToPlanName);
        Assert.Equal(0m, saved.Amount);
        Assert.Equal(new[] { PlanFeature.CustomBranding, PlanFeature.Telegram, PlanFeature.Whatsapp, PlanFeature.PowerBI, PlanFeature.Mcp }, lost);
        Assert.Equal("Downgrade de plano", EmailNotificationService.ChangeLabel(saved.Type));
    }

    [Fact]
    public async Task ChangeAsync_ShouldRecordACycleChange_OfTheFreePlan()
    {
        ArrangeAgent(PlanKeys.Free, inUse: false, name: "Ava");
        ArrangeOwnerUser();
        AgentPurchase? saved = null;
        _purchasesMock.Setup(r => r.AddAsync(It.IsAny<AgentPurchase>())).Callback<AgentPurchase>(p => saved = p)
            .ReturnsAsync((AgentPurchase p) => p);

        await _sut.ChangeAsync(AgentId, OwnerId, Change(PlanKeys.Free, "annual"));

        Assert.Equal(PurchaseType.CycleChange, saved!.Type);
        Assert.Equal(BillingCycle.Annual, saved.BillingCycle);
        Assert.Equal(0m, saved.Amount);
        Assert.Equal("Troca de ciclo", EmailNotificationService.ChangeLabel(saved.Type));
        _emailsMock.Verify(e => e.EnqueuePlanChanged(OwnerUser, It.IsAny<Agent>(), saved, It.IsAny<PlanDefinition>(),
            It.IsAny<PlanDefinition>(), It.Is<IReadOnlyList<PlanFeature>>(g => g.Count == 0),
            It.Is<IReadOnlyList<PlanFeature>>(l => l.Count == 0), It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task ChangeAsync_ShouldRecordZero_WhenGoingDownToFree()
    {
        ArrangeAgent(PlanKeys.Basic, inUse: false, name: "Ava");
        ArrangeOwnerUser();
        AgentPurchase? saved = null;
        _purchasesMock.Setup(r => r.AddAsync(It.IsAny<AgentPurchase>())).Callback<AgentPurchase>(p => saved = p)
            .ReturnsAsync((AgentPurchase p) => p);

        await _sut.ChangeAsync(AgentId, OwnerId, Change(PlanKeys.Free));

        Assert.Equal(PurchaseType.Downgrade, saved!.Type);
        Assert.Equal(0m, saved.Amount);
    }

    [Fact]
    public async Task ChangeAsync_ShouldUseTheLoadedOwner_WithoutQueryingTheUsers()
    {
        var agent = ArrangeAgent(PlanKeys.Basic, inUse: false);
        agent.Owner = OwnerUser;

        await _sut.ChangeAsync(AgentId, OwnerId, Change(PlanKeys.Free, confirm: true));

        _usersMock.Verify(r => r.GetByIdAsync(It.IsAny<long>()), Times.Never);
        _emailsMock.Verify(e => e.EnqueuePlanChanged(OwnerUser, agent, It.IsAny<AgentPurchase>(), It.IsAny<PlanDefinition>(),
            It.IsAny<PlanDefinition>(), It.IsAny<IReadOnlyList<PlanFeature>>(), It.IsAny<IReadOnlyList<PlanFeature>>(), "Rodrigo"), Times.Once);
    }

    [Fact]
    public async Task ChangeAsync_ShouldEnqueueTheEmailOnlyAfterSavingEverything()
    {
        ArrangeAgent(PlanKeys.Basic, inUse: false);
        ArrangeOwnerUser();
        var calls = new List<string>();
        _agentsMock.Setup(r => r.UpdateAsync(It.IsAny<Agent>())).Callback(() => calls.Add("agent")).ReturnsAsync((Agent a) => a);
        _changesMock.Setup(r => r.AddAsync(It.IsAny<AgentPlanChange>())).Callback(() => calls.Add("change"))
            .ReturnsAsync((AgentPlanChange c) => c);
        _balancesMock.Setup(r => r.SetQuotaAsync(It.IsAny<long>(), It.IsAny<DateOnly>(), It.IsAny<long>())).Callback(() => calls.Add("quota"));
        _purchasesMock.Setup(r => r.AddAsync(It.IsAny<AgentPurchase>())).Callback(() => calls.Add("purchase"))
            .ReturnsAsync((AgentPurchase p) => p);
        _emailsMock.Setup(e => e.EnqueuePlanChanged(It.IsAny<User>(), It.IsAny<Agent>(), It.IsAny<AgentPurchase>(),
                It.IsAny<PlanDefinition>(), It.IsAny<PlanDefinition>(), It.IsAny<IReadOnlyList<PlanFeature>>(),
                It.IsAny<IReadOnlyList<PlanFeature>>(), It.IsAny<string>()))
            .Callback(() => calls.Add("email"));

        await _sut.ChangeAsync(AgentId, OwnerId, Change(PlanKeys.Free, confirm: true));

        Assert.Equal(new[] { "agent", "change", "quota", "purchase", "email" }, calls);
    }

    [Fact]
    public async Task ChangeAsync_ShouldNotRecordNorEmail_WhenThePlanAndTheCycleAreTheSame()
    {
        ArrangeAgent(PlanKeys.Business, inUse: false);
        ArrangeOwnerUser();

        await _sut.ChangeAsync(AgentId, OwnerId, Change(PlanKeys.Business));

        _purchasesMock.Verify(r => r.AddAsync(It.IsAny<AgentPurchase>()), Times.Never);
        _emailsMock.VerifyNoOtherCalls();
        _agentsMock.Verify(r => r.UpdateAsync(It.IsAny<Agent>()), Times.Never);
    }

    [Fact]
    public async Task ChangeAsync_ShouldNotRecordNorEmail_WhenConfirmationIsRequired()
    {
        ArrangeAgent();
        ArrangeOwnerUser();

        await Assert.ThrowsAsync<PlanChangeConfirmationRequiredException>(() => _sut.ChangeAsync(AgentId, OwnerId, Change(PlanKeys.Free)));

        _purchasesMock.Verify(r => r.AddAsync(It.IsAny<AgentPurchase>()), Times.Never);
        _emailsMock.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ChangeAsync_ShouldNotRecordNorEmail_WhenTheCallerIsNotTheOwner()
    {
        ArrangeAgent(PlanKeys.Basic, inUse: false);

        await Assert.ThrowsAsync<AgentOwnerRequiredException>(() => _sut.ChangeAsync(AgentId, MemberId, Change(PlanKeys.Max)));

        _purchasesMock.Verify(r => r.AddAsync(It.IsAny<AgentPurchase>()), Times.Never);
        _emailsMock.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ChangeAsync_ShouldFailWithoutEmail_WhenThePurchaseCannotBeSaved()
    {
        ArrangeAgent(PlanKeys.Basic, inUse: false);
        ArrangeOwnerUser();
        _purchasesMock.Setup(r => r.AddAsync(It.IsAny<AgentPurchase>())).ThrowsAsync(new InvalidOperationException("banco fora"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => _sut.ChangeAsync(AgentId, OwnerId, Change(PlanKeys.Free, confirm: true)));

        _emailsMock.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ChangeAsync_ShouldStillChange_WhenTheEmailFails()
    {
        var agent = ArrangeAgent(PlanKeys.Basic, inUse: false);
        ArrangeOwnerUser();
        _emailsMock.Setup(e => e.EnqueuePlanChanged(It.IsAny<User>(), It.IsAny<Agent>(), It.IsAny<AgentPurchase>(),
                It.IsAny<PlanDefinition>(), It.IsAny<PlanDefinition>(), It.IsAny<IReadOnlyList<PlanFeature>>(),
                It.IsAny<IReadOnlyList<PlanFeature>>(), It.IsAny<string>()))
            .Throws(new InvalidOperationException("fila cheia"));

        var info = await _sut.ChangeAsync(AgentId, OwnerId, Change(PlanKeys.Free, confirm: true));

        Assert.Equal("free", info.PlanKey);
        Assert.Equal(PlanKeys.Free, agent.PlanKey);
        _purchasesMock.Verify(r => r.AddAsync(It.IsAny<AgentPurchase>()), Times.Once);
    }

    [Fact]
    public async Task ChangeAsync_ShouldStillChange_WhenLoadingTheOwnerFails()
    {
        var agent = ArrangeAgent(PlanKeys.Basic, inUse: false);
        _usersMock.Setup(r => r.GetByIdAsync(OwnerId)).ThrowsAsync(new InvalidOperationException("banco fora"));

        await _sut.ChangeAsync(AgentId, OwnerId, Change(PlanKeys.Free, confirm: true));

        Assert.Equal(PlanKeys.Free, agent.PlanKey);
        _purchasesMock.Verify(r => r.AddAsync(It.IsAny<AgentPurchase>()), Times.Once);
        _emailsMock.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ChangeAsync_ShouldSkipTheEmail_WhenTheOwnerDoesNotExist()
    {
        var agent = ArrangeAgent(PlanKeys.Basic, inUse: false);
        _usersMock.Setup(r => r.GetByIdAsync(OwnerId)).ReturnsAsync((User?)null);

        await _sut.ChangeAsync(AgentId, OwnerId, Change(PlanKeys.Free, confirm: true));

        Assert.Equal(PlanKeys.Free, agent.PlanKey);
        _purchasesMock.Verify(r => r.AddAsync(It.IsAny<AgentPurchase>()), Times.Once);
        _emailsMock.VerifyNoOtherCalls();
    }

    // ---------- Transacao (feature 031, research R6) ----------

    /// <summary>IUnitOfWork que executa o delegate e marca o inicio e o fim da transacao em <paramref name="calls"/>.</summary>
    private static Mock<IUnitOfWork> TransactionMock(List<string> calls)
    {
        var uow = new Mock<IUnitOfWork>();
        uow.Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<Task>>()))
            .Returns(async (Func<Task> work) =>
            {
                calls.Add("begin");
                await work();
                calls.Add("commit");
            });
        return uow;
    }

    private void TrackWrites(List<string> calls)
    {
        _agentsMock.Setup(r => r.UpdateAsync(It.IsAny<Agent>())).Callback(() => calls.Add("agent")).ReturnsAsync((Agent a) => a);
        _changesMock.Setup(r => r.AddAsync(It.IsAny<AgentPlanChange>())).Callback(() => calls.Add("change"))
            .ReturnsAsync((AgentPlanChange c) => c);
        _balancesMock.Setup(r => r.SetQuotaAsync(It.IsAny<long>(), It.IsAny<DateOnly>(), It.IsAny<long>())).Callback(() => calls.Add("quota"));
        _purchasesMock.Setup(r => r.AddAsync(It.IsAny<AgentPurchase>())).Callback(() => calls.Add("purchase"))
            .ReturnsAsync((AgentPurchase p) => p);
        _emailsMock.Setup(e => e.EnqueuePlanChanged(It.IsAny<User>(), It.IsAny<Agent>(), It.IsAny<AgentPurchase>(),
                It.IsAny<PlanDefinition>(), It.IsAny<PlanDefinition>(), It.IsAny<IReadOnlyList<PlanFeature>>(),
                It.IsAny<IReadOnlyList<PlanFeature>>(), It.IsAny<string>()))
            .Callback(() => calls.Add("email"));
    }

    [Fact]
    public async Task ChangeAsync_ShouldSaveEverythingInsideOneTransaction_AndEnqueueTheEmailAfterTheCommit()
    {
        ArrangeAgent(PlanKeys.Basic, inUse: false);
        ArrangeOwnerUser();
        var calls = new List<string>();
        TrackWrites(calls);
        var uow = TransactionMock(calls);
        var sut = CreateSut(uow.Object);

        var info = await sut.ChangeAsync(AgentId, OwnerId, Change(PlanKeys.Free, confirm: true));

        Assert.Equal("free", info.PlanKey);
        Assert.Equal(new[] { "begin", "agent", "change", "quota", "purchase", "commit", "email" }, calls);
        uow.Verify(u => u.ExecuteInTransactionAsync(It.IsAny<Func<Task>>()), Times.Once);
    }

    [Fact]
    public async Task ChangeAsync_ShouldKeepTheCycleChangeInsideTheTransaction_WithoutTouchingTheQuota()
    {
        ArrangeAgent(PlanKeys.Free, inUse: false, name: "Ava");
        ArrangeOwnerUser();
        var calls = new List<string>();
        TrackWrites(calls);
        var uow = TransactionMock(calls);

        await CreateSut(uow.Object).ChangeAsync(AgentId, OwnerId, Change(PlanKeys.Free, "annual"));

        Assert.Equal(new[] { "begin", "agent", "change", "purchase", "commit", "email" }, calls);
        uow.Verify(u => u.ExecuteInTransactionAsync(It.IsAny<Func<Task>>()), Times.Once);
    }

    [Fact]
    public async Task ChangeAsync_ShouldPropagateThePurchaseErrorThroughTheTransaction_WithoutEmail()
    {
        ArrangeAgent(PlanKeys.Basic, inUse: false);
        ArrangeOwnerUser();
        var calls = new List<string>();
        TrackWrites(calls);
        var failure = new InvalidOperationException("banco fora");
        _purchasesMock.Setup(r => r.AddAsync(It.IsAny<AgentPurchase>())).Callback(() => calls.Add("purchase")).ThrowsAsync(failure);
        var uow = TransactionMock(calls);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateSut(uow.Object).ChangeAsync(AgentId, OwnerId, Change(PlanKeys.Free, confirm: true)));

        Assert.Same(failure, ex);
        // Sem "commit": a transacao e desfeita pelo UnitOfWork.
        Assert.Equal(new[] { "begin", "agent", "change", "quota", "purchase" }, calls);
        uow.Verify(u => u.ExecuteInTransactionAsync(It.IsAny<Func<Task>>()), Times.Once);
        _emailsMock.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ChangeAsync_ShouldNotEnqueueTheEmail_WhenTheCommitFails()
    {
        ArrangeAgent(PlanKeys.Basic, inUse: false);
        ArrangeOwnerUser();
        var calls = new List<string>();
        TrackWrites(calls);
        var uow = new Mock<IUnitOfWork>();
        uow.Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<Task>>()))
            .Returns(async (Func<Task> work) =>
            {
                await work();
                throw new InvalidOperationException("commit falhou");
            });

        await Assert.ThrowsAsync<InvalidOperationException>(() => CreateSut(uow.Object).ChangeAsync(AgentId, OwnerId, Change(PlanKeys.Free, confirm: true)));

        Assert.DoesNotContain("email", calls);
        _emailsMock.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ChangeAsync_ShouldNotOpenATransaction_WhenThePlanAndTheCycleAreTheSame()
    {
        ArrangeAgent(PlanKeys.Business, inUse: false);
        var uow = new Mock<IUnitOfWork>();

        await CreateSut(uow.Object).ChangeAsync(AgentId, OwnerId, Change(PlanKeys.Business));

        uow.Verify(u => u.ExecuteInTransactionAsync(It.IsAny<Func<Task>>()), Times.Never);
        _purchasesMock.Verify(r => r.AddAsync(It.IsAny<AgentPurchase>()), Times.Never);
        _emailsMock.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ChangeAsync_ShouldNotOpenATransaction_WhenConfirmationIsRequired()
    {
        ArrangeAgent();
        var uow = new Mock<IUnitOfWork>();

        await Assert.ThrowsAsync<PlanChangeConfirmationRequiredException>(() =>
            CreateSut(uow.Object).ChangeAsync(AgentId, OwnerId, Change(PlanKeys.Free)));

        uow.Verify(u => u.ExecuteInTransactionAsync(It.IsAny<Func<Task>>()), Times.Never);
    }
}
