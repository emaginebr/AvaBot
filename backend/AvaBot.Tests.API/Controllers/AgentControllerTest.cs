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
}
