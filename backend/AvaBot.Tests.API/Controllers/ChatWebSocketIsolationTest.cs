using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Flurl.Http;
using AvaBot.Tests.API.Support;

namespace AvaBot.Tests.API.Controllers;

/// <summary>
/// Feature 040 (US1): a conversa em tempo real só abre uma sessão pública existente pelo agente dono e com o
/// código de retomada; uma conexão por sessão. Precisa de ambiente com banco (não roda no Claude Code).
/// </summary>
public class ChatWebSocketIsolationTest : TestBase
{
    private Uri WsUri(string path)
    {
        var baseUrl = Settings.BaseUrl.Replace("http://", "ws://").Replace("https://", "wss://");
        return new Uri($"{baseUrl}/{path}");
    }

    private async Task<AgentResponse> CreateAgentAsync()
    {
        var response = await Api("agents")
            .PostJsonAsync(new
            {
                name = $"WS Iso {Guid.NewGuid():N}"[..20],
                planKey = "max",
                billingCycle = "monthly",
                collectName = false,
                collectEmail = false,
                collectPhone = false
            });
        var body = await response.GetJsonAsync<ApiResult<AgentResponse>>();
        return body.Dados!;
    }

    private static async Task<JsonElement> ReceiveJsonAsync(ClientWebSocket ws)
    {
        var buffer = new byte[4096];
        using var cts = new CancellationTokenSource(10000);
        var result = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), cts.Token);
        return JsonSerializer.Deserialize<JsonElement>(Encoding.UTF8.GetString(buffer, 0, result.Count));
    }

    /// <summary>Abre uma sessão pública pelo caminho do próprio WebSocket e devolve a conexão, o id e o código.</summary>
    private async Task<(ClientWebSocket Ws, long SessionId, string ResumeToken)> OpenSessionAsync(string slug)
    {
        var ws = new ClientWebSocket();
        await ws.ConnectAsync(WsUri($"ws/chat/{slug}?channel=widget"), CancellationToken.None);
        var ready = await ReceiveJsonAsync(ws);
        ready.GetProperty("type").GetString().Should().Be("ready");
        return (ws, ready.GetProperty("sessionId").GetInt64(), ready.GetProperty("resumeToken").GetString()!);
    }

    private async Task<Func<Task>> ConnectAs(string slug, long sessionId, string? resumeToken)
    {
        var query = $"?sessionId={sessionId}&channel=widget" + (resumeToken == null ? "" : $"&resumeToken={Uri.EscapeDataString(resumeToken)}");
        return async () =>
        {
            using var ws = new ClientWebSocket();
            await ws.ConnectAsync(WsUri($"ws/chat/{slug}{query}"), CancellationToken.None);
        };
    }

    [Fact]
    public async Task WebSocket_ShouldRefuse_ASessionOfAnotherAgent_EvenWithTheRightToken()
    {
        var agentA = await CreateAgentAsync();
        var agentB = await CreateAgentAsync();
        var (ws, sessionId, token) = await OpenSessionAsync(agentA.Slug);
        using var _ = ws;

        var connect = await ConnectAs(agentB.Slug, sessionId, token);

        await connect.Should().ThrowAsync<WebSocketException>();
    }

    [Fact]
    public async Task WebSocket_ShouldRefuse_ASessionWithoutOrWithAWrongToken()
    {
        var agent = await CreateAgentAsync();
        var (ws, sessionId, _) = await OpenSessionAsync(agent.Slug);
        using var _ = ws;

        await (await ConnectAs(agent.Slug, sessionId, null)).Should().ThrowAsync<WebSocketException>();
        await (await ConnectAs(agent.Slug, sessionId, Guid.NewGuid().ToString())).Should().ThrowAsync<WebSocketException>();
    }

    [Fact]
    public async Task WebSocket_ShouldCloseThePreviousConnection_WhenTheSessionIsReopenedWithTheToken()
    {
        var agent = await CreateAgentAsync();
        var (first, sessionId, token) = await OpenSessionAsync(agent.Slug);
        using var _ = first;

        using var second = new ClientWebSocket();
        await second.ConnectAsync(
            WsUri($"ws/chat/{agent.Slug}?sessionId={sessionId}&channel=widget&resumeToken={Uri.EscapeDataString(token)}"),
            CancellationToken.None);
        (await ReceiveJsonAsync(second)).GetProperty("type").GetString().Should().Be("ready");

        var buffer = new byte[256];
        using var cts = new CancellationTokenSource(10000);
        var closed = await first.ReceiveAsync(new ArraySegment<byte>(buffer), cts.Token);
        closed.MessageType.Should().Be(WebSocketMessageType.Close);
        closed.CloseStatus.Should().Be(WebSocketCloseStatus.PolicyViolation);
        second.State.Should().Be(WebSocketState.Open);
    }
}
