using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using AvaBot.Application.Services.Email;
using AvaBot.Application.Services.Payments;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Asaas;
using AvaBot.DTO.Settings;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Infra.Interfaces.Repository;
using static AvaBot.Tests.Application.Services.Payments.PaymentTestContext;

namespace AvaBot.Tests.Application.Services.Payments;

/// <summary>
/// Feature 032 (T044, research R7/R9): conciliacao das compras pendentes, atraso de 3 e de 7 dias, fim de assinatura
/// cancelada e agentes antigos sem assinatura. Cada item isolado; nunca lanca.
/// </summary>
public class PaymentReconciliationServiceTest
{
    private readonly PaymentTestContext _ctx = new();

    private PaymentReconciliationService CreateSut()
    {
        var services = new ServiceCollection();
        services.AddSingleton(_ctx.Asaas);
        services.AddSingleton<IAgentPurchaseRepository<AgentPurchase>>(_ctx.Purchases);
        services.AddSingleton<IAgentSubscriptionRepository<AgentSubscription>>(_ctx.Subscriptions);
        services.AddSingleton(_ctx.Apply);
        services.AddSingleton(_ctx.SubscriptionService);
        // Feature 035: renovacoes pagas aguardando o vencimento.
        services.AddSingleton<IScheduledRenewalApplier>(_ctx.SubscriptionService);
        services.AddSingleton(Options.Create(_ctx.Payments));
        var provider = services.BuildServiceProvider();
        return new PaymentReconciliationService(provider.GetRequiredService<IServiceScopeFactory>(), _ctx.Time,
            _ctx.Logger<PaymentReconciliationService>());
    }

