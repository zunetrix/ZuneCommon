using System;
using System.Linq;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiNotification;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using ZuneCommon.Extensions;

namespace ZuneCommon.Ui;

public static partial class ImUi {
    public static void TextIcon(FontAwesomeIcon icon, Vector4? color = null) {
        using (ImRaii.PushFont(UiBuilder.IconFont)) {
            if (color.HasValue)
                ImGui.TextColored(color.Value, icon.ToIconString());
            else
                ImGui.Text(icon.ToIconString());
        }
    }

    /// <summary>Muted text (secondary information).</summary>
    public static void TextMuted(string text) {
        using (ImRaii.PushColor(ImGuiCol.Text, MutedTextColor))
            ImGui.TextUnformatted(text);
    }

    /// <summary>Text that copies itself to the clipboard when clicked (hand cursor on hover).</summary>
    public static void TextCopyable(string text, string copiedMessage = "Copied to clipboard") {
        ImGui.Text(text);
        if (!ImGui.IsItemHovered()) return;

        ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        if (ImGui.IsItemClicked()) {
            ImGui.SetClipboardText(text);
            ZuneCommonServices.Notifications.AddNotification(new Notification { Content = copiedMessage, Type = NotificationType.Info });
        }
    }

    public static void DrawFontawesomeIconOutlined(FontAwesomeIcon icon, Vector4 outline, Vector4 iconColor) {
        using (ImRaii.PushFont(UiBuilder.IconFont)) {
            var iconText = icon.ToIconString();
            var iconSize = ImGui.CalcTextSize(iconText);
            var cursorScreenStart = ImGui.GetCursorScreenPos();
            var drawList = ImGui.GetWindowDrawList();

            var outlineColorU32 = ImGui.ColorConvertFloat4ToU32(outline);
            var iconColorU32 = ImGui.ColorConvertFloat4ToU32(iconColor);

            foreach (var x in Enumerable.Range(-1, 3)) {
                foreach (var y in Enumerable.Range(-1, 3)) {
                    if (x is 0 && y is 0) continue;
                    drawList.AddText(cursorScreenStart + new Vector2(x, y), outlineColorU32, iconText);
                }
            }

            drawList.AddText(cursorScreenStart, iconColorU32, iconText);
            ImGui.Dummy(iconSize);
        }
    }

    public static void ToolTip(string text, int wrap = 400, bool showBorder = true, bool allowWhenDisabled = true) {
        ToolTip(() => ImGui.Text(text), wrap, showBorder, allowWhenDisabled);
    }

    /// <summary>
    /// Tooltip of the last drawn item with custom content (a title, an <see cref="InfoTable"/>...), same look as the
    /// text one. <paramref name="content"/> runs only while the item is hovered.
    /// </summary>
    public static void ToolTip(Action content, int wrap = 400, bool showBorder = true, bool allowWhenDisabled = true) {
        if (!ImGui.IsItemHovered(allowWhenDisabled ? ImGuiHoveredFlags.AllowWhenDisabled : ImGuiHoveredFlags.None))
            return;

        DrawToolTip(content, wrap, showBorder);
    }

    // The tooltip itself; the caller checked the hover.
    private static void DrawToolTip(Action content, int wrap = 400, bool showBorder = true) {
        using (ImRaii.PushColor(ImGuiCol.Border, Style.Components.TooltipBorderColor, showBorder))
        using (ImRaii.PushStyle(ImGuiStyleVar.PopupBorderSize, 1, showBorder))
        using (ImRaii.PushFont(UiBuilder.DefaultFont))
        using (ImRaii.TextWrapPos(ImGuiHelpers.GlobalScale * wrap))
        using (ImRaii.Tooltip()) {
            content();
        }
    }

