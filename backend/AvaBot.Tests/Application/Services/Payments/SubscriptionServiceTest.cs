using System.Net;
using Moq;
using AvaBot.Application.Services;
using AvaBot.Application.Services.Email;
using AvaBot.Application.Services.Payments;
using AvaBot.Application.Services.Plans;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Asaas;
using AvaBot.DTO.Settings;
using AvaBot.Infra.Interfaces.AppServices;
using static AvaBot.Tests.Application.Services.Payments.PaymentTestContext;

namespace AvaBot.Tests.Application.Services.Payments;

/// <summary>
/// Feature 032 (T039-T044, research R6/R7/R9): ativacao e troca da antiga, renovacao com agendamento, downgrade,
/// cancelamento, troca de cartao, recusa, atraso e volta ao Gratuito.
/// </summary>
public class SubscriptionServiceTest
{
    private readonly PaymentTestContext _ctx = new();
    private SubscriptionService Sut => _ctx.SubscriptionService;

    public SubscriptionServiceTest()
    {
        _ctx.Agent.PlanKey = PlanKeys.Business;
    }

    private AgentPurchase SeedPurchase(AgentSubscription subscription, PurchaseType type = PurchaseType.Upgrade,
        PurchasePaymentStatus status = PurchasePaymentStatus.Pending, string? paymentId = "pay_200", decimal amount = 990m,
        string toPlan = PlanKeys.Business) =>
        _ctx.Purchases.Seed(new AgentPurchase
        {
            AgentId = AgentId,
            Type = type,
            FromPlanKey = PlanKeys.Free,
            ToPlanKey = toPlan,
            BillingCycle = BillingCycle.Monthly,
            Amount = amount,
            PaymentStatus = status,
            PaymentMethod = subscription.PaymentMethod,
            GatewayPaymentId = paymentId,
            AgentSubscriptionId = subscription.AgentSubscriptionId,
            UserId = OwnerId,
            CreatedAt = Now.AddMinutes(-3),
            Agent = _ctx.Agent
        });

    // ---------- Consulta ----------

    [Fact]
    public async Task GetInfo_ShouldReturnNone_WithoutSubscription()
    {
        var info = await Sut.GetInfoAsync(AgentId, MemberId);

        Assert.Equal("none", info.Status);
        Assert.Null(info.PlanKey);
    }

    [Fact]
    public async Task GetInfo_ShouldShowTheCurrentSubscription_WithTheOpenRenewal_AndTheSchedule()
    {
        var subscription = _ctx.SeedSubscription();
        subscription.CardBrand = "VISA";
        subscription.CardLast4 = "1234";
        subscription.NextDueDate = new DateOnly(2027, 1, 8);
        subscription.ScheduledPlanKey = PlanKeys.Pro;
        var renewal = SeedPurchase(subscription, PurchaseType.Renewal);

        var info = await Sut.GetInfoAsync(AgentId, MemberId);

        Assert.Equal("active", info.Status);
        Assert.Equal("business", info.PlanKey);
        Assert.Equal("Business", info.PlanName);
        Assert.Equal("monthly", info.BillingCycle);
        Assert.Equal(990m, info.Value);
        Assert.Equal("credit_card", info.Method);
        Assert.Equal("1234", info.Card!.Last4);
        Assert.Equal(new DateOnly(2027, 1, 8), info.NextDueDate);
        Assert.Equal("pro", info.ScheduledPlanKey);
        Assert.Equal("Pro", info.ScheduledPlanName);
        Assert.Equal("monthly", info.ScheduledBillingCycle);
        Assert.Equal(renewal.AgentPurchaseId, info.PendingPurchaseId);
        Assert.Null(info.OverdueSince);
    }

    [Fact]
    public async Task GetInfo_ShouldShowThePendingSubscription_WithTheFirstCharge()
    {
        var pending = _ctx.SeedSubscription(PlanKeys.Max, status: AgentSubscriptionStatus.Pending, gatewayId: null);
        var first = SeedPurchase(pending, paymentId: null, amount: 2500m, toPlan: PlanKeys.Max);

        var info = await Sut.GetInfoAsync(AgentId, OwnerId);

        Assert.Equal("pending", info.Status);
        Assert.Equal(first.AgentPurchaseId, info.PendingPurchaseId);
    }

    [Fact]
    public async Task GetInfo_ShouldShowOverdueSince_AndNotFrozenBeforeTheEnd()
    {
        var subscription = _ctx.SeedSubscription(status: AgentSubscriptionStatus.Overdue);
        subscription.OverdueSince = new DateOnly(2026, 12, 5);

        var info = await Sut.GetInfoAsync(AgentId, OwnerId);

        Assert.Equal("overdue", info.Status);
        Assert.Equal(new DateOnly(2026, 12, 5), info.OverdueSince);
        // Feature 033: sem carencia; o periodo pago (PlanRenewsAt = Now + 20 dias) ainda nao venceu.
        Assert.False(info.Frozen);
    }

    [Fact]
    public async Task GetInfo_ShouldShowACanceledSubscription_UntilItEnds()
    {
        var subscription = _ctx.SeedSubscription(status: AgentSubscriptionStatus.Canceled);
        subscription.EndsAt = Now.AddDays(5);
        subscription.NextDueDate = new DateOnly(2027, 1, 8);

        var info = await Sut.GetInfoAsync(AgentId, OwnerId);

        Assert.Equal("canceled", info.Status);
        Assert.Equal(Now.AddDays(5), info.EndsAt);
        Assert.Null(info.NextDueDate);

        subscription.EndsAt = Now.AddDays(-1);
        Assert.Equal("none", (await Sut.GetInfoAsync(AgentId, OwnerId)).Status);
    }

