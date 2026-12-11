using System.Net;
using Moq;
using AvaBot.Application.Services;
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
/// Feature 032 (T038, research R6): inicio da assinatura (primeira, upgrade, mensal para anual). O plano so muda na
/// confirmacao; cartao aprovado ativa na resposta; recusa; assinatura pendente repetida.
/// </summary>
public class SubscriptionCheckoutServiceTest
{
    private readonly PaymentTestContext _ctx = new();
    private SubscriptionCheckoutService Sut => _ctx.SubscriptionCheckout;

    private AsaasSubscriptionRequest? _sent;
    private string? _sentCardNumber;
    private string? _sentToken;
    private bool _sentHolder;
    private readonly List<AsaasPaymentInfo> _firstCharges = new();

    public SubscriptionCheckoutServiceTest()
    {
        _ctx.AsaasMock.Setup(a => a.FindCustomerByCpfCnpjAsync(ValidCpf, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasCustomerInfo { Id = "cus_1" });
        _ctx.AsaasMock.Setup(a => a.CreateSubscriptionAsync(It.IsAny<AsaasSubscriptionRequest>(), It.IsAny<CancellationToken>()))
            .Callback<AsaasSubscriptionRequest, CancellationToken>((r, _) =>
            {
                _sent = r;
                _sentCardNumber = r.CreditCard?.Number;
                _sentToken = r.CreditCardToken;
                _sentHolder = r.CreditCardHolderInfo != null;
            })
            .ReturnsAsync((AsaasSubscriptionRequest r, CancellationToken _) => new AsaasSubscriptionInfo
            {
                Id = "sub_new",
                Value = r.Value,
                Cycle = r.Cycle,
                CreditCard = r.CreditCard == null ? null : new AsaasCreditCardResult { CreditCardNumber = "8829", CreditCardBrand = "MASTERCARD" }
            });
        _ctx.AsaasMock.Setup(a => a.ListSubscriptionPaymentsAsync("sub_new", It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new AsaasListResponse<AsaasPaymentInfo> { Data = _firstCharges.ToList() });
        _ctx.AsaasMock.Setup(a => a.GetPixQrCodeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasPixQrCodeInfo { Payload = "000201", EncodedImage = "iVBOR" });
        _ctx.AsaasMock.Setup(a => a.GetBoletoAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasBoletoInfo { IdentificationField = "23793.38128" });
    }

    private void FirstChargeIs(string status, decimal value, string billingType, string dueDate = "2026-12-08")
    {
        var payment = Payment("pay_first", status, value, billingType, "sub_new", dueDate);
        if (billingType == AsaasBillingType.CREDIT_CARD)
            payment.CreditCard = new AsaasCreditCardResult { CreditCardNumber = "8829", CreditCardBrand = "MASTERCARD" };
        _firstCharges.Add(payment);
    }

    private Task<PaymentCheckoutInfo> Start(string plan = PlanKeys.Business, string cycle = "monthly", PaymentInfo? payment = null,
        string? ip = RemoteIp, bool confirm = false, long userId = OwnerId) =>
        Sut.StartAsync(AgentId, userId, plan, cycle, confirm, payment ?? Card(), ip);

    // ---------- Cartao ----------

    [Fact]
    public async Task Start_WithApprovedCard_ShouldActivateAndApplyThePlan_InTheResponse()
    {
        FirstChargeIs(AsaasPaymentStatus.CONFIRMED, 990m, AsaasBillingType.CREDIT_CARD);

        var checkout = await Start();

        Assert.Equal("cus_1", _sent!.Customer);
        Assert.Equal(AsaasBillingType.CREDIT_CARD, _sent.BillingType);
        Assert.Equal(990m, _sent.Value);
        Assert.Equal(AsaasCycle.MONTHLY, _sent.Cycle);
        Assert.Equal("2026-12-08", _sent.NextDueDate);
        Assert.Equal("5162306219378829", _sentCardNumber);
        Assert.Equal(RemoteIp, _sent.RemoteIp);
        Assert.Null(_sent.CreditCard);
        Assert.Null(_sent.CreditCardHolderInfo);

        var subscription = Assert.Single(_ctx.Subscriptions.Items);
        Assert.Equal($"agent-subscription:{subscription.AgentSubscriptionId}", _sent.ExternalReference);
        Assert.Equal("sub_new", subscription.GatewaySubscriptionId);
        Assert.Equal(AgentSubscriptionStatus.Active, subscription.Status);
        Assert.Equal("8829", subscription.CardLast4);
        // Feature 033: confirmado em 08/12, V = 08/12 + 30 dias = 07/01; a proxima cobranca vence em V.
        Assert.Equal(new DateOnly(2027, 1, 7), subscription.NextDueDate);

        var purchase = Assert.Single(_ctx.Purchases.Items);
        Assert.Equal(PurchaseType.Upgrade, purchase.Type);
        Assert.Equal(PlanKeys.Free, purchase.FromPlanKey);
        Assert.Equal(PlanKeys.Business, purchase.ToPlanKey);
        Assert.Equal(PurchasePaymentStatus.Paid, purchase.PaymentStatus);
        Assert.Equal("pay_first", purchase.GatewayPaymentId);
        Assert.Equal(subscription.AgentSubscriptionId, purchase.AgentSubscriptionId);

        Assert.Equal(PlanKeys.Business, _ctx.Agent.PlanKey);
        Assert.Equal("paid", checkout.Status);
        Assert.Equal("8829", checkout.Card!.Last4);
        Assert.Equal(990m, checkout.Amount);
    }

    [Fact]
    public async Task Start_WithRefusedCard_ShouldThrow402_FailTheSubscription_AndKeepThePlan()
    {
        _ctx.AsaasMock.Setup(a => a.CreateSubscriptionAsync(It.IsAny<AsaasSubscriptionRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AsaasException("Asaas: dados recusados.", HttpStatusCode.BadRequest, new[] { "invalid_creditCard" }));

        var ex = await Assert.ThrowsAsync<PaymentRefusedException>(() => Start());

        Assert.Equal("refused", ex.Checkout!.Status);
        Assert.Equal(AgentSubscriptionStatus.Failed, _ctx.Subscriptions.Items.Single().Status);
        Assert.Equal(PurchasePaymentStatus.Refused, _ctx.Purchases.Items.Single().PaymentStatus);
        Assert.Equal(PlanKeys.Free, _ctx.Agent.PlanKey);
    }

    [Fact]
    public async Task Start_ShouldThrowUnavailable_AndFailTheSubscription_WhenTheAsaasFails()
    {
        _ctx.AsaasMock.Setup(a => a.CreateSubscriptionAsync(It.IsAny<AsaasSubscriptionRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AsaasException("Asaas: HTTP 500.", HttpStatusCode.InternalServerError));

        await Assert.ThrowsAsync<PaymentUnavailableException>(() => Start());

        Assert.Equal(AgentSubscriptionStatus.Failed, _ctx.Subscriptions.Items.Single().Status);
        Assert.Equal(PurchasePaymentStatus.Canceled, _ctx.Purchases.Items.Single().PaymentStatus);
    }

    [Fact]
    public async Task Start_WithCard_ShouldRequireTheRemoteIp()
    {
        var ex = await Assert.ThrowsAsync<ArgumentException>(() => Start(ip: null));

        Assert.Equal(TokenCheckoutService.RemoteIpMessage, ex.Message);
        Assert.Empty(_ctx.Subscriptions.Items);
    }

    // ---------- PIX e boleto ----------

    [Fact]
    public async Task Start_WithPix_ShouldKeepThePlan_UntilThePayment()
    {
        FirstChargeIs(AsaasPaymentStatus.PENDING, 990m, AsaasBillingType.PIX);

        var checkout = await Start(payment: Pix(), ip: null);

        Assert.Equal(AsaasBillingType.PIX, _sent!.BillingType);
        Assert.Equal("pending", checkout.Status);
        Assert.Equal("000201", checkout.Pix!.Payload);
        Assert.Equal(AgentSubscriptionStatus.Pending, _ctx.Subscriptions.Items.Single().Status);
        Assert.Equal(PlanKeys.Free, _ctx.Agent.PlanKey);
        Assert.Equal("pay_first", _ctx.Purchases.Items.Single().GatewayPaymentId);
    }

    [Fact]
    public async Task Start_WithBoleto_ShouldDueInThreeDays()
    {
        FirstChargeIs(AsaasPaymentStatus.PENDING, 990m, AsaasBillingType.BOLETO, "2026-12-11");

        var checkout = await Start(payment: Boleto(), ip: null);

        Assert.Equal("2026-12-11", _sent!.NextDueDate);
        Assert.Equal("23793.38128", checkout.Boleto!.IdentificationField);
        Assert.Equal(new DateOnly(2026, 12, 11), _ctx.Purchases.Items.Single().DueDate);
    }

    [Fact]
    public async Task Start_ShouldAnswerThatTheChargeIsBeingGenerated_WhenTheAsaasHasNotCreatedItYet()
    {
        var checkout = await Start(payment: Pix(), ip: null);

        Assert.Equal(SubscriptionCheckoutService.FirstChargePendingMessage, checkout.Message);
        Assert.Null(_ctx.Purchases.Items.Single().GatewayPaymentId);
        Assert.Equal("pending", checkout.Status);
    }

    [Fact]
    public async Task Start_Annual_ShouldChargeTheYearlyTotal()
    {
        FirstChargeIs(AsaasPaymentStatus.PENDING, 9504m, AsaasBillingType.PIX);

        await Start(cycle: "annual", payment: Pix(), ip: null);

        Assert.Equal(AsaasCycle.YEARLY, _sent!.Cycle);
        Assert.Equal(9504m, _sent.Value);
        Assert.Equal(BillingCycle.Annual, _ctx.Subscriptions.Items.Single().BillingCycle);
    }

    // ---------- Upgrade e troca de ciclo ----------

    [Fact]
    public async Task Start_Upgrade_ShouldReplaceTheCurrentSubscription_OnConfirmation()
    {
        _ctx.Agent.PlanKey = PlanKeys.Pro;
        var current = _ctx.SeedSubscription(PlanKeys.Pro, gatewayId: "sub_old");
        FirstChargeIs(AsaasPaymentStatus.CONFIRMED, 990m, AsaasBillingType.CREDIT_CARD);

        await Start();

        Assert.Equal(AgentSubscriptionStatus.Replaced, current.Status);
        _ctx.AsaasMock.Verify(a => a.DeleteSubscriptionAsync("sub_old", It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal(PlanKeys.Business, _ctx.Agent.PlanKey);
        Assert.Equal(PurchaseType.Upgrade, _ctx.Purchases.Items.Single().Type);
    }

    // ---------- Feature 035: credito de uma renovacao do mesmo plano paga antes do vencimento ----------

    [Fact]
    public async Task Start_Upgrade_ShouldCreditTheEarlyPaidRenewalInFull_AndRevokeItsScheduledLot_OnConfirmation()
    {
        // Business (R$ 990) pago em 10/11 vence em 10/12 (plan_renews_at = 11/12 00:00 de Brasilia); a renovacao do mesmo plano foi
        // paga em 08/12, antes do vencimento: o lote dela comeca so em 11/12. O upgrade e feito em 08/12 (Now), 29o dia do periodo.
        var currentEnd = new DateTime(2026, 12, 11, 3, 0, 0, DateTimeKind.Utc);
        var renewalEnd = new DateTime(2027, 1, 10, 3, 0, 0, DateTimeKind.Utc);
        _ctx.Agent.PlanKey = PlanKeys.Business;
        _ctx.Agent.PlanStartedAt = currentEnd;
        _ctx.Agent.PlanRenewsAt = renewalEnd;
        var current = _ctx.SeedSubscription(PlanKeys.Business, gatewayId: "sub_old");

        var paidPeriod = _ctx.Purchases.Seed(new AgentPurchase
        {
            AgentId = AgentId, Type = PurchaseType.Upgrade, ToPlanKey = PlanKeys.Business, BillingCycle = BillingCycle.Monthly,
            Amount = 990m, PaymentStatus = PurchasePaymentStatus.Paid, AgentSubscriptionId = current.AgentSubscriptionId,
            PaidAt = Now.AddDays(-28), AppliedAt = Now.AddDays(-28), CreatedAt = Now.AddDays(-28), UserId = OwnerId, Agent = _ctx.Agent
        });
        var earlyRenewal = _ctx.Purchases.Seed(new AgentPurchase
        {
            AgentId = AgentId, Type = PurchaseType.Renewal, ToPlanKey = PlanKeys.Business, BillingCycle = BillingCycle.Monthly,
            Amount = 990m, PaymentStatus = PurchasePaymentStatus.Paid, AgentSubscriptionId = current.AgentSubscriptionId,
            GatewayPaymentId = "pay_renewal", PaidAt = Now.AddHours(-2), AppliedAt = Now.AddHours(-2), CreatedAt = Now.AddHours(-3),
            UserId = OwnerId, Agent = _ctx.Agent
        });
        await _ctx.TokenLotRepo.AddRangeAsync(new[]
        {
            PlanLot(paidPeriod.AgentPurchaseId, new DateTime(2026, 11, 10, 15, 0, 0, DateTimeKind.Utc), currentEnd),
            PlanLot(earlyRenewal.AgentPurchaseId, currentEnd, renewalEnd)
        });
        var scheduledLot = _ctx.TokenLotRepo.Items.Single(l => l.AgentPurchaseId == earlyRenewal.AgentPurchaseId);

        // Credito = 990 x 1 dia restante (29 usados) / 30 (33,00) + renovacao ainda nao comecada (990,00) = 1.023,00.
        var quote = await _ctx.Quotes.QuoteAsync(_ctx.Agent, _ctx.Plans.Find(PlanKeys.BusinessBI)!, BillingCycle.Monthly, current);
        Assert.Equal(PlanChangeKinds.Upgrade, quote.ChangeKind);
        Assert.Equal(1023.00m, quote.ProrationCredit);
        Assert.Equal(990m, quote.FutureCredit);
        Assert.Equal(new[] { earlyRenewal.AgentPurchaseId }, quote.FuturePurchaseIds);
        Assert.Equal(1980m, quote.PaidAmount);
        Assert.Equal(1, quote.ProrationDays);
        Assert.Equal(967.00m, quote.TotalAmount);

        FirstChargeIs(AsaasPaymentStatus.CONFIRMED, 967m, AsaasBillingType.CREDIT_CARD);

        await Start(plan: PlanKeys.BusinessBI);

        Assert.Equal(967m, _sent!.Value);
        var upgrade = _ctx.Purchases.Items.Single(p => p.ToPlanKey == PlanKeys.BusinessBI);
        Assert.Equal(967m, upgrade.Amount);
        Assert.Equal(1990m, upgrade.ListAmount);
        Assert.Equal(1023m, upgrade.ProrationCredit);
        Assert.Equal(1990m, _ctx.Subscriptions.Items.Single(x => x.GatewaySubscriptionId == "sub_new").Value);
        Assert.Equal(PlanKeys.BusinessBI, _ctx.Agent.PlanKey);
        // A confirmacao revoga (Replaced) o lote agendado da renovacao abatida, pelo ReplacePlanLotsAsync.
        Assert.Equal(TokenLotRevokeReason.Replaced, scheduledLot.RevokeReason);
        Assert.Contains(_ctx.TokenLotRepo.Items, l => l.PlanKey == PlanKeys.BusinessBI && l.RevokedAt == null);
    }

    private static AgentTokenLot PlanLot(long purchaseId, DateTime startsAt, DateTime expiresAt) => new()
    {
        AgentId = AgentId, Source = TokenLotSource.Plan, AgentPurchaseId = purchaseId, PlanKey = PlanKeys.Business,
        PlanName = "Business", TokensGranted = 3_000_000, StartsAt = startsAt, ExpiresAt = expiresAt, CreatedAt = startsAt
    };

    [Fact]
    public async Task Start_ShouldKeepTheCurrentSubscription_WhileTheNewOneIsPending()
    {
        _ctx.Agent.PlanKey = PlanKeys.Pro;
        var current = _ctx.SeedSubscription(PlanKeys.Pro, gatewayId: "sub_old");
        FirstChargeIs(AsaasPaymentStatus.PENDING, 990m, AsaasBillingType.PIX);

        await Start(payment: Pix(), ip: null);

        Assert.Equal(AgentSubscriptionStatus.Active, current.Status);
        Assert.Equal(PlanKeys.Pro, _ctx.Agent.PlanKey);
        _ctx.AsaasMock.Verify(a => a.DeleteSubscriptionAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Start_ShouldRefuseTheSamePlanAndCycle()
    {
        _ctx.Agent.PlanKey = PlanKeys.Business;
        _ctx.SeedSubscription();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => Start());

        Assert.Equal(SubscriptionCheckoutService.SameSubscriptionMessage, ex.Message);
    }

    [Fact]
    public async Task Start_MonthlyToAnnual_ShouldBeACycleChange()
    {
        _ctx.Agent.PlanKey = PlanKeys.Business;
        _ctx.SeedSubscription();
        FirstChargeIs(AsaasPaymentStatus.PENDING, 9504m, AsaasBillingType.PIX);

        await Start(cycle: "annual", payment: Pix(), ip: null);

        Assert.Equal(PurchaseType.CycleChange, _ctx.Purchases.Items.Single().Type);
    }

    // ---------- Assinatura pendente repetida ----------

    [Fact]
    public async Task Start_ShouldReturnConflict_WhileAnotherSubscriptionAwaitsPayment()
    {
        var pending = _ctx.SeedSubscription(PlanKeys.Max, status: AgentSubscriptionStatus.Pending, gatewayId: "sub_p");
        var open = _ctx.Purchases.Seed(new AgentPurchase
        {
            AgentId = AgentId, Type = PurchaseType.Upgrade, ToPlanKey = PlanKeys.Max, Amount = 2500m,
            PaymentStatus = PurchasePaymentStatus.Pending, PaymentMethod = PaymentMethod.Pix, GatewayPaymentId = "pay_p",
            AgentSubscriptionId = pending.AgentSubscriptionId, CreatedAt = Now.AddMinutes(-2)
        });
        _ctx.AsaasMock.Setup(a => a.GetPaymentAsync("pay_p", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Payment("pay_p", AsaasPaymentStatus.PENDING, 2500m));

        var ex = await Assert.ThrowsAsync<SubscriptionPendingConflictException>(() => Start());

        Assert.Equal(open.AgentPurchaseId, ex.Info.PendingPurchaseId);
        Assert.Single(_ctx.Subscriptions.Items);
        _ctx.AsaasMock.Verify(a => a.CreateSubscriptionAsync(It.IsAny<AsaasSubscriptionRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Start_ShouldDiscardAPendingSubscription_WhoseFirstChargeExpired()
    {
        var pending = _ctx.SeedSubscription(PlanKeys.Max, status: AgentSubscriptionStatus.Pending, gatewayId: "sub_p");
        _ctx.Purchases.Seed(new AgentPurchase
        {
            AgentId = AgentId, Type = PurchaseType.Upgrade, ToPlanKey = PlanKeys.Max, Amount = 2500m,
            PaymentStatus = PurchasePaymentStatus.Pending, PaymentMethod = PaymentMethod.Pix, GatewayPaymentId = "pay_p",
            AgentSubscriptionId = pending.AgentSubscriptionId, CreatedAt = Now.AddDays(-2)
        });
        _ctx.AsaasMock.Setup(a => a.GetPaymentAsync("pay_p", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Payment("pay_p", AsaasPaymentStatus.OVERDUE, 2500m));
        FirstChargeIs(AsaasPaymentStatus.PENDING, 990m, AsaasBillingType.PIX);

        await Start(payment: Pix(), ip: null);

        Assert.Equal(AgentSubscriptionStatus.Failed, pending.Status);
        Assert.Equal(2, _ctx.Subscriptions.Items.Count);
        _ctx.AsaasMock.Verify(a => a.DeleteSubscriptionAsync("sub_p", It.IsAny<CancellationToken>()), Times.AtLeastOnce);
    }

    // ---------- Regras de entrada ----------

    [Fact]
    public async Task Start_ShouldRequireConfirmation_WhenFeaturesInUseWouldBeTurnedOff()
    {
        _ctx.Agent.PlanKey = PlanKeys.Max;
        _ctx.Agent.PowerBIEnabled = true;

        var ex = await Assert.ThrowsAsync<PlanChangeConfirmationRequiredException>(() => Start(payment: Pix(), ip: null));

        Assert.Contains(PlanFeature.PowerBI, ex.LostFeatures);
        Assert.Empty(_ctx.Subscriptions.Items);

        FirstChargeIs(AsaasPaymentStatus.PENDING, 990m, AsaasBillingType.PIX);
        await Start(payment: Pix(), ip: null, confirm: true);
        Assert.Single(_ctx.Subscriptions.Items);
        Assert.Equal(PurchaseType.Downgrade, _ctx.Purchases.Items.Single().Type);
    }

    [Theory]
    [InlineData(PlanKeys.Free)]
    [InlineData("platinum")]
    [InlineData(null)]
    public async Task Start_ShouldRequireAPaidPlan(string? plan)
    {
        var ex = await Assert.ThrowsAsync<ArgumentException>(() => Sut.StartAsync(AgentId, OwnerId, plan, "monthly", false, Pix(), null));

        Assert.Equal(SubscriptionCheckoutService.PaidPlanRequiredMessage, ex.Message);
    }

    [Fact]
    public async Task Start_ShouldRequireTheCycle_AndTheMethod()
    {
        var cycle = await Assert.ThrowsAsync<ArgumentException>(() => Start(cycle: "weekly", payment: Pix()));
        var method = await Assert.ThrowsAsync<ArgumentException>(() => Start(payment: new PaymentInfo { Method = "dinheiro" }));

        Assert.Equal(AgentPlanService.BillingCycleRequiredMessage, cycle.Message);
        Assert.Equal(TokenCheckoutService.PaymentMethodRequiredMessage, method.Message);
    }

    [Fact]
    public async Task Start_ShouldBeOnlyForTheOwner_AndOnlyWithPaymentOn()
    {
        await Assert.ThrowsAsync<AgentOwnerRequiredException>(() => Start(userId: MemberId));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Start(userId: 999));

        _ctx.AsaasMock.SetupGet(a => a.IsConfigured).Returns(false);
        await Assert.ThrowsAsync<PaymentUnavailableException>(() => Start());
        Assert.Empty(_ctx.Subscriptions.Items);
    }

    // ---------- Cartao salvo (feature 034, T024) ----------

    private const string NewToken = "tok_novo_3c9e1a57-24bd-4f80-9e6a-1d2b3c4d5e66";
    private const string SavedToken = "tok_salvo_8b4f2d16-7ce0-4a95-b3d1-6e7f8a9b0c77";

    private void WithStoredCustomer()
    {
        _ctx.Owner.CpfCnpj = ValidCpf;
        _ctx.Owner.GatewayCustomerId = "cus_1";
    }

    private void SeedSavedCard() =>
        _ctx.SavedCardRepo.Setup(r => r.GetByUserAsync(OwnerId)).ReturnsAsync(new UserSavedCard
        {
            UserId = OwnerId, GatewayCustomerId = "cus_1", TokenEncrypted = "enc:" + SavedToken, Brand = "VISA", Last4 = "4242",
            CreatedAt = Now.AddDays(-3)
        });

    private static PaymentInfo SavedCard() => new() { Method = PaymentEnumNames.CreditCard, UseSavedCard = true };

    private static PaymentInfo CardToSave()
    {
        var payment = Card();
        payment.SaveCard = true;
        return payment;
    }

    private void FirstTokenChargeIs(string status) =>
        _firstCharges.Add(Payment("pay_first", status, 990m, AsaasBillingType.CREDIT_CARD, "sub_new"));

    [Fact]
    public async Task Start_WithSaveCard_ShouldSubscribeWithTheToken_AndSaveTheCard_WhenTheFirstChargeIsApproved()
    {
        WithStoredCustomer();
        _ctx.AsaasMock.Setup(a => a.TokenizeCreditCardAsync(It.IsAny<AsaasTokenizeRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasTokenizeResult { CreditCardToken = NewToken, CreditCardBrand = "mastercard", CreditCardNumber = "8829" });
        UserSavedCard? saved = null;
        _ctx.SavedCardRepo.Setup(r => r.UpsertAsync(It.IsAny<UserSavedCard>()))
            .Callback<UserSavedCard>(c => saved = c).ReturnsAsync((UserSavedCard c) => c);
        FirstTokenChargeIs(AsaasPaymentStatus.CONFIRMED);

        var checkout = await Start(payment: CardToSave());

        Assert.Equal(NewToken, _sentToken);
        Assert.Null(_sentCardNumber);
        Assert.False(_sentHolder);
        Assert.Equal(RemoteIp, _sent!.RemoteIp);
        Assert.Null(_sent.CreditCardToken); // limpo depois do envio

        Assert.Equal("paid", checkout.Status);
        Assert.True(checkout.CardSaved);
        Assert.Equal(SavedCardService.CardSavedMessage, checkout.CardSavedMessage);
        var subscription = Assert.Single(_ctx.Subscriptions.Items);
        Assert.Equal("8829", subscription.CardLast4);
        Assert.Equal("MASTERCARD", subscription.CardBrand);
        var purchase = Assert.Single(_ctx.Purchases.Items);
        Assert.False(purchase.PaidWithSavedCard);
        Assert.Equal("8829", purchase.CardLast4);
        Assert.Equal("enc:" + NewToken, saved!.TokenEncrypted);
    }

    // Research R10: a assinatura aceita salva o cartao mesmo com a primeira cobranca ainda nao gerada.
    [Fact]
    public async Task Start_WithSaveCard_ShouldSaveTheCard_WhenTheFirstChargeIsNotGeneratedYet()
    {
        var store = WithSaveCardStore();

        var checkout = await Start(payment: CardToSave()); // primeira cobranca ainda nao gerada

        Assert.Equal(SubscriptionCheckoutService.FirstChargePendingMessage, checkout.Message);
        Assert.True(checkout.CardSaved);
        Assert.Equal(SavedCardService.CardSavedMessage, checkout.CardSavedMessage);
        var purchase = Assert.Single(_ctx.Purchases.Items);
        Assert.True(purchase.SavedCardOnPurchase);
        Assert.Equal("8829", purchase.CardLast4);
        Assert.Equal("enc:" + NewToken, store[OwnerId].TokenEncrypted);
        Assert.Equal(purchase.CreatedAt, store[OwnerId].UpdatedAt);
    }

    [Fact]
    public async Task Start_WithSaveCard_ShouldSaveTheCard_WhenTheFirstChargeIsPending()
    {
        var store = WithSaveCardStore();
        FirstTokenChargeIs(AsaasPaymentStatus.AWAITING_RISK_ANALYSIS);

        var checkout = await Start(payment: CardToSave());

        Assert.Equal("pending", checkout.Status);
        Assert.True(checkout.CardSaved);
        Assert.True(Assert.Single(_ctx.Purchases.Items).SavedCardOnPurchase);
        Assert.Single(store);
        Assert.Equal(AgentSubscriptionStatus.Pending, Assert.Single(_ctx.Subscriptions.Items).Status);
    }

    [Fact]
    public async Task Start_WithSaveCard_ShouldNotSaveTheCard_WhenImmediatelyRefused()
    {
        var store = WithSaveCardStore();
        _ctx.AsaasMock.Setup(a => a.CreateSubscriptionAsync(It.IsAny<AsaasSubscriptionRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AsaasException("Asaas: recusado.", HttpStatusCode.BadRequest, new[] { "invalid_creditCard" }));

        await Assert.ThrowsAsync<PaymentRefusedException>(() => Start(payment: CardToSave()));

        Assert.Empty(store);
    }

    // Research R10: a primeira cobranca pendente (assinatura nova ou upgrade) e reprovada depois.
    [Fact]
    public async Task FirstCharge_ThatSavedTheCard_ShouldDeleteIt_AndFailTheSubscription_WhenRefusedLater()
    {
        var store = WithSaveCardStore();
        _ctx.Agent.PlanKey = PlanKeys.Pro;
        _ctx.SeedSubscription(PlanKeys.Pro, gatewayId: "sub_old");
        FirstTokenChargeIs(AsaasPaymentStatus.AWAITING_RISK_ANALYSIS);
        await Start(payment: CardToSave());
        var purchase = _ctx.Purchases.Items.Single(p => p.SavedCardOnPurchase);

        await _ctx.Apply.SyncAsync(purchase,
            Payment("pay_first", AsaasPaymentStatus.AWAITING_RISK_ANALYSIS, 990m, AsaasBillingType.CREDIT_CARD, "sub_new"),
            AsaasWebhookEvents.PAYMENT_REPROVED_BY_RISK_ANALYSIS);

        Assert.Equal(PurchasePaymentStatus.Refused, purchase.PaymentStatus);
        Assert.Equal(AgentSubscriptionStatus.Failed, _ctx.Subscriptions.Items.Single(s => s.GatewaySubscriptionId == "sub_new").Status);
        Assert.Empty(store);
    }

    [Fact]
    public async Task FirstCharge_ThatSavedTheCard_ShouldKeepIt_WhenTheCardWasReplacedBeforeTheRefusal()
    {
        var store = WithSaveCardStore();
        FirstTokenChargeIs(AsaasPaymentStatus.AWAITING_RISK_ANALYSIS);
        await Start(payment: CardToSave());
        var purchase = Assert.Single(_ctx.Purchases.Items);
        _ctx.Time.Advance(TimeSpan.FromMinutes(3));
        store[OwnerId] = new UserSavedCard
        {
            UserId = OwnerId, GatewayCustomerId = "cus_1", TokenEncrypted = "enc:tok_outro", Brand = "VISA", Last4 = "4242",
            CreatedAt = _ctx.Time.UtcNow, UpdatedAt = _ctx.Time.UtcNow
        };

        await _ctx.Apply.SyncAsync(purchase,
            Payment("pay_first", AsaasPaymentStatus.AWAITING_RISK_ANALYSIS, 990m, AsaasBillingType.CREDIT_CARD, "sub_new"),
            AsaasWebhookEvents.PAYMENT_CREDIT_CARD_CAPTURE_REFUSED);

        Assert.Equal(PurchasePaymentStatus.Refused, purchase.PaymentStatus);
        Assert.Equal("enc:tok_outro", store[OwnerId].TokenEncrypted);
    }

    [Fact]
    public async Task FirstCharge_ThatSavedTheCard_ShouldDeleteIt_WhenTheOwnerCancelsThePendingSubscription()
    {
        var store = WithSaveCardStore();
        await Start(payment: CardToSave()); // primeira cobranca ainda nao gerada

        await _ctx.SubscriptionService.CancelForOwnerAsync(AgentId, OwnerId);

        Assert.Equal(PurchasePaymentStatus.Canceled, Assert.Single(_ctx.Purchases.Items).PaymentStatus);
        Assert.Empty(store);
    }

    private Dictionary<long, UserSavedCard> WithSaveCardStore()
    {
        WithStoredCustomer();
        _ctx.AsaasMock.Setup(a => a.TokenizeCreditCardAsync(It.IsAny<AsaasTokenizeRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasTokenizeResult { CreditCardToken = NewToken, CreditCardBrand = "MASTERCARD", CreditCardNumber = "8829" });
        return _ctx.UseSavedCardStore();
    }

    [Fact]
    public async Task Start_WithSaveCard_ShouldSubscribeWithTheOpenCard_WhenTheTokenizationFails()
    {
        WithStoredCustomer();
        _ctx.AsaasMock.Setup(a => a.TokenizeCreditCardAsync(It.IsAny<AsaasTokenizeRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AsaasException("Asaas: proibido.", HttpStatusCode.Forbidden, new[] { "invalid_action" }));
        FirstChargeIs(AsaasPaymentStatus.CONFIRMED, 990m, AsaasBillingType.CREDIT_CARD);

        var checkout = await Start(payment: CardToSave());

        Assert.Null(_sentToken);
        Assert.Equal("5162306219378829", _sentCardNumber);
        Assert.Equal("paid", checkout.Status);
        Assert.False(checkout.CardSaved);
        Assert.Equal(SavedCardService.CardNotSavedMessage, checkout.CardSavedMessage);
    }

    [Fact]
    public async Task Start_Upgrade_WithSavedCard_ShouldSubscribeWithTheSavedToken_AndMarkThePurchase()
    {
        WithStoredCustomer();
        SeedSavedCard();
        _ctx.Agent.PlanKey = PlanKeys.Pro;
        var current = _ctx.SeedSubscription(PlanKeys.Pro, gatewayId: "sub_old");
        FirstTokenChargeIs(AsaasPaymentStatus.CONFIRMED);

        var checkout = await Start(payment: SavedCard());

        Assert.Equal(SavedToken, _sentToken);
        Assert.Null(_sentCardNumber);
        Assert.False(_sentHolder);
        Assert.Equal("cus_1", _sent!.Customer);
        Assert.Equal("paid", checkout.Status);
        Assert.Null(checkout.CardSaved);
        Assert.Null(checkout.CardSavedMessage);

        var purchase = Assert.Single(_ctx.Purchases.Items);
        Assert.Equal(PurchaseType.Upgrade, purchase.Type);
        Assert.True(purchase.PaidWithSavedCard);
        Assert.Equal("4242", purchase.CardLast4);
        Assert.Equal("VISA", purchase.CardBrand);
        var created = _ctx.Subscriptions.Items.Single(s => s.GatewaySubscriptionId == "sub_new");
        Assert.Equal("4242", created.CardLast4);
        Assert.Equal(AgentSubscriptionStatus.Replaced, current.Status);
        Assert.Equal(PlanKeys.Business, _ctx.Agent.PlanKey);
        _ctx.AsaasMock.Verify(a => a.TokenizeCreditCardAsync(It.IsAny<AsaasTokenizeRequest>(), It.IsAny<CancellationToken>()), Times.Never);
        _ctx.SavedCardRepo.Verify(r => r.UpsertAsync(It.IsAny<UserSavedCard>()), Times.Never);
    }

    [Fact]
    public async Task Start_WithSavedCard_Refused_ShouldKeepTheCard_AndAnswerTheSavedCardMessage()
    {
        WithStoredCustomer();
        SeedSavedCard();
        _ctx.AsaasMock.Setup(a => a.CreateSubscriptionAsync(It.IsAny<AsaasSubscriptionRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AsaasException("Asaas: dados recusados.", HttpStatusCode.BadRequest, new[] { "invalid_creditCard" }));

        var ex = await Assert.ThrowsAsync<PaymentRefusedException>(() => Start(payment: SavedCard()));

        Assert.Equal("O cartão salvo foi recusado. Use outro cartão.", ex.Message);
        Assert.Equal(SavedCardService.SavedCardRefusedMessage, ex.Checkout!.Message);
        Assert.Equal("refused", ex.Checkout.Status);
        var purchase = Assert.Single(_ctx.Purchases.Items);
        Assert.Equal(PurchasePaymentStatus.Refused, purchase.PaymentStatus);
        Assert.True(purchase.PaidWithSavedCard);
        Assert.Equal(AgentSubscriptionStatus.Failed, _ctx.Subscriptions.Items.Single().Status);
        Assert.Equal(PlanKeys.Free, _ctx.Agent.PlanKey);
        _ctx.SavedCardRepo.Verify(r => r.DeleteByUserAsync(It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task Start_WithSavedCard_ShouldThrowUnavailable_WithoutCreatingTheSubscription_WhenThereIsNone()
    {
        WithStoredCustomer();

        await Assert.ThrowsAsync<SavedCardUnavailableException>(() => Start(payment: SavedCard()));

        Assert.Empty(_ctx.Subscriptions.Items);
        Assert.Empty(_ctx.Purchases.Items);
        _ctx.AsaasMock.Verify(a => a.CreateSubscriptionAsync(It.IsAny<AsaasSubscriptionRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Start_WithSavedCard_ShouldThrowUnavailable_WhenTheAsaasCustomerNoLongerExists()
    {
        WithStoredCustomer();
        SeedSavedCard();
        _ctx.AsaasMock.Setup(a => a.CreateSubscriptionAsync(It.IsAny<AsaasSubscriptionRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AsaasException("Asaas: recurso não encontrado.", HttpStatusCode.NotFound));

        await Assert.ThrowsAsync<SavedCardUnavailableException>(() => Start(payment: SavedCard()));

        Assert.Null(_ctx.Owner.GatewayCustomerId);
        Assert.Equal(AgentSubscriptionStatus.Failed, _ctx.Subscriptions.Items.Single().Status);
        Assert.Equal(PurchasePaymentStatus.Canceled, _ctx.Purchases.Items.Single().PaymentStatus);
        _ctx.SavedCardRepo.Verify(r => r.DeleteByUserAsync(OwnerId), Times.Once);
        _ctx.AsaasMock.Verify(a => a.CreateSubscriptionAsync(It.IsAny<AsaasSubscriptionRequest>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    // ---------- Feature 035 (T025): upgrade com credito proporcional ----------

    /// <summary>00:00 de Brasilia do dia, em UTC.</summary>
    private static DateTime Midnight(int year, int month, int day) => new(year, month, day, 3, 0, 0, DateTimeKind.Utc);

    // Periodo mensal pago em 29/11: V = 29/12, cobertura ate 30/12 00:00. Em 08/12 (10o dia, 10 usados) restam 20 de 30.
    private static readonly DateTime PeriodStart = Midnight(2026, 11, 29);
    private static readonly DateTime PeriodEnd = Midnight(2026, 12, 30);

    /// <summary>Agente no plano com o periodo pago em vigor (compra paga e lote do plano) e a assinatura atual.</summary>
    private (AgentPurchase Paid, AgentTokenLot Lot, AgentSubscription Current) PaidPeriodOn(string planKey, decimal amount)
    {
        _ctx.Agent.PlanKey = planKey;
        _ctx.Agent.BillingCycle = BillingCycle.Monthly;
        _ctx.Agent.PlanStartedAt = PeriodStart;
        _ctx.Agent.PlanRenewsAt = PeriodEnd;
        var current = _ctx.SeedSubscription(planKey, gatewayId: "sub_old");
        var paid = _ctx.Purchases.Seed(new AgentPurchase
        {
            AgentId = AgentId, Type = PurchaseType.Upgrade, FromPlanKey = PlanKeys.Free, ToPlanKey = planKey,
            BillingCycle = BillingCycle.Monthly, Amount = amount, PaymentStatus = PurchasePaymentStatus.Paid,
            PaymentMethod = PaymentMethod.CreditCard, GatewayPaymentId = "pay_old", AgentSubscriptionId = current.AgentSubscriptionId,
            UserId = OwnerId, CreatedAt = PeriodStart, PaidAt = PeriodStart, AppliedAt = PeriodStart, Agent = _ctx.Agent
        });
        var lot = new AgentTokenLot
        {
            AgentId = AgentId, Source = TokenLotSource.Plan, AgentPurchaseId = paid.AgentPurchaseId, PlanKey = planKey,
            TokensGranted = _ctx.Plans.Find(planKey)!.MonthlyTokens, StartsAt = PeriodStart, ExpiresAt = PeriodEnd, CreatedAt = PeriodStart
        };
        _ctx.TokenLotRepo.Items.Add(lot);
        return (paid, lot, current);
    }

    /// <summary>Renovacao com downgrade paga antes do vencimento, aguardando apply_at.</summary>
    private AgentPurchase SeedDeferredRenewal(AgentSubscription subscription, string toPlan, decimal amount, DateTime paidAt)
    {
        var renewal = _ctx.Purchases.Seed(new AgentPurchase
        {
            AgentId = AgentId, Type = PurchaseType.Renewal, FromPlanKey = subscription.PlanKey, ToPlanKey = toPlan,
            BillingCycle = BillingCycle.Monthly, Amount = amount, PaymentStatus = PurchasePaymentStatus.Paid,
            PaymentMethod = PaymentMethod.CreditCard, GatewayPaymentId = $"pay_r{_ctx.Purchases.Items.Count}",
            AgentSubscriptionId = subscription.AgentSubscriptionId, UserId = OwnerId, CreatedAt = paidAt.AddDays(-1), PaidAt = paidAt,
            ApplyAt = _ctx.Agent.PlanRenewsAt, Agent = _ctx.Agent
        });
        return renewal;
    }

    private AgentPurchase NewPurchase() =>
        _ctx.Purchases.Items.Single(p => p.AgentSubscriptionId != null
            && _ctx.Subscriptions.Items.Single(s => s.AgentSubscriptionId == p.AgentSubscriptionId).GatewaySubscriptionId == "sub_new");

    private void VerifyFullValueSent(string nextDueDate, decimal fullValue, Times times) =>
        _ctx.AsaasMock.Verify(a => a.UpdateSubscriptionAsync("sub_new",
            It.Is<AsaasSubscriptionUpdateRequest>(r => r.Value == fullValue && r.UpdatePendingPayments == true && r.NextDueDate == nextDueDate),
            It.IsAny<CancellationToken>()), times);

    [Fact]
    public async Task Start_Upgrade_ShouldRecordTheListAmountTheCreditAndTheDiscountedAmount()
    {
        PaidPeriodOn(PlanKeys.Pro, 490m);
        FirstChargeIs(AsaasPaymentStatus.PENDING, 663.34m, AsaasBillingType.PIX);

        var checkout = await Start(payment: Pix(), ip: null);

        var purchase = NewPurchase();
        Assert.Equal(PurchaseType.Upgrade, purchase.Type);
        Assert.Equal(990m, purchase.ListAmount);
        // Pro de 490 com 20 de 30 dias restantes: 326,66 de credito.
        Assert.Equal(326.66m, purchase.ProrationCredit);
        Assert.Equal(663.34m, purchase.Amount);
        Assert.Equal(PurchasePaymentStatus.Pending, purchase.PaymentStatus);
        Assert.Equal(663.34m, checkout.Amount);
        // O plano so muda na confirmacao.
        Assert.Equal(PlanKeys.Pro, _ctx.Agent.PlanKey);
    }

    [Fact]
    public async Task Start_Upgrade_ShouldCreateTheAsaasSubscriptionWithTheDiscountedTotal_AndKeepTheFullValueInTheSubscription()
    {
        PaidPeriodOn(PlanKeys.Pro, 490m);
        FirstChargeIs(AsaasPaymentStatus.PENDING, 663.34m, AsaasBillingType.PIX);

        await Start(payment: Pix(), ip: null);

        Assert.Equal(663.34m, _sent!.Value);
        Assert.Equal(AsaasCycle.MONTHLY, _sent.Cycle);
        var subscription = _ctx.Subscriptions.Items.Single(s => s.GatewaySubscriptionId == "sub_new");
        Assert.Equal(990m, subscription.Value);
        Assert.Equal(AgentSubscriptionStatus.Pending, subscription.Status);
        // Ainda sem confirmacao: o valor no Asaas nao e mexido.
        _ctx.AsaasMock.Verify(a => a.UpdateSubscriptionAsync(It.IsAny<string>(), It.IsAny<AsaasSubscriptionUpdateRequest>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Start_Upgrade_Confirmed_ShouldSendTheFullValue_WithUpdatePendingPayments_AndTheNextDueDate()
    {
        var (_, oldLot, current) = PaidPeriodOn(PlanKeys.Pro, 490m);
        FirstChargeIs(AsaasPaymentStatus.CONFIRMED, 663.34m, AsaasBillingType.CREDIT_CARD);

        var checkout = await Start();

        Assert.Equal("paid", checkout.Status);
        var purchase = NewPurchase();
        Assert.Equal(PurchasePaymentStatus.Paid, purchase.PaymentStatus);
        Assert.Equal(663.34m, purchase.Amount);
        var subscription = _ctx.Subscriptions.Items.Single(s => s.GatewaySubscriptionId == "sub_new");
        Assert.Equal(AgentSubscriptionStatus.Active, subscription.Status);
        Assert.Equal(990m, subscription.Value);
        // Periodo novo a partir da confirmacao (08/12): V = 07/01; as proximas cobrancas voltam ao valor cheio.
        Assert.Equal(new DateOnly(2027, 1, 7), subscription.NextDueDate);
        VerifyFullValueSent("2027-01-07", 990m, Times.Once());
        Assert.Equal(PlanKeys.Business, _ctx.Agent.PlanKey);
        Assert.Equal(AgentSubscriptionStatus.Replaced, current.Status);
        // O lote do Pro termina e entra o do Business.
        Assert.Equal(TokenLotRevokeReason.Replaced, oldLot.RevokeReason);
        Assert.Contains(_ctx.TokenLotRepo.Items, l => l.AgentPurchaseId == purchase.AgentPurchaseId && l.PlanKey == PlanKeys.Business
            && l.TokensGranted == 3_000_000 && l.RevokedAt == null);
    }

    [Fact]
    public async Task Start_Upgrade_Confirmed_ShouldUndoTheScheduledDowngrade()
    {
        var (_, _, current) = PaidPeriodOn(PlanKeys.Pro, 490m);
        current.ScheduledPlanKey = PlanKeys.Basic;
        current.ScheduledBillingCycle = BillingCycle.Monthly;
        FirstChargeIs(AsaasPaymentStatus.CONFIRMED, 663.34m, AsaasBillingType.CREDIT_CARD);

        await Start();

        Assert.Equal(AgentSubscriptionStatus.Replaced, current.Status);
        Assert.Null(current.ScheduledPlanKey);
        Assert.Null(current.ScheduledBillingCycle);
        var subscription = _ctx.Subscriptions.Items.Single(s => s.GatewaySubscriptionId == "sub_new");
        Assert.Null(subscription.ScheduledPlanKey);
        Assert.Equal(PlanKeys.Business, _ctx.Agent.PlanKey);
        _ctx.AsaasMock.Verify(a => a.DeleteSubscriptionAsync("sub_old", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Start_Upgrade_Confirmed_ShouldCloseTheAwaitingRenewals_WithoutApplyingThem()
    {
        // Business em vigor (660) + downgrade para o Pro ja pago, aguardando o vencimento (490): credito de 1150.
        var (_, _, current) = PaidPeriodOn(PlanKeys.Business, 990m);
        current.ScheduledPlanKey = PlanKeys.Pro;
        var deferred = SeedDeferredRenewal(current, PlanKeys.Pro, 490m, Now.AddDays(-1));
        FirstChargeIs(AsaasPaymentStatus.CONFIRMED, 840m, AsaasBillingType.CREDIT_CARD);

        await Start(plan: PlanKeys.BusinessBI);

        var purchase = NewPurchase();
        Assert.Equal(1990m, purchase.ListAmount);
        Assert.Equal(1150m, purchase.ProrationCredit);
        Assert.Equal(840m, purchase.Amount);
        Assert.Equal(840m, _sent!.Value);
        Assert.Equal(PlanKeys.BusinessBI, _ctx.Agent.PlanKey);
        // Fechada sem aplicar: applied_at preenchido, sem lotes e sem trocar o plano para o Pro.
        Assert.Equal(Now, deferred.AppliedAt);
        Assert.Contains(deferred.AgentPurchaseId, _ctx.Purchases.Applied);
        Assert.DoesNotContain(_ctx.TokenLotRepo.Items, l => l.AgentPurchaseId == deferred.AgentPurchaseId);
        Assert.Contains(_ctx.Logs.Entries, e => e.Text.Contains("fechada sem aplicar: abatida no upgrade"));

        // No vencimento, a conciliacao nao a aplica mais.
        Assert.Equal(0, await _ctx.SubscriptionService.ApplyDueScheduledRenewalsAsync(PeriodEnd.AddHours(1)));
        Assert.Equal(PlanKeys.BusinessBI, _ctx.Agent.PlanKey);
    }

    [Fact]
    public async Task Start_Upgrade_ShouldChargeTheMinimum_WhenTheCreditCoversThePrice()
    {
        // Business a 450 nos cenarios: Pro em vigor (326,66) + renovacao do Basic aguardando (120) = 446,66.
        _ctx.Plans.Find(PlanKeys.Business)!.MonthlyPrice = 450;
        var (_, _, current) = PaidPeriodOn(PlanKeys.Pro, 490m);
        SeedDeferredRenewal(current, PlanKeys.Basic, 120m, Now.AddDays(-1));
        FirstChargeIs(AsaasPaymentStatus.PENDING, 5m, AsaasBillingType.PIX);

        await Start(payment: Pix(), ip: null);

        var purchase = NewPurchase();
        Assert.Equal(450m, purchase.ListAmount);
        Assert.Equal(446.66m, purchase.ProrationCredit);
        Assert.Equal(5.00m, purchase.Amount);
        Assert.Equal(5.00m, _sent!.Value);
        Assert.Equal(450m, _ctx.Subscriptions.Items.Single(s => s.GatewaySubscriptionId == "sub_new").Value);
        Assert.Contains(_ctx.Logs.Entries, e => e.Level == Microsoft.Extensions.Logging.LogLevel.Warning && e.Text.Contains("se perde"));
    }

    [Fact]
    public async Task Start_FromFree_ShouldChargeTheFullPrice_WithoutCreditFields()
    {
        FirstChargeIs(AsaasPaymentStatus.CONFIRMED, 990m, AsaasBillingType.CREDIT_CARD);

        await Start();

        var purchase = Assert.Single(_ctx.Purchases.Items);
        Assert.Equal(990m, purchase.Amount);
        Assert.Null(purchase.ListAmount);
        Assert.Null(purchase.ProrationCredit);
        Assert.Equal(990m, _sent!.Value);
        // Sem credito, a confirmacao so reposiciona o vencimento (sem mexer no valor).
        _ctx.AsaasMock.Verify(a => a.UpdateSubscriptionAsync("sub_new",
            It.Is<AsaasSubscriptionUpdateRequest>(r => r.Value == null && r.NextDueDate == "2027-01-07"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Start_ToAnnual_ShouldDiscountTheCredit_FromTheAnnualTotal()
    {
        PaidPeriodOn(PlanKeys.Business, 990m);
        FirstChargeIs(AsaasPaymentStatus.PENDING, 8844m, AsaasBillingType.PIX);

        await Start(cycle: "annual", payment: Pix(), ip: null);

        var purchase = NewPurchase();
        Assert.Equal(PurchaseType.CycleChange, purchase.Type);
        Assert.Equal(9504m, purchase.ListAmount);
        Assert.Equal(660m, purchase.ProrationCredit);
        Assert.Equal(8844m, purchase.Amount);
        Assert.Equal(8844m, _sent!.Value);
        Assert.Equal(AsaasCycle.YEARLY, _sent.Cycle);
        Assert.Equal(9504m, _ctx.Subscriptions.Items.Single(s => s.GatewaySubscriptionId == "sub_new").Value);
    }
}
