using System;
using System.Collections.Generic;
using System.IO;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Colors;
using Dalamud.Interface.ImGuiFileDialog;
using Dalamud.Interface.Utility.Raii;

using ZuneCommon.Util;
using ZuneCommon.Web;

namespace ZuneCommon.Ui;

/// <summary>Status of a service or page, drawn by <see cref="RemoteControlUi.StatusIcon"/>.</summary>
public enum ServiceState {
    /// <summary>Running / open: green check.</summary>
    Ok,
    /// <summary>Running but deliberately paused: yellow pause.</summary>
    Paused,
    /// <summary>Starting / connecting: yellow sync.</summary>
    Busy,
    /// <summary>Off, stopped or failed: red cross.</summary>
    Off,
}

/// <summary>One row of <see cref="RemoteControlUi.EndpointsTable"/>: a page or socket of the server.</summary>
/// <param name="Url">Shown and copied; null while the tunnel has no public URL yet.</param>
/// <param name="OpenUrl">Opened in the browser (carries the token when the page needs it); null opens <paramref name="Url"/>.</param>
/// <param name="AccessUrl">Copy-with-token link; null hides the button.</param>
/// <param name="Dimmed">The feature behind the row is off: the row is greyed out.</param>
/// <param name="CanOpen">False for URLs a browser cannot open (WebSocket).</param>
public readonly record struct WebEndpoint(
    string Name,
    bool IsPublic,
    string? Url,
    string? OpenUrl,
    string? AccessUrl,
    string StatusTooltip,
    ServiceState State,
    bool Dimmed = false,
    bool CanOpen = true);

/// <summary>Labels of <see cref="RemoteControlUi"/>; plugins with translations pass their own.</summary>
public sealed class RemoteControlUiText {
    public static RemoteControlUiText Default { get; } = new();

    public string ColumnStatus { get; init; } = "Status";
    public string ColumnPage { get; init; } = "Page";
    public string ColumnUrl { get; init; } = "URL";
    public string ColumnActions { get; init; } = "Actions";
    public string PublicTooltip { get; init; } = "Public, through the tunnel";
    public string LocalTooltip { get; init; } = "Local, this computer only";
    public string CopyUrl { get; init; } = "Copy URL";
    public string Open { get; init; } = "Open in browser";
    public string CopyAccessUrl { get; init; } = "Copy Access URL";
    public string CopyToken { get; init; } = "Copy";
    public string RegenerateToken { get; init; } = "Regenerate";
    public string TunnelCommand { get; init; } = "Tunnel Command";
    public string TunnelCommandTooltip { get; init; } = "Use {port} as a placeholder for the configured port.";
    public string CloudflarePreset { get; init; } = "Cloudflare preset";
    public string NgrokPreset { get; init; } = "NGROK preset";
    public string StopExternalTunnelTooltip { get; init; } =
        "Stop tunnel processes not started by a game client (e.g. started from a terminal or left by a crash),\n" +
        "then restart the plugin's tunnel. Tunnels of running game clients are kept.";
    /// <summary>{0} = number of processes stopped.</summary>
    public string StopExternalTunnelDone { get; init; } = "Stopped {0} tunnel process(es)";
    public string StopExternalTunnelNone { get; init; } = "No external tunnel process found";
    /// <summary>{0} = executable name.</summary>
    public string TunnelExecutableNotFound { get; init; } =
        "{0} was not found on the PATH. Install it, or pick its executable with the folder button " +
        "(or type its full path in quotes, e.g. \"D:\\Tools\\{0}.exe\" tunnel ...; Linux/Wine: \"Z:\\usr\\bin\\{0}\" tunnel ...).";
    public string BrowseTunnelExecutable { get; init; } = "Select the tunnel executable";
}

