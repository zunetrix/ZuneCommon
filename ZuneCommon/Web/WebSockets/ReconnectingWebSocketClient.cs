using System;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;

using Dalamud.Plugin.Services;

namespace ZuneCommon.Web.WebSockets;

public sealed class ReconnectingWebSocketClientOptions {
    public TimeSpan ReconnectDelay { get; init; } = TimeSpan.FromSeconds(4);

    /// <summary>Runs before each connection attempt, e.g. to set request headers.</summary>
    public Func<ClientWebSocket, Task>? Configure { get; init; }

    public WebSocketSessionOptions Session { get; init; } = new();

    public IPluginLog? Log { get; init; }

    /// <summary>Log prefix, e.g. <c>RemoteClient</c>.</summary>
    public string LogName { get; init; } = "WebSocketClient";
}

/// <summary>
/// Keeps a WebSocket connection to a server, reconnecting after <see cref="ReconnectingWebSocketClientOptions.ReconnectDelay"/>
/// whenever it drops. Each connection is a <see cref="WebSocketSession"/>, so sending works as on the server side.
/// </summary>
public sealed class ReconnectingWebSocketClient : IDisposable {
    private readonly Uri _url;
    private readonly Func<WebSocketSession, WebSocketMessage, Task> _onMessage;
    private readonly ReconnectingWebSocketClientOptions _options;
    private readonly CancellationTokenSource _cancellation = new();
    // Guards _socket and _disposed: the connect loop swaps the socket while Dispose may abort it from another thread.
    private readonly object _gate = new();
    private ClientWebSocket? _socket;
    private bool _disposed;
    private Task? _loop;

    public ReconnectingWebSocketClient(
        Uri url,
        Func<WebSocketSession, WebSocketMessage, Task> onMessage,
        ReconnectingWebSocketClientOptions? options = null) {
        _url = url;
        _onMessage = onMessage;
        _options = options ?? new ReconnectingWebSocketClientOptions();
    }

    /// <summary>The current connection, or null between connections.</summary>
    public WebSocketSession? Session { get; private set; }

    public bool IsConnected => Session?.IsOpen == true;

    public string StatusMessage { get; private set; } = "Stopped";

    /// <summary>Raised (on a thread-pool thread) when a connection opens, before its first message.</summary>
    public event Action<WebSocketSession>? Connected;

    /// <summary>Raised (on a thread-pool thread) when a connection ends.</summary>
    public event Action<WebSocketSession>? Disconnected;

    public void Start() {
        lock (_gate) {
            if (_disposed || _loop != null)
                return;
            _loop = Task.Run(() => ConnectLoopAsync(_cancellation.Token));
        }
    }

    private async Task ConnectLoopAsync(CancellationToken cancellationToken) {
        var displayUrl = _url.GetLeftPart(UriPartial.Path); // never log the token in the query string

        while (!cancellationToken.IsCancellationRequested) {
            var socket = new ClientWebSocket();
            lock (_gate) {
                if (_disposed) {
                    socket.Dispose();
                    break;
                }
                _socket?.Dispose();
                _socket = socket;
            }

            socket.Options.KeepAliveInterval = _options.Session.KeepAliveInterval;

            try {
                if (_options.Configure != null)
                    await _options.Configure(socket);

                StatusMessage = "Connecting...";
                await socket.ConnectAsync(_url, cancellationToken);

                var session = new WebSocketSession(
                    socket, _url.Authority, "server", null, _options.Session, cancellationToken, _options.Log);
                Session = session;
                StatusMessage = "Connected";
                _options.Log?.Information($"[{_options.LogName}] Connected to {displayUrl}");

                try {
                    Connected?.Invoke(session);
                    await session.RunAsync(_onMessage);
                } finally {
                    Session = null;
                    Disconnected?.Invoke(session);
                }
            } catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) {
                break;
            } catch (Exception exception) {
                StatusMessage = $"Error: {exception.Message}";
                _options.Log?.Warning(exception, $"[{_options.LogName}] Connection error.");
            }

            if (cancellationToken.IsCancellationRequested)
                break;

            var delay = _options.ReconnectDelay;
            StatusMessage = $"Reconnecting in {delay.TotalSeconds:0} s...";
            try {
                await Task.Delay(delay, cancellationToken);
            } catch (OperationCanceledException) {
                break;
            }
        }

        StatusMessage = "Stopped";
    }

    /// <summary>
    /// The WebSocket URL for a server given as an http(s) or ws(s) URL: <c>https://host/</c> with path <c>/ws</c>
    /// gives <c>wss://host/ws?token=...</c>.
    /// </summary>
    public static Uri BuildUrl(string serverUrl, string path, string? token = null) {
        var builder = new UriBuilder(serverUrl.Trim());
        builder.Scheme = builder.Scheme switch {
            "https" or "wss" => "wss",
            _ => "ws",
        };
        // ports carry over: 80/443 are also the ws/wss defaults
        builder.Path = builder.Path.TrimEnd('/') + "/" + path.TrimStart('/');
        builder.Query = string.IsNullOrWhiteSpace(token) ? string.Empty : "token=" + Uri.EscapeDataString(token);
        return builder.Uri;
    }

    public void Dispose() {
        lock (_gate) {
            if (_disposed)
                return;
            _disposed = true;
            _cancellation.Cancel();
            try {
                _socket?.Abort();
            } catch {
                // already gone
            }
            _socket?.Dispose();
            _socket = null;
        }
        StatusMessage = "Stopped";
    }
}
