using Moq;
using AvaBot.Application.Services.Payments;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Asaas;
using AvaBot.DTO.Settings;
using static AvaBot.Tests.Application.Services.Payments.PaymentTestContext;

namespace AvaBot.Tests.Application.Services.Payments;

/// <summary>
/// Feature 032 (T017, research R7): aplica a compra paga uma vez so, valor divergente vira Review, fecha compras
/// pendentes e reverte estornos (tokens limitados ao saldo).
/// </summary>
public class PaymentApplyServiceTest
{
    private readonly PaymentTestContext _ctx = new() { HookMock = new Mock<ISubscriptionPaymentHook>() };
    private PaymentApplyService Sut => _ctx.Apply;
    private Mock<ISubscriptionPaymentHook> Hook => _ctx.HookMock!;

    private AgentPurchase SeedPlanPurchase(PurchaseType type = PurchaseType.Upgrade, long? subscriptionId = 90, decimal amount = 990m) =>
        _ctx.Purchases.Seed(new AgentPurchase
        {
            AgentId = AgentId,
            Type = type,
            FromPlanKey = PlanKeys.Free,
            FromPlanName = "Gratuito",
            ToPlanKey = PlanKeys.Business,
            ToPlanName = "Business",
            BillingCycle = BillingCycle.Monthly,
            Amount = amount,
            PaymentStatus = PurchasePaymentStatus.Pending,
            PaymentMethod = PaymentMethod.CreditCard,
            AsaasPaymentId = "pay_200",
            AgentSubscriptionId = subscriptionId,
            UserId = OwnerId,
            CreatedAt = Now.AddMinutes(-2),
            Agent = _ctx.Agent
        });

    // ---------- ApplyAsync ----------

    [Fact]
    public async Task Apply_ShouldCreditTheTokens_MarkPaid_AndSendTheEmail_OnlyOnce()
    {
        var purchase = _ctx.SeedTokenPurchase(method: PaymentMethod.CreditCard);
        var remote = Payment(billingType: AsaasBillingType.CREDIT_CARD);
        remote.CreditCard = new AsaasCreditCardResult { CreditCardNumber = "8829", CreditCardBrand = "MASTERCARD" };

        var first = await Sut.ApplyAsync(purchase, remote);
        var second = await Sut.ApplyAsync(purchase, remote);

        Assert.Equal(PaymentEventOutcomes.Applied, first);
        Assert.Equal(PaymentEventOutcomes.Ignored, second);
        _ctx.Balances.Verify(b => b.AddExtraAsync(AgentId, 5_000_000), Times.Once);
        _ctx.TokenPackRepo.Verify(r => r.AddAsync(It.IsAny<AgentTokenPack>()), Times.Once);
        Assert.Equal(PurchasePaymentStatus.Paid, purchase.PaymentStatus);
        Assert.Equal(PurchasePaymentStatus.Paid, _ctx.Purchases.DbStatus[purchase.AgentPurchaseId]);
        Assert.Equal(Now, purchase.PaidAt);
        Assert.Equal(Now, purchase.AppliedAt);
        Assert.Equal("8829", purchase.CardLast4);
        Assert.Equal("MASTERCARD", purchase.CardBrand);
        _ctx.Emails.Verify(e => e.EnqueueTokensPurchased(_ctx.Owner, _ctx.Agent, 5_000_000, _ctx.ExtraBalance, "Rodrigo", Now,
            "Pagamento confirmado no cartão MASTERCARD final 8829 em 08/12/2026 12:00."), Times.Once);
    }

    [Fact]
    public async Task Apply_ShouldDoNothing_WhenAnotherRequestAlreadyClaimedThePurchase()
    {
        var purchase = _ctx.SeedTokenPurchase();
        _ctx.Purchases.Applied.Add(purchase.AgentPurchaseId);

        var outcome = await Sut.ApplyAsync(purchase, Payment());

        Assert.Equal(PaymentEventOutcomes.Ignored, outcome);
        _ctx.Balances.Verify(b => b.AddExtraAsync(It.IsAny<long>(), It.IsAny<long>()), Times.Never);
        _ctx.Emails.VerifyNoOtherCalls();
        Assert.Equal(PurchasePaymentStatus.Pending, purchase.PaymentStatus);
    }

