using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Xunit;
using AvaBot.API.Filters;
using AvaBot.Application.Services.Plans;
using AvaBot.DTO;
using AvaBot.DTO.Settings;

namespace AvaBot.Tests.API.Filters;

public class PlanFeatureExceptionFilterTest
{
    private static ExceptionContext Context(Exception ex) =>
        new(new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor()), new List<IFilterMetadata>())
        {
            Exception = ex
        };

    [Fact]
    public void OnException_ShouldReturn403WithTheCodeAndTheMinimumPlan_WhenTheFeatureIsOutOfThePlan()
    {
        var catalog = PlansSettings.CreateDefault();
        var context = Context(new PlanFeatureUnavailableException(PlanFeature.Telegram, catalog.Find(PlanKeys.Basic)!, catalog.MinimumPlanFor(PlanFeature.Telegram)));

        new PlanFeatureExceptionFilter().OnException(context);

        Assert.True(context.ExceptionHandled);
        var result = Assert.IsType<ObjectResult>(context.Result);
        Assert.Equal(403, result.StatusCode);
        var body = Assert.IsType<Result<PlanFeatureUnavailableInfo>>(result.Value);
        Assert.False(body.Sucesso);
        Assert.Equal("O plano Basic não inclui o Telegram. Disponível a partir do plano Pro.", body.Mensagem);
        Assert.Equal(new[] { "plan_feature_unavailable" }, body.Erros);
        Assert.Equal("telegram", body.Dados!.Feature);
        Assert.Equal("basic", body.Dados.CurrentPlan);
        Assert.Equal("pro", body.Dados.RequiredPlan);
    }

    [Fact]
    public void OnException_ShouldIgnoreOtherExceptions()
    {
        var context = Context(new InvalidOperationException("outro"));

        new PlanFeatureExceptionFilter().OnException(context);

        Assert.False(context.ExceptionHandled);
        Assert.Null(context.Result);
    }
}
