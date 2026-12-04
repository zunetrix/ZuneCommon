using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace ZuneCommon.Ui;

public static partial class ImUi {
    /// <summary>Thin progress bar spanning the available width, with explicit colors (e.g. a theme accent).</summary>
    /// <param name="background">Track color. Default: <paramref name="fill"/> at 20% alpha.</param>
    public static void ProgressBarThin(float fraction, Vector4 fill, Vector4? background = null, float height = 4f) {
        var barHeight = height * Scale;
        var width = MathF.Max(1f, ImGui.GetContentRegionAvail().X);
        var pos = ImGui.GetCursorScreenPos();
        var drawList = ImGui.GetWindowDrawList();

        drawList.AddRectFilled(pos, pos + new Vector2(width, barHeight), background is { } bg ? U32(bg) : U32(fill, 0.2f), barHeight / 2f);
        var clamped = Math.Clamp(fraction, 0f, 1f);
        if (clamped > 0f)
            drawList.AddRectFilled(pos, pos + new Vector2(width * clamped, barHeight), U32(fill), barHeight / 2f);

        ImGui.Dummy(new Vector2(width, barHeight));
    }

    /// <summary>
    /// Full-width progress bar with a text overlay, for tasks (imports, downloads...).
    /// A negative <paramref name="fraction"/> shows an indeterminate bar (total not known yet).
    /// </summary>
    /// <param name="color">Fill color. Default: the <see cref="ImUiTone.Success"/> tone.</param>
    public static void ProgressBarLabeled(float fraction, string? text = null, Vector4? color = null, float height = 20f) {
        using var _ = ImRaii.PushColor(ImGuiCol.PlotHistogram, color ?? ToneColor(ImUiTone.Success));
        ImGui.ProgressBar(fraction, new Vector2(-1, height * Scale), text ?? string.Empty);
    }

    /// <summary>
    /// Full-width seek slider showing "current / duration". Right click seeks to the start.
    /// Disabled (shows 0:00 / 0:00) while <paramref name="duration"/> is zero.
    /// </summary>
    /// <param name="seekTo">The time the user picked, when this returns true.</param>
    /// <returns>True when the user moved the slider or right-clicked it.</returns>
    public static bool SeekBar(string id, TimeSpan current, TimeSpan duration, out TimeSpan seekTo, string? tooltip = null) {
        seekTo = current;
        var changed = false;
        ImGui.SetNextItemWidth(-1);

        if (duration <= TimeSpan.Zero) {
            float zero = 0;
            ImGui.SliderFloat($"##{id}", ref zero, 0, 1, "0:00 / 0:00", ImGuiSliderFlags.NoInput);
        } else {
            var progress = (float)Math.Clamp(current / duration, 0d, 1d);
            var format = $"{FormatPlaybackTime(current)} / {FormatPlaybackTime(duration)}";
            if (ImGui.SliderFloat($"##{id}", ref progress, 0, 1, format, ImGuiSliderFlags.AlwaysClamp | ImGuiSliderFlags.NoRoundToFormat)) {
                seekTo = duration * progress;
                changed = true;
            }
            if (ImGui.IsItemClicked(ImGuiMouseButton.Right)) {
                seekTo = TimeSpan.Zero;
                changed = true;
            }
        }

        if (tooltip != null)
            ToolTip(tooltip);
        return changed;
    }

    /// <summary>
    /// One row with <paramref name="current"/> on the left, <paramref name="total"/> on the right (h:mm:ss)
    /// and an optional centered label, e.g. under a <see cref="SeekBar"/> or a thin progress bar.
    /// </summary>
    public static void TimeLabels(TimeSpan current, TimeSpan total, string? center = null, Vector4? centerColor = null) {
        var startX = ImGui.GetCursorPosX();
        var width = ImGui.GetContentRegionAvail().X;

        ImGui.TextUnformatted(FormatLongTime(current));

        if (!string.IsNullOrEmpty(center)) {
            ImGui.SameLine(startX + (width - ImGui.CalcTextSize(center).X) / 2);
            if (centerColor is { } color) ImGui.TextColored(color, center);
            else ImGui.TextUnformatted(center);
        }

        var totalText = FormatLongTime(total);
        ImGui.SameLine(startX + width - ImGui.CalcTextSize(totalText).X);
        ImGui.TextUnformatted(totalText);
    }

    /// <summary>"mm:ss", or "h:mm:ss" past one hour.</summary>
    public static string FormatPlaybackTime(TimeSpan time) =>
        time.Hours != 0 ? $"{time.Hours}:{time.Minutes:00}:{time.Seconds:00}" : $"{time.Minutes:00}:{time.Seconds:00}";

    private static string FormatLongTime(TimeSpan time) => $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}";
}
