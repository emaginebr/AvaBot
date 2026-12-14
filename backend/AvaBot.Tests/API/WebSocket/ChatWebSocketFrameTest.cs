using System.Net.WebSockets;
using System.Text;
using Xunit;
using AvaBot.API.WebSocket;

namespace AvaBot.Tests.API.WebSocket;

/// <summary>Feature 040 (FR-016): mensagens em varios frames sao remontadas; grandes demais sao descartadas.</summary>
public class ChatWebSocketFrameTest
{
    /// <summary>Entrega uma sequencia de frames pre-definida.</summary>
    private sealed class ScriptedSocket : System.Net.WebSockets.WebSocket
    {
        private readonly Queue<(byte[] Data, bool End, WebSocketMessageType Type)> _frames = new();
        public ScriptedSocket Text(string text, bool end) { _frames.Enqueue((Encoding.UTF8.GetBytes(text), end, WebSocketMessageType.Text)); return this; }
        public ScriptedSocket Close() { _frames.Enqueue((Array.Empty<byte>(), true, WebSocketMessageType.Close)); return this; }

        public override Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer, CancellationToken cancellationToken)
        {
            var (data, end, type) = _frames.Dequeue();
            data.CopyTo(buffer.Array!, buffer.Offset);
            return Task.FromResult(new WebSocketReceiveResult(data.Length, type, end));
        }

        public override WebSocketCloseStatus? CloseStatus => null;
        public override string? CloseStatusDescription => null;
        public override WebSocketState State => WebSocketState.Open;
        public override string? SubProtocol => null;
        public override void Abort() { }
        public override Task CloseAsync(WebSocketCloseStatus s, string? d, CancellationToken c) => Task.CompletedTask;
        public override Task CloseOutputAsync(WebSocketCloseStatus s, string? d, CancellationToken c) => Task.CompletedTask;
        public override void Dispose() { }
        public override Task SendAsync(ArraySegment<byte> b, WebSocketMessageType t, bool e, CancellationToken c) => Task.CompletedTask;
    }

    [Fact]
    public async Task ReceiveTextAsync_ShouldJoinFrames()
    {
        var ws = new ScriptedSocket().Text("{\"type\":", false).Text("\"message\"}", true);

        var (closed, text) = await ChatWebSocketHandler.ReceiveTextAsync(ws, 1024);

        Assert.False(closed);
        Assert.Equal("{\"type\":\"message\"}", text);
    }

    [Fact]
    public async Task ReceiveTextAsync_ShouldDropAMessageAboveTheLimit_AndKeepReadingTheNextOne()
    {
        var ws = new ScriptedSocket().Text(new string('a', 30), false).Text(new string('b', 30), true).Text("ok", true);

        var (_, tooBig) = await ChatWebSocketHandler.ReceiveTextAsync(ws, 40);
        var (_, next) = await ChatWebSocketHandler.ReceiveTextAsync(ws, 40);

        Assert.Null(tooBig);
        Assert.Equal("ok", next);
    }

    [Fact]
    public async Task ReceiveTextAsync_ShouldReportClose()
    {
        var (closed, _) = await ChatWebSocketHandler.ReceiveTextAsync(new ScriptedSocket().Close(), 1024);

        Assert.True(closed);
    }
}