    [Fact]
    public async Task GetInfo_ShouldThrowNotFound_ForANonMember()
    {
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Sut.GetInfoAsync(AgentId, 999));
    }

    // ---------- Ativacao (primeira cobranca paga) ----------

    [Fact]
    public async Task OnPlanPurchasePaid_ShouldActivate_AndReplaceThePreviousSubscription()
    {
        var previous = _ctx.SeedSubscription(PlanKeys.Pro, gatewayId: "sub_old");
        previous.ScheduledPlanKey = PlanKeys.Basic;
        var previousRenewal = SeedPurchase(previous, PurchaseType.Renewal, paymentId: "pay_old", amount: 490m);
        var next = _ctx.SeedSubscription(PlanKeys.Max, status: AgentSubscriptionStatus.Pending, gatewayId: "sub_new");
        var purchase = SeedPurchase(next, amount: 2500m, toPlan: PlanKeys.Max);
        var payment = Payment("pay_200", AsaasPaymentStatus.CONFIRMED, 2500m, AsaasBillingType.CREDIT_CARD, "sub_new", "2026-12-08");
        payment.CreditCard = new AsaasCreditCardResult { CreditCardNumber = "8829", CreditCardBrand = "MASTERCARD" };

        await Sut.OnPlanPurchasePaidAsync(purchase, _ctx.Agent, payment, Now);

        Assert.Equal(AgentSubscriptionStatus.Active, next.Status);
        // Feature 033: a proxima cobranca vence no ultimo dia do periodo pago (plan_renews_at - 1 dia, em Brasilia).
        Assert.Equal(PlanPeriod.NextDueDate(_ctx.Agent.PlanRenewsAt), next.NextDueDate);
        Assert.Equal("8829", next.CardLast4);
        Assert.Equal("MASTERCARD", next.CardBrand);
        Assert.Equal(AgentSubscriptionStatus.Replaced, previous.Status);
        Assert.Null(previous.ScheduledPlanKey);
        Assert.Equal(Now, previous.CanceledAt);
        Assert.Equal(PurchasePaymentStatus.Canceled, previousRenewal.PaymentStatus);
        _ctx.AsaasMock.Verify(a => a.DeleteSubscriptionAsync("sub_old", It.IsAny<CancellationToken>()), Times.Once);
        _ctx.AsaasMock.Verify(a => a.DeleteSubscriptionAsync("sub_new", It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task OnPlanPurchasePaid_ShouldStopACanceledSubscriptionFromSendingTheAgentToFree()
    {
        var canceled = _ctx.SeedSubscription(status: AgentSubscriptionStatus.Canceled, gatewayId: "sub_c");
        canceled.EndsAt = Now.AddDays(10);
        var next = _ctx.SeedSubscription(PlanKeys.Max, status: AgentSubscriptionStatus.Pending, gatewayId: "sub_new");
        var purchase = SeedPurchase(next, amount: 2500m, toPlan: PlanKeys.Max);

        await Sut.OnPlanPurchasePaidAsync(purchase, _ctx.Agent, Payment("pay_200", value: 2500m, dueDate: "2026-12-08"), Now);

        Assert.Null(canceled.EndsAt);
        Assert.Equal(AgentSubscriptionStatus.Active, next.Status);
    }

    [Fact]
    public async Task OnPlanPurchasePaid_ShouldUseAYearForAnnualSubscriptions()
    {
        var next = _ctx.SeedSubscription(PlanKeys.Max, BillingCycle.Annual, AgentSubscriptionStatus.Pending, "sub_new");
        var purchase = SeedPurchase(next, amount: next.Value, toPlan: PlanKeys.Max);

        await Sut.OnPlanPurchasePaidAsync(purchase, _ctx.Agent, Payment("pay_200", value: next.Value, dueDate: "2026-12-08"), Now);

        Assert.Equal(PlanPeriod.NextDueDate(_ctx.Agent.PlanRenewsAt), next.NextDueDate);
    }

    [Fact]
    public async Task OnPlanPurchasePaid_ShouldDoNothing_WhenAlreadyActive()
    {
        var active = _ctx.SeedSubscription();
        active.NextDueDate = new DateOnly(2027, 1, 1);
        var purchase = SeedPurchase(active);

        await Sut.OnPlanPurchasePaidAsync(purchase, _ctx.Agent, Payment("pay_200", value: 990m, dueDate: "2026-12-08"), Now);

        Assert.Equal(new DateOnly(2027, 1, 1), active.NextDueDate);
        Assert.Empty(_ctx.Subscriptions.Snapshots);
    }

    // ---------- Renovacao ----------

    [Fact]
    public async Task OnRenewalPaid_ShouldExtendFromThePreviousEnd_AndReactivate()
    {
        var renewsAt = Now.AddDays(2);
        _ctx.Agent.PlanRenewsAt = renewsAt;
        var subscription = _ctx.SeedSubscription(status: AgentSubscriptionStatus.Overdue);
        subscription.OverdueSince = new DateOnly(2026, 12, 7);
        subscription.OverdueNotices = 2;
        var renewal = SeedPurchase(subscription, PurchaseType.Renewal);

        await Sut.OnRenewalPaidAsync(renewal, _ctx.Agent, Payment("pay_200", value: 990m, dueDate: "2026-12-10"), Now);

        // Feature 033: renovado em dia, S = vencimento atual (10/12), V = S + 30 = 09/01 e plan_renews_at = V + 1 dia.
        Assert.Equal(new DateTime(2026, 12, 10, 3, 0, 0, DateTimeKind.Utc), _ctx.Agent.PlanStartedAt);
        Assert.Equal(new DateTime(2027, 1, 10, 3, 0, 0, DateTimeKind.Utc), _ctx.Agent.PlanRenewsAt);
        Assert.Equal(PlanKeys.Business, _ctx.Agent.PlanKey);
        Assert.Equal(AgentSubscriptionStatus.Active, subscription.Status);
        Assert.Null(subscription.OverdueSince);
        Assert.Equal(0, subscription.OverdueNotices);
        // Feature 033: a proxima cobranca vence em V (09/01).
        Assert.Equal(new DateOnly(2027, 1, 9), subscription.NextDueDate);
        // Mesmo plano e ciclo: sem historico nem troca de cota.
        _ctx.PlanChanges.Verify(r => r.AddAsync(It.IsAny<AgentPlanChange>()), Times.Never);
        Assert.DoesNotContain(_ctx.TokenLotRepo.Items, l => l.RevokeReason == TokenLotRevokeReason.Replaced);
    }

    [Fact]
    public async Task OnRenewalPaid_ShouldRestartNow_WhenThePeriodEndedMoreThanACycleAgo()
    {
        _ctx.Agent.PlanRenewsAt = Now.AddMonths(-2);
        var subscription = _ctx.SeedSubscription();
        var renewal = SeedPurchase(subscription, PurchaseType.Renewal);

        await Sut.OnRenewalPaidAsync(renewal, _ctx.Agent, Payment("pay_200", value: 990m), Now);

        // Feature 033: pago atrasado, S = confirmacao (08/12), V = 07/01 e plan_renews_at = 08/01 00:00 de Brasilia.
        Assert.Equal(new DateTime(2026, 12, 8, 3, 0, 0, DateTimeKind.Utc), _ctx.Agent.PlanStartedAt);
        Assert.Equal(new DateTime(2027, 1, 8, 3, 0, 0, DateTimeKind.Utc), _ctx.Agent.PlanRenewsAt);
    }

    [Fact]
    public async Task OnRenewalPaid_ShouldApplyTheScheduledDowngrade()
    {
        // Feature 035 (research R5): pago depois do vencimento, o downgrade vale na hora (antes, aguarda apply_at).
        _ctx.Agent.PlanRenewsAt = Now.AddHours(-1);
        var subscription = _ctx.SeedSubscription();
        subscription.ScheduledPlanKey = PlanKeys.Pro;
        subscription.ScheduledBillingCycle = BillingCycle.Monthly;
        var renewal = SeedPurchase(subscription, PurchaseType.Renewal, amount: 490m, toPlan: PlanKeys.Pro);

        await Sut.OnRenewalPaidAsync(renewal, _ctx.Agent, Payment("pay_200", value: 490m), Now);

        Assert.Equal(PlanKeys.Pro, _ctx.Agent.PlanKey);
        Assert.Equal(PlanKeys.Pro, subscription.PlanKey);
        Assert.Equal(490m, subscription.Value);
        Assert.Null(subscription.ScheduledPlanKey);
        Assert.Null(subscription.ScheduledBillingCycle);
        _ctx.PlanChanges.Verify(r => r.AddAsync(It.Is<AgentPlanChange>(c => c.FromPlanKey == "business" && c.ToPlanKey == "pro")), Times.Once);
        Assert.Contains(_ctx.TokenLotRepo.Items, l => l.Source == TokenLotSource.Plan && l.PlanKey == PlanKeys.Pro);
    }

    [Fact]
    public async Task OnRenewalPaid_ShouldThrow_WithoutTheSubscription()
    {
        var renewal = _ctx.Purchases.Seed(new AgentPurchase { AgentId = AgentId, Type = PurchaseType.Renewal, Amount = 990m });

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Sut.OnRenewalPaidAsync(renewal, _ctx.Agent, Payment(value: 990m), Now));
    }

    [Fact]
    public async Task AfterSubscriptionPurchasePaid_ShouldEmailTheRenewal_Only()
    {
        var subscription = _ctx.SeedSubscription();
        var renewal = SeedPurchase(subscription, PurchaseType.Renewal);
        renewal.FromPlanKey = PlanKeys.Business;
        renewal.PaidAt = Now;
        var upgrade = SeedPurchase(subscription);

        await Sut.AfterSubscriptionPurchasePaidAsync(upgrade, _ctx.Agent, Now);
        await Sut.AfterSubscriptionPurchasePaidAsync(renewal, _ctx.Agent, Now);

        _ctx.Emails.Verify(e => e.EnqueuePlanChanged(_ctx.Owner, _ctx.Agent, renewal, It.IsAny<PlanDefinition>(), It.IsAny<PlanDefinition>(),
            It.IsAny<IReadOnlyList<PlanFeature>>(), It.IsAny<IReadOnlyList<PlanFeature>>(), "Rodrigo",
            It.Is<string>(n => n.StartsWith("Pagamento confirmado no cartão"))), Times.Once);
        _ctx.Emails.VerifyNoOtherCalls();
    }

    // ---------- Cobrancas sem compra (aviso PAYMENT_CREATED) ----------

    [Fact]
    public async Task Resolve_ShouldAssociateTheFirstChargeOfAPendingSubscription()
    {
        var pending = _ctx.SeedSubscription(PlanKeys.Max, status: AgentSubscriptionStatus.Pending, gatewayId: "sub_new");
        var first = SeedPurchase(pending, paymentId: null, amount: 2500m, toPlan: PlanKeys.Max);
        first.DueDate = null;
        var remote = Payment("pay_first", AsaasPaymentStatus.PENDING, 2500m, subscription: "sub_new", dueDate: "2026-12-08");
        _ctx.AsaasMock.Setup(a => a.GetPaymentAsync("pay_first", It.IsAny<CancellationToken>())).ReturnsAsync(remote);

        var resolved = await Sut.ResolveSubscriptionPurchaseAsync(AsaasWebhookEvents.PAYMENT_CREATED, remote, default);

        Assert.Same(first, resolved);
        Assert.Equal("pay_first", first.GatewayPaymentId);
        Assert.Equal(new DateOnly(2026, 12, 8), first.DueDate);
    }

    [Fact]
    public async Task Resolve_ShouldCreateTheRenewalWithTheScheduledPlan_WhenTheValueMatches()
    {
        var subscription = _ctx.SeedSubscription(method: PaymentMethod.Boleto);
        subscription.ScheduledPlanKey = PlanKeys.Pro;
        var remote = Payment("pay_r", AsaasPaymentStatus.PENDING, 490m, AsaasBillingType.BOLETO, "sub_1", "2027-01-08");
        _ctx.AsaasMock.Setup(a => a.GetPaymentAsync("pay_r", It.IsAny<CancellationToken>())).ReturnsAsync(remote);

        var renewal = await Sut.ResolveSubscriptionPurchaseAsync(AsaasWebhookEvents.PAYMENT_CREATED, remote, default);

        Assert.NotNull(renewal);
        Assert.Equal(PurchaseType.Renewal, renewal!.Type);
        Assert.Equal(PlanKeys.Business, renewal.FromPlanKey);
        Assert.Equal(PlanKeys.Pro, renewal.ToPlanKey);
        Assert.Equal(490m, renewal.Amount);
        Assert.Equal(PaymentMethod.Boleto, renewal.PaymentMethod);
        _ctx.Emails.Verify(e => e.EnqueuePaymentPending(_ctx.Owner, _ctx.Agent, renewal), Times.Once);
    }

    [Fact]
    public async Task Resolve_ShouldKeepTheCurrentPlan_ForAChargeGeneratedBeforeTheSchedule()
    {
        var subscription = _ctx.SeedSubscription();
        subscription.ScheduledPlanKey = PlanKeys.Pro;
        var remote = Payment("pay_r", AsaasPaymentStatus.CONFIRMED, 990m, AsaasBillingType.CREDIT_CARD, "sub_1");
        _ctx.AsaasMock.Setup(a => a.GetPaymentAsync("pay_r", It.IsAny<CancellationToken>())).ReturnsAsync(remote);

        var renewal = await Sut.ResolveSubscriptionPurchaseAsync(AsaasWebhookEvents.PAYMENT_CONFIRMED, remote, default);

        Assert.Equal(PlanKeys.Business, renewal!.ToPlanKey);
        Assert.Equal(990m, renewal.Amount);
        // Cartao: o Asaas cobra sozinho, sem email de cobranca pendente.
        _ctx.Emails.Verify(e => e.EnqueuePaymentPending(It.IsAny<User>(), It.IsAny<Agent>(), It.IsAny<AgentPurchase>()), Times.Never);
    }

    [Fact]
    public async Task Resolve_ShouldExpectTheSubscriptionValue_WhenTheChargeDiffers()
    {
        _ctx.SeedSubscription();
        var remote = Payment("pay_r", AsaasPaymentStatus.PENDING, 1.00m, subscription: "sub_1");
        _ctx.AsaasMock.Setup(a => a.GetPaymentAsync("pay_r", It.IsAny<CancellationToken>())).ReturnsAsync(remote);

        var renewal = await Sut.ResolveSubscriptionPurchaseAsync(AsaasWebhookEvents.PAYMENT_CREATED, remote, default);

        Assert.Equal(990m, renewal!.Amount);
    }

    [Fact]
    public async Task Resolve_ShouldAssociateBySubscriptionReference_WhenTheAsaasIdWasNotSaved()
    {
        var subscription = _ctx.SeedSubscription(status: AgentSubscriptionStatus.Pending, gatewayId: null);
        var first = SeedPurchase(subscription, paymentId: null);
        var remote = Payment("pay_first", AsaasPaymentStatus.PENDING, 990m, subscription: "sub_lost");
        remote.ExternalReference = $"agent-subscription:{subscription.AgentSubscriptionId}";
        _ctx.AsaasMock.Setup(a => a.GetPaymentAsync("pay_first", It.IsAny<CancellationToken>())).ReturnsAsync(remote);

        var resolved = await Sut.ResolveSubscriptionPurchaseAsync(AsaasWebhookEvents.PAYMENT_CREATED, remote, default);

        Assert.Same(first, resolved);
        Assert.Equal("sub_lost", subscription.GatewaySubscriptionId);
    }

    [Theory]
    [InlineData(AsaasPaymentStatus.REFUNDED, false)]
    [InlineData(AsaasPaymentStatus.PENDING, true)]
    public async Task Resolve_ShouldIgnoreReversedOrDeletedCharges(string status, bool deleted)
    {
        _ctx.SeedSubscription();
        var remote = Payment("pay_r", status, 990m, subscription: "sub_1");
        remote.Deleted = deleted;
        _ctx.AsaasMock.Setup(a => a.GetPaymentAsync("pay_r", It.IsAny<CancellationToken>())).ReturnsAsync(remote);

        Assert.Null(await Sut.ResolveSubscriptionPurchaseAsync(AsaasWebhookEvents.PAYMENT_CREATED, remote, default));
        Assert.Empty(_ctx.Purchases.Items);
    }

    [Fact]
    public async Task Resolve_ShouldReturnTheExistingPurchase()
    {
        var subscription = _ctx.SeedSubscription();
        var existing = SeedPurchase(subscription, PurchaseType.Renewal, paymentId: "pay_r");
        var remote = Payment("pay_r", AsaasPaymentStatus.PENDING, 990m, subscription: "sub_1");
        _ctx.AsaasMock.Setup(a => a.GetPaymentAsync("pay_r", It.IsAny<CancellationToken>())).ReturnsAsync(remote);

        Assert.Same(existing, await Sut.ResolveSubscriptionPurchaseAsync(AsaasWebhookEvents.PAYMENT_CREATED, remote, default));
        Assert.Single(_ctx.Purchases.Items);
    }

    // ---------- Fechamento e atraso ----------

    [Fact]
    public async Task OnPurchaseClosed_ShouldFailThePendingSubscription_AndDeleteItInTheAsaas()
    {
        var pending = _ctx.SeedSubscription(status: AgentSubscriptionStatus.Pending, gatewayId: "sub_p");
        var first = SeedPurchase(pending);

        await Sut.OnPurchaseClosedAsync(first, PurchasePaymentStatus.Refused, Now);

        Assert.Equal(AgentSubscriptionStatus.Failed, pending.Status);
        _ctx.AsaasMock.Verify(a => a.DeleteSubscriptionAsync("sub_p", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task OnPurchaseClosed_ShouldIgnoreRenewalsAndActiveSubscriptions()
    {
        var active = _ctx.SeedSubscription();

        await Sut.OnPurchaseClosedAsync(SeedPurchase(active, PurchaseType.Renewal), PurchasePaymentStatus.Canceled, Now);
        await Sut.OnPurchaseClosedAsync(SeedPurchase(active), PurchasePaymentStatus.Canceled, Now);

        Assert.Equal(AgentSubscriptionStatus.Active, active.Status);
        _ctx.AsaasMock.Verify(a => a.DeleteSubscriptionAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task OnRenewalOverdue_ShouldNotNotifyTwice_AndIgnoreCanceledSubscriptions()
    {
        var overdue = _ctx.SeedSubscription(status: AgentSubscriptionStatus.Overdue);
        Assert.True(await Sut.OnRenewalOverdueAsync(SeedPurchase(overdue, PurchaseType.Renewal), Payment(value: 990m), Now));

        var canceled = _ctx.SeedSubscription(status: AgentSubscriptionStatus.Canceled, gatewayId: "sub_c");
        Assert.False(await Sut.OnRenewalOverdueAsync(SeedPurchase(canceled, PurchaseType.Renewal), Payment(value: 990m), Now));

        _ctx.Emails.VerifyNoOtherCalls();
    }

    // ---------- Agendamento (downgrade) ----------

    [Fact]
    public async Task ScheduleChange_ShouldUpdateOnlyTheNextChargesInTheAsaas_AndStoreTheSchedule()
    {
        var subscription = _ctx.SeedSubscription(PlanKeys.Max);
        AsaasSubscriptionUpdateRequest? sent = null;
        _ctx.AsaasMock.Setup(a => a.UpdateSubscriptionAsync("sub_1", It.IsAny<AsaasSubscriptionUpdateRequest>(), It.IsAny<CancellationToken>()))
            .Callback<string, AsaasSubscriptionUpdateRequest, CancellationToken>((_, r, _) => sent = r)
            .ReturnsAsync(new AsaasSubscriptionInfo { Id = "sub_1" });

        await Sut.ScheduleChangeAsync(_ctx.Agent, subscription, _ctx.Plans.Find(PlanKeys.Business)!, BillingCycle.Monthly);

        Assert.Equal(990m, sent!.Value);
        Assert.Equal(AsaasCycle.MONTHLY, sent.Cycle);
        Assert.False(sent.UpdatePendingPayments);
        Assert.Equal(PlanKeys.Business, subscription.ScheduledPlanKey);
        Assert.Equal(BillingCycle.Monthly, subscription.ScheduledBillingCycle);
        Assert.Equal(PlanKeys.Max, subscription.PlanKey);
    }

    [Fact]
    public async Task ScheduleChange_ToTheCurrentPlan_ShouldClearTheSchedule()
    {
        var subscription = _ctx.SeedSubscription(PlanKeys.Max);
        subscription.ScheduledPlanKey = PlanKeys.Business;
        subscription.ScheduledBillingCycle = BillingCycle.Monthly;

        await Sut.ScheduleChangeAsync(_ctx.Agent, subscription, _ctx.Plans.Find(PlanKeys.Max)!, BillingCycle.Monthly);

        Assert.Null(subscription.ScheduledPlanKey);
        Assert.Null(subscription.ScheduledBillingCycle);
        _ctx.AsaasMock.Verify(a => a.UpdateSubscriptionAsync("sub_1",
            It.Is<AsaasSubscriptionUpdateRequest>(r => r.Value == 2500m), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ScheduleChange_ShouldDoNothing_WhenThereIsNothingToClear()
    {
        var subscription = _ctx.SeedSubscription(PlanKeys.Max);

        await Sut.ScheduleChangeAsync(_ctx.Agent, subscription, _ctx.Plans.Find(PlanKeys.Max)!, BillingCycle.Monthly);

        _ctx.AsaasMock.Verify(a => a.UpdateSubscriptionAsync(It.IsAny<string>(), It.IsAny<AsaasSubscriptionUpdateRequest>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Empty(_ctx.Subscriptions.Snapshots);
    }

    [Fact]
    public async Task ScheduleChange_ShouldThrowUnavailable_WhenPaymentIsDisabled()
    {
        _ctx.AsaasMock.SetupGet(a => a.IsConfigured).Returns(false);
        var subscription = _ctx.SeedSubscription(PlanKeys.Max);

        await Assert.ThrowsAsync<PaymentUnavailableException>(() =>
            Sut.ScheduleChangeAsync(_ctx.Agent, subscription, _ctx.Plans.Find(PlanKeys.Pro)!, BillingCycle.Monthly));
        Assert.Null(subscription.ScheduledPlanKey);
    }

    // ---------- Cancelamento ----------

    [Fact]
    public async Task Cancel_ShouldDeleteInTheAsaas_KeepThePlanUntilTheRenewal_AndEmailTheOwner()
    {
        var subscription = _ctx.SeedSubscription();
        subscription.ScheduledPlanKey = PlanKeys.Pro;
        subscription.NextDueDate = new DateOnly(2026, 12, 28);
        var open = SeedPurchase(subscription, PurchaseType.Renewal);

        await Sut.CancelAsync(_ctx.Agent, subscription, OwnerId);

        _ctx.AsaasMock.Verify(a => a.DeleteSubscriptionAsync("sub_1", It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal(AgentSubscriptionStatus.Canceled, subscription.Status);
        Assert.Equal(_ctx.Agent.PlanRenewsAt, subscription.EndsAt);
        Assert.Equal(Now, subscription.CanceledAt);
        Assert.Null(subscription.ScheduledPlanKey);
        Assert.Null(subscription.NextDueDate);
        Assert.Equal(PurchasePaymentStatus.Canceled, open.PaymentStatus);
        Assert.Equal(PlanKeys.Business, _ctx.Agent.PlanKey);
        _ctx.Emails.Verify(e => e.EnqueuePlanChanged(_ctx.Owner, _ctx.Agent, It.Is<AgentPurchase>(p => p.ToPlanKey == PlanKeys.Free),
            It.Is<PlanDefinition>(p => p.Key == PlanKeys.Business), It.Is<PlanDefinition>(p => p.Key == PlanKeys.Free),
            It.IsAny<IReadOnlyList<PlanFeature>>(), It.IsAny<IReadOnlyList<PlanFeature>>(), "Rodrigo",
            PaymentNotes.SubscriptionCanceled("Business", _ctx.Agent.PlanRenewsAt)), Times.Once);
    }

    [Fact]
    public async Task CancelForOwner_ShouldFailAPendingSubscription_WhenThereIsNoCurrentOne()
    {
        var pending = _ctx.SeedSubscription(PlanKeys.Max, status: AgentSubscriptionStatus.Pending, gatewayId: "sub_p");
        var first = SeedPurchase(pending, amount: 2500m);

        var info = await Sut.CancelForOwnerAsync(AgentId, OwnerId);

        Assert.Equal(AgentSubscriptionStatus.Failed, pending.Status);
        Assert.Equal(PurchasePaymentStatus.Canceled, first.PaymentStatus);
        Assert.Equal("none", info.Status);
        _ctx.AsaasMock.Verify(a => a.DeleteSubscriptionAsync("sub_p", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CancelForOwner_ShouldReturnTheCanceledSubscription()
    {
        _ctx.SeedSubscription();

        var info = await Sut.CancelForOwnerAsync(AgentId, OwnerId);

        Assert.Equal("canceled", info.Status);
        Assert.Equal(_ctx.Agent.PlanRenewsAt, info.EndsAt);
    }

    [Fact]
    public async Task CancelForOwner_ShouldRefuse_WithoutSubscription_OrForAMember()
    {
        var none = await Assert.ThrowsAsync<InvalidOperationException>(() => Sut.CancelForOwnerAsync(AgentId, OwnerId));
        Assert.Equal(SubscriptionService.NoSubscriptionMessage, none.Message);

        _ctx.SeedSubscription();
        await Assert.ThrowsAsync<AgentOwnerRequiredException>(() => Sut.CancelForOwnerAsync(AgentId, MemberId));
    }

    [Fact]
    public async Task Cancel_ShouldThrowUnavailable_WhenPaymentIsDisabled()
    {
        _ctx.AsaasMock.SetupGet(a => a.IsConfigured).Returns(false);
        var subscription = _ctx.SeedSubscription();

        await Assert.ThrowsAsync<PaymentUnavailableException>(() => Sut.CancelAsync(_ctx.Agent, subscription, OwnerId));
        Assert.Equal(AgentSubscriptionStatus.Active, subscription.Status);
    }

    // ---------- Troca de cartao ----------

    [Fact]
    public async Task UpdateCard_ShouldSendTheCard_StoreOnlyBrandAndLast4()
    {
        var subscription = _ctx.SeedSubscription();
        _ctx.WithRemoteSubscription();
        AsaasSubscriptionCreditCardRequest? sent = null;
        string? sentNumber = null;
        _ctx.AsaasMock.Setup(a => a.UpdateSubscriptionCreditCardAsync("sub_1", It.IsAny<AsaasSubscriptionCreditCardRequest>(), It.IsAny<CancellationToken>()))
            .Callback<string, AsaasSubscriptionCreditCardRequest, CancellationToken>((_, r, _) => { sent = r; sentNumber = r.CreditCard?.Number; })
            .ReturnsAsync(new AsaasSubscriptionInfo
            {
                Id = "sub_1", CreditCard = new AsaasCreditCardResult { CreditCardNumber = "8829", CreditCardBrand = "MASTERCARD" }
            });

        var card = await Sut.UpdateCardAsync(AgentId, OwnerId, TestCard(), TestHolder(), RemoteIp);

        Assert.Equal("8829", card.Last4);
        Assert.Equal("MASTERCARD", card.Brand);
        Assert.Equal("8829", subscription.CardLast4);
        Assert.Equal("MASTERCARD", subscription.CardBrand);
        Assert.Equal("5162306219378829", sentNumber);
        Assert.Equal(RemoteIp, sent!.RemoteIp);
        Assert.Null(sent.CreditCard);
        Assert.Null(sent.CreditCardHolderInfo);
    }

    [Fact]
    public async Task UpdateCard_ShouldUseTheTypedLast4_WhenTheAsaasDoesNotReturnIt()
    {
        _ctx.SeedSubscription();
        _ctx.WithRemoteSubscription();
        _ctx.AsaasMock.Setup(a => a.UpdateSubscriptionCreditCardAsync("sub_1", It.IsAny<AsaasSubscriptionCreditCardRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasSubscriptionInfo { Id = "sub_1" });

        var card = await Sut.UpdateCardAsync(AgentId, OwnerId, TestCard(), TestHolder(), RemoteIp);

        Assert.Equal("8829", card.Last4);
        Assert.Null(card.Brand);
    }

    [Fact]
    public async Task UpdateCard_ShouldThrow402_WhenTheCardIsRefused()
    {
        var subscription = _ctx.SeedSubscription();
        _ctx.WithRemoteSubscription();
        subscription.CardLast4 = "1234";
        _ctx.AsaasMock.Setup(a => a.UpdateSubscriptionCreditCardAsync(It.IsAny<string>(), It.IsAny<AsaasSubscriptionCreditCardRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AsaasException("Asaas: dados recusados.", HttpStatusCode.BadRequest, new[] { "invalid_creditCard" }));

        var ex = await Assert.ThrowsAsync<PaymentRefusedException>(() => Sut.UpdateCardAsync(AgentId, OwnerId, TestCard(), TestHolder(), RemoteIp));

        Assert.Null(ex.Checkout);
        Assert.Equal("1234", subscription.CardLast4);
    }

    [Fact]
    public async Task UpdateCard_ShouldThrowAFixedBadRequest_WhenTheAsaasRejectsTheData()
    {
        _ctx.SeedSubscription();
        _ctx.WithRemoteSubscription();
        _ctx.AsaasMock.Setup(a => a.UpdateSubscriptionCreditCardAsync(It.IsAny<string>(), It.IsAny<AsaasSubscriptionCreditCardRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AsaasException("Asaas: dados recusados.", HttpStatusCode.BadRequest, new[] { "invalid_postalCode" }));

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => Sut.UpdateCardAsync(AgentId, OwnerId, TestCard(), TestHolder(), RemoteIp));

        Assert.Equal(TokenCheckoutService.CardDataMessage, ex.Message);
    }

    [Fact]
    public async Task UpdateCard_ShouldRequireACardSubscription_AndTheOwner()
    {
        _ctx.SeedSubscription(method: PaymentMethod.Pix);

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => Sut.UpdateCardAsync(AgentId, OwnerId, TestCard(), TestHolder(), RemoteIp));
        Assert.Equal(SubscriptionService.NoCardSubscriptionMessage, ex.Message);
        await Assert.ThrowsAsync<AgentOwnerRequiredException>(() => Sut.UpdateCardAsync(AgentId, MemberId, TestCard(), TestHolder(), RemoteIp));
    }

    [Fact]
    public async Task UpdateCard_ShouldThrowUnavailable_WhenPaymentIsDisabled()
    {
        _ctx.AsaasMock.SetupGet(a => a.IsConfigured).Returns(false);
        _ctx.SeedSubscription();
        _ctx.WithRemoteSubscription();

        await Assert.ThrowsAsync<PaymentUnavailableException>(() => Sut.UpdateCardAsync(AgentId, OwnerId, TestCard(), TestHolder(), RemoteIp));
    }

    // ---------- Troca de cartao com o cartao salvo (feature 034, T024) ----------

    private const string NewToken = "tok_novo_9d1e3f5a-7b2c-4e8d-a6f0-2b4c6d8e0f11";
    private const string SavedToken = "tok_salvo_1f3e5d7c-9b0a-4c2e-8d6f-4a2c0e8b6d22";

    private (string? Token, string? Number, bool Holder, string? Ip) _cardSent;

    private void CardUpdateReturns(AsaasCreditCardResult? card = null) =>
        _ctx.AsaasMock.Setup(a => a.UpdateSubscriptionCreditCardAsync("sub_1", It.IsAny<AsaasSubscriptionCreditCardRequest>(), It.IsAny<CancellationToken>()))
            .Callback<string, AsaasSubscriptionCreditCardRequest, CancellationToken>((_, r, _) =>
                _cardSent = (r.CreditCardToken, r.CreditCard?.Number, r.CreditCardHolderInfo != null, r.RemoteIp))
            .ReturnsAsync(new AsaasSubscriptionInfo { Id = "sub_1", CreditCard = card });

    private void WithSavedCard()
    {
        _ctx.Owner.CpfCnpj = ValidCpf;
        _ctx.Owner.GatewayCustomerId = "cus_1";
        _ctx.SavedCardRepo.Setup(r => r.GetByUserAsync(OwnerId)).ReturnsAsync(new UserSavedCard
        {
            UserId = OwnerId, GatewayCustomerId = "cus_1", TokenEncrypted = "enc:" + SavedToken, Brand = "VISA", Last4 = "4242",
            CreatedAt = Now.AddDays(-2)
        });
    }

    [Fact]
    public async Task UpdateCard_WithSavedCard_ShouldSendTheToken_WithoutTheCard()
    {
        WithSavedCard();
        var subscription = _ctx.SeedSubscription();
        _ctx.WithRemoteSubscription();
        subscription.CardLast4 = "1111";
        CardUpdateReturns();

        var card = await Sut.UpdateCardAsync(AgentId, OwnerId, new SubscriptionCardUpdateInfo { UseSavedCard = true }, RemoteIp);

        Assert.Equal((SavedToken, (string?)null, false, RemoteIp), _cardSent);
        Assert.Equal("4242", card.Last4);
        Assert.Equal("VISA", card.Brand);
        Assert.Null(card.CardSaved);
        Assert.Null(card.CardSavedMessage);
        Assert.Equal("4242", subscription.CardLast4);
        Assert.Equal("VISA", subscription.CardBrand);
        _ctx.SavedCardRepo.Verify(r => r.UpsertAsync(It.IsAny<UserSavedCard>()), Times.Never);
    }

    [Fact]
    public async Task UpdateCard_WithSaveCard_ShouldSendTheNewToken_AndSaveTheCard()
    {
        _ctx.Owner.CpfCnpj = ValidCpf;
        _ctx.Owner.GatewayCustomerId = "cus_1";
        _ctx.SeedSubscription();
        _ctx.WithRemoteSubscription();
        _ctx.AsaasMock.Setup(a => a.TokenizeCreditCardAsync(It.IsAny<AsaasTokenizeRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasTokenizeResult { CreditCardToken = NewToken, CreditCardBrand = "MASTERCARD", CreditCardNumber = "8829" });
        UserSavedCard? saved = null;
        _ctx.SavedCardRepo.Setup(r => r.UpsertAsync(It.IsAny<UserSavedCard>()))
            .Callback<UserSavedCard>(c => saved = c).ReturnsAsync((UserSavedCard c) => c);
        CardUpdateReturns();

        var card = await Sut.UpdateCardAsync(AgentId, OwnerId,
            new SubscriptionCardUpdateInfo { CreditCard = TestCard(), CreditCardHolder = TestHolder(), SaveCard = true }, RemoteIp);

        Assert.Equal((NewToken, (string?)null, false, RemoteIp), _cardSent);
        Assert.Equal("8829", card.Last4);
        Assert.Equal("MASTERCARD", card.Brand);
        Assert.True(card.CardSaved);
        Assert.Equal(SavedCardService.CardSavedMessage, card.CardSavedMessage);
        Assert.Equal("enc:" + NewToken, saved!.TokenEncrypted);
        Assert.Equal("cus_1", saved.GatewayCustomerId);
    }

    [Fact]
    public async Task UpdateCard_WithSaveCard_ShouldUseTheOpenCard_AndAnswerNotSaved_WhenTheTokenizationFails()
    {
        _ctx.Owner.GatewayCustomerId = "cus_1";
        _ctx.SeedSubscription();
        _ctx.WithRemoteSubscription();
        _ctx.AsaasMock.Setup(a => a.TokenizeCreditCardAsync(It.IsAny<AsaasTokenizeRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AsaasException("Asaas: proibido.", HttpStatusCode.Forbidden, new[] { "invalid_action" }));
        CardUpdateReturns(new AsaasCreditCardResult { CreditCardNumber = "8829", CreditCardBrand = "MASTERCARD" });

        var card = await Sut.UpdateCardAsync(AgentId, OwnerId,
            new SubscriptionCardUpdateInfo { CreditCard = TestCard(), CreditCardHolder = TestHolder(), SaveCard = true }, RemoteIp);

        Assert.Equal(((string?)null, "5162306219378829", true, RemoteIp), _cardSent);
        Assert.False(card.CardSaved);
        Assert.Equal(SavedCardService.CardNotSavedMessage, card.CardSavedMessage);
        _ctx.SavedCardRepo.Verify(r => r.UpsertAsync(It.IsAny<UserSavedCard>()), Times.Never);
    }

    [Fact]
    public async Task UpdateCard_WithSavedCard_Refused_ShouldKeepTheCard_AndAnswerTheSavedCardMessage()
    {
        WithSavedCard();
        var subscription = _ctx.SeedSubscription();
        _ctx.WithRemoteSubscription();
        subscription.CardLast4 = "1111";
        _ctx.AsaasMock.Setup(a => a.UpdateSubscriptionCreditCardAsync(It.IsAny<string>(), It.IsAny<AsaasSubscriptionCreditCardRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AsaasException("Asaas: dados recusados.", HttpStatusCode.BadRequest, new[] { "invalid_creditCard" }));

        var ex = await Assert.ThrowsAsync<PaymentRefusedException>(() =>
            Sut.UpdateCardAsync(AgentId, OwnerId, new SubscriptionCardUpdateInfo { UseSavedCard = true }, RemoteIp));

        Assert.Equal("O cartão salvo foi recusado. Use outro cartão.", ex.Message);
        Assert.Null(ex.Checkout);
        Assert.Equal("1111", subscription.CardLast4);
        _ctx.SavedCardRepo.Verify(r => r.DeleteByUserAsync(It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task UpdateCard_WithSaveCard_Refused_ShouldNotSaveTheCard()
    {
        _ctx.Owner.GatewayCustomerId = "cus_1";
        _ctx.SeedSubscription();
        _ctx.WithRemoteSubscription();
        _ctx.AsaasMock.Setup(a => a.TokenizeCreditCardAsync(It.IsAny<AsaasTokenizeRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasTokenizeResult { CreditCardToken = NewToken, CreditCardBrand = "MASTERCARD", CreditCardNumber = "8829" });
        _ctx.AsaasMock.Setup(a => a.UpdateSubscriptionCreditCardAsync(It.IsAny<string>(), It.IsAny<AsaasSubscriptionCreditCardRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AsaasException("Asaas: dados recusados.", HttpStatusCode.BadRequest, new[] { "invalid_creditCard" }));

        var ex = await Assert.ThrowsAsync<PaymentRefusedException>(() => Sut.UpdateCardAsync(AgentId, OwnerId,
            new SubscriptionCardUpdateInfo { CreditCard = TestCard(), CreditCardHolder = TestHolder(), SaveCard = true }, RemoteIp));

        Assert.Equal(PaymentRefusedException.DefaultMessage, ex.Message);
        _ctx.SavedCardRepo.Verify(r => r.UpsertAsync(It.IsAny<UserSavedCard>()), Times.Never);
    }

    [Fact]
    public async Task UpdateCard_WithSavedCard_ShouldThrowUnavailable_WithoutCallingTheAsaas_WhenThereIsNone()
    {
        _ctx.Owner.GatewayCustomerId = "cus_1";
        _ctx.SeedSubscription();
        _ctx.WithRemoteSubscription();

        await Assert.ThrowsAsync<SavedCardUnavailableException>(() =>
            Sut.UpdateCardAsync(AgentId, OwnerId, new SubscriptionCardUpdateInfo { UseSavedCard = true }, RemoteIp));

        _ctx.AsaasMock.Verify(a => a.UpdateSubscriptionCreditCardAsync(It.IsAny<string>(), It.IsAny<AsaasSubscriptionCreditCardRequest>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateCard_ShouldRefuseTheSavedCard_TogetherWithCardData()
    {
        _ctx.SeedSubscription();
        _ctx.WithRemoteSubscription();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => Sut.UpdateCardAsync(AgentId, OwnerId,
            new SubscriptionCardUpdateInfo { CreditCard = TestCard(), CreditCardHolder = TestHolder(), UseSavedCard = true }, RemoteIp));

        Assert.Equal(SavedCardService.SavedCardWithCardDataMessage, ex.Message);
    }

    // ---------- Troca de cartao com o cliente da assinatura divergente (research R10) ----------

    [Fact]
    public async Task UpdateCard_WithSavedCard_ShouldRefuse_WhenTheSavedCardIsOfAnotherCustomer_WithoutDeletingIt()
    {
        WithSavedCard(); // cartao salvo do cus_1 (cliente atual)
        _ctx.SeedSubscription();
        _ctx.WithRemoteSubscription(customer: "cus_old"); // assinatura feita com o cliente anterior

        var ex = await Assert.ThrowsAsync<SavedCardUnavailableException>(() =>
            Sut.UpdateCardAsync(AgentId, OwnerId, new SubscriptionCardUpdateInfo { UseSavedCard = true }, RemoteIp));

        Assert.Equal("O cartão salvo é de outro cadastro de pagador. Use outro cartão.", ex.Message);
        Assert.Equal(SavedCardService.SavedCardOtherCustomerMessage, ex.Message);
        _ctx.SavedCardRepo.Verify(r => r.DeleteByUserAsync(It.IsAny<long>()), Times.Never);
        _ctx.AsaasMock.Verify(a => a.UpdateSubscriptionCreditCardAsync(It.IsAny<string>(), It.IsAny<AsaasSubscriptionCreditCardRequest>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("cus_1")]  // cliente atual diferente do da assinatura
    [InlineData(null)]     // sem cliente atual
    public async Task UpdateCard_WithSaveCard_ShouldTokenizeWithTheSubscriptionCustomer_AndNotSave_WhenItIsNotTheCurrentOne(string? current)
    {
        _ctx.Owner.GatewayCustomerId = current;
        var subscription = _ctx.SeedSubscription();
        _ctx.WithRemoteSubscription(customer: "cus_old");
        string? tokenizedFor = null;
        _ctx.AsaasMock.Setup(a => a.TokenizeCreditCardAsync(It.IsAny<AsaasTokenizeRequest>(), It.IsAny<CancellationToken>()))
            .Callback<AsaasTokenizeRequest, CancellationToken>((r, _) => tokenizedFor = r.Customer)
            .ReturnsAsync(new AsaasTokenizeResult { CreditCardToken = NewToken, CreditCardBrand = "MASTERCARD", CreditCardNumber = "8829" });
        CardUpdateReturns();

        var card = await Sut.UpdateCardAsync(AgentId, OwnerId,
            new SubscriptionCardUpdateInfo { CreditCard = TestCard(), CreditCardHolder = TestHolder(), SaveCard = true }, RemoteIp);

        Assert.Equal("cus_old", tokenizedFor);
        Assert.Equal((NewToken, (string?)null, false, RemoteIp), _cardSent);
        Assert.Equal("8829", card.Last4);
        Assert.Equal("8829", subscription.CardLast4);
        Assert.False(card.CardSaved);
        Assert.Equal(SavedCardService.CardNotSavedMessage, card.CardSavedMessage);
        _ctx.SavedCardRepo.Verify(r => r.UpsertAsync(It.IsAny<UserSavedCard>()), Times.Never);
    }

    [Fact]
    public async Task UpdateCard_WithSavedCard_ShouldUseIt_WhenItIsOfTheSubscriptionCustomer()
    {
        WithSavedCard();
        _ctx.SeedSubscription();
        _ctx.WithRemoteSubscription(customer: "cus_1");
        CardUpdateReturns();

        var card = await Sut.UpdateCardAsync(AgentId, OwnerId, new SubscriptionCardUpdateInfo { UseSavedCard = true }, RemoteIp);

        Assert.Equal(SavedToken, _cardSent.Token);
        Assert.Equal("4242", card.Last4);
    }

    [Fact]
    public async Task UpdateCard_ShouldThrowUnavailable_WhenTheSubscriptionCannotBeReadInTheAsaas()
    {
        _ctx.SeedSubscription();
        _ctx.AsaasMock.Setup(a => a.GetSubscriptionAsync("sub_1", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AsaasException("Asaas: HTTP 500.", HttpStatusCode.InternalServerError));

        await Assert.ThrowsAsync<PaymentUnavailableException>(() => Sut.UpdateCardAsync(AgentId, OwnerId, TestCard(), TestHolder(), RemoteIp));
    }

    // ---------- Rotina diaria ----------

    [Fact]
    public async Task ProcessOverdue_ShouldWaitBeforeTheSecondNotice()
    {
        var subscription = _ctx.SeedSubscription(status: AgentSubscriptionStatus.Overdue);
        subscription.OverdueSince = new DateOnly(2026, 12, 6);
        subscription.OverdueNotices = 1;

        Assert.False(await Sut.ProcessOverdueAsync(subscription));
        _ctx.Emails.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ProcessOverdue_ShouldSendTheSecondNotice_AfterThreeDays_Once()
    {
        // Feature 033: conta congelada desde 05/12 00:00 de Brasilia (o plano venceu em 04/12).
        _ctx.Agent.PlanRenewsAt = new DateTime(2026, 12, 5, 3, 0, 0, DateTimeKind.Utc);
        var subscription = _ctx.SeedSubscription(status: AgentSubscriptionStatus.Overdue);
        subscription.OverdueSince = new DateOnly(2026, 12, 5);
        subscription.OverdueNotices = 1;
        SeedPurchase(subscription, PurchaseType.Renewal, amount: 990m);

        Assert.True(await Sut.ProcessOverdueAsync(subscription));
        Assert.False(await Sut.ProcessOverdueAsync(subscription));

        Assert.Equal(2, subscription.OverdueNotices);
        Assert.Equal(AgentSubscriptionStatus.Overdue, subscription.Status);
        _ctx.Emails.Verify(e => e.EnqueuePaymentOverdue(_ctx.Owner, _ctx.Agent, "Business", It.IsAny<decimal>(), BillingCycle.Monthly,
            new DateOnly(2026, 12, 4)), Times.Once);
    }

    [Fact]
    public async Task ProcessOverdue_ShouldKeepTheAgentFrozen_InsteadOfMovingToFree()
    {
        _ctx.Agent.PlanRenewsAt = new DateTime(2026, 12, 1, 3, 0, 0, DateTimeKind.Utc);
        var subscription = _ctx.SeedSubscription(status: AgentSubscriptionStatus.Overdue);
        subscription.OverdueSince = new DateOnly(2026, 12, 1);
        subscription.OverdueNotices = 2;
        var open = SeedPurchase(subscription, PurchaseType.Renewal);

        await Sut.ProcessOverdueAsync(subscription);

        // Feature 033: sem queda para o Gratuito; a cobranca segue aberta e o plano continua, congelado.
        Assert.Equal(AgentSubscriptionStatus.Overdue, subscription.Status);
        Assert.Equal(PurchasePaymentStatus.Pending, open.PaymentStatus);
        Assert.Equal(PlanKeys.Business, _ctx.Agent.PlanKey);
        _ctx.AsaasMock.Verify(a => a.DeleteSubscriptionAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ProcessOverdue_ShouldIgnoreSubscriptionsThatAreNotOverdue()
    {
        Assert.False(await Sut.ProcessOverdueAsync(_ctx.SeedSubscription()));
    }

    [Fact]
    public async Task ProcessCanceledEnding_ShouldMoveToFree_WhenThePaidPeriodEnded()
    {
        var subscription = _ctx.SeedSubscription(status: AgentSubscriptionStatus.Canceled);
        subscription.EndsAt = Now.AddMinutes(-1);

        Assert.True(await Sut.ProcessCanceledEndingAsync(subscription));

        Assert.Null(subscription.EndsAt);
        Assert.Equal(PlanKeys.Free, _ctx.Agent.PlanKey);
        _ctx.Emails.Verify(e => e.EnqueuePlanExpired(_ctx.Owner, _ctx.Agent, "Business", PlanExpiredReason.SubscriptionCanceled), Times.Once);
    }

    [Fact]
    public async Task ProcessCanceledEnding_ShouldOnlyClose_WhenAnotherSubscriptionIsActive()
    {
        var canceled = _ctx.SeedSubscription(status: AgentSubscriptionStatus.Canceled, gatewayId: "sub_c");
        canceled.EndsAt = Now.AddMinutes(-1);
        _ctx.SeedSubscription(PlanKeys.Max, gatewayId: "sub_new");

        Assert.False(await Sut.ProcessCanceledEndingAsync(canceled));

        Assert.Null(canceled.EndsAt);
        Assert.Equal(PlanKeys.Business, _ctx.Agent.PlanKey);
        _ctx.Emails.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ProcessCanceledEnding_ShouldWait_UntilTheEnd()
    {
        var subscription = _ctx.SeedSubscription(status: AgentSubscriptionStatus.Canceled);
        subscription.EndsAt = Now.AddDays(1);

        Assert.False(await Sut.ProcessCanceledEndingAsync(subscription));
        Assert.Equal(PlanKeys.Business, _ctx.Agent.PlanKey);
    }

    [Fact]
    public async Task ProcessWithoutSubscription_ShouldInviteSevenDaysBefore()
    {
        _ctx.Agent.PlanRenewsAt = Now.AddDays(7);

        Assert.True(await Sut.ProcessWithoutSubscriptionAsync(AgentId));

        _ctx.Emails.Verify(e => e.EnqueueSubscriptionRequired(_ctx.Owner, _ctx.Agent, "Business", _ctx.Agent.PlanRenewsAt), Times.Once);
        Assert.Equal(PlanKeys.Business, _ctx.Agent.PlanKey);
    }

    [Theory]
    [InlineData(6)]
    [InlineData(8)]
    public async Task ProcessWithoutSubscription_ShouldNotInviteOnOtherDays(int days)
    {
        _ctx.Agent.PlanRenewsAt = Now.AddDays(days);

        Assert.False(await Sut.ProcessWithoutSubscriptionAsync(AgentId));
        _ctx.Emails.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ProcessWithoutSubscription_ShouldMoveToFree_AtTheEndOfThePeriod()
    {
        _ctx.Agent.PlanRenewsAt = Now.AddMinutes(-5);

        Assert.True(await Sut.ProcessWithoutSubscriptionAsync(AgentId));

        Assert.Equal(PlanKeys.Free, _ctx.Agent.PlanKey);
        _ctx.Emails.Verify(e => e.EnqueuePlanExpired(_ctx.Owner, _ctx.Agent, "Business", PlanExpiredReason.NoSubscription), Times.Once);
    }

    [Fact]
    public async Task ProcessWithoutSubscription_ShouldSkipFreeAgents_AndAgentsWithSubscription()
    {
        _ctx.Agent.PlanRenewsAt = Now.AddMinutes(-5);
        _ctx.SeedSubscription();
        Assert.False(await Sut.ProcessWithoutSubscriptionAsync(AgentId));

        _ctx.Subscriptions.Items.Clear();
        _ctx.Agent.PlanKey = PlanKeys.Free;
        Assert.False(await Sut.ProcessWithoutSubscriptionAsync(AgentId));
        _ctx.Emails.VerifyNoOtherCalls();
    }

    // ---------- Feature 033 (T037): periodo de 30 dias, lotes, nextDueDate no Asaas e congelamento ----------

    private static DateTime Midnight(int year, int month, int day) => new(year, month, day, 3, 0, 0, DateTimeKind.Utc);

    private void VerifyRepositioned(string gatewayId, string nextDueDate, Times times) =>
        _ctx.AsaasMock.Verify(a => a.UpdateSubscriptionAsync(gatewayId,
            It.Is<AsaasSubscriptionUpdateRequest>(r => r.NextDueDate == nextDueDate && r.UpdatePendingPayments == true
                && r.Value == null && r.Cycle == null && r.BillingType == null),
            It.IsAny<CancellationToken>()), times);

    [Fact]
    public async Task OnRenewalPaid_OnTime_ShouldGlueThePeriod_AndScheduleTheNewLotAtTheEndOfTheCoverage()
    {
        // Vence em 09/12 (cobertura ate 10/12 00:00); renovado hoje (08/12): S = 09/12, V = 08/01.
        _ctx.Agent.PlanRenewsAt = Midnight(2026, 12, 10);
        var subscription = _ctx.SeedSubscription();
        var renewal = SeedPurchase(subscription, PurchaseType.Renewal);

        await Sut.OnRenewalPaidAsync(renewal, _ctx.Agent, Payment("pay_200", value: 990m, dueDate: "2026-12-09"), Now);

        Assert.Equal(Midnight(2026, 12, 9), _ctx.Agent.PlanStartedAt);
        Assert.Equal(Midnight(2027, 1, 9), _ctx.Agent.PlanRenewsAt);
        Assert.Equal(new DateOnly(2027, 1, 8), subscription.NextDueDate);
        var lot = Assert.Single(_ctx.TokenLotRepo.Items);
        Assert.Equal(TokenLotSource.Plan, lot.Source);
        Assert.Equal(renewal.AgentPurchaseId, lot.AgentPurchaseId);
        Assert.Equal(3_000_000, lot.TokensGranted);
        Assert.Equal(Midnight(2026, 12, 10), lot.StartsAt);
        Assert.Equal(Midnight(2027, 1, 9), lot.ExpiresAt);
        Assert.Equal(TokenLotEnumNames.Scheduled, lot.StatusAt(Now));
    }

    [Fact]
    public async Task OnRenewalPaid_Late_ShouldStartOnTheConfirmation_AndUnfreeze()
    {
        // Venceu em 04/12 (congelado desde 05/12 00:00); pago hoje, 08/12: S = 08/12, V = 07/01.
        _ctx.Agent.PlanRenewsAt = Midnight(2026, 12, 5);
        var subscription = _ctx.SeedSubscription(status: AgentSubscriptionStatus.Overdue);
        subscription.OverdueSince = new DateOnly(2026, 12, 4);
        subscription.OverdueNotices = 2;
        var renewal = SeedPurchase(subscription, PurchaseType.Renewal);
        Assert.True((await _ctx.Freeze.GetAsync(_ctx.Agent)).Frozen);

        await Sut.OnRenewalPaidAsync(renewal, _ctx.Agent, Payment("pay_200", value: 990m, dueDate: "2026-12-04"), Now);

        Assert.Equal(Midnight(2026, 12, 8), _ctx.Agent.PlanStartedAt);
        Assert.Equal(Midnight(2027, 1, 8), _ctx.Agent.PlanRenewsAt);
        Assert.Equal(new DateOnly(2027, 1, 7), subscription.NextDueDate);
        Assert.Equal(AgentSubscriptionStatus.Active, subscription.Status);
        Assert.Equal(0, subscription.OverdueNotices);
        var lot = Assert.Single(_ctx.TokenLotRepo.Items);
        Assert.Equal(Midnight(2026, 12, 8), lot.StartsAt);
        Assert.Equal(TokenLotEnumNames.Active, lot.StatusAt(Now));
        Assert.False((await _ctx.Freeze.GetAsync(_ctx.Agent)).Frozen);
    }

    [Fact]
    public async Task OnRenewalPaid_Annual_ShouldCreateTwelveLots_AndDueIn360Days()
    {
        _ctx.Agent.BillingCycle = BillingCycle.Annual;
        _ctx.Agent.PlanRenewsAt = Midnight(2026, 12, 5);
        var subscription = _ctx.SeedSubscription(cycle: BillingCycle.Annual);
        var renewal = SeedPurchase(subscription, PurchaseType.Renewal, amount: subscription.Value);
        renewal.BillingCycle = BillingCycle.Annual;

        await Sut.OnRenewalPaidAsync(renewal, _ctx.Agent, Payment("pay_200", value: subscription.Value), Now);

        // 08/12/2026 + 360 = 03/12/2027.
        Assert.Equal(new DateOnly(2027, 12, 3), subscription.NextDueDate);
        Assert.Equal(Midnight(2027, 12, 4), _ctx.Agent.PlanRenewsAt);
        Assert.Equal(12, _ctx.TokenLotRepo.Items.Count);
        Assert.All(_ctx.TokenLotRepo.Items, l => Assert.Equal(renewal.AgentPurchaseId, l.AgentPurchaseId));
        Assert.Single(_ctx.TokenLotRepo.Items, l => l.StatusAt(Now) == TokenLotEnumNames.Active);
    }

    [Fact]
    public async Task OnRenewalPaid_FromMonthlyToAnnual_ShouldReplaceTheMonthlyLots()
    {
        _ctx.Agent.PlanRenewsAt = Midnight(2026, 12, 20);
        var old = new AgentTokenLot
        {
            AgentId = AgentId, Source = TokenLotSource.Plan, AgentPurchaseId = 1, TokensGranted = 3_000_000,
            StartsAt = Midnight(2026, 11, 20), ExpiresAt = Midnight(2026, 12, 20), CreatedAt = Midnight(2026, 11, 20)
        };
        _ctx.TokenLotRepo.Items.Add(old);
        var subscription = _ctx.SeedSubscription();
        subscription.ScheduledPlanKey = PlanKeys.Business;
        subscription.ScheduledBillingCycle = BillingCycle.Annual;
        var renewal = SeedPurchase(subscription, PurchaseType.Renewal, amount: 9504m);
        renewal.BillingCycle = BillingCycle.Annual;

        await Sut.OnRenewalPaidAsync(renewal, _ctx.Agent, Payment("pay_200", value: 9504m), Now);

        // Troca para o anual: comeca na confirmacao (08/12) e substitui o lote mensal.
        Assert.Equal(TokenLotRevokeReason.Replaced, old.RevokeReason);
        Assert.Equal(Midnight(2026, 12, 8), _ctx.Agent.PlanStartedAt);
        Assert.Equal(BillingCycle.Annual, _ctx.Agent.BillingCycle);
        Assert.Equal(12, _ctx.TokenLotRepo.Items.Count(l => l.AgentPurchaseId == renewal.AgentPurchaseId));
    }

    [Fact]
    public async Task AfterSubscriptionPurchasePaid_ShouldMoveTheNextChargeToTheDueDate_WithUpdatePendingPayments()
    {
        var subscription = _ctx.SeedSubscription();
        subscription.NextDueDate = new DateOnly(2027, 1, 7);
        var renewal = SeedPurchase(subscription, PurchaseType.Renewal);

        await Sut.AfterSubscriptionPurchasePaidAsync(renewal, _ctx.Agent, Now);

        VerifyRepositioned("sub_1", "2027-01-07", Times.Once());
    }

    [Fact]
    public async Task AfterSubscriptionPurchasePaid_ShouldNotThrow_WhenTheAsaasRefusesTheReposition()
    {
        var subscription = _ctx.SeedSubscription();
        subscription.NextDueDate = new DateOnly(2027, 1, 7);
        var renewal = SeedPurchase(subscription, PurchaseType.Renewal);
        _ctx.AsaasMock.Setup(a => a.UpdateSubscriptionAsync(It.IsAny<string>(), It.IsAny<AsaasSubscriptionUpdateRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AsaasException("Asaas: HTTP 500.", HttpStatusCode.InternalServerError));

        var ex = await Record.ExceptionAsync(() => Sut.AfterSubscriptionPurchasePaidAsync(renewal, _ctx.Agent, Now));

        Assert.Null(ex);
        Assert.Equal(AgentSubscriptionStatus.Active, subscription.Status);
        Assert.Equal(new DateOnly(2027, 1, 7), subscription.NextDueDate);
        Assert.Contains(_ctx.Logs.Entries, e => e.Level == Microsoft.Extensions.Logging.LogLevel.Warning && e.Text.Contains("nao reposicionada"));
        // O email da renovacao ainda sai.
        _ctx.Emails.Verify(e => e.EnqueuePlanChanged(_ctx.Owner, _ctx.Agent, renewal, It.IsAny<PlanDefinition>(), It.IsAny<PlanDefinition>(),
            It.IsAny<IReadOnlyList<PlanFeature>>(), It.IsAny<IReadOnlyList<PlanFeature>>(), It.IsAny<string>(), It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task TryRepositionNextDueDate_ShouldSkip_WithoutDateId_OrKey()
    {
        var withoutDate = _ctx.SeedSubscription();
        var withoutId = _ctx.SeedSubscription(gatewayId: null);
        withoutId.NextDueDate = new DateOnly(2027, 1, 7);

        Assert.False(await Sut.TryRepositionNextDueDateAsync(withoutDate));
        Assert.False(await Sut.TryRepositionNextDueDateAsync(withoutId));

        _ctx.AsaasMock.SetupGet(a => a.IsConfigured).Returns(false);
        var configuredOff = _ctx.SeedSubscription(gatewayId: "sub_x");
        configuredOff.NextDueDate = new DateOnly(2027, 1, 7);
        Assert.False(await Sut.TryRepositionNextDueDateAsync(configuredOff));

        _ctx.AsaasMock.Verify(a => a.UpdateSubscriptionAsync(It.IsAny<string>(), It.IsAny<AsaasSubscriptionUpdateRequest>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task TryRepositionNextDueDate_ShouldReturnTrue_WhenTheAsaasAccepts()
    {
        var subscription = _ctx.SeedSubscription();
        subscription.NextDueDate = new DateOnly(2027, 2, 11);

        Assert.True(await Sut.TryRepositionNextDueDateAsync(subscription));

        VerifyRepositioned("sub_1", "2027-02-11", Times.Once());
    }

    [Fact]
    public async Task OnRenewalOverdue_BeforeTheEndOfThePeriod_ShouldOnlyMarkOverdue_WithoutNotice()
    {
        // O Asaas avisou o atraso, mas o periodo pago ainda vale (PlanRenewsAt = Now + 20 dias).
        var subscription = _ctx.SeedSubscription();

        Assert.True(await Sut.OnRenewalOverdueAsync(SeedPurchase(subscription, PurchaseType.Renewal), Payment(value: 990m, dueDate: "2026-12-07"), Now));

        Assert.Equal(AgentSubscriptionStatus.Overdue, subscription.Status);
        Assert.Equal(new DateOnly(2026, 12, 7), subscription.OverdueSince);
        Assert.Equal(0, subscription.OverdueNotices);
        Assert.Equal(PlanKeys.Business, _ctx.Agent.PlanKey);
        _ctx.Emails.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task OnRenewalOverdue_WithThePeriodOver_ShouldNotifyTheFreeze_WithoutMovingToFree()
    {
        _ctx.Agent.PlanRenewsAt = Midnight(2026, 12, 8);
        var subscription = _ctx.SeedSubscription();

        Assert.True(await Sut.OnRenewalOverdueAsync(SeedPurchase(subscription, PurchaseType.Renewal), Payment(value: 990m, dueDate: "2026-12-07"), Now));

        Assert.Equal(1, subscription.OverdueNotices);
        Assert.Equal(PlanKeys.Business, _ctx.Agent.PlanKey);
        _ctx.Emails.Verify(e => e.EnqueuePaymentOverdue(_ctx.Owner, _ctx.Agent, "Business", 990m, BillingCycle.Monthly,
            new DateOnly(2026, 12, 7)), Times.Once);
        _ctx.Emails.Verify(e => e.EnqueuePlanExpired(It.IsAny<User>(), It.IsAny<Agent>(), It.IsAny<string>(), It.IsAny<PlanExpiredReason>()),
            Times.Never);
    }

    [Fact]
    public async Task ProcessOverdue_ShouldSendTheFirstNotice_WhenItFreezes()
    {
        _ctx.Agent.PlanRenewsAt = Midnight(2026, 12, 8);
        var subscription = _ctx.SeedSubscription(status: AgentSubscriptionStatus.Overdue);
        subscription.OverdueSince = new DateOnly(2026, 12, 7);

        Assert.True(await Sut.ProcessOverdueAsync(subscription));
        Assert.False(await Sut.ProcessOverdueAsync(subscription));

        Assert.Equal(1, subscription.OverdueNotices);
        Assert.Equal(PlanKeys.Business, _ctx.Agent.PlanKey);
        _ctx.Emails.Verify(e => e.EnqueuePaymentOverdue(_ctx.Owner, _ctx.Agent, "Business", It.IsAny<decimal>(), BillingCycle.Monthly,
            new DateOnly(2026, 12, 7)), Times.Once);
    }

    [Fact]
    public async Task ProcessOverdue_ShouldWait_WhileThePaidPeriodLasts()
    {
        var subscription = _ctx.SeedSubscription(status: AgentSubscriptionStatus.Overdue);
        subscription.OverdueSince = new DateOnly(2026, 11, 20);

        Assert.False(await Sut.ProcessOverdueAsync(subscription));

        Assert.Equal(0, subscription.OverdueNotices);
        _ctx.Emails.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ProcessOverdue_ShouldNeverMoveToFree_EvenLongAfterTheFreeze()
    {
        _ctx.Agent.PlanRenewsAt = Midnight(2026, 9, 1);
        var subscription = _ctx.SeedSubscription(status: AgentSubscriptionStatus.Overdue);
        subscription.OverdueSince = new DateOnly(2026, 8, 31);
        subscription.OverdueNotices = 2;

        Assert.False(await Sut.ProcessOverdueAsync(subscription));

        Assert.Equal(PlanKeys.Business, _ctx.Agent.PlanKey);
        Assert.Equal(AgentSubscriptionStatus.Overdue, subscription.Status);
        _ctx.PlanChanges.Verify(r => r.AddAsync(It.IsAny<AgentPlanChange>()), Times.Never);
    }

    [Fact]
    public async Task Cancel_WhileFrozen_ShouldMoveToFreeAtOnce()
    {
        _ctx.Agent.PlanRenewsAt = Midnight(2026, 12, 5);
        var subscription = _ctx.SeedSubscription(status: AgentSubscriptionStatus.Overdue);
        var open = SeedPurchase(subscription, PurchaseType.Renewal);

        await Sut.CancelAsync(_ctx.Agent, subscription, OwnerId);

        _ctx.AsaasMock.Verify(a => a.DeleteSubscriptionAsync("sub_1", It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal(PlanKeys.Free, _ctx.Agent.PlanKey);
        Assert.Equal(AgentSubscriptionStatus.Canceled, subscription.Status);
        Assert.Null(subscription.EndsAt);
        Assert.Equal(Now, subscription.CanceledAt);
        Assert.Equal(PurchasePaymentStatus.Canceled, open.PaymentStatus);
        Assert.False((await _ctx.Freeze.GetAsync(_ctx.Agent)).Frozen);
        _ctx.Emails.Verify(e => e.EnqueuePlanExpired(_ctx.Owner, _ctx.Agent, "Business", PlanExpiredReason.SubscriptionCanceled), Times.Once);
        _ctx.UnitOfWork.Verify(u => u.ExecuteInTransactionAsync(It.IsAny<Func<Task>>()), Times.AtLeastOnce);
        // Ja processada: a rotina de fim de assinatura nao a pega de novo.
        Assert.False(await Sut.ProcessCanceledEndingAsync(subscription));
    }

    [Fact]
    public async Task CancelForOwner_WhileFrozen_ShouldReturnNoSubscription_AndLeaveTheAgentOnFree()
    {
        _ctx.Agent.PlanRenewsAt = Midnight(2026, 12, 5);
        _ctx.SeedSubscription();

        var info = await Sut.CancelForOwnerAsync(AgentId, OwnerId);

        Assert.Equal(PlanKeys.Free, _ctx.Agent.PlanKey);
        Assert.False(info.Frozen);
        Assert.NotEqual("active", info.Status);
    }

    [Fact]
    public async Task GetInfo_ShouldReportFrozen_AfterTheEndOfThePeriod()
    {
        _ctx.Agent.PlanRenewsAt = Midnight(2026, 12, 5);
        var subscription = _ctx.SeedSubscription(status: AgentSubscriptionStatus.Overdue);
        subscription.OverdueSince = new DateOnly(2026, 12, 4);

        var info = await Sut.GetInfoAsync(AgentId, OwnerId);

        Assert.True(info.Frozen);
        Assert.Equal("overdue", info.Status);
    }

    // ---------- Feature 035 (T025/T026): upgrade com credito e downgrade so no fim do periodo ----------

    // Periodo mensal do Business pago em 28/11: V = 28/12, cobertura ate 29/12 00:00 de Brasilia.
    private static readonly DateTime PeriodStart = Midnight(2026, 11, 28);
    private static readonly DateTime PeriodEnd = Midnight(2026, 12, 29);

    /// <summary>
    /// Business em vigor (compra paga e lote do plano) com o downgrade para o Pro agendado na assinatura e a renovacao do
    /// Pro (490) aguardando pagamento.
    /// </summary>
    private (AgentSubscription Subscription, AgentTokenLot OldLot, AgentPurchase Renewal) DowngradeScheduled(
        BillingCycle currentCycle = BillingCycle.Monthly, string toPlan = PlanKeys.Pro, BillingCycle toCycle = BillingCycle.Monthly,
        decimal amount = 490m)
    {
        _ctx.Agent.BillingCycle = currentCycle;
        _ctx.Agent.PlanStartedAt = PeriodStart;
        _ctx.Agent.PlanRenewsAt = PeriodEnd;
        var subscription = _ctx.SeedSubscription(PlanKeys.Business, currentCycle);
        subscription.ScheduledPlanKey = toPlan;
        subscription.ScheduledBillingCycle = toCycle;
        var paid = SeedPurchase(subscription, PurchaseType.Upgrade, PurchasePaymentStatus.Paid, "pay_old", subscription.Value);
        paid.AppliedAt = PeriodStart;
        _ctx.Purchases.Applied.Add(paid.AgentPurchaseId);
        var oldLot = new AgentTokenLot
        {
            AgentId = AgentId, Source = TokenLotSource.Plan, AgentPurchaseId = paid.AgentPurchaseId, PlanKey = PlanKeys.Business,
            TokensGranted = 3_000_000, TokensUsed = 1_000_000, StartsAt = PeriodStart, ExpiresAt = PeriodEnd, CreatedAt = PeriodStart
        };
        _ctx.TokenLotRepo.Items.Add(oldLot);
        var renewal = SeedPurchase(subscription, PurchaseType.Renewal, amount: amount, toPlan: toPlan);
        renewal.FromPlanKey = PlanKeys.Business;
        renewal.BillingCycle = toCycle;
        return (subscription, oldLot, renewal);
    }

    private static AsaasPaymentInfo RenewalPayment(decimal value = 490m) =>
        Payment("pay_200", AsaasPaymentStatus.CONFIRMED, value, AsaasBillingType.CREDIT_CARD, "sub_1", "2026-12-28");

    private void VerifyNoAsaasUpdate() =>
        _ctx.AsaasMock.Verify(a => a.UpdateSubscriptionAsync(It.IsAny<string>(), It.IsAny<AsaasSubscriptionUpdateRequest>(), It.IsAny<CancellationToken>()),
            Times.Never);

    [Fact]
    public async Task DowngradeRenewal_PaidBeforeTheDueDate_ShouldNotApply_AndRecordApplyAt()
    {
        var (subscription, oldLot, renewal) = DowngradeScheduled();

        var outcome = await _ctx.Apply.ApplyAsync(renewal, RenewalPayment());

        Assert.Equal(PaymentEventOutcomes.Applied, outcome);
        Assert.Equal(PurchasePaymentStatus.Paid, renewal.PaymentStatus);
        Assert.Equal(Now, renewal.PaidAt);
        Assert.Null(renewal.AppliedAt);
        Assert.Equal(PeriodEnd, renewal.ApplyAt);
        Assert.True(renewal.IsAwaitingApply);
        Assert.DoesNotContain(renewal.AgentPurchaseId, _ctx.Purchases.Applied);
        // O Business continua com tudo ate o fim do periodo pago.
        Assert.Equal(PlanKeys.Business, _ctx.Agent.PlanKey);
        Assert.Equal(PeriodEnd, _ctx.Agent.PlanRenewsAt);
        Assert.Equal(PlanKeys.Business, subscription.PlanKey);
        Assert.Equal(990m, subscription.Value);
        Assert.Equal(PlanKeys.Pro, subscription.ScheduledPlanKey);
        Assert.Null(oldLot.RevokedAt);
        Assert.DoesNotContain(_ctx.TokenLotRepo.Items, l => l.PlanKey == PlanKeys.Pro);
        _ctx.PlanChanges.Verify(r => r.AddAsync(It.IsAny<AgentPlanChange>()), Times.Never);
        // Nem o Asaas nem o email: ficam para a aplicacao em apply_at.
        VerifyNoAsaasUpdate();
        _ctx.Emails.Verify(e => e.EnqueuePlanChanged(It.IsAny<User>(), It.IsAny<Agent>(), It.IsAny<AgentPurchase>(), It.IsAny<PlanDefinition>(),
            It.IsAny<PlanDefinition>(), It.IsAny<IReadOnlyList<PlanFeature>>(), It.IsAny<IReadOnlyList<PlanFeature>>(), It.IsAny<string>(),
            It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task OnRenewalPaid_Downgrade_BeforeTheDueDate_ShouldReturnFalse()
    {
        var (_, _, renewal) = DowngradeScheduled();

        Assert.False(await Sut.OnRenewalPaidAsync(renewal, _ctx.Agent, RenewalPayment(), Now));

        Assert.Equal(PeriodEnd, renewal.ApplyAt);
        Assert.Null(renewal.AppliedAt);
    }

    [Fact]
    public async Task OnRenewalPaid_AnnualToMonthly_BeforeTheDueDate_ShouldAlsoWait()
    {
        var (subscription, _, renewal) = DowngradeScheduled(BillingCycle.Annual, PlanKeys.Business, BillingCycle.Monthly, 990m);

        Assert.False(await Sut.OnRenewalPaidAsync(renewal, _ctx.Agent, RenewalPayment(990m), Now));

        Assert.Equal(PeriodEnd, renewal.ApplyAt);
        Assert.Equal(BillingCycle.Annual, _ctx.Agent.BillingCycle);
        Assert.Equal(BillingCycle.Annual, subscription.BillingCycle);
    }

    [Fact]
    public async Task GetInfo_ShouldShowTheRenewalAwaitingTheDueDate()
    {
        var (_, _, renewal) = DowngradeScheduled();
        await _ctx.Apply.ApplyAsync(renewal, RenewalPayment());

        var info = await Sut.GetInfoAsync(AgentId, OwnerId);

        Assert.Equal(PeriodEnd, info.PendingApplyAt);
        Assert.Equal("Pro", info.PendingPlanName);
    }

    [Fact]
    public async Task DowngradeRenewal_PaidAfterTheDueDate_ShouldApplyAtOnce()
    {
        var (subscription, _, renewal) = DowngradeScheduled();
        // Venceu em 04/12 (conta congelada desde 05/12); pago hoje, 08/12.
        _ctx.Agent.PlanRenewsAt = Midnight(2026, 12, 5);

        Assert.True(await Sut.OnRenewalPaidAsync(renewal, _ctx.Agent, RenewalPayment(), Now));

        Assert.Null(renewal.ApplyAt);
        Assert.Equal(PlanKeys.Pro, _ctx.Agent.PlanKey);
        Assert.Equal(Midnight(2026, 12, 8), _ctx.Agent.PlanStartedAt);
        Assert.Equal(Midnight(2027, 1, 8), _ctx.Agent.PlanRenewsAt);
        Assert.Equal(PlanKeys.Pro, subscription.PlanKey);
        Assert.Equal(490m, subscription.Value);
        Assert.Null(subscription.ScheduledPlanKey);
        Assert.Contains(_ctx.TokenLotRepo.Items, l => l.AgentPurchaseId == renewal.AgentPurchaseId && l.PlanKey == PlanKeys.Pro
            && l.StartsAt == Midnight(2026, 12, 8));
    }

    [Fact]
    public async Task ApplyDueScheduledRenewals_ShouldWait_UntilApplyAt()
    {
        var (_, _, renewal) = DowngradeScheduled();
        await _ctx.Apply.ApplyAsync(renewal, RenewalPayment());

        Assert.Equal(0, await Sut.ApplyDueScheduledRenewalsAsync(PeriodEnd.AddMinutes(-1)));

        Assert.Equal(PlanKeys.Business, _ctx.Agent.PlanKey);
        Assert.True(renewal.IsAwaitingApply);
    }

    [Fact]
    public async Task ApplyDueScheduledRenewals_AtApplyAt_ShouldTurnOffTheFeatures_EndThePreviousLot_AndCreateTheNewOneFromApplyAt()
    {
        var (subscription, oldLot, renewal) = DowngradeScheduled();
        // Lote do Business ainda valido depois do vencimento (ex.: saldo que sobraria): termina na troca.
        var leftover = new AgentTokenLot
        {
            AgentId = AgentId, Source = TokenLotSource.Plan, AgentPurchaseId = oldLot.AgentPurchaseId, PlanKey = PlanKeys.Business,
            TokensGranted = 3_000_000, StartsAt = PeriodStart, ExpiresAt = PeriodEnd.AddDays(5), CreatedAt = PeriodStart
        };
        _ctx.TokenLotRepo.Items.Add(leftover);
        // Pacote comprado a parte: continua ate a propria validade.
        var bought = new AgentTokenLot
        {
            AgentId = AgentId, Source = TokenLotSource.Purchase, AgentPurchaseId = 4242, TokensGranted = 5_000_000,
            StartsAt = Now, ExpiresAt = Now.AddDays(30), CreatedAt = Now
        };
        _ctx.TokenLotRepo.Items.Add(bought);
        await _ctx.Apply.ApplyAsync(renewal, RenewalPayment());
        var applyAt = PeriodEnd;
        var now = applyAt.AddHours(1);
        _ctx.Time.Now = new DateTimeOffset(now);

        Assert.Equal(1, await Sut.ApplyDueScheduledRenewalsAsync(now));

        Assert.Equal(now, renewal.AppliedAt);
        Assert.False(renewal.IsAwaitingApply);
        // Plano menor: os recursos que ele nao tem saem (WhatsApp e MCP sao do Business).
        Assert.Equal(PlanKeys.Pro, _ctx.Agent.PlanKey);
        var plan = _ctx.Policy.Get(_ctx.Agent);
        Assert.False(plan.Whatsapp);
        Assert.False(plan.Mcp);
        // Periodo colado no anterior: S = 28/12, V = 27/01, cobertura ate 28/01 00:00.
        Assert.Equal(Midnight(2026, 12, 28), _ctx.Agent.PlanStartedAt);
        Assert.Equal(Midnight(2027, 1, 28), _ctx.Agent.PlanRenewsAt);
        _ctx.PlanChanges.Verify(r => r.AddAsync(It.Is<AgentPlanChange>(c => c.FromPlanKey == PlanKeys.Business && c.ToPlanKey == PlanKeys.Pro)),
            Times.Once);
        // O lote do Business termina, mesmo com saldo; o do Pro comeca em apply_at.
        Assert.Equal(TokenLotRevokeReason.Replaced, leftover.RevokeReason);
        Assert.Equal(now, leftover.RevokedAt);
        Assert.Null(bought.RevokedAt);
        var proLot = Assert.Single(_ctx.TokenLotRepo.Items, l => l.AgentPurchaseId == renewal.AgentPurchaseId);
        Assert.Equal(PlanKeys.Pro, proLot.PlanKey);
        Assert.Equal(1_000_000, proLot.TokensGranted);
        Assert.Equal(applyAt, proLot.StartsAt);
        Assert.Equal(Midnight(2027, 1, 28), proLot.ExpiresAt);
        // A assinatura volta ao normal, com o valor do Pro e a proxima cobranca em V.
        Assert.Equal(PlanKeys.Pro, subscription.PlanKey);
        Assert.Equal(490m, subscription.Value);
        Assert.Null(subscription.ScheduledPlanKey);
        Assert.Null(subscription.ScheduledBillingCycle);
        Assert.Equal(new DateOnly(2027, 1, 27), subscription.NextDueDate);
        VerifyRepositioned("sub_1", "2027-01-27", Times.Once());
        // O email da renovacao sai na aplicacao.
        _ctx.Emails.Verify(e => e.EnqueuePlanChanged(_ctx.Owner, _ctx.Agent, renewal, It.IsAny<PlanDefinition>(), It.IsAny<PlanDefinition>(),
            It.IsAny<IReadOnlyList<PlanFeature>>(), It.IsAny<IReadOnlyList<PlanFeature>>(), It.IsAny<string>(), It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task ApplyDueScheduledRenewals_ShouldBeIdempotent()
    {
        var (_, _, renewal) = DowngradeScheduled();
        await _ctx.Apply.ApplyAsync(renewal, RenewalPayment());
        var now = PeriodEnd.AddHours(1);

        Assert.Equal(1, await Sut.ApplyDueScheduledRenewalsAsync(now));
        Assert.Equal(0, await Sut.ApplyDueScheduledRenewalsAsync(now.AddMinutes(10)));
        Assert.False(await Sut.ApplyDueForAgentAsync(_ctx.Agent, now.AddMinutes(20)));
        // Outra requisicao com a compra ainda em memoria como aguardando: o UPDATE atomico de applied_at recusa.
        renewal.AppliedAt = null;
        Assert.False(await Sut.ApplyDueForAgentAsync(_ctx.Agent, now.AddMinutes(30)));
        Assert.Equal(0, await Sut.ApplyDueScheduledRenewalsAsync(now.AddMinutes(40)));

        Assert.Single(_ctx.TokenLotRepo.Items, l => l.AgentPurchaseId == renewal.AgentPurchaseId);
        _ctx.PlanChanges.Verify(r => r.AddAsync(It.IsAny<AgentPlanChange>()), Times.Once);
        Assert.Equal(Midnight(2027, 1, 28), _ctx.Agent.PlanRenewsAt);
    }

    [Fact]
    public async Task ApplyDueScheduledRenewals_WhenTheSubscriptionWasCanceled_ShouldCloseWithoutApplying()
    {
        var (subscription, _, renewal) = DowngradeScheduled();
        await _ctx.Apply.ApplyAsync(renewal, RenewalPayment());
        subscription.Status = AgentSubscriptionStatus.Canceled;
        subscription.EndsAt = PeriodEnd;
        var now = PeriodEnd.AddHours(1);

        Assert.Equal(0, await Sut.ApplyDueScheduledRenewalsAsync(now));

        Assert.Equal(now, renewal.AppliedAt);
        Assert.False(renewal.IsAwaitingApply);
        Assert.Equal(PlanKeys.Business, _ctx.Agent.PlanKey);
        Assert.Equal(PeriodEnd, _ctx.Agent.PlanRenewsAt);
        Assert.DoesNotContain(_ctx.TokenLotRepo.Items, l => l.AgentPurchaseId == renewal.AgentPurchaseId);
        _ctx.PlanChanges.Verify(r => r.AddAsync(It.IsAny<AgentPlanChange>()), Times.Never);
        Assert.Contains(_ctx.Logs.Entries, e => e.Level == Microsoft.Extensions.Logging.LogLevel.Warning
            && e.Text.Contains("fechada sem aplicar"));
        // Nao volta a aparecer.
        Assert.Equal(0, await Sut.ApplyDueScheduledRenewalsAsync(now.AddHours(1)));
    }

    [Fact]
    public async Task ApplyDueForAgent_ShouldUpdateTheGivenAgent_WhenThePurchaseCarriesAnotherInstance()
    {
        var (_, _, renewal) = DowngradeScheduled();
        await _ctx.Apply.ApplyAsync(renewal, RenewalPayment());
        // A lista do repositorio traz o agente da compra (Include): outra instancia com os mesmos dados.
        renewal.Agent = new Agent
        {
            AgentId = AgentId, OwnerUserId = OwnerId, Name = _ctx.Agent.Name, Slug = _ctx.Agent.Slug, PlanKey = PlanKeys.Business,
            BillingCycle = BillingCycle.Monthly, PlanStartedAt = PeriodStart, PlanRenewsAt = PeriodEnd
        };

        Assert.True(await Sut.ApplyDueForAgentAsync(_ctx.Agent, PeriodEnd.AddHours(1)));

        Assert.Equal(PlanKeys.Pro, _ctx.Agent.PlanKey);
        Assert.Equal(Midnight(2026, 12, 28), _ctx.Agent.PlanStartedAt);
        Assert.Equal(Midnight(2027, 1, 28), _ctx.Agent.PlanRenewsAt);
    }

    [Fact]
    public async Task OnPlanPurchasePaid_ShouldCloseTheAwaitingRenewals_WithoutApplyingThem()
    {
        var (subscription, _, renewal) = DowngradeScheduled();
        await _ctx.Apply.ApplyAsync(renewal, RenewalPayment());
        // Paga ontem, antes da cotacao do upgrade: entrou inteira no credito.
        renewal.PaidAt = Now.AddDays(-1);
        var next = _ctx.SeedSubscription(PlanKeys.BusinessBI, status: AgentSubscriptionStatus.Pending, gatewayId: "sub_new");
        var upgrade = SeedPurchase(next, amount: 840m, toPlan: PlanKeys.BusinessBI, paymentId: "pay_up");
        upgrade.ProrationCredit = 1150m;
        upgrade.ListAmount = 1990m;

        await Sut.OnPlanPurchasePaidAsync(upgrade, _ctx.Agent, Payment("pay_up", value: 840m), Now);

        Assert.Equal(Now, renewal.AppliedAt);
        Assert.False(renewal.IsAwaitingApply);
        Assert.Equal(AgentSubscriptionStatus.Replaced, subscription.Status);
        Assert.Null(subscription.ScheduledPlanKey);
        Assert.DoesNotContain(_ctx.TokenLotRepo.Items, l => l.AgentPurchaseId == renewal.AgentPurchaseId);
        Assert.Contains(_ctx.Logs.Entries, e => e.Level == Microsoft.Extensions.Logging.LogLevel.Information
            && e.Text.Contains("abatida no upgrade"));
    }

    [Fact]
    public async Task OnPlanPurchasePaid_ShouldWarn_WhenTheAwaitingRenewalWasPaidAfterTheQuote()
    {
        var (_, _, renewal) = DowngradeScheduled();
        var next = _ctx.SeedSubscription(PlanKeys.BusinessBI, status: AgentSubscriptionStatus.Pending, gatewayId: "sub_new");
        var upgrade = SeedPurchase(next, amount: 1990m, toPlan: PlanKeys.BusinessBI, paymentId: "pay_up");
        upgrade.CreatedAt = Now.AddHours(-2);
        // A renovacao foi paga depois de a compra do upgrade ser criada: nao entrou no credito.
        await _ctx.Apply.ApplyAsync(renewal, RenewalPayment());
        Assert.True(renewal.PaidAt > upgrade.CreatedAt);

        await Sut.OnPlanPurchasePaidAsync(upgrade, _ctx.Agent, Payment("pay_up", value: 1990m), Now);

        Assert.Equal(Now, renewal.AppliedAt);
        Assert.Contains(_ctx.Logs.Entries, e => e.Level == Microsoft.Extensions.Logging.LogLevel.Warning
            && e.Text.Contains("sem ter sido abatida"));
    }

    [Fact]
    public async Task AfterSubscriptionPurchasePaid_Upgrade_WithCredit_ShouldSendTheFullValue_WithTheNextDueDate()
    {
        var subscription = _ctx.SeedSubscription(PlanKeys.Business, gatewayId: "sub_new");
        subscription.NextDueDate = new DateOnly(2027, 1, 7);
        var upgrade = SeedPurchase(subscription, amount: 663.34m);
        upgrade.ListAmount = 990m;
        upgrade.ProrationCredit = 326.66m;

        await Sut.AfterSubscriptionPurchasePaidAsync(upgrade, _ctx.Agent, Now);

        _ctx.AsaasMock.Verify(a => a.UpdateSubscriptionAsync("sub_new",
            It.Is<AsaasSubscriptionUpdateRequest>(r => r.Value == 990m && r.UpdatePendingPayments == true && r.NextDueDate == "2027-01-07"),
            It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal(990m, subscription.Value);
    }

    [Fact]
    public async Task AfterSubscriptionPurchasePaid_ShouldDoNothing_ForARenewalAwaitingApplyAt()
    {
        var (subscription, _, renewal) = DowngradeScheduled();
        subscription.NextDueDate = new DateOnly(2026, 12, 28);
        await Sut.OnRenewalPaidAsync(renewal, _ctx.Agent, RenewalPayment(), Now);
        renewal.PaymentStatus = PurchasePaymentStatus.Paid;

        await Sut.AfterSubscriptionPurchasePaidAsync(renewal, _ctx.Agent, Now);

        VerifyNoAsaasUpdate();
        _ctx.Emails.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(PurchaseType.Renewal, 326.66)]
    [InlineData(PurchaseType.Upgrade, 0)]
    public void FullValueAfter_ShouldBeNull_WithoutTheUpgradeCredit(PurchaseType type, double credit)
    {
        var subscription = new AgentSubscription { Value = 990m };
        var purchase = new AgentPurchase { Type = type, ProrationCredit = credit > 0 ? (decimal)credit : null };

        Assert.Null(SubscriptionService.FullValueAfter(purchase, subscription));
    }

    // ---------- Conciliacao do valor (research R3) ----------

    private AgentSubscription UpgradedWithCredit()
    {
        var subscription = _ctx.SeedSubscription(PlanKeys.Business, gatewayId: "sub_new");
        var upgrade = SeedPurchase(subscription, status: PurchasePaymentStatus.Paid, paymentId: "pay_first", amount: 663.34m);
        upgrade.ListAmount = 990m;
        upgrade.ProrationCredit = 326.66m;
        return subscription;
    }

    private void RemoteSubscriptionValueIs(decimal value) =>
        _ctx.AsaasMock.Setup(a => a.GetSubscriptionAsync("sub_new", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasSubscriptionInfo { Id = "sub_new", Value = value, NextDueDate = "2027-01-07", Status = "ACTIVE" });

    [Fact]
    public async Task ReconcileValue_ShouldReapplyTheFullValue_WhenTheAsaasStillHasTheDiscountedOne()
    {
        var subscription = UpgradedWithCredit();
        RemoteSubscriptionValueIs(663.34m);

        Assert.True(await Sut.ReconcileValueAsync(subscription));

        _ctx.AsaasMock.Verify(a => a.UpdateSubscriptionAsync("sub_new",
            It.Is<AsaasSubscriptionUpdateRequest>(r => r.Value == 990m && r.UpdatePendingPayments == true),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ReconcileValue_ShouldDoNothing_WhenTheAsaasAlreadyHasTheFullValue()
    {
        var subscription = UpgradedWithCredit();
        RemoteSubscriptionValueIs(990m);

        Assert.False(await Sut.ReconcileValueAsync(subscription));

        VerifyNoAsaasUpdate();
    }

    [Fact]
    public async Task ReconcileValue_ShouldDoNothing_AfterARenewal_OrWithoutCredit()
    {
        var renewed = UpgradedWithCredit();
        SeedPurchase(renewed, PurchaseType.Renewal, PurchasePaymentStatus.Paid, "pay_ren");
        var withoutCredit = _ctx.SeedSubscription(PlanKeys.Business, gatewayId: "sub_plain");
        SeedPurchase(withoutCredit, status: PurchasePaymentStatus.Paid, paymentId: "pay_plain");
        RemoteSubscriptionValueIs(663.34m);

        Assert.False(await Sut.ReconcileValueAsync(renewed));
        Assert.False(await Sut.ReconcileValueAsync(withoutCredit));

        _ctx.AsaasMock.Verify(a => a.GetSubscriptionAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        VerifyNoAsaasUpdate();
    }
}
