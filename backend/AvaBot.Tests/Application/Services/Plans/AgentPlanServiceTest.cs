using Xunit;
using Moq;
using AvaBot.Application.Services;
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
    private readonly PlansSettings _catalog = PlansSettings.CreateDefault();
    private readonly AgentPlanService _sut;

    public AgentPlanServiceTest()
    {
        var policy = new AgentPlanPolicy(Options.Create(_catalog), NullLogger<AgentPlanPolicy>.Instance);
        _sut = new AgentPlanService(_agentsMock.Object, _changesMock.Object, _balancesMock.Object, _imagesMock.Object, policy,
            NullLogger<AgentPlanService>.Instance, () => Now);

        _agentsMock.Setup(r => r.UpdateAsync(It.IsAny<Agent>())).ReturnsAsync((Agent a) => a);
        _changesMock.Setup(r => r.AddAsync(It.IsAny<AgentPlanChange>())).ReturnsAsync((AgentPlanChange c) => c);
        _changesMock.Setup(r => r.ListByAgentAsync(AgentId, It.IsAny<int>())).ReturnsAsync(new List<AgentPlanChange>());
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

        var ex = await Assert.ThrowsAsync<PlanChangeConfirmationRequiredException>(() =>
            _sut.ChangeAsync(AgentId, OwnerId, Change(PlanKeys.Basic)));

        Assert.Equal(new[] { PlanFeature.Telegram, PlanFeature.Whatsapp, PlanFeature.PowerBI, PlanFeature.Mcp }, ex.LostFeatures);
        Assert.Equal("Confirme a troca: o Telegram, o WhatsApp, o Power BI e o MCP serão desligados.", ex.Message);
        Assert.Equal(new[] { "telegram", "whatsapp", "powerBI", "mcp" }, ex.ToInfo().LostFeatures);
        Assert.Equal(PlanKeys.Max, agent.PlanKey);
        _agentsMock.Verify(r => r.UpdateAsync(It.IsAny<Agent>()), Times.Never);
        _changesMock.Verify(r => r.AddAsync(It.IsAny<AgentPlanChange>()), Times.Never);
        _balancesMock.Verify(r => r.SetQuotaAsync(It.IsAny<long>(), It.IsAny<DateOnly>(), It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task ChangeAsync_ShouldChangeThePlanDatesQuotaAndHistory_WhenConfirmed()
    {
        var agent = ArrangeAgent();
        AgentPlanChange? change = null;
        _changesMock.Setup(r => r.AddAsync(It.IsAny<AgentPlanChange>())).Callback<AgentPlanChange>(c => change = c)
            .ReturnsAsync((AgentPlanChange c) => c);

        var info = await _sut.ChangeAsync(AgentId, OwnerId, Change(PlanKeys.Basic, "annual", confirm: true));

        Assert.Equal(PlanKeys.Basic, agent.PlanKey);
        Assert.Equal(BillingCycle.Annual, agent.BillingCycle);
        Assert.Equal(Now, agent.PlanStartedAt);
        Assert.Equal(Now.AddYears(1), agent.PlanRenewsAt);
        Assert.Equal("basic", info.PlanKey);
        Assert.Equal("annual", info.BillingCycle);
        Assert.NotNull(change);
        Assert.Equal(PlanKeys.Max, change!.FromPlanKey);
        Assert.Equal(PlanKeys.Basic, change.ToPlanKey);
        Assert.Equal(PlanChangeReason.Changed, change.Reason);
        Assert.Equal(OwnerId, change.ChangedByUserId);
        Assert.Equal(Now, change.CreatedAt);
        _balancesMock.Verify(r => r.SetQuotaAsync(AgentId, December, 0), Times.Once);
    }

    [Fact]
    public async Task ChangeAsync_ShouldNotRequireConfirmation_WhenUpgrading()
    {
        var agent = ArrangeAgent(PlanKeys.Basic);

        await _sut.ChangeAsync(AgentId, OwnerId, Change(PlanKeys.Max));

        Assert.Equal(PlanKeys.Max, agent.PlanKey);
        Assert.Equal(Now.AddMonths(1), agent.PlanRenewsAt);
        _balancesMock.Verify(r => r.SetQuotaAsync(AgentId, December, 10_000_000), Times.Once);
    }

    [Fact]
    public async Task ChangeAsync_ShouldChangeOnlyTheCycle_WithoutTouchingTheQuota()
    {
        var agent = ArrangeAgent();
        AgentPlanChange? change = null;
        _changesMock.Setup(r => r.AddAsync(It.IsAny<AgentPlanChange>())).Callback<AgentPlanChange>(c => change = c)
            .ReturnsAsync((AgentPlanChange c) => c);

        await _sut.ChangeAsync(AgentId, OwnerId, Change(PlanKeys.Max, "annual"));

        Assert.Equal(PlanKeys.Max, agent.PlanKey);
        Assert.Equal(BillingCycle.Annual, agent.BillingCycle);
        Assert.Equal(Now.AddYears(1), agent.PlanRenewsAt);
        Assert.Equal(PlanKeys.Max, change!.FromPlanKey);
        Assert.Equal(PlanKeys.Max, change.ToPlanKey);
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

        await _sut.ChangeAsync(AgentId, OwnerId, Change(PlanKeys.Max));

        Assert.Equal(PlanKeys.Max, agent.PlanKey);
        Assert.Equal("123:TOKEN", agent.TelegramBotToken);
        Assert.Equal("WPP", agent.WhatsappToken);
        Assert.True(agent.PowerBIEnabled);
        Assert.Equal("Loja Azul", agent.Name);
        _imagesMock.Verify(r => r.DeleteAsync(It.IsAny<long>()), Times.Never);
        _balancesMock.Verify(r => r.SetQuotaAsync(AgentId, December, 0), Times.Once);
        _balancesMock.Verify(r => r.SetQuotaAsync(AgentId, December, 10_000_000), Times.Once);
    }
}
