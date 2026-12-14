using System.Net.WebSockets;
using Xunit;
using AvaBot.API.WebSocket;

namespace AvaBot.Tests.API.WebSocket;

/// <summary>Feature 040 (FR-004): uma conexão ativa por sessão; só a vigente encerra a sessão.</summary>
public class ChatConnectionRegistryTest
{
    private sealed class FakeSocket : System.Net.WebSockets.WebSocket
    {
        private WebSocketState _state = WebSocketState.Open;
        public WebSocketCloseStatus? ClosedWith { get; private set; }
        public string? ClosedReason { get; private set; }

        public override WebSocketCloseStatus? CloseStatus => ClosedWith;
        public override string? CloseStatusDescription => ClosedReason;
        public override WebSocketState State => _state;
        public override string? SubProtocol => null;

        public override Task CloseAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken)
        {
            ClosedWith = closeStatus;
            ClosedReason = statusDescription;
            _state = WebSocketState.Closed;
            return Task.CompletedTask;
        }

        public override Task CloseOutputAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken) =>
            CloseAsync(closeStatus, statusDescription, cancellationToken);
        public override void Abort() => _state = WebSocketState.Aborted;
        public override void Dispose() { }
        public override Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public override Task SendAsync(ArraySegment<byte> buffer, WebSocketMessageType messageType, bool endOfMessage, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    [Fact]
    public async Task RegisterAsync_ShouldCloseThePreviousConnection_OfTheSameSession()
    {
        var registry = new ChatConnectionRegistry();
        var first = new FakeSocket();
        var second = new FakeSocket();

        await registry.RegisterAsync(40, first);
        await registry.RegisterAsync(40, second);

        Assert.Equal(WebSocketCloseStatus.PolicyViolation, first.ClosedWith);
        Assert.Equal(WebSocketState.Open, second.State);
    }

    [Fact]
    public async Task RegisterAsync_ShouldNotTouchConnections_OfOtherSessions()
    {
        var registry = new ChatConnectionRegistry();
        var other = new FakeSocket();

        await registry.RegisterAsync(41, other);
        await registry.RegisterAsync(40, new FakeSocket());

        Assert.Equal(WebSocketState.Open, other.State);
    }

    [Fact]
    public async Task Unregister_ShouldReturnTrue_OnlyForTheCurrentConnection()
    {
        var registry = new ChatConnectionRegistry();
        var firstId = await registry.RegisterAsync(40, new FakeSocket());
        var secondId = await registry.RegisterAsync(40, new FakeSocket());

        Assert.False(registry.Unregister(40, firstId));   // a substituída não encerra a sessão
        Assert.True(registry.Unregister(40, secondId));   // a vigente encerra
        Assert.False(registry.Unregister(40, secondId));  // já removida
    }
}
