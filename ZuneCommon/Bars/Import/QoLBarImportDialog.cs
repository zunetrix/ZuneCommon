using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using ZuneCommon.Ui;

namespace ZuneCommon.Bars;

/// <summary>
/// Modal to bring QoL Bar bars in: paste an export string, or pick bars from the installed QoL Bar's configuration
/// file (read only). Imported bars are added at the end of the list; a summary says what was not converted.
/// </summary>
public sealed class QoLBarImportDialog {
    private const string PopupId = "Import from QoL Bar##qolImport";
    private const int MaxExportLength = 1 << 20;

    private bool _openRequested;
    private string _exportText = string.Empty;
    private string? _error;
    private List<QoLBarFileBar>? _fileBars;
    private readonly HashSet<int> _picked = [];
    private QoLBarImportResult? _done;

    /// <summary>QoL Bar's configuration file, next to this plugin's own.</summary>
    public static string ConfigPath {
        get {
            var dir = ZuneCommonServices.PluginInterface.ConfigFile.DirectoryName ?? string.Empty;
            return Path.Combine(dir, "QoLBar.json");
        }
    }

    public void Open() {
        _openRequested = true;
        _error = null;
        _done = null;
        // the installed QoL Bar is the usual source: list its bars right away
        _fileBars = null;
        if (File.Exists(ConfigPath)) ReadFile(ConfigPath);
    }

    /// <param name="add">Adds the imported bars to the host's list and saves it.</param>
    public void Draw(Action<List<BarConfig>> add) {
        if (_openRequested) {
            ImGui.OpenPopup(PopupId);
            _openRequested = false;
        }

        // a fixed size: an auto-fit modal measures nothing on its first frame and opens too short
        ImGui.SetNextWindowSize(new Vector2(600, 560) * ImGuiHelpers.GlobalScale, ImGuiCond.Appearing);
        ImGui.SetNextWindowSizeConstraints(new Vector2(420, 360) * ImGuiHelpers.GlobalScale, new Vector2(float.MaxValue, float.MaxValue));
        var open = true;
        using var popup = ImRaii.PopupModal(PopupId, ref open, ImGuiWindowFlags.NoSavedSettings);
        if (!popup) return;

        if (_done != null) {
            DrawSummary(_done);
            return;
        }

        ImUi.TextMuted("Buttons, categories (submenus), icons, colors, modes and layout come along. QoL Bar conditions,\n" +
                       "hotkeys and docking do not: the summary after the import lists what was left out.");
        ImGui.Spacing();

        DrawConfigFile(add);
        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
        DrawExportString(add);

        if (_error != null) {
            ImGui.Spacing();
            ImGui.TextColored(ImUi.ToneColor(ImUiTone.Danger), _error);
        }

        ImGui.Spacing();
        if (ImGui.Button("Close##qolClose")) ImGui.CloseCurrentPopup();
    }

    private void DrawExportString(Action<List<BarConfig>> add) {
        ImUi.SectionLabel("Paste an export string");
        ImUi.TextMuted("In QoL Bar: Bar Manager > Export (a bar), or right-click a shortcut > Export.");

        ImGui.InputTextMultiline("##qolExport", ref _exportText, MaxExportLength,
            new Vector2(-1, ImGui.GetTextLineHeight() * 4));

        if (ImUi.IconButton(FontAwesomeIcon.Paste, "##qolPaste", "Paste from the clipboard"))
            _exportText = ImGui.GetClipboardText() ?? string.Empty;
        ImGui.SameLine();
        using (ImRaii.Disabled(_exportText.Trim().Length == 0)) {
            if (ImUi.ButtonStyled("Import##qolImportExport", ImUiTone.Primary)) {
                try {
                    var result = QoLBarImporter.FromExportString(_exportText, ImGui.GetMainViewport().Size, MainMonitorSize());
                    Finish(result, add);
                    _exportText = string.Empty;
                } catch (FormatException e) {
                    _error = e.Message;
                }
            }
        }
    }

