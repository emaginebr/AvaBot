using FluentAssertions;
using Flurl.Http;
using AvaBot.Tests.API.Support;

namespace AvaBot.Tests.API.Controllers;

public class AgentControllerTest : TestBase
{
    // Feature 027: o cadastro nao recebe prompt; o agente nasce nos modelos da AvaBot com o prompt padrao.
    private async Task<AgentResponse> CreateAgentAsync(string name = "Test Agent")
    {
        var response = await Api("agents")
            .PostJsonAsync(new { name, planKey = "max", billingCycle = "monthly" });
        var body = await response.GetJsonAsync<ApiResult<AgentResponse>>();
        return body.Dados!;
    }

    [Fact]
    public async Task Create_ShouldReturnCreated_WithAutoSlug()
    {
        var response = await Api("agents")
            .PostJsonAsync(new
            {
                name = "Integration Test Agent",
                planKey = "max",
                billingCycle = "monthly",
                description = "Created by integration test",
                collectName = true,
                collectEmail = false,
                collectPhone = false
            });

        response.StatusCode.Should().Be(201);

        var body = await response.GetJsonAsync<ApiResult<AgentResponse>>();
        body.Sucesso.Should().BeTrue();
        body.Dados!.AgentId.Should().BeGreaterThan(0);
        body.Dados.Slug.Should().NotBeNullOrEmpty();
        body.Dados.Slug.Should().Contain("integration-test-agent");
        body.Dados.AiMode.Should().Be("avabot");
    }

    [Fact]
    public async Task Create_ShouldGenerateUniqueSlug_WhenDuplicateName()
    {
        var agent1 = await CreateAgentAsync("Duplicate Name Agent");
        var agent2 = await CreateAgentAsync("Duplicate Name Agent");

        agent1.Slug.Should().NotBe(agent2.Slug);
        agent2.Slug.Should().Contain("duplicate-name-agent");
    }

    [Fact]
    public async Task GetAll_ShouldReturnOk_WithAgentList()
    {
        await CreateAgentAsync();

        var response = await Api("agents").GetAsync();
        response.StatusCode.Should().Be(200);

        var body = await response.GetJsonAsync<ApiResult<List<AgentResponse>>>();
        body.Sucesso.Should().BeTrue();
        body.Dados!.Should().NotBeEmpty();
    }

    [Fact]
    public async Task GetBySlug_ShouldReturnOk_WhenAgentExists()
    {
        var created = await CreateAgentAsync("Get By Slug Test");

        var response = await Api($"agents/{created.Slug}").GetAsync();
        response.StatusCode.Should().Be(200);

        var body = await response.GetJsonAsync<ApiResult<AgentResponse>>();
        body.Sucesso.Should().BeTrue();
        body.Dados!.Slug.Should().Be(created.Slug);

        // Rota anonima: nenhuma credencial nem dado interno no corpo.
        var raw = await Api($"agents/{created.Slug}").GetStringAsync();
        raw.Should().NotContain("telegramBotToken").And.NotContain("telegramWebhookSecret")
            .And.NotContain("whatsappToken").And.NotContain("planKey");
    }

    [Fact]
    public async Task GetBySlug_ShouldReturnNotFound_WhenAgentNotExists()
    {
        var action = () => Api("agents/nonexistent-slug-xyz-99").GetAsync();
        var ex = await action.Should().ThrowAsync<FlurlHttpException>();
        ex.Which.StatusCode.Should().Be(404);
    }

    [Fact]
    public async Task GetChatConfig_ShouldReturnConfig_WhenAgentActive()
    {
        var response = await Api("agents")
            .PostJsonAsync(new
            {
                name = "Config Agent Test",
                planKey = "max",
                billingCycle = "monthly",
                collectName = true,
                collectEmail = true,
                collectPhone = false
            });
        var created = (await response.GetJsonAsync<ApiResult<AgentResponse>>()).Dados!;

        var configResponse = await Api($"agents/{created.Slug}/chat-config").GetAsync();
        configResponse.StatusCode.Should().Be(200);

        var body = await configResponse.GetJsonAsync<ApiResult<ChatConfigResponse>>();
        body.Sucesso.Should().BeTrue();
        body.Dados!.CollectName.Should().BeTrue();
        body.Dados.CollectEmail.Should().BeTrue();
        body.Dados.CollectPhone.Should().BeFalse();
    }

