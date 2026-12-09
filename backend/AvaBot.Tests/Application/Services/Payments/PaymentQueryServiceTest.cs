using System.Net;
using Moq;
using AvaBot.Application.Services;
using AvaBot.Application.Services.Payments;
using AvaBot.DTO;
using AvaBot.DTO.Asaas;
using AvaBot.Infra.Interfaces.AppServices;
using static AvaBot.Tests.Application.Services.Payments.PaymentTestContext;

namespace AvaBot.Tests.Application.Services.Payments;

/// <summary>
/// Feature 032 (T020, research R8): tela de pagamento para os membros (consulta ao Asaas com limite) e cancelamento
/// pelo dono.
/// </summary>
public class PaymentQueryServiceTest
{
    private readonly PaymentTestContext _ctx = new();
    private PaymentQueryService Sut => _ctx.Query;

    public PaymentQueryServiceTest()
    {
        _ctx.AsaasMock.Setup(a => a.GetPixQrCodeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasPixQrCodeInfo { Payload = "000201" });
    }

    [Fact]
    public async Task Get_ShouldReadFromTheDatabase_ForARecentPurchase()
    {
        var purchase = _ctx.SeedTokenPurchase(createdAt: Now.AddSeconds(-30));

        var info = await Sut.GetAsync(purchase.AgentPurchaseId, MemberId);

        Assert.Equal("pending", info.Status);
        Assert.Equal("000201", info.Pix!.Payload);
        _ctx.AsaasMock.Verify(a => a.GetPaymentAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Get_ShouldAskTheAsaas_AfterOneMinute_AtMostEveryThirtySeconds()
    {
        var purchase = _ctx.SeedTokenPurchase(createdAt: Now.AddMinutes(-2));
        _ctx.AsaasMock.Setup(a => a.GetPaymentAsync("pay_100", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Payment(status: AsaasPaymentStatus.PENDING));

        await Sut.GetAsync(purchase.AgentPurchaseId, OwnerId);
        _ctx.Time.Advance(TimeSpan.FromSeconds(10));
        await Sut.GetAsync(purchase.AgentPurchaseId, OwnerId);
        _ctx.Time.Advance(TimeSpan.FromSeconds(25));
        await Sut.GetAsync(purchase.AgentPurchaseId, OwnerId);

        _ctx.AsaasMock.Verify(a => a.GetPaymentAsync("pay_100", It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task Get_ShouldApplyThePayment_WhenTheAsaasSaysPaid()
    {
        var purchase = _ctx.SeedTokenPurchase(createdAt: Now.AddMinutes(-5));
        _ctx.AsaasMock.Setup(a => a.GetPaymentAsync("pay_100", It.IsAny<CancellationToken>())).ReturnsAsync(Payment());

        var info = await Sut.GetAsync(purchase.AgentPurchaseId, MemberId);

        Assert.Equal("paid", info.Status);
        Assert.Null(info.Pix);
        Assert.Single(_ctx.TokenLotRepo.Items, l => l.Source == TokenLotSource.Purchase && l.TokensGranted == 5_000_000);
    }

    [Fact]
    public async Task Get_ShouldStillAnswer_WhenTheAsaasFails()
    {
        var purchase = _ctx.SeedTokenPurchase(createdAt: Now.AddMinutes(-5));
        _ctx.AsaasMock.Setup(a => a.GetPaymentAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AsaasException("Asaas: HTTP 500.", HttpStatusCode.InternalServerError));

        var info = await Sut.GetAsync(purchase.AgentPurchaseId, MemberId);

        Assert.Equal("pending", info.Status);
    }

    [Fact]
    public async Task Get_ShouldShowAFixedMessage_WhenThePixCannotBeRead()
    {
        var purchase = _ctx.SeedTokenPurchase(createdAt: Now.AddSeconds(-5));
        _ctx.AsaasMock.Setup(a => a.GetPixQrCodeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AsaasException("Asaas: HTTP 502.", HttpStatusCode.BadGateway));

        var info = await Sut.GetAsync(purchase.AgentPurchaseId, MemberId);

        Assert.Null(info.Pix);
        Assert.Equal(PaymentCheckoutFactory.DisplayUnavailableMessage, info.Message);
    }

    [Fact]
    public async Task Get_ShouldAnswerNotFound_ForUnknownPurchasesAndNonMembers()
    {
        var purchase = _ctx.SeedTokenPurchase();

        await Assert.ThrowsAsync<KeyNotFoundException>(() => Sut.GetAsync(999_999, OwnerId));
        var ex = await Assert.ThrowsAsync<KeyNotFoundException>(() => Sut.GetAsync(purchase.AgentPurchaseId, 999));
        Assert.Equal(PaymentQueryService.PurchaseNotFoundMessage, ex.Message);
    }

    [Fact]
    public async Task Cancel_ShouldDeleteTheChargeAndMarkCanceled()
    {
        var purchase = _ctx.SeedTokenPurchase();
        _ctx.AsaasMock.Setup(a => a.GetPaymentAsync("pay_100", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Payment(status: AsaasPaymentStatus.PENDING));

        var info = await Sut.CancelAsync(purchase.AgentPurchaseId, OwnerId);

        Assert.Equal("canceled", info.Status);
        Assert.Equal(PaymentCheckoutFactory.CanceledMessage, info.Message);
        _ctx.AsaasMock.Verify(a => a.DeletePaymentAsync("pay_100", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Cancel_ShouldApplyInstead_WhenItWasAlreadyPaid()
    {
        var purchase = _ctx.SeedTokenPurchase();
        _ctx.AsaasMock.Setup(a => a.GetPaymentAsync("pay_100", It.IsAny<CancellationToken>())).ReturnsAsync(Payment());

        var info = await Sut.CancelAsync(purchase.AgentPurchaseId, OwnerId);

        Assert.Equal("paid", info.Status);
        Assert.Equal(PaymentQueryService.AlreadyPaidMessage, info.Message);
        _ctx.AsaasMock.Verify(a => a.DeletePaymentAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Cancel_ShouldRefuse_ForMembers_PaidPurchases_AndRenewals()
    {
        var purchase = _ctx.SeedTokenPurchase();
        await Assert.ThrowsAsync<AgentOwnerRequiredException>(() => Sut.CancelAsync(purchase.AgentPurchaseId, MemberId));

        var paid = _ctx.SeedTokenPurchase(status: PurchasePaymentStatus.Paid, paymentId: "pay_paid");
        var notPending = await Assert.ThrowsAsync<InvalidOperationException>(() => Sut.CancelAsync(paid.AgentPurchaseId, OwnerId));
        Assert.Equal(PaymentQueryService.OnlyPendingMessage, notPending.Message);

        var renewal = _ctx.SeedTokenPurchase(paymentId: "pay_ren");
        renewal.Type = PurchaseType.Renewal;
        var renewalEx = await Assert.ThrowsAsync<InvalidOperationException>(() => Sut.CancelAsync(renewal.AgentPurchaseId, OwnerId));
        Assert.Equal(PaymentQueryService.RenewalCancelMessage, renewalEx.Message);
    }

    [Fact]
    public async Task Cancel_ShouldThrowUnavailable_WhenTheAsaasFailsOrIsOff()
    {
        var purchase = _ctx.SeedTokenPurchase();
        _ctx.AsaasMock.Setup(a => a.GetPaymentAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AsaasException("Asaas: HTTP 500.", HttpStatusCode.InternalServerError));
        await Assert.ThrowsAsync<PaymentUnavailableException>(() => Sut.CancelAsync(purchase.AgentPurchaseId, OwnerId));

        _ctx.AsaasMock.SetupGet(a => a.IsConfigured).Returns(false);
        await Assert.ThrowsAsync<PaymentUnavailableException>(() => Sut.CancelAsync(purchase.AgentPurchaseId, OwnerId));
        Assert.Equal(PurchasePaymentStatus.Pending, purchase.PaymentStatus);
    }

    [Fact]
    public async Task Cancel_ShouldCloseAPurchaseWithoutCharge_WithoutCallingTheAsaas()
    {
        var purchase = _ctx.SeedTokenPurchase(paymentId: null);

        var info = await Sut.CancelAsync(purchase.AgentPurchaseId, OwnerId);

        Assert.Equal("canceled", info.Status);
        _ctx.AsaasMock.Verify(a => a.GetPaymentAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
