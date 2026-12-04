using System;
using System.Threading;
using System.Threading.Tasks;

using Dalamud.Plugin.Services;

using XivIpc.Messaging;

namespace ZuneCommon.Ipc;

/// <summary>
/// IPC transport for Linux / Wine environments, where the TinyIpc Windows shared-memory backend is unavailable.
/// Uses XivIpc: a serverless, POSIX-compatible shared-memory bus (futex, shm_open, mmap).
/// Works out of the box in Wine/Proton and connects plugin instances directly.
/// </summary>
public sealed class LinuxIpcTransport : IIpcTransport {
    private readonly UnixSidecarTinyMessageBus? _bus;

    public event Action<BinaryData>? MessageReceived;
    public bool IsAvailable { get; }

    /// <param name="channelName">Name of the IPC channel. Must match across all plugin instances.</param>
    /// <param name="log">Logger for initialization errors.</param>
    /// <param name="maxPayloadSize">Maximum payload size, in bytes.</param>
    public LinuxIpcTransport(string channelName, IPluginLog log, int maxPayloadSize = 1 << 24) {
        try {
            _bus = new UnixSidecarTinyMessageBus(channelName, maxPayloadSize);
            _bus.MessageReceived += OnBusMessageReceived;
            IsAvailable = true;
        } catch (Exception ex) {
            log.Error(ex, "LinuxIpcTransport: XivMessageBus init failed.");
        }
    }

    private void OnBusMessageReceived(object? sender, XivMessageReceivedEventArgs e) {
        MessageReceived?.Invoke(BinaryData.FromBytes(e.Message));
    }

    public Task PublishAsync(BinaryData payload, CancellationToken ct = default) {
        ArgumentNullException.ThrowIfNull(payload);
        ct.ThrowIfCancellationRequested();

        if (!IsAvailable || _bus is null) return Task.CompletedTask;
        return _bus.PublishAsync(payload.ToArray());
    }

    public void Dispose() {
        if (_bus is null) return;
        _bus.MessageReceived -= OnBusMessageReceived;
        _bus.Dispose();
    }
}
