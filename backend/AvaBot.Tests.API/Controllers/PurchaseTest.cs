using System.Text.Json;
using FluentAssertions;
using Flurl.Http;
using AvaBot.Tests.API.Support;

namespace AvaBot.Tests.API.Controllers;

/// <summary>
/// Historico de compras (feature 031, quickstart), listado por agente e na conta; o mesmo plano e ciclo nao grava
/// nada. Feature 032: o agente nasce no Gratuito, plano pago responde 402 sem gravar compra e o pacote de tokens
/// grava uma compra pendente ate a confirmacao do Asaas. Precisa da API no ar e de um
/// usuario em appsettings.json.
/// </summary>
public class PurchaseTest : TestBase
{
    private async Task<AgentResponse> CreateAgentAsync(string planKey, string billingCycle = "monthly")
    {
        var response = await Api("agents").PostJsonAsync(new
        {
            name = $"Compra {Guid.NewGuid():N}"[..20],
            planKey,
            billingCycle
        });
        response.StatusCode.Should().Be(201);
        return (await response.GetJsonAsync<ApiResult<AgentResponse>>()).Dados!;
    }

    private async Task<PurchaseListResponse> ListByAgentAsync(long agentId, int page = 1, int pageSize = 20) =>
        (await Api($"agents/{agentId}/purchases").SetQueryParams(new { page, pageSize })
            .GetJsonAsync<ApiResult<PurchaseListResponse>>()).Dados!;

    private static async Task<ApiResult<JsonElement>> ExpectStatusAsync(Func<Task<IFlurlResponse>> action, int status)
    {
        var ex = await action.Should().ThrowAsync<FlurlHttpException>();
        ex.Which.StatusCode.Should().Be(status);
        return await ex.Which.GetResponseJsonAsync<ApiResult<JsonElement>>();
    }

    private async Task<bool> PaymentsEnabledAsync()
    {
        using var anonymous = new FlurlClient(Settings.BaseUrl);
        return (await anonymous.Request("plans").GetJsonAsync<ApiResult<PlanCatalogResponse>>()).Dados!.Payments.Enabled;
    }

    /// <summary>
    /// Feature 032: plano pago so com pagamento. O 402 do PUT do plano nao grava compra; o pacote de tokens grava uma
    /// compra pendente (pagamento ligado) ou nada (503, pagamento desligado).
    /// </summary>
    [Fact]
    public async Task PaidPlanAndTokens_ShouldOnlyRecordThePurchaseThatWasCharged()
    {
        var agent = await CreateAgentAsync("basic");

        await ExpectStatusAsync(() => Api($"agents/{agent.AgentId}/plan")
            .PutJsonAsync(new { planKey = "business", billingCycle = "monthly" }), 402);

        var enabled = await PaymentsEnabledAsync();
        var buy = () => Api($"agents/{agent.AgentId}/token-packs")
            .PostJsonAsync(new { tokens = 5_000_000, payment = new { method = "pix", cpfCnpj = "52998224725" } });
        if (enabled)
            (await buy()).StatusCode.Should().Be(201);
        else
            await ExpectStatusAsync(buy, 503);

        var list = await ListByAgentAsync(agent.AgentId);

        if (!enabled)
        {
            list.Total.Should().Be(0);
            return;
        }

        var tokens = list.Items.Should().ContainSingle().Subject;
        tokens.Type.Should().Be("token_pack");
        tokens.Tokens.Should().Be(5_000_000);
        tokens.Amount.Should().Be(24.75m);
        tokens.Currency.Should().Be("BRL");
        tokens.PaymentStatus.Should().Be("pending");
        tokens.FromPlan.Should().BeNull();
        tokens.CreatedBy.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task SamePlanAndCycle_ShouldNotRecordAPurchase()
    {
        var agent = await CreateAgentAsync("free");

        (await Api($"agents/{agent.AgentId}/plan").PutJsonAsync(new { planKey = "free", billingCycle = "monthly" }))
            .StatusCode.Should().Be(200);

        var list = await ListByAgentAsync(agent.AgentId);
        list.Total.Should().Be(0);
        list.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task ListMine_ShouldFilterByAgent()
    {
        var agent = await CreateAgentAsync("free");

        var filtered = (await Api("me/purchases").SetQueryParams(new { agentId = agent.AgentId })
            .GetJsonAsync<ApiResult<PurchaseListResponse>>()).Dados!;

        filtered.Items.Should().OnlyContain(i => i.AgentId == agent.AgentId);
        filtered.Total.Should().Be(filtered.Items.Count);
    }

    [Fact]
    public async Task ListMine_ShouldReturnAnEmptyList_ForAnUnknownAgent()
    {
        var response = await Api("me/purchases").SetQueryParams(new { agentId = 999_999_999 }).GetAsync();

        response.StatusCode.Should().Be(200);
        var list = (await response.GetJsonAsync<ApiResult<PurchaseListResponse>>()).Dados!;
        list.Total.Should().Be(0);
        list.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task ListByAgent_ShouldReturnNotFound_ForAnUnknownAgent()
    {
        var body = await ExpectStatusAsync(() => Api("agents/999999999/purchases").GetAsync(), 404);

        body.Sucesso.Should().BeFalse();
        body.Mensagem.Should().Be("Agente nao encontrado");
    }

    [Fact]
    public async Task ListByAgent_ShouldClampThePageSize()
    {
        var agent = await CreateAgentAsync("basic");

        var list = await ListByAgentAsync(agent.AgentId, page: 0, pageSize: 500);

        list.Page.Should().Be(1);
        list.PageSize.Should().Be(50);
    }
}

public class PurchaseListResponse
{
    public List<PurchaseResponse> Items { get; set; } = new();
    public int Page { get; set; }
    public int PageSize { get; set; }
    public int Total { get; set; }
}

public class PurchaseResponse
{
    public long AgentPurchaseId { get; set; }
    public long AgentId { get; set; }
    public string AgentName { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public string? FromPlan { get; set; }
    public string? ToPlan { get; set; }
    public string? BillingCycle { get; set; }
    public long? Tokens { get; set; }
    public decimal? Amount { get; set; }
    public string Currency { get; set; } = string.Empty;
    public string PaymentStatus { get; set; } = string.Empty;
    public string? PaymentMethod { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
}
