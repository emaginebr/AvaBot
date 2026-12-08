using System.Net;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Moq;
using AvaBot.API.Controllers;
using AvaBot.API.Validators;
using AvaBot.Application.Services.Payments;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Asaas;
using AvaBot.DTO.Settings;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Tests.Application.Services;
using AvaBot.Tests.Application.Services.Payments;
using static AvaBot.Tests.Application.Services.Payments.PaymentTestContext;

namespace AvaBot.Tests.API.Controllers;

/// <summary>
/// Feature 032 (contracts/api.md): situacao e cancelamento da compra, dados do pagador e assinatura do plano. Codigos
/// 201/400/402/403/404/409/503 e mensagens fixas.
/// </summary>
public class PaymentControllerTest
{
    private readonly PaymentTestContext _ctx = new();

    public PaymentControllerTest()
    {
        _ctx.AsaasMock.Setup(a => a.FindCustomerByCpfCnpjAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasCustomerInfo { Id = "cus_1" });
        _ctx.AsaasMock.Setup(a => a.GetPixQrCodeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasPixQrCodeInfo { Payload = "000201" });
    }

    public static PaymentController Create(PaymentTestContext ctx, long userId = OwnerId, string remoteIp = "::ffff:200.100.50.25")
    {
        var time = new FixedTimeProvider { Now = ctx.Time.Now };
        var controller = new PaymentController(ctx.Query, ctx.Customers, new BillingProfileValidator(), ctx.SubscriptionService,
            ctx.SubscriptionCheckout, new SubscriptionCheckoutValidator(Options.Create(ctx.Plans), time),
            new SubscriptionCardUpdateValidator(time)).WithUser(userId);
        controller.HttpContext.Connection.RemoteIpAddress = IPAddress.Parse(remoteIp);
        return controller;
    }

    private static (int Status, Result<T> Body) Read<T>(IActionResult result)
    {
        var obj = Assert.IsAssignableFrom<ObjectResult>(result);
        return (obj.StatusCode ?? 200, Assert.IsType<Result<T>>(obj.Value));
    }

    private static SubscriptionCheckoutInfo Subscribe(PaymentInfo? payment = null, string plan = "business") =>
        new() { PlanKey = plan, BillingCycle = "monthly", Payment = payment ?? Pix() };

    // ---------- Compras ----------

    [Fact]
    public async Task GetPayment_ShouldReturnTheCheckout_ToAMember()
    {
        var purchase = _ctx.SeedTokenPurchase(createdAt: Now.AddSeconds(-10));

        var (status, body) = Read<PaymentCheckoutInfo>(await Create(_ctx, MemberId).GetPayment(purchase.AgentPurchaseId, default));

        Assert.Equal(200, status);
        Assert.True(body.Sucesso);
        Assert.Equal("000201", body.Dados!.Pix!.Payload);
    }

    [Fact]
    public async Task GetPayment_ShouldReturn404_ToANonMember()
    {
        var purchase = _ctx.SeedTokenPurchase();

        var (status, body) = Read<object>(await Create(_ctx, 999).GetPayment(purchase.AgentPurchaseId, default));

        Assert.Equal(404, status);
        Assert.Equal(PaymentQueryService.PurchaseNotFoundMessage, body.Mensagem);
    }

    [Fact]
    public async Task Cancel_ShouldReturn200_ForTheOwner_And403_ForAMember()
    {
        var purchase = _ctx.SeedTokenPurchase(paymentId: null);

        var (memberStatus, _) = Read<object>(await Create(_ctx, MemberId).Cancel(purchase.AgentPurchaseId, default));
        var (ownerStatus, body) = Read<PaymentCheckoutInfo>(await Create(_ctx).Cancel(purchase.AgentPurchaseId, default));

        Assert.Equal(403, memberStatus);
        Assert.Equal(200, ownerStatus);
        Assert.Equal("canceled", body.Dados!.Status);
    }

