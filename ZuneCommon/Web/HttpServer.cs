using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

using Dalamud.Plugin.Services;

using ZuneCommon.Web.WebSockets;

namespace ZuneCommon.Web;

public sealed class HttpServerOptions {
    /// <summary>Loopback by default: remote callers come in through a tunnel (<see cref="RemoteControl.TunnelService"/>).</summary>
    public IPAddress Address { get; init; } = IPAddress.Loopback;

    /// <summary>0 binds any free port; read it back from <see cref="HttpServer.Port"/>.</summary>
    public int Port { get; init; }

    public int MaxHeaderBytes { get; init; } = 16 * 1024;

    public int MaxBodyBytes { get; init; } = 64 * 1024;

    /// <summary>Sent with every response unless the response sets the same header.</summary>
    public IReadOnlyDictionary<string, string> DefaultHeaders { get; init; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Cache-Control"] = "no-store" };

    public WebSocketSessionOptions WebSocket { get; init; } = new();

    /// <summary>Optional: unexpected failures are logged here. Null in tests.</summary>
    public IPluginLog? Log { get; init; }

    /// <summary>Log prefix, e.g. <c>RemoteControl</c>.</summary>
    public string LogName { get; init; } = "Http";
}

/// <summary>
/// Minimal HTTP/1.1 server on a <see cref="TcpListener"/>: one request per connection (<c>Connection: close</c>),
/// requests routed by <see cref="HttpRouter"/>, and WebSocket upgrades on the same port. It does not use
/// <see cref="HttpListener"/>, so it needs neither http.sys nor a URL reservation, and it keeps full control of the
/// headers (tunnels rewrite their casing).
/// </summary>
public sealed class HttpServer : IDisposable {
    private readonly HttpRouter _router;
    private readonly HttpServerOptions _options;
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cancellation = new();
    private readonly ConcurrentDictionary<Guid, WebSocketSession> _webSockets = new();
    private Task? _acceptLoop;

    public HttpServer(HttpRouter router, HttpServerOptions options) {
        if (options.Port is < 0 or > 65535)
            throw new ArgumentOutOfRangeException(nameof(options), "Port must be between 0 and 65535.");

        _router = router;
        _options = options;
        _listener = new TcpListener(options.Address, options.Port);
    }

    public bool IsListening { get; private set; }

    /// <summary>The bound port; differs from the configured one when that was 0.</summary>
    public int Port => IsListening ? ((IPEndPoint)_listener.LocalEndpoint).Port : _options.Port;

    /// <summary>Recent callers, updated on every request.</summary>
    public ActiveClientTracker Clients { get; } = new();

    /// <summary>Snapshot of the open WebSocket connections, across all WebSocket routes.</summary>
    public IReadOnlyCollection<WebSocketSession> WebSockets => _webSockets.Values.ToArray();

    /// <summary>Binds the port and starts accepting.</summary>
    /// <exception cref="SocketException">The port is in use (<see cref="SocketError.AddressAlreadyInUse"/>) or not allowed.</exception>
    public void Start() {
        _listener.Start();
        IsListening = true;
        _acceptLoop = Task.Run(AcceptLoopAsync);
    }

    private async Task AcceptLoopAsync() {
        while (!_cancellation.IsCancellationRequested) {
            TcpClient client;
            try {
                client = await _listener.AcceptTcpClientAsync(_cancellation.Token);
            } catch (OperationCanceledException) {
                return;
            } catch (ObjectDisposedException) when (_cancellation.IsCancellationRequested) {
                return;
            } catch (SocketException) when (_cancellation.IsCancellationRequested) {
                return;
            } catch (SocketException exception) {
                // e.g. the peer reset before the accept completed; keep listening
                _options.Log?.Debug(exception, $"[{_options.LogName}] Accept failed.");
                continue;
            }

            _ = Task.Run(() => HandleConnectionSafeAsync(client));
        }
    }

