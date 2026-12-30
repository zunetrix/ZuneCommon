using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

using ZuneCommon.Extensions;

namespace ZuneCommon.Ui;

/// <summary>Icon button at the end of a setting row, right of the field (open an editor, read the value from the game...).</summary>
public readonly record struct ImUiSettingAction(
    FontAwesomeIcon Icon,
    string Tooltip,
    Action OnClick,
    ImUiTone Tone = ImUiTone.Default,
    bool Enabled = true);

/// <summary>
/// Setting rows: the label on the left with an optional info icon, the control aligned to the right edge.
/// Rows that follow each other are split by a thin line. Meant for settings pages, inside a card.
/// On/off settings use <see cref="SettingToggle"/>; checkboxes stay for selection in lists and tables.
/// Labels take the usual "Label##id"; a colon at the end is not shown.
/// </summary>
public static partial class ImUi {
    private const float SettingControlMaxWidth = 200f;
    private const float SettingControlMaxShare = 0.45f;
    private const float SettingFieldsMaxShare = 0.6f;

    // where the next row starts when it directly follows the last one: only then a line splits them
    private static (int Frame, Vector2 Window, float Y) _settingRowEnd;

    // set by SettingFieldsWidth, 0 = the default width
    private static float _settingFieldsWidth;

    /// <summary>Tooltip of the reset button; plugins set it to a localized text.</summary>
    public static Func<string> SettingResetTooltip { get; set; } = () => "Reset to default";

    /// <summary>Width of the control of a setting row, so the fields of a page line up.</summary>
    public static float SettingControlWidth {
        get {
            var available = ImGui.GetContentRegionAvail().X;
            return MathF.Max(1f, _settingFieldsWidth > 0f
                ? MathF.Min(_settingFieldsWidth, available * SettingFieldsMaxShare)
                : MathF.Min(SettingControlMaxWidth * Scale, available * SettingControlMaxShare));
        }
    }

    /// <summary>
    /// Sets the field width of the rows drawn in the scope (scaled pixels), for pages whose values need more room
    /// than the default. Usage: using (ImUi.SettingFieldsWidth(width)) { ... }
    /// </summary>
    public static SettingFieldsWidthScope SettingFieldsWidth(float width) {
        var previous = _settingFieldsWidth;
        _settingFieldsWidth = width;
        return new SettingFieldsWidthScope(previous);
    }

    /// <summary>
    /// Whether the number or text field of the last setting row is being edited. For values that are expensive to
    /// apply: keep the edited value and apply it once this is false.
    /// </summary>
    public static bool SettingFieldActive { get; private set; }

    /// <summary>The path of a folder row, on the line below it: shortened, the tooltip shows all of it.</summary>
    public static void SettingPath(string? path) {
        TextMuted(string.IsNullOrEmpty(path) ? "-" : path.EllipsisPath(60));
        if (!string.IsNullOrEmpty(path)) ToolTip(path);
    }

    /// <summary>Width of <paramref name="icons"/> as icon buttons on one line, for <see cref="SettingRow"/>.</summary>
    public static float GetIconButtonsWidth(params ReadOnlySpan<FontAwesomeIcon> icons) {
        var width = ImGui.GetStyle().ItemSpacing.X * Math.Max(0, icons.Length - 1);
        foreach (var icon in icons) width += GetIconButtonWidth(icon);
        return width;
    }

    /// <summary>
    /// Row with any control one line high; the width of the next item is already set.
    /// Usage: using (ImUi.SettingRow("Label", help)) { ImGui.Combo("##value", ...); }
    /// </summary>
    /// <param name="width">Space for the controls, <see cref="SettingControlWidth"/> when 0.</param>
    public static SettingRowScope SettingRow(string label, string? help = null, float width = 0f) {
        if (width <= 0f) width = SettingControlWidth;
        var row = LayoutSettingRow(label, width);
        if (row.Hovered) DrawSettingRowHover(row, false);
        DrawSettingRowLabel(row, help);

        ImGui.PushID(label);
        ImGui.SetCursorScreenPos(row.Control(width, ImGui.GetFrameHeight()));
        ImGui.SetNextItemWidth(width);
        return new SettingRowScope(row.Min, row.Size);
    }

