using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace ZuneCommon.Ui;

public static partial class ImUi {
    /// <summary>Tooltip line of the step sliders.</summary>
    public const string StepSliderHint = "Ctrl+click to type, right-click to reset. The - and + buttons repeat while held; Shift steps 10x.";

    /// <summary>
    /// Slider between a - and a + button, filling <paramref name="width"/> (the rest of the line when 0 or less).
    /// The buttons repeat while held and step 10x with Shift; right-click on the slider resets to <paramref name="reset"/>.
    /// </summary>
    /// <returns>True when the value changed.</returns>
    public static bool StepSlider(string id, ref float value, float min, float max, float step, float reset,
        string format = "%.2f", float width = 0, string? tooltip = null) {
        using var scope = ImRaii.PushId(id);
        var buttonWidth = ImGui.GetFrameHeight();
        var spacing = ImGui.GetStyle().ItemInnerSpacing.X;
        if (width <= 0) width = ImGui.GetContentRegionAvail().X;
        var sliderWidth = MathF.Max(40f * Scale, width - (buttonWidth + spacing) * 2);

        var changed = false;
        var stepNow = ImGui.GetIO().KeyShift ? step * 10 : step;

        using (ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, new Vector2(spacing, ImGui.GetStyle().ItemSpacing.Y))) {
            ImGui.PushButtonRepeat(true);
            if (ImGui.Button("-##minus", new Vector2(buttonWidth, 0))) { value -= stepNow; changed = true; }
            ImGui.PopButtonRepeat();
            ToolTip($"-{FormatStep(stepNow)}");

            ImGui.SameLine();
            ImGui.SetNextItemWidth(sliderWidth);
            if (ImGui.SliderFloat("##slider", ref value, min, max, format)) changed = true;
            if (ImGui.IsItemClicked(ImGuiMouseButton.Right)) { value = reset; changed = true; }
            ToolTip((tooltip != null ? tooltip + "\n" : string.Empty) + $"{StepSliderHint}\nDefault: {FormatStep(reset)}");

            ImGui.SameLine();
            ImGui.PushButtonRepeat(true);
            if (ImGui.Button("+##plus", new Vector2(buttonWidth, 0))) { value += stepNow; changed = true; }
            ImGui.PopButtonRepeat();
            ToolTip($"+{FormatStep(stepNow)}");
        }

        if (changed) value = Math.Clamp(value, min, max);
        return changed;
    }

    /// <inheritdoc cref="StepSlider(string, ref float, float, float, float, float, string, float, string?)"/>
    public static bool StepSlider(string id, ref int value, int min, int max, int step, int reset,
        string format = "%d", float width = 0, string? tooltip = null) {
        float asFloat = value;
        // integer format on a float slider: "%d" would print nothing
        var floatFormat = format == "%d" ? "%.0f" : format;
        if (!StepSlider(id, ref asFloat, min, max, step, reset, floatFormat, width, tooltip))
            return false;
        var rounded = Math.Clamp((int)MathF.Round(asFloat), min, max);
        if (rounded == value) return false;
        value = rounded;
        return true;
    }

    /// <summary>Two <see cref="StepSlider(string, ref float, float, float, float, float, string, float, string?)"/> side by side, for an X / Y pair.</summary>
    public static bool StepSlider2(string id, ref Vector2 value, Vector2 min, Vector2 max, float step, Vector2 reset,
        string format = "%.0f", float width = 0, string? tooltip = null) {
        if (width <= 0) width = ImGui.GetContentRegionAvail().X;
        var half = (width - ImGui.GetStyle().ItemSpacing.X) / 2;
        var x = value.X;
        var y = value.Y;
        var changed = StepSlider($"{id}x", ref x, min.X, max.X, step, reset.X, "X " + format, half, tooltip);
        ImGui.SameLine();
        changed |= StepSlider($"{id}y", ref y, min.Y, max.Y, step, reset.Y, "Y " + format, half, tooltip);
        if (changed) value = new Vector2(x, y);
        return changed;
    }

    private static string FormatStep(float value) =>
        MathF.Abs(value - MathF.Round(value)) < 0.0001f ? ((int)MathF.Round(value)).ToString() : value.ToString("0.###");
}
