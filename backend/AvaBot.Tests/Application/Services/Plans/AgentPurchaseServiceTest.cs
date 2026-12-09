using Xunit;
using Moq;
using AvaBot.Application.Services.Plans;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Settings;
using AvaBot.Infra.Interfaces.Repository;

namespace AvaBot.Tests.Application.Services.Plans;

/// <summary>Feature 031: classificacao, valor, gravacao e listagem das compras dos agentes.</summary>
public class AgentPurchaseServiceTest
{
    private const long AgentId = 12;
    private const long OtherAgentId = 13;
    private const long ForeignAgentId = 99;
    private const long UserId = 7;
    private const long StrangerId = 55;

    private static readonly DateTime Now = new(2026, 12, 8, 13, 0, 0, DateTimeKind.Utc);

    private readonly Mock<IAgentPurchaseRepository<AgentPurchase>> _purchasesMock = new();
    private readonly Mock<IAgentRepository<Agent>> _agentsMock = new();
    private readonly PlansSettings _catalog = PlansSettings.CreateDefault();
    private readonly AgentPurchaseService _sut;

    public AgentPurchaseServiceTest()
    {
        _sut = new AgentPurchaseService(_purchasesMock.Object, _agentsMock.Object);
        _purchasesMock.Setup(r => r.AddAsync(It.IsAny<AgentPurchase>())).ReturnsAsync((AgentPurchase p) => p);
    }

    private PlanDefinition Plan(string key) => _catalog.Find(key)!;

    private static Agent NewAgent(long id = AgentId, string name = "Ava") => new() { AgentId = id, Name = name, OwnerUserId = UserId };

    private static AgentPurchase Purchase(long id, Agent agent, PurchaseType type) => new()
    {
        AgentPurchaseId = id,
        AgentId = agent.AgentId,
        Agent = agent,
        Type = type,
        CreatedAt = Now.AddMinutes(-id)
    };

    // ---------- Classify ----------

    [Theory]
    [InlineData(PlanKeys.Basic, PlanKeys.Business, PurchaseType.Upgrade)]
    [InlineData(PlanKeys.Free, PlanKeys.Max, PurchaseType.Upgrade)]
    [InlineData(PlanKeys.Max, PlanKeys.Basic, PurchaseType.Downgrade)]
    [InlineData(PlanKeys.Business, PlanKeys.Free, PurchaseType.Downgrade)]
    [InlineData(PlanKeys.Pro, PlanKeys.Pro, PurchaseType.CycleChange)]
    public void Classify_ShouldUseThePlanOrder(string from, string to, PurchaseType expected)
    {
        var type = AgentPurchaseService.Classify(Plan(from), Plan(to), BillingCycle.Monthly, BillingCycle.Annual);

        Assert.Equal(expected, type);
    }

    [Fact]
    public void Classify_ShouldBeCycleChange_WhenOnlyTheCycleChanges()
    {
        var type = AgentPurchaseService.Classify(Plan(PlanKeys.Business), Plan(PlanKeys.Business), BillingCycle.Monthly, BillingCycle.Annual);

        Assert.Equal(PurchaseType.CycleChange, type);
    }

    [Fact]
    public void Classify_ShouldStillUseTheOrder_WhenTheOriginPlanWasRetired()
    {
        // O plano Pro saiu do catalogo publico, mas continua com a sua ordem.
        Plan(PlanKeys.Pro).Active = false;

        Assert.Equal(PurchaseType.Upgrade, AgentPurchaseService.Classify(Plan(PlanKeys.Pro), Plan(PlanKeys.Business), BillingCycle.Monthly, BillingCycle.Monthly));
        Assert.Equal(PurchaseType.Downgrade, AgentPurchaseService.Classify(Plan(PlanKeys.Pro), Plan(PlanKeys.Basic), BillingCycle.Monthly, BillingCycle.Monthly));
    }

    // ---------- Amount ----------

