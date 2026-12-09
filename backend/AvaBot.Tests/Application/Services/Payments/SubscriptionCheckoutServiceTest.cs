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
    private readonly List<AsaasPaymentInfo> _firstCharges = new();

    public SubscriptionCheckoutServiceTest()
    {
        _ctx.AsaasMock.Setup(a => a.FindCustomerByCpfCnpjAsync(ValidCpf, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasCustomerInfo { Id = "cus_1" });
        _ctx.AsaasMock.Setup(a => a.CreateSubscriptionAsync(It.IsAny<AsaasSubscriptionRequest>(), It.IsAny<CancellationToken>()))
            .Callback<AsaasSubscriptionRequest, CancellationToken>((r, _) => { _sent = r; _sentCardNumber = r.CreditCard?.Number; })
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
        Assert.Equal("sub_new", subscription.AsaasSubscriptionId);
        Assert.Equal(AgentSubscriptionStatus.Active, subscription.Status);
        Assert.Equal("8829", subscription.CardLast4);
        // Feature 033: confirmado em 08/12, V = 08/12 + 30 dias = 07/01; a proxima cobranca vence em V.
        Assert.Equal(new DateOnly(2027, 1, 7), subscription.NextDueDate);

        var purchase = Assert.Single(_ctx.Purchases.Items);
        Assert.Equal(PurchaseType.Upgrade, purchase.Type);
        Assert.Equal(PlanKeys.Free, purchase.FromPlanKey);
        Assert.Equal(PlanKeys.Business, purchase.ToPlanKey);
        Assert.Equal(PurchasePaymentStatus.Paid, purchase.PaymentStatus);
        Assert.Equal("pay_first", purchase.AsaasPaymentId);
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
        Assert.Equal("pay_first", _ctx.Purchases.Items.Single().AsaasPaymentId);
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
        Assert.Null(_ctx.Purchases.Items.Single().AsaasPaymentId);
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
        var current = _ctx.SeedSubscription(PlanKeys.Pro, asaasId: "sub_old");
        FirstChargeIs(AsaasPaymentStatus.CONFIRMED, 990m, AsaasBillingType.CREDIT_CARD);

        await Start();

        Assert.Equal(AgentSubscriptionStatus.Replaced, current.Status);
        _ctx.AsaasMock.Verify(a => a.DeleteSubscriptionAsync("sub_old", It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal(PlanKeys.Business, _ctx.Agent.PlanKey);
        Assert.Equal(PurchaseType.Upgrade, _ctx.Purchases.Items.Single().Type);
    }

    [Fact]
    public async Task Start_ShouldKeepTheCurrentSubscription_WhileTheNewOneIsPending()
    {
        _ctx.Agent.PlanKey = PlanKeys.Pro;
        var current = _ctx.SeedSubscription(PlanKeys.Pro, asaasId: "sub_old");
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
        var pending = _ctx.SeedSubscription(PlanKeys.Max, status: AgentSubscriptionStatus.Pending, asaasId: "sub_p");
        var open = _ctx.Purchases.Seed(new AgentPurchase
        {
            AgentId = AgentId, Type = PurchaseType.Upgrade, ToPlanKey = PlanKeys.Max, Amount = 2500m,
            PaymentStatus = PurchasePaymentStatus.Pending, PaymentMethod = PaymentMethod.Pix, AsaasPaymentId = "pay_p",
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
        var pending = _ctx.SeedSubscription(PlanKeys.Max, status: AgentSubscriptionStatus.Pending, asaasId: "sub_p");
        _ctx.Purchases.Seed(new AgentPurchase
        {
            AgentId = AgentId, Type = PurchaseType.Upgrade, ToPlanKey = PlanKeys.Max, Amount = 2500m,
            PaymentStatus = PurchasePaymentStatus.Pending, PaymentMethod = PaymentMethod.Pix, AsaasPaymentId = "pay_p",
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
}
