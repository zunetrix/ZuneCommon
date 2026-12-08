using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace ZuneCommon.Ui;

public static partial class ImUi {
    private static Vector2 BadgePadding => new(7f * Scale, 1f * Scale);
    private static float BadgeDotRadius => 3f * Scale;

    /// <summary>Size of a <see cref="Badge(string, ImUiTone, FontAwesomeIcon, string?)"/> (for right alignment).</summary>
    public static Vector2 CalcBadgeSize(string text, FontAwesomeIcon icon = FontAwesomeIcon.None) {
        var size = ImGui.CalcTextSize(text) + BadgePadding * 2;
        if (icon != FontAwesomeIcon.None)
            size.X += CalcIconSize(icon).X + IconGap * 0.75f;
        return size;
    }

    /// <summary>Rounded label: tinted background and border, text in the tone color.</summary>
    /// <returns>Whether the badge is hovered.</returns>
    public static bool Badge(string text, ImUiTone tone = ImUiTone.Default, FontAwesomeIcon icon = FontAwesomeIcon.None, string? tooltip = null) =>
        Badge(text, ToneColor(tone), icon, tooltip);

    /// <inheritdoc cref="Badge(string, ImUiTone, FontAwesomeIcon, string?)"/>
    public static bool Badge(string text, Vector4 color, FontAwesomeIcon icon = FontAwesomeIcon.None, string? tooltip = null) {
        var size = DrawBadge(ImGui.GetWindowDrawList(), ImGui.GetCursorScreenPos(), text, color, icon);
        ImGui.Dummy(size);
        var hovered = ImGui.IsItemHovered();
        if (tooltip != null) ToolTip(tooltip);
        return hovered;
    }

    /// <summary>Draws a badge at <paramref name="pos"/> without moving the cursor.</summary>
    /// <returns>The badge size.</returns>
    public static Vector2 DrawBadge(ImDrawListPtr drawList, Vector2 pos, string text, Vector4 color, FontAwesomeIcon icon = FontAwesomeIcon.None) {
        var padding = BadgePadding;
        var size = CalcBadgeSize(text, icon);
        var rounding = size.Y * 0.5f;

        drawList.AddRectFilled(pos, pos + size, U32(color, 0.15f), rounding);
        drawList.AddRect(pos, pos + size, U32(color, 0.35f), rounding);

        var textX = pos.X + padding.X;
        if (icon != FontAwesomeIcon.None) {
            DrawIcon(drawList, icon, new Vector2(textX, pos.Y + padding.Y), U32(color));
            textX += CalcIconSize(icon).X + IconGap * 0.75f;
        }
        drawList.AddText(new Vector2(textX, pos.Y + padding.Y), U32(color), text);
        return size;
    }

    /// <summary>Badge with a status dot before the text (running, connected, offline...).</summary>
    public static bool StatusBadge(string text, ImUiTone tone, string? tooltip = null) {
        var color = ToneColor(tone);
        var padding = BadgePadding;
        var dot = BadgeDotRadius;
        var textSize = ImGui.CalcTextSize(text);
        var size = new Vector2(padding.X * 2 + dot * 2 + IconGap * 0.75f + textSize.X, textSize.Y + padding.Y * 2);
        var pos = ImGui.GetCursorScreenPos();
        var drawList = ImGui.GetWindowDrawList();
        var rounding = size.Y * 0.5f;

        drawList.AddRectFilled(pos, pos + size, U32(color, 0.15f), rounding);
        drawList.AddRect(pos, pos + size, U32(color, 0.35f), rounding);
        drawList.AddCircleFilled(new Vector2(pos.X + padding.X + dot, pos.Y + size.Y * 0.5f), dot, U32(color));
        drawList.AddText(new Vector2(pos.X + padding.X + dot * 2 + IconGap * 0.75f, pos.Y + padding.Y), U32(color), text);

        ImGui.Dummy(size);
        var hovered = ImGui.IsItemHovered();
        if (tooltip != null) ToolTip(tooltip);
        return hovered;
    }

    /// <summary>Small solid pill with a number (counts next to titles, tabs...).</summary>
    public static void CountBadge(int count, ImUiTone tone = ImUiTone.Default) {
        var text = count.ToString();
        var color = ToneColor(tone);
        var padding = new Vector2(5f * Scale, 0f);
        var size = ImGui.CalcTextSize(text) + padding * 2;
        size.X = MathF.Max(size.X, size.Y);
        var pos = ImGui.GetCursorScreenPos();
        var drawList = ImGui.GetWindowDrawList();

        drawList.AddRectFilled(pos, pos + size, U32(color, 0.25f), size.Y * 0.5f);
        var textSize = ImGui.CalcTextSize(text);
        drawList.AddText(pos + (size - textSize) * 0.5f, U32(color), text);
        ImGui.Dummy(size);
    }

    /// <summary>
    /// Small solid pill on the top-right corner of the last item (e.g. a count on an icon button).
    /// Nothing is drawn for a null/empty <paramref name="text"/>. Usage: ImUi.IconButton(...); ImUi.CornerBadge("3");
    /// </summary>
    public static void CornerBadge(string? text, ImUiTone tone = ImUiTone.Danger) {
        if (string.IsNullOrEmpty(text)) return;

        var color = ToneColor(tone);
        var itemMin = ImGui.GetItemRectMin();
        var itemMax = ImGui.GetItemRectMax();
        var font = ImGui.GetFont();
        var fontSize = ImGui.GetFontSize() * 0.72f;
        var textSize = ImGui.CalcTextSize(text) * 0.72f;
        var height = textSize.Y + 2f * Scale;
        var width = MathF.Max(height, textSize.X + 6f * Scale);
        var min = new Vector2(itemMax.X - width + 4f * Scale, itemMin.Y - 4f * Scale);
        var max = min + new Vector2(width, height);

        // dark text on light tones (warning, success), white otherwise
        var luminance = 0.299f * color.X + 0.587f * color.Y + 0.114f * color.Z;
        var textColor = luminance > 0.6f ? new Vector4(0.08f, 0.08f, 0.08f, 1f) : Vector4.One;

        var drawList = ImGui.GetWindowDrawList();
        var windowPos = ImGui.GetWindowPos();
        drawList.PushClipRect(windowPos, windowPos + ImGui.GetWindowSize(), false);
        drawList.AddRectFilled(min, max, U32(color), height * 0.5f);
        drawList.AddRect(min, max, ImGui.GetColorU32(ImGuiCol.WindowBg), height * 0.5f, ImDrawFlags.None, 1.5f * Scale);
        drawList.AddText(font, fontSize, min + (new Vector2(width, height) - textSize) * 0.5f, U32(textColor), text);
        drawList.PopClipRect();
    }
}
