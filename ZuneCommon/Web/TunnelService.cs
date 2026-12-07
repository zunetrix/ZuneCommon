using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ZuneCommon.Web;

public enum TunnelStatus {
    Stopped,
    Starting,
    Running,
    Error,
}

/// <summary>
/// Runs a tunnel process (Cloudflare Tunnel, ngrok...) that exposes a local HTTP server through a public URL,
/// read from the process output.
/// <para>
/// Single-instance is not enforced here: start the tunnel only on the client that owns the server's TCP port.
/// A port bind is exclusive across processes and across Wine prefixes, unlike named mutexes, which are scoped
/// to one wineserver (one prefix).
/// </para>
/// </summary>
public sealed class TunnelService : IDisposable {
    // Matches common tunnel public URLs:
    //  https://xxxx.trycloudflare.com       (Cloudflare Quick Tunnels)
    //  https://xxxx.cloudflareaccess.com
    //  https://xxxx.ngrok-free.app
    //  https://xxxx.ngrok.io  /  https://xxxx.ngrok.dev
    private static readonly Regex PublicUrlRegex = new(
        @"https://[a-zA-Z0-9\-]+\.(?:trycloudflare\.com|cloudflareaccess\.com|ngrok(?:-free)?\.(?:app|io|dev))[^\s]*",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private readonly Process _process;
    private readonly CancellationTokenSource _cts = new();
    private volatile bool _disposed;
    private volatile bool _exited;
    private volatile TunnelStatus _status = TunnelStatus.Starting;
    private volatile string? _publicUrl;
    private volatile string? _lastError;

    public TunnelStatus Status => _status;
    public string? PublicUrl => _publicUrl;
    public string? LastError => _lastError;

    private TunnelService(Process process) {
        _process = process;
    }

    /// <summary>
    /// Starts a tunnel for <paramref name="port"/>.
    /// <paramref name="command"/> is the full command line, e.g. <c>cloudflared tunnel --url http://127.0.0.1:{port}</c>
    /// or <c>ngrok http 127.0.0.1:{port}</c>; <c>{port}</c> is replaced with <paramref name="port"/>.
    /// The executable may be quoted to allow spaces in its path: <c>"C:\Program Files\cloudflared.exe" tunnel ...</c>.
    /// </summary>
    /// <returns>The running tunnel, or null when the command is empty.</returns>
    /// <exception cref="InvalidOperationException">The process could not be started.</exception>
    public static TunnelService? TryStart(string command, int port) {
        if (string.IsNullOrWhiteSpace(command))
            return null;

        var (binary, arguments) = SplitCommand(command.Replace("{port}", port.ToString()));
        if (string.IsNullOrEmpty(binary))
            return null;

        var psi = new ProcessStartInfo {
            FileName = ResolveExecutable(binary) ?? binary,
            Arguments = arguments,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        Process process;
        try {
            process = new Process { StartInfo = psi, EnableRaisingEvents = true };
            process.Start();
        } catch (Exception ex) {
            throw new InvalidOperationException($"Failed to start tunnel process '{binary}': {ex.Message}", ex);
        }

        var service = new TunnelService(process);
        _ = service.MonitorOutputAsync();
        return service;
    }

    /// <summary>
    /// Splits a command line into executable and argument string. The executable may be wrapped in double quotes;
    /// the argument string is passed through unchanged (Windows parses it in the child process).
    /// </summary>
    public static (string Binary, string Arguments) SplitCommand(string command) {
        var trimmed = command.Trim();
        if (trimmed.Length == 0)
            return (string.Empty, string.Empty);

        if (trimmed[0] == '"') {
            var closing = trimmed.IndexOf('"', 1);
            if (closing < 0)
                return (trimmed[1..], string.Empty);

            return (trimmed[1..closing], trimmed[(closing + 1)..].TrimStart());
        }

        var firstSpace = trimmed.IndexOf(' ');
        return firstSpace < 0
            ? (trimmed, string.Empty)
            : (trimmed[..firstSpace], trimmed[(firstSpace + 1)..].TrimStart());
    }

    /// <summary>
    /// Prepares a preset command (e.g. <c>cloudflared tunnel --url ...</c>) for this machine: the bare executable
    /// name is kept when it is on the game's PATH, otherwise it is replaced by its quoted full path when it is on
    /// the current Windows PATH (see <see cref="ResolveExecutable"/>).
    /// </summary>
    /// <returns>False when the executable is not on the PATH: <paramref name="resolved"/> is the command unchanged,
    /// and the user has to enter the executable's full path.</returns>
    public static bool TryResolvePresetCommand(string command, out string resolved) {
        resolved = command;
        var (binary, arguments) = SplitCommand(command);
        if (string.IsNullOrEmpty(binary) || IsExplicitPath(binary))
            return true;

        if (FindOnPath(binary, ProcessPath()) != null)
            return true;

        var full = ResolveExecutable(binary);
        if (full == null)
            return false;

        resolved = arguments.Length == 0 ? $"\"{full}\"" : $"\"{full}\" {arguments}";
        return true;
    }

    /// <summary>
    /// Full path of a bare executable name (no directory), searched in the process PATH, the machine and user PATH
    /// from the registry, then the tool's own folder under Program Files (<c>Program Files\cloudflared</c>). The game
    /// inherits its environment from the launcher, so a tool installed after the launcher started (e.g. via winget)
    /// is missing from the process PATH although a new terminal finds it.
    /// Under Wine these are the prefix's Windows paths, not the Linux PATH: a native Linux binary is not found here
    /// and needs its full path (e.g. <c>"Z:\usr\bin\cloudflared"</c>).
    /// Returns null when <paramref name="binary"/> has a directory or is not found.
    /// </summary>
    public static string? ResolveExecutable(string binary) {
        if (string.IsNullOrWhiteSpace(binary) || IsExplicitPath(binary))
            return null;

        var sources = new List<string?>();
        sources.AddRange(ProcessPath());
        try {
            sources.Add(Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.Machine));
            sources.Add(Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.User));
        } catch {
            // registry not readable: process PATH and Program Files only
        }
        sources.Add(string.Join(Path.PathSeparator, ProgramFilesFolders(binary)));

        return FindOnPath(binary, sources);
    }

