using System.Net;
using Microsoft.Extensions.Configuration;
using Moq;
using AvaBot.Application.Services.Payments;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Asaas;
using AvaBot.Infra.AppServices;
using AvaBot.Infra.Interfaces.AppServices;
using static AvaBot.Tests.Application.Services.Payments.PaymentTestContext;

namespace AvaBot.Tests.Application.Services.Payments;

/// <summary>
/// Feature 034 (T023, research R1-R3/R6): cartao salvo da conta. PrepareAsync nos tres modos (cartao aberto, saveCard
/// e useSavedCard), tokenizacao que falha e degrada, cliente do Asaas divergente, CommitAsync com a cobranca aceita
/// (aprovada ou pendente), substituicao, remocao e o token sempre cifrado no repositorio. Research R10: troca do cartao
/// com o cliente da assinatura e o cartao apagado quando a compra que o salvou fecha sem pagamento.
/// </summary>
public class SavedCardServiceTest
{
    private const string Token = "tok_7f3c2a91-b0de-4e55-9a1c-3d2f6e8b1a00";
    private const string SavedToken = "tok_saved_5e1b9c44-2f7d-4a3b-8c6e-0d9a7b3c2e11";

    private readonly PaymentTestContext _ctx = new();
    private SavedCardService Sut => _ctx.SavedCards;

    private AsaasTokenizeRequest? _tokenizeSent;
    private string? _tokenizeCardNumber;
    private string? _tokenizeHolderCpf;

    public SavedCardServiceTest()
    {
        _ctx.Owner.CpfCnpj = ValidCpf;
        _ctx.Owner.GatewayCustomerId = "cus_1";
    }

    private void TokenizeReturns(string? token = Token, string? brand = "mastercard", string? number = "8829") =>
        _ctx.AsaasMock.Setup(a => a.TokenizeCreditCardAsync(It.IsAny<AsaasTokenizeRequest>(), It.IsAny<CancellationToken>()))
            .Callback<AsaasTokenizeRequest, CancellationToken>((r, _) =>
            {
                _tokenizeSent = r;
                _tokenizeCardNumber = r.CreditCard?.Number;
                _tokenizeHolderCpf = r.CreditCardHolderInfo?.CpfCnpj;
            })
            .ReturnsAsync(new AsaasTokenizeResult { CreditCardToken = token, CreditCardBrand = brand, CreditCardNumber = number });

