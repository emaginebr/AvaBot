using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Moq;
using AvaBot.API.Controllers;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Asaas;
using AvaBot.Tests.API.Controllers;
using static AvaBot.Tests.Application.Services.Payments.PaymentTestContext;

namespace AvaBot.Tests.Application.Services.Payments;

/// <summary>
/// Feature 032 (T054, SC-006): teste de vazamento. Passa pelo controller, validadores reais e AsaasAppService real
/// (HTTP falso) com o cartao 5162306219378829 / CVV 318 / validade 05/2028, nos caminhos aprovado e recusado, e
/// confere que nenhum log, gravacao (compra, assinatura, usuario), email ou resposta serializada traz o numero, o CVV
/// ou a validade. O cartao so pode aparecer no corpo enviado ao Asaas.
/// </summary>
public class CardDataLeakTest
{
    private const string Number = "5162306219378829";
    private const string Ccv = "318";
    private const string Year = "2028";
    /// <summary>Feature 034: creditCardToken do Asaas (cartao salvo ou tokenizacao nova).</summary>
    private const string Token = "tok_vazamento_4d2f8a61-c39e-47b0-a1d5-9e6b3c7f2a10";
    private static readonly string[] Forbidden = { Number, "5162 3062 1937 8829", Ccv, Year, "05/2028", "05/28", Token };

    private readonly PaymentTestContext _ctx = new();
    private readonly List<string> _responses = new();

    /// <summary>
    /// Asaas falso. refuse: o cartao (aberto ou pelo token) e recusado e a descricao do erro repete o numero, o CVV e o
    /// token. A tokenizacao (feature 034) devolve o Token; as respostas de cobranca tambem o repetem.
    /// </summary>
    private FakeHttpHandler UseAsaas(bool refuse) => _ctx.UseRealAsaas((request, body) => Respond(request, body, refuse));

    private static HttpResponseMessage Respond(HttpRequestMessage request, string? body, bool refuse)
    {
        var path = request.RequestUri!.AbsolutePath;
        var method = request.Method;
        if (path.EndsWith("/creditCard/tokenizeCreditCard"))
            return FakeHttpHandler.Ok($$"""{"creditCardNumber":"8829","creditCardBrand":"MASTERCARD","creditCardToken":"{{Token}}"}""");

        var carriesCard = body != null && (body.Contains(Number) || body.Contains(Token));
        if (refuse && carriesCard)
            return FakeHttpHandler.Json(HttpStatusCode.BadRequest,
                $$"""{"errors":[{"code":"invalid_creditCard","description":"Cartão {{Number}} CVV {{Ccv}} validade 05/{{Year}} token {{Token}} recusado."}]}""");

        if (path.EndsWith("/customers") && method == HttpMethod.Get)
            return FakeHttpHandler.Ok("""{"object":"list","data":[{"id":"cus_1","name":"Titular"}]}""");
        if (path.EndsWith("/customers"))
            return FakeHttpHandler.Ok("""{"id":"cus_1"}""");
        if (path.EndsWith("/payments") && method == HttpMethod.Post)
            return FakeHttpHandler.Ok($$$"""
                {"id":"pay_100","status":"CONFIRMED","value":24.75,"billingType":"CREDIT_CARD","dueDate":"2026-12-08",
                 "creditCard":{"creditCardNumber":"8829","creditCardBrand":"MASTERCARD","creditCardToken":"{{{Token}}}"}}
                """);
        if (path.EndsWith("/subscriptions") && method == HttpMethod.Post)
            return FakeHttpHandler.Ok("""
                {"id":"sub_new","status":"ACTIVE","value":990,"cycle":"MONTHLY","billingType":"CREDIT_CARD",
                 "creditCard":{"creditCardNumber":"8829","creditCardBrand":"MASTERCARD"}}
                """);
        // Feature 034 (research R10): a troca do cartao le o cliente da assinatura.
        if (path.EndsWith("/subscriptions/sub_1") && method == HttpMethod.Get)
            return FakeHttpHandler.Ok("""{"id":"sub_1","customer":"cus_1","status":"ACTIVE","billingType":"CREDIT_CARD","value":990}""");
        if (path.EndsWith("/subscriptions/sub_new/payments"))
            return FakeHttpHandler.Ok("""
                {"object":"list","data":[{"id":"pay_first","status":"CONFIRMED","value":990,"billingType":"CREDIT_CARD",
                 "subscription":"sub_new","dueDate":"2026-12-08","creditCard":{"creditCardNumber":"8829","creditCardBrand":"MASTERCARD"}}]}
                """);
        if (path.EndsWith("/creditCard"))
            return FakeHttpHandler.Ok("""{"id":"sub_1","creditCard":{"creditCardNumber":"8829","creditCardBrand":"MASTERCARD"}}""");
        if (path.Contains("/payments/"))
            return FakeHttpHandler.Ok("""{"id":"pay_first","status":"CONFIRMED","value":990}""");
        return FakeHttpHandler.Ok("{}");
    }

