using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;
using AvaBot.API.Controllers;
using AvaBot.API.Filters;
using AvaBot.DTO;

namespace AvaBot.Tests.API.Filters;

/// <summary>
/// Feature 032 (T033): erro de model binding nas rotas com cartao ou CPF/CNPJ responde 400 com mensagem fixa, sem os
/// erros do ModelState; nas demais rotas o comportamento padrao continua.
/// </summary>
public class SensitivePayloadAttributeTest
{
    private static ActionContext Context(bool sensitive)
    {
        var descriptor = new ActionDescriptor { EndpointMetadata = sensitive ? new object[] { new SensitivePayloadAttribute() } : Array.Empty<object>() };
        var context = new ActionContext(new DefaultHttpContext(), new RouteData(), descriptor, new ModelStateDictionary());
        context.ModelState.AddModelError("payment.creditCard.number", "The JSON value '5162306219378829' could not be converted.");
        return context;
    }

    private static readonly Func<ActionContext, IActionResult> Inner = c => new BadRequestObjectResult(new ValidationProblemDetails(c.ModelState));

    [Fact]
    public void WrapFactory_ShouldReturnAFixedMessage_OnSensitiveRoutes()
    {
        var result = Assert.IsType<BadRequestObjectResult>(SensitivePayloadAttribute.WrapFactory(Inner)(Context(sensitive: true)));

        var body = Assert.IsType<Result<object>>(result.Value);
        Assert.Equal(SensitivePayloadAttribute.InvalidPayloadMessage, body.Mensagem);
        var json = System.Text.Json.JsonSerializer.Serialize(body);
        Assert.DoesNotContain("5162306219378829", json);
        Assert.DoesNotContain("creditCard", json);
    }

    [Fact]
    public void WrapFactory_ShouldKeepTheDefault_OnOtherRoutes()
    {
        var result = Assert.IsType<BadRequestObjectResult>(SensitivePayloadAttribute.WrapFactory(Inner)(Context(sensitive: false)));

        Assert.IsType<ValidationProblemDetails>(result.Value);
    }

    [Theory]
    [InlineData(typeof(PlanController), nameof(PlanController.BuyTokenPack))]
    [InlineData(typeof(PaymentController), nameof(PaymentController.StartSubscription))]
    [InlineData(typeof(PaymentController), nameof(PaymentController.UpdateSubscriptionCard))]
    [InlineData(typeof(PaymentController), nameof(PaymentController.UpdateBillingProfile))]
    public void RoutesWithCardOrDocument_ShouldBeMarked(Type controller, string action)
    {
        var method = controller.GetMethod(action)!;
        var marked = method.GetCustomAttributes(typeof(SensitivePayloadAttribute), true).Any()
            || controller.GetCustomAttributes(typeof(SensitivePayloadAttribute), true).Any();

        Assert.True(marked, $"{controller.Name}.{action} deveria ter [SensitivePayload].");
    }
}
