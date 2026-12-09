using System.Net;
using Moq;
using AvaBot.Application.Services;
using AvaBot.Application.Services.Payments;
using AvaBot.Application.Services.Plans;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Asaas;
using AvaBot.Infra.Interfaces.AppServices;
using static AvaBot.Tests.Application.Services.Payments.PaymentTestContext;

namespace AvaBot.Tests.Application.Services.Payments;

/// <summary>
/// Feature 032 (T024/T032): compra de pacote de tokens com PIX, boleto ou cartao. O credito so entra na confirmacao;
/// so o dono; pagamento desligado; compra pendente repetida; falhas do Asaas.
/// </summary>
public class TokenCheckoutServiceTest
{
    private readonly PaymentTestContext _ctx = new();
    private TokenCheckoutService Sut => _ctx.TokenCheckout;

    private AsaasPaymentRequest? _sent;
    private string? _sentCardNumber;

    public TokenCheckoutServiceTest()
    {
        _ctx.AsaasMock.Setup(a => a.FindCustomerByCpfCnpjAsync(ValidCpf, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasCustomerInfo { Id = "cus_1" });
        _ctx.AsaasMock.Setup(a => a.GetPixQrCodeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasPixQrCodeInfo { EncodedImage = "iVBOR", Payload = "000201", ExpirationDate = "2026-12-09 12:00:00" });
        _ctx.AsaasMock.Setup(a => a.GetBoletoAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasBoletoInfo { IdentificationField = "23793.38128" });
    }

    private void CreatedIs(Func<AsaasPaymentRequest, AsaasPaymentInfo> respond) =>
        _ctx.AsaasMock.Setup(a => a.CreatePaymentAsync(It.IsAny<AsaasPaymentRequest>(), It.IsAny<CancellationToken>()))
            .Callback<AsaasPaymentRequest, CancellationToken>((r, _) =>
            {
                _sent = r;
                _sentCardNumber = r.CreditCard?.Number;
            })
            .ReturnsAsync((AsaasPaymentRequest r, CancellationToken _) => respond(r));

    private void CreateFails(AsaasException ex) =>
        _ctx.AsaasMock.Setup(a => a.CreatePaymentAsync(It.IsAny<AsaasPaymentRequest>(), It.IsAny<CancellationToken>())).ThrowsAsync(ex);

    // ---------- PIX e boleto ----------

    [Fact]
    public async Task Start_WithPix_ShouldCreatePendingPurchaseAndCharge_WithoutCrediting()
    {
        CreatedIs(r => Payment("pay_1", AsaasPaymentStatus.PENDING, r.Value, AsaasBillingType.PIX, dueDate: r.DueDate));

        var checkout = await Sut.StartAsync(AgentId, OwnerId, 5_000_000, Pix(), null);

        var purchase = Assert.Single(_ctx.Purchases.Items);
        Assert.Equal(PurchaseType.TokenPack, purchase.Type);
        Assert.Equal(5_000_000, purchase.Tokens);
        Assert.Equal(24.75m, purchase.Amount);
        Assert.Equal(PaymentMethod.Pix, purchase.PaymentMethod);
        Assert.Equal(PurchasePaymentStatus.Pending, purchase.PaymentStatus);
        Assert.Equal("pay_1", purchase.AsaasPaymentId);
        Assert.Equal(new DateOnly(2026, 12, 9), purchase.DueDate);

        Assert.Equal("cus_1", _sent!.Customer);
        Assert.Equal(AsaasBillingType.PIX, _sent.BillingType);
        Assert.Equal(24.75m, _sent.Value);
        Assert.Equal("2026-12-09", _sent.DueDate);
        Assert.Equal($"purchase:{purchase.AgentPurchaseId}", _sent.ExternalReference);
        Assert.Contains("5.000.000 tokens", _sent.Description);
        Assert.Null(_sent.CreditCard);
        Assert.Null(_sent.RemoteIp);

        Assert.Equal("pending", checkout.Status);
        Assert.Equal("pix", checkout.Method);
        Assert.Equal(24.75m, checkout.Amount);
        Assert.Equal("BRL", checkout.Currency);
        Assert.Equal("000201", checkout.Pix!.Payload);
        Assert.Equal("iVBOR", checkout.Pix.QrCodeImage);
        Assert.Equal(new DateTime(2026, 12, 9, 15, 0, 0, DateTimeKind.Utc), checkout.Pix.ExpiresAt);
        Assert.Null(checkout.Boleto);
        Assert.Equal(PaymentCheckoutFactory.PixPendingMessage, checkout.Message);
        Assert.DoesNotContain(_ctx.TokenLotRepo.Items, l => l.Source == TokenLotSource.Purchase);
    }

    [Fact]
    public async Task Start_WithBoleto_ShouldUseTheBoletoDueDate_AndShowTheLine()
    {
        CreatedIs(r =>
        {
            var p = Payment("pay_2", AsaasPaymentStatus.PENDING, r.Value, AsaasBillingType.BOLETO, dueDate: r.DueDate);
            p.BankSlipUrl = "https://sandbox.asaas.com/b/pdf/x";
            return p;
        });

        var checkout = await Sut.StartAsync(AgentId, OwnerId, 10_000_000, Boleto(), null);

        Assert.Equal(AsaasBillingType.BOLETO, _sent!.BillingType);
        Assert.Equal("2026-12-11", _sent.DueDate);
        Assert.Equal(49.50m, _sent.Value);
        Assert.Equal("boleto", checkout.Method);
        Assert.Equal("23793.38128", checkout.Boleto!.IdentificationField);
        Assert.Equal("https://sandbox.asaas.com/b/pdf/x", checkout.Boleto.BankSlipUrl);
        Assert.Equal(new DateOnly(2026, 12, 11), checkout.Boleto.DueDate);
        Assert.Null(checkout.Pix);
        Assert.Equal(PaymentCheckoutFactory.BoletoPendingMessage, checkout.Message);
    }

    [Fact]
    public async Task Start_ShouldUseTheStoredDocument_WhenNoneIsInformed()
    {
        _ctx.Owner.CpfCnpj = ValidCpf;
        _ctx.Owner.AsaasCustomerId = "cus_stored";
        CreatedIs(r => Payment("pay_1", AsaasPaymentStatus.PENDING, r.Value));

        await Sut.StartAsync(AgentId, OwnerId, 5_000_000, Pix(cpf: null), null);

        Assert.Equal("cus_stored", _sent!.Customer);
    }

    // ---------- Cartao ----------

    [Fact]
    public async Task Start_WithApprovedCard_ShouldCreditRightAway_AndReturnPaid()
    {
        CreatedIs(r =>
        {
            var p = Payment("pay_3", AsaasPaymentStatus.CONFIRMED, r.Value, AsaasBillingType.CREDIT_CARD, dueDate: r.DueDate);
            p.CreditCard = new AsaasCreditCardResult { CreditCardNumber = "8829", CreditCardBrand = "MASTERCARD" };
            return p;
        });

        var checkout = await Sut.StartAsync(AgentId, OwnerId, 5_000_000, Card(), RemoteIp);

        Assert.Equal(AsaasBillingType.CREDIT_CARD, _sent!.BillingType);
        Assert.Equal("5162306219378829", _sentCardNumber);
        Assert.Equal(RemoteIp, _sent.RemoteIp);
        Assert.Equal("2026-12-08", _sent.DueDate);
        // O cartao so vive na requisicao: o objeto e limpo depois do envio.
        Assert.Null(_sent.CreditCard);
        Assert.Null(_sent.CreditCardHolderInfo);

        Assert.Equal("paid", checkout.Status);
        Assert.Equal("credit_card", checkout.Method);
        Assert.Equal("8829", checkout.Card!.Last4);
        Assert.Equal("MASTERCARD", checkout.Card.Brand);
        Assert.Equal(PaymentCheckoutFactory.PaidMessage, checkout.Message);
        Assert.Single(_ctx.TokenLotRepo.Items, l => l.Source == TokenLotSource.Purchase && l.TokensGranted == 5_000_000);
        var purchase = Assert.Single(_ctx.Purchases.Items);
        Assert.Equal(PurchasePaymentStatus.Paid, purchase.PaymentStatus);
        Assert.Equal("8829", purchase.CardLast4);
    }

    [Fact]
    public async Task Start_WithCardInAnalysis_ShouldReturnPending()
    {
        CreatedIs(r => Payment("pay_3", AsaasPaymentStatus.AWAITING_RISK_ANALYSIS, r.Value, AsaasBillingType.CREDIT_CARD));

        var checkout = await Sut.StartAsync(AgentId, OwnerId, 5_000_000, Card(), RemoteIp);

        Assert.Equal("pending", checkout.Status);
        Assert.Equal(PaymentCheckoutFactory.CardPendingMessage, checkout.Message);
        Assert.Null(checkout.Pix);
        Assert.DoesNotContain(_ctx.TokenLotRepo.Items, l => l.Source == TokenLotSource.Purchase);
    }

    [Fact]
    public async Task Start_WithRefusedCard_ShouldThrow402_WithTheRefusedPurchase()
    {
        CreateFails(new AsaasException("Asaas: dados recusados.", HttpStatusCode.BadRequest, new[] { "invalid_creditCard" }));

        var ex = await Assert.ThrowsAsync<PaymentRefusedException>(() => Sut.StartAsync(AgentId, OwnerId, 5_000_000, Card(), RemoteIp));

        Assert.Equal(PaymentRefusedException.DefaultMessage, ex.Message);
        Assert.Equal("refused", ex.Checkout!.Status);
        var purchase = Assert.Single(_ctx.Purchases.Items);
        Assert.Equal(PurchasePaymentStatus.Refused, purchase.PaymentStatus);
        Assert.Null(purchase.AsaasPaymentId);
        Assert.DoesNotContain(_ctx.TokenLotRepo.Items, l => l.Source == TokenLotSource.Purchase);
    }

    [Fact]
    public async Task Start_WithCardDataRejected_ShouldThrowAFixedBadRequest()
    {
        CreateFails(new AsaasException("Asaas: dados recusados.", HttpStatusCode.BadRequest, new[] { "invalid_holderInfo" }));

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => Sut.StartAsync(AgentId, OwnerId, 5_000_000, Card(), RemoteIp));

        Assert.Equal(TokenCheckoutService.CardDataMessage, ex.Message);
        Assert.Equal(PurchasePaymentStatus.Canceled, _ctx.Purchases.Items.Single().PaymentStatus);
    }

