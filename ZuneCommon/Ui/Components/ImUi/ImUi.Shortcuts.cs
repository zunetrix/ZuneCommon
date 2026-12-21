using System;
using System.Collections.Generic;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace ZuneCommon.Ui;

/// <summary>A row of a shortcut list: the keys (see <see cref="ImUi.KeyCombo"/>) and what they do.</summary>
public readonly record struct ShortcutRow(string Keys, string Action);

public static partial class ImUi {
    /// <summary>
    /// One key drawn as a key cap (a framed box with the key's name), on the current line, as tall as a frame.
    /// </summary>
    public static void KeyCap(string key) {
        var scale = ImGuiHelpers.GlobalScale;
        var pad = new Vector2(5f, 1f) * scale;
        var textSize = ImGui.CalcTextSize(key);
        var lineHeight = ImGui.GetFrameHeight();
        var size = new Vector2(MathF.Max(textSize.X + pad.X * 2f, lineHeight * 0.9f), textSize.Y + pad.Y * 2f);

        var pos = ImGui.GetCursorScreenPos();
        var min = new Vector2(pos.X, pos.Y + (lineHeight - size.Y) * 0.5f);
        var max = min + size;
        var drawList = ImGui.GetWindowDrawList();
        var rounding = 3f * scale;
        drawList.AddRectFilled(min, max, ImGui.GetColorU32(ImGuiCol.FrameBg), rounding);
        // a darker bottom edge, like a key's side
        drawList.AddLine(new Vector2(min.X + rounding, max.Y), new Vector2(max.X - rounding, max.Y),
            ImGui.GetColorU32(ImGuiCol.BorderShadow, 1f), 2f * scale);
        drawList.AddRect(min, max, ImGui.GetColorU32(ImGuiCol.Border), rounding, ImDrawFlags.None, scale);
        drawList.AddText(new Vector2(min.X + (size.X - textSize.X) * 0.5f, min.Y + pad.Y),
            ImGui.GetColorU32(ImGuiCol.Text), key);

        ImGui.Dummy(new Vector2(size.X, lineHeight));
    }

    /// <summary>
    /// A shortcut drawn as key caps on one line: keys joined by "+" ("Ctrl+Shift+Z"), alternatives by " / "
    /// ("Ctrl+Y / Ctrl+Shift+Z"). Write the plus key itself as "Plus". Words are fine as keys ("Wheel", "Left drag").
    /// </summary>
    public static void KeyCombo(string shortcut) {
        var spacing = 3f * ImGuiHelpers.GlobalScale;
        var first = true;
        foreach (var alternative in shortcut.Split(" / ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) {
            if (!first) {
                ImGui.SameLine(0f, spacing * 2f);
                SeparatorText("/");
                ImGui.SameLine(0f, spacing * 2f);
            }
            first = false;

            var firstKey = true;
            foreach (var key in alternative.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) {
                if (!firstKey) {
                    ImGui.SameLine(0f, spacing);
                    SeparatorText("+");
                    ImGui.SameLine(0f, spacing);
                }
                firstKey = false;
                KeyCap(key);
            }
        }

        static void SeparatorText(string text) {
            ImGui.AlignTextToFramePadding();
            ImGui.TextDisabled(text);
        }
    }

    /// <summary>
    /// A two-column list of shortcuts: the key caps (<see cref="KeyCombo"/>) on the left, what they do on the right.
    /// </summary>
    public static void ShortcutTable(string id, IEnumerable<ShortcutRow> rows) {
        using var table = ImRaii.Table(id, 2, ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.PadOuterX);
        if (!table) return;
        ImGui.TableSetupColumn("##keys", ImGuiTableColumnFlags.WidthFixed);
        ImGui.TableSetupColumn("##action", ImGuiTableColumnFlags.WidthStretch);
        foreach (var row in rows) {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            KeyCombo(row.Keys);
            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(row.Action);
        }
    }
}
