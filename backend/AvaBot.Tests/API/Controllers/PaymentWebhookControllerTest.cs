using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Moq;
using AvaBot.API.Controllers;
using AvaBot.Domain.Models;
using AvaBot.DTO;
using AvaBot.DTO.Asaas;
using AvaBot.DTO.Settings;
using AvaBot.Tests.Application.Services.Payments;
using static AvaBot.Tests.Application.Services.Payments.PaymentTestContext;

namespace AvaBot.Tests.API.Controllers;

/// <summary>
/// Feature 032 (T019, research R7): o webhook anonimo exige o header asaas-access-token (401 sem processar); com o
/// token, sempre 200. O corpo nunca e logado.
/// </summary>
public class PaymentWebhookControllerTest
{
    private const string WebhookToken = "token-do-webhook-123";

    private readonly PaymentTestContext _ctx = new();

    private PaymentWebhookController Create(string? header, string body, string configuredToken = WebhookToken)
    {
        var settings = Options.Create(new AsaasSettings { ApiKey = "$aact_hmlg_x", WebhookToken = configuredToken });
        var controller = new PaymentWebhookController(_ctx.Webhook, settings, _ctx.Logger<PaymentWebhookController>());
        var http = new DefaultHttpContext();
        http.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        http.Request.ContentType = "application/json";
        if (header != null)
            http.Request.Headers[PaymentWebhookController.TokenHeader] = header;
        controller.ControllerContext = new ControllerContext { HttpContext = http };
        return controller;
    }

    private const string ConfirmedBody = """
        {"id":"evt_1","event":"PAYMENT_CONFIRMED","dateCreated":"2026-12-08 12:00:00",
         "payment":{"id":"pay_100","status":"CONFIRMED","value":24.75,"customer":"cus_1",
                    "name":"Pagador Secreto","cpfCnpj":"52998224725","email":"pagador@exemplo.com"}}
        """;

    private void VerifyNotProcessed() =>
        _ctx.Events.Verify(e => e.TryAddAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<DateTime>()), Times.Never);

    [Fact]
    public async Task Receive_ShouldReturn401_WithoutTheToken_WithoutProcessing()
    {
        var result = await Create(null, ConfirmedBody).Receive(default);

        Assert.IsType<UnauthorizedResult>(result);
        VerifyNotProcessed();
    }

    [Theory]
    [InlineData("token-errado")]
    [InlineData("token-do-webhook-1234")]
    [InlineData("TOKEN-DO-WEBHOOK-123")]
    [InlineData("")]
    public async Task Receive_ShouldReturn401_WithAWrongToken(string token)
    {
        var result = await Create(token, ConfirmedBody).Receive(default);

        Assert.IsType<UnauthorizedResult>(result);
        VerifyNotProcessed();
    }

    [Fact]
    public async Task Receive_ShouldReturn401_WhenNoTokenIsConfigured_EvenWithAnEmptyHeader()
    {
        Assert.IsType<UnauthorizedResult>(await Create("", ConfirmedBody, configuredToken: "").Receive(default));
        Assert.IsType<UnauthorizedResult>(await Create("qualquer", ConfirmedBody, configuredToken: "").Receive(default));
        VerifyNotProcessed();
    }

    [Fact]
    public async Task Receive_ShouldReturn200_AndProcess_WithTheToken()
    {
        var purchase = _ctx.SeedTokenPurchase();
        _ctx.AsaasMock.Setup(a => a.GetPaymentAsync("pay_100", It.IsAny<CancellationToken>())).ReturnsAsync(Payment());

        var result = await Create(WebhookToken, ConfirmedBody).Receive(default);

        Assert.IsType<OkResult>(result);
        Assert.Equal(PurchasePaymentStatus.Paid, purchase.PaymentStatus);
        _ctx.Events.Verify(e => e.UpdateOutcomeAsync("evt_1", PaymentEventOutcomes.Applied), Times.Once);
        Assert.DoesNotContain("52998224725", _ctx.Logs.All);
        Assert.DoesNotContain("Pagador Secreto", _ctx.Logs.All);
        Assert.DoesNotContain("pagador@exemplo.com", _ctx.Logs.All);
    }

    [Fact]
    public async Task Receive_ShouldReturn200_ForADuplicateEvent()
    {
        _ctx.Events.Setup(e => e.TryAddAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<DateTime>()))
            .ReturnsAsync(false);

        Assert.IsType<OkResult>(await Create(WebhookToken, ConfirmedBody).Receive(default));
    }

    [Fact]
    public async Task Receive_ShouldReturn200_ForAnUnknownPayment_OrAnInvalidBody()
    {
        Assert.IsType<OkResult>(await Create(WebhookToken, ConfirmedBody).Receive(default));
        Assert.IsType<OkResult>(await Create(WebhookToken, "{ nao e json 52998224725").Receive(default));
        Assert.IsType<OkResult>(await Create(WebhookToken, "").Receive(default));

        Assert.DoesNotContain("52998224725", _ctx.Logs.All);
    }

    [Fact]
    public async Task Receive_ShouldReturn200_EvenWhenProcessingFails()
    {
        _ctx.SeedTokenPurchase();
        _ctx.AsaasMock.Setup(a => a.GetPaymentAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("falha"));

        Assert.IsType<OkResult>(await Create(WebhookToken, ConfirmedBody).Receive(default));
        _ctx.Events.Verify(e => e.UpdateOutcomeAsync("evt_1", PaymentEventOutcomes.Error), Times.Once);
    }

    [Fact]
    public void Controller_ShouldBeAnonymous_WithThePaymentsRoute()
    {
        var type = typeof(PaymentWebhookController);

        Assert.NotNull(type.GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute), true).SingleOrDefault());
        var route = Assert.IsType<RouteAttribute>(type.GetCustomAttributes(typeof(RouteAttribute), true).Single());
        Assert.Equal("webhooks/payments", route.Template);
        Assert.Equal("asaas-access-token", PaymentWebhookController.TokenHeader);
    }
}