    [Fact]
    public async Task Update_ShouldReturnOk_AndRegenerateSlug()
    {
        var created = await CreateAgentAsync("Before Update");

        var response = await Api($"agents/{created.AgentId}")
            .PutJsonAsync(new { name = "After Update" });

        response.StatusCode.Should().Be(200);

        var body = await response.GetJsonAsync<ApiResult<AgentResponse>>();
        body.Sucesso.Should().BeTrue();
        body.Dados!.Name.Should().Be("After Update");
        body.Dados.Slug.Should().Contain("after-update");
    }

    [Fact]
    public async Task Update_ShouldReturnNotFound_WhenAgentNotExists()
    {
        var action = () => Api("agents/999999")
            .PutJsonAsync(new { name = "X" });
        var ex = await action.Should().ThrowAsync<FlurlHttpException>();
        ex.Which.StatusCode.Should().Be(404);
    }

    [Fact]
    public async Task SuspendAndReactivate_ShouldChangeStatus_ForOwner()
    {
        var created = await CreateAgentAsync("Suspend Test");

        var response = await Api($"agents/{created.AgentId}/suspend").PostAsync();
        response.StatusCode.Should().Be(200);
        (await response.GetJsonAsync<ApiResult<AgentResponse>>()).Dados!.Status.Should().Be(0);

        var again = await Api($"agents/{created.AgentId}/suspend").PostAsync();
        (await again.GetJsonAsync<ApiResult<AgentResponse>>()).Dados!.Status.Should().Be(0);

        var reactivated = await Api($"agents/{created.AgentId}/reactivate").PostAsync();
        (await reactivated.GetJsonAsync<ApiResult<AgentResponse>>()).Dados!.Status.Should().Be(1);
    }

    [Fact]
    public async Task Delete_ShouldNoLongerExist_AndKeepTheAgent()
    {
        var created = await CreateAgentAsync("Not Deletable");

        var action = () => Api($"agents/{created.AgentId}").DeleteAsync();
        var ex = await action.Should().ThrowAsync<FlurlHttpException>();
        ex.Which.StatusCode.Should().BeOneOf(404, 405);

        var list = await Api("agents").GetJsonAsync<ApiResult<List<AgentResponse>>>();
        list.Dados!.Should().Contain(a => a.AgentId == created.AgentId);
    }
    // ---------- Aparencia do widget (feature 039, T027) ----------

    private async Task<AgentResponse> GetFromListAsync(long agentId)
    {
        // Nao existe GET agents/{id} (a rota agents/{slug} e a publica); o painel le pela lista.
        var list = await Api("agents").GetJsonAsync<ApiResult<List<AgentResponse>>>();
        return list.Dados!.Single(a => a.AgentId == agentId);
    }

    [Fact]
    public async Task Update_ShouldSaveTheWidgetAppearance_AndReturnIt()
    {
        var created = await CreateAgentAsync("Widget Appearance Test");

        var response = await Api($"agents/{created.AgentId}").PutJsonAsync(new
        {
            name = "Widget Appearance Test",
            widgetColor = "#0F766E",
            widgetAvatarStyle = 3,
            widgetAllowClose = true,
            widgetGreeting = "  Oi! Quer ajuda com seu pedido?  "
        });

        response.StatusCode.Should().Be(200);
        var updated = (await response.GetJsonAsync<ApiResult<AgentResponse>>()).Dados!;
        updated.WidgetColor.Should().Be("#0f766e");
        updated.WidgetAvatarStyle.Should().Be(3);
        updated.WidgetAllowClose.Should().BeTrue();
        updated.WidgetGreeting.Should().Be("Oi! Quer ajuda com seu pedido?");

        var saved = await GetFromListAsync(created.AgentId);
        saved.WidgetColor.Should().Be("#0f766e");
        saved.WidgetAvatarStyle.Should().Be(3);
        saved.WidgetAllowClose.Should().BeTrue();
        saved.WidgetGreeting.Should().Be("Oi! Quer ajuda com seu pedido?");
    }

