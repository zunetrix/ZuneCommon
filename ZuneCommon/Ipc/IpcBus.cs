using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

using Dalamud.Plugin.Services;

namespace ZuneCommon.Ipc;

/// <summary>
/// Core message bus: owns the async publish queue, the handler registry, and message dispatch.
/// Transport-agnostic - the actual wire is provided by <see cref="IIpcTransport"/>.
/// Payloads are <typeparamref name="TMessage"/> serialized with protobuf and gzip-compressed
/// (see <see cref="Serialize"/>).
/// </summary>
/// <typeparam name="TMessage">The plugin's protobuf message contract.</typeparam>
/// <typeparam name="TType">The plugin's enum of message types.</typeparam>
public sealed class IpcBus<TMessage, TType> : IDisposable
    where TMessage : IIpcMessage<TType>
    where TType : struct, Enum {
    private readonly IIpcTransport _transport;
    private readonly IPluginLog _log;
    private readonly Channel<(byte[] data, bool includeSelf)> _channel =
        Channel.CreateUnbounded<(byte[], bool)>(new UnboundedChannelOptions { SingleReader = true });
    private readonly CancellationTokenSource _cts = new();
    // Concurrent: handlers may be registered while the transport already delivers messages.
    private readonly ConcurrentDictionary<TType, Action<TMessage>> _handlers = new();

    public bool IsAvailable => _transport.IsAvailable;

    public IpcBus(IIpcTransport transport, IPluginLog log) {
        _transport = transport;
        _log = log;
        _transport.MessageReceived += OnTransportMessageReceived;
        Task.Run(() => ProcessPublishQueue(_cts.Token));
    }

    /// <summary>Serializes a message to the wire format: protobuf, then gzip.</summary>
    public static byte[] Serialize(TMessage message) => message.ProtoSerialize().Compress();

    /// <summary>Reverses <see cref="Serialize"/>.</summary>
    public static TMessage Deserialize(byte[] data) => data.Decompress().ProtoDeserialize<TMessage>();

    /// <summary>
    /// Registers a handler for a specific message type.
    /// Only one handler per type is supported; later registrations overwrite earlier ones.
    /// </summary>
    public void RegisterHandler(TType type, Action<TMessage> handler) {
        _handlers[type] = handler;
    }

    /// <summary>
    /// Registers every method of <paramref name="instance"/> (public or not) marked with
    /// <see cref="IpcHandleAttribute"/> whose message type is a <typeparamref name="TType"/>.
    /// Methods must have the signature <c>void Handler(TMessage message)</c>.
    /// </summary>
    public void RegisterHandlers(object instance) {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        foreach (var method in instance.GetType().GetMethods(flags)) {
            if (method.GetCustomAttribute<IpcHandleAttribute>() is not { MessageType: TType type })
                continue;

            var handler = (Action<TMessage>)Delegate.CreateDelegate(typeof(Action<TMessage>), instance, method);
            RegisterHandler(type, handler);
        }
    }

    /// <summary>Registers the <see cref="IpcHandleAttribute"/> methods of every handler (see <see cref="RegisterHandlers(object)"/>).</summary>
    public void RegisterHandlers(IEnumerable<IIpcHandler> handlers) {
        foreach (var handler in handlers)
            RegisterHandlers((object)handler);
    }

    /// <summary>
    /// Enqueues a serialized payload for publishing. Fire-and-forget.
    /// </summary>
    /// <param name="serialized">The output of <see cref="Serialize"/>.</param>
    /// <param name="includeSelf">When <c>true</c>, the message is also dispatched locally after publishing.</param>
    public void Broadcast(byte[] serialized, bool includeSelf = false) {
        if (!IsAvailable) return;
        _channel.Writer.TryWrite((serialized, includeSelf));
    }

    /// <summary>
    /// Publishes immediately, bypassing the queue, and blocks up to <paramref name="timeout"/>.
    /// Used during shutdown, when the queue worker is about to be cancelled.
    /// </summary>
    public void PublishNow(byte[] serialized, TimeSpan timeout) {
        if (!IsAvailable) return;
        try {
            _transport.PublishAsync(new BinaryData(serialized)).Wait(timeout);
        } catch (Exception ex) {
            _log.Warning(ex, "IpcBus: error publishing message immediately");
        }
    }

    private void OnTransportMessageReceived(BinaryData payload) {
        try {
            Dispatch(Deserialize(payload.ToArray()));
        } catch (Exception ex) {
            _log.Error(ex, "IpcBus: error processing incoming message");
        }
    }

    private void Dispatch(TMessage message) {
        if (_handlers.TryGetValue(message.MessageType, out var handler))
            handler(message);
        else
            _log.Warning($"IpcBus: no handler registered for {message.MessageType}");
    }

    private async Task ProcessPublishQueue(CancellationToken ct) {
        _log.Information("IpcBus: publish worker started");
        try {
            await foreach (var (data, includeSelf) in _channel.Reader.ReadAllAsync(ct)) {
                try {
                    await _transport.PublishAsync(new BinaryData(data), ct);
                    if (includeSelf)
                        Dispatch(Deserialize(data));
                } catch (Exception ex) {
                    _log.Warning(ex, "IpcBus: error publishing message");
                }
            }
        } catch (OperationCanceledException) { }
        _log.Information("IpcBus: publish worker stopped");
    }

    private int _disposed;

    /// <summary>Stops the publish worker and the transport. Safe to call more than once.</summary>
    public void Dispose() {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;

        _cts.Cancel();
        _channel.Writer.Complete();
        _transport.MessageReceived -= OnTransportMessageReceived;
        _transport.Dispose();
        _cts.Dispose();
    }
}
