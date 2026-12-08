using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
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
    private static readonly string[] Forbidden = { Number, "5162 3062 1937 8829", Ccv, Year, "05/2028", "05/28" };

    private readonly PaymentTestContext _ctx = new();
    private readonly List<string> _responses = new();

    /// <summary>Asaas falso. refuse: o cartao e recusado e a descricao do erro repete o numero e o CVV.</summary>
    private FakeHttpHandler UseAsaas(bool refuse) => _ctx.UseRealAsaas((request, body) =>
    {
        var path = request.RequestUri!.AbsolutePath;
        var method = request.Method;
        var carriesCard = body != null && body.Contains(Number);
        if (refuse && carriesCard)
            return FakeHttpHandler.Json(HttpStatusCode.BadRequest,
                $$"""{"errors":[{"code":"invalid_creditCard","description":"Cartão {{Number}} CVV {{Ccv}} validade 05/{{Year}} recusado."}]}""");

        if (path.EndsWith("/customers") && method == HttpMethod.Get)
            return FakeHttpHandler.Ok("""{"object":"list","data":[{"id":"cus_1","name":"Titular"}]}""");
        if (path.EndsWith("/customers"))
            return FakeHttpHandler.Ok("""{"id":"cus_1"}""");
        if (path.EndsWith("/payments") && method == HttpMethod.Post)
            return FakeHttpHandler.Ok("""
                {"id":"pay_100","status":"CONFIRMED","value":24.75,"billingType":"CREDIT_CARD","dueDate":"2026-12-08",
                 "creditCard":{"creditCardNumber":"8829","creditCardBrand":"MASTERCARD","creditCardToken":"tok_x"}}
                """);
        if (path.EndsWith("/subscriptions") && method == HttpMethod.Post)
            return FakeHttpHandler.Ok("""
                {"id":"sub_new","status":"ACTIVE","value":990,"cycle":"MONTHLY","billingType":"CREDIT_CARD",
                 "creditCard":{"creditCardNumber":"8829","creditCardBrand":"MASTERCARD"}}
                """);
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
    });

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
            new AsaasSubscriptionCreditCardRequest { CreditCard = new AsaasCreditCardInfo { Number = Number, Ccv = Ccv, ExpiryYear = Year } }
        }.Select(o => o.ToString()!);

        foreach (var text in texts)
            foreach (var forbidden in Forbidden.Append(ValidCpf))
                Assert.DoesNotContain(forbidden, text);
    }
}
