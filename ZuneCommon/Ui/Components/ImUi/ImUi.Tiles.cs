using System;
using System.Collections.Generic;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace ZuneCommon.Ui;

public static partial class ImUi {
    private const float TileIconScale = 1.4f;

    private static float TilePadding => 8f * ImGuiHelpers.GlobalScale;

    /// <summary>
    /// Column count and tile width that fill the current content width, for tiles placed with <c>ImGui.SameLine()</c>.
    /// Does not depend on the number of tiles, so grids one below the other line up.
    /// </summary>
    public static (int Cols, float TileWidth) TileLayout(float minWidth = 96f) {
        float availW = ImGui.GetContentRegionAvail().X;
        float gap = ImGui.GetStyle().ItemSpacing.X;
        float minW = Math.Max(minWidth * ImGuiHelpers.GlobalScale, ImGui.GetFontSize() * 5.75f);
        int cols = Math.Max(1, (int)((availW + gap) / (minW + gap)));
        return (cols, Math.Max(1f, MathF.Floor((availW - (cols - 1) * gap) / cols)));
    }

    /// <summary>Number of lines <paramref name="label"/> takes in a <see cref="DrawTileButton"/> of this width.</summary>
    public static int GetTileLabelLines(string label, float width) => WrapTileLabel(label, width - TilePadding * 2f).Count;

    /// <summary>Square-ish command button: icon on top, centered label below. Same colors as <see cref="DrawCmdButton"/>.</summary>
    /// <param name="labelLines">
    /// Lines to reserve for the label: pass the highest <see cref="GetTileLabelLines"/> of a row to give its tiles the same height.
    /// </param>
    public static bool DrawTileButton(FontAwesomeIcon icon, string label, string? tooltip = null, Vector4? iconColor = null, float width = 100, int labelLines = 1) {
        float scale = ImGuiHelpers.GlobalScale;
        float padding = TilePadding;
        float iconBoxSize = 30f * scale;
        float iconTextGap = 4f * scale;
        float rounding = 6f * scale;
        float lineHeight = ImGui.GetTextLineHeight();

        var lines = WrapTileLabel(label, width - padding * 2f);
        labelLines = Math.Max(labelLines, lines.Count);

        var pos = ImGui.GetCursorScreenPos();
        var size = new Vector2(width, padding * 2f + iconBoxSize + iconTextGap + labelLines * lineHeight);

        bool clicked;
        using (PushCmdButtonColors())
        using (ImRaii.PushStyle(ImGuiStyleVar.FrameRounding, rounding))
            clicked = ImGui.Button($"##tileBtn_{label}", size);

        bool hovered = ImGui.IsItemHovered();
        var drawList = ImGui.GetWindowDrawList();
        drawList.AddRect(pos, pos + size, GetCmdButtonBorderColor(hovered), rounding, ImDrawFlags.None, hovered ? 1.2f : 0.5f);

        // GetColorU32 applies the style alpha, so the icon fades with the tile while it is disabled
        uint textColor = ImGui.GetColorU32(ImGuiCol.Text);
        uint effectiveIconColor = iconColor.HasValue ? ImGui.GetColorU32(ThemeManager.ReadableIconColor(iconColor.Value)) : textColor;
        string iconStr = icon.ToIconString();
        using (ImRaii.PushFont(UiBuilder.IconFont)) {
            var glyphSize = ImGui.CalcTextSize(iconStr) * TileIconScale;
            var iconPos = new Vector2(
                pos.X + (width - glyphSize.X) * 0.5f,
                pos.Y + padding + (iconBoxSize - glyphSize.Y) * 0.5f);
            drawList.AddText(ImGui.GetFont(), ImGui.GetFontSize() * TileIconScale, iconPos, effectiveIconColor, iconStr);
        }

        // A label shorter than the reserved lines is centered in them
        float lineY = pos.Y + padding + iconBoxSize + iconTextGap + (labelLines - lines.Count) * lineHeight * 0.5f;
        foreach (var line in lines) {
            drawList.AddText(new Vector2(pos.X + (width - ImGui.CalcTextSize(line).X) * 0.5f, lineY), textColor, line);
            lineY += lineHeight;
        }

        if (tooltip != null)
            ToolTip(tooltip);

        return clicked;
    }

    /// <summary>Splits a label at spaces so each line can be centered on its own (ImGui's wrapping only aligns left).</summary>
    private static List<string> WrapTileLabel(string label, float maxWidth) {
        var lines = new List<string>();
        foreach (var word in label.Split(' ')) {
            if (lines.Count > 0 && ImGui.CalcTextSize($"{lines[^1]} {word}").X <= maxWidth)
                lines[^1] += $" {word}";
            else
                lines.Add(word);
        }
        return lines;
    }
}