    [Theory]
    [InlineData(24.74)]
    [InlineData(25.00)]
    [InlineData(0.01)]
    public async Task Apply_ShouldMarkReview_AndNotRelease_WhenTheAmountDiffers(double received)
    {
        var purchase = _ctx.SeedTokenPurchase();

        var outcome = await Sut.ApplyAsync(purchase, Payment(value: (decimal)received));
        var again = await Sut.ApplyAsync(purchase, Payment(value: 24.75m));

        Assert.Equal(PaymentEventOutcomes.AmountMismatch, outcome);
        Assert.Equal(PaymentEventOutcomes.AmountMismatch, again);
        Assert.Equal(PurchasePaymentStatus.Review, purchase.PaymentStatus);
        Assert.Equal(PurchasePaymentStatus.Review, _ctx.Purchases.DbStatus[purchase.AgentPurchaseId]);
        Assert.Null(purchase.AppliedAt);
        Assert.Empty(_ctx.Purchases.Applied);
        _ctx.Balances.Verify(b => b.AddExtraAsync(It.IsAny<long>(), It.IsAny<long>()), Times.Never);
        _ctx.Emails.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Apply_ShouldMarkReview_WhenThePurchaseHasNoAmount()
    {
        var purchase = _ctx.SeedTokenPurchase();
        purchase.Amount = null;

        Assert.Equal(PaymentEventOutcomes.AmountMismatch, await Sut.ApplyAsync(purchase, Payment()));
        Assert.Equal(PurchasePaymentStatus.Review, purchase.PaymentStatus);
    }

    [Theory]
    [InlineData(AsaasPaymentStatus.PENDING)]
    [InlineData(AsaasPaymentStatus.OVERDUE)]
    [InlineData(AsaasPaymentStatus.REFUNDED)]
    public async Task Apply_ShouldIgnore_WhenTheAsaasDoesNotReportItPaid(string status)
    {
        var purchase = _ctx.SeedTokenPurchase();

        Assert.Equal(PaymentEventOutcomes.Ignored, await Sut.ApplyAsync(purchase, Payment(status: status)));
        _ctx.Balances.Verify(b => b.AddExtraAsync(It.IsAny<long>(), It.IsAny<long>()), Times.Never);
    }

    [Theory]
    [InlineData(PurchasePaymentStatus.Paid)]
    [InlineData(PurchasePaymentStatus.Refunded)]
    public async Task Apply_ShouldIgnore_PaidOrRefundedPurchases(PurchasePaymentStatus status)
    {
        var purchase = _ctx.SeedTokenPurchase(status: status);

        Assert.Equal(PaymentEventOutcomes.Ignored, await Sut.ApplyAsync(purchase, Payment()));
    }

    [Fact]
    public async Task Apply_ShouldNotUndoTheCredit_WhenTheEmailFails()
    {
        var purchase = _ctx.SeedTokenPurchase();
        _ctx.Emails.Setup(e => e.EnqueueTokensPurchased(It.IsAny<User>(), It.IsAny<Agent>(), It.IsAny<long>(), It.IsAny<long>(),
            It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<string>())).Throws(new InvalidOperationException("fila cheia"));

        var outcome = await Sut.ApplyAsync(purchase, Payment());

        Assert.Equal(PaymentEventOutcomes.Applied, outcome);
        Assert.Equal(PurchasePaymentStatus.Paid, purchase.PaymentStatus);
        _ctx.Balances.Verify(b => b.AddExtraAsync(AgentId, 5_000_000), Times.Once);
    }

    [Fact]
    public async Task Apply_ShouldRunInsideATransaction()
    {
        var purchase = _ctx.SeedTokenPurchase();

        await Sut.ApplyAsync(purchase, Payment());

        _ctx.UnitOfWork.Verify(u => u.ExecuteInTransactionAsync(It.IsAny<Func<Task>>()), Times.Once);
    }

    [Fact]
    public async Task Apply_ShouldApplyThePlan_ActivateTheSubscription_AndSendThePlanEmail()
    {
        var purchase = SeedPlanPurchase();
        var remote = Payment(id: "pay_200", value: 990m, billingType: AsaasBillingType.CREDIT_CARD);

        var outcome = await Sut.ApplyAsync(purchase, remote);

        Assert.Equal(PaymentEventOutcomes.Applied, outcome);
        Assert.Equal(PlanKeys.Business, _ctx.Agent.PlanKey);
        Assert.Equal(Now, _ctx.Agent.PlanStartedAt);
        Hook.Verify(h => h.OnPlanPurchasePaidAsync(purchase, _ctx.Agent, remote, Now), Times.Once);
        Hook.Verify(h => h.AfterSubscriptionPurchasePaidAsync(purchase, _ctx.Agent, Now), Times.Once);
        _ctx.Emails.Verify(e => e.EnqueuePlanChanged(_ctx.Owner, _ctx.Agent, purchase, It.Is<PlanDefinition>(p => p.Key == PlanKeys.Free),
            It.Is<PlanDefinition>(p => p.Key == PlanKeys.Business), It.IsAny<IReadOnlyList<PlanFeature>>(), It.IsAny<IReadOnlyList<PlanFeature>>(),
            It.IsAny<string>(), It.Is<string>(n => n.StartsWith("Pagamento confirmado no cartão"))), Times.Once);
        _ctx.Balances.Verify(b => b.AddExtraAsync(It.IsAny<long>(), It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task Apply_ShouldRenewThroughTheHook_WithoutTheChangeEmail()
    {
        var purchase = SeedPlanPurchase(PurchaseType.Renewal);

        var outcome = await Sut.ApplyAsync(purchase, Payment(id: "pay_200", value: 990m));

        Assert.Equal(PaymentEventOutcomes.Applied, outcome);
        Hook.Verify(h => h.OnRenewalPaidAsync(purchase, _ctx.Agent, It.IsAny<AsaasPaymentInfo>(), Now), Times.Once);
        Hook.Verify(h => h.OnPlanPurchasePaidAsync(It.IsAny<AgentPurchase>(), It.IsAny<Agent>(), It.IsAny<AsaasPaymentInfo>(), It.IsAny<DateTime>()), Times.Never);
        Hook.Verify(h => h.AfterSubscriptionPurchasePaidAsync(purchase, _ctx.Agent, Now), Times.Once);
        Assert.Equal(PlanKeys.Free, _ctx.Agent.PlanKey);
        _ctx.Emails.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Apply_ShouldStillReturnApplied_WhenTheAfterHookFails()
    {
        var purchase = SeedPlanPurchase(PurchaseType.Renewal);
        Hook.Setup(h => h.AfterSubscriptionPurchasePaidAsync(It.IsAny<AgentPurchase>(), It.IsAny<Agent>(), It.IsAny<DateTime>()))
            .ThrowsAsync(new InvalidOperationException("x"));

        Assert.Equal(PaymentEventOutcomes.Applied, await Sut.ApplyAsync(purchase, Payment(id: "pay_200", value: 990m)));
    }

    // ---------- MarkAsync ----------

    [Theory]
    [InlineData(PurchasePaymentStatus.Refused)]
    [InlineData(PurchasePaymentStatus.Expired)]
    [InlineData(PurchasePaymentStatus.Canceled)]
    public async Task Mark_ShouldClosePendingPurchases_AndNotifyTheHook(PurchasePaymentStatus status)
    {
        var purchase = _ctx.SeedTokenPurchase();

        Assert.True(await Sut.MarkAsync(purchase, status));
        Assert.False(await Sut.MarkAsync(purchase, status));

        Assert.Equal(status, purchase.PaymentStatus);
        Assert.Equal(status, _ctx.Purchases.DbStatus[purchase.AgentPurchaseId]);
        Hook.Verify(h => h.OnPurchaseClosedAsync(purchase, status, Now), Times.Once);
    }

    [Fact]
    public async Task Mark_ShouldNotTouchAPurchaseAlreadyChangedInTheDatabase()
    {
        var purchase = _ctx.SeedTokenPurchase();
        _ctx.Purchases.DbStatus[purchase.AgentPurchaseId] = PurchasePaymentStatus.Paid;

        Assert.False(await Sut.MarkAsync(purchase, PurchasePaymentStatus.Expired));
        Assert.Equal(PurchasePaymentStatus.Pending, purchase.PaymentStatus);
    }

    [Theory]
    [InlineData(PurchasePaymentStatus.Paid)]
    [InlineData(PurchasePaymentStatus.Review)]
    [InlineData(PurchasePaymentStatus.Refunded)]
    public async Task Mark_ShouldRefuseStatusesThatAreNotClosures(PurchasePaymentStatus status)
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Sut.MarkAsync(_ctx.SeedTokenPurchase(), status));
    }

    [Fact]
    public async Task Mark_ShouldSwallowAHookFailure()
    {
        var purchase = _ctx.SeedTokenPurchase();
        Hook.Setup(h => h.OnPurchaseClosedAsync(It.IsAny<AgentPurchase>(), It.IsAny<PurchasePaymentStatus>(), It.IsAny<DateTime>()))
            .ThrowsAsync(new InvalidOperationException("x"));

        Assert.True(await Sut.MarkAsync(purchase, PurchasePaymentStatus.Canceled));
    }

    // ---------- RevertAsync ----------

    [Theory]
    [InlineData(7_000_000, 5_000_000)]
    [InlineData(2_000_000, 2_000_000)]
    public async Task Revert_ShouldDebitTheSmallerOfThePackAndTheBalance(long balance, long debited)
    {
        _ctx.ExtraBalance = balance;
        var purchase = _ctx.SeedTokenPurchase(status: PurchasePaymentStatus.Paid);

        Assert.True(await Sut.RevertAsync(purchase));

        _ctx.Balances.Verify(b => b.DebitExtraAsync(AgentId, debited), Times.Once);
        Assert.Equal(PurchasePaymentStatus.Refunded, purchase.PaymentStatus);
        Assert.Equal(PurchasePaymentStatus.Refunded, _ctx.Purchases.DbStatus[purchase.AgentPurchaseId]);
    }

    [Fact]
    public async Task Revert_ShouldNotDebit_WhenTheBalanceIsEmpty()
    {
        _ctx.ExtraBalance = 0;
        var purchase = _ctx.SeedTokenPurchase(status: PurchasePaymentStatus.Paid);

        Assert.True(await Sut.RevertAsync(purchase));

        _ctx.Balances.Verify(b => b.DebitExtraAsync(It.IsAny<long>(), It.IsAny<long>()), Times.Never);
        Assert.Equal(PurchasePaymentStatus.Refunded, purchase.PaymentStatus);
    }

    [Fact]
    public async Task Revert_ShouldHappenOnlyOnce()
    {
        var purchase = _ctx.SeedTokenPurchase(status: PurchasePaymentStatus.Paid);

        Assert.True(await Sut.RevertAsync(purchase));
        Assert.False(await Sut.RevertAsync(purchase));

        _ctx.Balances.Verify(b => b.DebitExtraAsync(AgentId, It.IsAny<long>()), Times.Once);
    }

    [Fact]
    public async Task Revert_ShouldIgnoreUnpaidPurchases()
    {
        Assert.False(await Sut.RevertAsync(_ctx.SeedTokenPurchase()));
        _ctx.Balances.Verify(b => b.DebitExtraAsync(It.IsAny<long>(), It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task Revert_ShouldCancelTheSubscription_ForAPlanPurchase()
    {
        var purchase = SeedPlanPurchase();
        purchase.PaymentStatus = PurchasePaymentStatus.Paid;
        _ctx.Purchases.DbStatus[purchase.AgentPurchaseId] = PurchasePaymentStatus.Paid;

        Assert.True(await Sut.RevertAsync(purchase));

        Hook.Verify(h => h.OnPlanRefundedAsync(purchase, _ctx.Agent, Now), Times.Once);
        _ctx.Balances.Verify(b => b.DebitExtraAsync(It.IsAny<long>(), It.IsAny<long>()), Times.Never);
    }

    // ---------- SyncAsync ----------

    [Fact]
    public async Task Sync_ShouldCancel_WhenThePaymentNoLongerExists()
    {
        var gone = _ctx.SeedTokenPurchase();
        var deleted = _ctx.SeedTokenPurchase(tokens: 10_000_000, amount: 49.5m, paymentId: "pay_101");
        var remote = Payment(id: "pay_101", status: AsaasPaymentStatus.PENDING);
        remote.Deleted = true;

        Assert.Equal(PaymentEventOutcomes.Applied, await Sut.SyncAsync(gone, null));
        Assert.Equal(PaymentEventOutcomes.Applied, await Sut.SyncAsync(deleted, remote));
        Assert.Equal(PurchasePaymentStatus.Canceled, gone.PaymentStatus);
        Assert.Equal(PurchasePaymentStatus.Canceled, deleted.PaymentStatus);
        Assert.Equal(PaymentEventOutcomes.Ignored, await Sut.SyncAsync(gone, null));
    }

    [Theory]
    [InlineData(AsaasPaymentStatus.CONFIRMED)]
    [InlineData(AsaasPaymentStatus.RECEIVED)]
    [InlineData(AsaasPaymentStatus.RECEIVED_IN_CASH)]
    public async Task Sync_ShouldApply_WhenPaid(string status)
    {
        var purchase = _ctx.SeedTokenPurchase();

        Assert.Equal(PaymentEventOutcomes.Applied, await Sut.SyncAsync(purchase, Payment(status: status)));
        Assert.Equal(PurchasePaymentStatus.Paid, purchase.PaymentStatus);
    }

    [Theory]
    [InlineData(AsaasPaymentStatus.REFUNDED)]
    [InlineData(AsaasPaymentStatus.CHARGEBACK_REQUESTED)]
    [InlineData(AsaasPaymentStatus.CHARGEBACK_DISPUTE)]
    public async Task Sync_ShouldRevert_WhenRefundedOrChargedBack(string status)
    {
        var purchase = _ctx.SeedTokenPurchase(status: PurchasePaymentStatus.Paid);

        Assert.Equal(PaymentEventOutcomes.Applied, await Sut.SyncAsync(purchase, Payment(status: status)));
        Assert.Equal(PurchasePaymentStatus.Refunded, purchase.PaymentStatus);
    }

    [Theory]
    [InlineData(AsaasWebhookEvents.PAYMENT_CREDIT_CARD_CAPTURE_REFUSED)]
    [InlineData(AsaasWebhookEvents.PAYMENT_REPROVED_BY_RISK_ANALYSIS)]
    public async Task Sync_ShouldMarkRefused_OnARefusalEvent(string eventName)
    {
        var purchase = _ctx.SeedTokenPurchase(method: PaymentMethod.CreditCard);

        var outcome = await Sut.SyncAsync(purchase, Payment(status: AsaasPaymentStatus.PENDING), eventName);

        Assert.Equal(PaymentEventOutcomes.Applied, outcome);
        Assert.Equal(PurchasePaymentStatus.Refused, purchase.PaymentStatus);
    }

    [Fact]
    public async Task Sync_ShouldExpireAPendingOneOffPurchase_WhenOverdue()
    {
        var purchase = _ctx.SeedTokenPurchase();

        Assert.Equal(PaymentEventOutcomes.Applied, await Sut.SyncAsync(purchase, Payment(status: AsaasPaymentStatus.OVERDUE)));
        Assert.Equal(PurchasePaymentStatus.Expired, purchase.PaymentStatus);
        Hook.Verify(h => h.OnRenewalOverdueAsync(It.IsAny<AgentPurchase>(), It.IsAny<AsaasPaymentInfo>(), It.IsAny<DateTime>()), Times.Never);
    }

    [Fact]
    public async Task Sync_ShouldSendAnOverdueRenewalToTheSubscription_KeepingItPending()
    {
        var purchase = SeedPlanPurchase(PurchaseType.Renewal);
        Hook.Setup(h => h.OnRenewalOverdueAsync(purchase, It.IsAny<AsaasPaymentInfo>(), Now)).ReturnsAsync(true);

        var outcome = await Sut.SyncAsync(purchase, Payment(id: "pay_200", status: AsaasPaymentStatus.OVERDUE, value: 990m));

        Assert.Equal(PaymentEventOutcomes.Applied, outcome);
        Assert.Equal(PurchasePaymentStatus.Pending, purchase.PaymentStatus);
    }

    [Theory]
    [InlineData(AsaasPaymentStatus.PENDING)]
    [InlineData(AsaasPaymentStatus.AWAITING_RISK_ANALYSIS)]
    public async Task Sync_ShouldIgnore_WhileStillPending(string status)
    {
        var purchase = _ctx.SeedTokenPurchase();

        Assert.Equal(PaymentEventOutcomes.Ignored, await Sut.SyncAsync(purchase, Payment(status: status)));
        Assert.Equal(PurchasePaymentStatus.Pending, purchase.PaymentStatus);
    }
}
