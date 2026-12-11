using Moq;
using AvaBot.Application.Services.Plans;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.Infra.Interfaces.Repository;
using AvaBot.Tests.Application.Services.Payments;

namespace AvaBot.Tests.Application.Services.Plans;

/// <summary>
/// Feature 033 (T015/T038, research R4): congelamento consultado pelos canais. Carrega a assinatura que decide (a
/// ativa ou em atraso; sem ela, a cancelada que ainda espera o fim do periodo) e monta as mensagens dos canais.
/// </summary>
public class AgentFreezeServiceTest
{
    private readonly PaymentTestContext _ctx = new();
    private AgentFreezeService Sut => _ctx.Freeze;

    private static readonly DateTime Now = PaymentTestContext.Now;

    public AgentFreezeServiceTest()
    {
        _ctx.Agent.PlanKey = PlanKeys.Business;
        // Venceu em 04/12: cobertura ate 05/12 00:00 de Brasilia.
        _ctx.Agent.PlanRenewsAt = new DateTime(2026, 12, 5, 3, 0, 0, DateTimeKind.Utc);
    }

    [Fact]
    public async Task Get_ShouldNotBeFrozen_OnTheFreePlan_WithoutReadingTheSubscriptions()
    {
        _ctx.Agent.PlanKey = PlanKeys.Free;
        var subscriptions = new Mock<IAgentSubscriptionRepository<AgentSubscription>>(MockBehavior.Strict);
        var sut = new AgentFreezeService(subscriptions.Object, _ctx.Policy, _ctx.Time);

        var state = await sut.GetAsync(_ctx.Agent);

        Assert.False(state.Frozen);
        Assert.Null(state.ExpiresOn);
        subscriptions.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Get_ShouldNotBeFrozen_WhilePaid_WithoutReadingTheSubscriptions()
    {
        _ctx.Agent.PlanRenewsAt = Now.AddDays(3);
        var subscriptions = new Mock<IAgentSubscriptionRepository<AgentSubscription>>(MockBehavior.Strict);
        var sut = new AgentFreezeService(subscriptions.Object, _ctx.Policy, _ctx.Time);

        Assert.Same(AgentFreezeState.NotFrozen, await sut.GetAsync(_ctx.Agent));
        subscriptions.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(AgentSubscriptionStatus.Active)]
    [InlineData(AgentSubscriptionStatus.Overdue)]
    public async Task Get_ShouldBeFrozen_WithTheDueDate_WhenTheSubscriptionIsCurrent(AgentSubscriptionStatus status)
    {
        _ctx.SeedSubscription(status: status);

        var state = await Sut.GetAsync(_ctx.Agent);

        Assert.True(state.Frozen);
        Assert.Equal(new DateOnly(2026, 12, 4), state.ExpiresOn);
        Assert.Equal("04/12/2026", state.ExpiresOnText);
    }

    [Fact]
    public async Task Get_ShouldBeFrozen_OnAPaidPlanWithoutSubscription()
    {
        var state = await Sut.GetAsync(_ctx.Agent);

        Assert.True(state.Frozen);
    }

    [Fact]
    public async Task Get_ShouldNotBeFrozen_WhenTheSubscriptionWasCanceled_AndWaitsForTheEnd()
    {
        var canceled = _ctx.SeedSubscription(status: AgentSubscriptionStatus.Canceled);
        canceled.EndsAt = _ctx.Agent.PlanRenewsAt;

        Assert.False((await Sut.GetAsync(_ctx.Agent)).Frozen);
    }

    [Fact]
    public async Task Get_ShouldPreferTheCurrentSubscription_OverAnOldCanceledOne()
    {
        var canceled = _ctx.SeedSubscription(status: AgentSubscriptionStatus.Canceled, gatewayId: "sub_old");
        canceled.EndsAt = _ctx.Agent.PlanRenewsAt;
        _ctx.SeedSubscription(status: AgentSubscriptionStatus.Overdue, gatewayId: "sub_new");

        Assert.True((await Sut.GetAsync(_ctx.Agent)).Frozen);
    }

    [Fact]
    public async Task Get_ShouldUnfreeze_AsSoonAsThePeriodIsExtended()
    {
        _ctx.SeedSubscription();
        Assert.True((await Sut.GetAsync(_ctx.Agent)).Frozen);

        _ctx.Agent.PlanRenewsAt = new DateTime(2027, 1, 8, 3, 0, 0, DateTimeKind.Utc);

        Assert.False((await Sut.GetAsync(_ctx.Agent)).Frozen);
    }

    [Fact]
    public void Messages_ShouldCarryTheDueDate_ForThePanelAndTheMcp()
    {
        var state = new AgentFreezeState(true, new DateOnly(2027, 1, 8));

        Assert.Equal("O plano deste agente venceu em 08/01/2027. Pague para reativar.", AgentFreezeService.PanelMessage(state));
        Assert.Equal("O plano do agente venceu em 08/01/2027. O dono precisa pagar para reativar.", AgentFreezeService.McpMessage(state));
        Assert.Equal("Agente temporariamente indisponivel", AgentFreezeService.UnavailableMessage);
        Assert.Equal("plan_expired", AgentFreezeService.FrozenErrorCode);
        Assert.Equal(string.Empty, AgentFreezeState.NotFrozen.ExpiresOnText);
    }

    // ---------- Feature 035 (T026, research R5): renovacao paga aguardando o vencimento ----------

    private AgentPurchase SeedAwaitingRenewal(AgentSubscription subscription, string toPlan = PlanKeys.Pro, decimal amount = 490m) =>
        _ctx.Purchases.Seed(new AgentPurchase
        {
            AgentId = PaymentTestContext.AgentId, Type = PurchaseType.Renewal, FromPlanKey = PlanKeys.Business, ToPlanKey = toPlan,
            BillingCycle = BillingCycle.Monthly, Amount = amount, PaymentStatus = PurchasePaymentStatus.Paid,
            PaymentMethod = PaymentMethod.CreditCard, GatewayPaymentId = "pay_ren", AgentSubscriptionId = subscription.AgentSubscriptionId,
            UserId = PaymentTestContext.OwnerId, CreatedAt = Now.AddDays(-6), PaidAt = Now.AddDays(-5),
            ApplyAt = _ctx.Agent.PlanRenewsAt, Agent = _ctx.Agent
        });

    [Fact]
    public async Task Get_ShouldApplyTheAwaitingRenewal_InsteadOfFreezing()
    {
        var subscription = _ctx.SeedSubscription();
        subscription.ScheduledPlanKey = PlanKeys.Pro;
        subscription.ScheduledBillingCycle = BillingCycle.Monthly;
        var renewal = SeedAwaitingRenewal(subscription);

        var state = await Sut.GetAsync(_ctx.Agent);

        Assert.False(state.Frozen);
        Assert.Equal(Now, renewal.AppliedAt);
        Assert.Equal(PlanKeys.Pro, _ctx.Agent.PlanKey);
        // Periodo colado no vencido: S = 04/12, V = 03/01, cobertura ate 04/01 00:00 de Brasilia.
        Assert.Equal(new DateTime(2026, 12, 4, 3, 0, 0, DateTimeKind.Utc), _ctx.Agent.PlanStartedAt);
        Assert.Equal(new DateTime(2027, 1, 4, 3, 0, 0, DateTimeKind.Utc), _ctx.Agent.PlanRenewsAt);
        var lot = Assert.Single(_ctx.TokenLotRepo.Items, l => l.AgentPurchaseId == renewal.AgentPurchaseId);
        Assert.Equal(new DateTime(2026, 12, 5, 3, 0, 0, DateTimeKind.Utc), lot.StartsAt);
        Assert.Equal(PlanKeys.Pro, subscription.PlanKey);
        Assert.Null(subscription.ScheduledPlanKey);
    }

    [Fact]
    public async Task Get_ShouldFreeze_WhenTheAwaitingRenewalIsNotDueYet()
    {
        var subscription = _ctx.SeedSubscription();
        var renewal = SeedAwaitingRenewal(subscription);
        renewal.ApplyAt = Now.AddDays(3);

        Assert.True((await Sut.GetAsync(_ctx.Agent)).Frozen);

        Assert.Null(renewal.AppliedAt);
        Assert.Equal(PlanKeys.Business, _ctx.Agent.PlanKey);
    }

    [Fact]
    public async Task Get_ShouldStillFreeze_WhenTheAwaitingRenewalBelongsToACanceledSubscription()
    {
        // A assinatura da renovacao foi substituida; a atual esta em atraso. A renovacao e fechada sem aplicar.
        var replaced = _ctx.SeedSubscription(status: AgentSubscriptionStatus.Replaced, gatewayId: "sub_old");
        _ctx.SeedSubscription(status: AgentSubscriptionStatus.Overdue, gatewayId: "sub_new");
        var renewal = SeedAwaitingRenewal(replaced);

        Assert.True((await Sut.GetAsync(_ctx.Agent)).Frozen);

        Assert.Equal(Now, renewal.AppliedAt);
        Assert.Equal(PlanKeys.Business, _ctx.Agent.PlanKey);
    }

    [Fact]
    public async Task Get_WithoutTheApplier_ShouldFreeze_AndLeaveTheRenewalToTheReconciliation()
    {
        var subscription = _ctx.SeedSubscription();
        var renewal = SeedAwaitingRenewal(subscription);
        var sut = new AgentFreezeService(_ctx.Subscriptions, _ctx.Policy, _ctx.Time);

        Assert.True((await sut.GetAsync(_ctx.Agent)).Frozen);

        Assert.True(renewal.IsAwaitingApply);
    }

    [Fact]
    public async Task Get_ShouldNotTouchTheAwaitingRenewal_WhilePaid()
    {
        _ctx.Agent.PlanRenewsAt = Now.AddDays(3);
        var subscription = _ctx.SeedSubscription();
        var renewal = SeedAwaitingRenewal(subscription);

        Assert.False((await Sut.GetAsync(_ctx.Agent)).Frozen);

        Assert.True(renewal.IsAwaitingApply);
        Assert.Equal(PlanKeys.Business, _ctx.Agent.PlanKey);
    }
}