    [Theory]
    [InlineData(PlanKeys.Basic, BillingCycle.Monthly, 120)]
    [InlineData(PlanKeys.Business, BillingCycle.Monthly, 399)] // feature 033: novos precos
    [InlineData(PlanKeys.Basic, BillingCycle.Annual, 1152)]
    [InlineData(PlanKeys.Business, BillingCycle.Annual, 3830.4)]
    [InlineData(PlanKeys.Max, BillingCycle.Annual, 24000)]
    public void Amount_ShouldUseTheMonthlyPriceOrTheAnnualTotal(string key, BillingCycle cycle, double expected)
    {
        Assert.Equal((decimal)expected, AgentPurchaseService.Amount(Plan(key), cycle));
    }

    [Theory]
    [InlineData(BillingCycle.Monthly)]
    [InlineData(BillingCycle.Annual)]
    public void Amount_ShouldBeZero_ForTheFreePlan(BillingCycle cycle)
    {
        Assert.Equal(0m, AgentPurchaseService.Amount(Plan(PlanKeys.Free), cycle));
    }

    // ---------- Gravacao ----------

    [Fact]
    public async Task RecordPlanChangeAsync_ShouldStoreTheTypeNamesCycleAndAmount()
    {
        AgentPurchase? saved = null;
        _purchasesMock.Setup(r => r.AddAsync(It.IsAny<AgentPurchase>())).Callback<AgentPurchase>(p => saved = p)
            .ReturnsAsync((AgentPurchase p) => p);

        var result = await _sut.RecordPlanChangeAsync(NewAgent(), Plan(PlanKeys.Basic), Plan(PlanKeys.Business),
            BillingCycle.Monthly, BillingCycle.Annual, UserId, Now);

        Assert.Same(saved, result);
        Assert.NotNull(saved);
        Assert.Equal(AgentId, saved!.AgentId);
        Assert.Equal(PurchaseType.Upgrade, saved.Type);
        Assert.Equal("basic", saved.FromPlanKey);
        Assert.Equal("Basic", saved.FromPlanName);
        Assert.Equal("business", saved.ToPlanKey);
        Assert.Equal("Business", saved.ToPlanName);
        Assert.Equal(BillingCycle.Annual, saved.BillingCycle);
        Assert.Null(saved.Tokens);
        Assert.Equal(3830.4m, saved.Amount); // Business 399 x 12 com 20% (feature 033)
        Assert.Equal("BRL", saved.Currency);
        Assert.Equal(PurchasePaymentStatus.NotCharged, saved.PaymentStatus);
        Assert.Equal(UserId, saved.UserId);
        Assert.Equal(Now, saved.CreatedAt);
    }

    [Fact]
    public async Task RecordPlanChangeAsync_ShouldStoreZero_WhenGoingDownToFree()
    {
        var saved = await _sut.RecordPlanChangeAsync(NewAgent(), Plan(PlanKeys.Max), Plan(PlanKeys.Free),
            BillingCycle.Monthly, BillingCycle.Monthly, UserId, Now);

        Assert.Equal(PurchaseType.Downgrade, saved.Type);
        Assert.Equal("Gratuito", saved.ToPlanName);
        Assert.Equal(0m, saved.Amount);
    }

    [Fact]
    public async Task RecordTokenPackAsync_ShouldStoreTheTokens_WithoutAmountNorPlans()
    {
        AgentPurchase? saved = null;
        _purchasesMock.Setup(r => r.AddAsync(It.IsAny<AgentPurchase>())).Callback<AgentPurchase>(p => saved = p)
            .ReturnsAsync((AgentPurchase p) => p);

        await _sut.RecordTokenPackAsync(NewAgent(), 5_000_000, UserId, Now);

        Assert.NotNull(saved);
        Assert.Equal(AgentId, saved!.AgentId);
        Assert.Equal(PurchaseType.TokenPack, saved.Type);
        Assert.Equal(5_000_000, saved.Tokens);
        Assert.Null(saved.Amount);
        Assert.Null(saved.FromPlanKey);
        Assert.Null(saved.ToPlanKey);
        Assert.Null(saved.BillingCycle);
        Assert.Equal("BRL", saved.Currency);
        Assert.Equal(PurchasePaymentStatus.NotCharged, saved.PaymentStatus);
        Assert.Equal(UserId, saved.UserId);
        Assert.Equal(Now, saved.CreatedAt);
    }

