using System.Text.Json;
using FluentAssertions;
using Flurl.Http;
using AvaBot.Tests.API.Support;

namespace AvaBot.Tests.API.Controllers;

/// <summary>
/// Tokens de acesso MCP do agente e registro de uso (feature 029, contracts/api.md): GET/POST
/// agents/{id}/mcp-tokens, DELETE agents/{id}/mcp-tokens/{tokenId} e GET agents/{id}/mcp-logs. Cria agentes
/// pelo painel e revoga os tokens criados no Dispose. Precisa da API no ar e de um usuario em appsettings.json.
/// </summary>
public class AgentMcpTokenControllerTest : TestBase
{
    private const string PlanErrorCode = "plan_feature_unavailable";

    private readonly List<(long AgentId, long TokenId)> _tokens = new();

    public override async Task DisposeAsync()
    {
        foreach (var (agentId, tokenId) in _tokens)
        {
            try { await Api($"agents/{agentId}/mcp-tokens/{tokenId}").DeleteAsync(); } catch { /* ja revogado */ }
        }
        await base.DisposeAsync();
    }

    private Task<AgentResponse> CreateAgentAsync(string planKey = "business") => McpTokenApi.CreateAgentAsync(Api, planKey);

    private async Task<McpTokenCreatedResponse> CreateTokenAsync(long agentId, string name = "Teste de API")
    {
        var created = await McpTokenApi.CreateTokenAsync(Api, agentId, name);
        _tokens.Add((agentId, created.AgentMcpTokenId));
        return created;
    }

    private static async Task<ApiResult<object>> ExpectStatusAsync(Func<Task<IFlurlResponse>> action, int status)
    {
        var ex = await action.Should().ThrowAsync<FlurlHttpException>();
        ex.Which.StatusCode.Should().Be(status);
        return await ex.Which.GetResponseJsonAsync<ApiResult<object>>();
    }

    // ---------- Criar ----------