/// <summary>
/// Building blocks of a remote control settings page (<see cref="HttpServer"/> + <see cref="TunnelService"/>),
/// so every plugin's page looks the same.
/// </summary>
public static class RemoteControlUi {
    // 127.0.0.1, not localhost: HttpServer listens on IPv4 loopback only
    public const string CloudflarePresetCommand = "cloudflared tunnel --url http://127.0.0.1:{port}";
    public const string NgrokPresetCommand = "ngrok http 127.0.0.1:{port}";

    private static string? _stopExternalResult;
    private static DateTime _stopExternalResultUntil;
    private static string? _presetNotOnPath;
    private static volatile string? _pickedExecutable;

    public static ServiceState StateOf(TunnelService? tunnel) => tunnel?.Status switch {
        TunnelStatus.Running => ServiceState.Ok,
        TunnelStatus.Starting => ServiceState.Busy,
        _ => ServiceState.Off,
    };

    /// <summary>Status text of a tunnel: "Running: url", "Error: ...".</summary>
    public static string StatusText(TunnelService? tunnel) => tunnel?.Status switch {
        null or TunnelStatus.Stopped => "Stopped",
        TunnelStatus.Starting => "Starting...",
        TunnelStatus.Running => $"Running: {tunnel.PublicUrl}",
        TunnelStatus.Error => $"Error: {tunnel.LastError}",
        _ => "Stopped",
    };

    public static void StatusIcon(ServiceState state, string? tooltip = null) {
        var (icon, color) = state switch {
            ServiceState.Ok => (FontAwesomeIcon.Check, Style.Colors.Green),
            ServiceState.Paused => (FontAwesomeIcon.Pause, Style.Colors.Yellow),
            ServiceState.Busy => (FontAwesomeIcon.Sync, Style.Colors.Yellow),
            _ => (FontAwesomeIcon.Times, Style.Colors.Red),
        };

        using (ImRaii.PushColor(ImGuiCol.Text, color))
        using (ImRaii.PushFont(UiBuilder.IconFont))
            ImGui.Text(icon.ToIconString());

        if (tooltip != null && ImGui.IsItemHovered())
            ImUi.ToolTip(tooltip);
    }