    private void DrawConfigFile(Action<List<BarConfig>> add) {
        ImUi.SectionLabel("From the installed QoL Bar");
        var path = ConfigPath;

        if (_fileBars == null) {
            ImUi.TextMuted("Reads QoL Bar's settings file (it is not changed) and lists its bars to pick from.");
            using (ImRaii.Disabled(!File.Exists(path))) {
                if (ImGui.Button("Read QoL Bar's bars##qolRead"))
                    ReadFile(path);
            }
            if (!File.Exists(path))
                ImUi.TextMuted($"Not found: {path}");
            return;
        }

        if (_fileBars.Count == 0) {
            ImUi.TextMuted("QoL Bar has no bars.");
            return;
        }

        if (ImGui.SmallButton("All##qolAll")) _picked.UnionWith(_fileBars.Select(b => b.Index));
        ImGui.SameLine();
        if (ImGui.SmallButton("None##qolNone")) _picked.Clear();
        ImGui.SameLine();
        if (ImGui.SmallButton("Read again##qolReread")) ReadFile(path);

        var rowHeight = ImGui.GetFrameHeightWithSpacing();
        using (ImRaii.Child("##qolBars", new Vector2(-1, Math.Min(_fileBars.Count, 8) * rowHeight + ImGui.GetStyle().WindowPadding.Y * 2), true)) {
            foreach (var bar in _fileBars) {
                var picked = _picked.Contains(bar.Index);
                if (ImGui.Checkbox($"{(bar.Name.Length > 0 ? bar.Name : "(unnamed)")}##qolBar{bar.Index}", ref picked)) {
                    if (picked) _picked.Add(bar.Index);
                    else _picked.Remove(bar.Index);
                }
                ImGui.SameLine();
                ImUi.TextMuted($"{bar.Items} item(s){(bar.Hidden ? ", hidden" : string.Empty)}");
            }
        }

        using (ImRaii.Disabled(_picked.Count == 0)) {
            if (ImUi.ButtonStyled($"Import {_picked.Count} bar(s)##qolImportFile", ImUiTone.Primary)) {
                var result = QoLBarImporter.FromConfig(_fileBars.Where(b => _picked.Contains(b.Index)), ImGui.GetMainViewport().Size, MainMonitorSize());
                Finish(result, add);
            }
        }
    }

    private void ReadFile(string path) {
        try {
            // QoL Bar may be writing it: share the file
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            _fileBars = QoLBarImporter.ReadConfig(reader.ReadToEnd());
            _picked.Clear();
            _error = null;
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException) {
            _error = $"Could not read QoL Bar's settings: {e.Message}";
        }
    }

    private void Finish(QoLBarImportResult result, Action<List<BarConfig>> add) {
        add(result.Bars);
        _done = result;
        _error = null;
    }

    private void DrawSummary(QoLBarImportResult result) {
        var items = result.Bars.Sum(b => Count(b.Items));
        ImGui.TextColored(ImUi.ToneColor(ImUiTone.Success),
            $"Imported {result.Bars.Count} bar(s), {items} item(s): {string.Join(", ", result.Bars.Select(b => b.Name))}");

        if (result.Notes.Count == 0) {
            ImUi.TextMuted("Everything was converted.");
        } else {
            ImGui.Spacing();
            ImGui.TextUnformatted("Not converted:");
            foreach (var note in result.Notes) {
                ImGui.Bullet();
                ImGui.SameLine();
                ImGui.TextWrapped(note);
            }
        }

        ImGui.Spacing();
        if (ImGui.Button("Import more##qolMore")) _done = null;
        ImGui.SameLine();
        if (ImGui.Button("Close##qolDoneClose")) ImGui.CloseCurrentPopup();
    }

    private static int Count(List<BarItem> items) =>
        items.Sum(i => 1 + (i.Submenu != null ? Count(i.Submenu.Items) : 0));

    /// <summary>Size of the main monitor, as QoL Bar reads it for an undocked bar; null when ImGui lists no monitor.</summary>
    private static Vector2? MainMonitorSize() {
        var monitors = ImGui.GetPlatformIO().Monitors;
        return monitors.Size > 0 ? monitors[0].MainSize : null;
    }
}
