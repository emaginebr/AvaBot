using System.Text.Json;
using FluentAssertions;
using Flurl.Http;
using AvaBot.Tests.API.Support;

namespace AvaBot.Tests.API.Controllers;

/// <summary>
/// Tela "Modelos de IA" (feature 027, contracts/api.md): catalogo, configuracao de IA do agente,
/// teste de conexao e saldo de tokens. Nenhuma resposta traz chave de API.
/// </summary>
public class AiConfigControllerTest : TestBase
{
    private const long UnknownAgentId = 999_999_999;
    private const string FakeKey = "sk-teste-api-nao-real-0001";

    private async Task<AgentResponse> CreateAgentAsync()
    {
        var response = await Api("agents").PostJsonAsync(new { name = $"IA {Guid.NewGuid():N}"[..20], planKey = "max", billingCycle = "monthly" });
        return (await response.GetJsonAsync<ApiResult<AgentResponse>>()).Dados!;
    }

    private async Task<string?> FirstCatalogModelAsync(string provider)
    {
        var catalog = await Api("ai/catalog").GetJsonAsync<ApiResult<AiCatalogResponse>>();
        return catalog.Dados!.Providers.Single(p => p.Provider == provider).Models.FirstOrDefault();
    }

    private static async Task<ApiResult<object>> ExpectStatusAsync(Func<Task<IFlurlResponse>> action, int status)
    {
        var ex = await action.Should().ThrowAsync<FlurlHttpException>();
        ex.Which.StatusCode.Should().Be(status);
        return await ex.Which.GetResponseJsonAsync<ApiResult<object>>();
    }

    // ---------- GET ai/catalog ----------

    [Fact]
    public async Task GetCatalog_ShouldListTheThreeProviders_AndTheAvaBotModel_WithoutKeys()
    {
        var response = await Api("ai/catalog").GetAsync();

        response.StatusCode.Should().Be(200);
        var raw = await response.GetStringAsync();
        raw.Should().NotContainEquivalentOf("apiKey");

        var body = JsonSerializer.Deserialize<ApiResult<AiCatalogResponse>>(raw, JsonOptions)!;
        body.Sucesso.Should().BeTrue();
        body.Dados!.Providers.Select(p => p.Provider).Should().BeEquivalentTo(new[] { "openai", "qwen", "claude" });
        body.Dados.Providers.Single(p => p.Provider == "qwen").RequiresApiFormat.Should().BeTrue();
        body.Dados.AvaBot.Model.Should().NotBeNullOrEmpty();
        body.Dados.DefaultSystemPrompt.Should().NotBeNullOrWhiteSpace();
    }

    // ---------- GET agents/{id}/ai-config ----------

    [Fact]
    public async Task Get_ShouldReturnAvaBotModeAndTheDefaultPrompt_ForANewAgent()
    {
        var agent = await CreateAgentAsync();

        var response = await Api($"agents/{agent.AgentId}/ai-config").GetAsync();

        response.StatusCode.Should().Be(200);
        var body = await response.GetJsonAsync<ApiResult<AiConfigResponse>>();
        body.Dados!.Mode.Should().Be("avabot");
        body.Dados.SystemPrompt.Should().NotBeNullOrWhiteSpace();
        body.Dados.HasApiKey.Should().BeFalse();
        body.Dados.Quota.AppliesToAgent.Should().BeTrue();
    }

    [Fact]
    public async Task Get_ShouldReturnNotFound_WhenTheCallerIsNotAMember()
    {
        var body = await ExpectStatusAsync(() => Api($"agents/{UnknownAgentId}/ai-config").GetAsync(), 404);

        body.Mensagem.Should().Be("Agente nao encontrado");
    }

    // ---------- PUT agents/{id}/ai-config ----------

    [Fact]
    public async Task Update_ShouldSaveTheTrimmedPrompt()
    {
        var agent = await CreateAgentAsync();

        var response = await Api($"agents/{agent.AgentId}/ai-config").PutJsonAsync(new { systemPrompt = "  Voce atende a loja.  " });

        response.StatusCode.Should().Be(200);
        var saved = await Api($"agents/{agent.AgentId}/ai-config").GetJsonAsync<ApiResult<AiConfigResponse>>();
        saved.Dados!.SystemPrompt.Should().Be("Voce atende a loja.");
    }

