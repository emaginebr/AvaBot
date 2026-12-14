using FluentAssertions;
using Flurl.Http;
using AvaBot.Tests.API.Support;

namespace AvaBot.Tests.API.Controllers;

/// <summary>
/// Feature 040 (US3): até 20 conversas novas por hora da mesma origem, por agente; a 21ª recebe 429. Outro agente
/// segue livre. Precisa de ambiente com banco (não roda no Claude Code).
/// </summary>
public class SessionRateLimitTest : TestBase
{
    private async Task<AgentResponse> CreateAgentAsync()
    {
        var response = await Api("agents")
            .PostJsonAsync(new
            {
                name = $"Rate {Guid.NewGuid():N}"[..20],
                planKey = "max",
                billingCycle = "monthly",
                collectName = false,
                collectEmail = false,
                collectPhone = false
            });
        var body = await response.GetJsonAsync<ApiResult<AgentResponse>>();
        return body.Dados!;
    }

    private Task<IFlurlResponse> StartAsync(string slug) =>
        Api($"sessions/agents/{slug}").AllowAnyHttpStatus().PostJsonAsync(new { channel = "widget" });

    [Fact]
    public async Task StartSession_ShouldRefuseThe21stConversationInAnHour_FromTheSameOrigin()
    {
        var agent = await CreateAgentAsync();

        for (var i = 0; i < 20; i++)
            (await StartAsync(agent.Slug)).StatusCode.Should().Be(201, $"a conversa {i + 1} está dentro do limite");

        var refused = await StartAsync(agent.Slug);
        refused.StatusCode.Should().Be(429);
        var body = await refused.GetJsonAsync<ApiResult<object>>();
        body.Sucesso.Should().BeFalse();
        body.Mensagem.Should().NotBeNullOrWhiteSpace();

        var other = await CreateAgentAsync();
        (await StartAsync(other.Slug)).StatusCode.Should().Be(201, "o limite é por agente");
    }
}
