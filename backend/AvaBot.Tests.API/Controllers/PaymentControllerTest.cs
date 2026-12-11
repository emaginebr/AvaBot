using System.Text.Json;
using FluentAssertions;
using Flurl.Http;
using AvaBot.Tests.API.Support;

namespace AvaBot.Tests.API.Controllers;

/// <summary>
/// Pagamentos pelo Asaas (feature 032, contracts/api.md): assinatura do plano, situacao da compra, dados do pagador e
/// webhook. Com o pagamento desligado (sem chave do Asaas na API) as rotas de cobranca respondem 503; o webhook sem o
/// token responde 401. Precisa da API no ar e de um usuario em appsettings.json.
/// </summary>
public class PaymentControllerTest : TestBase
{
    private async Task<AgentResponse> CreateAgentAsync()
    {
        var response = await Api("agents").PostJsonAsync(new { name = $"Pgto {Guid.NewGuid():N}"[..20], planKey = "free", billingCycle = "monthly" });
        response.StatusCode.Should().Be(201);
        return (await response.GetJsonAsync<ApiResult<AgentResponse>>()).Dados!;
    }

    private async Task<bool> PaymentsEnabledAsync()
    {
        using var anonymous = new FlurlClient(Settings.BaseUrl);
        return (await anonymous.Request("plans").GetJsonAsync<ApiResult<PlanCatalogResponse>>()).Dados!.Payments.Enabled;
    }

    private static async Task<(int Status, string Raw)> SendAsync(Func<Task<IFlurlResponse>> action)
    {
        try
        {
            var response = await action();
            return (response.StatusCode, await response.GetStringAsync());
        }
        catch (FlurlHttpException ex)
        {
            return (ex.StatusCode ?? 0, await ex.GetResponseStringAsync() ?? string.Empty);
        }
    }

    private static object Card(string number = "5162306219378829") => new
    {
        method = "credit_card",
        creditCard = new { holderName = "Titular Teste", number, expiryMonth = "05", expiryYear = "2028", ccv = "318" },
        creditCardHolder = new
        {
            name = "Titular Teste", email = "titular@exemplo.com", cpfCnpj = "52998224725",
            postalCode = "01310100", addressNumber = "100", phone = "11999999999"
        }
    };

    // ---------- Pagamento desligado ----------

    [Fact]
    public async Task PaymentRoutes_ShouldReturn503_WhenPaymentIsDisabled()
    {
        if (await PaymentsEnabledAsync())
            return; // So vale para a API sem chave do Asaas.
        var agent = await CreateAgentAsync();

        var calls = new Func<Task<IFlurlResponse>>[]
        {
            () => Api($"agents/{agent.AgentId}/subscription")
                .PostJsonAsync(new { planKey = "business", billingCycle = "monthly", payment = new { method = "pix", cpfCnpj = "52998224725" } }),
            () => Api($"agents/{agent.AgentId}/token-packs")
                .PostJsonAsync(new { tokens = 5_000_000, payment = new { method = "pix", cpfCnpj = "52998224725" } })
        };

        foreach (var call in calls)
        {
            var (status, raw) = await SendAsync(call);
            status.Should().Be(503);
            raw.Should().Contain("payment_unavailable");
        }
    }

    [Fact]
    public async Task Catalog_ShouldSayWhetherPaymentIsEnabled()
    {
        using var anonymous = new FlurlClient(Settings.BaseUrl);

        var json = await anonymous.Request("plans").GetJsonAsync<JsonElement>();

        json.GetProperty("dados").GetProperty("payments").TryGetProperty("enabled", out _).Should().BeTrue();
    }

    // ---------- Assinatura ----------

    [Fact]
    public async Task GetSubscription_ShouldReturnNone_ForANewAgent()
    {
        var agent = await CreateAgentAsync();

        var json = await Api($"agents/{agent.AgentId}/subscription").GetJsonAsync<ApiResult<JsonElement>>();

        json.Sucesso.Should().BeTrue();
        json.Dados.GetProperty("status").GetString().Should().Be("none");
    }

    [Fact]
    public async Task CancelSubscription_ShouldReturnBadRequest_WithoutSubscription_OrUnavailable()
    {
        var agent = await CreateAgentAsync();

        var (status, _) = await SendAsync(() => Api($"agents/{agent.AgentId}/subscription").DeleteAsync());

        status.Should().BeOneOf(400, 503);
    }

    [Fact]
    public async Task StartSubscription_ShouldRefuseTheFreePlan_WithAFixedMessage()
    {
        var agent = await CreateAgentAsync();

        var (status, raw) = await SendAsync(() => Api($"agents/{agent.AgentId}/subscription")
            .PostJsonAsync(new { planKey = "free", billingCycle = "monthly", payment = new { method = "pix" } }));

        status.Should().Be(400);
        raw.Should().Contain("Escolha um plano pago.");
    }