    /// <summary>On/off row. The whole row is clickable; the button of <paramref name="action"/> sits left of the switch.</summary>
    /// <returns>True on the frame the value changes.</returns>
    public static bool SettingToggle(string label, ref bool value, string? help = null, ImUiTone tone = ImUiTone.Primary,
        ImUiSettingAction? action = null) {
        var track = ToggleTrackSize;
        var controlWidth = track.X;
        if (action is { } a) controlWidth += GetIconButtonWidth(a.Icon) + ImGui.GetStyle().ItemSpacing.X;
        var row = LayoutSettingRow(label, controlWidth);
        var id = ImGui.GetID(label);

        var changed = ImGui.InvisibleButton(label, row.Size);
        if (changed) value = !value;
        var hovered = ImGui.IsItemHovered();
        var held = ImGui.IsItemActive();
        // the action button lies over the row and takes its own clicks
        if (action != null) ImGui.SetItemAllowOverlap();

        if (hovered) {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            DrawSettingRowHover(row, held);
        }
        DrawSettingRowLabel(row, help);
        DrawToggleTrack(id, row.Control(track.X, track.Y), value, tone, hovered, held);

        if (action is { } button) {
            using (ImRaii.PushId(label)) {
                ImGui.SetCursorScreenPos(row.Control(controlWidth, ImGui.GetFrameHeight()));
                DrawSettingActionButton(button);
            }
            ImGui.SetCursorScreenPos(row.Min);
            ImGui.Dummy(row.Size);
        }
        MarkSettingRowEnd();
        return changed;
    }

    /// <summary>
    /// The rows that depend on a toggle, indented below it. While it is off they are disabled, or not shown at all with
    /// <paramref name="hideWhenOff"/>: disable a row or two (nothing moves), hide a whole block.
    /// Usage: using (var options = ImUi.SettingDependents(cfg.Enabled)) { if (options.Visible) { ... } }
    /// </summary>
    public static SettingDependentsScope SettingDependents(bool enabled, bool hideWhenOff = false) {
        ImGui.Indent();
        ImGui.BeginDisabled(!enabled);
        return new SettingDependentsScope(enabled || !hideWhenOff);
    }

    /// <summary>
    /// Drag field, clamped to <paramref name="min"/>..<paramref name="max"/>. While the value is not
    /// <paramref name="defaultValue"/>, a button next to the field resets it (right click on the field does too).
    /// </summary>
    public static bool SettingDrag(string label, ref float value, float speed, float min, float max, float defaultValue,
        string format = "%.1f", string? help = null, ImUiSettingAction? action = null) {
        using var row = BeginResettableRow(label, help, MathF.Abs(value - defaultValue) > 0.0001f, action, out var reset);
        var changed = ImGui.DragFloat("##value", ref value, speed, min, max, format);
        reset |= ImGui.IsItemClicked(ImGuiMouseButton.Right);
        SettingFieldActive = ImGui.IsItemActive();
        if (changed) value = Math.Clamp(value, min, max);
        if (reset) value = defaultValue;
        DrawSettingAction(action);
        return changed || reset;
    }

    /// <inheritdoc cref="SettingDrag(string, ref float, float, float, float, float, string, string?, ImUiSettingAction?)"/>
    public static bool SettingDrag(string label, ref int value, float speed, int min, int max, int defaultValue,
        string format = "%d", string? help = null, ImUiSettingAction? action = null) {
        using var row = BeginResettableRow(label, help, value != defaultValue, action, out var reset);
        var changed = ImGui.DragInt("##value", ref value, speed, min, max, format);
        reset |= ImGui.IsItemClicked(ImGuiMouseButton.Right);
        SettingFieldActive = ImGui.IsItemActive();
        if (changed) value = Math.Clamp(value, min, max);
        if (reset) value = defaultValue;
        DrawSettingAction(action);
        return changed || reset;
    }