    /// <summary>Every page and socket of the server in one table: status, name, local/public, URL, actions.</summary>
    public static void EndpointsTable(string id, IReadOnlyList<WebEndpoint> endpoints, RemoteControlUiText? text = null) {
        text ??= RemoteControlUiText.Default;

        using var table = ImRaii.Table(id, 5, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit);
        if (!table) return;

        ImGui.TableSetupColumn(text.ColumnStatus, ImGuiTableColumnFlags.WidthFixed, 40);
        ImGui.TableSetupColumn(text.ColumnPage, ImGuiTableColumnFlags.WidthFixed, 110);
        ImGui.TableSetupColumn("##via", ImGuiTableColumnFlags.WidthFixed, 20);
        ImGui.TableSetupColumn(text.ColumnUrl, ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn(text.ColumnActions, ImGuiTableColumnFlags.WidthFixed, 110);
        ImGui.TableHeadersRow();

        for (var i = 0; i < endpoints.Count; i++) {
            var e = endpoints[i];
            ImGui.TableNextRow();

            ImGui.TableNextColumn();
            StatusIcon(e.State, e.StatusTooltip);

            using (ImRaii.PushColor(ImGuiCol.Text, ImGui.GetColorU32(ImGuiCol.TextDisabled), e.Dimmed)) {
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(e.Name);

                ImGui.TableNextColumn();
                using (ImRaii.PushFont(UiBuilder.IconFont))
                    ImGui.TextUnformatted((e.IsPublic ? FontAwesomeIcon.Globe : FontAwesomeIcon.Home).ToIconString());
                if (ImGui.IsItemHovered())
                    ImUi.ToolTip(e.IsPublic ? text.PublicTooltip : text.LocalTooltip);

                ImGui.TableNextColumn();
                if (e.Url != null) ImGui.TextUnformatted(e.Url);
                else ImGui.TextDisabled("-");
            }

            ImGui.TableNextColumn();
            UrlActions($"{id}{i}", e.Url, e.OpenUrl, e.AccessUrl, e.CanOpen, text);
        }
    }

    /// <summary>Copy URL, open (with token when given), copy access link (hidden when <paramref name="accessUrl"/> is null).</summary>
    public static void UrlActions(
        string id,
        string? url,
        string? openUrl,
        string? accessUrl,
        bool canOpen = true,
        RemoteControlUiText? text = null) {
        text ??= RemoteControlUiText.Default;

        using (ImRaii.Disabled(url == null)) {
            if (ImUi.IconButton(FontAwesomeIcon.Copy, id + "Copy", text.CopyUrl))
                ImGui.SetClipboardText(url!);
            ImGui.SameLine();
            using (ImRaii.Disabled(!canOpen)) {
                if (ImUi.IconButton(FontAwesomeIcon.ExternalLinkAlt, id + "Open", text.Open))
                    WindowsApi.OpenUrl(openUrl ?? url!);
            }
        }

        if (accessUrl == null)
            return;

        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.Link, id + "Access", text.CopyAccessUrl))
            ImGui.SetClipboardText(accessUrl);
    }

    /// <summary>Read-only token with Copy and Regenerate. True when Regenerate was clicked.</summary>
    public static bool TokenField(string label, string? token, string? tooltip = null, RemoteControlUiText? text = null) {
        text ??= RemoteControlUiText.Default;

        var style = ImGui.GetStyle();
        var buttonsWidth = ImGui.CalcTextSize(text.CopyToken).X + ImGui.CalcTextSize(text.RegenerateToken).X
            + style.FramePadding.X * 4 + style.ItemSpacing.X * 2;
        using var block = ImUi.SettingBlock(label, tooltip);

        var display = token ?? string.Empty;
        ImGui.SetNextItemWidth(MathF.Max(1f, ImGui.GetContentRegionAvail().X - buttonsWidth));
        using (ImRaii.Disabled())
            ImGui.InputText("##RemoteControlToken", ref display, 256, ImGuiInputTextFlags.Password | ImGuiInputTextFlags.ReadOnly);

        ImGui.SameLine();
        using (ImRaii.Disabled(string.IsNullOrWhiteSpace(token))) {
            if (ImGui.Button(text.CopyToken + "##RemoteControlTokenCopy"))
                ImGui.SetClipboardText(token);
        }

        ImGui.SameLine();
        return ImGui.Button(text.RegenerateToken + "##RemoteControlTokenRegen");
    }

    /// <summary>
    /// Tunnel command input with the Cloudflare and ngrok presets. <paramref name="command"/> follows the typing;
    /// returns true when the edit is done (focus left, a preset or an executable was picked), the moment to save and
    /// restart the tunnel.
    /// </summary>
    /// <param name="fileDialog">When given, a button lets the user pick the tunnel executable (e.g. not on the PATH).</param>
    public static bool TunnelCommandEditor(ref string command, RemoteControlUiText? text = null, FileDialogManager? fileDialog = null) {
        text ??= RemoteControlUiText.Default;

        ImGui.Text(text.TunnelCommand);
        ImUi.HelpMarker(text.TunnelCommandTooltip);

        var committed = false;

        // the dialog callback runs during the plugin's draw, outside this editor: apply its pick here
        if (_pickedExecutable != null) {
            command = WithExecutable(command, _pickedExecutable);
            _pickedExecutable = null;
            _presetNotOnPath = null;
            committed = true;
        }

        var buttons = fileDialog != null ? 2 : 1;
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - buttons * (ImGui.GetFrameHeight() + spacing));
        ImGui.InputText("##TunnelCommand", ref command, 512);
        committed |= ImGui.IsItemDeactivatedAfterEdit();

        if (fileDialog != null) {
            ImGui.SameLine();
            if (ImUi.IconButton(FontAwesomeIcon.FolderOpen, "##TunnelBrowse", text.BrowseTunnelExecutable)) {
                fileDialog.OpenFileDialog(text.BrowseTunnelExecutable, ".exe,.*", (ok, paths) => {
                    if (ok && paths.Count > 0 && File.Exists(paths[0]))
                        _pickedExecutable = paths[0];
                }, 1, CurrentExecutableFolder(command));
            }
        }

        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.PowerOff, "##TunnelStopExternal", text.StopExternalTunnelTooltip)) {
            var stopped = TunnelService.StopExternalProcesses(command);
            _stopExternalResult = stopped > 0
                ? string.Format(text.StopExternalTunnelDone, stopped)
                : text.StopExternalTunnelNone;
            _stopExternalResultUntil = DateTime.UtcNow.AddSeconds(5);
            // restart the plugin's own tunnel, which the stopped process may have blocked
            if (stopped > 0)
                committed = true;
        }

        string? preset = null;
        if (ImGui.Button(text.CloudflarePreset + "##TunnelPresetCloudflare"))
            preset = CloudflarePresetCommand;
        ImGui.SameLine();
        if (ImGui.Button(text.NgrokPreset + "##TunnelPresetNgrok"))
            preset = NgrokPresetCommand;

        if (preset != null) {
            _presetNotOnPath = TunnelService.TryResolvePresetCommand(preset, out command) ? null : command;
            committed = true;
        }

        if (_stopExternalResult != null && DateTime.UtcNow < _stopExternalResultUntil) {
            ImGui.SameLine();
            ImGui.TextDisabled(_stopExternalResult);
        }

        // shown until the command is edited
        if (_presetNotOnPath != null && _presetNotOnPath == command) {
            var (binary, _) = TunnelService.SplitCommand(command);
            using (ImRaii.PushColor(ImGuiCol.Text, ImGuiColors.DalamudYellow))
                ImGui.TextWrapped(string.Format(text.TunnelExecutableNotFound, binary));
        }

        return committed;
    }

    /// <summary>
    /// <paramref name="command"/> with its executable replaced by <paramref name="executable"/> (quoted). When the
    /// command has no arguments, those of the matching preset (cloudflared / ngrok) are used.
    /// </summary>
    private static string WithExecutable(string command, string executable) {
        var (_, arguments) = TunnelService.SplitCommand(command);
        if (arguments.Length == 0) {
            var name = Path.GetFileNameWithoutExtension(executable);
            var preset = name.Contains("ngrok", StringComparison.OrdinalIgnoreCase) ? NgrokPresetCommand
                : name.Contains("cloudflared", StringComparison.OrdinalIgnoreCase) ? CloudflarePresetCommand
                : null;
            if (preset != null)
                arguments = TunnelService.SplitCommand(preset).Arguments;
        }

        return arguments.Length == 0 ? $"\"{executable}\"" : $"\"{executable}\" {arguments}";
    }

    /// <summary>Folder of the command's executable when it is a full path, so the dialog opens there.</summary>
    private static string? CurrentExecutableFolder(string command) {
        try {
            var (binary, _) = TunnelService.SplitCommand(command);
            var folder = Path.IsPathRooted(binary) ? Path.GetDirectoryName(binary) : null;
            return folder != null && Directory.Exists(folder) ? folder : null;
        } catch {
            return null;
        }
    }

    /// <summary>The WebSocket URL for <paramref name="path"/> on a server URL, without a token.</summary>
    public static string WebSocketUrl(string serverUrl, string path) =>
        Web.WebSockets.ReconnectingWebSocketClient.BuildUrl(serverUrl, path).ToString();

    /// <summary>"12s ago" / "3m ago".</summary>
    public static string FormatIdle(DateTime lastActive) {
        var idle = DateTime.Now - lastActive;
        return idle.TotalSeconds < 60 ? $"{(int)idle.TotalSeconds}s ago" : $"{(int)idle.TotalMinutes}m ago";
    }
}