    [Fact]
    public async Task StartSubscription_ShouldNotEchoAnInvalidCard()
    {
        var agent = await CreateAgentAsync();

        var (status, raw) = await SendAsync(() => Api($"agents/{agent.AgentId}/subscription")
            .PostJsonAsync(new { planKey = "business", billingCycle = "monthly", payment = Card("5162306219378820") }));

        status.Should().Be(400);
        raw.Should().NotContain("5162306219378820").And.NotContain("318").And.NotContain("2028");
    }

    [Fact]
    public async Task SensitiveRoutes_ShouldAnswerAFixedMessage_ForAnUnreadableBody()
    {
        var agent = await CreateAgentAsync();

        var (status, raw) = await SendAsync(() => Api($"agents/{agent.AgentId}/subscription/card")
            .WithHeader("Content-Type", "application/json")
            .PutStringAsync("""{"creditCard":{"number":5162306219378829,"ccv":[318]}}"""));

        status.Should().Be(400);
        raw.Should().NotContain("5162306219378829").And.NotContain("318");
    }

    // ---------- Compras ----------

    [Fact]
    public async Task GetPayment_ShouldReturnNotFound_ForAnUnknownPurchase()
    {
        var (status, _) = await SendAsync(() => Api("purchases/999999999/payment").GetAsync());

        status.Should().Be(404);
    }

    // ---------- Dados do pagador ----------

    [Fact]
    public async Task BillingProfile_ShouldRefuseAnInvalidDocument_WithoutEchoingIt()
    {
        var (status, raw) = await SendAsync(() => Api("me/billing-profile").PutJsonAsync(new { cpfCnpj = "52998224700" }));

        status.Should().Be(400);
        raw.Should().Contain("Informe um CPF ou CNPJ válido.").And.NotContain("52998224700");
    }

    [Fact]
    public async Task BillingProfile_ShouldBeMasked()
    {
        var json = await Api("me/billing-profile").GetJsonAsync<ApiResult<JsonElement>>();

        json.Sucesso.Should().BeTrue();
        var cpf = json.Dados.GetProperty("cpfCnpj");
        if (cpf.ValueKind == JsonValueKind.String)
            cpf.GetString().Should().Contain("*");
    }

    // ---------- Webhook ----------

    [Fact]
    public async Task Webhook_ShouldReturn401_WithoutTheToken()
    {
        using var anonymous = new FlurlClient(Settings.BaseUrl);

        var (status, _) = await SendAsync(() => anonymous.Request("webhooks/payments")
            .PostJsonAsync(new { id = "evt_teste", @event = "PAYMENT_CONFIRMED", payment = new { id = "pay_inexistente" } }));

        status.Should().Be(401);
    }

    [Fact]
    public async Task Webhook_ShouldReturn401_WithAWrongToken()
    {
        using var anonymous = new FlurlClient(Settings.BaseUrl);

        var (status, _) = await SendAsync(() => anonymous.Request("webhooks/payments")
            .WithHeader("asaas-access-token", $"errado-{Guid.NewGuid():N}")
            .PostJsonAsync(new { id = "evt_teste", @event = "PAYMENT_CONFIRMED", payment = new { id = "pay_inexistente" } }));

        status.Should().Be(401);
    }

    [Fact]
    public async Task Webhook_OldProviderRoute_ShouldNotExist()
    {
        using var anonymous = new FlurlClient(Settings.BaseUrl);

        var (status, _) = await SendAsync(() => anonymous.Request("webhooks/asaas")
            .PostJsonAsync(new { id = "evt_teste", @event = "PAYMENT_CONFIRMED", payment = new { id = "pay_inexistente" } }));

        status.Should().Be(404);
    }

    // ---------- PDF do boleto (feature 038) ----------

    [Fact]
    public async Task DownloadBoleto_ShouldReturn404_ForAnUnknownPurchase()
    {
        var (status, raw) = await SendAsync(() => Api($"purchases/{long.MaxValue - 1}/boleto").GetAsync());

        status.Should().Be(404);
        raw.Should().NotContainEquivalentOf("asaas");
    }

    [Fact]
    public async Task DownloadBoleto_ShouldRequireLogin()
    {
        using var anonymous = new FlurlClient(Settings.BaseUrl);

        var (status, _) = await SendAsync(() => anonymous.Request("purchases/1/boleto").GetAsync());

        status.Should().Be(401);
    }

    [Fact]
    public async Task PaymentRoutes_ShouldRequireLogin()
    {
        using var anonymous = new FlurlClient(Settings.BaseUrl);

        var (status, _) = await SendAsync(() => anonymous.Request("me/billing-profile").GetAsync());

        status.Should().Be(401);
    }
}
