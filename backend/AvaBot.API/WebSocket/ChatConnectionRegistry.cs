using System.Collections.Concurrent;
using System.Net.WebSockets;

namespace AvaBot.API.WebSocket;

/// <summary>
/// Feature 040 (FR-004): uma conexão ativa por sessão. Uma conexão nova fecha a anterior (outra aba ou recarga da
/// página), e só a conexão vigente encerra a sessão ao sair. Em memória: a API roda com uma réplica.
/// </summary>
public class ChatConnectionRegistry
{
    private readonly ConcurrentDictionary<long, (System.Net.WebSockets.WebSocket Socket, Guid Id)> _connections = new();

    /// <summary>Registra a conexão da sessão, fecha a anterior e devolve o id desta conexão.</summary>
    public async Task<Guid> RegisterAsync(long sessionId, System.Net.WebSockets.WebSocket socket)
    {
        var id = Guid.NewGuid();
        var previous = default((System.Net.WebSockets.WebSocket Socket, Guid Id));
        _connections.AddOrUpdate(
            sessionId,
            _ => (socket, id),
            (_, current) => { previous = current; return (socket, id); });

        if (previous.Socket is { State: WebSocketState.Open or WebSocketState.CloseReceived } old)
        {
            try
            {
                await old.CloseAsync(WebSocketCloseStatus.PolicyViolation, "conversa aberta em outra aba", CancellationToken.None);
            }
            catch (Exception ex) when (ex is WebSocketException or ObjectDisposedException or InvalidOperationException)
            {
                // A conexão antiga já caiu; nada a fechar.
            }
        }

        return id;
    }

    /// <summary>Remove a conexão se ainda for a vigente; devolve se era (só então a sessão deve ser encerrada).</summary>
    public bool Unregister(long sessionId, Guid connectionId) =>
        _connections.TryGetValue(sessionId, out var current)
        && current.Id == connectionId
        && _connections.TryRemove(new KeyValuePair<long, (System.Net.WebSockets.WebSocket, Guid)>(sessionId, current));
}
