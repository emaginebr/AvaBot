using System.Text.Json;
using FluentAssertions;
using Flurl.Http;
using AvaBot.Tests.API.Support;

namespace AvaBot.Tests.API.Controllers;

/// <summary>
/// Historico de compras (feature 031, quickstart): trocar o plano e comprar tokens gravam uma compra cada,
/// listada por agente e na conta; o mesmo plano e ciclo nao grava nada. Precisa da API no ar e de um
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

    [Fact]
    public async Task PlanChangesAndTokens_ShouldBeListedByAgent_MostRecentFirst()
    {
        var agent = await CreateAgentAsync("basic");

        (await Api($"agents/{agent.AgentId}/plan").PutJsonAsync(new { planKey = "business", billingCycle = "monthly" }))
            .StatusCode.Should().Be(200);
        (await Api($"agents/{agent.AgentId}/plan").PutJsonAsync(new { planKey = "business", billingCycle = "annual" }))
            .StatusCode.Should().Be(200);
        (await Api($"agents/{agent.AgentId}/token-packs").PostJsonAsync(new { tokens = 5_000_000 }))
            .StatusCode.Should().Be(200);

        var list = await ListByAgentAsync(agent.AgentId);

        list.Total.Should().Be(3);
        list.Page.Should().Be(1);
        list.PageSize.Should().Be(20);
        list.Items.Select(i => i.Type).Should().Equal("token_pack", "cycle_change", "upgrade");
        list.Items.Should().OnlyContain(i => i.AgentId == agent.AgentId && i.AgentName == agent.Name);
        list.Items.Should().OnlyContain(i => i.PaymentStatus == "not_charged" && i.Currency == "BRL");

        var tokens = list.Items[0];
        tokens.Tokens.Should().Be(5_000_000);
        tokens.Amount.Should().BeNull();
        tokens.FromPlan.Should().BeNull();
        tokens.BillingCycle.Should().BeNull();

        var cycle = list.Items[1];
        cycle.FromPlan.Should().Be("Business");
        cycle.ToPlan.Should().Be("Business");
        cycle.BillingCycle.Should().Be("annual");
        cycle.Amount.Should().Be(9504m);

        var upgrade = list.Items[2];
        upgrade.FromPlan.Should().Be("Basic");
        upgrade.ToPlan.Should().Be("Business");
        upgrade.BillingCycle.Should().Be("monthly");
        upgrade.Amount.Should().Be(990m);
        upgrade.CreatedBy.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Downgrade_ShouldBeRecorded_AfterConfirmation()
    {
        var agent = await CreateAgentAsync("max");

        await ExpectStatusAsync(() => Api($"agents/{agent.AgentId}/plan")
            .PutJsonAsync(new { planKey = "free", billingCycle = "monthly", confirm = false }), 409);
        (await ListByAgentAsync(agent.AgentId)).Total.Should().Be(0);

        await Api($"agents/{agent.AgentId}/plan").PutJsonAsync(new { planKey = "free", billingCycle = "monthly", confirm = true });

        var item = (await ListByAgentAsync(agent.AgentId)).Items.Should().ContainSingle().Subject;
        item.Type.Should().Be("downgrade");
        item.ToPlan.Should().Be("Gratuito");
        item.Amount.Should().Be(0m);
    }

    [Fact]
    public async Task SamePlanAndCycle_ShouldNotRecordAPurchase()
    {
        var agent = await CreateAgentAsync("pro");

        (await Api($"agents/{agent.AgentId}/plan").PutJsonAsync(new { planKey = "pro", billingCycle = "monthly" }))
            .StatusCode.Should().Be(200);

        var list = await ListByAgentAsync(agent.AgentId);
        list.Total.Should().Be(0);
        list.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task ListMine_ShouldIncludeTheAgentPurchases_AndFilterByAgent()
    {
        var agent = await CreateAgentAsync("basic");
        await Api($"agents/{agent.AgentId}/plan").PutJsonAsync(new { planKey = "pro", billingCycle = "monthly" });

        var all = (await Api("me/purchases").SetQueryParams(new { pageSize = 50 })
            .GetJsonAsync<ApiResult<PurchaseListResponse>>()).Dados!;
        all.Items.Should().Contain(i => i.AgentId == agent.AgentId && i.Type == "upgrade" && i.AgentName == agent.Name);

        var filtered = (await Api("me/purchases").SetQueryParams(new { agentId = agent.AgentId })
            .GetJsonAsync<ApiResult<PurchaseListResponse>>()).Dados!;
        filtered.Total.Should().Be(1);
        filtered.Items.Should().OnlyContain(i => i.AgentId == agent.AgentId);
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
    public string? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
}