    [Fact]
    public async Task Cancel_ShouldReturn400_ForAPurchaseThatIsNotPending()
    {
        var purchase = _ctx.SeedTokenPurchase(status: PurchasePaymentStatus.Paid);

        var (status, body) = Read<object>(await Create(_ctx).Cancel(purchase.AgentPurchaseId, default));

        Assert.Equal(400, status);
        Assert.Equal(PaymentQueryService.OnlyPendingMessage, body.Mensagem);
    }

    // ---------- Dados do pagador ----------

    [Fact]
    public async Task BillingProfile_ShouldBeMasked_AndRefuseAnInvalidDocumentWithoutEcho()
    {
        var controller = Create(_ctx);

        var (badStatus, bad) = Read<object>(await controller.UpdateBillingProfile(new BillingProfileUpdateInfo { CpfCnpj = "52998224700" }));
        var (okStatus, ok) = Read<BillingProfileInfo>(await controller.UpdateBillingProfile(new BillingProfileUpdateInfo { CpfCnpj = ValidCpf }));
        var (getStatus, get) = Read<BillingProfileInfo>(await controller.GetBillingProfile());

        Assert.Equal(400, badStatus);
        Assert.Equal(CpfCnpj.InvalidMessage, bad.Mensagem);
        Assert.DoesNotContain("52998224700", System.Text.Json.JsonSerializer.Serialize(bad));
        Assert.Equal(200, okStatus);
        Assert.Equal("***.982.247-**", ok.Dados!.CpfCnpj);
        Assert.Equal(200, getStatus);
        Assert.True(get.Dados!.HasCpfCnpj);
    }

    // ---------- Assinatura ----------

    [Fact]
    public async Task GetSubscription_ShouldReturnNone_WithoutSubscription()
    {
        var (status, body) = Read<AgentSubscriptionInfo>(await Create(_ctx, MemberId).GetSubscription(AgentId));

        Assert.Equal(200, status);
        Assert.Equal("none", body.Dados!.Status);
    }

