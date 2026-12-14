using FluentAssertions;
using Flurl.Http;
using AvaBot.Tests.API.Support;

namespace AvaBot.Tests.API.Controllers;

/// <summary>
/// Feature 041: limite de conversas novas por hora configurado no agente. Com 3, a 4ª conversa da mesma origem recebe
/// 429; outro agente segue no padrão. Precisa de ambiente com banco.
/// </summary>
public class AgentSecuritySettingsTest : TestBase
{
    private async Task<AgentResponse> CreateAgentAsync()
    {
        var response = await Api("agents").PostJsonAsync(new
        {
            name = $"Seg {Guid.NewGuid():N}"[..20],
            planKey = "max",
            billingCycle = "monthly",
            collectName = false,
            collectEmail = false,
            collectPhone = false
        });
        return (await response.GetJsonAsync<ApiResult<AgentResponse>>()).Dados!;
    }

    private Task<IFlurlResponse> StartAsync(string slug) =>
        Api($"sessions/agents/{slug}").AllowAnyHttpStatus().PostJsonAsync(new { channel = "widget" });

    [Fact]
    public async Task OwnLimit_ShouldRefuseThe4thConversation_AndNotAffectOtherAgents()
    {
        var agent = await CreateAgentAsync();
        var saved = await Api($"agents/{agent.AgentId}/chat-protection").AllowAnyHttpStatus()
            .PutJsonAsync(new { sessionsPerHourPerOrigin = 3 });
        saved.StatusCode.Should().Be(200);

        for (var i = 0; i < 3; i++)
            (await StartAsync(agent.Slug)).StatusCode.Should().Be(201);
        (await StartAsync(agent.Slug)).StatusCode.Should().Be(429);

        var other = await CreateAgentAsync();
        for (var i = 0; i < 4; i++)
            (await StartAsync(other.Slug)).StatusCode.Should().Be(201, "o outro agente segue no padrão de 20");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(501)]
    public async Task OutOfRange_ShouldReturn400(int value)
    {
        var agent = await CreateAgentAsync();

        var response = await Api($"agents/{agent.AgentId}/chat-protection").AllowAnyHttpStatus()
            .PutJsonAsync(new { sessionsPerHourPerOrigin = value });

        response.StatusCode.Should().Be(400);
    }
}