    private void RemoteIs(string id, AsaasPaymentInfo? remote) =>
        _ctx.AsaasMock.Setup(a => a.GetPaymentAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync(remote);

    // ---------- Compras pendentes ----------

    [Fact]
    public async Task ReconcilePending_ShouldApplyPaidPurchases_OlderThanFiveMinutes()
    {
        var old = _ctx.SeedTokenPurchase(paymentId: "pay_old", createdAt: Now.AddMinutes(-10));
        var recent = _ctx.SeedTokenPurchase(tokens: 10_000_000, amount: 49.5m, paymentId: "pay_new", createdAt: Now.AddMinutes(-2));
        var noCharge = _ctx.SeedTokenPurchase(paymentId: null, createdAt: Now.AddMinutes(-30));
        RemoteIs("pay_old", Payment("pay_old", AsaasPaymentStatus.RECEIVED));
        RemoteIs("pay_new", Payment("pay_new", AsaasPaymentStatus.RECEIVED, 49.5m));

        var changed = await CreateSut().ReconcilePendingAsync(default);

        Assert.Equal(1, changed);
        Assert.Equal(PurchasePaymentStatus.Paid, old.PaymentStatus);
        Assert.Equal(PurchasePaymentStatus.Pending, recent.PaymentStatus);
        Assert.Equal(PurchasePaymentStatus.Pending, noCharge.PaymentStatus);
        _ctx.AsaasMock.Verify(a => a.GetPaymentAsync("pay_new", It.IsAny<CancellationToken>()), Times.Never);
        Assert.Single(_ctx.TokenLotRepo.Items, l => l.Source == TokenLotSource.Purchase && l.TokensGranted == 5_000_000);
    }

    [Fact]
    public async Task ReconcilePending_ShouldExpireAndCancel_LikeTheWebhook()
    {
        var overdue = _ctx.SeedTokenPurchase(paymentId: "pay_a", createdAt: Now.AddDays(-2));
        var deleted = _ctx.SeedTokenPurchase(tokens: 10_000_000, amount: 49.5m, paymentId: "pay_b", createdAt: Now.AddDays(-2));
        RemoteIs("pay_a", Payment("pay_a", AsaasPaymentStatus.OVERDUE));
        RemoteIs("pay_b", null);

        Assert.Equal(2, await CreateSut().ReconcilePendingAsync(default));

        Assert.Equal(PurchasePaymentStatus.Expired, overdue.PaymentStatus);
        Assert.Equal(PurchasePaymentStatus.Canceled, deleted.PaymentStatus);
    }

    [Fact]
    public async Task ReconcilePending_ShouldIsolateFailures()
    {
        var failing = _ctx.SeedTokenPurchase(paymentId: "pay_err", createdAt: Now.AddMinutes(-20));
        var ok = _ctx.SeedTokenPurchase(tokens: 10_000_000, amount: 49.5m, paymentId: "pay_ok", createdAt: Now.AddMinutes(-10));
        _ctx.AsaasMock.Setup(a => a.GetPaymentAsync("pay_err", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AsaasException("Asaas: HTTP 500.", HttpStatusCode.InternalServerError));
        RemoteIs("pay_ok", Payment("pay_ok", AsaasPaymentStatus.CONFIRMED, 49.5m));

        Assert.Equal(1, await CreateSut().ReconcilePendingAsync(default));

        Assert.Equal(PurchasePaymentStatus.Pending, failing.PaymentStatus);
        Assert.Equal(PurchasePaymentStatus.Paid, ok.PaymentStatus);
        Assert.Contains(_ctx.Logs.Entries, e => e.Text.Contains("AsaasException"));
    }

    [Fact]
    public async Task ReconcilePending_ShouldDoNothing_WithoutTheKey()
    {
        _ctx.AsaasMock.SetupGet(a => a.IsConfigured).Returns(false);
        _ctx.SeedTokenPurchase(paymentId: "pay_old", createdAt: Now.AddMinutes(-10));

        Assert.Equal(0, await CreateSut().ReconcilePendingAsync(default));
        _ctx.AsaasMock.Verify(a => a.GetPaymentAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // ---------- Rotina diaria ----------

    [Fact]
    public async Task RunDaily_ShouldSendTheSecondNotice_AfterThreeDaysFrozen()
    {
        _ctx.Agent.PlanKey = PlanKeys.Business;
        // Feature 033: congelado desde 05/12 00:00 de Brasilia (venceu em 04/12); 3 dias depois sai o segundo aviso.
        _ctx.Agent.PlanRenewsAt = new DateTime(2026, 12, 5, 3, 0, 0, DateTimeKind.Utc);
        var subscription = _ctx.SeedSubscription(status: AgentSubscriptionStatus.Overdue);
        subscription.OverdueSince = new DateOnly(2026, 12, 5);
        subscription.OverdueNotices = 1;
        _ctx.AsaasMock.Setup(a => a.ListSubscriptionPaymentsAsync("sub_1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasListResponse<AsaasPaymentInfo>());

        await CreateSut().RunDailyAsync(default);

        Assert.Equal(2, subscription.OverdueNotices);
        _ctx.Emails.Verify(e => e.EnqueuePaymentOverdue(_ctx.Owner, _ctx.Agent, "Business", 990m, BillingCycle.Monthly,
            new DateOnly(2026, 12, 4)), Times.Once);
        Assert.Equal(PlanKeys.Business, _ctx.Agent.PlanKey);
    }

    [Fact]
    public async Task RunDaily_ShouldKeepThePlanFrozen_InsteadOfMovingToFree()
    {
        _ctx.Agent.PlanKey = PlanKeys.Business;
        _ctx.Agent.PlanRenewsAt = new DateTime(2026, 12, 1, 3, 0, 0, DateTimeKind.Utc);
        var subscription = _ctx.SeedSubscription(status: AgentSubscriptionStatus.Overdue);
        subscription.OverdueSince = new DateOnly(2026, 12, 1);
        subscription.OverdueNotices = 2;
        _ctx.AsaasMock.Setup(a => a.ListSubscriptionPaymentsAsync("sub_1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasListResponse<AsaasPaymentInfo>());

        await CreateSut().RunDailyAsync(default);

        // Feature 033: sem carencia nem queda para o Gratuito; a conta fica congelada ate o pagamento.
        Assert.Equal(AgentSubscriptionStatus.Overdue, subscription.Status);
        Assert.Equal(PlanKeys.Business, _ctx.Agent.PlanKey);
        _ctx.Emails.Verify(e => e.EnqueuePlanExpired(It.IsAny<User>(), It.IsAny<Agent>(), It.IsAny<string>(), It.IsAny<PlanExpiredReason>()), Times.Never);
    }

    [Fact]
    public async Task RunDaily_ShouldEndACanceledSubscription_AfterThePaidPeriod()
    {
        _ctx.Agent.PlanKey = PlanKeys.Business;
        var subscription = _ctx.SeedSubscription(status: AgentSubscriptionStatus.Canceled);
        subscription.EndsAt = Now.AddHours(-1);

        await CreateSut().RunDailyAsync(default);

        Assert.Equal(PlanKeys.Free, _ctx.Agent.PlanKey);
        Assert.Null(subscription.EndsAt);
        _ctx.Emails.Verify(e => e.EnqueuePlanExpired(_ctx.Owner, _ctx.Agent, "Business", PlanExpiredReason.SubscriptionCanceled), Times.Once);
    }

    [Fact]
    public async Task RunDaily_ShouldInviteOldAgentsWithoutSubscription_AndMoveExpiredOnesToFree()
    {
        _ctx.Agent.PlanKey = PlanKeys.Business;
        _ctx.Agent.PlanRenewsAt = Now.AddDays(7);
        _ctx.Subscriptions.AgentIdsWithoutSubscription.Add(AgentId);

        await CreateSut().RunDailyAsync(default);
        _ctx.Emails.Verify(e => e.EnqueueSubscriptionRequired(_ctx.Owner, _ctx.Agent, "Business", _ctx.Agent.PlanRenewsAt), Times.Once);
        Assert.Equal(PlanKeys.Business, _ctx.Agent.PlanKey);

        _ctx.Agent.PlanRenewsAt = Now.AddMinutes(-1);
        await CreateSut().RunDailyAsync(default);
        Assert.Equal(PlanKeys.Free, _ctx.Agent.PlanKey);
        _ctx.Emails.Verify(e => e.EnqueuePlanExpired(_ctx.Owner, _ctx.Agent, "Business", PlanExpiredReason.NoSubscription), Times.Once);
    }

    [Fact]
    public async Task RunDaily_ShouldRecordRenewalsMissedByTheWebhook()
    {
        _ctx.Agent.PlanKey = PlanKeys.Business;
        var subscription = _ctx.SeedSubscription();
        var charge = Payment("pay_r", AsaasPaymentStatus.RECEIVED, 990m, AsaasBillingType.CREDIT_CARD, "sub_1", "2026-12-08");
        _ctx.AsaasMock.Setup(a => a.ListSubscriptionPaymentsAsync("sub_1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasListResponse<AsaasPaymentInfo> { Data = { charge } });
        RemoteIs("pay_r", charge);

        await CreateSut().RunDailyAsync(default);

        var renewal = Assert.Single(_ctx.Purchases.Items);
        Assert.Equal(PurchaseType.Renewal, renewal.Type);
        Assert.Equal(PurchasePaymentStatus.Paid, renewal.PaymentStatus);
        // Feature 033: renovado em dia, S = vencimento atual (28/12) e V = S + 30 dias; a cobranca vence em V.
        Assert.Equal(new DateOnly(2027, 1, 27), subscription.NextDueDate);
    }

    [Fact]
    public async Task RunDaily_WithoutTheKey_ShouldOnlyRunWhatDoesNotTalkToTheAsaas()
    {
        _ctx.AsaasMock.SetupGet(a => a.IsConfigured).Returns(false);
        _ctx.Agent.PlanKey = PlanKeys.Business;
        var overdue = _ctx.SeedSubscription(status: AgentSubscriptionStatus.Overdue, gatewayId: "sub_o");
        overdue.OverdueSince = new DateOnly(2026, 12, 1);
        var canceled = _ctx.SeedSubscription(status: AgentSubscriptionStatus.Canceled, gatewayId: "sub_c");
        canceled.EndsAt = Now.AddHours(-1);

        await CreateSut().RunDailyAsync(default);

        Assert.Equal(AgentSubscriptionStatus.Overdue, overdue.Status);
        Assert.Null(canceled.EndsAt);
        _ctx.AsaasMock.Verify(a => a.ListSubscriptionPaymentsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _ctx.AsaasMock.Verify(a => a.DeleteSubscriptionAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RunDaily_ShouldIsolateFailures()
    {
        _ctx.Agent.PlanKey = PlanKeys.Business;
        var overdue = _ctx.SeedSubscription(status: AgentSubscriptionStatus.Overdue);
        overdue.OverdueSince = new DateOnly(2026, 12, 1);
        _ctx.AsaasMock.Setup(a => a.ListSubscriptionPaymentsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AsaasException("Asaas: HTTP 500.", HttpStatusCode.InternalServerError));
        _ctx.AsaasMock.Setup(a => a.DeleteSubscriptionAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AsaasException("Asaas: HTTP 500.", HttpStatusCode.InternalServerError));
        _ctx.Subscriptions.AgentIdsWithoutSubscription.Add(999);

        await CreateSut().RunDailyAsync(default);

        Assert.Equal(AgentSubscriptionStatus.Overdue, overdue.Status);
        Assert.Contains(_ctx.Logs.Entries, e => e.Text.Contains("Rotina diaria") && e.Text.Contains("AsaasException"));
    }

    // ---------- Agenda da rodada ----------

    [Fact]
    public async Task RunOnce_ShouldRunTheDailyRoutine_OnlyAfterSixUtc_AndOncePerDay()
    {
        _ctx.Agent.PlanKey = PlanKeys.Business;
        _ctx.Agent.PlanRenewsAt = new DateTime(2026, 12, 15, 15, 0, 0, DateTimeKind.Utc);
        _ctx.Subscriptions.AgentIdsWithoutSubscription.Add(AgentId);
        var sut = CreateSut();

        _ctx.Time.Now = new DateTimeOffset(2026, 12, 8, 5, 30, 0, TimeSpan.Zero);
        await sut.RunOnceAsync(default);
        _ctx.Emails.Verify(e => e.EnqueueSubscriptionRequired(It.IsAny<User>(), It.IsAny<Agent>(), It.IsAny<string>(), It.IsAny<DateTime>()), Times.Never);

        _ctx.Time.Now = new DateTimeOffset(2026, 12, 8, 6, 10, 0, TimeSpan.Zero);
        await sut.RunOnceAsync(default);
        _ctx.Time.Now = new DateTimeOffset(2026, 12, 8, 6, 20, 0, TimeSpan.Zero);
        await sut.RunOnceAsync(default);

        _ctx.Emails.Verify(e => e.EnqueueSubscriptionRequired(_ctx.Owner, _ctx.Agent, "Business", _ctx.Agent.PlanRenewsAt), Times.Once);
    }

    [Fact]
    public async Task RunOnce_ShouldNeverThrow()
    {
        var scopes = new Mock<IServiceScopeFactory>();
        scopes.Setup(s => s.CreateScope()).Throws(new InvalidOperationException("sem escopo"));
        var sut = new PaymentReconciliationService(scopes.Object, _ctx.Time, _ctx.Logger<PaymentReconciliationService>());

        await sut.RunOnceAsync(default);

        Assert.Contains(_ctx.Logs.Entries, e => e.Text.Contains("InvalidOperationException"));
    }

    // ---------- Feature 035 (T026, research R3/R5) ----------

    private static DateTime Midnight(int year, int month, int day) => new(year, month, day, 3, 0, 0, DateTimeKind.Utc);

    /// <summary>Business ate 28/12 (cobertura ate 29/12 00:00) com o downgrade para o Pro ja pago, aguardando.</summary>
    private AgentPurchase AwaitingDowngrade(AgentSubscriptionStatus status = AgentSubscriptionStatus.Active)
    {
        _ctx.Agent.PlanKey = PlanKeys.Business;
        _ctx.Agent.PlanRenewsAt = Midnight(2026, 12, 29);
        var subscription = _ctx.SeedSubscription(status: status);
        subscription.ScheduledPlanKey = PlanKeys.Pro;
        return _ctx.Purchases.Seed(new AgentPurchase
        {
            AgentId = AgentId, Type = PurchaseType.Renewal, FromPlanKey = PlanKeys.Business, ToPlanKey = PlanKeys.Pro,
            BillingCycle = BillingCycle.Monthly, Amount = 490m, PaymentStatus = PurchasePaymentStatus.Paid,
            PaymentMethod = PaymentMethod.CreditCard, GatewayPaymentId = "pay_ren", AgentSubscriptionId = subscription.AgentSubscriptionId,
            UserId = OwnerId, CreatedAt = Now.AddDays(-1), PaidAt = Now, ApplyAt = Midnight(2026, 12, 29), Agent = _ctx.Agent
        });
    }

    [Fact]
    public async Task ApplyScheduledRenewals_ShouldApplyTheDueRenewals_Only()
    {
        var renewal = AwaitingDowngrade();
        var sut = CreateSut();

        Assert.Equal(0, await sut.ApplyScheduledRenewalsAsync(default));
        Assert.Equal(PlanKeys.Business, _ctx.Agent.PlanKey);

        _ctx.Time.Now = new DateTimeOffset(Midnight(2026, 12, 29).AddMinutes(5));
        Assert.Equal(1, await sut.ApplyScheduledRenewalsAsync(default));

        Assert.Equal(PlanKeys.Pro, _ctx.Agent.PlanKey);
        Assert.Equal(Midnight(2027, 1, 28), _ctx.Agent.PlanRenewsAt);
        Assert.NotNull(renewal.AppliedAt);
        Assert.Single(_ctx.TokenLotRepo.Items, l => l.AgentPurchaseId == renewal.AgentPurchaseId && l.StartsAt == Midnight(2026, 12, 29));

        // Idempotente: a rodada seguinte nao aplica de novo.
        Assert.Equal(0, await sut.ApplyScheduledRenewalsAsync(default));
        Assert.Single(_ctx.TokenLotRepo.Items, l => l.AgentPurchaseId == renewal.AgentPurchaseId);
    }

    [Fact]
    public async Task RunOnce_ShouldApplyTheDueRenewals_EvenBeforeTheDailyRoutine()
    {
        var renewal = AwaitingDowngrade();
        // 29/12 05:00 UTC: depois do vencimento (03:00 UTC) e antes da rotina diaria (06:00 UTC).
        _ctx.Time.Now = new DateTimeOffset(2026, 12, 29, 5, 0, 0, TimeSpan.Zero);

        await CreateSut().RunOnceAsync(default);

        Assert.Equal(PlanKeys.Pro, _ctx.Agent.PlanKey);
        Assert.False(renewal.IsAwaitingApply);
        _ctx.AsaasMock.Verify(a => a.ListSubscriptionPaymentsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ApplyScheduledRenewals_ShouldCloseWithoutApplying_WhenTheSubscriptionWasCanceled()
    {
        var renewal = AwaitingDowngrade(AgentSubscriptionStatus.Canceled);
        _ctx.Time.Now = new DateTimeOffset(Midnight(2026, 12, 29).AddMinutes(5));

        Assert.Equal(0, await CreateSut().ApplyScheduledRenewalsAsync(default));

        Assert.NotNull(renewal.AppliedAt);
        Assert.Equal(PlanKeys.Business, _ctx.Agent.PlanKey);
        Assert.DoesNotContain(_ctx.TokenLotRepo.Items, l => l.AgentPurchaseId == renewal.AgentPurchaseId);
    }

    [Fact]
    public async Task RunDaily_ShouldReapplyTheFullValue_WhenTheConfirmationUpdateFailed()
    {
        // Upgrade confirmado com credito (663,34 de 990); a atualizacao do valor no Asaas falhou na confirmacao.
        _ctx.Agent.PlanKey = PlanKeys.Business;
        _ctx.Agent.PlanRenewsAt = Midnight(2027, 1, 8);
        var subscription = _ctx.SeedSubscription(gatewayId: "sub_new");
        subscription.NextDueDate = new DateOnly(2027, 1, 7);
        _ctx.Purchases.Seed(new AgentPurchase
        {
            AgentId = AgentId, Type = PurchaseType.Upgrade, FromPlanKey = PlanKeys.Pro, ToPlanKey = PlanKeys.Business,
            BillingCycle = BillingCycle.Monthly, Amount = 663.34m, ListAmount = 990m, ProrationCredit = 326.66m,
            PaymentStatus = PurchasePaymentStatus.Paid, PaymentMethod = PaymentMethod.CreditCard, GatewayPaymentId = "pay_first",
            AgentSubscriptionId = subscription.AgentSubscriptionId, UserId = OwnerId, CreatedAt = Now, PaidAt = Now, AppliedAt = Now,
            Agent = _ctx.Agent
        });
        var first = Payment("pay_first", AsaasPaymentStatus.CONFIRMED, 663.34m, AsaasBillingType.CREDIT_CARD, "sub_new", "2026-12-08");
        _ctx.AsaasMock.Setup(a => a.ListSubscriptionPaymentsAsync("sub_new", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasListResponse<AsaasPaymentInfo> { Data = { first } });
        _ctx.AsaasMock.Setup(a => a.GetSubscriptionAsync("sub_new", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasSubscriptionInfo { Id = "sub_new", Value = 663.34m, NextDueDate = "2027-01-07", Status = "ACTIVE" });

        await CreateSut().RunDailyAsync(default);

        _ctx.AsaasMock.Verify(a => a.UpdateSubscriptionAsync("sub_new",
            It.Is<AsaasSubscriptionUpdateRequest>(r => r.Value == 990m && r.UpdatePendingPayments == true),
            It.IsAny<CancellationToken>()), Times.Once);
        Assert.Contains(_ctx.Logs.Entries, e => e.Text.Contains("reaplicado"));
    }

    [Fact]
    public async Task RunDaily_ShouldNotTouchTheValue_WhenTheAsaasAlreadyHasTheFullOne()
    {
        _ctx.Agent.PlanKey = PlanKeys.Business;
        _ctx.Agent.PlanRenewsAt = Midnight(2027, 1, 8);
        var subscription = _ctx.SeedSubscription(gatewayId: "sub_new");
        subscription.NextDueDate = new DateOnly(2027, 1, 7);
        _ctx.Purchases.Seed(new AgentPurchase
        {
            AgentId = AgentId, Type = PurchaseType.Upgrade, ToPlanKey = PlanKeys.Business, Amount = 663.34m, ListAmount = 990m,
            ProrationCredit = 326.66m, PaymentStatus = PurchasePaymentStatus.Paid, GatewayPaymentId = "pay_first",
            AgentSubscriptionId = subscription.AgentSubscriptionId, CreatedAt = Now, AppliedAt = Now
        });
        _ctx.AsaasMock.Setup(a => a.ListSubscriptionPaymentsAsync("sub_new", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasListResponse<AsaasPaymentInfo>());
        _ctx.AsaasMock.Setup(a => a.GetSubscriptionAsync("sub_new", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasSubscriptionInfo { Id = "sub_new", Value = 990m, NextDueDate = "2027-01-07", Status = "ACTIVE" });

        await CreateSut().RunDailyAsync(default);

        _ctx.AsaasMock.Verify(a => a.UpdateSubscriptionAsync(It.IsAny<string>(), It.IsAny<AsaasSubscriptionUpdateRequest>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }
}
