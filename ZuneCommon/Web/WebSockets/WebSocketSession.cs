using System;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

using Dalamud.Plugin.Services;

namespace ZuneCommon.Web.WebSockets;

public sealed class WebSocketSessionOptions {
    /// <summary>Larger incoming messages close the connection with <see cref="WebSocketCloseStatus.MessageTooBig"/>.</summary>
    public int MaxMessageBytes { get; init; } = 1024 * 1024;

    /// <summary>Frames waiting to be sent. When full, <c>TrySend*</c> returns false and <c>Send*Async</c> waits.</summary>
    public int SendQueueCapacity { get; init; } = 256;

    public TimeSpan KeepAliveInterval { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>How long <see cref="WebSocketSession.Close"/> waits for the peer before aborting.</summary>
    public TimeSpan CloseTimeout { get; init; } = TimeSpan.FromSeconds(5);
}

/// <summary>One complete message (fragments already joined).</summary>
public readonly record struct WebSocketMessage(WebSocketMessageType Type, byte[] Data) {
    public bool IsText => Type == WebSocketMessageType.Text;

    public string Text => Encoding.UTF8.GetString(Data);

    /// <summary>Deserializes a text message as JSON; null when it is not valid JSON.</summary>
    public T? ReadJson<T>(JsonSerializerOptions? options = null) {
        try {
            return JsonSerializer.Deserialize<T>(Data, options ?? HttpResponse.DefaultJsonOptions);
        } catch (JsonException) {
            return default;
        }
    }
}

/// <summary>
/// One WebSocket connection, server or client side. <see cref="RunAsync"/> runs a receive pump (fragments joined
/// up to <see cref="WebSocketSessionOptions.MaxMessageBytes"/>) and a send pump fed by a queue: a WebSocket allows
/// only one SendAsync at a time, so every send, including the close frame, goes through that single writer.
/// The send methods are safe to call from any thread.
/// </summary>
public sealed class WebSocketSession {
    private readonly WebSocket _socket;
    private readonly WebSocketSessionOptions _options;
    private readonly CancellationToken _aborted;
    private readonly IPluginLog? _log;
    private readonly Channel<OutgoingFrame> _sendQueue;

    private volatile string? _closeDescription;
    private WebSocketCloseStatus _closeStatus;

    /// <param name="socket">An open socket: accepted by <see cref="HttpServer"/>, or a connected client socket.</param>
    /// <param name="aborted">Ends the pumps, e.g. on server shutdown.</param>
    public WebSocketSession(
        WebSocket socket,
        string remoteAddress,
        string userAgent,
        HttpRequest? request = null,
        WebSocketSessionOptions? options = null,
        CancellationToken aborted = default,
        IPluginLog? log = null) {
        _socket = socket;
        _options = options ?? new WebSocketSessionOptions();
        _aborted = aborted;
        _log = log;
        _sendQueue = Channel.CreateBounded<OutgoingFrame>(new BoundedChannelOptions(_options.SendQueueCapacity) {
            SingleReader = true,
            FullMode = BoundedChannelFullMode.Wait,
        });
        RemoteAddress = remoteAddress;
        UserAgent = userAgent;
        Request = request;
    }

    public Guid Id { get; } = Guid.NewGuid();

    public string RemoteAddress { get; }

    public string UserAgent { get; }

    /// <summary>The upgrade request on the server side (query string, headers), or null for a client socket.</summary>
    public HttpRequest? Request { get; }

    public DateTime ConnectedAt { get; } = DateTime.Now;

    /// <summary>Last time a frame arrived.</summary>
    public DateTime LastActivity { get; private set; } = DateTime.Now;

    public WebSocketState State => _socket.State;

    public bool IsOpen => _socket.State == WebSocketState.Open && _closeDescription == null;

    /// <summary>Free slot for the owner's per-connection state (identity, role...).</summary>
    public object? Tag { get; set; }

    public bool TrySendText(string text) => TryQueue(Encoding.UTF8.GetBytes(text), binary: false);

    public bool TrySendJson<T>(T value, JsonSerializerOptions? options = null) =>
        TryQueue(JsonSerializer.SerializeToUtf8Bytes(value, options ?? HttpResponse.DefaultJsonOptions), binary: false);

    public bool TrySendBinary(byte[] data) => TryQueue(data, binary: true);

    /// <summary>Queues a text message, waiting while the queue is full. False once the session is closing.</summary>
    public Task<bool> SendTextAsync(string text, CancellationToken cancellationToken = default) =>
        QueueAsync(Encoding.UTF8.GetBytes(text), binary: false, cancellationToken);