    private static IEnumerable<string> ProgramFilesFolders(string binary) {
        var name = Path.GetFileNameWithoutExtension(binary);
        foreach (var folder in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 }) {
            var root = Environment.GetFolderPath(folder);
            if (!string.IsNullOrEmpty(root))
                yield return Path.Combine(root, name);
        }
    }

    /// <summary>
    /// Stops the tunnel processes of <paramref name="command"/>'s executable that no game client owns: started from a
    /// terminal, or left behind by a crashed client. They can block the plugin's own tunnel (ngrok allows one agent
    /// per account). A process whose parent is a running game client (this one or another, multibox) is kept.
    /// </summary>
    /// <returns>The number of processes stopped.</returns>
    public static int StopExternalProcesses(string command) {
        var (binary, _) = SplitCommand(command);
        if (string.IsNullOrEmpty(binary))
            return 0;

        var name = Path.GetFileNameWithoutExtension(binary);
        string gameName;
        using (var self = Process.GetCurrentProcess())
            gameName = self.ProcessName;

        var stopped = 0;
        foreach (var process in Process.GetProcessesByName(name)) {
            using (process) {
                try {
                    if (IsOwnedByGameClient(process, gameName))
                        continue;

                    process.Kill(entireProcessTree: true);
                    process.WaitForExit(2000);
                    stopped++;
                    ZuneCommonServices.Log.Information($"[Tunnel] Stopped external tunnel process {name} ({process.Id}).");
                } catch (Exception ex) {
                    ZuneCommonServices.Log.Warning(ex, $"[Tunnel] Could not stop tunnel process {name}.");
                }
            }
        }

        return stopped;
    }

    private static bool IsOwnedByGameClient(Process process, string gameName) {
        var parentId = ParentProcessId(process);
        if (parentId <= 0)
            return false;

        try {
            using var parent = Process.GetProcessById(parentId);
            // a reused PID belongs to a process started after the tunnel
            return parent.ProcessName.Equals(gameName, StringComparison.OrdinalIgnoreCase)
                   && parent.StartTime <= process.StartTime;
        } catch {
            return false; // parent gone: orphan
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessBasicInformation {
        public IntPtr ExitStatus;
        public IntPtr PebBaseAddress;
        public IntPtr AffinityMask;
        public IntPtr BasePriority;
        public IntPtr UniqueProcessId;
        public IntPtr InheritedFromUniqueProcessId;
    }

    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(
        IntPtr processHandle, int processInformationClass, out ProcessBasicInformation info, int length, out int returnLength);

    private static int ParentProcessId(Process process) {
        try {
            var status = NtQueryInformationProcess(process.Handle, 0, out var info,
                Marshal.SizeOf<ProcessBasicInformation>(), out _);
            return status == 0 ? info.InheritedFromUniqueProcessId.ToInt32() : -1;
        } catch {
            return -1;
        }
    }

    private static bool IsExplicitPath(string binary) =>
        Path.IsPathRooted(binary)
        || binary.IndexOfAny(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }) >= 0;

    private static IEnumerable<string?> ProcessPath() => new[] { Environment.GetEnvironmentVariable("PATH") };

    private static string? FindOnPath(string binary, IEnumerable<string?> pathSources) {
        var candidates = Path.HasExtension(binary)
            ? new[] { binary }
            : new[] { binary + ".exe", binary };

        foreach (var source in pathSources) {
            if (string.IsNullOrEmpty(source))
                continue;

            foreach (var rawDir in source.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)) {
                var dir = Environment.ExpandEnvironmentVariables(rawDir.Trim().Trim('"'));
                if (dir.Length == 0)
                    continue;

                foreach (var name in candidates) {
                    try {
                        var full = Path.Combine(dir, name);
                        if (File.Exists(full))
                            return full;
                    } catch {
                        // invalid characters in a PATH entry: skip it
                    }
                }
            }
        }

        return null;
    }

    private async Task MonitorOutputAsync() {
        var token = _cts.Token;

        // read stdout and stderr concurrently, looking for the public URL
        var stdoutTask = ReadStreamAsync(_process.StandardOutput, token);
        var stderrTask = ReadStreamAsync(_process.StandardError, token);

        // watch for the process exit at any time, also after the URL was detected:
        // otherwise the UI keeps showing a dead URL (Cloudflare error 1033 for visitors)
        _ = Task.Run(async () => {
            try {
                await _process.WaitForExitAsync(token);
            } catch (OperationCanceledException) {
                return;
            } catch (Exception ex) {
                if (!_disposed)
                    ZuneCommonServices.Log.Warning(ex, "[Tunnel] Error waiting for process exit.");
                return;
            }

            if (_disposed)
                return;

            string exitCode;
            try { exitCode = _process.ExitCode.ToString(); } catch { exitCode = "unknown"; }

            var wasRunning = _status == TunnelStatus.Running;
            _exited = true;
            _publicUrl = null;
            _lastError = $"Tunnel process exited (code {exitCode})";
            _status = TunnelStatus.Error;

            ZuneCommonServices.Log.Warning(wasRunning
                ? $"[Tunnel] Process exited with code {exitCode} after the tunnel was up; public URL is no longer valid."
                : $"[Tunnel] Process exited with code {exitCode} before a public URL was detected.");
        });

        await Task.WhenAll(stdoutTask, stderrTask);
    }

    private async Task ReadStreamAsync(StreamReader reader, CancellationToken token) {
        try {
            while (!token.IsCancellationRequested) {
                var line = await reader.ReadLineAsync(token);
                if (line == null) break;

                ZuneCommonServices.Log.Debug($"[Tunnel] {line}");

                if (_publicUrl != null || _exited || _disposed)
                    continue;

                var match = PublicUrlRegex.Match(line);
                if (match.Success) {
                    _publicUrl = match.Value;
                    _status = TunnelStatus.Running;
                    ZuneCommonServices.Log.Information($"[Tunnel] Public URL detected: {_publicUrl}");
                }
            }
        } catch (OperationCanceledException) {
            // normal shutdown
        } catch (Exception ex) {
            if (!_disposed)
                ZuneCommonServices.Log.Warning(ex, "[Tunnel] Error reading process output.");
        }
    }

    public void Dispose() {
        if (_disposed)
            return;

        _disposed = true;
        _status = TunnelStatus.Stopped;
        _publicUrl = null;

        _cts.Cancel();

        try {
            if (!_process.HasExited)
                _process.Kill(entireProcessTree: true);
        } catch (Exception ex) {
            ZuneCommonServices.Log.Warning(ex, "[Tunnel] Error killing tunnel process.");
        } finally {
            _process.Dispose();
            _cts.Dispose();
        }
    }
}