    private void Capture(IActionResult result)
    {
        var obj = Assert.IsAssignableFrom<ObjectResult>(result);
        _responses.Add(JsonSerializer.Serialize(obj.Value, SnapshotJson));
    }

    private void AssertNothingLeaked(FakeHttpHandler http)
    {
        // O cartao chegou ao Asaas (senao o teste nao prova nada).
        Assert.Contains(http.Requests, r => r.Body != null && r.Body.Contains(Number) && r.Body.Contains(Ccv));

        var emails = _ctx.Emails.Invocations
            .SelectMany(i => i.Arguments)
            .Select(a => a is string s ? s : JsonSerializer.Serialize(a, SnapshotJson));

        var places = new Dictionary<string, IEnumerable<string>>
        {
            ["logs"] = new[] { _ctx.Logs.All },
            ["compras gravadas"] = _ctx.Purchases.Snapshots.Concat(_ctx.Purchases.Items.Select(p => JsonSerializer.Serialize(p, SnapshotJson))),
            ["assinaturas gravadas"] = _ctx.Subscriptions.Snapshots.Concat(_ctx.Subscriptions.Items.Select(s => JsonSerializer.Serialize(s, SnapshotJson))),
            ["dados do pagador"] = _ctx.UserBillingUpdates,
            ["emails"] = emails,
            ["respostas"] = _responses
        };

        foreach (var (place, texts) in places)
            foreach (var text in texts)
                foreach (var forbidden in Forbidden)
                    Assert.False(text.Contains(forbidden, StringComparison.Ordinal), $"'{forbidden}' vazou em {place}: {text}");
    }

    // ---------- Pacote de tokens ----------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TokenPack_ShouldNotLeakTheCard(bool refuse)
    {
        var http = UseAsaas(refuse);

        var result = await PlanControllerTest.Create(_ctx).BuyTokenPack(AgentId,
            new TokenPackPurchaseInfo { Tokens = 5_000_000, Payment = Card() }, default);
        Capture(result);

        Assert.Equal(refuse ? 402 : 201, ((ObjectResult)result).StatusCode);
        if (!refuse)
            Assert.Equal("8829", _ctx.Purchases.Items.Single().CardLast4);
        AssertNothingLeaked(http);
    }