    [Theory]
    [InlineData("azul")]
    [InlineData("#fff")]
    [InlineData("#12345g")]
    public async Task Update_ShouldReturnBadRequest_WhenTheWidgetColorIsInvalid(string color)
    {
        var created = await CreateAgentAsync("Widget Invalid Color");

        var action = () => Api($"agents/{created.AgentId}")
            .PutJsonAsync(new { name = "Widget Invalid Color", widgetColor = color });

        var ex = await action.Should().ThrowAsync<FlurlHttpException>();
        ex.Which.StatusCode.Should().Be(400);
        var body = await ex.Which.GetResponseJsonAsync<ApiResult<object>>();
        body.Sucesso.Should().BeFalse();
        body.Mensagem.Should().Be("Cor inválida. Use o formato #RRGGBB.");
    }

    [Fact]
    public async Task Update_ShouldReturnBadRequest_WhenTheAvatarStyleOrGreetingIsInvalid()
    {
        var created = await CreateAgentAsync("Widget Invalid Style");

        var style = () => Api($"agents/{created.AgentId}")
            .PutJsonAsync(new { name = "Widget Invalid Style", widgetAvatarStyle = 4 });
        var styleEx = await style.Should().ThrowAsync<FlurlHttpException>();
        styleEx.Which.StatusCode.Should().Be(400);
        (await styleEx.Which.GetResponseJsonAsync<ApiResult<object>>()).Mensagem.Should().Be("Estilo do avatar inválido.");

        var greeting = () => Api($"agents/{created.AgentId}")
            .PutJsonAsync(new { name = "Widget Invalid Style", widgetGreeting = new string('a', 121) });
        var greetingEx = await greeting.Should().ThrowAsync<FlurlHttpException>();
        greetingEx.Which.StatusCode.Should().Be(400);
        (await greetingEx.Which.GetResponseJsonAsync<ApiResult<object>>()).Mensagem
            .Should().Be("A mensagem do balão deve ter até 120 caracteres.");
    }

    [Fact]
    public async Task GetChatConfig_ShouldReturnTheDefaultAppearance_AndTheCacheHeader_ForAnonymous()
    {
        var created = await CreateAgentAsync("Widget Default Config");
        using var anonymous = new FlurlClient(Settings.BaseUrl);

        var response = await anonymous.Request($"agents/{created.Slug}/chat-config").GetAsync();

        response.StatusCode.Should().Be(200);
        response.ResponseMessage.Headers.CacheControl!.Public.Should().BeTrue();
        response.ResponseMessage.Headers.CacheControl.MaxAge.Should().Be(TimeSpan.FromSeconds(60));
        var config = (await response.GetJsonAsync<ApiResult<ChatConfigResponse>>()).Dados!;
        config.Color.Should().Be("#3668fc");
        config.AvatarStyle.Should().Be("large");
        config.AllowClose.Should().BeFalse();
        config.Greeting.Should().Be("Olá! Como posso ajudar?");
    }

