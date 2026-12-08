using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

namespace ZuneCommon.Ui;

/// <summary>
/// Segment group: square icon buttons joined on a shared background, the active ones in the accent color.
/// An armed group (e.g. any option on) gets an accent border, so it reads from afar.
/// Usage: using (ImUi.SegmentGroup(a || b)) { ImUi.SegmentToggle(icon, ref a, ...); ImGui.SameLine(); ImUi.SegmentToggle(icon, ref b, ...); }
/// </summary>
public static partial class ImUi {
    public static SegmentGroupScope SegmentGroup(bool armed = false) => new(armed);

    /// <summary>Segment that flips <paramref name="value"/>.</summary>
    /// <returns>True when the value changed.</returns>
    public static bool SegmentToggle(FontAwesomeIcon icon, ref bool value, string? tooltipOn = null, string? tooltipOff = null, string? id = null) {
        if (!SegmentButton(icon, value, value ? tooltipOn : tooltipOff ?? tooltipOn, id))
            return false;
        value = !value;
        return true;
    }

    /// <summary>Segment drawn as <paramref name="active"/> (e.g. one of several exclusive modes).</summary>
    /// <returns>True when clicked.</returns>
    public static bool SegmentButton(FontAwesomeIcon icon, bool active, string? tooltip = null, string? id = null) {
        var accent = AccentColor;
        var size = new Vector2(MathF.Max(ImGui.GetFrameHeight(), GetIconButtonWidth(icon)), ImGui.GetFrameHeight());
        var hovered = ImGui.GetStyle().Colors[(int)ImGuiCol.HeaderHovered];
        using (ImRaii.PushColor(ImGuiCol.Button, active ? accent with { W = 0.30f } : Vector4.Zero)
                   .Push(ImGuiCol.ButtonHovered, active ? accent with { W = 0.42f } : hovered)
                   .Push(ImGuiCol.ButtonActive, accent with { W = 0.55f })
                   .Push(ImGuiCol.Border, Vector4.Zero)) {
            return IconButton(icon, id ?? $"seg{(int)icon}", tooltip, active ? Vector4.Lerp(accent, Vector4.One, 0.25f) : null, size);
        }
    }

    public sealed class SegmentGroupScope : IDisposable {
        private readonly bool _armed;
        private readonly ImRaii.StyleDisposable _style;

        internal SegmentGroupScope(bool armed) {
            _armed = armed;
            var drawList = ImGui.GetWindowDrawList();
            drawList.ChannelsSplit(2);
            drawList.ChannelsSetCurrent(1);
            _style = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, new Vector2(1f * Scale, ImGui.GetStyle().ItemSpacing.Y))
                .Push(ImGuiStyleVar.FrameRounding, 4f * Scale)
                .Push(ImGuiStyleVar.FrameBorderSize, 0f);
            ImGui.BeginGroup();
        }

        public void Dispose() {
            ImGui.EndGroup();
            _style.Dispose();

            var inset = new Vector2(2f * Scale);
            var min = ImGui.GetItemRectMin() - inset;
            var max = ImGui.GetItemRectMax() + inset;
            var rounding = 6f * Scale;

            var drawList = ImGui.GetWindowDrawList();
            drawList.ChannelsSetCurrent(0);
            drawList.AddRectFilled(min, max, ImGui.GetColorU32(ImGuiCol.FrameBg), rounding);
            drawList.AddRect(min, max, _armed ? U32(AccentColor, 0.7f) : U32(TextColor(BorderStrongAlpha)), rounding, ImDrawFlags.None, _armed ? 1.5f * Scale : 1f);
            drawList.ChannelsMerge();
        }
    }
}
