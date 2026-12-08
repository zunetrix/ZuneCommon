using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;

namespace ZuneCommon.Ui;

public static partial class ImUi {
    /// <summary>
    /// Status pill (dot + short text) in the current window's title bar, right after the title.
    /// Call it from the window's Draw. <paramref name="windowName"/> is the window's full name ("Title###id" works);
    /// <paramref name="pulse"/> makes the dot breathe (e.g. while something runs).
    /// </summary>
    public static void TitleBarPill(string windowName, string text, ImUiTone tone, bool pulse = false, bool hasCollapseButton = true) =>
        TitleBarPill(windowName, text, ToneColor(tone), pulse, hasCollapseButton);

    /// <inheritdoc cref="TitleBarPill(string, string, ImUiTone, bool, bool)"/>
    public static void TitleBarPill(string windowName, string text, Vector4 color, bool pulse = false, bool hasCollapseButton = true) {
        var style = ImGui.GetStyle();
        var windowPos = ImGui.GetWindowPos();
        var windowWidth = ImGui.GetWindowWidth();
        var barHeight = ImGui.GetFontSize() + style.FramePadding.Y * 2;

        var hash = windowName.IndexOf("##", StringComparison.Ordinal);
        var title = hash >= 0 ? windowName[..hash] : windowName;
        var titleStart = style.FramePadding.X + (hasCollapseButton ? ImGui.GetFontSize() + style.ItemInnerSpacing.X : 0f);

        var textSize = ImGui.CalcTextSize(text);
        var dot = 3f * Scale;
        var padding = new Vector2(7f * Scale, 1.5f * Scale);
        var height = MathF.Min(textSize.Y + padding.Y * 2, barHeight - 4f * Scale);
        var width = padding.X * 2 + dot * 2 + 4f * Scale + textSize.X;
        var topLeft = new Vector2(windowPos.X + titleStart + ImGui.CalcTextSize(title).X + 8f * Scale, windowPos.Y + (barHeight - height) * 0.5f);

        var drawList = ImGui.GetWindowDrawList();
        drawList.PushClipRect(windowPos, windowPos + new Vector2(windowWidth, barHeight), false);
        drawList.AddRectFilled(topLeft, topLeft + new Vector2(width, height), U32(color, 0.15f), height * 0.5f);
        var dotAlpha = pulse ? 0.55f + 0.45f * MathF.Sin((float)ImGui.GetTime() * 4f) : 1f;
        drawList.AddCircleFilled(new Vector2(topLeft.X + padding.X + dot, topLeft.Y + height * 0.5f), dot, U32(color, dotAlpha));
        drawList.AddText(new Vector2(topLeft.X + padding.X + dot * 2 + 4f * Scale, topLeft.Y + (height - textSize.Y) * 0.5f), U32(color), text);
        drawList.PopClipRect();
    }
}