    // ---------- Assinatura ----------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Subscription_ShouldNotLeakTheCard(bool refuse)
    {
        var http = UseAsaas(refuse);

        var result = await PaymentControllerTest.Create(_ctx).StartSubscription(AgentId,
            new SubscriptionCheckoutInfo { PlanKey = "business", BillingCycle = "monthly", Payment = Card() }, default);
        Capture(result);

        Assert.Equal(refuse ? 402 : 201, ((ObjectResult)result).StatusCode);
        if (!refuse)
        {
            Assert.Equal(AgentSubscriptionStatus.Active, _ctx.Subscriptions.Items.Single().Status);
            Assert.Equal("8829", _ctx.Subscriptions.Items.Single().CardLast4);
        }
        AssertNothingLeaked(http);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SubscriptionCardUpdate_ShouldNotLeakTheCard(bool refuse)
    {
        var http = UseAsaas(refuse);
        _ctx.Agent.PlanKey = PlanKeys.Business;
        _ctx.SeedSubscription();

        var result = await PaymentControllerTest.Create(_ctx).UpdateSubscriptionCard(AgentId,
            new SubscriptionCardUpdateInfo { CreditCard = TestCard(), CreditCardHolder = TestHolder() }, default);
        Capture(result);

        Assert.Equal(refuse ? 402 : 200, ((ObjectResult)result).StatusCode);
        AssertNothingLeaked(http);
    }

    [Fact]
    public async Task InvalidCard_ShouldNotEchoTheValue_InTheResponseOrLogs()
    {
        var http = UseAsaas(refuse: false);
        var payment = Card();
        payment.CreditCard!.ExpiryYear = "2020";

        var result = await PlanControllerTest.Create(_ctx).BuyTokenPack(AgentId,
            new TokenPackPurchaseInfo { Tokens = 5_000_000, Payment = payment }, default);
        Capture(result);

        Assert.Equal(400, ((ObjectResult)result).StatusCode);
        Assert.Empty(http.Requests);
        foreach (var text in _responses.Append(_ctx.Logs.All))
        {
            Assert.DoesNotContain(Number, text);
            Assert.DoesNotContain(Ccv, text);
            Assert.DoesNotContain("2020", text);
        }
    }

    // ---------- Cartao salvo: o creditCardToken (feature 034, T025) ----------

    private readonly List<UserSavedCard> _stored = new();

    /// <summary>
    /// Cifra de teste que nao contem o texto (Base64 invertido) e repositorio do cartao salvo em memoria: o token so pode
    /// existir cifrado.
    /// </summary>
    private void UseCipherAndStore(bool seedSavedCard)
    {
        _ctx.Owner.CpfCnpj = ValidCpf;
        _ctx.Owner.GatewayCustomerId = "cus_1";
        _ctx.Protector.Setup(p => p.Protect(It.IsAny<string>()))
            .Returns((string plain) => "v1:" + new string(Convert.ToBase64String(Encoding.UTF8.GetBytes(plain)).Reverse().ToArray()));
        _ctx.Protector.Setup(p => p.Unprotect(It.IsAny<string>()))
            .Returns((string cipher) => Encoding.UTF8.GetString(Convert.FromBase64String(new string(cipher[3..].Reverse().ToArray()))));
        _ctx.SavedCardRepo.Setup(r => r.GetByUserAsync(It.IsAny<long>()))
            .ReturnsAsync((long id) => _stored.LastOrDefault(c => c.UserId == id));
        _ctx.SavedCardRepo.Setup(r => r.UpsertAsync(It.IsAny<UserSavedCard>()))
            .Callback<UserSavedCard>(c => { _stored.RemoveAll(x => x.UserId == c.UserId); _stored.Add(c); })
            .ReturnsAsync((UserSavedCard c) => c);
        if (seedSavedCard)
            _stored.Add(new UserSavedCard
            {
                UserId = OwnerId, GatewayCustomerId = "cus_1", TokenEncrypted = _ctx.Protector.Object.Protect(Token), Brand = "MASTERCARD",
                Last4 = "8829", CreatedAt = Now.AddDays(-1)
            });
    }

    private static PaymentInfo SavedCard() => new() { Method = PaymentEnumNames.CreditCard, UseSavedCard = true };

    private static PaymentInfo CardToSave()
    {
        var payment = Card();
        payment.SaveCard = true;
        return payment;
    }

    /// <summary>O token foi ao Asaas (senao o teste nao prova nada), mas nao aparece em mais nenhum lugar.</summary>
    private void AssertTokenNotLeaked(FakeHttpHandler http)
    {
        Assert.Contains(http.Requests, r => r.Body != null && r.Body.Contains(Token)
            && !r.Request.RequestUri!.AbsolutePath.EndsWith("/tokenizeCreditCard"));

        var emails = _ctx.Emails.Invocations
            .SelectMany(i => i.Arguments)
            .Select(a => a is string s ? s : JsonSerializer.Serialize(a, SnapshotJson));
        var texts = new Dictionary<string, IEnumerable<string>>
        {
            ["logs"] = new[] { _ctx.Logs.All },
            ["compras gravadas"] = _ctx.Purchases.Snapshots.Concat(_ctx.Purchases.Items.Select(p => JsonSerializer.Serialize(p, SnapshotJson))),
            ["assinaturas gravadas"] = _ctx.Subscriptions.Snapshots.Concat(_ctx.Subscriptions.Items.Select(s => JsonSerializer.Serialize(s, SnapshotJson))),
            ["dados do pagador"] = _ctx.UserBillingUpdates,
            ["emails"] = emails,
            ["respostas"] = _responses
        };

        foreach (var (place, values) in texts)
            foreach (var text in values)
                foreach (var forbidden in Forbidden)
                    Assert.False(text.Contains(forbidden, StringComparison.Ordinal), $"'{forbidden}' vazou em {place}: {text}");

        // No repositorio, so o token cifrado (a cifra de teste nao contem o texto).
        foreach (var card in _stored)
        {
            Assert.DoesNotContain(Token, JsonSerializer.Serialize(card, SnapshotJson));
            Assert.DoesNotContain(Token, card.ToString());
            Assert.DoesNotContain(Number, JsonSerializer.Serialize(card, SnapshotJson));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TokenPack_WithSaveCard_ShouldNotLeakTheToken(bool refuse)
    {
        UseCipherAndStore(seedSavedCard: false);
        var http = UseAsaas(refuse);

        var result = await PlanControllerTest.Create(_ctx).BuyTokenPack(AgentId,
            new TokenPackPurchaseInfo { Tokens = 5_000_000, Payment = CardToSave() }, default);
        Capture(result);

        Assert.Equal(refuse ? 402 : 201, ((ObjectResult)result).StatusCode);
        if (refuse)
            Assert.Empty(_stored);
        else
        {
            var saved = Assert.Single(_stored);
            Assert.NotEqual(Token, saved.TokenEncrypted);
            Assert.Equal(Token, _ctx.Protector.Object.Unprotect(saved.TokenEncrypted));
        }
        AssertTokenNotLeaked(http);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TokenPack_WithSavedCard_ShouldNotLeakTheToken(bool refuse)
    {
        UseCipherAndStore(seedSavedCard: true);
        var http = UseAsaas(refuse);

        var result = await PlanControllerTest.Create(_ctx).BuyTokenPack(AgentId,
            new TokenPackPurchaseInfo { Tokens = 5_000_000, Payment = SavedCard() }, default);
        Capture(result);

        Assert.Equal(refuse ? 402 : 201, ((ObjectResult)result).StatusCode);
        Assert.True(_ctx.Purchases.Items.Single().PaidWithSavedCard);
        Assert.Single(_stored); // a recusa nao apaga o cartao salvo
        AssertTokenNotLeaked(http);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Subscription_WithSavedCard_ShouldNotLeakTheToken(bool refuse)
    {
        UseCipherAndStore(seedSavedCard: true);
        var http = UseAsaas(refuse);

        var result = await PaymentControllerTest.Create(_ctx).StartSubscription(AgentId,
            new SubscriptionCheckoutInfo { PlanKey = "business", BillingCycle = "monthly", Payment = SavedCard() }, default);
        Capture(result);

        Assert.Equal(refuse ? 402 : 201, ((ObjectResult)result).StatusCode);
        AssertTokenNotLeaked(http);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Subscription_WithSaveCard_ShouldNotLeakTheToken(bool refuse)
    {
        UseCipherAndStore(seedSavedCard: false);
        var http = UseAsaas(refuse);

        var result = await PaymentControllerTest.Create(_ctx).StartSubscription(AgentId,
            new SubscriptionCheckoutInfo { PlanKey = "business", BillingCycle = "monthly", Payment = CardToSave() }, default);
        Capture(result);

        Assert.Equal(refuse ? 402 : 201, ((ObjectResult)result).StatusCode);
        Assert.Equal(refuse ? 0 : 1, _stored.Count);
        AssertTokenNotLeaked(http);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task SubscriptionCardUpdate_WithTheToken_ShouldNotLeakIt(bool useSavedCard, bool refuse)
    {
        UseCipherAndStore(seedSavedCard: useSavedCard);
        var http = UseAsaas(refuse);
        _ctx.Agent.PlanKey = PlanKeys.Business;
        _ctx.SeedSubscription();
        var info = useSavedCard
            ? new SubscriptionCardUpdateInfo { UseSavedCard = true }
            : new SubscriptionCardUpdateInfo { CreditCard = TestCard(), CreditCardHolder = TestHolder(), SaveCard = true };

        var result = await PaymentControllerTest.Create(_ctx).UpdateSubscriptionCard(AgentId, info, default);
        Capture(result);

        Assert.Equal(refuse ? 402 : 200, ((ObjectResult)result).StatusCode);
        AssertTokenNotLeaked(http);
    }

    [Fact]
    public async Task SavedCardRoute_ShouldNotReturnTheToken()
    {
        UseCipherAndStore(seedSavedCard: true);

        var result = await PaymentControllerTest.Create(_ctx).GetSavedCard();
        Capture(result);

        var json = _responses.Single();
        Assert.Contains("8829", json);
        Assert.DoesNotContain(Token, json);
        Assert.DoesNotContain(_stored.Single().TokenEncrypted, json);
        Assert.DoesNotContain(Token, _ctx.Logs.All);
    }

    [Fact]
    public void Responses_ShouldNotCarryTheToken_WhenSerialized()
    {
        var responses = new object[]
        {
            new PaymentCheckoutInfo
            {
                PurchaseId = 1, Status = "paid", Method = "credit_card", CardSaved = true, CardSavedMessage = "Cartão salvo para as próximas compras.",
                Card = new CardSummaryInfo { Brand = "MASTERCARD", Last4 = "8829" }
            },
            new CardSummaryInfo { Brand = "MASTERCARD", Last4 = "8829", CardSaved = true, CardSavedMessage = "Cartão salvo para as próximas compras." },
            new SavedCardInfo { Brand = "MASTERCARD", Last4 = "8829", CreatedAt = Now }
        };

        foreach (var response in responses)
        {
            var json = JsonSerializer.Serialize(response, response.GetType());
            Assert.DoesNotContain("token", json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(Token, json);
        }
    }

    // ---------- ToString dos DTOs ----------

    [Fact]
    public void Dtos_ShouldNotExposeTheCard_InToString()
    {
        var card = TestCard();
        var holder = TestHolder();
        var payment = Card();
        var texts = new object[]
        {
            card, holder, payment,
            new TokenPackPurchaseInfo { Tokens = 5_000_000, Payment = payment },
            new SubscriptionCheckoutInfo { PlanKey = "business", BillingCycle = "monthly", Payment = payment },
            new SubscriptionCardUpdateInfo { CreditCard = card, CreditCardHolder = holder },
            new AsaasCreditCardInfo { Number = Number, Ccv = Ccv, ExpiryMonth = "05", ExpiryYear = Year, HolderName = "Titular" },
            new AsaasCreditCardHolderInfo { CpfCnpj = ValidCpf, Name = "Titular" },
            new AsaasPaymentRequest { CreditCard = new AsaasCreditCardInfo { Number = Number, Ccv = Ccv, ExpiryYear = Year } },
            new AsaasSubscriptionRequest { CreditCard = new AsaasCreditCardInfo { Number = Number, Ccv = Ccv, ExpiryYear = Year } },
            new AsaasSubscriptionCreditCardRequest { CreditCard = new AsaasCreditCardInfo { Number = Number, Ccv = Ccv, ExpiryYear = Year } },
            // Feature 034: o creditCardToken.
            new AsaasPaymentRequest { CreditCardToken = Token, Customer = "cus_1" },
            new AsaasSubscriptionRequest { CreditCardToken = Token, Customer = "cus_1" },
            new AsaasSubscriptionCreditCardRequest { CreditCardToken = Token },
            new AsaasTokenizeRequest { Customer = "cus_1", CreditCard = new AsaasCreditCardInfo { Number = Number, Ccv = Ccv, ExpiryYear = Year } },
            new AsaasTokenizeResult { CreditCardToken = Token, CreditCardBrand = "MASTERCARD", CreditCardNumber = "8829" },
            new UserSavedCard { UserId = OwnerId, TokenEncrypted = Token, Brand = "MASTERCARD", Last4 = "8829" },
            new PaymentInfo { Method = "credit_card", UseSavedCard = true },
            new SubscriptionCardUpdateInfo { UseSavedCard = true }
        }.Select(o => o.ToString()!);

        foreach (var text in texts)
            foreach (var forbidden in Forbidden.Append(ValidCpf))
                Assert.DoesNotContain(forbidden, text);
    }
}
