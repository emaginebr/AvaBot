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
            new SubscriptionCardUpdateValidator(time), ctx.SavedCards, ctx.BoletoDownload).WithUser(userId);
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
        var pending = _ctx.SeedSubscription(PlanKeys.Max, status: AgentSubscriptionStatus.Pending, gatewayId: "sub_p");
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
        _ctx.WithRemoteSubscription();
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
        _ctx.WithRemoteSubscription();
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

    // ---------- Cartao salvo (feature 034, T026) ----------

    private const string SavedToken = "tok_salvo_2c4e6a8b-0d1f-4e3a-9b5c-7d9e1f3a5b88";

    private void SeedSavedCard() =>
        _ctx.SavedCardRepo.Setup(r => r.GetByUserAsync(OwnerId)).ReturnsAsync(new UserSavedCard
        {
            SavedCardId = 1, UserId = OwnerId, GatewayCustomerId = "cus_1", TokenEncrypted = "enc:" + SavedToken, Brand = "MASTERCARD",
            Last4 = "8275", CreatedAt = new DateTime(2026, 12, 9, 14, 2, 0, DateTimeKind.Utc)
        });

    [Fact]
    public async Task GetSavedCard_ShouldReturnBrandLast4AndDate_WithoutTheToken()
    {
        SeedSavedCard();

        var (status, body) = Read<SavedCardInfo?>(await Create(_ctx).GetSavedCard());

        Assert.Equal(200, status);
        Assert.True(body.Sucesso);
        Assert.Equal("MASTERCARD", body.Dados!.Brand);
        Assert.Equal("8275", body.Dados.Last4);
        Assert.Equal(new DateTime(2026, 12, 9, 14, 2, 0, DateTimeKind.Utc), body.Dados.CreatedAt);
        var json = System.Text.Json.JsonSerializer.Serialize(body);
        Assert.DoesNotContain(SavedToken, json);
        Assert.DoesNotContain("enc:", json);
        Assert.DoesNotContain("cus_1", json);
    }

    [Fact]
    public async Task GetSavedCard_ShouldReturnNullData_WithoutASavedCard()
    {
        var (status, body) = Read<SavedCardInfo?>(await Create(_ctx).GetSavedCard());

        Assert.Equal(200, status);
        Assert.True(body.Sucesso);
        Assert.Null(body.Dados);
    }

    [Fact]
    public async Task GetSavedCard_ShouldReadTheCardOfTheLoggedUser()
    {
        SeedSavedCard();

        var (_, body) = Read<SavedCardInfo?>(await Create(_ctx, MemberId).GetSavedCard());

        Assert.Null(body.Dados);
        _ctx.SavedCardRepo.Verify(r => r.GetByUserAsync(MemberId), Times.Once);
        _ctx.SavedCardRepo.Verify(r => r.GetByUserAsync(OwnerId), Times.Never);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeleteSavedCard_ShouldReturn200_EvenWithoutACard(bool existed)
    {
        _ctx.SavedCardRepo.Setup(r => r.DeleteByUserAsync(OwnerId)).ReturnsAsync(existed);

        var (status, body) = Read<object?>(await Create(_ctx).DeleteSavedCard());

        Assert.Equal(200, status);
        Assert.True(body.Sucesso);
        Assert.Equal("Cartão removido.", body.Mensagem);
        _ctx.SavedCardRepo.Verify(r => r.DeleteByUserAsync(OwnerId), Times.Once);
    }

    [Fact]
    public async Task SavedCardRoutes_ShouldReturn500_WithAFixedMessage_OnUnexpectedErrors()
    {
        _ctx.SavedCardRepo.Setup(r => r.GetByUserAsync(OwnerId)).ThrowsAsync(new Exception("detalhe interno " + SavedToken));
        _ctx.SavedCardRepo.Setup(r => r.DeleteByUserAsync(OwnerId)).ThrowsAsync(new Exception("detalhe interno " + SavedToken));

        var (getStatus, get) = Read<object>(await Create(_ctx).GetSavedCard());
        var (deleteStatus, delete) = Read<object>(await Create(_ctx).DeleteSavedCard());

        Assert.Equal(500, getStatus);
        Assert.Equal(500, deleteStatus);
        Assert.DoesNotContain(SavedToken, System.Text.Json.JsonSerializer.Serialize(get));
        Assert.DoesNotContain(SavedToken, System.Text.Json.JsonSerializer.Serialize(delete));
    }

    [Fact]
    public async Task StartSubscription_ShouldReturn400_SavedCardUnavailable_WithoutASavedCard()
    {
        _ctx.Owner.CpfCnpj = ValidCpf;
        _ctx.Owner.GatewayCustomerId = "cus_1";

        var (status, body) = Read<object>(await Create(_ctx).StartSubscription(AgentId,
            Subscribe(new PaymentInfo { Method = "credit_card", UseSavedCard = true }), default));

        Assert.Equal(400, status);
        Assert.Equal("Não há cartão salvo. Use outro cartão.", body.Mensagem);
        Assert.Equal(new[] { "saved_card_unavailable" }, body.Erros);
    }

    [Fact]
    public async Task StartSubscription_ShouldReturn402_WithTheSavedCardMessage_WhenTheSavedCardIsRefused()
    {
        _ctx.Owner.CpfCnpj = ValidCpf;
        _ctx.Owner.GatewayCustomerId = "cus_1";
        SeedSavedCard();
        _ctx.AsaasMock.Setup(a => a.CreateSubscriptionAsync(It.IsAny<AsaasSubscriptionRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AsaasException("Asaas: dados recusados.", HttpStatusCode.BadRequest, new[] { "invalid_creditCard" }));

        var result = Assert.IsType<ObjectResult>(await Create(_ctx).StartSubscription(AgentId,
            Subscribe(new PaymentInfo { Method = "credit_card", UseSavedCard = true }), default));

        Assert.Equal(402, result.StatusCode);
        var body = Assert.IsType<Result<PaymentCheckoutInfo?>>(result.Value);
        Assert.Equal("O cartão salvo foi recusado. Use outro cartão.", body.Mensagem);
        Assert.Equal(new[] { "payment_refused" }, body.Erros);
        Assert.Equal("refused", body.Dados!.Status);
        _ctx.SavedCardRepo.Verify(r => r.DeleteByUserAsync(It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task StartSubscription_ShouldReturn400_WhenTheSavedCardComesWithCardData()
    {
        var payment = Card();
        payment.UseSavedCard = true;

        var (status, body) = Read<object>(await Create(_ctx).StartSubscription(AgentId, Subscribe(payment), default));

        Assert.Equal(400, status);
        Assert.Equal(SavedCardService.SavedCardWithCardDataMessage, body.Mensagem);
        Assert.DoesNotContain("5162306219378829", System.Text.Json.JsonSerializer.Serialize(body));
    }

    [Fact]
    public async Task UpdateSubscriptionCard_WithSavedCard_ShouldReturnTheSummary_AndMapTheRefusal()
    {
        _ctx.Owner.CpfCnpj = ValidCpf;
        _ctx.Owner.GatewayCustomerId = "cus_1";
        SeedSavedCard();
        _ctx.SeedSubscription();
        _ctx.WithRemoteSubscription();
        var info = new SubscriptionCardUpdateInfo { UseSavedCard = true };
        _ctx.AsaasMock.Setup(a => a.UpdateSubscriptionCreditCardAsync("sub_1", It.IsAny<AsaasSubscriptionCreditCardRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasSubscriptionInfo { Id = "sub_1" });

        var (okStatus, ok) = Read<SubscriptionCardResultInfo>(await Create(_ctx).UpdateSubscriptionCard(AgentId, info, default));

        _ctx.AsaasMock.Setup(a => a.UpdateSubscriptionCreditCardAsync("sub_1", It.IsAny<AsaasSubscriptionCreditCardRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AsaasException("Asaas: dados recusados.", HttpStatusCode.BadRequest, new[] { "invalid_creditCard" }));
        var refused = Assert.IsType<ObjectResult>(await Create(_ctx).UpdateSubscriptionCard(AgentId, info, default));

        Assert.Equal(200, okStatus);
        Assert.Equal("8275", ok.Dados!.Card.Last4);
        Assert.Equal("MASTERCARD", ok.Dados.Card.Brand);
        Assert.Null(ok.Dados.Card.CardSaved);
        Assert.DoesNotContain("cardSaved", System.Text.Json.JsonSerializer.Serialize(ok.Dados.Card));
        Assert.Equal(402, refused.StatusCode);
        Assert.Equal(SavedCardService.SavedCardRefusedMessage, Assert.IsType<Result<PaymentCheckoutInfo?>>(refused.Value).Mensagem);
    }

    // ---------- PDF do boleto (feature 038, contracts/api.md secao 1) ----------

    private const string BankSlipUrl = "https://sandbox.asaas.com/b/pdf/xyz";

    private AgentPurchase SeedBoletoPurchase(string? bankSlipUrl = BankSlipUrl, byte[]? pdf = null)
    {
        var purchase = _ctx.SeedTokenPurchase(method: PaymentMethod.Boleto, paymentId: "pay_b");
        var remote = Payment("pay_b", AsaasPaymentStatus.PENDING, billingType: AsaasBillingType.BOLETO);
        remote.BankSlipUrl = bankSlipUrl;
        _ctx.AsaasMock.Setup(a => a.GetPaymentAsync("pay_b", It.IsAny<CancellationToken>())).ReturnsAsync(remote);
        _ctx.AsaasMock.Setup(a => a.DownloadBankSlipAsync(BankSlipUrl, It.IsAny<CancellationToken>())).ReturnsAsync(pdf);
        return purchase;
    }

    [Fact]
    public void DownloadBoleto_ShouldBeAGet_OnThePurchaseBoletoRoute()
    {
        var method = typeof(PaymentController).GetMethod(nameof(PaymentController.DownloadBoleto))!;
        var get = Assert.Single(method.GetCustomAttributes(typeof(Microsoft.AspNetCore.Mvc.HttpGetAttribute), false)
            .Cast<Microsoft.AspNetCore.Mvc.HttpGetAttribute>());

        Assert.Equal("purchases/{purchaseId:long}/boleto", get.Template);
    }

    [Fact]
    public async Task DownloadBoleto_ShouldReturnThePdf_ToAMember_WithoutCache()
    {
        var pdf = "%PDF-1.4 boleto"u8.ToArray();
        var purchase = SeedBoletoPurchase(pdf: pdf);
        var controller = Create(_ctx, MemberId);

        var file = Assert.IsType<FileContentResult>(await controller.DownloadBoleto(purchase.AgentPurchaseId, default));

        Assert.Equal("application/pdf", file.ContentType);
        Assert.Equal($"boleto-{purchase.AgentPurchaseId}.pdf", file.FileDownloadName);
        Assert.Equal(pdf, file.FileContents);
        Assert.Equal("no-store", controller.Response.Headers.CacheControl.ToString());
        Assert.Equal("nosniff", controller.Response.Headers.XContentTypeOptions.ToString());
        Assert.DoesNotContain(BankSlipUrl, _ctx.Logs.All);
    }

    [Fact]
    public async Task DownloadBoleto_ShouldReturn400_ForAPurchaseWithoutBoleto()
    {
        var purchase = _ctx.SeedTokenPurchase(method: PaymentMethod.Pix);

        var (status, body) = Read<object>(await Create(_ctx).DownloadBoleto(purchase.AgentPurchaseId, default));

        Assert.Equal(400, status);
        Assert.False(body.Sucesso);
        Assert.Equal("Esta compra não tem boleto.", body.Mensagem);
    }

    [Fact]
    public async Task DownloadBoleto_ShouldReturn404_ToANonMember_AndForAnUnknownPurchase()
    {
        var purchase = SeedBoletoPurchase(pdf: "%PDF"u8.ToArray());

        var (status, body) = Read<object>(await Create(_ctx, 999).DownloadBoleto(purchase.AgentPurchaseId, default));
        var (unknownStatus, unknown) = Read<object>(await Create(_ctx).DownloadBoleto(987654, default));

        Assert.Equal(404, status);
        Assert.Equal(PaymentQueryService.PurchaseNotFoundMessage, body.Mensagem);
        Assert.Equal(404, unknownStatus);
        Assert.Equal(PaymentQueryService.PurchaseNotFoundMessage, unknown.Mensagem);
        _ctx.AsaasMock.Verify(a => a.DownloadBankSlipAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task DownloadBoleto_ShouldReturn503_WhenThePdfIsUnavailable()
    {
        var purchase = SeedBoletoPurchase(pdf: null);

        var (status, body) = Read<object>(await Create(_ctx).DownloadBoleto(purchase.AgentPurchaseId, default));

        Assert.Equal(503, status);
        Assert.Equal("Boleto indisponível no momento. Tente de novo em instantes.", body.Mensagem);
        Assert.Equal(new[] { "boleto_unavailable" }, body.Erros);
        Assert.DoesNotContain("asaas", System.Text.Json.JsonSerializer.Serialize(body), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task DownloadBoleto_ShouldReturn503_WhenTheProviderFails()
    {
        var purchase = SeedBoletoPurchase();
        _ctx.AsaasMock.Setup(a => a.DownloadBankSlipAsync(BankSlipUrl, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AsaasException("Asaas indisponível no momento.", HttpStatusCode.ServiceUnavailable));

        var (status, body) = Read<object>(await Create(_ctx).DownloadBoleto(purchase.AgentPurchaseId, default));

        Assert.Equal(503, status);
        Assert.Equal(BoletoDownloadService.UnavailableErrorCode, Assert.Single(body.Erros));
        Assert.DoesNotContain("asaas", System.Text.Json.JsonSerializer.Serialize(body), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task DownloadBoleto_ShouldReturn503_WhenPaymentIsDisabled()
    {
        var ctx = new PaymentTestContext(asaasConfigured: false);
        var purchase = ctx.SeedTokenPurchase(method: PaymentMethod.Boleto, paymentId: "pay_b");

        var (status, body) = Read<object>(await Create(ctx).DownloadBoleto(purchase.AgentPurchaseId, default));

        Assert.Equal(503, status);
        Assert.Equal(BoletoDownloadService.UnavailableMessage, body.Mensagem);
    }
}