    private void TokenizeFails(AsaasException ex) =>
        _ctx.AsaasMock.Setup(a => a.TokenizeCreditCardAsync(It.IsAny<AsaasTokenizeRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(ex);

    private UserSavedCard SeedSavedCard(string customerId = "cus_1", string encrypted = "enc:" + SavedToken)
    {
        var card = new UserSavedCard
        {
            SavedCardId = 3,
            UserId = OwnerId,
            GatewayCustomerId = customerId,
            TokenEncrypted = encrypted,
            Brand = "VISA",
            Last4 = "4242",
            CreatedAt = Now.AddDays(-5)
        };
        _ctx.SavedCardRepo.Setup(r => r.GetByUserAsync(OwnerId)).ReturnsAsync(card);
        return card;
    }

    /// <summary>O que a cobranca levaria ao Asaas (o token e interno ao CardCharge).</summary>
    private static AsaasPaymentRequest Applied(CardCharge charge)
    {
        var request = new AsaasPaymentRequest();
        charge.ApplyTo(request);
        return request;
    }

    private Task<CardCharge> Prepare(bool saveCard = false, bool useSavedCard = false, string? ip = RemoteIp) =>
        useSavedCard
            ? Sut.PrepareAsync(_ctx.Owner, null, null, saveCard, true, ip)
            : Sut.PrepareAsync(_ctx.Owner, TestCard(), TestHolder(), saveCard, false, ip);

    private void VerifyNoTokenize() =>
        _ctx.AsaasMock.Verify(a => a.TokenizeCreditCardAsync(It.IsAny<AsaasTokenizeRequest>(), It.IsAny<CancellationToken>()), Times.Never);

    private void VerifyNoUpsert() =>
        _ctx.SavedCardRepo.Verify(r => r.UpsertAsync(It.IsAny<UserSavedCard>()), Times.Never);

    // ---------- PrepareAsync: cartao aberto (sem saveCard nem useSavedCard) ----------

    [Fact]
    public async Task Prepare_ShouldUseTheOpenCard_WithoutSaveCardOrSavedCard()
    {
        var charge = await Prepare();

        var request = Applied(charge);
        Assert.False(charge.UsesToken);
        Assert.False(charge.UsesSavedCard);
        Assert.False(charge.SaveRequested);
        Assert.Null(charge.CardSaved);
        Assert.Null(charge.CardSavedMessage);
        Assert.Equal("8829", charge.KnownLast4);
        Assert.Null(request.CreditCardToken);
        Assert.Equal("5162306219378829", request.CreditCard!.Number);
        Assert.Equal(ValidCpf, request.CreditCardHolderInfo!.CpfCnpj);
        VerifyNoTokenize();
        _ctx.SavedCardRepo.Verify(r => r.GetByUserAsync(It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task Prepare_ShouldRequireTheCardAndHolder_WithoutTheSavedCard()
    {
        var noCard = await Assert.ThrowsAsync<ArgumentException>(() => Sut.PrepareAsync(_ctx.Owner, null, TestHolder(), true, false, RemoteIp));
        var noHolder = await Assert.ThrowsAsync<ArgumentException>(() => Sut.PrepareAsync(_ctx.Owner, TestCard(), null, false, false, RemoteIp));

        Assert.Equal(TokenCheckoutService.CardRequiredMessage, noCard.Message);
        Assert.Equal(TokenCheckoutService.CardRequiredMessage, noHolder.Message);
        VerifyNoTokenize();
    }

    // ---------- PrepareAsync: saveCard ----------

    [Fact]
    public async Task Prepare_WithSaveCard_ShouldTokenize_AndChargeWithTheToken()
    {
        TokenizeReturns();

        var charge = await Prepare(saveCard: true);

        Assert.Equal("cus_1", _tokenizeSent!.Customer);
        Assert.Equal(RemoteIp, _tokenizeSent.RemoteIp);
        Assert.Equal("5162306219378829", _tokenizeCardNumber);
        Assert.Equal(ValidCpf, _tokenizeHolderCpf);
        // O cartao aberto sai do request da tokenizacao depois do envio.
        Assert.Null(_tokenizeSent.CreditCard);
        Assert.Null(_tokenizeSent.CreditCardHolderInfo);

        var request = Applied(charge);
        Assert.True(charge.UsesToken);
        Assert.True(charge.SaveRequested);
        Assert.False(charge.UsesSavedCard);
        Assert.Null(charge.CardSaved); // so o CommitAsync decide
        Assert.Equal("MASTERCARD", charge.Brand);
        Assert.Equal("8829", charge.Last4);
        Assert.Equal("cus_1", charge.CustomerId);
        Assert.Equal(Token, request.CreditCardToken);
        Assert.Null(request.CreditCard);
        Assert.Null(request.CreditCardHolderInfo);
    }

    [Fact]
    public async Task Prepare_WithSaveCard_ShouldUseTheTypedLast4_WhenTheTokenizationDoesNotReturnIt()
    {
        TokenizeReturns(number: null);

        var charge = await Prepare(saveCard: true);

        Assert.Equal("8829", charge.Last4);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "invalid_action")]
    [InlineData(HttpStatusCode.BadRequest, "invalid_creditCard")]
    [InlineData(HttpStatusCode.InternalServerError, null)]
    public async Task Prepare_WithSaveCard_ShouldDegradeToTheOpenCard_WhenTheTokenizationFails(HttpStatusCode status, string? code)
    {
        TokenizeFails(new AsaasException("Asaas: falha.", status, code == null ? null : new[] { code }));

        var charge = await Prepare(saveCard: true);

        var request = Applied(charge);
        Assert.False(charge.UsesToken);
        Assert.False(charge.CardSaved);
        Assert.Equal(SavedCardService.CardNotSavedMessage, charge.CardSavedMessage);
        Assert.Null(request.CreditCardToken);
        Assert.Equal("5162306219378829", request.CreditCard!.Number);
        Assert.NotNull(request.CreditCardHolderInfo);
        Assert.Contains(_ctx.Logs.Entries, e => e.Text.Contains("Tokenizacao do cartao do usuario 7 falhou"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Prepare_WithSaveCard_ShouldDegrade_WhenTheTokenizationReturnsNoToken(string? token)
    {
        TokenizeReturns(token: token);

        var charge = await Prepare(saveCard: true);

        Assert.False(charge.UsesToken);
        Assert.False(charge.CardSaved);
        Assert.NotNull(Applied(charge).CreditCard);
    }

    [Theory]
    [InlineData(null, RemoteIp)]
    [InlineData("", RemoteIp)]
    [InlineData("cus_1", null)]
    public async Task Prepare_WithSaveCard_ShouldNotTokenize_WithoutCustomerOrIp(string? customerId, string? ip)
    {
        _ctx.Owner.GatewayCustomerId = customerId;
        TokenizeReturns();

        var charge = await Prepare(saveCard: true, ip: ip);

        Assert.False(charge.CardSaved);
        Assert.False(charge.UsesToken);
        VerifyNoTokenize();
    }

    // ---------- PrepareAsync: useSavedCard ----------

    [Fact]
    public async Task Prepare_WithSavedCard_ShouldChargeWithTheDecryptedToken()
    {
        SeedSavedCard();

        var charge = await Prepare(useSavedCard: true);

        var request = Applied(charge);
        Assert.True(charge.UsesSavedCard);
        Assert.True(charge.UsesToken);
        Assert.False(charge.SaveRequested);
        Assert.Null(charge.CardSaved);
        Assert.Null(charge.CardSavedMessage);
        Assert.Equal("VISA", charge.Brand);
        Assert.Equal("4242", charge.Last4);
        Assert.Equal("4242", charge.KnownLast4);
        Assert.Equal(SavedToken, request.CreditCardToken);
        Assert.Null(request.CreditCard);
        Assert.Null(request.CreditCardHolderInfo);
        _ctx.Protector.Verify(p => p.Unprotect("enc:" + SavedToken), Times.Once);
        _ctx.SavedCardRepo.Verify(r => r.DeleteByUserAsync(It.IsAny<long>()), Times.Never);
        VerifyNoTokenize();
    }

    [Fact]
    public async Task Prepare_WithSavedCard_ShouldThrowUnavailable_WhenThereIsNone()
    {
        var ex = await Assert.ThrowsAsync<SavedCardUnavailableException>(() => Prepare(useSavedCard: true));

        Assert.Equal("Não há cartão salvo. Use outro cartão.", ex.Message);
        Assert.Equal("saved_card_unavailable", SavedCardUnavailableException.ErrorCode);
        _ctx.SavedCardRepo.Verify(r => r.DeleteByUserAsync(It.IsAny<long>()), Times.Never);
    }

    [Theory]
    [InlineData("cus_other")]
    [InlineData(null)]
    [InlineData("")]
    public async Task Prepare_WithSavedCard_ShouldDeleteTheCard_AndThrowUnavailable_WhenTheAsaasCustomerDiffers(string? currentCustomer)
    {
        SeedSavedCard(customerId: "cus_1");
        _ctx.Owner.GatewayCustomerId = currentCustomer;

        await Assert.ThrowsAsync<SavedCardUnavailableException>(() => Prepare(useSavedCard: true));

        _ctx.SavedCardRepo.Verify(r => r.DeleteByUserAsync(OwnerId), Times.Once);
        _ctx.Protector.Verify(p => p.Unprotect(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Prepare_WithSavedCard_ShouldDeleteTheCard_AndThrowUnavailable_WhenTheTokenCannotBeDecrypted()
    {
        SeedSavedCard(encrypted: "corrompido");
        _ctx.Protector.Setup(p => p.Unprotect("corrompido")).Throws(new System.Security.Cryptography.CryptographicException("tag"));

        await Assert.ThrowsAsync<SavedCardUnavailableException>(() => Prepare(useSavedCard: true));

        _ctx.SavedCardRepo.Verify(r => r.DeleteByUserAsync(OwnerId), Times.Once);
    }

    // ---------- CommitAsync ----------

    [Fact]
    public async Task Commit_ShouldSaveTheEncryptedToken_WhenApproved()
    {
        TokenizeReturns();
        UserSavedCard? saved = null;
        _ctx.SavedCardRepo.Setup(r => r.UpsertAsync(It.IsAny<UserSavedCard>()))
            .Callback<UserSavedCard>(c => saved = c).ReturnsAsync((UserSavedCard c) => c);
        var charge = await Prepare(saveCard: true);

        await Sut.CommitAsync(OwnerId, charge, accepted: true, savedAt: Now);

        Assert.NotNull(saved);
        Assert.Equal(OwnerId, saved!.UserId);
        Assert.Equal("cus_1", saved.GatewayCustomerId);
        Assert.Equal("MASTERCARD", saved.Brand);
        Assert.Equal("8829", saved.Last4);
        Assert.Equal("enc:" + Token, saved.TokenEncrypted);
        Assert.NotEqual(Token, saved.TokenEncrypted);
        _ctx.Protector.Verify(p => p.Protect(Token), Times.Once);
        Assert.True(charge.CardSaved);
        Assert.Equal("Cartão salvo para as próximas compras.", charge.CardSavedMessage);
        // Depois do commit o token sai da memoria.
        Assert.False(charge.UsesToken);
        Assert.Null(Applied(charge).CreditCardToken);
    }

    [Fact]
    public async Task Commit_ShouldNotSave_WhenImmediatelyRefused()
    {
        TokenizeReturns();
        var charge = await Prepare(saveCard: true);

        await Sut.CommitAsync(OwnerId, charge, accepted: false, savedAt: Now);

        VerifyNoUpsert();
        Assert.False(charge.CardSaved);
        Assert.Equal(SavedCardService.CardNotSavedMessage, charge.CardSavedMessage);
        Assert.False(charge.UsesToken);
    }

    [Fact]
    public async Task Commit_ShouldNotSave_WithoutSaveCard()
    {
        var charge = await Prepare();

        await Sut.CommitAsync(OwnerId, charge, accepted: true, savedAt: Now);

        VerifyNoUpsert();
        Assert.Null(charge.CardSaved);
        Assert.Null(charge.CardSavedMessage);
    }

    [Fact]
    public async Task Commit_ShouldNotSaveAgain_WhenPayingWithTheSavedCard()
    {
        SeedSavedCard();
        var charge = await Prepare(useSavedCard: true);

        await Sut.CommitAsync(OwnerId, charge, accepted: true, savedAt: Now);

        VerifyNoUpsert();
        Assert.Null(charge.CardSaved);
        Assert.False(charge.UsesToken);
    }

    [Fact]
    public async Task Commit_ShouldNotSave_WhenTheTokenizationAlreadyFailed()
    {
        TokenizeFails(new AsaasException("Asaas: falha.", HttpStatusCode.Forbidden, new[] { "invalid_action" }));
        var charge = await Prepare(saveCard: true);

        await Sut.CommitAsync(OwnerId, charge, accepted: true, savedAt: Now);

        VerifyNoUpsert();
        Assert.False(charge.CardSaved);
    }

    [Fact]
    public async Task Commit_ShouldNotSave_AfterFallingBackToTheOpenCard()
    {
        TokenizeReturns();
        var charge = await Prepare(saveCard: true);

        Assert.True(charge.FallBackToOpenCard());
        await Sut.CommitAsync(OwnerId, charge, accepted: true, savedAt: Now);

        VerifyNoUpsert();
        Assert.False(charge.CardSaved);
    }

    [Fact]
    public async Task Commit_ShouldTurnAStorageFailureIntoCardSavedFalse_WithoutThrowing()
    {
        TokenizeReturns();
        _ctx.SavedCardRepo.Setup(r => r.UpsertAsync(It.IsAny<UserSavedCard>())).ThrowsAsync(new InvalidOperationException("banco " + Token));
        var charge = await Prepare(saveCard: true);

        await Sut.CommitAsync(OwnerId, charge, accepted: true, savedAt: Now);

        Assert.False(charge.CardSaved);
        Assert.Equal(SavedCardService.CardNotSavedMessage, charge.CardSavedMessage);
        Assert.DoesNotContain(Token, _ctx.Logs.All);
    }

    [Fact]
    public async Task Commit_ShouldReplaceTheSavedCard_ByUpsert()
    {
        // Repositorio em memoria com a semantica do indice unico em user_id.
        var store = new Dictionary<long, UserSavedCard>();
        _ctx.SavedCardRepo.Setup(r => r.GetByUserAsync(It.IsAny<long>()))
            .ReturnsAsync((long id) => store.TryGetValue(id, out var c) ? c : null);
        _ctx.SavedCardRepo.Setup(r => r.UpsertAsync(It.IsAny<UserSavedCard>()))
            .ReturnsAsync((UserSavedCard c) => store[c.UserId] = c);

        TokenizeReturns(token: "tok_primeiro", brand: "visa", number: "4242");
        var first = await Prepare(saveCard: true);
        await Sut.CommitAsync(OwnerId, first, accepted: true, savedAt: Now);

        TokenizeReturns(token: "tok_segundo", brand: "mastercard", number: "8829");
        var second = await Prepare(saveCard: true);
        await Sut.CommitAsync(OwnerId, second, accepted: true, savedAt: Now);

        var saved = Assert.Single(store.Values);
        Assert.Equal("enc:tok_segundo", saved.TokenEncrypted);
        Assert.Equal("MASTERCARD", saved.Brand);
        Assert.Equal("8829", saved.Last4);
        _ctx.SavedCardRepo.Verify(r => r.UpsertAsync(It.IsAny<UserSavedCard>()), Times.Exactly(2));
        _ctx.SavedCardRepo.Verify(r => r.DeleteByUserAsync(It.IsAny<long>()), Times.Never);

        var info = await Sut.GetInfoAsync(OwnerId);
        Assert.Equal("MASTERCARD", info!.Brand);
        Assert.Equal("8829", info.Last4);
    }

    [Fact]
    public async Task Commit_ShouldStoreACiphertext_ThatIsNotThePlainToken_WithTheRealProtector()
    {
        var key = Convert.ToBase64String(Enumerable.Range(1, 32).Select(i => (byte)i).ToArray());
        var protector = new AesGcmSecretProtector(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["PowerBI:SecretEncryptionKey"] = key })
            .Build());
        var sut = new SavedCardService(_ctx.SavedCardRepo.Object, _ctx.Asaas, protector, _ctx.Logger<SavedCardService>());
        UserSavedCard? saved = null;
        _ctx.SavedCardRepo.Setup(r => r.UpsertAsync(It.IsAny<UserSavedCard>()))
            .Callback<UserSavedCard>(c => saved = c).ReturnsAsync((UserSavedCard c) => c);
        TokenizeReturns();

        var charge = await sut.PrepareAsync(_ctx.Owner, TestCard(), TestHolder(), true, false, RemoteIp);
        await sut.CommitAsync(OwnerId, charge, accepted: true, savedAt: Now);

        Assert.NotNull(saved);
        Assert.False(string.IsNullOrWhiteSpace(saved!.TokenEncrypted));
        Assert.NotEqual(Token, saved.TokenEncrypted);
        Assert.DoesNotContain(Token, saved.TokenEncrypted);
        Assert.DoesNotContain("tok_", saved.TokenEncrypted);
        Assert.Equal(Token, protector.Unprotect(saved.TokenEncrypted));

        // E o cartao salvo volta a ser usado com o token decifrado.
        _ctx.SavedCardRepo.Setup(r => r.GetByUserAsync(OwnerId)).ReturnsAsync(saved);
        var again = await sut.PrepareAsync(_ctx.Owner, null, null, false, true, RemoteIp);
        Assert.Equal(Token, Applied(again).CreditCardToken);
    }

    [Fact]
    public async Task Commit_ShouldSave_WhenThePaymentIsPending_AndStampTheSaveMoment()
    {
        TokenizeReturns();
        UserSavedCard? saved = null;
        _ctx.SavedCardRepo.Setup(r => r.UpsertAsync(It.IsAny<UserSavedCard>()))
            .Callback<UserSavedCard>(c => saved = c).ReturnsAsync((UserSavedCard c) => c);
        var charge = await Prepare(saveCard: true);
        var purchaseCreatedAt = Now.AddSeconds(-2);

        await Sut.CommitAsync(OwnerId, charge, accepted: true, savedAt: purchaseCreatedAt);

        Assert.True(charge.CardSaved);
        Assert.Equal(purchaseCreatedAt, saved!.UpdatedAt);
        Assert.Equal(purchaseCreatedAt, saved.CreatedAt);
    }

    // ---------- Troca do cartao da assinatura (research R10) ----------

    [Fact]
    public async Task PrepareForSubscription_WithSavedCard_ShouldRefuseAnotherCustomer_WithoutDeleting()
    {
        SeedSavedCard(customerId: "cus_1");

        var ex = await Assert.ThrowsAsync<SavedCardUnavailableException>(() =>
            Sut.PrepareForSubscriptionAsync(_ctx.Owner, "cus_old", null, null, false, true, RemoteIp));

        Assert.Equal(SavedCardService.SavedCardOtherCustomerMessage, ex.Message);
        _ctx.SavedCardRepo.Verify(r => r.DeleteByUserAsync(It.IsAny<long>()), Times.Never);
        _ctx.Protector.Verify(p => p.Unprotect(It.IsAny<string>()), Times.Never);
    }

    [Theory]
    [InlineData("cus_1", true)]
    [InlineData("cus_old", false)]
    public async Task PrepareForSubscription_WithSaveCard_ShouldStoreOnlyForTheCurrentCustomer(string subscriptionCustomer, bool stored)
    {
        TokenizeReturns();

        var charge = await Sut.PrepareForSubscriptionAsync(_ctx.Owner, subscriptionCustomer, TestCard(), TestHolder(), true, false, RemoteIp);
        await Sut.CommitAsync(OwnerId, charge, accepted: true, savedAt: Now);

        Assert.Equal(subscriptionCustomer, _tokenizeSent!.Customer);
        Assert.Equal(stored, charge.CardSaved);
        _ctx.SavedCardRepo.Verify(r => r.UpsertAsync(It.IsAny<UserSavedCard>()), stored ? Times.Once() : Times.Never());
    }

    // ---------- Compra que salvou o cartao e fechou sem pagamento (research R10) ----------

    private static AgentPurchase PurchaseThatSaved(bool saved = true, string? last4 = "8829", string? brand = "MASTERCARD") => new()
    {
        AgentPurchaseId = 41, AgentId = AgentId, UserId = OwnerId, CreatedAt = Now, SavedCardOnPurchase = saved,
        PaymentStatus = PurchasePaymentStatus.Refused, CardLast4 = last4, CardBrand = brand
    };

    private void SeedCardSavedAt(DateTime updatedAt, string last4 = "8829", string brand = "MASTERCARD") =>
        _ctx.SavedCardRepo.Setup(r => r.GetByUserAsync(OwnerId)).ReturnsAsync(new UserSavedCard
        {
            UserId = OwnerId, GatewayCustomerId = "cus_1", TokenEncrypted = "enc:" + Token, Brand = brand, Last4 = last4,
            CreatedAt = updatedAt, UpdatedAt = updatedAt
        });

    [Fact]
    public async Task ForgetSavedByPurchase_ShouldDelete_WhenTheCardIsStillTheOneThePurchaseSaved()
    {
        SeedCardSavedAt(Now);
        _ctx.SavedCardRepo.Setup(r => r.DeleteByUserIfNotUpdatedAfterAsync(OwnerId, Now)).ReturnsAsync(true);

        Assert.True(await Sut.ForgetSavedByPurchaseAsync(PurchaseThatSaved()));

        _ctx.SavedCardRepo.Verify(r => r.DeleteByUserIfNotUpdatedAfterAsync(OwnerId, Now), Times.Once);
        _ctx.SavedCardRepo.Verify(r => r.DeleteByUserAsync(It.IsAny<long>()), Times.Never);
    }

    [Theory]
    [InlineData(1, "8829", "MASTERCARD")]  // substituido depois da compra
    [InlineData(0, "4242", "MASTERCARD")]  // outro final
    [InlineData(0, "8829", "VISA")]        // outra bandeira
    public async Task ForgetSavedByPurchase_ShouldKeep_WhenTheCardWasReplaced(int secondsLater, string last4, string brand)
    {
        SeedCardSavedAt(Now.AddSeconds(secondsLater), last4, brand);

        Assert.False(await Sut.ForgetSavedByPurchaseAsync(PurchaseThatSaved()));

        _ctx.SavedCardRepo.Verify(r => r.DeleteByUserIfNotUpdatedAfterAsync(It.IsAny<long>(), It.IsAny<DateTime>()), Times.Never);
    }

    [Fact]
    public async Task ForgetSavedByPurchase_ShouldDoNothing_WhenThePurchaseDidNotSaveTheCard()
    {
        SeedCardSavedAt(Now);

        Assert.False(await Sut.ForgetSavedByPurchaseAsync(PurchaseThatSaved(saved: false)));

        _ctx.SavedCardRepo.Verify(r => r.GetByUserAsync(It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task ForgetSavedByPurchase_ShouldCompareOnlyTheDate_WhenThePurchaseHasNoCardData()
    {
        SeedCardSavedAt(Now.AddDays(-1), "4242", "VISA");
        _ctx.SavedCardRepo.Setup(r => r.DeleteByUserIfNotUpdatedAfterAsync(OwnerId, Now)).ReturnsAsync(true);

        Assert.True(await Sut.ForgetSavedByPurchaseAsync(PurchaseThatSaved(last4: null, brand: null)));
    }

    [Fact]
    public async Task ForgetSavedByPurchase_ShouldNeverThrow()
    {
        _ctx.SavedCardRepo.Setup(r => r.GetByUserAsync(OwnerId)).ThrowsAsync(new InvalidOperationException("banco"));

        Assert.False(await Sut.ForgetSavedByPurchaseAsync(PurchaseThatSaved()));
        Assert.Contains("nao removido depois da compra 41", _ctx.Logs.All);
    }

    // ---------- Consulta e remocao ----------

    [Fact]
    public async Task GetInfo_ShouldReturnBrandLast4AndDate_WithoutTheToken()
    {
        SeedSavedCard();

        var info = await Sut.GetInfoAsync(OwnerId);

        Assert.Equal("VISA", info!.Brand);
        Assert.Equal("4242", info.Last4);
        Assert.Equal(Now.AddDays(-5), info.CreatedAt);
        var json = System.Text.Json.JsonSerializer.Serialize(info);
        Assert.DoesNotContain(SavedToken, json);
        Assert.DoesNotContain("enc:", json);
    }

    [Fact]
    public async Task GetInfo_ShouldReturnNull_WithoutASavedCard()
    {
        Assert.Null(await Sut.GetInfoAsync(OwnerId));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Delete_ShouldRemoveTheCard_AndBeIdempotent(bool existed)
    {
        _ctx.SavedCardRepo.Setup(r => r.DeleteByUserAsync(OwnerId)).ReturnsAsync(existed);

        await Sut.DeleteAsync(OwnerId);

        _ctx.SavedCardRepo.Verify(r => r.DeleteByUserAsync(OwnerId), Times.Once);
        Assert.Equal(existed, _ctx.Logs.All.Contains("Cartao salvo do usuario 7 removido"));
    }

    [Fact]
    public async Task Delete_ShouldMakeTheSavedCardUnavailable_ForTheNextPurchase()
    {
        var store = new Dictionary<long, UserSavedCard> { [OwnerId] = SeedSavedCard() };
        _ctx.SavedCardRepo.Setup(r => r.GetByUserAsync(It.IsAny<long>()))
            .ReturnsAsync((long id) => store.TryGetValue(id, out var c) ? c : null);
        _ctx.SavedCardRepo.Setup(r => r.DeleteByUserAsync(It.IsAny<long>())).ReturnsAsync((long id) => store.Remove(id));

        await Sut.DeleteAsync(OwnerId);

        Assert.Empty(store);
        await Assert.ThrowsAsync<SavedCardUnavailableException>(() => Prepare(useSavedCard: true));
    }

    // ---------- Regras do corpo e sigilo ----------

    [Theory]
    [InlineData(PaymentMethod.CreditCard, true, true, false, false, null)]
    [InlineData(PaymentMethod.CreditCard, true, true, true, false, null)]
    [InlineData(PaymentMethod.CreditCard, false, false, false, true, null)]
    [InlineData(PaymentMethod.Pix, false, false, false, false, null)]
    [InlineData(PaymentMethod.Pix, false, false, true, false, SavedCardService.CreditCardOnlyMessage)]
    [InlineData(PaymentMethod.Boleto, false, false, false, true, SavedCardService.CreditCardOnlyMessage)]
    [InlineData(PaymentMethod.CreditCard, true, true, false, true, SavedCardService.SavedCardWithCardDataMessage)]
    [InlineData(PaymentMethod.CreditCard, false, true, false, true, SavedCardService.SavedCardWithCardDataMessage)]
    [InlineData(PaymentMethod.CreditCard, false, false, true, true, SavedCardService.SavedCardWithCardDataMessage)]
    [InlineData(PaymentMethod.CreditCard, false, false, true, false, TokenCheckoutService.CardRequiredMessage)]
    [InlineData(PaymentMethod.CreditCard, true, false, false, false, TokenCheckoutService.CardRequiredMessage)]
    public void EnsureValidCardInput_ShouldAcceptOrRefuseTheCombination(PaymentMethod method, bool hasCard, bool hasHolder,
        bool saveCard, bool useSavedCard, string? expected)
    {
        var act = () => SavedCardService.EnsureValidCardInput(method, hasCard ? TestCard() : null, hasHolder ? TestHolder() : null,
            saveCard, useSavedCard);

        if (expected == null)
            act();
        else
            Assert.Equal(expected, Assert.Throws<ArgumentException>(act).Message);
    }

    [Fact]
    public async Task Charge_ToString_AndLogs_ShouldNeverShowTheToken()
    {
        TokenizeReturns();
        var charge = await Prepare(saveCard: true);
        var text = charge.ToString();

        await Sut.CommitAsync(OwnerId, charge, accepted: true, savedAt: Now);

        Assert.DoesNotContain(Token, text);
        Assert.Contains("token=***", text);
        Assert.DoesNotContain(Token, _ctx.Logs.All);
        Assert.DoesNotContain("5162306219378829", _ctx.Logs.All);
        Assert.Contains("Cartao MASTERCARD salvo para o usuario 7", _ctx.Logs.All);
    }
}
