using System.Text.Json;
using FluentAssertions;
using Flurl.Http;
using AvaBot.Tests.API.Support;

namespace AvaBot.Tests.API.Controllers;

/// <summary>Resumo de consumo de tokens do dashboard (feature 026, contracts/api.md).</summary>
public class UsageControllerTest : TestBase
{
    [Theory]
    [InlineData(7)]
    [InlineData(14)]
    [InlineData(30)]
    public async Task Summary_ShouldReturnTheContractShape(int days)
    {
        var response = await Api("usage/summary").SetQueryParam("days", days).GetAsync();

        response.StatusCode.Should().Be(200);
        var json = await response.GetJsonAsync<JsonElement>();
        json.GetProperty("sucesso").GetBoolean().Should().BeTrue();

        var data = json.GetProperty("dados");
        data.GetProperty("days").GetInt32().Should().Be(days);
        data.GetProperty("daily").GetArrayLength().Should().Be(days);
        data.GetProperty("total").GetProperty("totalTokens").GetInt64().Should().BeGreaterThanOrEqualTo(0);
        data.GetProperty("byAgent").ValueKind.Should().Be(JsonValueKind.Array);
        data.GetProperty("byType").ValueKind.Should().Be(JsonValueKind.Array);
        data.TryGetProperty("changeRatio", out _).Should().BeTrue();

        var total = data.GetProperty("total");
        total.GetProperty("totalTokens").GetInt64().Should().Be(
            total.GetProperty("inputTokens").GetInt64() + total.GetProperty("outputTokens").GetInt64());
    }

    [Fact]
    public async Task Summary_ShouldReturnBadRequest_ForAPeriodOutsideTheToggle()
    {
        var action = () => Api("usage/summary").SetQueryParam("days", 10).GetAsync();

        var ex = await action.Should().ThrowAsync<FlurlHttpException>();
        ex.Which.StatusCode.Should().Be(400);
        var body = await ex.Which.GetResponseJsonAsync<ApiResult<object>>();
        body.Mensagem.Should().Be("Período inválido. Use 7, 14 ou 30 dias.");
    }

    [Fact]
    public async Task Summary_ShouldReturnUnauthorized_WithoutJwt()
    {
        using var anonymous = new FlurlClient(Settings.BaseUrl);
        var action = () => anonymous.Request("usage/summary").SetQueryParam("days", 7).GetAsync();

        var ex = await action.Should().ThrowAsync<FlurlHttpException>();
        ex.Which.StatusCode.Should().Be(401);
    }
}