    [Fact]
    public async Task StartSubscription_ShouldReturn201_WithTheCheckout()
    {
        _ctx.AsaasMock.Setup(a => a.CreateSubscriptionAsync(It.IsAny<AsaasSubscriptionRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasSubscriptionInfo { Id = "sub_new" });
        _ctx.AsaasMock.Setup(a => a.ListSubscriptionPaymentsAsync("sub_new", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasListResponse<AsaasPaymentInfo> { Data = { Payment("pay_first", AsaasPaymentStatus.PENDING, 990m) } });

        var (status, body) = Read<PaymentCheckoutInfo>(await Create(_ctx).StartSubscription(AgentId, Subscribe(), default));

        Assert.Equal(201, status);
        Assert.Equal("Assinatura criada", body.Mensagem);
        Assert.Equal("pending", body.Dados!.Status);
    }

    [Fact]
    public async Task StartSubscription_ShouldPassTheIpv4OfTheBuyer_ToTheCardCharge()
    {
        AsaasSubscriptionRequest? sent = null;
        _ctx.AsaasMock.Setup(a => a.CreateSubscriptionAsync(It.IsAny<AsaasSubscriptionRequest>(), It.IsAny<CancellationToken>()))
            .Callback<AsaasSubscriptionRequest, CancellationToken>((r, _) => sent = r)
            .ReturnsAsync(new AsaasSubscriptionInfo { Id = "sub_new" });
        _ctx.AsaasMock.Setup(a => a.ListSubscriptionPaymentsAsync("sub_new", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasListResponse<AsaasPaymentInfo>());

        await Create(_ctx).StartSubscription(AgentId, Subscribe(Card()), default);

        Assert.Equal("200.100.50.25", sent!.RemoteIp);
    }

    [Fact]
    public async Task StartSubscription_ShouldReturn503_WhenPaymentIsDisabled()
    {
        _ctx.AsaasMock.SetupGet(a => a.IsConfigured).Returns(false);

        var (status, body) = Read<object>(await Create(_ctx).StartSubscription(AgentId, Subscribe(), default));

        Assert.Equal(503, status);
        Assert.Equal(PaymentUnavailableException.DefaultMessage, body.Mensagem);
        Assert.Equal(new[] { "payment_unavailable" }, body.Erros);
    }

    [Fact]
    public async Task StartSubscription_ShouldReturn400_WithAFixedMessage_ForAnInvalidCard()
    {
        var payment = Card();
        payment.CreditCard!.Number = "5162306219378820";

        var (status, body) = Read<object>(await Create(_ctx).StartSubscription(AgentId, Subscribe(payment), default));

        Assert.Equal(400, status);
        Assert.Equal("Número do cartão inválido.", body.Mensagem);
        Assert.DoesNotContain("5162306219378820", System.Text.Json.JsonSerializer.Serialize(body));
    }

    [Fact]
    public async Task StartSubscription_ShouldReturn402_WhenTheCardIsRefused()
    {
        _ctx.AsaasMock.Setup(a => a.CreateSubscriptionAsync(It.IsAny<AsaasSubscriptionRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AsaasException("Asaas: dados recusados.", HttpStatusCode.BadRequest, new[] { "invalid_creditCard" }));

        var result = Assert.IsType<ObjectResult>(await Create(_ctx).StartSubscription(AgentId, Subscribe(Card()), default));

        Assert.Equal(402, result.StatusCode);
        var body = Assert.IsType<Result<PaymentCheckoutInfo?>>(result.Value);
        Assert.Equal(PaymentRefusedException.DefaultMessage, body.Mensagem);
        Assert.Equal(new[] { "payment_refused" }, body.Erros);
        Assert.Equal("refused", body.Dados!.Status);
    }

    [Fact]
    public async Task StartSubscription_ShouldReturn409_WithThePendingPurchase()
    {
        var pending = _ctx.SeedSubscription(PlanKeys.Max, status: AgentSubscriptionStatus.Pending, asaasId: "sub_p");
        var open = _ctx.Purchases.Seed(new AgentPurchase
        {
            AgentId = AgentId, Type = PurchaseType.Upgrade, Amount = 2500m, PaymentStatus = PurchasePaymentStatus.Pending,
            PaymentMethod = PaymentMethod.Pix, AgentSubscriptionId = pending.AgentSubscriptionId, CreatedAt = Now
        });

        var result = Assert.IsType<ConflictObjectResult>(await Create(_ctx).StartSubscription(AgentId, Subscribe(), default));

        var body = Assert.IsType<Result<SubscriptionConflictInfo>>(result.Value);
        Assert.Equal(new[] { SubscriptionPendingConflictException.ErrorCode }, body.Erros);
        Assert.Equal(open.AgentPurchaseId, body.Dados!.PendingPurchaseId);
    }

    [Fact]
    public async Task StartSubscription_ShouldReturn409_WithTheLostFeatures_WithoutConfirm()
    {
        _ctx.Agent.PlanKey = PlanKeys.Max;
        _ctx.Agent.PowerBIEnabled = true;

        var result = Assert.IsType<ConflictObjectResult>(await Create(_ctx).StartSubscription(AgentId, Subscribe(), default));

        var body = Assert.IsType<Result<SubscriptionConflictInfo>>(result.Value);
        Assert.Contains("powerbi", body.Dados!.LostFeatures, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task StartSubscription_ShouldReturn403_ForAMember()
    {
        var (status, _) = Read<object>(await Create(_ctx, MemberId).StartSubscription(AgentId, Subscribe(), default));

        Assert.Equal(403, status);
    }

    [Fact]
    public async Task CancelSubscription_ShouldReturn400_WithoutSubscription_And200_WithOne()
    {
        var (noneStatus, none) = Read<object>(await Create(_ctx).CancelSubscription(AgentId));
        _ctx.Agent.PlanKey = PlanKeys.Business;
        _ctx.SeedSubscription();
        var (okStatus, ok) = Read<AgentSubscriptionInfo>(await Create(_ctx).CancelSubscription(AgentId));

        Assert.Equal(400, noneStatus);
        Assert.Equal(SubscriptionService.NoSubscriptionMessage, none.Mensagem);
        Assert.Equal(200, okStatus);
        Assert.Equal("canceled", ok.Dados!.Status);
    }

    [Fact]
    public async Task UpdateSubscriptionCard_ShouldReturnTheCardSummary()
    {
        _ctx.SeedSubscription();
        _ctx.AsaasMock.Setup(a => a.UpdateSubscriptionCreditCardAsync("sub_1", It.IsAny<AsaasSubscriptionCreditCardRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasSubscriptionInfo { Id = "sub_1", CreditCard = new AsaasCreditCardResult { CreditCardNumber = "8829", CreditCardBrand = "MASTERCARD" } });

        var (status, body) = Read<SubscriptionCardResultInfo>(await Create(_ctx).UpdateSubscriptionCard(AgentId,
            new SubscriptionCardUpdateInfo { CreditCard = TestCard(), CreditCardHolder = TestHolder() }, default));

        Assert.Equal(200, status);
        Assert.Equal("8829", body.Dados!.Card.Last4);
    }

    [Fact]
    public async Task UpdateSubscriptionCard_ShouldMapRefusalTo402_AndNoCardSubscriptionTo400_AndOffTo503()
    {
        var info = new SubscriptionCardUpdateInfo { CreditCard = TestCard(), CreditCardHolder = TestHolder() };

        var (noSubscription, _) = Read<object>(await Create(_ctx).UpdateSubscriptionCard(AgentId, info, default));

        _ctx.SeedSubscription();
        _ctx.AsaasMock.Setup(a => a.UpdateSubscriptionCreditCardAsync(It.IsAny<string>(), It.IsAny<AsaasSubscriptionCreditCardRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AsaasException("Asaas: dados recusados.", HttpStatusCode.BadRequest, new[] { "invalid_creditCard" }));
        var refused = Assert.IsType<ObjectResult>(await Create(_ctx).UpdateSubscriptionCard(AgentId, info, default));

        _ctx.AsaasMock.Setup(a => a.UpdateSubscriptionCreditCardAsync(It.IsAny<string>(), It.IsAny<AsaasSubscriptionCreditCardRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AsaasException("Asaas: HTTP 500.", HttpStatusCode.InternalServerError));
        var (failed, _) = Read<object>(await Create(_ctx).UpdateSubscriptionCard(AgentId, info, default));

        _ctx.AsaasMock.SetupGet(a => a.IsConfigured).Returns(false);
        var (off, _) = Read<object>(await Create(_ctx).UpdateSubscriptionCard(AgentId, info, default));

        Assert.Equal(400, noSubscription);
        Assert.Equal(402, refused.StatusCode);
        Assert.Null(Assert.IsType<Result<PaymentCheckoutInfo?>>(refused.Value).Dados);
        Assert.Equal(503, failed);
        Assert.Equal(503, off);
    }

    [Fact]
    public async Task Failures_ShouldNeverReturnTheExceptionMessage_OfUnexpectedErrors()
    {
        _ctx.Agents.Setup(r => r.GetByIdAsync(AgentId, OwnerId)).ThrowsAsync(new Exception("detalhe interno 5162306219378829"));

        var (status, body) = Read<object>(await Create(_ctx).GetSubscription(AgentId));

        Assert.Equal(500, status);
        Assert.Equal("Não foi possível concluir o pagamento agora. Tente de novo em instantes.", body.Mensagem);
        Assert.DoesNotContain("5162306219378829", System.Text.Json.JsonSerializer.Serialize(body));
    }
}