    [Fact]
    public async Task Create_ShouldReturn201_WithTheTokenOnce_AndTheServerUrl()
    {
        var agent = await CreateAgentAsync();

        var response = await Api($"agents/{agent.AgentId}/mcp-tokens").PostJsonAsync(new { name = "Claude do teste" });

        response.StatusCode.Should().Be(201);
        var body = await response.GetJsonAsync<ApiResult<McpTokenCreatedResponse>>();
        body.Sucesso.Should().BeTrue();
        var created = body.Dados!;
        _tokens.Add((agent.AgentId, created.AgentMcpTokenId));

        created.Token.Should().StartWith("avabot_agt_").And.HaveLength(54);
        created.TokenPrefix.Should().Be(created.Token.Substring("avabot_agt_".Length, 8));
        created.Name.Should().Be("Claude do teste");
        created.Status.Should().Be("active");
        created.ServerUrl.Should().EndWith("/mcp");
        created.LastUsedAt.Should().BeNull();
        created.RevokedAt.Should().BeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Create_ShouldReturn400_ForAnEmptyName(string name)
    {
        var agent = await CreateAgentAsync();

        var body = await ExpectStatusAsync(() => Api($"agents/{agent.AgentId}/mcp-tokens").PostJsonAsync(new { name }), 400);

        body.Mensagem.Should().Be("Informe um nome de até 100 caracteres.");
    }

    [Fact]
    public async Task Create_ShouldReturn400_ForANameLongerThan100()
    {
        var agent = await CreateAgentAsync();

        var body = await ExpectStatusAsync(() => Api($"agents/{agent.AgentId}/mcp-tokens").PostJsonAsync(new { name = new string('a', 101) }), 400);

        body.Mensagem.Should().Be("Informe um nome de até 100 caracteres.");
    }

    [Fact]
    public async Task Create_ShouldReturn400_AfterTenActiveTokens()
    {
        var agent = await CreateAgentAsync();
        for (var i = 1; i <= 10; i++)
            await CreateTokenAsync(agent.AgentId, $"Token {i}");

        var body = await ExpectStatusAsync(() => Api($"agents/{agent.AgentId}/mcp-tokens").PostJsonAsync(new { name = "Decimo primeiro" }), 400);

        body.Mensagem.Should().Be("Limite de 10 tokens ativos por agente.");
    }

    [Fact]
    public async Task Create_ShouldReturn403_WhenThePlanHasNoMcp()
    {
        var agent = await CreateAgentAsync("basic");

        var body = await ExpectStatusAsync(() => Api($"agents/{agent.AgentId}/mcp-tokens").PostJsonAsync(new { name = "Sem plano" }), 403);

        body.Erros.Should().Contain(PlanErrorCode);
        body.Mensagem.Should().Be("O plano Basic não inclui o MCP. Disponível a partir do plano Business.");
    }

    [Fact]
    public async Task Create_ShouldReturn404_ForAnUnknownAgent()
    {
        await ExpectStatusAsync(() => Api("agents/999999999/mcp-tokens").PostJsonAsync(new { name = "x" }), 404);
    }

    // ---------- Listar ----------

    [Fact]
    public async Task List_ShouldShowActiveFirst_WithTheCounter_AndNeverTheValue()
    {
        var agent = await CreateAgentAsync();
        var first = await CreateTokenAsync(agent.AgentId, "Primeiro");
        var second = await CreateTokenAsync(agent.AgentId, "Segundo");
        await Api($"agents/{agent.AgentId}/mcp-tokens/{first.AgentMcpTokenId}").DeleteAsync();

        var raw = await Api($"agents/{agent.AgentId}/mcp-tokens").GetStringAsync();
        var list = JsonSerializer.Deserialize<ApiResult<McpTokenListResponse>>(raw, new JsonSerializerOptions(JsonSerializerDefaults.Web))!.Dados!;

        list.ActiveCount.Should().Be(1);
        list.MaxActive.Should().Be(10);
        list.Tokens.Select(t => t.AgentMcpTokenId).Should().ContainInOrder(second.AgentMcpTokenId, first.AgentMcpTokenId);
        list.Tokens.Single(t => t.AgentMcpTokenId == first.AgentMcpTokenId).Status.Should().Be("revoked");
        raw.Should().NotContain(first.Token).And.NotContain(second.Token).And.NotContain("tokenHash");
    }

    [Fact]
    public async Task List_ShouldReturn403_WhenThePlanHasNoMcp()
    {
        var agent = await CreateAgentAsync("pro");

        var body = await ExpectStatusAsync(() => Api($"agents/{agent.AgentId}/mcp-tokens").GetAsync(), 403);

        body.Erros.Should().Contain(PlanErrorCode);
    }

    [Fact]
    public async Task List_ShouldReturn401_WithoutJwt()
    {
        var agent = await CreateAgentAsync();
        using var anonymous = new FlurlClient(Settings.BaseUrl);

        var ex = await ((Func<Task<IFlurlResponse>>)(() => anonymous.Request($"agents/{agent.AgentId}/mcp-tokens").GetAsync()))
            .Should().ThrowAsync<FlurlHttpException>();

        ex.Which.StatusCode.Should().Be(401);
    }

    // ---------- Revogar ----------

    [Fact]
    public async Task Revoke_ShouldReturn200_AndBeIdempotent()
    {
        var agent = await CreateAgentAsync();
        var created = await CreateTokenAsync(agent.AgentId);

        var first = await Api($"agents/{agent.AgentId}/mcp-tokens/{created.AgentMcpTokenId}").DeleteAsync();
        var revoked = (await first.GetJsonAsync<ApiResult<McpTokenResponse>>()).Dados!;
        var second = await Api($"agents/{agent.AgentId}/mcp-tokens/{created.AgentMcpTokenId}").DeleteAsync();

        first.StatusCode.Should().Be(200);
        revoked.Status.Should().Be("revoked");
        revoked.RevokedAt.Should().NotBeNull();
        second.StatusCode.Should().Be(200);
        (await second.GetJsonAsync<ApiResult<McpTokenResponse>>()).Dados!.RevokedAt.Should().Be(revoked.RevokedAt);
    }

    [Fact]
    public async Task Revoke_ShouldReturn404_ForATokenOfAnotherAgent()
    {
        var agentA = await CreateAgentAsync();
        var agentB = await CreateAgentAsync();
        var tokenOfB = await CreateTokenAsync(agentB.AgentId);

        var body = await ExpectStatusAsync(() => Api($"agents/{agentA.AgentId}/mcp-tokens/{tokenOfB.AgentMcpTokenId}").DeleteAsync(), 404);

        body.Mensagem.Should().Be("Token não encontrado.");
        var list = (await Api($"agents/{agentB.AgentId}/mcp-tokens").GetJsonAsync<ApiResult<McpTokenListResponse>>()).Dados!;
        list.Tokens.Single(t => t.AgentMcpTokenId == tokenOfB.AgentMcpTokenId).Status.Should().Be("active");
    }

    [Fact]
    public async Task Revoke_ShouldStillWork_AfterThePlanLosesMcp()
    {
        var agent = await CreateAgentAsync("max");
        var created = await CreateTokenAsync(agent.AgentId);
        await Api($"agents/{agent.AgentId}/plan").PutJsonAsync(new { planKey = "basic", billingCycle = "monthly", confirm = true });

        var response = await Api($"agents/{agent.AgentId}/mcp-tokens/{created.AgentMcpTokenId}").DeleteAsync();

        response.StatusCode.Should().Be(200);
    }

    // ---------- Esquemas separados ----------

    [Fact]
    public async Task PanelRoutes_ShouldRejectTheAgentToken_AsBearer()
    {
        var agent = await CreateAgentAsync();
        var created = await CreateTokenAsync(agent.AgentId);
        using var withToken = new FlurlClient(Settings.BaseUrl).WithHeader("Authorization", $"Bearer {created.Token}");

        var ex = await ((Func<Task<IFlurlResponse>>)(() => withToken.Request($"agents/{agent.AgentId}/mcp-tokens").GetAsync()))
            .Should().ThrowAsync<FlurlHttpException>();

        ex.Which.StatusCode.Should().Be(401);
    }

    // ---------- Registro de uso ----------

    [Fact]
    public async Task Logs_ShouldReturnAnEmptyPage_ForANewAgent()
    {
        var agent = await CreateAgentAsync();

        var page = (await Api($"agents/{agent.AgentId}/mcp-logs").SetQueryParams(new { page = 1, pageSize = 20 })
            .GetJsonAsync<ApiResult<McpLogPageResponse>>()).Dados!;

        page.Items.Should().BeEmpty();
        page.Total.Should().Be(0);
        page.Page.Should().Be(1);
        page.PageSize.Should().Be(20);
    }

    [Fact]
    public async Task Logs_ShouldReturn403_WhenThePlanHasNoMcp()
    {
        var agent = await CreateAgentAsync("basic");

        var body = await ExpectStatusAsync(() => Api($"agents/{agent.AgentId}/mcp-logs").GetAsync(), 403);

        body.Erros.Should().Contain(PlanErrorCode);
    }
}

/// <summary>Atalhos compartilhados pelos testes do MCP por agente (feature 029).</summary>
public static class McpTokenApi
{
    public static async Task<AgentResponse> CreateAgentAsync(Func<string, IFlurlRequest> api, string planKey = "business")
    {
        var response = await api("agents").PostJsonAsync(new
        {
            name = $"MCP {planKey} {Guid.NewGuid():N}"[..24],
            planKey,
            billingCycle = "monthly"
        });
        return (await response.GetJsonAsync<ApiResult<AgentResponse>>()).Dados!;
    }

