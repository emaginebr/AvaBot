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
            GatewayPaymentId = "pay_200",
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
        Assert.Single(_ctx.TokenLotRepo.Items, l => l.Source == TokenLotSource.Purchase && l.TokensGranted == 5_000_000);
        _ctx.TokenPackRepo.Verify(r => r.AddAsync(It.IsAny<AgentTokenPack>()), Times.Once);
        Assert.Equal(PurchasePaymentStatus.Paid, purchase.PaymentStatus);
        Assert.Equal(PurchasePaymentStatus.Paid, _ctx.Purchases.DbStatus[purchase.AgentPurchaseId]);
        Assert.Equal(Now, purchase.PaidAt);
        Assert.Equal(Now, purchase.AppliedAt);
        Assert.Equal("8829", purchase.CardLast4);
        Assert.Equal("MASTERCARD", purchase.CardBrand);
        // Feature 033: saldo valido depois da compra e validade do lote (720 h).
        _ctx.Emails.Verify(e => e.EnqueueTokensPurchased(_ctx.Owner, _ctx.Agent, 5_000_000, _ctx.ExtraBalance + 5_000_000, "Rodrigo", Now,
            "Pagamento confirmado no cartão MASTERCARD final 8829 em 08/12/2026 12:00.", Now.AddHours(720)), Times.Once);
    }

    [Fact]
    public async Task Apply_ShouldDoNothing_WhenAnotherRequestAlreadyClaimedThePurchase()
    {
        var purchase = _ctx.SeedTokenPurchase();
        _ctx.Purchases.Applied.Add(purchase.AgentPurchaseId);

        var outcome = await Sut.ApplyAsync(purchase, Payment());

        Assert.Equal(PaymentEventOutcomes.Ignored, outcome);
        Assert.DoesNotContain(_ctx.TokenLotRepo.Items, l => l.Source == TokenLotSource.Purchase);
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
        Assert.DoesNotContain(_ctx.TokenLotRepo.Items, l => l.Source == TokenLotSource.Purchase);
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
        Assert.DoesNotContain(_ctx.TokenLotRepo.Items, l => l.Source == TokenLotSource.Purchase);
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
            It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<string>(), It.IsAny<DateTime?>())).Throws(new InvalidOperationException("fila cheia"));

        var outcome = await Sut.ApplyAsync(purchase, Payment());

        Assert.Equal(PaymentEventOutcomes.Applied, outcome);
        Assert.Equal(PurchasePaymentStatus.Paid, purchase.PaymentStatus);
        Assert.Single(_ctx.TokenLotRepo.Items, l => l.Source == TokenLotSource.Purchase && l.TokensGranted == 5_000_000);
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
        // Feature 033: o periodo comeca as 00:00 de Brasilia do dia da confirmacao.
        Assert.Equal(new DateTime(2026, 12, 8, 3, 0, 0, DateTimeKind.Utc), _ctx.Agent.PlanStartedAt);
        Hook.Verify(h => h.OnPlanPurchasePaidAsync(purchase, _ctx.Agent, remote, Now), Times.Once);
        Hook.Verify(h => h.AfterSubscriptionPurchasePaidAsync(purchase, _ctx.Agent, Now), Times.Once);
        _ctx.Emails.Verify(e => e.EnqueuePlanChanged(_ctx.Owner, _ctx.Agent, purchase, It.Is<PlanDefinition>(p => p.Key == PlanKeys.Free),
            It.Is<PlanDefinition>(p => p.Key == PlanKeys.Business), It.IsAny<IReadOnlyList<PlanFeature>>(), It.IsAny<IReadOnlyList<PlanFeature>>(),
            It.IsAny<string>(), It.Is<string>(n => n.StartsWith("Pagamento confirmado no cartão"))), Times.Once);
        Assert.DoesNotContain(_ctx.TokenLotRepo.Items, l => l.Source == TokenLotSource.Purchase);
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

    // Feature 033: o estorno retira o que resta do lote do pacote (Refund); o consumido nao e cobrado de volta.
    private AgentTokenLot SeedPurchaseLot(AgentPurchase purchase, long used = 0)
    {
        var lot = new AgentTokenLot
        {
            AgentId = AgentId,
            Source = TokenLotSource.Purchase,
            AgentPurchaseId = purchase.AgentPurchaseId,
            TokensGranted = purchase.Tokens ?? 0,
            TokensUsed = used,
            StartsAt = Now.AddDays(-1),
            ExpiresAt = Now.AddDays(29),
            CreatedAt = Now.AddDays(-1)
        };
        _ctx.TokenLotRepo.Items.Add(lot);
        return lot;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3_000_000)]
    public async Task Revert_ShouldRevokeThePackLot_KeepingWhatWasUsed(long used)
    {
        var purchase = _ctx.SeedTokenPurchase(status: PurchasePaymentStatus.Paid);
        var lot = SeedPurchaseLot(purchase, used);

        Assert.True(await Sut.RevertAsync(purchase));

        Assert.Equal(Now, lot.RevokedAt);
        Assert.Equal(TokenLotRevokeReason.Refund, lot.RevokeReason);
        Assert.Equal(used, lot.TokensUsed);
        Assert.Equal(PurchasePaymentStatus.Refunded, purchase.PaymentStatus);
        Assert.Equal(PurchasePaymentStatus.Refunded, _ctx.Purchases.DbStatus[purchase.AgentPurchaseId]);
    }

    [Fact]
    public async Task Revert_ShouldStillRefund_WhenThePackHasNoLot()
    {
        var purchase = _ctx.SeedTokenPurchase(status: PurchasePaymentStatus.Paid);

        Assert.True(await Sut.RevertAsync(purchase));

        Assert.Empty(_ctx.TokenLotRepo.Items);
        Assert.Equal(PurchasePaymentStatus.Refunded, purchase.PaymentStatus);
    }

    [Fact]
    public async Task Revert_ShouldHappenOnlyOnce()
    {
        var purchase = _ctx.SeedTokenPurchase(status: PurchasePaymentStatus.Paid);
        var lot = SeedPurchaseLot(purchase);

        Assert.True(await Sut.RevertAsync(purchase));
        _ctx.Time.Now = _ctx.Time.Now.AddMinutes(5);
        Assert.False(await Sut.RevertAsync(purchase));

        Assert.Equal(Now, lot.RevokedAt);
    }

    [Fact]
    public async Task Revert_ShouldIgnoreUnpaidPurchases()
    {
        var purchase = _ctx.SeedTokenPurchase();
        var lot = SeedPurchaseLot(purchase);

        Assert.False(await Sut.RevertAsync(purchase));
        Assert.Null(lot.RevokedAt);
    }

    [Fact]
    public async Task Revert_ShouldCancelTheSubscription_ForAPlanPurchase()
    {
        var purchase = SeedPlanPurchase();
        purchase.PaymentStatus = PurchasePaymentStatus.Paid;
        _ctx.Purchases.DbStatus[purchase.AgentPurchaseId] = PurchasePaymentStatus.Paid;
        var planLot = new AgentTokenLot
        {
            AgentId = AgentId, Source = TokenLotSource.Plan, AgentPurchaseId = purchase.AgentPurchaseId, TokensGranted = 3_000_000,
            StartsAt = Now.AddDays(-1), ExpiresAt = Now.AddDays(29), CreatedAt = Now.AddDays(-1)
        };
        _ctx.TokenLotRepo.Items.Add(planLot);

        Assert.True(await Sut.RevertAsync(purchase));

        Hook.Verify(h => h.OnPlanRefundedAsync(purchase, _ctx.Agent, Now), Times.Once);
        Assert.Equal(TokenLotRevokeReason.PlanRefund, planLot.RevokeReason);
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

    // ---------- Feature 033 (T037): confirmacao completa com o SubscriptionService real ----------

    private static DateTime Midnight(int year, int month, int day) => new(year, month, day, 3, 0, 0, DateTimeKind.Utc);

    /// <summary>Contexto sem o hook falso: o PaymentApplyService chama o SubscriptionService de verdade.</summary>
    private static (PaymentTestContext Ctx, AgentSubscription Subscription, AgentPurchase Purchase) FirstSubscriptionPayment(
        BillingCycle cycle = BillingCycle.Monthly, string planKey = PlanKeys.Business)
    {
        var ctx = new PaymentTestContext();
        var subscription = ctx.SeedSubscription(planKey, cycle, AgentSubscriptionStatus.Pending, "sub_new");
        var purchase = ctx.Purchases.Seed(new AgentPurchase
        {
            AgentId = AgentId,
            Type = PurchaseType.Upgrade,
            FromPlanKey = PlanKeys.Free,
            ToPlanKey = planKey,
            BillingCycle = cycle,
            Amount = subscription.Value,
            PaymentStatus = PurchasePaymentStatus.Pending,
            PaymentMethod = PaymentMethod.CreditCard,
            GatewayPaymentId = "pay_200",
            AgentSubscriptionId = subscription.AgentSubscriptionId,
            UserId = OwnerId,
            CreatedAt = Now.AddMinutes(-2),
            Agent = ctx.Agent
        });
        return (ctx, subscription, purchase);
    }

    private static AgentPurchase SeedRenewal(PaymentTestContext ctx, AgentSubscription subscription, decimal amount)
    {
        return ctx.Purchases.Seed(new AgentPurchase
        {
            AgentId = AgentId,
            Type = PurchaseType.Renewal,
            FromPlanKey = subscription.PlanKey,
            ToPlanKey = subscription.PlanKey,
            BillingCycle = subscription.BillingCycle,
            Amount = amount,
            PaymentStatus = PurchasePaymentStatus.Pending,
            PaymentMethod = PaymentMethod.CreditCard,
            GatewayPaymentId = "pay_300",
            AgentSubscriptionId = subscription.AgentSubscriptionId,
            UserId = OwnerId,
            CreatedAt = Now.AddMinutes(-2),
            Agent = ctx.Agent
        });
    }

    private static void VerifyRepositioned(PaymentTestContext ctx, string gatewayId, string nextDueDate) =>
        ctx.AsaasMock.Verify(a => a.UpdateSubscriptionAsync(gatewayId,
            It.Is<AsaasSubscriptionUpdateRequest>(r => r.NextDueDate == nextDueDate && r.UpdatePendingPayments == true),
            It.IsAny<CancellationToken>()), Times.Once);

    [Fact]
    public async Task Apply_FirstMonthlyPayment_ShouldOpenThirtyDays_CreateThePlanLot_AndRepositionTheAsaas()
    {
        // Confirmado em 08/12 (12:00 de Brasilia): vence 07/01, cobertura ate 08/01 00:00.
        var (ctx, subscription, purchase) = FirstSubscriptionPayment();

        var outcome = await ctx.Apply.ApplyAsync(purchase, Payment("pay_200", value: subscription.Value, billingType: AsaasBillingType.CREDIT_CARD,
            subscription: "sub_new"));

        Assert.Equal(PaymentEventOutcomes.Applied, outcome);
        Assert.Equal(PlanKeys.Business, ctx.Agent.PlanKey);
        Assert.Equal(Midnight(2026, 12, 8), ctx.Agent.PlanStartedAt);
        Assert.Equal(Midnight(2027, 1, 8), ctx.Agent.PlanRenewsAt);
        Assert.Equal(AgentSubscriptionStatus.Active, subscription.Status);
        Assert.Equal(new DateOnly(2027, 1, 7), subscription.NextDueDate);
        var lot = Assert.Single(ctx.TokenLotRepo.Items);
        Assert.Equal(TokenLotSource.Plan, lot.Source);
        Assert.Equal(purchase.AgentPurchaseId, lot.AgentPurchaseId);
        Assert.Equal(3_000_000, lot.TokensGranted);
        Assert.Equal(Midnight(2026, 12, 8), lot.StartsAt);
        Assert.Equal(Midnight(2027, 1, 8), lot.ExpiresAt);
        VerifyRepositioned(ctx, "sub_new", "2027-01-07");
    }

    [Fact]
    public async Task Apply_FirstAnnualPayment_ShouldCreateTwelveLots_AndDueIn360Days()
    {
        var (ctx, subscription, purchase) = FirstSubscriptionPayment(BillingCycle.Annual, PlanKeys.Max);

        await ctx.Apply.ApplyAsync(purchase, Payment("pay_200", value: subscription.Value, subscription: "sub_new"));

        // 08/12/2026 + 360 dias = 03/12/2027; plan_renews_at = 04/12/2027 00:00 de Brasilia.
        Assert.Equal(Midnight(2027, 12, 4), ctx.Agent.PlanRenewsAt);
        Assert.Equal(new DateOnly(2027, 12, 3), subscription.NextDueDate);
        var lots = ctx.TokenLotRepo.Items.OrderBy(l => l.StartsAt).ToList();
        Assert.Equal(12, lots.Count);
        Assert.All(lots, l => Assert.Equal(10_000_000, l.TokensGranted));
        for (var k = 1; k < lots.Count; k++)
            Assert.Equal(lots[k - 1].ExpiresAt, lots[k].StartsAt);
        Assert.Equal(Midnight(2027, 12, 4), lots[^1].ExpiresAt);
        VerifyRepositioned(ctx, "sub_new", "2027-12-03");
    }

    [Fact]
    public async Task Apply_RenewalPaidInAdvance_ShouldGlueThePeriod_AndReleaseTheLotAtTheEndOfTheCoverage()
    {
        var ctx = new PaymentTestContext();
        ctx.Agent.PlanKey = PlanKeys.Business;
        ctx.Agent.PlanRenewsAt = Midnight(2026, 12, 15); // vence 14/12
        var subscription = ctx.SeedSubscription();
        var renewal = SeedRenewal(ctx, subscription, subscription.Value);

        await ctx.Apply.ApplyAsync(renewal, Payment("pay_300", value: subscription.Value, subscription: "sub_1", dueDate: "2026-12-14"));

        // S = 14/12, V = 13/01; o lote novo so libera em 15/12 00:00.
        Assert.Equal(Midnight(2026, 12, 14), ctx.Agent.PlanStartedAt);
        Assert.Equal(Midnight(2027, 1, 14), ctx.Agent.PlanRenewsAt);
        Assert.Equal(new DateOnly(2027, 1, 13), subscription.NextDueDate);
        var lot = Assert.Single(ctx.TokenLotRepo.Items);
        Assert.Equal(Midnight(2026, 12, 15), lot.StartsAt);
        Assert.Equal(TokenLotEnumNames.Scheduled, lot.StatusAt(Now));
        VerifyRepositioned(ctx, "sub_1", "2027-01-13");
    }

    [Fact]
    public async Task Apply_LateRenewal_ShouldStartOnTheConfirmation_AndUnfreezeTheAgent()
    {
        var ctx = new PaymentTestContext();
        ctx.Agent.PlanKey = PlanKeys.Business;
        ctx.Agent.PlanRenewsAt = Midnight(2026, 12, 3); // venceu em 02/12: congelado
        var subscription = ctx.SeedSubscription(status: AgentSubscriptionStatus.Overdue);
        subscription.OverdueSince = new DateOnly(2026, 12, 2);
        var renewal = SeedRenewal(ctx, subscription, subscription.Value);
        Assert.True((await ctx.Freeze.GetAsync(ctx.Agent)).Frozen);

        await ctx.Apply.ApplyAsync(renewal, Payment("pay_300", value: subscription.Value, subscription: "sub_1", dueDate: "2026-12-02"));

        Assert.Equal(Midnight(2026, 12, 8), ctx.Agent.PlanStartedAt);
        Assert.Equal(Midnight(2027, 1, 8), ctx.Agent.PlanRenewsAt);
        Assert.Equal(new DateOnly(2027, 1, 7), subscription.NextDueDate);
        Assert.Equal(AgentSubscriptionStatus.Active, subscription.Status);
        Assert.Equal(TokenLotEnumNames.Active, Assert.Single(ctx.TokenLotRepo.Items).StatusAt(Now));
        Assert.False((await ctx.Freeze.GetAsync(ctx.Agent)).Frozen);
        VerifyRepositioned(ctx, "sub_1", "2027-01-07");
    }

    [Fact]
    public async Task Apply_ShouldKeepTheConfirmation_WhenRepositioningTheAsaasFails()
    {
        var (ctx, subscription, purchase) = FirstSubscriptionPayment();
        ctx.AsaasMock.Setup(a => a.UpdateSubscriptionAsync(It.IsAny<string>(), It.IsAny<AsaasSubscriptionUpdateRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AvaBot.Infra.Interfaces.AppServices.AsaasException("Asaas: HTTP 503.", System.Net.HttpStatusCode.ServiceUnavailable));

        var outcome = await ctx.Apply.ApplyAsync(purchase, Payment("pay_200", value: subscription.Value, subscription: "sub_new"));

        Assert.Equal(PaymentEventOutcomes.Applied, outcome);
        Assert.Equal(PurchasePaymentStatus.Paid, purchase.PaymentStatus);
        Assert.Equal(PlanKeys.Business, ctx.Agent.PlanKey);
        Assert.Equal(AgentSubscriptionStatus.Active, subscription.Status);
        Assert.Equal(new DateOnly(2027, 1, 7), subscription.NextDueDate);
        Assert.Single(ctx.TokenLotRepo.Items);
        Assert.Contains(ctx.Logs.Entries, e => e.Level == Microsoft.Extensions.Logging.LogLevel.Warning && e.Text.Contains("nao reposicionada"));
    }

    [Fact]
    public async Task Apply_Upgrade_ShouldReplaceTheOldPlanLots_AndStartOnTheConfirmation()
    {
        var ctx = new PaymentTestContext();
        ctx.Agent.PlanKey = PlanKeys.Pro;
        ctx.Agent.PlanRenewsAt = Midnight(2026, 12, 25);
        var old = new AgentTokenLot
        {
            AgentId = AgentId, Source = TokenLotSource.Plan, AgentPurchaseId = 1, PlanKey = PlanKeys.Pro, TokensGranted = 1_000_000,
            TokensUsed = 200_000, StartsAt = Midnight(2026, 11, 25), ExpiresAt = Midnight(2026, 12, 25), CreatedAt = Midnight(2026, 11, 25)
        };
        ctx.TokenLotRepo.Items.Add(old);
        ctx.SeedSubscription(PlanKeys.Pro, gatewayId: "sub_old");
        var next = ctx.SeedSubscription(PlanKeys.Max, status: AgentSubscriptionStatus.Pending, gatewayId: "sub_new");
        var purchase = ctx.Purchases.Seed(new AgentPurchase
        {
            AgentId = AgentId, Type = PurchaseType.Upgrade, FromPlanKey = PlanKeys.Pro, ToPlanKey = PlanKeys.Max, BillingCycle = BillingCycle.Monthly,
            Amount = next.Value, PaymentStatus = PurchasePaymentStatus.Pending, PaymentMethod = PaymentMethod.CreditCard, GatewayPaymentId = "pay_200",
            AgentSubscriptionId = next.AgentSubscriptionId, UserId = OwnerId, CreatedAt = Now.AddMinutes(-2), Agent = ctx.Agent
        });

        await ctx.Apply.ApplyAsync(purchase, Payment("pay_200", value: next.Value, subscription: "sub_new"));

        Assert.Equal(TokenLotRevokeReason.Replaced, old.RevokeReason);
        Assert.Equal(Midnight(2026, 12, 8), ctx.Agent.PlanStartedAt);
        Assert.Equal(new DateOnly(2027, 1, 7), next.NextDueDate);
        var created = Assert.Single(ctx.TokenLotRepo.Items, l => l.AgentPurchaseId == purchase.AgentPurchaseId);
        Assert.Equal(10_000_000, created.TokensGranted);
        Assert.Equal(10_000_000, await ctx.TokenLots.GetAvailableTokensAsync(AgentId, Now) - ctx.ExtraBalance);
    }

    [Fact]
    public async Task Apply_TokenPack_ShouldCreateALotValidFor720Hours()
    {
        var purchase = _ctx.SeedTokenPurchase(tokens: 1_000_000, amount: 4.95m);

        await Sut.ApplyAsync(purchase, Payment(value: 4.95m));

        var lot = Assert.Single(_ctx.TokenLotRepo.Items);
        Assert.Equal(TokenLotSource.Purchase, lot.Source);
        Assert.Equal(purchase.AgentPurchaseId, lot.AgentPurchaseId);
        Assert.Equal(Now, lot.StartsAt);
        Assert.Equal(Now.AddHours(720), lot.ExpiresAt);
        Hook.Verify(h => h.AfterSubscriptionPurchasePaidAsync(It.IsAny<AgentPurchase>(), It.IsAny<Agent>(), It.IsAny<DateTime>()), Times.Never);
    }
}
