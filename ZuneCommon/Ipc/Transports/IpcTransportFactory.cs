using System.Runtime.InteropServices;

using Dalamud.Plugin.Services;

namespace ZuneCommon.Ipc;

public static class IpcTransportFactory {
    /// <summary>
    /// Creates the transport for the host platform: <see cref="LinuxIpcTransport"/> on Linux/FreeBSD (Wine/Proton),
    /// <see cref="TinyIpcTransport"/> on Windows.
    /// </summary>
    /// <param name="channelName">Name of the IPC channel. Must match across all plugin instances.</param>
    public static IIpcTransport CreateForHost(string channelName, IPluginLog log) {
        var platform = Dalamud.Utility.Util.GetHostPlatform();
        return platform == OSPlatform.Linux || platform == OSPlatform.FreeBSD
            ? new LinuxIpcTransport(channelName, log)
            : new TinyIpcTransport(channelName, log);
    }
}