    /// <summary>
    /// Queues a binary message, waiting while the queue is full: use it for data that must not be dropped (file
    /// chunks). False once the session is closing.
    /// </summary>
    public Task<bool> SendBinaryAsync(byte[] data, CancellationToken cancellationToken = default) =>
        QueueAsync(data, binary: true, cancellationToken);

    /// <summary>
    /// Orderly close: frames already queued are sent first, then the close frame. Aborts if the peer does not
    /// answer within <see cref="WebSocketSessionOptions.CloseTimeout"/>.
    /// </summary>
    public void Close(WebSocketCloseStatus status = WebSocketCloseStatus.NormalClosure, string description = "bye") {
        if (_closeDescription != null)
            return;

        _closeStatus = status;
        _closeDescription = description;
        _sendQueue.Writer.TryComplete();

        _ = Task.Delay(_options.CloseTimeout).ContinueWith(_ => {
            if (_socket.State != WebSocketState.Closed)
                Abort();
        }, TaskScheduler.Default);
    }

    /// <summary>Kills the connection without a close handshake.</summary>
    public void Abort() {
        _sendQueue.Writer.TryComplete();
        try {
            _socket.Abort();
        } catch {
            // already gone
        }
    }

    /// <summary>
    /// Runs the pumps until the connection ends. <paramref name="onMessage"/> runs on a thread-pool thread, one
    /// message at a time; marshal to the framework thread where needed. Its exceptions are logged and the
    /// connection stays open.
    /// </summary>
    public async Task RunAsync(Func<WebSocketSession, WebSocketMessage, Task> onMessage) {
        var sendPump = SendPumpAsync();
        try {
            await ReceivePumpAsync(onMessage);
        } finally {
            _sendQueue.Writer.TryComplete();
            await sendPump;
        }
    }

    internal bool TryQueue(byte[] payload, bool binary) =>
        _closeDescription == null && _sendQueue.Writer.TryWrite(new OutgoingFrame(payload, binary));

    private async Task<bool> QueueAsync(byte[] payload, bool binary, CancellationToken cancellationToken) {
        if (_closeDescription != null)
            return false;

        try {
            await _sendQueue.Writer.WriteAsync(new OutgoingFrame(payload, binary), cancellationToken);
            return true;
        } catch (ChannelClosedException) {
            return false;
        }
    }

    private async Task SendPumpAsync() {
        try {
            await foreach (var frame in _sendQueue.Reader.ReadAllAsync(_aborted)) {
                if (_socket.State != WebSocketState.Open)
                    return;

                await _socket.SendAsync(
                    frame.Payload,
                    frame.Binary ? WebSocketMessageType.Binary : WebSocketMessageType.Text,
                    endOfMessage: true,
                    _aborted);
            }

            // Queue completed: send a requested close after the last frame. CloseOutputAsync only sends the close
            // frame, so it does not collide with the receive pump waiting for the peer's answer.
            if (_closeDescription is { } description &&
                _socket.State is WebSocketState.Open or WebSocketState.CloseReceived) {
                await _socket.CloseOutputAsync(_closeStatus, description, _aborted);
            }
        } catch (OperationCanceledException) {
        } catch (WebSocketException) {
        } catch (ObjectDisposedException) {
        } catch (IOException) {
        }
    }

    private async Task ReceivePumpAsync(Func<WebSocketSession, WebSocketMessage, Task> onMessage) {
        var buffer = new byte[16 * 1024];
        using var message = new MemoryStream();

        while (_socket.State is WebSocketState.Open or WebSocketState.CloseSent && !_aborted.IsCancellationRequested) {
            WebSocketReceiveResult result;
            try {
                result = await _socket.ReceiveAsync(buffer, _aborted);
            } catch (Exception exception) when (exception is OperationCanceledException or WebSocketException
                                                     or ObjectDisposedException or IOException) {
                return;
            }

            LastActivity = DateTime.Now;

            if (result.MessageType == WebSocketMessageType.Close) {
                // The peer closed: the send pump answers after draining, so the close frame never races a send.
                Close(WebSocketCloseStatus.NormalClosure, "bye");
                return;
            }

            message.Write(buffer, 0, result.Count);
            if (message.Length > _options.MaxMessageBytes) {
                Close(WebSocketCloseStatus.MessageTooBig, "message too big");
                return;
            }

            if (!result.EndOfMessage)
                continue;

            var data = message.ToArray();
            message.SetLength(0);

            try {
                await onMessage(this, new WebSocketMessage(result.MessageType, data));
            } catch (Exception exception) {
                _log?.Error(exception, $"[WebSocket] Message handler failed ({RemoteAddress}).");
            }
        }
    }

    private readonly record struct OutgoingFrame(byte[] Payload, bool Binary);
}
