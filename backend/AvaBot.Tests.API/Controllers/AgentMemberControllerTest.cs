using System.Text.Json;
using FluentAssertions;
using Flurl.Http;
using AvaBot.Tests.API.Support;

namespace AvaBot.Tests.API.Controllers;

/// <summary>
/// Fluxo de membros e convites de ponta a ponta (feature 023): convite, cadastro do convidado,
/// aceite, acesso compartilhado, suspensao negada ao membro e remocao pelo dono.
/// Cria uma conta nova por execucao (cadastro aberto).
/// </summary>
public class AgentMemberControllerTest : TestBase
{
    private async Task<(IFlurlClient Client, string Email)> RegisterGuestAsync()
    {
        var email = $"convidado-{Guid.NewGuid():N}@teste.avabot.net";
        var guest = new FlurlClient(Settings.BaseUrl);
        var response = await guest.Request("auth/register")
            .PostJsonAsync(new { name = "Convidado Teste", email, password = "SenhaForte123" });
        var json = await response.GetJsonAsync<JsonElement>();
        guest.WithHeader("Authorization", $"Bearer {json.GetProperty("dados").GetProperty("token").GetString()}");
        return (guest, email);
    }

    private async Task<long> CreateAgentAsync()
    {
        var response = await Api("agents").PostJsonAsync(new { name = $"Compartilhado {Guid.NewGuid():N}", planKey = "max", billingCycle = "monthly" });
        return (await response.GetJsonAsync<ApiResult<AgentResponse>>()).Dados!.AgentId;
    }

    [Fact]
    public async Task InviteFlow_ShouldShareTheAgent_WithFullAccessExceptSuspend()
    {
        var agentId = await CreateAgentAsync();
        var (guest, guestEmail) = await RegisterGuestAsync();
        using var _ = guest;

        // Convite: link gerado; o emailStatus diz se o email saiu (feature 025).
        var invite = await Api($"agents/{agentId}/invites").PostJsonAsync(new { email = guestEmail.ToUpperInvariant() });
        invite.StatusCode.Should().Be(201);
        var inviteData = (await invite.GetJsonAsync<JsonElement>()).GetProperty("dados");
        var token = inviteData.GetProperty("token").GetString()!;
        inviteData.GetProperty("emailStatus").GetString().Should().BeOneOf("sent", "failed", "disabled");

        // Resumo publico e aceite pela conta do email convidado.
        var preview = await new FlurlClient(Settings.BaseUrl).Request($"invites/{token}").GetJsonAsync<JsonElement>();
        preview.GetProperty("dados").GetProperty("email").GetString().Should().Be(guestEmail);
        (await guest.Request($"invites/{token}/accept").PostAsync()).StatusCode.Should().Be(200);

        // O convidado ve e edita o agente, mas nao suspende.
        var list = await guest.Request("agents").GetJsonAsync<ApiResult<List<AgentResponse>>>();
        list.Dados!.Should().Contain(a => a.AgentId == agentId && !a.IsOwner);
        var suspend = () => guest.Request($"agents/{agentId}/suspend").PostAsync();
        (await suspend.Should().ThrowAsync<FlurlHttpException>()).Which.StatusCode.Should().Be(403);

        // O link nao serve de novo.
        var reuse = () => guest.Request($"invites/{token}/accept").PostAsync();
        (await reuse.Should().ThrowAsync<FlurlHttpException>()).Which.StatusCode.Should().Be(404);

        // O dono remove o membro, que perde o acesso.
        var members = await Api($"agents/{agentId}/members").GetJsonAsync<JsonElement>();
        var guestId = members.GetProperty("dados").EnumerateArray()
            .First(m => m.GetProperty("email").GetString() == guestEmail).GetProperty("userId").GetInt64();
        (await Api($"agents/{agentId}/members/{guestId}").DeleteAsync()).StatusCode.Should().Be(200);
        var afterRemoval = () => guest.Request($"agents/{agentId}/members").GetAsync();
        (await afterRemoval.Should().ThrowAsync<FlurlHttpException>()).Which.StatusCode.Should().Be(404);
    }

    [Fact]
    public async Task Accept_ShouldBeRefused_ForAnotherEmail()
    {
        var agentId = await CreateAgentAsync();
        var (guest, _) = await RegisterGuestAsync();
        using var __ = guest;

        var invite = await Api($"agents/{agentId}/invites").PostJsonAsync(new { email = $"outra-{Guid.NewGuid():N}@teste.avabot.net" });
        var token = (await invite.GetJsonAsync<JsonElement>()).GetProperty("dados").GetProperty("token").GetString()!;

        var accept = () => guest.Request($"invites/{token}/accept").PostAsync();
        (await accept.Should().ThrowAsync<FlurlHttpException>()).Which.StatusCode.Should().Be(403);
    }

    [Fact]
    public async Task Preview_ShouldReturnTheSameNotFound_ForAnyInvalidToken()
    {
        var anonymous = new FlurlClient(Settings.BaseUrl);
        foreach (var token in new[] { "qualquer-coisa", "avabot_inv_AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" })
        {
            var call = () => anonymous.Request($"invites/{token}").GetAsync();
            (await call.Should().ThrowAsync<FlurlHttpException>()).Which.StatusCode.Should().Be(404);
        }
    }
}