    [Fact]
    public async Task Update_ShouldReturnBadRequest_WhenThePromptIsBlankOrTooLong()
    {
        var agent = await CreateAgentAsync();

        var blank = await ExpectStatusAsync(() => Api($"agents/{agent.AgentId}/ai-config").PutJsonAsync(new { systemPrompt = "   " }), 400);
        blank.Mensagem.Should().Be("Informe o prompt de sistema (até 20.000 caracteres).");

        await ExpectStatusAsync(() => Api($"agents/{agent.AgentId}/ai-config").PutJsonAsync(new { systemPrompt = new string('a', 20_001) }), 400);
    }

    [Fact]
    public async Task Update_ShouldReturnBadRequest_WhenOwnModeHasNoKey()
    {
        var agent = await CreateAgentAsync();
        var model = await FirstCatalogModelAsync("openai");
        if (model == null) return; // ambiente sem modelos OpenAI no catalogo

        var body = await ExpectStatusAsync(() => Api($"agents/{agent.AgentId}/ai-config")
            .PutJsonAsync(new { mode = "own", provider = "openai", model }), 400);

        body.Mensagem.Should().Be("Informe a chave de API.");
    }

    [Fact]
    public async Task Update_ShouldReturnBadRequest_WhenTheModelIsNotInTheList()
    {
        var agent = await CreateAgentAsync();

        var body = await ExpectStatusAsync(() => Api($"agents/{agent.AgentId}/ai-config")
            .PutJsonAsync(new { mode = "own", provider = "openai", model = "modelo-inexistente-xyz", apiKey = FakeKey }), 400);

        body.Mensagem.Should().Be("Escolha um modelo da lista.");
    }

    [Fact]
    public async Task Update_ShouldReturnBadRequest_WhenTheProviderIsMissingInOwnMode()
    {
        var agent = await CreateAgentAsync();

        var body = await ExpectStatusAsync(() => Api($"agents/{agent.AgentId}/ai-config")
            .PutJsonAsync(new { mode = "own", model = "qualquer", apiKey = FakeKey }), 400);

        body.Mensagem.Should().Contain("Escolha o provedor.");
    }

    [Fact]
    public async Task Update_ShouldReturnBadRequest_WhenQwenHasNoApiFormat_OrTheUrlIsNotHttps()
    {
        var agent = await CreateAgentAsync();
        var model = await FirstCatalogModelAsync("qwen") ?? "qwen-plus";

        var noFormat = await ExpectStatusAsync(() => Api($"agents/{agent.AgentId}/ai-config")
            .PutJsonAsync(new { mode = "own", provider = "qwen", model, apiKey = FakeKey }), 400);
        noFormat.Mensagem.Should().Contain("Escolha o tipo de URL do Qwen.");

        var http = await ExpectStatusAsync(() => Api($"agents/{agent.AgentId}/ai-config")
            .PutJsonAsync(new { mode = "own", provider = "qwen", model, apiFormat = "openai", baseUrl = "http://inseguro.example.com", apiKey = FakeKey }), 400);
        http.Mensagem.Should().Contain("Informe uma URL https válida.");
    }

    [Fact]
    public async Task Update_ShouldSaveTheOwnKey_WithoutEverReturningIt_AndGoBackToAvaBot()
    {
        var agent = await CreateAgentAsync();
        var model = await FirstCatalogModelAsync("openai");
        if (model == null) return;

        var response = await Api($"agents/{agent.AgentId}/ai-config")
            .PutJsonAsync(new { mode = "own", provider = "openai", model, apiKey = FakeKey });

        response.StatusCode.Should().Be(200);
        var raw = await response.GetStringAsync();
        raw.Should().NotContain(FakeKey);
        var saved = JsonSerializer.Deserialize<ApiResult<AiConfigResponse>>(raw, JsonOptions)!.Dados!;
        saved.Mode.Should().Be("own");
        saved.Provider.Should().Be("openai");
        saved.HasApiKey.Should().BeTrue();
        saved.Quota.AppliesToAgent.Should().BeFalse();

        var back = await Api($"agents/{agent.AgentId}/ai-config").PutJsonAsync(new { mode = "avabot", removeApiKey = true });
        var avabot = (await back.GetJsonAsync<ApiResult<AiConfigResponse>>()).Dados!;
        avabot.Mode.Should().Be("avabot");
        avabot.HasApiKey.Should().BeFalse();
    }

    [Fact]
    public async Task Update_ShouldReturnNotFound_WhenTheCallerIsNotAMember()
    {
        await ExpectStatusAsync(() => Api($"agents/{UnknownAgentId}/ai-config").PutJsonAsync(new { systemPrompt = "x" }), 404);
    }

    // ---------- POST agents/{id}/ai-config/test ----------