    /// <summary>Number field with - / + buttons, clamped and resettable like <c>SettingDrag</c>.</summary>
    public static bool SettingInt(string label, ref int value, int min, int max, int defaultValue, int step = 1,
        string? help = null, ImUiSettingAction? action = null) {
        using var row = BeginResettableRow(label, help, value != defaultValue, action, out var reset);
        var changed = ImGui.InputInt("##value", ref value, step, step, default, ImGuiInputTextFlags.AutoSelectAll);
        reset |= ImGui.IsItemClicked(ImGuiMouseButton.Right);
        SettingFieldActive = ImGui.IsItemActive();
        if (changed) value = Math.Clamp(value, min, max);
        if (reset) value = defaultValue;
        DrawSettingAction(action);
        return changed || reset;
    }

    /// <summary>Decimal field with - / + buttons, clamped and resettable like <c>SettingDrag</c>.</summary>
    public static bool SettingFloat(string label, ref float value, float min, float max, float defaultValue, float step,
        string format = "%.2f", string? help = null, ImUiSettingAction? action = null) {
        using var row = BeginResettableRow(label, help, MathF.Abs(value - defaultValue) > 0.0001f, action, out var reset);
        var changed = ImGui.InputFloat("##value", ref value, step, step, format, ImGuiInputTextFlags.AutoSelectAll);
        reset |= ImGui.IsItemClicked(ImGuiMouseButton.Right);
        SettingFieldActive = ImGui.IsItemActive();
        if (changed) value = Math.Clamp(value, min, max);
        if (reset) value = defaultValue;
        DrawSettingAction(action);
        return changed || reset;
    }

    /// <summary>Slider, clamped and resettable like <c>SettingDrag</c>.</summary>
    public static bool SettingSlider(string label, ref int value, int min, int max, int defaultValue,
        string format = "%d", string? help = null, ImUiSettingAction? action = null) {
        using var row = BeginResettableRow(label, help, value != defaultValue, action, out var reset);
        var changed = ImGui.SliderInt("##value", ref value, min, max, format, ImGuiSliderFlags.AlwaysClamp);
        reset |= ImGui.IsItemClicked(ImGuiMouseButton.Right);
        SettingFieldActive = ImGui.IsItemActive();
        if (reset) value = defaultValue;
        DrawSettingAction(action);
        return changed || reset;
    }

    /// <summary>Row with an <see cref="EnumCombo"/>.</summary>
    public static bool SettingEnum<TEnum>(string label, ref TEnum value, string[]? labels = null, string? help = null,
        ImUiSettingAction? action = null, string[]? toolTips = null) where TEnum : struct, Enum {
        using var row = SettingRow(label, help);
        ImGui.SetNextItemWidth(SettingFieldWidth(action));
        var changed = EnumCombo("##value", ref value, toolTips: toolTips, labelsOverride: labels);
        DrawSettingAction(action);
        return changed;
    }

    /// <summary>Row with a combo over <paramref name="items"/>.</summary>
    public static bool SettingCombo(string label, ref int index, string[] items, string? help = null,
        ImUiSettingAction? action = null) {
        using var row = SettingRow(label, help);
        ImGui.SetNextItemWidth(SettingFieldWidth(action));
        var changed = ImGui.Combo("##value", ref index, items, items.Length);
        DrawSettingAction(action);
        return changed;
    }

    /// <summary>Row with a short text field. Long texts (templates, regex): <see cref="SettingTextWide"/>.</summary>
    public static bool SettingText(string label, ref string value, int maxLength, string hint = "", string? help = null,
        ImUiSettingAction? action = null) {
        using var row = SettingRow(label, help);
        ImGui.SetNextItemWidth(SettingFieldWidth(action));
        var changed = ImGui.InputTextWithHint("##value", hint, ref value, maxLength);
        SettingFieldActive = ImGui.IsItemActive();
        DrawSettingAction(action);
        return changed;
    }

