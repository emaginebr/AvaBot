using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Options;
using Moq;
using AvaBot.Application;
using AvaBot.DTO.Asaas;
using AvaBot.DTO.Settings;
using AvaBot.Infra.AppServices;
using AvaBot.Infra.Interfaces.AppServices;
using AvaBot.Tests.Application.Services.Payments;

namespace AvaBot.Tests.Infra.AppServices;

/// <summary>
/// Feature 032 (skill dotnet-asaas, research R14): cliente do Asaas com um HttpMessageHandler falso. Header
/// access_token, sem Authorization, JSON camelCase sem nulos, mapeamento de erros com mensagens fixas, cartao sem
/// remoteIp, pagamento desligado sem rede e as rotas de assinatura.
/// </summary>
public class AsaasAppServiceTest
{
    private const string ApiKey = "$aact_hmlg_chave-secreta-de-teste";
    private const string CardNumber = "5162306219378829";

    private readonly LogSink _logs = new();

    private (AsaasAppService Sut, FakeHttpHandler Handler) Create(Func<HttpRequestMessage, string?, HttpResponseMessage> respond,
        string apiKey = ApiKey, AsaasEnvironment environment = AsaasEnvironment.Sandbox)
    {
        var handler = new FakeHttpHandler(respond);
        var settings = new AsaasSettings { ApiKey = apiKey, Environment = environment, WebhookToken = "whk" };
        var client = new HttpClient(handler) { BaseAddress = new Uri(settings.ResolveApiUrl()) };
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(AsaasAppService.HTTP_CLIENT_NAME)).Returns(client);
        return (new AsaasAppService(factory.Object, Options.Create(settings), new ListLogger<AsaasAppService>(_logs)), handler);
    }

    private static HttpResponseMessage Ok(string json) => FakeHttpHandler.Ok(json);

    private static AsaasPaymentRequest CardPayment(string? remoteIp = "200.100.50.25") => new()
    {
        Customer = "cus_1",
        BillingType = AsaasBillingType.CREDIT_CARD,
        Value = 24.75m,
        DueDate = "2026-12-08",
        CreditCard = new AsaasCreditCardInfo
        {
            HolderName = "NOME", Number = CardNumber, ExpiryMonth = "05", ExpiryYear = "2028", Ccv = "318"
        },
        CreditCardHolderInfo = new AsaasCreditCardHolderInfo
        {
            Name = "Titular", Email = "t@x.com", CpfCnpj = "52998224725", PostalCode = "01310100", AddressNumber = "1"
        },
        RemoteIp = remoteIp
    };

    // ---------- Headers e JSON ----------

    [Fact]
    public async Task CreatePayment_ShouldSendAccessTokenHeader_WithoutAuthorization_AndCamelCaseWithoutNulls()
    {
        var (sut, handler) = Create((_, _) => Ok("""{"id":"pay_1","status":"PENDING","value":24.75,"billingType":"PIX"}"""));

        var payment = await sut.CreatePaymentAsync(new AsaasPaymentRequest
        {
            Customer = "cus_1",
            BillingType = AsaasBillingType.PIX,
            Value = 24.75m,
            DueDate = "2026-12-09",
            ExternalReference = "purchase:100"
        });

        Assert.Equal("pay_1", payment.Id);
        var (request, body) = handler.Last;
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api-sandbox.asaas.com/v3/payments", request.RequestUri!.ToString());
        Assert.Equal(ApiKey, Assert.Single(request.Headers.GetValues("access_token")));
        Assert.Null(request.Headers.Authorization);

        using var doc = JsonDocument.Parse(body!);
        var root = doc.RootElement;
        Assert.Equal("cus_1", root.GetProperty("customer").GetString());
        Assert.Equal("PIX", root.GetProperty("billingType").GetString());
        Assert.Equal(24.75m, root.GetProperty("value").GetDecimal());
        Assert.Equal("2026-12-09", root.GetProperty("dueDate").GetString());
        Assert.Equal("purchase:100", root.GetProperty("externalReference").GetString());
        Assert.False(root.TryGetProperty("creditCard", out _));
        Assert.False(root.TryGetProperty("creditCardHolderInfo", out _));
        Assert.False(root.TryGetProperty("remoteIp", out _));
        Assert.False(root.TryGetProperty("description", out _));
        Assert.False(root.TryGetProperty("Customer", out _));
    }

    [Fact]
    public async Task ProductionEnvironment_ShouldCallTheProductionUrl()
    {
        var (sut, handler) = Create((_, _) => Ok("""{"id":"pay_9","status":"RECEIVED","value":10}"""),
            "$aact_prod_chave", AsaasEnvironment.Production);

        await sut.GetPaymentAsync("pay_9");

        Assert.Equal("https://api.asaas.com/v3/payments/pay_9", handler.Last.Request.RequestUri!.ToString());
        Assert.Equal("$aact_prod_chave", Assert.Single(handler.Last.Request.Headers.GetValues("access_token")));
    }

    [Fact]
    public void HttpClient_ShouldBeConfiguredWithUserAgent_BaseUrlAndTimeout()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:AvaBotContext"] = "Host=localhost;Database=x",
            ["Asaas:ApiKey"] = ApiKey,
            ["Asaas:WebhookToken"] = "whk",
            ["Asaas:UserAgent"] = "AvaBot-Teste",
            ["Asaas:TimeoutSeconds"] = "12"
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAvaBotServices(configuration);
        using var provider = services.BuildServiceProvider();

        var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(AsaasAppService.HTTP_CLIENT_NAME);

        Assert.Equal("AvaBot-Teste", client.DefaultRequestHeaders.UserAgent.ToString());
        Assert.Equal(new Uri("https://api-sandbox.asaas.com/v3/"), client.BaseAddress);
        Assert.Equal(TimeSpan.FromSeconds(12), client.Timeout);
        Assert.Null(client.DefaultRequestHeaders.Authorization);
        Assert.False(client.DefaultRequestHeaders.Contains("access_token"));
    }

    // ---------- Cartao ----------

    [Fact]
    public async Task CreatePayment_ShouldRefuseACardWithoutRemoteIp_WithoutCallingTheNetwork()
    {
        var (sut, handler) = Create((_, _) => Ok("{}"));

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => sut.CreatePaymentAsync(CardPayment(remoteIp: " ")));

        Assert.StartsWith(AsaasAppService.RemoteIpRequiredMessage, ex.Message);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task CreatePayment_ShouldSendTheCardFields_InCamelCase_AndNeverLogThem()
    {
        var (sut, handler) = Create((_, _) => Ok("""
            {"id":"pay_1","status":"CONFIRMED","value":24.75,"billingType":"CREDIT_CARD",
             "creditCard":{"creditCardNumber":"8829","creditCardBrand":"MASTERCARD","creditCardToken":"tok_secreto"}}
            """));

        var payment = await sut.CreatePaymentAsync(CardPayment());

        Assert.Equal("8829", payment.CreditCard!.CreditCardNumber);
        Assert.Equal("MASTERCARD", payment.CreditCard.CreditCardBrand);
        using var doc = JsonDocument.Parse(handler.Last.Body!);
        var card = doc.RootElement.GetProperty("creditCard");
        Assert.Equal(CardNumber, card.GetProperty("number").GetString());
        Assert.Equal("05", card.GetProperty("expiryMonth").GetString());
        Assert.Equal("2028", card.GetProperty("expiryYear").GetString());
        Assert.Equal("318", card.GetProperty("ccv").GetString());
        Assert.Equal("01310100", doc.RootElement.GetProperty("creditCardHolderInfo").GetProperty("postalCode").GetString());
        Assert.Equal("200.100.50.25", doc.RootElement.GetProperty("remoteIp").GetString());

        Assert.NotEmpty(_logs.Entries);
        Assert.DoesNotContain(CardNumber, _logs.All);
        Assert.DoesNotContain("tok_secreto", _logs.All);
        Assert.DoesNotContain(ApiKey, _logs.All);
    }

    // ---------- Mapeamento de erros ----------

    [Theory]
    [InlineData(400, "Asaas: dados recusados.", false, false)]
    [InlineData(401, "Asaas: chave de API inválida ou de outro ambiente.", false, true)]
    [InlineData(403, "Asaas: sem permissão para esta operação.", false, true)]
    [InlineData(404, "Asaas: recurso não encontrado.", false, false)]
    [InlineData(429, "Asaas: limite de requisições atingido.", true, false)]
    [InlineData(500, "Asaas: HTTP 500.", true, false)]
    [InlineData(503, "Asaas: HTTP 503.", true, false)]
    public async Task Errors_ShouldBeMappedToFixedMessages(int status, string message, bool transient, bool misconfigured)
    {
        var (sut, _) = Create((_, _) => FakeHttpHandler.Json((HttpStatusCode)status,
            """{"errors":[{"code":"invalid_value","description":"O cartão 5162306219378829 do CPF 52998224725 foi recusado"}]}"""));

        var ex = await Assert.ThrowsAsync<AsaasException>(() => sut.CreatePaymentAsync(CardPayment()));

        Assert.Equal(message, ex.Message);
        Assert.Equal((HttpStatusCode)status, ex.StatusCode);
        Assert.Equal(transient, ex.IsTransient);
        Assert.Equal(misconfigured, ex.IsMisconfigured);
        Assert.Equal(new[] { "invalid_value" }, ex.ErrorCodes);
        // A descricao do Asaas pode ecoar dados pessoais: nunca na excecao nem no log.
        Assert.DoesNotContain(CardNumber, ex.ToString());
        Assert.DoesNotContain("52998224725", ex.ToString());
        Assert.DoesNotContain(CardNumber, _logs.All);
        Assert.DoesNotContain("52998224725", _logs.All);
        Assert.Contains(_logs.Entries, e => e.Text.Contains($"HTTP {status}") && e.Text.Contains("invalid_value"));
    }

    [Fact]
    public async Task Error400_WithInvalidCreditCard_ShouldBeACardRefusal()
    {
        var (sut, _) = Create((_, _) => FakeHttpHandler.Json(HttpStatusCode.BadRequest,
            """{"errors":[{"code":"invalid_creditCard","description":"Transação não autorizada."}]}"""));

        var ex = await Assert.ThrowsAsync<AsaasException>(() => sut.CreatePaymentAsync(CardPayment()));

        Assert.True(ex.IsBadRequest);
        Assert.True(ex.IsCardRefused);
        Assert.False(ex.IsInvalidCustomer);
    }

    [Fact]
    public async Task Error_WithANonJsonBody_ShouldStillMapTheStatus()
    {
        var (sut, _) = Create((_, _) => new HttpResponseMessage(HttpStatusCode.BadGateway) { Content = new StringContent("<html>erro</html>") });

        var ex = await Assert.ThrowsAsync<AsaasException>(() => sut.GetPixQrCodeAsync("pay_1"));

        Assert.Equal("Asaas: HTTP 502.", ex.Message);
        Assert.Empty(ex.ErrorCodes);
        Assert.True(ex.IsTransient);
    }

    [Fact]
    public async Task Timeout_ShouldBecomeATransientUnavailableError()
    {
        var (sut, _) = Create((_, _) => throw new TaskCanceledException("timeout", new TimeoutException()));

        var ex = await Assert.ThrowsAsync<AsaasException>(() => sut.CreatePaymentAsync(CardPayment()));

        Assert.Equal("Asaas indisponível no momento.", ex.Message);
        Assert.Null(ex.StatusCode);
        Assert.True(ex.IsTransient);
        Assert.False(ex.IsMisconfigured);
    }

    [Fact]
    public async Task NetworkFailure_ShouldBecomeATransientUnavailableError()
    {
        var (sut, _) = Create((_, _) => throw new HttpRequestException("conexao recusada"));

        var ex = await Assert.ThrowsAsync<AsaasException>(() => sut.GetBoletoAsync("pay_1"));

        Assert.Equal("Asaas indisponível no momento.", ex.Message);
        Assert.True(ex.IsTransient);
    }

    [Fact]
    public async Task CallerCancellation_ShouldNotBeWrapped()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var (sut, _) = Create((_, _) => throw new TaskCanceledException());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => sut.GetPaymentAsync("pay_1", cts.Token));
    }

    [Fact]
    public async Task InvalidJsonResponse_ShouldBecomeAnAsaasException()
    {
        var (sut, _) = Create((_, _) => Ok("nao-e-json"));

        var ex = await Assert.ThrowsAsync<AsaasException>(() => sut.GetPaymentAsync("pay_1"));

        Assert.Equal("Asaas: resposta inválida.", ex.Message);
    }

    // ---------- Sem chave ----------

    [Fact]
    public async Task WithoutApiKey_ShouldThrowNotConfigured_WithoutCallingTheNetwork()
    {
        var (sut, handler) = Create((_, _) => Ok("{}"), apiKey: " ");

        Assert.False(sut.IsConfigured);
        var calls = new Func<Task>[]
        {
            () => sut.FindCustomerByCpfCnpjAsync("52998224725"),
            () => sut.CreateCustomerAsync(new AsaasCustomerRequest { Name = "A", CpfCnpj = "52998224725" }),
            () => sut.CreatePaymentAsync(new AsaasPaymentRequest { Customer = "cus_1" }),
            () => sut.GetPaymentAsync("pay_1"),
            () => sut.DeletePaymentAsync("pay_1"),
            () => sut.GetPixQrCodeAsync("pay_1"),
            () => sut.GetBoletoAsync("pay_1"),
            () => sut.CreateSubscriptionAsync(new AsaasSubscriptionRequest { Customer = "cus_1", BillingType = AsaasBillingType.PIX }),
            () => sut.UpdateSubscriptionAsync("sub_1", new AsaasSubscriptionUpdateRequest()),
            () => sut.DeleteSubscriptionAsync("sub_1"),
            () => sut.ListSubscriptionPaymentsAsync("sub_1"),
            () => sut.UpdateSubscriptionCreditCardAsync("sub_1", new AsaasSubscriptionCreditCardRequest { RemoteIp = "1.1.1.1" })
        };

        foreach (var call in calls)
        {
            var ex = await Assert.ThrowsAsync<AsaasException>(call);
            Assert.True(ex.IsNotConfigured);
            Assert.True(ex.IsMisconfigured);
            Assert.False(ex.IsTransient);
            Assert.Equal(AsaasException.NotConfiguredMessage, ex.Message);
        }
        Assert.Empty(handler.Requests);
    }

    // ---------- Clientes ----------

    [Fact]
    public async Task FindCustomer_ShouldQueryByDigits_IgnoreDeleted_AndNotLogTheCpf()
    {
        var (sut, handler) = Create((_, _) => Ok("""
            {"hasMore":false,"totalCount":2,"data":[{"id":"cus_old","deleted":true},{"id":"cus_2","deleted":false}]}
            """));

        var customer = await sut.FindCustomerByCpfCnpjAsync("529.982.247-25");

        Assert.Equal("cus_2", customer!.Id);
        Assert.Equal(HttpMethod.Get, handler.Last.Request.Method);
        Assert.Equal("https://api-sandbox.asaas.com/v3/customers?cpfCnpj=52998224725", handler.Last.Request.RequestUri!.ToString());
        Assert.DoesNotContain("52998224725", _logs.All);
    }

    [Fact]
    public async Task FindCustomer_ShouldReturnNull_WhenTheListIsEmpty()
    {
        var (sut, _) = Create((_, _) => Ok("""{"data":[]}"""));

        Assert.Null(await sut.FindCustomerByCpfCnpjAsync("52998224725"));
        await Assert.ThrowsAsync<ArgumentException>(() => sut.FindCustomerByCpfCnpjAsync("..."));
    }

    [Fact]
    public async Task CreateCustomer_ShouldSendOnlyDigits_AndNotificationDisabled()
    {
        var (sut, handler) = Create((_, _) => Ok("""{"id":"cus_1"}"""));

        var customer = await sut.CreateCustomerAsync(new AsaasCustomerRequest
        {
            Name = "Rodrigo", CpfCnpj = "529.982.247-25", Email = "r@x.com", ExternalReference = "user:7", NotificationDisabled = true
        });

        Assert.Equal("cus_1", customer.Id);
        using var doc = JsonDocument.Parse(handler.Last.Body!);
        Assert.Equal("52998224725", doc.RootElement.GetProperty("cpfCnpj").GetString());
        Assert.True(doc.RootElement.GetProperty("notificationDisabled").GetBoolean());
        Assert.Equal("user:7", doc.RootElement.GetProperty("externalReference").GetString());
    }

    // ---------- Cobrancas ----------

    [Fact]
    public async Task GetPayment_ShouldReturnNull_On404()
    {
        var (sut, _) = Create((_, _) => FakeHttpHandler.Json(HttpStatusCode.NotFound, "{}"));

        Assert.Null(await sut.GetPaymentAsync("pay_x"));
    }

    [Fact]
    public async Task DeletePayment_ShouldUseDelete_AndTreat404AsDeleted()
    {
        var (sut, handler) = Create((req, _) => req.RequestUri!.AbsolutePath.EndsWith("pay_gone")
            ? FakeHttpHandler.Json(HttpStatusCode.NotFound, "{}")
            : Ok("""{"deleted":true,"id":"pay_1"}"""));

        await sut.DeletePaymentAsync("pay_1");
        await sut.DeletePaymentAsync("pay_gone");

        Assert.Equal(HttpMethod.Delete, handler.Requests[0].Request.Method);
        Assert.Equal("/v3/payments/pay_1", handler.Requests[0].Request.RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task PixAndBoleto_ShouldReadTheirRoutes()
    {
        var (sut, handler) = Create((req, _) => req.RequestUri!.AbsolutePath.EndsWith("pixQrCode")
            ? Ok("""{"encodedImage":"iVBOR","payload":"000201","expirationDate":"2026-12-09 23:59:59"}""")
            : Ok("""{"identificationField":"23793.38128","nossoNumero":"1","barCode":"2379"}"""));

        var pix = await sut.GetPixQrCodeAsync("pay_1");
        var boleto = await sut.GetBoletoAsync("pay_2");

        Assert.Equal("000201", pix.Payload);
        Assert.Equal("iVBOR", pix.EncodedImage);
        Assert.Equal("23793.38128", boleto.IdentificationField);
        Assert.Equal("/v3/payments/pay_1/pixQrCode", handler.Requests[0].Request.RequestUri!.AbsolutePath);
        Assert.Equal("/v3/payments/pay_2/identificationField", handler.Requests[1].Request.RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task Ids_ShouldBeEscaped_AndEmptyIdsRefused()
    {
        var (sut, handler) = Create((_, _) => Ok("""{"id":"x"}"""));

        await sut.GetPaymentAsync("pay/../customers");
        await Assert.ThrowsAsync<ArgumentException>(() => sut.GetPaymentAsync(" "));

        Assert.Single(handler.Requests);
        Assert.Contains("pay%2F..%2Fcustomers", handler.Last.Request.RequestUri!.OriginalString);
    }

    // ---------- Assinaturas ----------

    [Fact]
    public async Task CreateSubscription_ShouldPostToSubscriptions_AndRequireRemoteIpForTheCard()
    {
        var (sut, handler) = Create((_, _) => Ok("""{"id":"sub_1","status":"ACTIVE","cycle":"MONTHLY","value":990}"""));

        var withoutIp = new AsaasSubscriptionRequest
        {
            Customer = "cus_1", Value = 990m, NextDueDate = "2026-12-08", Cycle = AsaasCycle.MONTHLY,
            CreditCard = new AsaasCreditCardInfo { Number = CardNumber, Ccv = "318" }
        };
        await Assert.ThrowsAsync<ArgumentException>(() => sut.CreateSubscriptionAsync(withoutIp));
        Assert.Empty(handler.Requests);

        var pix = await sut.CreateSubscriptionAsync(new AsaasSubscriptionRequest
        {
            Customer = "cus_1", BillingType = AsaasBillingType.PIX, Value = 990m, NextDueDate = "2026-12-08",
            Cycle = AsaasCycle.YEARLY, ExternalReference = "agent-subscription:90"
        });

        Assert.Equal("sub_1", pix.Id);
        Assert.Equal(HttpMethod.Post, handler.Last.Request.Method);
        Assert.Equal("/v3/subscriptions", handler.Last.Request.RequestUri!.AbsolutePath);
        using var doc = JsonDocument.Parse(handler.Last.Body!);
        Assert.Equal("YEARLY", doc.RootElement.GetProperty("cycle").GetString());
        Assert.Equal("2026-12-08", doc.RootElement.GetProperty("nextDueDate").GetString());
        Assert.Equal("agent-subscription:90", doc.RootElement.GetProperty("externalReference").GetString());
        Assert.False(doc.RootElement.TryGetProperty("creditCard", out _));
    }

    [Fact]
    public async Task UpdateSubscription_ShouldPut_WithUpdatePendingPaymentsFalse_AndWithoutNulls()
    {
        var (sut, handler) = Create((_, _) => Ok("""{"id":"sub_1","value":490}"""));

        await sut.UpdateSubscriptionAsync("sub_1", new AsaasSubscriptionUpdateRequest
        {
            Value = 490m, Cycle = AsaasCycle.MONTHLY, UpdatePendingPayments = false
        });

        Assert.Equal(HttpMethod.Put, handler.Last.Request.Method);
        Assert.Equal("/v3/subscriptions/sub_1", handler.Last.Request.RequestUri!.AbsolutePath);
        using var doc = JsonDocument.Parse(handler.Last.Body!);
        Assert.False(doc.RootElement.GetProperty("updatePendingPayments").GetBoolean());
        Assert.Equal(490m, doc.RootElement.GetProperty("value").GetDecimal());
        Assert.False(doc.RootElement.TryGetProperty("nextDueDate", out _));
        Assert.False(doc.RootElement.TryGetProperty("billingType", out _));
    }

    [Fact]
    public async Task DeleteSubscription_ShouldUseDelete_AndTreat404AsDeleted()
    {
        var (sut, handler) = Create((req, _) => req.RequestUri!.AbsolutePath.EndsWith("sub_gone")
            ? FakeHttpHandler.Json(HttpStatusCode.NotFound, "{}")
            : Ok("""{"deleted":true}"""));

        await sut.DeleteSubscriptionAsync("sub_1");
        await sut.DeleteSubscriptionAsync("sub_gone");

        Assert.All(handler.Requests, r => Assert.Equal(HttpMethod.Delete, r.Request.Method));
        Assert.Equal("/v3/subscriptions/sub_1", handler.Requests[0].Request.RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task ListSubscriptionPayments_ShouldGetThePaymentsRoute()
    {
        var (sut, handler) = Create((_, _) => Ok("""{"data":[{"id":"pay_1","status":"PENDING","value":990,"subscription":"sub_1"}]}"""));

        var list = await sut.ListSubscriptionPaymentsAsync("sub_1");

        Assert.Equal("pay_1", Assert.Single(list.Data).Id);
        Assert.Equal("sub_1", list.Data[0].Subscription);
        Assert.Equal("/v3/subscriptions/sub_1/payments", handler.Last.Request.RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task UpdateSubscriptionCreditCard_ShouldPutTheCard_AndRequireRemoteIp()
    {
        var (sut, handler) = Create((_, _) => Ok("""{"id":"sub_1","creditCard":{"creditCardNumber":"8829","creditCardBrand":"MASTERCARD"}}"""));

        await Assert.ThrowsAsync<ArgumentException>(() => sut.UpdateSubscriptionCreditCardAsync("sub_1",
            new AsaasSubscriptionCreditCardRequest { CreditCard = new AsaasCreditCardInfo { Number = CardNumber } }));
        Assert.Empty(handler.Requests);

        var updated = await sut.UpdateSubscriptionCreditCardAsync("sub_1", new AsaasSubscriptionCreditCardRequest
        {
            CreditCard = new AsaasCreditCardInfo { Number = CardNumber, Ccv = "318", ExpiryMonth = "05", ExpiryYear = "2028" },
            RemoteIp = "200.100.50.25"
        });

        Assert.Equal("8829", updated.CreditCard!.CreditCardNumber);
        Assert.Equal(HttpMethod.Put, handler.Last.Request.Method);
        Assert.Equal("/v3/subscriptions/sub_1/creditCard", handler.Last.Request.RequestUri!.AbsolutePath);
        Assert.DoesNotContain(CardNumber, _logs.All);
    }
}