    [Fact]
    public async Task Start_WithCard_ShouldRequireTheRemoteIp_AndTheCardData()
    {
        var noIp = await Assert.ThrowsAsync<ArgumentException>(() => Sut.StartAsync(AgentId, OwnerId, 5_000_000, Card(), " "));
        var noCard = await Assert.ThrowsAsync<ArgumentException>(() => Sut.StartAsync(AgentId, OwnerId, 5_000_000,
            new PaymentInfo { Method = "credit_card", CpfCnpj = ValidCpf }, RemoteIp));

        Assert.Equal(TokenCheckoutService.RemoteIpMessage, noIp.Message);
        Assert.Equal(TokenCheckoutService.CardRequiredMessage, noCard.Message);
        Assert.Empty(_ctx.Purchases.Items);
    }

    [Fact]
    public async Task Start_WithApprovedCard_ShouldAnswerPendingApply_WhenTheCreditFails()
    {
        CreatedIs(r => Payment("pay_3", AsaasPaymentStatus.CONFIRMED, r.Value, AsaasBillingType.CREDIT_CARD));
        _ctx.TokenPackRepo.Setup(r => r.AddAsync(It.IsAny<AgentTokenPack>())).ThrowsAsync(new InvalidOperationException("banco"));

        var checkout = await Sut.StartAsync(AgentId, OwnerId, 5_000_000, Card(), RemoteIp);

        Assert.Equal(TokenCheckoutService.ApplyPendingMessage, checkout.Message);
    }