    public static async Task<McpTokenCreatedResponse> CreateTokenAsync(Func<string, IFlurlRequest> api, long agentId, string name)
    {
        var response = await api($"agents/{agentId}/mcp-tokens").PostJsonAsync(new { name });
        return (await response.GetJsonAsync<ApiResult<McpTokenCreatedResponse>>()).Dados!;
    }
}

public class McpTokenResponse
{
    public long AgentMcpTokenId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string TokenPrefix { get; set; } = string.Empty;
    public string? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? LastUsedAt { get; set; }
    public string Status { get; set; } = string.Empty;
    public DateTime? RevokedAt { get; set; }
}

public class McpTokenCreatedResponse : McpTokenResponse
{
    public string Token { get; set; } = string.Empty;
    public string ServerUrl { get; set; } = string.Empty;
}

public class McpTokenListResponse
{
    public List<McpTokenResponse> Tokens { get; set; } = new();
    public int ActiveCount { get; set; }
    public int MaxActive { get; set; }
}

public class McpLogResponse
{
    public string FunctionName { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
    public string? Author { get; set; }
    public bool Success { get; set; }
    public string? ErrorMessage { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class McpLogPageResponse
{
    public List<McpLogResponse> Items { get; set; } = new();
    public int Page { get; set; }
    public int PageSize { get; set; }
    public int Total { get; set; }
}