    /// <summary>Text field for long values: the label on its own line, the field below over the full width.</summary>
    public static bool SettingTextWide(string label, ref string value, int maxLength, string hint = "", string? help = null,
        ImUiSettingAction? action = null) {
        using var block = SettingBlock(label, help);
        ImGui.SetNextItemWidth(SettingFieldWidth(action));
        var changed = ImGui.InputTextWithHint("##value", hint, ref value, maxLength);
        SettingFieldActive = ImGui.IsItemActive();
        DrawSettingAction(action);
        return changed;
    }

    /// <summary>The label on its own line and the controls drawn in the scope below it, over the full width.</summary>
    public static SettingBlockScope SettingBlock(string label, string? help = null) {
        var row = LayoutSettingRow(label, 0f);
        DrawSettingRowLabel(row, help);
        ImGui.Dummy(row.Size);
        return new SettingBlockScope(label);
    }

    public sealed class SettingBlockScope : IDisposable {
        private readonly IDisposable _id;

        internal SettingBlockScope(string label) => _id = ImRaii.PushId(label);

        public void Dispose() {
            _id.Dispose();
            MarkSettingRowEnd();
        }
    }

    // ------------------------
    // ROW LAYOUT
    // ------------------------

    private readonly record struct SettingRowLayout(Vector2 Min, Vector2 Size, string Label, Vector2 LabelSize, float LabelWrap, bool Hovered) {
        /// <summary>Top left corner of a control aligned to the right edge and centered on the row.</summary>
        public Vector2 Control(float width, float height) =>
            new(Min.X + Size.X - width, MathF.Round(Min.Y + (Size.Y - height) * 0.5f));
    }

    // Measures the row (the label wraps in the space the control leaves) and draws the line above it.
    private static SettingRowLayout LayoutSettingRow(string label, float controlWidth) {
        var min = ImGui.GetCursorScreenPos();
        var width = MathF.Max(1f, ImGui.GetContentRegionAvail().X);

        if (_settingRowEnd == (ImGui.GetFrameCount(), ImGui.GetWindowPos(), min.Y)) {
            var lineY = MathF.Round(min.Y - ImGui.GetStyle().ItemSpacing.Y * 0.5f);
            ImGui.GetWindowDrawList().AddLine(new Vector2(min.X, lineY), new Vector2(min.X + width, lineY), U32(TextColor(BorderAlpha)), 1f * Scale);
        }

        var text = VisibleLabel(label).TrimEnd(' ', ':', '：');
        var iconWidth = IconGap + CalcIconSize(FontAwesomeIcon.InfoCircle).X;
        var wrap = MathF.Max(1f, width - controlWidth - iconWidth - IconGap * 2f);
        var labelSize = ImGui.CalcTextSize(text, false, wrap);
        var size = new Vector2(width, MathF.Max(labelSize.Y, ImGui.GetFrameHeight()) + 2f * Scale);
        var hovered = ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(min, min + size);
        return new SettingRowLayout(min, size, text, labelSize, wrap, hovered);
    }

    private static void DrawSettingRowHover(in SettingRowLayout row, bool held) {
        var margin = new Vector2(4f * Scale, 0f);
        ImGui.GetWindowDrawList().AddRectFilled(row.Min - margin, row.Min + row.Size + margin,
            U32(TextColor(held ? SurfaceHoverAlpha * 1.5f : SurfaceHoverAlpha)), Rounding * 0.5f);
    }