    /// <summary>
    /// Two-column label / value table sized to its content: the label muted, the value beside it. A value with
    /// line breaks takes one line each; an empty value shows a muted dash. Fits a tooltip or a card.
    /// </summary>
    public static void InfoTable(string id, params (string Label, string Value)[] rows) {
        using var padding = ImRaii.PushStyle(ImGuiStyleVar.CellPadding, ImGuiHelpers.ScaledVector2(6, 1));
        using var table = ImRaii.Table(id, 2, ImGuiTableFlags.SizingFixedFit);
        if (!table) return;

        foreach (var (label, value) in rows) {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            TextMuted(label);
            ImGui.TableNextColumn();
            if (string.IsNullOrEmpty(value))
                TextMuted("-");
            else
                ImGui.TextUnformatted(value);
        }
    }

    public static void HelpMarker(string description, bool sameline = true) {
        if (sameline) ImGui.SameLine();
        DrawFontawesomeIconOutlined(FontAwesomeIcon.InfoCircle, Style.Colors.Black, Style.Components.TooltipBorderColor);
        ToolTip(description);
    }

    public static void DrawColoredBanner(string content, Vector4 color) {
        using (ImRaii.PushColor(ImGuiCol.Button, color)
        .Push(ImGuiCol.ButtonHovered, color)
        .Push(ImGuiCol.ButtonActive, color)) {
            ImGui.Button(content, new Vector2(-1, ImGui.GetFrameHeight()));
        }
    }

    // Applies a border over the previous item
    public static void ItemBorder(
        uint col,
        float rounding = 1.0f,
        float thickness = 1.0f
    ) {
        var drawList = ImGui.GetWindowDrawList();
        drawList.AddRect(
            ImGui.GetItemRectMin(),
            ImGui.GetItemRectMax(),
            col,
            rounding,
            ImDrawFlags.None,
            thickness
        );
    }

    public static void Spinner(string label, float radius, float thickness, Vector4 color) {
        var style = ImGui.GetStyle();
        ImGui.PushID(label);

        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + style.FramePadding.Y);
        var size = new Vector2(radius * 2, radius * 2);

        ImGuiHelpers.ScaledDummy(size);

        var dummyPos = ImGui.GetItemRectMin();
        var dummySize = ImGui.GetItemRectSize();
        var center = new Vector2(
            dummyPos.X + (dummySize.X / 2),
            dummyPos.Y + (dummySize.Y / 2)
        );

        // Render
        ImGui.GetWindowDrawList().PathClear();

        var numSegments = 30;
        var start = Math.Abs(Math.Sin(ImGui.GetTime() * 1.8f) * (numSegments - 5));

        var aMin = Math.PI * 2.0f * ((float)start / numSegments);
        var aMax = Math.PI * 2.0f * (((float)numSegments - 3) / numSegments);

        for (var i = 0; i < numSegments; ++i) {
            var a = aMin + i / (float)numSegments * (aMax - aMin);
            ImGui.GetWindowDrawList().PathLineTo(
                new Vector2(
                    center.X + (float)Math.Cos(a + (float)ImGui.GetTime() * 8) * (radius - thickness / 2),
                    center.Y + (float)Math.Sin(a + (float)ImGui.GetTime() * 8) * (radius - thickness / 2)
                )
            );
        }

        ImGui.GetWindowDrawList().PathStroke(color.ToUintColor(), ImDrawFlags.None, thickness);

        ImGui.PopID();
    }

    /// <summary>Thin rounded progress bar spanning the available width.</summary>
    public static void ProgressBarThin(float fraction, ImUiTone tone = ImUiTone.Primary, float height = 4f) {
        var barHeight = height * Scale;
        var width = MathF.Max(1f, ImGui.GetContentRegionAvail().X);
        var color = ToneColor(tone);
        var pos = ImGui.GetCursorScreenPos();
        var drawList = ImGui.GetWindowDrawList();

        drawList.AddRectFilled(pos, pos + new Vector2(width, barHeight), U32(color, 0.2f), barHeight / 2f);
        var clamped = Math.Clamp(fraction, 0f, 1f);
        if (clamped > 0f)
            drawList.AddRectFilled(pos, pos + new Vector2(width * clamped, barHeight), U32(color), barHeight / 2f);

        ImGui.Dummy(new Vector2(width, barHeight));
    }
}
