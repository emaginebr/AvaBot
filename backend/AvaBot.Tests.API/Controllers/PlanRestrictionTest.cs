using System.Text.Json;
using FluentAssertions;
using Flurl.Http;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using AvaBot.Tests.API.Support;

namespace AvaBot.Tests.API.Controllers;

/// <summary>
/// Regras do plano em todos os pontos de entrada (feature 028, US2, contracts/api.md): com um agente
/// Basic, Telegram, WhatsApp, Power BI e MCP respondem 403 plan_feature_unavailable (ou erro de
/// ferramenta no MCP). O MCP e por agente (feature 029): os tokens criados sao revogados no Dispose.
/// </summary>
public class PlanRestrictionTest : TestBase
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

    private async Task<AgentResponse> CreateAgentAsync(string planKey)
    {
        var response = await Api("agents").PostJsonAsync(new
        {
            name = $"Restrito {Guid.NewGuid():N}"[..20],
            planKey,
            billingCycle = "monthly"
        });
        return (await response.GetJsonAsync<ApiResult<AgentResponse>>()).Dados!;
    }

    /// <summary>Confere o 403 com o envelope Result, o codigo e o plano minimo em dados.</summary>
    private static async Task<ApiResult<PlanFeatureUnavailableResponse>> ExpectPlanRefusalAsync(
        Func<Task<IFlurlResponse>> action, string feature, string currentPlan, string? requiredPlan)
    {
        var ex = await action.Should().ThrowAsync<FlurlHttpException>();
        ex.Which.StatusCode.Should().Be(403);
        var body = await ex.Which.GetResponseJsonAsync<ApiResult<PlanFeatureUnavailableResponse>>();
        body.Sucesso.Should().BeFalse();
        body.Erros.Should().Contain(PlanErrorCode);
        body.Dados!.Feature.Should().Be(feature);
        body.Dados.CurrentPlan.Should().Be(currentPlan);
        body.Dados.RequiredPlan.Should().Be(requiredPlan);
        return body;
    }

    // ---------- Telegram ----------

    [Fact]
    public async Task TelegramSetup_ShouldReturnPlanFeatureUnavailable_ForABasicAgent()
    {
        var agent = await CreateAgentAsync("basic");

        var body = await ExpectPlanRefusalAsync(() => Api($"telegram/{agent.AgentId}/setup-webhook").PostAsync(), "telegram", "basic", "pro");

        body.Mensagem.Should().Be("O plano Basic não inclui o Telegram. Disponível a partir do plano Pro.");
        await ExpectPlanRefusalAsync(() => Api($"telegram/{agent.AgentId}/webhook-info").GetAsync(), "telegram", "basic", "pro");
        await ExpectPlanRefusalAsync(() => Api($"telegram/{agent.AgentId}/regenerate-secret").PostAsync(), "telegram", "basic", "pro");
    }

    [Fact]
    public async Task UpdateAgent_ShouldRefuseTheTelegramToken_ForABasicAgent()
    {
        var agent = await CreateAgentAsync("basic");

        await ExpectPlanRefusalAsync(() => Api($"agents/{agent.AgentId}")
            .PutJsonAsync(new { name = agent.Name, telegramBotName = "bot", telegramBotToken = "123456:ABCDEF" }), "telegram", "basic", "pro");
    }

    // ---------- WhatsApp ----------

    [Fact]
    public async Task Whatsapp_ShouldReturnPlanFeatureUnavailable_ForABasicAgent()
    {
        var agent = await CreateAgentAsync("basic");

        var body = await ExpectPlanRefusalAsync(() => Api($"whatsapp/{agent.Slug}/start-session").PostAsync(), "whatsapp", "basic", "business");

        body.Mensagem.Should().Be("O plano Basic não inclui o WhatsApp. Disponível a partir do plano Business.");
        await ExpectPlanRefusalAsync(() => Api($"whatsapp/{agent.Slug}/status").GetAsync(), "whatsapp", "basic", "business");
        await ExpectPlanRefusalAsync(() => Api($"whatsapp/{agent.Slug}/access").GetAsync(), "whatsapp", "basic", "business");
        await ExpectPlanRefusalAsync(() => Api($"whatsapp/{agent.Slug}/contacts").GetAsync(), "whatsapp", "basic", "business");
    }

    // ---------- Power BI ----------

    [Fact]
    public async Task PowerBI_ShouldReturnPlanFeatureUnavailable_ForABasicAgent()
    {
        var agent = await CreateAgentAsync("basic");

        var body = await ExpectPlanRefusalAsync(() => Api($"powerbi/{agent.Slug}/config").GetAsync(), "powerBI", "basic", "business_bi");

        body.Mensagem.Should().Be("O plano Basic não inclui o Power BI. Disponível a partir do plano Business + BI.");
        await ExpectPlanRefusalAsync(() => Api($"powerbi/{agent.Slug}/enabled").PutJsonAsync(new { enabled = true }), "powerBI", "basic", "business_bi");
        await ExpectPlanRefusalAsync(() => Api($"powerbi/{agent.Slug}/datasets").GetAsync(), "powerBI", "basic", "business_bi");
    }

    [Fact]
    public async Task PowerBI_ShouldStillListTheQueryLogs_ForABasicAgent()
    {
        // O historico de consultas nao depende do plano (so a configuracao).
        var agent = await CreateAgentAsync("basic");

        var response = await Api($"powerbi/{agent.Slug}/query-logs").GetAsync();

        response.StatusCode.Should().Be(200);
    }

    // ---------- Nome no Gratuito ----------

    [Fact]
    public async Task UpdateAgent_ShouldRefuseRenaming_OnTheFreePlan()
    {
        var agent = await CreateAgentAsync("free");

        var body = await ExpectPlanRefusalAsync(() => Api($"agents/{agent.AgentId}").PutJsonAsync(new { name = "Outro nome" }),
            "customBranding", "free", "basic");

        body.Mensagem.Should().Be("O plano Gratuito não permite alterar o nome nem a imagem do agente.");
    }

    [Fact]
    public async Task ChatConfig_ShouldShowAva_OnTheFreePlan()
    {
        var agent = await CreateAgentAsync("free");
        using var anonymous = new FlurlClient(Settings.BaseUrl);

        var config = await anonymous.Request($"agents/{agent.Slug}/chat-config").GetJsonAsync<ApiResult<JsonElement>>();

        config.Dados.GetProperty("displayName").GetString().Should().Be("Ava");
        config.Dados.TryGetProperty("planKey", out _).Should().BeFalse("chat-config nunca expoe o plano");
    }

    // ---------- MCP (por agente, feature 029) ----------

    [Fact]
    public async Task McpTokens_ShouldReturnPlanFeatureUnavailable_ForABasicAgent()
    {
        var agent = await CreateAgentAsync("basic");

        var body = await ExpectPlanRefusalAsync(() => Api($"agents/{agent.AgentId}/mcp-tokens").PostJsonAsync(new { name = "Sem plano" }),
            "mcp", "basic", "business");

        body.Mensagem.Should().Be("O plano Basic não inclui o MCP. Disponível a partir do plano Business.");
        await ExpectPlanRefusalAsync(() => Api($"agents/{agent.AgentId}/mcp-tokens").GetAsync(), "mcp", "basic", "business");
        await ExpectPlanRefusalAsync(() => Api($"agents/{agent.AgentId}/mcp-logs").GetAsync(), "mcp", "basic", "business");
    }

    [Fact]
    public async Task McpTools_ShouldBeRefused_AfterTheAgentDropsToBasic()
    {
        // O token foi criado com MCP no plano; depois da troca ele ainda conecta, mas as ferramentas recusam.
        var agent = await CreateAgentAsync("business");
        var token = await McpTokenApi.CreateTokenAsync(Api, agent.AgentId, "PlanRestrictionTest");
        _tokens.Add((agent.AgentId, token.AgentMcpTokenId));
        await Api($"agents/{agent.AgentId}/plan").PutJsonAsync(new { planKey = "basic", billingCycle = "monthly", confirm = true });

        var transport = new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = new Uri($"{Settings.BaseUrl.TrimEnd('/')}/mcp"),
            TransportMode = HttpTransportMode.StreamableHttp,
            AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = $"Bearer {token.Token}" }
        });
        await using var client = await McpClient.CreateAsync(transport);

        // A listagem de ferramentas continua respondendo (contracts/api.md).
        (await client.ListToolsAsync()).Should().NotBeEmpty();

        var result = await client.CallToolAsync("obter_agente");

        result.IsError.Should().BeTrue();
        string.Join("\n", result.Content.OfType<TextContentBlock>().Select(c => c.Text))
            .Should().Be("O plano Basic não inclui o MCP. Disponível a partir do plano Business.");
    }
}

public class PlanFeatureUnavailableResponse
{
    public string Feature { get; set; } = string.Empty;
    public string CurrentPlan { get; set; } = string.Empty;
    public string? RequiredPlan { get; set; }
}
