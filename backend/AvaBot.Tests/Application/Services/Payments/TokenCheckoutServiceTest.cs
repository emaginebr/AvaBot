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
    private string? _sentToken;
    private bool _sentHolder;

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
                _sentToken = r.CreditCardToken;
                _sentHolder = r.CreditCardHolderInfo != null;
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
        Assert.Equal("pay_1", purchase.GatewayPaymentId);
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
        Assert.True(checkout.Boleto.PdfAvailable);
        Assert.DoesNotContain("asaas", System.Text.Json.JsonSerializer.Serialize(checkout), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(new DateOnly(2026, 12, 11), checkout.Boleto.DueDate);
        Assert.Null(checkout.Pix);
        Assert.Equal(PaymentCheckoutFactory.BoletoPendingMessage, checkout.Message);
    }

    [Fact]
    public async Task Start_WithBoleto_WithoutPdfUrl_ShouldReportThePdfAsUnavailable()
    {
        CreatedIs(r => Payment("pay_2", AsaasPaymentStatus.PENDING, r.Value, AsaasBillingType.BOLETO, dueDate: r.DueDate));

        var checkout = await Sut.StartAsync(AgentId, OwnerId, 10_000_000, Boleto(), null);

        Assert.Equal("boleto", checkout.Method);
        Assert.False(checkout.Boleto!.PdfAvailable);
    }

    [Fact]
    public async Task Start_ShouldUseTheStoredDocument_WhenNoneIsInformed()
    {
        _ctx.Owner.CpfCnpj = ValidCpf;
        _ctx.Owner.GatewayCustomerId = "cus_stored";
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
        Assert.Null(purchase.GatewayPaymentId);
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

    // ---------- Cartao salvo (feature 034, T024) ----------

    private const string NewToken = "tok_novo_0b5d7e21-93aa-4c1f-b6e2-5a8c9d0e1f23";
    private const string SavedToken = "tok_salvo_6a2e4c80-1b7f-4d39-a5e0-7c3b9f2d8e44";

    private void WithStoredCustomer()
    {
        _ctx.Owner.CpfCnpj = ValidCpf;
        _ctx.Owner.GatewayCustomerId = "cus_1";
    }

    private void TokenizeReturns() =>
        _ctx.AsaasMock.Setup(a => a.TokenizeCreditCardAsync(It.IsAny<AsaasTokenizeRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasTokenizeResult { CreditCardToken = NewToken, CreditCardBrand = "MASTERCARD", CreditCardNumber = "8829" });

    private void SeedSavedCard(string customerId = "cus_1") =>
        _ctx.SavedCardRepo.Setup(r => r.GetByUserAsync(OwnerId)).ReturnsAsync(new UserSavedCard
        {
            UserId = OwnerId, GatewayCustomerId = customerId, TokenEncrypted = "enc:" + SavedToken, Brand = "VISA", Last4 = "4242",
            CreatedAt = Now.AddDays(-3)
        });

    private static PaymentInfo SavedCard(string? cpf = null) =>
        new() { Method = PaymentEnumNames.CreditCard, CpfCnpj = cpf, UseSavedCard = true };

    private static PaymentInfo CardToSave()
    {
        var payment = Card();
        payment.SaveCard = true;
        return payment;
    }

    [Fact]
    public async Task Start_WithSaveCard_ShouldChargeWithTheToken_AndSaveTheCard_WhenApproved()
    {
        WithStoredCustomer();
        TokenizeReturns();
        UserSavedCard? saved = null;
        _ctx.SavedCardRepo.Setup(r => r.UpsertAsync(It.IsAny<UserSavedCard>()))
            .Callback<UserSavedCard>(c => saved = c).ReturnsAsync((UserSavedCard c) => c);
        CreatedIs(r => Payment("pay_3", AsaasPaymentStatus.CONFIRMED, r.Value, AsaasBillingType.CREDIT_CARD, dueDate: r.DueDate));

        var checkout = await Sut.StartAsync(AgentId, OwnerId, 5_000_000, CardToSave(), RemoteIp);

        // A cobranca vai com o token, sem o cartao aberto.
        Assert.Equal(NewToken, _sentToken);
        Assert.Null(_sentCardNumber);
        Assert.False(_sentHolder);
        Assert.Equal(RemoteIp, _sent!.RemoteIp);
        Assert.Null(_sent.CreditCardToken); // limpo depois do envio

        Assert.True(checkout.CardSaved);
        Assert.Equal("Cartão salvo para as próximas compras.", checkout.CardSavedMessage);
        Assert.Equal("paid", checkout.Status);
        Assert.Equal("8829", checkout.Card!.Last4);

        var purchase = Assert.Single(_ctx.Purchases.Items);
        Assert.False(purchase.PaidWithSavedCard);
        Assert.Equal("8829", purchase.CardLast4);
        Assert.Equal("MASTERCARD", purchase.CardBrand);
        Assert.Equal("enc:" + NewToken, saved!.TokenEncrypted);
        Assert.Equal("cus_1", saved.GatewayCustomerId);
    }

    // Research R10: com a cobranca aceita (pendente), o cartao e salvo e a compra registra que o salvou.
    [Theory]
    [InlineData(AsaasPaymentStatus.AWAITING_RISK_ANALYSIS)]
    [InlineData(AsaasPaymentStatus.PENDING)]
    public async Task Start_WithSaveCard_ShouldSaveTheCard_WhileThePaymentIsPending(string status)
    {
        var store = StartPendingWithSaveCard(status);

        var checkout = await Sut.StartAsync(AgentId, OwnerId, 5_000_000, CardToSave(), RemoteIp);

        Assert.Equal(NewToken, _sentToken);
        Assert.Equal("pending", checkout.Status);
        Assert.True(checkout.CardSaved);
        Assert.Equal(SavedCardService.CardSavedMessage, checkout.CardSavedMessage);
        var purchase = Assert.Single(_ctx.Purchases.Items);
        Assert.True(purchase.SavedCardOnPurchase);
        Assert.Equal(PurchasePaymentStatus.Pending, purchase.PaymentStatus);
        var saved = store[OwnerId];
        Assert.Equal("enc:" + NewToken, saved.TokenEncrypted);
        Assert.Equal("cus_1", saved.GatewayCustomerId);
        Assert.Equal("8829", saved.Last4);
        // O instante gravado e o created_at da compra (criterio da remocao na recusa posterior).
        Assert.Equal(purchase.CreatedAt, saved.UpdatedAt);
    }

    [Fact]
    public async Task Start_WithSaveCard_ShouldMarkThePurchase_WhenApproved()
    {
        WithStoredCustomer();
        TokenizeReturns();
        _ctx.UseSavedCardStore();
        CreatedIs(r => Payment("pay_3", AsaasPaymentStatus.CONFIRMED, r.Value, AsaasBillingType.CREDIT_CARD, dueDate: r.DueDate));

        await Sut.StartAsync(AgentId, OwnerId, 5_000_000, CardToSave(), RemoteIp);

        Assert.True(Assert.Single(_ctx.Purchases.Items).SavedCardOnPurchase);
    }

    [Fact]
    public async Task Start_WithSaveCard_ShouldNotSaveTheCard_WhenImmediatelyRefused()
    {
        WithStoredCustomer();
        TokenizeReturns();
        var store = _ctx.UseSavedCardStore();
        CreateFails(new AsaasException("Asaas: recusado.", HttpStatusCode.BadRequest, new[] { "invalid_creditCard" }));

        await Assert.ThrowsAsync<PaymentRefusedException>(() => Sut.StartAsync(AgentId, OwnerId, 5_000_000, CardToSave(), RemoteIp));

        Assert.Empty(store);
        Assert.False(Assert.Single(_ctx.Purchases.Items).SavedCardOnPurchase);
    }

    // Research R10: a compra pendente que salvou o cartao e depois recusada ou reprovada (aviso ou conciliacao).
    [Theory]
    [InlineData(AsaasWebhookEvents.PAYMENT_REPROVED_BY_RISK_ANALYSIS)]
    [InlineData(AsaasWebhookEvents.PAYMENT_CREDIT_CARD_CAPTURE_REFUSED)]
    public async Task PendingPurchase_ThatSavedTheCard_ShouldDeleteIt_WhenRefusedLater(string eventName)
    {
        var store = StartPendingWithSaveCard(AsaasPaymentStatus.AWAITING_RISK_ANALYSIS);
        await Sut.StartAsync(AgentId, OwnerId, 5_000_000, CardToSave(), RemoteIp);
        var purchase = Assert.Single(_ctx.Purchases.Items);
        Assert.NotEmpty(store);
        _ctx.Time.Advance(TimeSpan.FromMinutes(20));

        await _ctx.Apply.SyncAsync(purchase,
            Payment("pay_3", AsaasPaymentStatus.AWAITING_RISK_ANALYSIS, purchase.Amount!.Value, AsaasBillingType.CREDIT_CARD), eventName);

        Assert.Equal(PurchasePaymentStatus.Refused, purchase.PaymentStatus);
        Assert.Empty(store);
        Assert.Contains("Cartao salvo do usuario 7 removido: a compra", _ctx.Logs.All);
    }

    [Fact]
    public async Task PendingPurchase_ThatSavedTheCard_ShouldDeleteIt_WhenTheChargeIsCanceledBeforePaid()
    {
        var store = StartPendingWithSaveCard(AsaasPaymentStatus.PENDING);
        await Sut.StartAsync(AgentId, OwnerId, 5_000_000, CardToSave(), RemoteIp);
        var purchase = Assert.Single(_ctx.Purchases.Items);

        await _ctx.Apply.SyncAsync(purchase, null, AsaasWebhookEvents.PAYMENT_DELETED);

        Assert.Equal(PurchasePaymentStatus.Canceled, purchase.PaymentStatus);
        Assert.Empty(store);
    }

    [Theory]
    [InlineData("4242")]
    [InlineData("8829")] // o mesmo cartao, salvo de novo depois: e outro token, que continua
    public async Task PendingPurchase_ThatSavedTheCard_ShouldKeepTheCard_WhenItWasReplacedBeforeTheRefusal(string newLast4)
    {
        var store = StartPendingWithSaveCard(AsaasPaymentStatus.AWAITING_RISK_ANALYSIS);
        await Sut.StartAsync(AgentId, OwnerId, 5_000_000, CardToSave(), RemoteIp);
        var purchase = Assert.Single(_ctx.Purchases.Items);

        // Outra compra (ou a troca do cartao da assinatura) salvou um cartao depois.
        _ctx.Time.Advance(TimeSpan.FromMinutes(5));
        await _ctx.SavedCardRepo.Object.UpsertAsync(new UserSavedCard
        {
            UserId = OwnerId, GatewayCustomerId = "cus_1", TokenEncrypted = "enc:tok_outro", Brand = "VISA", Last4 = newLast4,
            UpdatedAt = _ctx.Time.UtcNow
        });

        await _ctx.Apply.SyncAsync(purchase,
            Payment("pay_3", AsaasPaymentStatus.AWAITING_RISK_ANALYSIS, purchase.Amount!.Value, AsaasBillingType.CREDIT_CARD),
            AsaasWebhookEvents.PAYMENT_REPROVED_BY_RISK_ANALYSIS);

        Assert.Equal(PurchasePaymentStatus.Refused, purchase.PaymentStatus);
        Assert.Equal("enc:tok_outro", store[OwnerId].TokenEncrypted);
        Assert.Contains("ja foi trocado; mantido", _ctx.Logs.All);
    }

    [Fact]
    public async Task PendingPurchase_PaidWithTheSavedCard_ShouldKeepIt_WhenRefusedLater()
    {
        WithStoredCustomer();
        var store = _ctx.UseSavedCardStore();
        store[OwnerId] = new UserSavedCard
        {
            UserId = OwnerId, GatewayCustomerId = "cus_1", TokenEncrypted = "enc:" + SavedToken, Brand = "VISA", Last4 = "4242",
            CreatedAt = Now.AddDays(-3), UpdatedAt = Now.AddDays(-3)
        };
        CreatedIs(r => Payment("pay_3", AsaasPaymentStatus.AWAITING_RISK_ANALYSIS, r.Value, AsaasBillingType.CREDIT_CARD));

        await Sut.StartAsync(AgentId, OwnerId, 5_000_000, SavedCard(), RemoteIp);
        var purchase = Assert.Single(_ctx.Purchases.Items);
        await _ctx.Apply.SyncAsync(purchase,
            Payment("pay_3", AsaasPaymentStatus.AWAITING_RISK_ANALYSIS, purchase.Amount!.Value, AsaasBillingType.CREDIT_CARD),
            AsaasWebhookEvents.PAYMENT_REPROVED_BY_RISK_ANALYSIS);

        // FR-008: a compra nao salvou o cartao (usou o salvo); ele continua.
        Assert.False(purchase.SavedCardOnPurchase);
        Assert.Equal(PurchasePaymentStatus.Refused, purchase.PaymentStatus);
        Assert.Single(store);
    }

    private Dictionary<long, UserSavedCard> StartPendingWithSaveCard(string status)
    {
        WithStoredCustomer();
        TokenizeReturns();
        var store = _ctx.UseSavedCardStore();
        CreatedIs(r =>
        {
            var p = Payment("pay_3", status, r.Value, AsaasBillingType.CREDIT_CARD);
            p.CreditCard = new AsaasCreditCardResult { CreditCardNumber = "8829", CreditCardBrand = "MASTERCARD" };
            return p;
        });
        return store;
    }

    [Fact]
    public async Task Start_WithSaveCard_ShouldCompleteWithTheOpenCard_WhenTheTokenizationFails()
    {
        WithStoredCustomer();
        _ctx.AsaasMock.Setup(a => a.TokenizeCreditCardAsync(It.IsAny<AsaasTokenizeRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AsaasException("Asaas: proibido.", HttpStatusCode.Forbidden, new[] { "invalid_action" }));
        CreatedIs(r =>
        {
            var p = Payment("pay_3", AsaasPaymentStatus.CONFIRMED, r.Value, AsaasBillingType.CREDIT_CARD);
            p.CreditCard = new AsaasCreditCardResult { CreditCardNumber = "8829", CreditCardBrand = "MASTERCARD" };
            return p;
        });

        var checkout = await Sut.StartAsync(AgentId, OwnerId, 5_000_000, CardToSave(), RemoteIp);

        Assert.Null(_sentToken);
        Assert.Equal("5162306219378829", _sentCardNumber);
        Assert.Equal("paid", checkout.Status);
        Assert.False(checkout.CardSaved);
        Assert.Equal("Não foi possível salvar o cartão. A compra foi concluída normalmente.", checkout.CardSavedMessage);
        _ctx.SavedCardRepo.Verify(r => r.UpsertAsync(It.IsAny<UserSavedCard>()), Times.Never);
    }

    [Fact]
    public async Task Start_WithoutSaveCard_ShouldLeaveCardSavedNull()
    {
        CreatedIs(r => Payment("pay_3", AsaasPaymentStatus.CONFIRMED, r.Value, AsaasBillingType.CREDIT_CARD));

        var checkout = await Sut.StartAsync(AgentId, OwnerId, 5_000_000, Card(), RemoteIp);

        Assert.Null(checkout.CardSaved);
        Assert.Null(checkout.CardSavedMessage);
        _ctx.AsaasMock.Verify(a => a.TokenizeCreditCardAsync(It.IsAny<AsaasTokenizeRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Start_WithSaveCard_AndRefusedCard_ShouldNotSaveTheCard()
    {
        WithStoredCustomer();
        TokenizeReturns();
        CreateFails(new AsaasException("Asaas: dados recusados.", HttpStatusCode.BadRequest, new[] { "invalid_creditCard" }));

        var ex = await Assert.ThrowsAsync<PaymentRefusedException>(() => Sut.StartAsync(AgentId, OwnerId, 5_000_000, CardToSave(), RemoteIp));

        Assert.Equal(PaymentRefusedException.DefaultMessage, ex.Message);
        _ctx.SavedCardRepo.Verify(r => r.UpsertAsync(It.IsAny<UserSavedCard>()), Times.Never);
    }

    [Fact]
    public async Task Start_WithSaveCard_ShouldFallBackToTheOpenCard_WhenTheCustomerIsRecreated()
    {
        WithStoredCustomer();
        TokenizeReturns();
        var sent = new List<(string Customer, string? Token, string? Number)>();
        _ctx.AsaasMock.Setup(a => a.CreatePaymentAsync(It.IsAny<AsaasPaymentRequest>(), It.IsAny<CancellationToken>()))
            .Callback<AsaasPaymentRequest, CancellationToken>((r, _) => sent.Add((r.Customer, r.CreditCardToken, r.CreditCard?.Number)))
            .Returns((AsaasPaymentRequest r, CancellationToken _) => sent.Count == 1
                ? Task.FromException<AsaasPaymentInfo>(new AsaasException("Asaas: recurso não encontrado.", HttpStatusCode.NotFound))
                : Task.FromResult(Payment("pay_1", AsaasPaymentStatus.CONFIRMED, r.Value, AsaasBillingType.CREDIT_CARD)));

        var checkout = await Sut.StartAsync(AgentId, OwnerId, 5_000_000, CardToSave(), RemoteIp);

        Assert.Equal(2, sent.Count);
        Assert.Equal(("cus_1", NewToken, (string?)null), sent[0]);
        Assert.Equal(("cus_1", (string?)null, "5162306219378829"), sent[1]); // cliente reencontrado pelo CPF
        Assert.False(checkout.CardSaved);
        _ctx.SavedCardRepo.Verify(r => r.UpsertAsync(It.IsAny<UserSavedCard>()), Times.Never);
    }

    [Fact]
    public async Task Start_WithSavedCard_ShouldChargeWithTheSavedToken_AndMarkThePurchase()
    {
        WithStoredCustomer();
        SeedSavedCard();
        CreatedIs(r => Payment("pay_3", AsaasPaymentStatus.CONFIRMED, r.Value, AsaasBillingType.CREDIT_CARD, dueDate: r.DueDate));

        var checkout = await Sut.StartAsync(AgentId, OwnerId, 5_000_000, SavedCard(), RemoteIp);

        Assert.Equal(SavedToken, _sentToken);
        Assert.Null(_sentCardNumber);
        Assert.False(_sentHolder);
        Assert.Equal("cus_1", _sent!.Customer);
        Assert.Equal(AsaasBillingType.CREDIT_CARD, _sent.BillingType);
        Assert.Equal(RemoteIp, _sent.RemoteIp);

        var purchase = Assert.Single(_ctx.Purchases.Items);
        Assert.True(purchase.PaidWithSavedCard);
        Assert.Equal(PurchasePaymentStatus.Paid, purchase.PaymentStatus);
        Assert.Equal("4242", purchase.CardLast4);
        Assert.Equal("VISA", purchase.CardBrand);
        Assert.Equal("paid", checkout.Status);
        Assert.Null(checkout.CardSaved);
        Assert.Null(checkout.CardSavedMessage);
        _ctx.AsaasMock.Verify(a => a.TokenizeCreditCardAsync(It.IsAny<AsaasTokenizeRequest>(), It.IsAny<CancellationToken>()), Times.Never);
        _ctx.SavedCardRepo.Verify(r => r.UpsertAsync(It.IsAny<UserSavedCard>()), Times.Never);
        _ctx.SavedCardRepo.Verify(r => r.DeleteByUserAsync(It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task Start_WithSavedCard_Refused_ShouldKeepTheCard_AndAnswerTheSavedCardMessage()
    {
        WithStoredCustomer();
        SeedSavedCard();
        CreateFails(new AsaasException("Asaas: dados recusados.", HttpStatusCode.BadRequest, new[] { "invalid_creditCard" }));

        var ex = await Assert.ThrowsAsync<PaymentRefusedException>(() => Sut.StartAsync(AgentId, OwnerId, 5_000_000, SavedCard(), RemoteIp));

        Assert.Equal("O cartão salvo foi recusado. Use outro cartão.", ex.Message);
        Assert.Equal(SavedCardService.SavedCardRefusedMessage, ex.Checkout!.Message);
        Assert.Equal("refused", ex.Checkout.Status);
        var purchase = Assert.Single(_ctx.Purchases.Items);
        Assert.Equal(PurchasePaymentStatus.Refused, purchase.PaymentStatus);
        Assert.True(purchase.PaidWithSavedCard);
        _ctx.SavedCardRepo.Verify(r => r.DeleteByUserAsync(It.IsAny<long>()), Times.Never);
        _ctx.SavedCardRepo.Verify(r => r.UpsertAsync(It.IsAny<UserSavedCard>()), Times.Never);
    }

    [Fact]
    public async Task Start_WithSavedCard_ShouldThrowUnavailable_WithoutCreatingThePurchase_WhenThereIsNone()
    {
        WithStoredCustomer();

        var ex = await Assert.ThrowsAsync<SavedCardUnavailableException>(() => Sut.StartAsync(AgentId, OwnerId, 5_000_000, SavedCard(), RemoteIp));

        Assert.Equal(SavedCardUnavailableException.DefaultMessage, ex.Message);
        Assert.Empty(_ctx.Purchases.Items);
        _ctx.AsaasMock.Verify(a => a.CreatePaymentAsync(It.IsAny<AsaasPaymentRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Start_WithSavedCard_ShouldDeleteTheCard_AndThrowUnavailable_WhenTheDocumentChanged()
    {
        WithStoredCustomer();
        SeedSavedCard();
        _ctx.AsaasMock.Setup(a => a.FindCustomerByCpfCnpjAsync(ValidCnpj, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AsaasCustomerInfo { Id = "cus_cnpj" });

        await Assert.ThrowsAsync<SavedCardUnavailableException>(() =>
            Sut.StartAsync(AgentId, OwnerId, 5_000_000, SavedCard(ValidCnpj), RemoteIp));

        Assert.Equal("cus_cnpj", _ctx.Owner.GatewayCustomerId);
        _ctx.SavedCardRepo.Verify(r => r.DeleteByUserAsync(OwnerId), Times.AtLeastOnce);
        Assert.Empty(_ctx.Purchases.Items);
        _ctx.AsaasMock.Verify(a => a.CreatePaymentAsync(It.IsAny<AsaasPaymentRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Start_WithSavedCard_ShouldThrowUnavailable_AndCancel_WhenTheAsaasCustomerNoLongerExists()
    {
        WithStoredCustomer();
        SeedSavedCard();
        CreateFails(new AsaasException("Asaas: recurso não encontrado.", HttpStatusCode.NotFound));

        await Assert.ThrowsAsync<SavedCardUnavailableException>(() => Sut.StartAsync(AgentId, OwnerId, 5_000_000, SavedCard(), RemoteIp));

        Assert.Null(_ctx.Owner.GatewayCustomerId);
        Assert.Equal(PurchasePaymentStatus.Canceled, _ctx.Purchases.Items.Single().PaymentStatus);
        _ctx.SavedCardRepo.Verify(r => r.DeleteByUserAsync(OwnerId), Times.Once);
        _ctx.AsaasMock.Verify(a => a.CreatePaymentAsync(It.IsAny<AsaasPaymentRequest>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData("pix", false, true)]
    [InlineData("boleto", true, false)]
    public async Task Start_ShouldRefuseSavedCardOptions_OutsideTheCreditCard(string method, bool saveCard, bool useSavedCard)
    {
        var ex = await Assert.ThrowsAsync<ArgumentException>(() => Sut.StartAsync(AgentId, OwnerId, 5_000_000,
            new PaymentInfo { Method = method, CpfCnpj = ValidCpf, SaveCard = saveCard, UseSavedCard = useSavedCard }, null));

        Assert.Equal(SavedCardService.CreditCardOnlyMessage, ex.Message);
        Assert.Empty(_ctx.Purchases.Items);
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
    // Feature 035: o pacote de 1 milhao (abaixo do minimo) saiu do catalogo e e recusado como fora da lista.
    [InlineData(1_000_000, TokenPackService.InvalidPackMessage)]
    [InlineData(3_000_000, TokenPackService.InvalidPackMessage)]
    [InlineData(0, TokenPackService.InvalidPackMessage)]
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
        _ctx.Owner.GatewayCustomerId = "cus_gone";
        var calls = 0;
        _ctx.AsaasMock.Setup(a => a.CreatePaymentAsync(It.IsAny<AsaasPaymentRequest>(), It.IsAny<CancellationToken>()))
            .Callback<AsaasPaymentRequest, CancellationToken>((r, _) => _sent = r)
            .Returns((AsaasPaymentRequest r, CancellationToken _) => ++calls == 1
                ? Task.FromException<AsaasPaymentInfo>(new AsaasException("Asaas: recurso não encontrado.", HttpStatusCode.NotFound))
                : Task.FromResult(Payment("pay_1", AsaasPaymentStatus.PENDING, r.Value)));

        var checkout = await Sut.StartAsync(AgentId, OwnerId, 5_000_000, Pix(cpf: null), null);

        Assert.Equal(2, calls);
        Assert.Equal("cus_1", _sent!.Customer);
        Assert.Equal("cus_1", _ctx.Owner.GatewayCustomerId);
        Assert.Equal("pending", checkout.Status);
    }

    // ---------- Catalogo ----------

    [Fact]
    public void DecorateCatalog_ShouldAddPricesAndAvailability()
    {
        var catalog = _ctx.PlanService.GetCatalog();

        var decorated = Sut.DecorateCatalog(catalog);

        Assert.Equal(3, decorated.TokenPackPrices.Count);
        // Feature 035: o menor pacote (2 milhoes, R$ 9,90) ja passa do minimo.
        Assert.True(decorated.TokenPackPrices[0].Available);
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

    // ---------- Feature 035 (T027): pacotes de 2, 5 e 10 milhoes ----------

    [Fact]
    public async Task Start_ShouldRefuseTheOneMillionPack_WithTheUnavailablePackMessage()
    {
        var ex = await Assert.ThrowsAsync<ArgumentException>(() => Sut.StartAsync(AgentId, OwnerId, 1_000_000, Pix(), null));

        Assert.Equal("Pacote indisponível. Escolha 2, 5 ou 10 milhões de tokens.", ex.Message);
        Assert.Empty(_ctx.Purchases.Items);
        _ctx.AsaasMock.Verify(a => a.CreatePaymentAsync(It.IsAny<AsaasPaymentRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void DecorateCatalog_ShouldOffer2_5And10Millions_AllAtLeastTheMinimum()
    {
        var decorated = Sut.DecorateCatalog(_ctx.PlanService.GetCatalog());

        Assert.Equal(new long[] { 2_000_000, 5_000_000, 10_000_000 }, decorated.TokenPackPrices.Select(p => p.Tokens));
        Assert.All(decorated.TokenPackPrices, p =>
        {
            Assert.True(p.Available);
            Assert.True(p.PriceBrl >= 5.00m);
        });
    }
}