    // ---------- Regras de acesso e entrada ----------

    [Fact]
    public async Task Start_ShouldBeOnlyForTheOwner()
    {
        var ex = await Assert.ThrowsAsync<AgentOwnerRequiredException>(() => Sut.StartAsync(AgentId, MemberId, 5_000_000, Pix(), null));

        Assert.Equal(AgentOwnerRequiredException.OwnerOnlyMessage, ex.Message);
        Assert.Empty(_ctx.Purchases.Items);
    }

    [Fact]
    public async Task Start_ShouldThrowNotFound_ForANonMember()
    {
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Sut.StartAsync(AgentId, 999, 5_000_000, Pix(), null));
    }

    [Fact]
    public async Task Start_ShouldThrowUnavailable_WhenPaymentIsDisabled()
    {
        _ctx.AsaasMock.SetupGet(a => a.IsConfigured).Returns(false);

        await Assert.ThrowsAsync<PaymentUnavailableException>(() => Sut.StartAsync(AgentId, OwnerId, 5_000_000, Pix(), null));

        Assert.Empty(_ctx.Purchases.Items);
        _ctx.AsaasMock.Verify(a => a.CreatePaymentAsync(It.IsAny<AsaasPaymentRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(2_000_000, TokenPackService.InvalidPackMessage)]
    [InlineData(0, TokenPackService.InvalidPackMessage)]
    [InlineData(1_000_000, "Valor abaixo do mínimo de R$ 5,00 para pagamento.")]
    public async Task Start_ShouldRefuseInvalidOrBelowMinimumPacks(long tokens, string message)
    {
        var ex = await Assert.ThrowsAsync<ArgumentException>(() => Sut.StartAsync(AgentId, OwnerId, tokens, Pix(), null));

        Assert.Equal(message, ex.Message);
        Assert.Empty(_ctx.Purchases.Items);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("cheque")]
    public async Task Start_ShouldRequireAPaymentMethod(string? method)
    {
        var ex = await Assert.ThrowsAsync<ArgumentException>(() => Sut.StartAsync(AgentId, OwnerId, 5_000_000,
            new PaymentInfo { Method = method }, null));

        Assert.Equal(TokenCheckoutService.PaymentMethodRequiredMessage, ex.Message);
    }

    [Fact]
    public async Task Start_ShouldRequireADocument_WhenTheUserHasNone()
    {
        var ex = await Assert.ThrowsAsync<ArgumentException>(() => Sut.StartAsync(AgentId, OwnerId, 5_000_000, Pix(cpf: null), null));

        Assert.Equal(CpfCnpj.InvalidMessage, ex.Message);
        Assert.Empty(_ctx.Purchases.Items);
    }

    // ---------- Compra pendente repetida ----------

    [Fact]
    public async Task Start_ShouldReturnConflict_WithThePendingPurchase_WhenTheSamePackIsStillPending()
    {
        var pending = _ctx.SeedTokenPurchase(paymentId: "pay_old");
        _ctx.AsaasMock.Setup(a => a.GetPaymentAsync("pay_old", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Payment("pay_old", AsaasPaymentStatus.PENDING));

        var ex = await Assert.ThrowsAsync<PaymentPendingConflictException>(() => Sut.StartAsync(AgentId, OwnerId, 5_000_000, Pix(), null));

        Assert.Equal(pending.AgentPurchaseId, ex.Checkout.PurchaseId);
        Assert.Equal("pending", ex.Checkout.Status);
        Assert.Equal("000201", ex.Checkout.Pix!.Payload);
        Assert.Single(_ctx.Purchases.Items);
        _ctx.AsaasMock.Verify(a => a.CreatePaymentAsync(It.IsAny<AsaasPaymentRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Start_ShouldApplyThePendingOne_AndCreateANewPurchase_WhenItWasAlreadyPaid()
    {
        var pending = _ctx.SeedTokenPurchase(paymentId: "pay_old");
        _ctx.AsaasMock.Setup(a => a.GetPaymentAsync("pay_old", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Payment("pay_old", AsaasPaymentStatus.RECEIVED));
        CreatedIs(r => Payment("pay_new", AsaasPaymentStatus.PENDING, r.Value));

        await Sut.StartAsync(AgentId, OwnerId, 5_000_000, Pix(), null);

        Assert.Equal(PurchasePaymentStatus.Paid, pending.PaymentStatus);
        Assert.Equal(2, _ctx.Purchases.Items.Count);
        Assert.Single(_ctx.TokenLotRepo.Items, l => l.Source == TokenLotSource.Purchase && l.TokensGranted == 5_000_000);
    }

    [Fact]
    public async Task Start_ShouldCancelAnInterruptedPurchase_WithoutPayment_OlderThanFiveMinutes()
    {
        var stale = _ctx.SeedTokenPurchase(paymentId: null, createdAt: Now.AddMinutes(-6));
        CreatedIs(r => Payment("pay_new", AsaasPaymentStatus.PENDING, r.Value));

        await Sut.StartAsync(AgentId, OwnerId, 5_000_000, Pix(), null);

        Assert.Equal(PurchasePaymentStatus.Canceled, stale.PaymentStatus);
        Assert.Equal(2, _ctx.Purchases.Items.Count);
    }

    [Fact]
    public async Task Start_ShouldReturnConflict_ForARecentInterruptedPurchase()
    {
        _ctx.SeedTokenPurchase(paymentId: null, createdAt: Now.AddMinutes(-1));

        await Assert.ThrowsAsync<PaymentPendingConflictException>(() => Sut.StartAsync(AgentId, OwnerId, 5_000_000, Pix(), null));
    }

    [Fact]
    public async Task Start_ShouldAllowADifferentPack_WhileAnotherIsPending()
    {
        _ctx.SeedTokenPurchase(tokens: 10_000_000, amount: 49.5m, paymentId: "pay_other");
        CreatedIs(r => Payment("pay_new", AsaasPaymentStatus.PENDING, r.Value));

        await Sut.StartAsync(AgentId, OwnerId, 5_000_000, Pix(), null);

        Assert.Equal(2, _ctx.Purchases.Items.Count);
    }

    // ---------- Falhas do Asaas ----------

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData((HttpStatusCode)429)]
    public async Task Start_ShouldThrowUnavailable_AndCancelThePurchase_WhenTheAsaasFails(HttpStatusCode status)
    {
        CreateFails(new AsaasException("Asaas: falha.", status));

        await Assert.ThrowsAsync<PaymentUnavailableException>(() => Sut.StartAsync(AgentId, OwnerId, 5_000_000, Pix(), null));

        Assert.Equal(PurchasePaymentStatus.Canceled, _ctx.Purchases.Items.Single().PaymentStatus);
    }

    [Fact]
    public async Task Start_ShouldThrowUnavailable_OnTimeout()
    {
        CreateFails(new AsaasException("Asaas indisponível no momento."));

        await Assert.ThrowsAsync<PaymentUnavailableException>(() => Sut.StartAsync(AgentId, OwnerId, 5_000_000, Pix(), null));
    }

    [Fact]
    public async Task Start_ShouldThrowAFixedBadRequest_WhenTheAsaasRejectsThePayer()
    {
        CreateFails(new AsaasException("Asaas: dados recusados.", HttpStatusCode.BadRequest, new[] { "invalid_cpfCnpj" }));

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => Sut.StartAsync(AgentId, OwnerId, 5_000_000, Pix(), null));

        Assert.Equal(TokenCheckoutService.PayerDataMessage, ex.Message);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, typeof(ArgumentException))]
    [InlineData(HttpStatusCode.ServiceUnavailable, typeof(PaymentUnavailableException))]
    public async Task Start_ShouldMapCustomerFailures_WithoutCreatingThePurchase(HttpStatusCode status, Type expected)
    {
        _ctx.AsaasMock.Setup(a => a.FindCustomerByCpfCnpjAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AsaasException("Asaas: falha.", status));

        var ex = await Assert.ThrowsAnyAsync<Exception>(() => Sut.StartAsync(AgentId, OwnerId, 5_000_000, Pix(), null));

        Assert.IsType(expected, ex);
        Assert.Empty(_ctx.Purchases.Items);
    }

    [Fact]
    public async Task Start_ShouldRecreateTheCustomerOnce_WhenTheStoredOneNoLongerExists()
    {
        _ctx.Owner.CpfCnpj = ValidCpf;
        _ctx.Owner.AsaasCustomerId = "cus_gone";
        var calls = 0;
        _ctx.AsaasMock.Setup(a => a.CreatePaymentAsync(It.IsAny<AsaasPaymentRequest>(), It.IsAny<CancellationToken>()))
            .Callback<AsaasPaymentRequest, CancellationToken>((r, _) => _sent = r)
            .Returns((AsaasPaymentRequest r, CancellationToken _) => ++calls == 1
                ? Task.FromException<AsaasPaymentInfo>(new AsaasException("Asaas: recurso não encontrado.", HttpStatusCode.NotFound))
                : Task.FromResult(Payment("pay_1", AsaasPaymentStatus.PENDING, r.Value)));

        var checkout = await Sut.StartAsync(AgentId, OwnerId, 5_000_000, Pix(cpf: null), null);

        Assert.Equal(2, calls);
        Assert.Equal("cus_1", _sent!.Customer);
        Assert.Equal("cus_1", _ctx.Owner.AsaasCustomerId);
        Assert.Equal("pending", checkout.Status);
    }

    // ---------- Catalogo ----------

    [Fact]
    public void DecorateCatalog_ShouldAddPricesAndAvailability()
    {
        var catalog = _ctx.PlanService.GetCatalog();

        var decorated = Sut.DecorateCatalog(catalog);

        Assert.Equal(3, decorated.TokenPackPrices.Count);
        Assert.False(decorated.TokenPackPrices[0].Available);
        Assert.True(decorated.Payments!.Enabled);
        Assert.Equal(new[] { "pix", "boleto", "credit_card" }, decorated.Payments.Methods);
        Assert.Equal(5.00m, decorated.Payments.MinimumChargeBrl);
    }

    [Fact]
    public void GetAvailability_ShouldBeDisabled_WithoutTheKey()
    {
        _ctx.AsaasMock.SetupGet(a => a.IsConfigured).Returns(false);

        var availability = Sut.GetAvailability();

        Assert.False(availability.Enabled);
        Assert.Empty(availability.Methods);
    }
}
