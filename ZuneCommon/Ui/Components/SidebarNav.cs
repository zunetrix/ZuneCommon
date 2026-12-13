using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace ZuneCommon.Ui;

/// <summary>
/// Resizable side navigation: full-row items with icon and label, optional groups, search and collapse-to-icons.
/// Hover/selection fade in, and a single accent bar slides to the selected item.
/// Uses only the default font and the Dalamud FontAwesome icon font.
/// Call <see cref="Draw"/>, then draw the page content: the cursor is left on the same line, right of the splitter.
/// </summary>
public sealed class SidebarNav {
    /// <param name="Group">Items with the same group are listed under a small header; null for none.</param>
    public readonly record struct Item(string Id, string Label, FontAwesomeIcon Icon, FontAwesomeIcon Trailing = FontAwesomeIcon.None, string? Group = null);

    private readonly string _id;
    private string _search = string.Empty;

    // animation state (per instance)
    private readonly Dictionary<string, float> _eased = new();
    private float? _barY;
    private float? _barTarget;
    private float _barX;

    /// <summary>Expanded width in unscaled pixels.</summary>
    public float Width { get; set; }
    public float MinWidth { get; init; } = 120f;
    public float MaxWidth { get; init; } = 400f;
    public bool Collapsed { get; set; }
    public bool Collapsible { get; init; } = true;
    public bool Searchable { get; init; } = true;

    /// <summary>
    /// Draws behind the items, in the panel's own draw list: called with the panel's screen position and size
    /// at the start of every <see cref="Draw"/> (also when collapsed; check <see cref="Collapsed"/>).
    /// </summary>
    public Action<Vector2, Vector2>? DrawBackground { get; set; }

    public SidebarNav(string id, float width = 200f) {
        _id = id;
        Width = width;
    }