    private static void DrawSettingRowLabel(in SettingRowLayout row, string? help) {
        var drawList = ImGui.GetWindowDrawList();
        var pos = new Vector2(row.Min.X, MathF.Round(row.Min.Y + (row.Size.Y - row.LabelSize.Y) * 0.5f));
        drawList.AddText(ImGui.GetFont(), ImGui.GetFontSize(), pos, U32(TextColor()), row.Label, row.LabelWrap);
        if (string.IsNullOrEmpty(help)) return;

        var iconPos = new Vector2(pos.X + row.LabelSize.X + IconGap, pos.Y);
        DrawIcon(drawList, FontAwesomeIcon.InfoCircle, iconPos, U32(Style.Components.TooltipBorderColor, ImGui.GetStyle().Alpha));

        // the label and the icon both show the help
        var helpMax = new Vector2(iconPos.X + CalcIconSize(FontAwesomeIcon.InfoCircle).X, pos.Y + row.LabelSize.Y);
        if (row.Hovered && ImGui.IsMouseHoveringRect(pos, helpMax))
            DrawSettingHelp(help);
    }

    // on its own: the lambda captures the text, and inside the row's method that allocates every frame, hovered or not
    private static void DrawSettingHelp(string help) => DrawToolTip(() => ImGui.TextUnformatted(help));

    // Call right after the last item of a row, while the cursor is where the next one starts.
    private static void MarkSettingRowEnd() =>
        _settingRowEnd = (ImGui.GetFrameCount(), ImGui.GetWindowPos(), ImGui.GetCursorScreenPos().Y);

    // The reset button sits left of the field, so the fields keep their place when it shows up.
    private static SettingRowScope BeginResettableRow(string label, string? help, bool canReset, ImUiSettingAction? action, out bool reset) {
        var fieldWidth = SettingControlWidth;
        var resetWidth = GetIconButtonWidth(FontAwesomeIcon.Undo) + ImGui.GetStyle().ItemInnerSpacing.X;
        var row = SettingRow(label, help, fieldWidth + resetWidth);
        var start = ImGui.GetCursorScreenPos();

        reset = canReset && IconButton(FontAwesomeIcon.Undo, "##reset", SettingResetTooltip());

        ImGui.SetCursorScreenPos(start + new Vector2(resetWidth, 0f));
        ImGui.SetNextItemWidth(FieldWidth(fieldWidth, action));
        return row;
    }

    // inside a row, with the cursor at the start of the field
    private static float SettingFieldWidth(ImUiSettingAction? action) => FieldWidth(ImGui.GetContentRegionAvail().X, action);

    private static float FieldWidth(float width, ImUiSettingAction? action) => action is { } a
        ? MathF.Max(1f, width - GetIconButtonWidth(a.Icon) - ImGui.GetStyle().ItemInnerSpacing.X)
        : width;

    private static void DrawSettingAction(ImUiSettingAction? action) {
        if (action is not { } a) return;
        ImGui.SameLine(0f, ImGui.GetStyle().ItemInnerSpacing.X);
        DrawSettingActionButton(a);
    }

    private static void DrawSettingActionButton(ImUiSettingAction a) {
        using var disabled = ImRaii.Disabled(!a.Enabled);
        var clicked = a.Tone == ImUiTone.Default
            ? IconButton(a.Icon, "##action", a.Tooltip)
            : IconButtonStyled(a.Icon, a.Tone, "##action", a.Tooltip);
        if (clicked) a.OnClick();
    }

    public readonly struct SettingFieldsWidthScope(float previous) : IDisposable {
        public void Dispose() => _settingFieldsWidth = previous;
    }

    public readonly struct SettingDependentsScope(bool visible) : IDisposable {
        /// <summary>Whether to draw the rows; only false with hideWhenOff.</summary>
        public bool Visible => visible;

        public void Dispose() {
            ImGui.EndDisabled();
            ImGui.Unindent();
        }
    }

    public readonly struct SettingRowScope(Vector2 min, Vector2 size) : IDisposable {
        public void Dispose() {
            ImGui.PopID();
            ImGui.SetCursorScreenPos(min);
            ImGui.Dummy(size);
            MarkSettingRowEnd();
        }
    }
}