    /// <summary>
    /// Runs one connection as a fire-and-forget task. When the client has already gone (closed tab, tunnel drop),
    /// writing the response throws; nothing observes this task, so swallow that here.
    /// </summary>
    private async Task HandleConnectionSafeAsync(TcpClient client) {
        try {
            await HandleConnectionAsync(client);
        } catch (Exception exception) when (IsDisconnect(exception)) {
            // The client disconnected before the response was written.
        } catch (Exception exception) {
            _options.Log?.Error(exception, $"[{_options.LogName}] Unexpected connection failure.");
        }
    }

    private async Task HandleConnectionAsync(TcpClient client) {
        using (client) {
            var stream = client.GetStream();
            var socketAddress = client.Client.RemoteEndPoint is IPEndPoint endPoint
                ? endPoint.Address.ToString()
                : "unknown";

            HttpRequest request;
            try {
                request = await ReadRequestAsync(stream, socketAddress);
            } catch (HttpException exception) {
                await WriteResponseAsync(stream, HttpResponse.Error(exception.StatusCode, exception.Code, exception.Message));
                return;
            }

            Clients.Touch(request.ClientAddress, request.UserAgent);

            HttpResponse response;
            try {
                var result = await _router.DispatchAsync(request);
                if (result.WebSocket != null) {
                    await AcceptWebSocketAsync(stream, request, result.WebSocket);
                    return;
                }

                response = result.Response!;
            } catch (HttpException exception) {
                response = HttpResponse.Error(exception.StatusCode, exception.Code, exception.Message);
            } catch (JsonException) {
                response = HttpResponse.Error(400, "invalid_request", "Request body is not valid JSON.");
            } catch (OperationCanceledException) when (_cancellation.IsCancellationRequested) {
                return; // server shutdown; the connection is being discarded
            } catch (IOException exception) when (exception.InnerException is SocketException) {
                return; // the client disconnected prematurely
            } catch (Exception exception) {
                _options.Log?.Error(exception, $"[{_options.LogName}] {request.Method} {request.Path} failed.");
                response = HttpResponse.Error(500, "internal_error", "Request failed.");
            }

            await WriteResponseAsync(stream, response);
        }
    }