    [Fact]
    public async Task GetChatConfig_ShouldReturnTheSavedAppearance_WithoutPlanOrOwner_ForAnonymous()
    {
        var created = await CreateAgentAsync("Widget Saved Config");
        await Api($"agents/{created.AgentId}").PutJsonAsync(new
        {
            name = "Widget Saved Config",
            widgetColor = "#0f766e",
            widgetAvatarStyle = 2,
            widgetAllowClose = true,
            widgetGreeting = "Oi! Quer ajuda com seu pedido?"
        });
        using var anonymous = new FlurlClient(Settings.BaseUrl);

        var response = await anonymous.Request($"agents/{created.Slug}/chat-config").GetAsync();

        response.StatusCode.Should().Be(200);
        var raw = await response.GetStringAsync();
        raw.Should().NotContain("\"planKey\"").And.NotContain("\"ownerName\"")
            .And.NotContain("\"ownerUserId\"").And.NotContain("\"email\"");
        if (!string.IsNullOrEmpty(Settings.Email))
            raw.Should().NotContain(Settings.Email);
        var config = System.Text.Json.JsonSerializer.Deserialize<ApiResult<ChatConfigResponse>>(raw,
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!.Dados!;
        config.Color.Should().Be("#0f766e");
        config.AvatarStyle.Should().Be("small");
        config.AllowClose.Should().BeTrue();
        config.Greeting.Should().Be("Oi! Quer ajuda com seu pedido?");
    }

    [Fact]
    public async Task GetChatConfig_ShouldNotSetTheCacheHeader_WhenTheAgentIsSuspended()
    {
        var created = await CreateAgentAsync("Widget Suspended Config");
        await Api($"agents/{created.AgentId}/suspend").PostAsync();
        using var anonymous = new FlurlClient(Settings.BaseUrl);

        var response = await anonymous.Request($"agents/{created.Slug}/chat-config").GetAsync();

        (await response.GetJsonAsync<ApiResult<object>>()).Sucesso.Should().BeFalse();
        (response.ResponseMessage.Headers.CacheControl?.MaxAge).Should().NotBe(TimeSpan.FromSeconds(60));

        await Api($"agents/{created.AgentId}/reactivate").PostAsync();
    }

    [Fact]
    public async Task Update_ShouldKeepTheSavedAppearance_WhenTheBodyHasNoWidgetFields()
    {
        var created = await CreateAgentAsync("Widget Keep Appearance");
        await Api($"agents/{created.AgentId}").PutJsonAsync(new
        {
            name = "Widget Keep Appearance",
            widgetColor = "#0f766e",
            widgetAvatarStyle = 3,
            widgetAllowClose = true,
            widgetGreeting = "Oi!"
        });

        // Clientes antigos (como o MCP) mandam o corpo sem os campos da aparencia.
        var response = await Api($"agents/{created.AgentId}")
            .PutJsonAsync(new { name = "Widget Keep Appearance", description = "Sem aparencia no corpo" });

        response.StatusCode.Should().Be(200);
        var saved = await GetFromListAsync(created.AgentId);
        saved.WidgetColor.Should().Be("#0f766e");
        saved.WidgetAvatarStyle.Should().Be(3);
        saved.WidgetAllowClose.Should().BeTrue();
        saved.WidgetGreeting.Should().Be("Oi!");
    }

    [Fact]
    public async Task Update_ShouldResetColorAndGreetingToTheDefault_WhenSentEmpty()
    {
        var created = await CreateAgentAsync("Widget Reset Appearance");
        await Api($"agents/{created.AgentId}").PutJsonAsync(new
        {
            name = "Widget Reset Appearance", widgetColor = "#0f766e", widgetGreeting = "Oi!"
        });

        await Api($"agents/{created.AgentId}").PutJsonAsync(new
        {
            name = "Widget Reset Appearance", widgetColor = "", widgetGreeting = ""
        });

        var saved = await GetFromListAsync(created.AgentId);
        saved.WidgetColor.Should().BeNull();
        saved.WidgetGreeting.Should().BeNull();
        using var anonymous = new FlurlClient(Settings.BaseUrl);
        var config = (await anonymous.Request($"agents/{created.Slug}/chat-config")
            .GetJsonAsync<ApiResult<ChatConfigResponse>>()).Dados!;
        config.Color.Should().Be("#3668fc");
        config.Greeting.Should().Be("Olá! Como posso ajudar?");
    }
}

// --- Response DTOs for deserialization ---

public class ApiResult<T>
{
    public bool Sucesso { get; set; }
    public string Mensagem { get; set; } = string.Empty;
    public string[] Erros { get; set; } = [];
    public T? Dados { get; set; }
}

public class AgentResponse
{
    public long AgentId { get; set; }

    /// <summary>Feature 032: so na criacao com plano pago (o agente nasce no Gratuito).</summary>
    public RequiresPaymentResponse? RequiresPayment { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string AiMode { get; set; } = string.Empty;
    public string? AiProvider { get; set; }
    public string? AiModel { get; set; }
    public int Status { get; set; }
    public bool IsOwner { get; set; }
    public string? OwnerName { get; set; }
    public bool CollectName { get; set; }
    public bool CollectEmail { get; set; }
    public bool CollectPhone { get; set; }

    // Feature 039: aparencia do widget.
    public string? WidgetColor { get; set; }
    public int WidgetAvatarStyle { get; set; }
    public bool WidgetAllowClose { get; set; }
    public string? WidgetGreeting { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class ChatConfigResponse
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool CollectName { get; set; }
    public bool CollectEmail { get; set; }
    public bool CollectPhone { get; set; }

    // Feature 039: aparencia ja resolvida com os padroes.
    public string Color { get; set; } = string.Empty;
    public string AvatarStyle { get; set; } = string.Empty;
    public bool AllowClose { get; set; }
    public string Greeting { get; set; } = string.Empty;
}
