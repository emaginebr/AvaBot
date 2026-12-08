using System.Net;
using Moq;
using AvaBot.Application.Services;
using AvaBot.Application.Services.Email;
using AvaBot.Application.Services.Payments;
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
            AsaasPaymentId = paymentId,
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
        var pending = _ctx.SeedSubscription(PlanKeys.Max, status: AgentSubscriptionStatus.Pending, asaasId: null);
        var first = SeedPurchase(pending, paymentId: null, amount: 2500m, toPlan: PlanKeys.Max);

        var info = await Sut.GetInfoAsync(AgentId, OwnerId);

        Assert.Equal("pending", info.Status);
        Assert.Equal(first.AgentPurchaseId, info.PendingPurchaseId);
    }

    [Fact]
    public async Task GetInfo_ShouldShowOverdueSince_AndGraceEnd()
    {
        var subscription = _ctx.SeedSubscription(status: AgentSubscriptionStatus.Overdue);
        subscription.OverdueSince = new DateOnly(2026, 12, 5);

        var info = await Sut.GetInfoAsync(AgentId, OwnerId);

        Assert.Equal("overdue", info.Status);
        Assert.Equal(new DateOnly(2026, 12, 5), info.OverdueSince);
        Assert.Equal(new DateOnly(2026, 12, 12), info.GraceEndsAt);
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
        var previous = _ctx.SeedSubscription(PlanKeys.Pro, asaasId: "sub_old");
        previous.ScheduledPlanKey = PlanKeys.Basic;
        var previousRenewal = SeedPurchase(previous, PurchaseType.Renewal, paymentId: "pay_old", amount: 490m);
        var next = _ctx.SeedSubscription(PlanKeys.Max, status: AgentSubscriptionStatus.Pending, asaasId: "sub_new");
        var purchase = SeedPurchase(next, amount: 2500m, toPlan: PlanKeys.Max);
        var payment = Payment("pay_200", AsaasPaymentStatus.CONFIRMED, 2500m, AsaasBillingType.CREDIT_CARD, "sub_new", "2026-12-08");
        payment.CreditCard = new AsaasCreditCardResult { CreditCardNumber = "8829", CreditCardBrand = "MASTERCARD" };

        await Sut.OnPlanPurchasePaidAsync(purchase, _ctx.Agent, payment, Now);

        Assert.Equal(AgentSubscriptionStatus.Active, next.Status);
        Assert.Equal(new DateOnly(2027, 1, 8), next.NextDueDate);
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
        var canceled = _ctx.SeedSubscription(status: AgentSubscriptionStatus.Canceled, asaasId: "sub_c");
        canceled.EndsAt = Now.AddDays(10);
        var next = _ctx.SeedSubscription(PlanKeys.Max, status: AgentSubscriptionStatus.Pending, asaasId: "sub_new");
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

        Assert.Equal(new DateOnly(2027, 12, 8), next.NextDueDate);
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

        Assert.Equal(renewsAt, _ctx.Agent.PlanStartedAt);
        Assert.Equal(renewsAt.AddMonths(1), _ctx.Agent.PlanRenewsAt);
        Assert.Equal(PlanKeys.Business, _ctx.Agent.PlanKey);
        Assert.Equal(AgentSubscriptionStatus.Active, subscription.Status);
        Assert.Null(subscription.OverdueSince);
        Assert.Equal(0, subscription.OverdueNotices);
        Assert.Equal(new DateOnly(2027, 1, 10), subscription.NextDueDate);
        // Mesmo plano e ciclo: sem historico nem troca de cota.
        _ctx.PlanChanges.Verify(r => r.AddAsync(It.IsAny<AgentPlanChange>()), Times.Never);
        _ctx.Balances.Verify(b => b.SetQuotaAsync(It.IsAny<long>(), It.IsAny<DateOnly>(), It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task OnRenewalPaid_ShouldRestartNow_WhenThePeriodEndedMoreThanACycleAgo()
    {
        _ctx.Agent.PlanRenewsAt = Now.AddMonths(-2);
        var subscription = _ctx.SeedSubscription();
        var renewal = SeedPurchase(subscription, PurchaseType.Renewal);

        await Sut.OnRenewalPaidAsync(renewal, _ctx.Agent, Payment("pay_200", value: 990m), Now);

        Assert.Equal(Now, _ctx.Agent.PlanStartedAt);
        Assert.Equal(Now.AddMonths(1), _ctx.Agent.PlanRenewsAt);
    }

    [Fact]
    public async Task OnRenewalPaid_ShouldApplyTheScheduledDowngrade()
    {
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
        _ctx.Balances.Verify(b => b.SetQuotaAsync(AgentId, new DateOnly(2026, 12, 1), 1_000_000), Times.Once);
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
        var pending = _ctx.SeedSubscription(PlanKeys.Max, status: AgentSubscriptionStatus.Pending, asaasId: "sub_new");
        var first = SeedPurchase(pending, paymentId: null, amount: 2500m, toPlan: PlanKeys.Max);
        first.DueDate = null;
        var remote = Payment("pay_first", AsaasPaymentStatus.PENDING, 2500m, subscription: "sub_new", dueDate: "2026-12-08");
        _ctx.AsaasMock.Setup(a => a.GetPaymentAsync("pay_first", It.IsAny<CancellationToken>())).ReturnsAsync(remote);

        var resolved = await Sut.ResolveSubscriptionPurchaseAsync(AsaasWebhookEvents.PAYMENT_CREATED, remote, default);

        Assert.Same(first, resolved);
        Assert.Equal("pay_first", first.AsaasPaymentId);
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
        var subscription = _ctx.SeedSubscription(status: AgentSubscriptionStatus.Pending, asaasId: null);
        var first = SeedPurchase(subscription, paymentId: null);
        var remote = Payment("pay_first", AsaasPaymentStatus.PENDING, 990m, subscription: "sub_lost");
        remote.ExternalReference = $"agent-subscription:{subscription.AgentSubscriptionId}";
        _ctx.AsaasMock.Setup(a => a.GetPaymentAsync("pay_first", It.IsAny<CancellationToken>())).ReturnsAsync(remote);

        var resolved = await Sut.ResolveSubscriptionPurchaseAsync(AsaasWebhookEvents.PAYMENT_CREATED, remote, default);

        Assert.Same(first, resolved);
        Assert.Equal("sub_lost", subscription.AsaasSubscriptionId);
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
        var pending = _ctx.SeedSubscription(status: AgentSubscriptionStatus.Pending, asaasId: "sub_p");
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

        var canceled = _ctx.SeedSubscription(status: AgentSubscriptionStatus.Canceled, asaasId: "sub_c");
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
        var pending = _ctx.SeedSubscription(PlanKeys.Max, status: AgentSubscriptionStatus.Pending, asaasId: "sub_p");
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
        var subscription = _ctx.SeedSubscription(status: AgentSubscriptionStatus.Overdue);
        subscription.OverdueSince = new DateOnly(2026, 12, 5);
        subscription.OverdueNotices = 1;
        SeedPurchase(subscription, PurchaseType.Renewal, amount: 990m);

        Assert.True(await Sut.ProcessOverdueAsync(subscription));
        Assert.False(await Sut.ProcessOverdueAsync(subscription));

        Assert.Equal(2, subscription.OverdueNotices);
        Assert.Equal(AgentSubscriptionStatus.Overdue, subscription.Status);
        _ctx.Emails.Verify(e => e.EnqueuePaymentOverdue(_ctx.Owner, _ctx.Agent, "Business", 990m, BillingCycle.Monthly,
            new DateOnly(2026, 12, 5), new DateOnly(2026, 12, 12)), Times.Once);
    }

    [Fact]
    public async Task ProcessOverdue_ShouldMoveToFree_AfterSevenDays()
    {
        var subscription = _ctx.SeedSubscription(status: AgentSubscriptionStatus.Overdue);
        subscription.OverdueSince = new DateOnly(2026, 12, 1);
        subscription.OverdueNotices = 2;
        var open = SeedPurchase(subscription, PurchaseType.Renewal);

        Assert.True(await Sut.ProcessOverdueAsync(subscription));

        Assert.Equal(AgentSubscriptionStatus.Canceled, subscription.Status);
        Assert.Null(subscription.EndsAt);
        Assert.Equal(PurchasePaymentStatus.Canceled, open.PaymentStatus);
        Assert.Equal(PlanKeys.Free, _ctx.Agent.PlanKey);
        _ctx.AsaasMock.Verify(a => a.DeleteSubscriptionAsync("sub_1", It.IsAny<CancellationToken>()), Times.Once);
        _ctx.Emails.Verify(e => e.EnqueuePlanExpired(_ctx.Owner, _ctx.Agent, "Business", PlanExpiredReason.Overdue), Times.Once);
        _ctx.Balances.Verify(b => b.SetQuotaAsync(AgentId, new DateOnly(2026, 12, 1), 0), Times.Once);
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
        var canceled = _ctx.SeedSubscription(status: AgentSubscriptionStatus.Canceled, asaasId: "sub_c");
        canceled.EndsAt = Now.AddMinutes(-1);
        _ctx.SeedSubscription(PlanKeys.Max, asaasId: "sub_new");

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
}
