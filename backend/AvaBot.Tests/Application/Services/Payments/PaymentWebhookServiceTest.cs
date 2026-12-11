using System.Net;
using Moq;
using AvaBot.Application.Services.Payments;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Asaas;
using AvaBot.DTO.Settings;
using AvaBot.Infra.Interfaces.AppServices;
using static AvaBot.Tests.Application.Services.Payments.PaymentTestContext;

namespace AvaBot.Tests.Application.Services.Payments;

/// <summary>
/// Feature 032 (T018, research R7): avisos do Asaas idempotentes, conferidos no Asaas antes de liberar, cada evento
/// tratado e nunca lancando.
/// </summary>
public class PaymentWebhookServiceTest
{
    private readonly PaymentTestContext _ctx = new();
    private PaymentWebhookService Sut => _ctx.Webhook;

    private static AsaasWebhookEvent Event(string eventName, string paymentId = "pay_100", string id = "evt_1",
        string status = AsaasPaymentStatus.CONFIRMED, decimal value = 24.75m, string? subscription = null, string? reference = null)
    {
        var payment = Payment(paymentId, status, value, subscription: subscription);
        payment.ExternalReference = reference;
        return new AsaasWebhookEvent { Id = id, Event = eventName, Payment = payment };
    }

    private void RemoteIs(AsaasPaymentInfo? remote, string id = "pay_100") =>
        _ctx.AsaasMock.Setup(a => a.GetPaymentAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync(remote);

    // ---------- Idempotencia e entrada ----------

    [Fact]
    public async Task Handle_ShouldIgnoreADuplicateEvent_WithoutProcessing()
    {
        _ctx.SeedTokenPurchase();
        _ctx.Events.Setup(e => e.TryAddAsync("evt_1", It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<DateTime>()))
            .ReturnsAsync(false);

        var outcome = await Sut.HandleAsync(Event(AsaasWebhookEvents.PAYMENT_CONFIRMED));

        Assert.Equal(PaymentEventOutcomes.Duplicate, outcome);
        _ctx.AsaasMock.Verify(a => a.GetPaymentAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.DoesNotContain(_ctx.TokenLotRepo.Items, l => l.Source == TokenLotSource.Purchase);
        _ctx.Events.Verify(e => e.UpdateOutcomeAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldRecordTheEventAsReceived_ThenTheOutcome()
    {
        _ctx.SeedTokenPurchase();
        RemoteIs(Payment());

        var outcome = await Sut.HandleAsync(Event(AsaasWebhookEvents.PAYMENT_RECEIVED));

        Assert.Equal(PaymentEventOutcomes.Applied, outcome);
        _ctx.Events.Verify(e => e.TryAddAsync("evt_1", AsaasWebhookEvents.PAYMENT_RECEIVED, "pay_100", PaymentEventOutcomes.Received, Now), Times.Once);
        _ctx.Events.Verify(e => e.UpdateOutcomeAsync("evt_1", PaymentEventOutcomes.Applied), Times.Once);
    }

    public static IEnumerable<object?[]> InvalidEvents() => new[]
    {
        new object?[] { null },
        new object?[] { new AsaasWebhookEvent { Id = "", Event = "PAYMENT_CONFIRMED" } },
        new object?[] { new AsaasWebhookEvent { Id = "evt_1", Event = " " } },
        new object?[] { new AsaasWebhookEvent { Id = new string('x', 61), Event = "PAYMENT_CONFIRMED" } }
    };

    [Theory]
    [MemberData(nameof(InvalidEvents))]
    public async Task Handle_ShouldIgnoreInvalidEvents_WithoutRecordingThem(AsaasWebhookEvent? evt)
    {
        Assert.Equal(PaymentEventOutcomes.Ignored, await Sut.HandleAsync(evt));
        _ctx.Events.Verify(e => e.TryAddAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<DateTime>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ShouldIgnoreEventsThatAreNotAboutPayments()
    {
        var outcome = await Sut.HandleAsync(new AsaasWebhookEvent { Id = "evt_9", Event = "SUBSCRIPTION_CREATED" });

        Assert.Equal(PaymentEventOutcomes.Ignored, outcome);
        _ctx.Events.Verify(e => e.UpdateOutcomeAsync("evt_9", PaymentEventOutcomes.Ignored), Times.Once);
    }

    [Fact]
    public async Task Handle_ShouldReportUnknownPayment_ForAChargeTheAvaBotDoesNotKnow()
    {
        var outcome = await Sut.HandleAsync(Event(AsaasWebhookEvents.PAYMENT_CONFIRMED, paymentId: "pay_alheio"));

        Assert.Equal(PaymentEventOutcomes.UnknownPayment, outcome);
        _ctx.Events.Verify(e => e.UpdateOutcomeAsync("evt_1", PaymentEventOutcomes.UnknownPayment), Times.Once);
        Assert.DoesNotContain(_ctx.TokenLotRepo.Items, l => l.Source == TokenLotSource.Purchase);
    }

    [Fact]
    public async Task Handle_ShouldReportUnknownPayment_ForAnUnknownSubscriptionCharge()
    {
        RemoteIs(Payment("pay_x", AsaasPaymentStatus.PENDING, 990m, subscription: "sub_alheia"), "pay_x");

        var outcome = await Sut.HandleAsync(Event(AsaasWebhookEvents.PAYMENT_CREATED, paymentId: "pay_x", subscription: "sub_alheia"));

        Assert.Equal(PaymentEventOutcomes.UnknownPayment, outcome);
        Assert.Empty(_ctx.Purchases.Items);
    }

    // ---------- Conferencia no Asaas ----------

    [Fact]
    public async Task Handle_ShouldNotRelease_WhenTheAsaasSaysItIsStillPending()
    {
        var purchase = _ctx.SeedTokenPurchase();
        RemoteIs(Payment(status: AsaasPaymentStatus.PENDING));

        var outcome = await Sut.HandleAsync(Event(AsaasWebhookEvents.PAYMENT_CONFIRMED));

        Assert.Equal(PaymentEventOutcomes.Ignored, outcome);
        Assert.Equal(PurchasePaymentStatus.Pending, purchase.PaymentStatus);
        Assert.DoesNotContain(_ctx.TokenLotRepo.Items, l => l.Source == TokenLotSource.Purchase);
    }

    [Fact]
    public async Task Handle_ShouldUseTheAmountFromTheAsaas_NotFromTheBody()
    {
        var purchase = _ctx.SeedTokenPurchase();
        RemoteIs(Payment(value: 1.00m));

        var outcome = await Sut.HandleAsync(Event(AsaasWebhookEvents.PAYMENT_CONFIRMED, value: 24.75m));

        Assert.Equal(PaymentEventOutcomes.AmountMismatch, outcome);
        Assert.Equal(PurchasePaymentStatus.Review, purchase.PaymentStatus);
        Assert.DoesNotContain(_ctx.TokenLotRepo.Items, l => l.Source == TokenLotSource.Purchase);
    }

    [Fact]
    public async Task Handle_ShouldRefuse_WhenTheAsaasReturnsAnotherPayment()
    {
        _ctx.SeedTokenPurchase();
        RemoteIs(Payment(id: "pay_outro"));

        Assert.Equal(PaymentEventOutcomes.UnknownPayment, await Sut.HandleAsync(Event(AsaasWebhookEvents.PAYMENT_CONFIRMED)));
        Assert.DoesNotContain(_ctx.TokenLotRepo.Items, l => l.Source == TokenLotSource.Purchase);
    }

    [Fact]
    public async Task Handle_ShouldAssociateThePaymentByExternalReference_WhenThePurchaseHasNoPaymentYet()
    {
        var purchase = _ctx.SeedTokenPurchase(paymentId: null);
        RemoteIs(Payment(id: "pay_novo"), "pay_novo");

        var outcome = await Sut.HandleAsync(Event(AsaasWebhookEvents.PAYMENT_CONFIRMED, paymentId: "pay_novo",
            reference: $"purchase:{purchase.AgentPurchaseId}"));

        Assert.Equal(PaymentEventOutcomes.Applied, outcome);
        Assert.Equal("pay_novo", purchase.GatewayPaymentId);
        Assert.Equal(PurchasePaymentStatus.Paid, purchase.PaymentStatus);
    }

    [Fact]
    public async Task Handle_ShouldNotHijackAPurchase_ThatHasAnotherPayment()
    {
        var purchase = _ctx.SeedTokenPurchase(paymentId: "pay_original");

        var outcome = await Sut.HandleAsync(Event(AsaasWebhookEvents.PAYMENT_CONFIRMED, paymentId: "pay_intruso",
            reference: $"purchase:{purchase.AgentPurchaseId}"));

        Assert.Equal(PaymentEventOutcomes.UnknownPayment, outcome);
        Assert.Equal("pay_original", purchase.GatewayPaymentId);
    }

    // ---------- Eventos do R7 ----------

    [Theory]
    [InlineData(AsaasWebhookEvents.PAYMENT_CONFIRMED, AsaasPaymentStatus.CONFIRMED)]
    [InlineData(AsaasWebhookEvents.PAYMENT_RECEIVED, AsaasPaymentStatus.RECEIVED)]
    public async Task Handle_ShouldCreditTheTokens_OnConfirmation(string eventName, string status)
    {
        var purchase = _ctx.SeedTokenPurchase();
        RemoteIs(Payment(status: status));

        Assert.Equal(PaymentEventOutcomes.Applied, await Sut.HandleAsync(Event(eventName, status: status)));
        Assert.Equal(PurchasePaymentStatus.Paid, purchase.PaymentStatus);
        Assert.Single(_ctx.TokenLotRepo.Items, l => l.Source == TokenLotSource.Purchase && l.TokensGranted == 5_000_000);
    }

    [Fact]
    public async Task Handle_ShouldCreditOnlyOnce_WhenConfirmedAndReceivedArrive()
    {
        _ctx.SeedTokenPurchase();
        RemoteIs(Payment(status: AsaasPaymentStatus.RECEIVED));

        await Sut.HandleAsync(Event(AsaasWebhookEvents.PAYMENT_CONFIRMED, id: "evt_1"));
        var second = await Sut.HandleAsync(Event(AsaasWebhookEvents.PAYMENT_RECEIVED, id: "evt_2"));

        Assert.Equal(PaymentEventOutcomes.Ignored, second);
        Assert.Single(_ctx.TokenLotRepo.Items, l => l.Source == TokenLotSource.Purchase && l.TokensGranted == 5_000_000);
    }

    [Fact]
    public async Task Handle_ShouldExpireAOneOffPurchase_OnOverdue()
    {
        var purchase = _ctx.SeedTokenPurchase(method: PaymentMethod.Boleto);
        RemoteIs(Payment(status: AsaasPaymentStatus.OVERDUE));

        Assert.Equal(PaymentEventOutcomes.Applied, await Sut.HandleAsync(Event(AsaasWebhookEvents.PAYMENT_OVERDUE, status: AsaasPaymentStatus.OVERDUE)));
        Assert.Equal(PurchasePaymentStatus.Expired, purchase.PaymentStatus);
    }

    [Fact]
    public async Task Handle_ShouldPutTheSubscriptionOverdue_OnARenewalOverdue()
    {
        // Feature 033: o aviso so sai com a conta congelada (periodo vencido em 07/12 00:00 de Brasilia).
        _ctx.Agent.PlanKey = PlanKeys.Business;
        _ctx.Agent.PlanRenewsAt = new DateTime(2026, 12, 7, 3, 0, 0, DateTimeKind.Utc);
        var subscription = _ctx.SeedSubscription();
        var renewal = _ctx.Purchases.Seed(new AgentPurchase
        {
            AgentId = AgentId, Type = PurchaseType.Renewal, ToPlanKey = PlanKeys.Business, BillingCycle = BillingCycle.Monthly,
            Amount = 990m, PaymentStatus = PurchasePaymentStatus.Pending, PaymentMethod = PaymentMethod.Pix,
            GatewayPaymentId = "pay_300", AgentSubscriptionId = subscription.AgentSubscriptionId, UserId = OwnerId,
            CreatedAt = Now.AddDays(-3), Agent = _ctx.Agent
        });
        RemoteIs(Payment("pay_300", AsaasPaymentStatus.OVERDUE, 990m, subscription: "sub_1", dueDate: "2026-12-07"), "pay_300");

        var outcome = await Sut.HandleAsync(Event(AsaasWebhookEvents.PAYMENT_OVERDUE, "pay_300", status: AsaasPaymentStatus.OVERDUE, subscription: "sub_1"));

        Assert.Equal(PaymentEventOutcomes.Applied, outcome);
        Assert.Equal(AgentSubscriptionStatus.Overdue, subscription.Status);
        Assert.Equal(new DateOnly(2026, 12, 7), subscription.OverdueSince);
        Assert.Equal(PurchasePaymentStatus.Pending, renewal.PaymentStatus);
        _ctx.Emails.Verify(e => e.EnqueuePaymentOverdue(_ctx.Owner, _ctx.Agent, "Business", 990m, BillingCycle.Monthly,
            new DateOnly(2026, 12, 6)), Times.Once);
    }

    [Fact]
    public async Task Handle_ShouldCancel_OnDeleted()
    {
        var purchase = _ctx.SeedTokenPurchase();
        RemoteIs(null);

        Assert.Equal(PaymentEventOutcomes.Applied, await Sut.HandleAsync(Event(AsaasWebhookEvents.PAYMENT_DELETED)));
        Assert.Equal(PurchasePaymentStatus.Canceled, purchase.PaymentStatus);
    }

    [Theory]
    [InlineData(AsaasWebhookEvents.PAYMENT_REFUNDED, AsaasPaymentStatus.REFUNDED)]
    [InlineData(AsaasWebhookEvents.PAYMENT_CHARGEBACK_REQUESTED, AsaasPaymentStatus.CHARGEBACK_REQUESTED)]
    public async Task Handle_ShouldRefundAndDebit_OnRefundOrChargeback(string eventName, string status)
    {
        var purchase = _ctx.SeedTokenPurchase(status: PurchasePaymentStatus.Paid);
        var lot = new AgentTokenLot
        {
            AgentId = AgentId, Source = TokenLotSource.Purchase, AgentPurchaseId = purchase.AgentPurchaseId, TokensGranted = 5_000_000,
            TokensUsed = 2_000_000, StartsAt = Now.AddDays(-1), ExpiresAt = Now.AddDays(29), CreatedAt = Now.AddDays(-1)
        };
        _ctx.TokenLotRepo.Items.Add(lot);
        RemoteIs(Payment(status: status));

        Assert.Equal(PaymentEventOutcomes.Applied, await Sut.HandleAsync(Event(eventName, status: status)));
        Assert.Equal(PurchasePaymentStatus.Refunded, purchase.PaymentStatus);
        // Feature 033: o estorno retira o restante do lote do pacote.
        Assert.Equal(TokenLotRevokeReason.Refund, lot.RevokeReason);
    }

    [Fact]
    public async Task Handle_ShouldCancelTheSubscription_OnAPlanRefund()
    {
        var subscription = _ctx.SeedSubscription();
        _ctx.Agent.PlanKey = PlanKeys.Business;
        var purchase = _ctx.Purchases.Seed(new AgentPurchase
        {
            AgentId = AgentId, Type = PurchaseType.Upgrade, ToPlanKey = PlanKeys.Business, BillingCycle = BillingCycle.Monthly,
            Amount = 990m, PaymentStatus = PurchasePaymentStatus.Paid, PaymentMethod = PaymentMethod.CreditCard,
            GatewayPaymentId = "pay_200", AgentSubscriptionId = subscription.AgentSubscriptionId, UserId = OwnerId,
            CreatedAt = Now.AddDays(-5), AppliedAt = Now.AddDays(-5), Agent = _ctx.Agent
        });
        RemoteIs(Payment("pay_200", AsaasPaymentStatus.REFUNDED, 990m, subscription: "sub_1"), "pay_200");

        var outcome = await Sut.HandleAsync(Event(AsaasWebhookEvents.PAYMENT_REFUNDED, "pay_200", status: AsaasPaymentStatus.REFUNDED));

        Assert.Equal(PaymentEventOutcomes.Applied, outcome);
        Assert.Equal(PurchasePaymentStatus.Refunded, purchase.PaymentStatus);
        Assert.Equal(AgentSubscriptionStatus.Canceled, subscription.Status);
        Assert.Equal(_ctx.Agent.PlanRenewsAt, subscription.EndsAt);
        _ctx.AsaasMock.Verify(a => a.DeleteSubscriptionAsync("sub_1", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(AsaasWebhookEvents.PAYMENT_CREDIT_CARD_CAPTURE_REFUSED)]
    [InlineData(AsaasWebhookEvents.PAYMENT_REPROVED_BY_RISK_ANALYSIS)]
    public async Task Handle_ShouldMarkRefused_OnCardRefusal(string eventName)
    {
        var purchase = _ctx.SeedTokenPurchase(method: PaymentMethod.CreditCard);
        RemoteIs(Payment(status: AsaasPaymentStatus.PENDING, billingType: AsaasBillingType.CREDIT_CARD));

        Assert.Equal(PaymentEventOutcomes.Applied, await Sut.HandleAsync(Event(eventName, status: AsaasPaymentStatus.PENDING)));
        Assert.Equal(PurchasePaymentStatus.Refused, purchase.PaymentStatus);
    }

    [Fact]
    public async Task Handle_ShouldRecordARenewal_OnPaymentCreatedOfAnActiveSubscription()
    {
        var subscription = _ctx.SeedSubscription(method: PaymentMethod.Pix);
        _ctx.Agent.PlanKey = PlanKeys.Business;
        var created = Payment("pay_400", AsaasPaymentStatus.PENDING, 990m, AsaasBillingType.PIX, "sub_1", "2027-01-08");
        RemoteIs(created, "pay_400");

        var outcome = await Sut.HandleAsync(Event(AsaasWebhookEvents.PAYMENT_CREATED, "pay_400", status: AsaasPaymentStatus.PENDING,
            value: 990m, subscription: "sub_1"));

        Assert.Equal(PaymentEventOutcomes.Ignored, outcome);
        var renewal = Assert.Single(_ctx.Purchases.Items);
        Assert.Equal(PurchaseType.Renewal, renewal.Type);
        Assert.Equal(PurchasePaymentStatus.Pending, renewal.PaymentStatus);
        Assert.Equal("pay_400", renewal.GatewayPaymentId);
        Assert.Equal(subscription.AgentSubscriptionId, renewal.AgentSubscriptionId);
        Assert.Equal(990m, renewal.Amount);
        Assert.Equal(new DateOnly(2027, 1, 8), renewal.DueDate);
        _ctx.Emails.Verify(e => e.EnqueuePaymentPending(_ctx.Owner, _ctx.Agent, renewal), Times.Once);
    }

    [Fact]
    public async Task Handle_ShouldReportUnknown_ForADeletedSubscriptionChargeWithoutPurchase()
    {
        _ctx.SeedSubscription();

        var outcome = await Sut.HandleAsync(Event(AsaasWebhookEvents.PAYMENT_DELETED, "pay_500", subscription: "sub_1"));

        Assert.Equal(PaymentEventOutcomes.UnknownPayment, outcome);
        Assert.Empty(_ctx.Purchases.Items);
    }

    // ---------- Nunca lanca ----------

    [Fact]
    public async Task Handle_ShouldReturnError_WhenTheAsaasFails_AndNotLogTheMessage()
    {
        _ctx.SeedTokenPurchase();
        _ctx.AsaasMock.Setup(a => a.GetPaymentAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AsaasException("mensagem secreta 5162306219378829", HttpStatusCode.InternalServerError));

        var outcome = await Sut.HandleAsync(Event(AsaasWebhookEvents.PAYMENT_CONFIRMED));

        Assert.Equal(PaymentEventOutcomes.Error, outcome);
        _ctx.Events.Verify(e => e.UpdateOutcomeAsync("evt_1", PaymentEventOutcomes.Error), Times.Once);
        Assert.DoesNotContain("5162306219378829", _ctx.Logs.All);
        Assert.Contains("AsaasException", _ctx.Logs.All);
    }

    [Fact]
    public async Task Handle_ShouldReturnError_WhenTheEventCannotBeRecorded()
    {
        _ctx.Events.Setup(e => e.TryAddAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<DateTime>()))
            .ThrowsAsync(new InvalidOperationException("banco fora"));

        Assert.Equal(PaymentEventOutcomes.Error, await Sut.HandleAsync(Event(AsaasWebhookEvents.PAYMENT_CONFIRMED)));
    }

    [Fact]
    public async Task Handle_ShouldReturnTheOutcome_EvenWhenSavingTheOutcomeFails()
    {
        _ctx.SeedTokenPurchase();
        RemoteIs(Payment());
        _ctx.Events.Setup(e => e.UpdateOutcomeAsync(It.IsAny<string>(), It.IsAny<string>())).ThrowsAsync(new InvalidOperationException("x"));

        Assert.Equal(PaymentEventOutcomes.Applied, await Sut.HandleAsync(Event(AsaasWebhookEvents.PAYMENT_CONFIRMED)));
    }

    [Fact]
    public async Task Handle_ShouldTruncateALongPaymentId()
    {
        var longId = "pay_" + new string('9', 60);

        var expected = longId.Substring(0, 40);

        await Sut.HandleAsync(Event(AsaasWebhookEvents.PAYMENT_CONFIRMED, paymentId: longId));

        _ctx.Events.Verify(e => e.TryAddAsync("evt_1", It.IsAny<string>(), expected, It.IsAny<string>(), It.IsAny<DateTime>()), Times.Once);
    }
}
