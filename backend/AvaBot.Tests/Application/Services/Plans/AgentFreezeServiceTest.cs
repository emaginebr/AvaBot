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
        var canceled = _ctx.SeedSubscription(status: AgentSubscriptionStatus.Canceled, asaasId: "sub_old");
        canceled.EndsAt = _ctx.Agent.PlanRenewsAt;
        _ctx.SeedSubscription(status: AgentSubscriptionStatus.Overdue, asaasId: "sub_new");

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
}