    /// <summary>Draws the sidebar and its splitter. Returns the id of the clicked item, or null.</summary>
    public string? Draw(IReadOnlyList<Item> items, string? selectedId) {
        var style = ImGui.GetStyle();
        var collapsedWidth = ItemHeight + style.WindowPadding.X * 2 + 2f * ImGuiHelpers.GlobalScale;
        var width = Collapsed ? collapsedWidth : Width * ImGuiHelpers.GlobalScale;

        // darker panel instead of a bordered child
        var windowBg = style.Colors[(int)ImGuiCol.WindowBg];
        var panelBg = new Vector4(windowBg.X * 0.6f, windowBg.Y * 0.6f, windowBg.Z * 0.6f, MathF.Max(windowBg.W, 0.85f));

        string? clicked = null;
        using (ImRaii.PushColor(ImGuiCol.ChildBg, panelBg).Push(ImGuiCol.Border, Vector4.Zero))
        using (var child = ImRaii.Child($"##{_id}_Nav", new Vector2(width, -1), true, Collapsed ? ImGuiWindowFlags.NoScrollbar : ImGuiWindowFlags.None)) {
            if (child) {
                DrawBackground?.Invoke(ImGui.GetWindowPos(), ImGui.GetWindowSize());
                DrawToolbar();

                _barTarget = null;
                var filter = !Collapsed && Searchable ? _search : string.Empty;
                string? group = null;
                var first = true;
                foreach (var item in items) {
                    if (filter.Length > 0 && !item.Label.Contains(filter, StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (item.Group != group) {
                        group = item.Group;
                        if (group != null)
                            GroupHeader(group, first);
                    }
                    first = false;

                    var selected = selectedId != null && item.Id.Equals(selectedId, StringComparison.OrdinalIgnoreCase);
                    if (NavButton(item, selected, Collapsed))
                        clicked = item.Id;
                }

                DrawBar();
            }
        }

        ImGui.SameLine(0, 0);
        DrawSplitter();
        ImGui.SameLine(0, 0);
        return clicked;
    }

    private void DrawToolbar() {
        if (!Collapsible && !Searchable)
            return;

        if (Collapsible) {
            if (ImUi.IconButton(Collapsed ? FontAwesomeIcon.AngleDoubleRight : FontAwesomeIcon.AngleDoubleLeft, $"##{_id}_Collapse",
                    Collapsed ? "Expand sidebar" : "Collapse sidebar", size: new Vector2(ItemHeight, ImGui.GetFrameHeight()))) {
                Collapsed = !Collapsed;
            }
        }

        if (Searchable && !Collapsed) {
            if (Collapsible) ImGui.SameLine();
            ImGui.SetNextItemWidth(-1);
            ImGui.InputTextWithHint($"##{_id}_Search", "Search...", ref _search, 64);
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
    }

    private void GroupHeader(string group, bool first) {
        if (!first)
            ImGui.Spacing();

        if (Collapsed) {
            if (!first)
                ImGui.Separator();
            return;
        }

        ImGui.SetWindowFontScale(0.85f);
        ImGui.TextColored(ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled], group.ToUpper(CultureInfo.CurrentUICulture));
        ImGui.SetWindowFontScale(1f);
    }

    private static float ItemHeight => ImGui.GetFrameHeight() + 10f * ImGuiHelpers.GlobalScale;

    private static Vector4 Accent => ThemeManager.Resolve(ImGuiCol.Header, Style.Components.ButtonBlueHovered) with { W = 1f };

    private bool NavButton(Item item, bool selected, bool iconOnly) {
        var scale = ImGuiHelpers.GlobalScale;
        var height = ItemHeight;
        var size = new Vector2(MathF.Max(height, ImGui.GetContentRegionAvail().X), height);
        var min = ImGui.GetCursorScreenPos();
        var max = min + size;

        var clicked = ImGui.InvisibleButton($"##{_id}_Item_{item.Id}", size);
        var hovered = ImGui.IsItemHovered();
        var held = ImGui.IsItemActive();
        var hoverT = Ease(item.Id + "#hover", hovered);
        var activeT = Ease(item.Id + "#active", selected);

        var style = ImGui.GetStyle();
        var drawList = ImGui.GetWindowDrawList();
        var rounding = 7f * scale;
        var accent = Accent;

        // hover fill fades out as the selection fill fades in
        var hoverFill = hoverT * (1f - activeT);
        if (hoverFill > 0.01f) {
            var hoverColor = style.Colors[(int)(held ? ImGuiCol.HeaderActive : ImGuiCol.HeaderHovered)];
            drawList.AddRectFilled(min, max, ImGui.ColorConvertFloat4ToU32(hoverColor with { W = hoverColor.W * hoverFill }), rounding);
        }
        if (activeT > 0.01f)
            drawList.AddRectFilled(min, max, ImGui.ColorConvertFloat4ToU32(accent with { W = (hovered ? 0.30f : 0.22f) * activeT }), rounding);

        if (selected) {
            var local = min - ImGui.GetWindowPos();
            _barTarget = local.Y + ImGui.GetScrollY();
            _barX = local.X;
        }

        var text = style.Colors[(int)ImGuiCol.Text];
        var muted = Vector4.Lerp(style.Colors[(int)ImGuiCol.TextDisabled], text, 0.45f);
        var accentIcon = Vector4.Lerp(accent, Vector4.One, 0.25f);
        var iconColor = ImGui.ColorConvertFloat4ToU32(Vector4.Lerp(Vector4.Lerp(muted, text, hoverT), accentIcon, activeT));
        var labelColor = ImGui.ColorConvertFloat4ToU32(Vector4.Lerp(muted, text, MathF.Max(hoverT, activeT)));
        var dimColor = ImGui.GetColorU32(ImGuiCol.TextDisabled);
        var iconSlot = height;

        using (ImRaii.PushFont(UiBuilder.IconFont)) {
            var glyph = item.Icon.ToIconString();
            var glyphSize = ImGui.CalcTextSize(glyph);
            var slotX = iconOnly ? (size.X - glyphSize.X) * 0.5f : (iconSlot - glyphSize.X) * 0.5f + 2f * scale;
            drawList.AddText(new Vector2(min.X + slotX, min.Y + (height - glyphSize.Y) * 0.5f), iconColor, glyph);
        }

        if (!iconOnly) {
            var trailingWidth = 0f;
            if (item.Trailing != FontAwesomeIcon.None) {
                using (ImRaii.PushFont(UiBuilder.IconFont)) {
                    var glyph = item.Trailing.ToIconString();
                    var glyphSize = ImGui.CalcTextSize(glyph);
                    trailingWidth = glyphSize.X + 10f * scale;
                    var pos = new Vector2(max.X - trailingWidth + 2f * scale, min.Y + (height - glyphSize.Y) * 0.5f);
                    drawList.AddText(pos, dimColor, glyph);
                }
            }

            var labelMin = new Vector2(min.X + iconSlot + 2f * scale, min.Y);
            var labelMax = new Vector2(max.X - trailingWidth - 4f * scale, max.Y);
            var labelSize = ImGui.CalcTextSize(item.Label);
            ImGui.PushClipRect(labelMin, labelMax, true);
            drawList.AddText(new Vector2(labelMin.X, min.Y + (height - labelSize.Y) * 0.5f), labelColor, item.Label);
            ImGui.PopClipRect();

            if (hovered && labelMin.X + labelSize.X > labelMax.X)
                ImUi.ToolTip(item.Label);
        } else if (hovered) {
            ImUi.ToolTip(item.Label);
        }

        return clicked;
    }

    /// <summary>One accent bar for the whole list, sliding towards the selected item.</summary>
    private void DrawBar() {
        if (_barTarget is not { } target) {
            _barY = null; // selection hidden (search): snap when it shows again
            return;
        }

        var y = _barY is { } last ? last + (target - last) * Step(22f) : target;
        if (MathF.Abs(y - target) < 0.3f)
            y = target;
        _barY = y;

        var scale = ImGuiHelpers.GlobalScale;
        var height = ItemHeight;
        var barHeight = height * 0.55f;
        var topLeft = ImGui.GetWindowPos() + new Vector2(_barX, y - ImGui.GetScrollY() + (height - barHeight) * 0.5f);
        var top = ImGui.GetColorU32(ImGuiCol.CheckMark);
        var bottom = ImGui.ColorConvertFloat4ToU32(Vector4.Lerp(Accent, Vector4.One, 0.15f));
        ImGui.GetWindowDrawList().AddRectFilledMultiColor(topLeft, topLeft + new Vector2(3f * scale, barHeight), top, top, bottom, bottom);
    }

    private static float Step(float rate) => 1f - MathF.Exp(-rate * MathF.Min(ImGui.GetIO().DeltaTime, 0.1f));

    private float Ease(string key, bool on, float rate = 18f) {
        var target = on ? 1f : 0f;
        if (!_eased.TryGetValue(key, out var value)) {
            value = target;
        } else {
            value += (target - value) * Step(rate);
            if (MathF.Abs(target - value) < 0.005f)
                value = target;
        }
        _eased[key] = value;
        return value;
    }

    private void DrawSplitter() {
        var scale = ImGuiHelpers.GlobalScale;
        var splitterWidth = 6f * scale;
        var min = ImGui.GetCursorScreenPos();

        ImGui.InvisibleButton($"##{_id}_Splitter", new Vector2(splitterWidth, -1));
        if (Collapsed)
            return;

        var hovered = ImGui.IsItemHovered();
        var active = ImGui.IsItemActive();
        if (hovered || active) {
            ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeEw);
            var x = min.X + splitterWidth * 0.5f;
            ImGui.GetWindowDrawList().AddLine(new Vector2(x, min.Y), new Vector2(x, ImGui.GetItemRectMax().Y),
                ImGui.GetColorU32(active ? ImGuiCol.SeparatorActive : ImGuiCol.SeparatorHovered), 2f * scale);
        }

        if (hovered && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
            Width = Math.Clamp(200f, MinWidth, MaxWidth);

        if (active && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
            Width = Math.Clamp(Width + ImGui.GetIO().MouseDelta.X / scale, MinWidth, MaxWidth);
    }
}