    private async Task AcceptWebSocketAsync(NetworkStream stream, HttpRequest request, WebSocketHandler handler) {
        if (!WebSocketHandshake.IsUpgradeRequest(request.Method, request.Headers)) {
            await WriteResponseAsync(stream, HttpResponse.Error(400, "invalid_request", "Expected a WebSocket upgrade request."));
            return;
        }

        var acceptKey = WebSocketHandshake.ComputeAcceptKey(request.Headers["Sec-WebSocket-Key"]);
        await stream.WriteAsync(WebSocketHandshake.BuildHandshakeResponse(acceptKey), _cancellation.Token);
        await stream.FlushAsync(_cancellation.Token);

        using var socket = WebSocket.CreateFromStream(stream, new WebSocketCreationOptions {
            IsServer = true,
            KeepAliveInterval = _options.WebSocket.KeepAliveInterval,
        });
        var session = new WebSocketSession(
            socket, request.ClientAddress, request.UserAgent, request, _options.WebSocket, _cancellation.Token, _options.Log);

        _webSockets[session.Id] = session;
        try {
            await handler(session);
        } catch (Exception exception) when (!IsDisconnect(exception)) {
            _options.Log?.Error(exception, $"[{_options.LogName}] WebSocket {request.Path} failed.");
        } finally {
            _webSockets.TryRemove(session.Id, out _);
            if (socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
                session.Abort();
        }
    }

    private async Task<HttpRequest> ReadRequestAsync(NetworkStream stream, string socketAddress) {
        var cancellationToken = _cancellation.Token;

        // One byte at a time: nothing past the blank line may be consumed, since after a WebSocket upgrade the
        // same stream carries the frames.
        var headerBytes = new List<byte>(512);
        var buffer = new byte[1];
        while (true) {
            if (headerBytes.Count >= _options.MaxHeaderBytes)
                throw new HttpException(400, "invalid_request", "Request headers are too large.");

            var read = await stream.ReadAsync(buffer, cancellationToken);
            if (read == 0)
                throw new HttpException(400, "invalid_request", "Request ended before headers were complete.");

            headerBytes.Add(buffer[0]);
            var count = headerBytes.Count;
            if (count >= 4 &&
                headerBytes[count - 4] == '\r' &&
                headerBytes[count - 3] == '\n' &&
                headerBytes[count - 2] == '\r' &&
                headerBytes[count - 1] == '\n') {
                break;
            }
        }

        var lines = Encoding.ASCII.GetString(headerBytes.ToArray()).Split("\r\n");

        var requestLine = lines[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (requestLine.Length != 3 || !requestLine[2].StartsWith("HTTP/1.", StringComparison.Ordinal))
            throw new HttpException(400, "invalid_request", "Invalid HTTP request line.");

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines[1..]) {
            if (line.Length == 0)
                continue;

            var separator = line.IndexOf(':');
            if (separator <= 0)
                throw new HttpException(400, "invalid_request", "Invalid HTTP request header.");

            headers[line[..separator].Trim()] = line[(separator + 1)..].Trim();
        }

        var contentLength = 0;
        if (headers.TryGetValue("Content-Length", out var lengthValue) &&
            (!int.TryParse(lengthValue, out contentLength) || contentLength < 0 || contentLength > _options.MaxBodyBytes)) {
            throw new HttpException(400, "invalid_request", "Invalid request body length.");
        }

        var body = new byte[contentLength];
        var offset = 0;
        while (offset < body.Length) {
            var read = await stream.ReadAsync(body.AsMemory(offset), cancellationToken);
            if (read == 0)
                throw new HttpException(400, "invalid_request", "Request body ended early.");
            offset += read;
        }

        return new HttpRequest(
            requestLine[0].ToUpperInvariant(), requestLine[1], headers, body, socketAddress, cancellationToken);
    }

    private async Task WriteResponseAsync(NetworkStream stream, HttpResponse response) {
        var header = new StringBuilder()
            .Append("HTTP/1.1 ").Append(response.StatusCode).Append(' ')
            .Append(HttpResponse.ReasonPhrase(response.StatusCode)).Append("\r\n")
            .Append("Content-Length: ").Append(response.Body.Length).Append("\r\n")
            .Append("Content-Type: ").Append(response.ContentType).Append("\r\n");

        foreach (var (name, value) in _options.DefaultHeaders) {
            if (!response.Headers.ContainsKey(name))
                AppendHeader(header, name, value);
        }

        foreach (var (name, value) in response.Headers)
            AppendHeader(header, name, value);

        header.Append("Connection: close\r\n\r\n");

        await stream.WriteAsync(Encoding.ASCII.GetBytes(header.ToString()));
        if (response.Body.Length > 0)
            await stream.WriteAsync(response.Body);

        await stream.FlushAsync();
    }

    private static void AppendHeader(StringBuilder header, string name, string value) {
        // the response is hand-built: a CR or LF would let a value inject headers
        if (name.AsSpan().IndexOfAny('\r', '\n') >= 0 || value.AsSpan().IndexOfAny('\r', '\n') >= 0)
            return;

        if (name.Equals("Content-Length", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("Content-Type", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("Connection", StringComparison.OrdinalIgnoreCase)) {
            return;
        }

        header.Append(name).Append(": ").Append(value).Append("\r\n");
    }

    private static bool IsDisconnect(Exception exception) =>
        exception is IOException { InnerException: SocketException }
            or SocketException
            or ObjectDisposedException
            or OperationCanceledException
            or WebSocketException;

    public void Dispose() {
        if (_cancellation.IsCancellationRequested)
            return;

        IsListening = false;
        _cancellation.Cancel();
        _listener.Stop();

        foreach (var session in _webSockets.Values)
            session.Abort();
        _webSockets.Clear();
        // _cancellation is not disposed: connection tasks may still read its token, and without a WaitHandle it
        // holds no unmanaged state.
    }
}
