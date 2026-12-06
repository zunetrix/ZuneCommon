using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace ZuneCommon.Web.WebSockets;

/// <summary>
/// Keeps the connections of one WebSocket route and fans messages out to them. Mount it with
/// <c>router.MapWebSocket("/ws", hub.HandleAsync, auth)</c>.
/// </summary>
public sealed class WebSocketHub : IDisposable {
    private readonly ConcurrentDictionary<Guid, WebSocketSession> _sessions = new();
    private readonly Func<WebSocketSession, WebSocketMessage, Task> _onMessage;

    /// <param name="onMessage">Called for every message of every connection; see <see cref="WebSocketSession.RunAsync"/>.</param>
    public WebSocketHub(Func<WebSocketSession, WebSocketMessage, Task> onMessage) {
        _onMessage = onMessage;
    }

    public int Count => _sessions.Count;

    /// <summary>Snapshot of the open connections.</summary>
    public IReadOnlyCollection<WebSocketSession> Sessions => _sessions.Values.ToArray();

    /// <summary>Raised (on a thread-pool thread) before the first message of a connection is read.</summary>
    public event Action<WebSocketSession>? Connected;

    /// <summary>Raised (on a thread-pool thread) when a connection has ended.</summary>
    public event Action<WebSocketSession>? Disconnected;

    /// <summary>Runs <paramref name="session"/> until it closes. Pass it to <see cref="HttpRouter.MapWebSocket"/>.</summary>
    public async Task HandleAsync(WebSocketSession session) {
        _sessions[session.Id] = session;
        try {
            Connected?.Invoke(session);
            await session.RunAsync(_onMessage);
        } finally {
            _sessions.TryRemove(session.Id, out _);
            Disconnected?.Invoke(session);
        }
    }

    /// <summary>Queues a text message to every connection; returns how many accepted it.</summary>
    public int BroadcastText(string text) => Broadcast(Encoding.UTF8.GetBytes(text), binary: false);

    public int BroadcastJson<T>(T value, JsonSerializerOptions? options = null) =>
        Broadcast(JsonSerializer.SerializeToUtf8Bytes(value, options ?? HttpResponse.DefaultJsonOptions), binary: false);

    public int BroadcastBinary(byte[] data) => Broadcast(data, binary: true);

    private int Broadcast(byte[] payload, bool binary) {
        var sent = 0;
        foreach (var session in _sessions.Values) {
            // the payload is only read by the send pumps, so one array serves every connection
            if (session.TryQueue(payload, binary))
                sent++;
        }

        return sent;
    }

    /// <summary>Closes every connection.</summary>
    public void Dispose() {
        foreach (var session in _sessions.Values)
            session.Close(System.Net.WebSockets.WebSocketCloseStatus.EndpointUnavailable, "server stopping");
    }
}