    [Fact]
    public async Task Test_ShouldAnswerOk_WithAResult_InAvaBotMode()
    {
        // O resultado depende da chave da AvaBot no ambiente; o contrato e sempre 200 com success/message.
        var agent = await CreateAgentAsync();

        var response = await Api($"agents/{agent.AgentId}/ai-config/test").PostJsonAsync(new { mode = "avabot" });

        response.StatusCode.Should().Be(200);
        var body = await response.GetJsonAsync<ApiResult<AiConnectionTestResponse>>();
        body.Dados!.Message.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Test_ShouldReturnBadRequest_WhenOwnModeHasNoKey()
    {
        var agent = await CreateAgentAsync();
        var model = await FirstCatalogModelAsync("claude");
        if (model == null) return;

        var body = await ExpectStatusAsync(() => Api($"agents/{agent.AgentId}/ai-config/test")
            .PostJsonAsync(new { mode = "own", provider = "claude", model }), 400);

        body.Mensagem.Should().Be("Informe a chave de API.");
    }

    [Fact]
    public async Task Test_ShouldReturnNotFound_WhenTheCallerIsNotAMember()
    {
        await ExpectStatusAsync(() => Api($"agents/{UnknownAgentId}/ai-config/test").PostJsonAsync(new { mode = "avabot" }), 404);
    }

    // ---------- GET agents/{id}/token-quota ----------

    [Fact]
    public async Task GetQuota_ShouldReturnTheLotBalance()
    {
        var agent = await CreateAgentAsync();

        var response = await Api($"agents/{agent.AgentId}/token-quota").GetAsync();

        response.StatusCode.Should().Be(200);
        var quota = (await response.GetJsonAsync<ApiResult<TokenQuotaResponse>>()).Dados!;
        quota.AppliesToAgent.Should().BeTrue();
        // Feature 033: saldo pelos lotes validos (plano + comprados), nunca negativo.
        quota.AvailableTokens.Should().Be(quota.PlanTokens + quota.PurchasedTokens);
        quota.AvailableTokens.Should().BeGreaterThanOrEqualTo(0);
        quota.MonthUsedTokens.Should().BeGreaterThanOrEqualTo(0);
        quota.Status.Should().BeOneOf("ok", "low", "exhausted");
    }

    [Fact]
    public async Task GetQuota_ShouldReturnNotFound_WhenTheCallerIsNotAMember()
    {
        await ExpectStatusAsync(() => Api($"agents/{UnknownAgentId}/token-quota").GetAsync(), 404);
    }

    [Fact]
    public async Task Endpoints_ShouldReturnUnauthorized_WithoutJwt()
    {
        using var anonymous = new FlurlClient(Settings.BaseUrl);

        var ex = await ((Func<Task<IFlurlResponse>>)(() => anonymous.Request("ai/catalog").GetAsync()))
            .Should().ThrowAsync<FlurlHttpException>();
        ex.Which.StatusCode.Should().Be(401);
    }

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
}

// --- Response DTOs (feature 027) ---

public class AiCatalogResponse
{
    public List<AiCatalogProviderResponse> Providers { get; set; } = new();
    public AiAvaBotModelResponse AvaBot { get; set; } = new();
    public string DefaultSystemPrompt { get; set; } = string.Empty;
}

public class AiCatalogProviderResponse
{
    public string Provider { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public List<string> Models { get; set; } = new();
    public bool RequiresApiFormat { get; set; }
    public Dictionary<string, string>? DefaultUrls { get; set; }
}

public class AiAvaBotModelResponse
{
    public string Provider { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public bool Configured { get; set; }
}

public class AiConfigResponse
{
    public long AgentId { get; set; }
    public string SystemPrompt { get; set; } = string.Empty;
    public string Mode { get; set; } = string.Empty;
    public string? Provider { get; set; }
    public string? Model { get; set; }
    public string? ApiFormat { get; set; }
    public string? BaseUrl { get; set; }
    public bool HasApiKey { get; set; }
    public TokenQuotaResponse Quota { get; set; } = new();
}

public class TokenQuotaResponse
{
    public bool AppliesToAgent { get; set; }
    public long AvailableTokens { get; set; }
    public long PlanTokens { get; set; }
    public long PurchasedTokens { get; set; }
    public long PlanPeriodTokens { get; set; }
    public bool Frozen { get; set; }
    public long MonthUsedTokens { get; set; }
    public int BlockedMessages { get; set; }
    public string Status { get; set; } = string.Empty;
}

public class AiConnectionTestResponse
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
}