    [Fact]
    public async Task RecordPlanChangeAsync_ShouldPropagateTheRepositoryError()
    {
        _purchasesMock.Setup(r => r.AddAsync(It.IsAny<AgentPurchase>())).ThrowsAsync(new InvalidOperationException("banco fora"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => _sut.RecordPlanChangeAsync(NewAgent(), Plan(PlanKeys.Basic),
            Plan(PlanKeys.Pro), BillingCycle.Monthly, BillingCycle.Monthly, UserId, Now));
    }

    // ---------- ListByAgentAsync ----------

    [Fact]
    public async Task ListByAgentAsync_ShouldMapTheItems_ForAMember()
    {
        var agent = NewAgent();
        _agentsMock.Setup(r => r.GetByIdAsync(AgentId, UserId)).ReturnsAsync(agent);
        var upgrade = Purchase(2, agent, PurchaseType.Upgrade);
        upgrade.FromPlanKey = "basic";
        upgrade.FromPlanName = "Basic";
        upgrade.ToPlanKey = "business";
        upgrade.ToPlanName = "Business";
        upgrade.BillingCycle = BillingCycle.Monthly;
        upgrade.Amount = 990m;
        upgrade.UserId = UserId;
        upgrade.User = new User { UserId = UserId, Name = "Rodrigo" };
        var pack = Purchase(1, agent, PurchaseType.TokenPack);
        pack.Tokens = 5_000_000;
        _purchasesMock.Setup(r => r.ListByAgentAsync(AgentId, 1, 20))
            .ReturnsAsync((new List<AgentPurchase> { upgrade, pack }, 2));

        var list = await _sut.ListByAgentAsync(AgentId, UserId, 1, 20);

        Assert.Equal(1, list.Page);
        Assert.Equal(20, list.PageSize);
        Assert.Equal(2, list.Total);
        Assert.Equal(2, list.Items.Count);

        var first = list.Items[0];
        Assert.Equal(2, first.AgentPurchaseId);
        Assert.Equal(AgentId, first.AgentId);
        Assert.Equal("Ava", first.AgentName);
        Assert.Equal("upgrade", first.Type);
        Assert.Equal("Basic", first.FromPlan);
        Assert.Equal("Business", first.ToPlan);
        Assert.Equal("monthly", first.BillingCycle);
        Assert.Null(first.Tokens);
        Assert.Equal(990m, first.Amount);
        Assert.Equal("BRL", first.Currency);
        Assert.Equal("not_charged", first.PaymentStatus);
        Assert.Equal("Rodrigo", first.CreatedBy);

        var second = list.Items[1];
        Assert.Equal("token_pack", second.Type);
        Assert.Equal(5_000_000, second.Tokens);
        Assert.Null(second.Amount);
        Assert.Null(second.BillingCycle);
        Assert.Null(second.FromPlan);
        Assert.Null(second.CreatedBy);
    }

    [Fact]
    public async Task ListByAgentAsync_ShouldThrowNotFound_WhenTheCallerIsNotAMember()
    {
        _agentsMock.Setup(r => r.GetByIdAsync(AgentId, StrangerId)).ReturnsAsync((Agent?)null);

        var ex = await Assert.ThrowsAsync<KeyNotFoundException>(() => _sut.ListByAgentAsync(AgentId, StrangerId, 1, 20));

        Assert.Equal("Agente nao encontrado", ex.Message);
        _purchasesMock.Verify(r => r.ListByAgentAsync(It.IsAny<long>(), It.IsAny<int>(), It.IsAny<int>()), Times.Never);
    }

    [Theory]
    [InlineData(0, 0, 1, 20)]
    [InlineData(-3, -1, 1, 20)]
    [InlineData(2, 51, 2, 50)]
    [InlineData(3, 1000, 3, 50)]
    [InlineData(1, 1, 1, 1)]
    [InlineData(4, 50, 4, 50)]
    public async Task ListByAgentAsync_ShouldSanitizeThePaging(int page, int pageSize, int expectedPage, int expectedSize)
    {
        _agentsMock.Setup(r => r.GetByIdAsync(AgentId, UserId)).ReturnsAsync(NewAgent());
        _purchasesMock.Setup(r => r.ListByAgentAsync(AgentId, It.IsAny<int>(), It.IsAny<int>()))
            .ReturnsAsync((new List<AgentPurchase>(), 0));

        var list = await _sut.ListByAgentAsync(AgentId, UserId, page, pageSize);

        Assert.Equal(expectedPage, list.Page);
        Assert.Equal(expectedSize, list.PageSize);
        _purchasesMock.Verify(r => r.ListByAgentAsync(AgentId, expectedPage, expectedSize), Times.Once);
    }

    // ---------- ListForUserAsync ----------

    private void ArrangeMemberAgents() =>
        _agentsMock.Setup(r => r.GetAllByMemberAsync(UserId)).ReturnsAsync(new List<Agent>
        {
            NewAgent(AgentId, "Ava"),
            NewAgent(OtherAgentId, "Vendas")
        });

    [Fact]
    public async Task ListForUserAsync_ShouldListOnlyTheAgentsTheUserIsAMemberOf()
    {
        ArrangeMemberAgents();
        IReadOnlyCollection<long>? ids = null;
        var vendas = NewAgent(OtherAgentId, "Vendas");
        _purchasesMock.Setup(r => r.ListByAgentsAsync(It.IsAny<IReadOnlyCollection<long>>(), 1, 20))
            .Callback<IReadOnlyCollection<long>, int, int>((i, _, _) => ids = i)
            .ReturnsAsync((new List<AgentPurchase> { Purchase(5, vendas, PurchaseType.Downgrade) }, 1));

        var list = await _sut.ListForUserAsync(UserId, null, 1, 20);

        Assert.NotNull(ids);
        Assert.Equal(new long[] { AgentId, OtherAgentId }, ids!.OrderBy(i => i));
        Assert.Equal(1, list.Total);
        Assert.Equal("Vendas", Assert.Single(list.Items).AgentName);
        Assert.Equal("downgrade", list.Items[0].Type);
    }

    [Fact]
    public async Task ListForUserAsync_ShouldFilterByAgent_WhenTheUserIsAMember()
    {
        ArrangeMemberAgents();
        _purchasesMock.Setup(r => r.ListByAgentsAsync(It.IsAny<IReadOnlyCollection<long>>(), 1, 20))
            .ReturnsAsync((new List<AgentPurchase>(), 0));

        await _sut.ListForUserAsync(UserId, OtherAgentId, 1, 20);

        _purchasesMock.Verify(r => r.ListByAgentsAsync(
            It.Is<IReadOnlyCollection<long>>(i => i.Count == 1 && i.Contains(OtherAgentId)), 1, 20), Times.Once);
    }

    [Fact]
    public async Task ListForUserAsync_ShouldReturnAnEmptyList_WhenTheFilterIsAnotherUsersAgent()
    {
        ArrangeMemberAgents();

        var list = await _sut.ListForUserAsync(UserId, ForeignAgentId, 2, 10);

        Assert.Empty(list.Items);
        Assert.Equal(0, list.Total);
        Assert.Equal(2, list.Page);
        Assert.Equal(10, list.PageSize);
        _purchasesMock.Verify(r => r.ListByAgentsAsync(It.IsAny<IReadOnlyCollection<long>>(), It.IsAny<int>(), It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public async Task ListForUserAsync_ShouldReturnAnEmptyList_WhenTheUserHasNoAgents()
    {
        _agentsMock.Setup(r => r.GetAllByMemberAsync(StrangerId)).ReturnsAsync(new List<Agent>());

        var list = await _sut.ListForUserAsync(StrangerId, null, 1, 20);

        Assert.Empty(list.Items);
        Assert.Equal(0, list.Total);
        _purchasesMock.Verify(r => r.ListByAgentsAsync(It.IsAny<IReadOnlyCollection<long>>(), It.IsAny<int>(), It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public async Task ListForUserAsync_ShouldSanitizeThePaging()
    {
        ArrangeMemberAgents();
        _purchasesMock.Setup(r => r.ListByAgentsAsync(It.IsAny<IReadOnlyCollection<long>>(), It.IsAny<int>(), It.IsAny<int>()))
            .ReturnsAsync((new List<AgentPurchase>(), 0));

        var list = await _sut.ListForUserAsync(UserId, null, 0, 500);

        Assert.Equal(1, list.Page);
        Assert.Equal(50, list.PageSize);
        _purchasesMock.Verify(r => r.ListByAgentsAsync(It.IsAny<IReadOnlyCollection<long>>(), 1, 50), Times.Once);
    }
}
