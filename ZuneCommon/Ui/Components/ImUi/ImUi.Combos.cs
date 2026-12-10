using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace ZuneCommon.Ui;

public static partial class ImUi {
    private sealed class SearchComboState {
        public string Filter = string.Empty;
        public int Nav = -1;
        public readonly List<int> Matches = [];
    }

    // filter / keyboard state of each open search combo, keyed by ImGui id (dropped when the combo closes)
    private static readonly Dictionary<uint, SearchComboState> SearchCombos = [];

    /// <summary>
    /// Combo with a search field on top of the list. The field is focused when the combo opens; type to filter
    /// (case-insensitive), Up/Down move the highlight, Enter picks it, Escape closes. The state is kept per id,
    /// so no instance is needed. <paramref name="placeholder"/> is shown muted while nothing is selected.
    /// <paramref name="border"/> gives the list the tooltip border (on by default); false draws it with none.
    /// </summary>
    /// <returns>True on the frame an option is picked.</returns>
    public static bool SearchCombo(
        string label,
        IReadOnlyList<string> options,
        ref string selected,
        string? placeholder = null,
        int maxVisible = 8,
        string searchHint = "Search...",
        bool border = true) {
        var id = ImGui.GetID(label);
        var isPlaceholder = string.IsNullOrEmpty(selected);
        var preview = isPlaceholder ? placeholder ?? string.Empty : selected;

        bool open;
        // read by BeginCombo (preview text, popup border like the help marker tooltip), popped before the list is drawn
        using (ImRaii.PushColor(ImGuiCol.Text, MutedTextColor, isPlaceholder)
                   .Push(ImGuiCol.Border, Style.Components.TooltipBorderColor, border))
        using (ImRaii.PushStyle(ImGuiStyleVar.PopupBorderSize, border ? 1f : 0f)) {
            open = ImGui.BeginCombo(label, preview, ImGuiComboFlags.HeightLargest);
        }

        if (!open) {
            SearchCombos.Remove(id);
            return false;
        }

        var changed = false;
        var close = false;
        try {
            var appearing = ImGui.IsWindowAppearing();
            if (!SearchCombos.TryGetValue(id, out var state)) {
                if (SearchCombos.Count > 64) SearchCombos.Clear();
                state = SearchCombos[id] = new SearchComboState();
            }

            if (appearing) ImGui.SetKeyboardFocusHere();
            ImGui.SetNextItemWidth(-1);
            var filterChanged = ImGui.InputTextWithHint("##search", searchHint, ref state.Filter, 128);

            if (appearing || filterChanged) {
                state.Matches.Clear();
                for (var i = 0; i < options.Count; i++) {
                    if (state.Filter.Length == 0 || options[i].Contains(state.Filter, StringComparison.OrdinalIgnoreCase))
                        state.Matches.Add(i);
                }
                // highlight the current value when opening, the first match while typing
                state.Nav = filterChanged ? (state.Matches.Count > 0 ? 0 : -1) : IndexOfOption(state.Matches, options, selected);
            }

            var navMoved = false;
            if (state.Matches.Count > 0) {
                if (ImGui.IsKeyPressed(ImGuiKey.DownArrow)) {
                    state.Nav = Math.Min(state.Nav + 1, state.Matches.Count - 1);
                    navMoved = true;
                } else if (ImGui.IsKeyPressed(ImGuiKey.UpArrow)) {
                    state.Nav = Math.Max(state.Nav - 1, 0);
                    navMoved = true;
                }
            }

            if (!appearing && (ImGui.IsKeyPressed(ImGuiKey.Enter) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter))) {
                if (state.Nav >= 0 && state.Nav < state.Matches.Count) {
                    selected = options[state.Matches[state.Nav]];
                    changed = true;
                }
                close = true;
            } else if (!appearing && ImGui.IsKeyPressed(ImGuiKey.Escape)) {
                close = true;
            }

            var rows = Math.Clamp(state.Matches.Count, 3, Math.Max(3, maxVisible));
            var listHeight = rows * ImGui.GetTextLineHeightWithSpacing() + ImGui.GetStyle().ItemSpacing.Y;
            using (var child = ImRaii.Child("##searchComboList", new Vector2(-1, listHeight), false)) {
                if (child) {
                    if (state.Matches.Count == 0)
                        TextMuted(options.Count == 0 ? "No options" : "No results");

                    var navHighlight = ImGui.GetColorU32(ImGuiCol.HeaderHovered);
                    for (var n = 0; n < state.Matches.Count; n++) {
                        var option = options[state.Matches[n]];
                        var isSelected = option == selected;
                        var isNav = n == state.Nav;
                        using var itemId = ImRaii.PushId(state.Matches[n]);
                        using (ImRaii.PushColor(ImGuiCol.Header, navHighlight, isNav && !isSelected)) {
                            if (ImGui.Selectable(option, isSelected || isNav)) {
                                selected = option;
                                changed = true;
                                close = true;
                            }
                        }
                        if (ImGui.IsItemHovered() && ImGui.GetIO().MouseDelta != Vector2.Zero)
                            state.Nav = n;
                        if (isNav && (navMoved || appearing))
                            ImGui.SetScrollHereY();
                    }
                }
            }

            if (close) ImGui.CloseCurrentPopup();
        } finally {
            ImGui.EndCombo();
        }

        if (close) SearchCombos.Remove(id);
        return changed;
    }

    /// <summary>
    /// Search combo where every option has a checkbox and the popup stays open while toggling.
    /// <see cref="DisabledReason"/> greys the option out and shows the reason as its tooltip.
    /// </summary>
    public readonly record struct MultiComboOption(
        string Label,
        bool Checked,
        string? DisabledReason = null,
        string? Tooltip = null);

    /// <summary>
    /// Multi-select <see cref="SearchCombo"/>: a search field on top of a list of checkbox options. The preview shows
    /// the first checked label and how many more are checked ("Ana +2"), with every checked label in its tooltip,
    /// or <paramref name="placeholder"/> muted when none is.
    /// Type to filter, Up/Down move the highlight, Enter toggles it, Escape closes. The popup stays open while
    /// toggling. The "All" option on top checks every shown (filtered) option that is not disabled, or unchecks
    /// them when they all are; <paramref name="showAll"/> false hides it. <paramref name="showUncheckAll"/> adds an
    /// "Uncheck all" button that unchecks every checked option, shown or not. The popup is at least as wide as the
    /// widest option, so its label is not cut when the combo is narrow. The options are not changed: the caller
    /// flips the returned ones.
    /// </summary>
    /// <returns>The indexes (in <paramref name="options"/>) of the options toggled this frame; empty when none.</returns>
    public static IReadOnlyList<int> MultiSearchCombo(
        string label,
        IReadOnlyList<MultiComboOption> options,
        string? placeholder = null,
        int maxVisible = 10,
        string searchHint = "Search...",
        bool showAll = true,
        bool showUncheckAll = false,
        string uncheckAllLabel = "Uncheck all") {
        var id = ImGui.GetID(label);

        var checkedCount = 0;
        string? firstChecked = null;
        foreach (var option in options) {
            if (!option.Checked) continue;
            checkedCount++;
            firstChecked ??= option.Label;
        }
        var isPlaceholder = checkedCount == 0;
        var preview = isPlaceholder ? placeholder ?? string.Empty
            : checkedCount == 1 ? firstChecked! : $"{firstChecked} +{checkedCount - 1}";

        // popup width: the widest option (checkbox + label) instead of the combo frame, which can be narrow;
        // BeginCombo still raises it to the frame width. Measured only while open (its state exists from the second
        // frame on; the first frame of a popup is not shown): many closed combos with long lists stay cheap.
        if (SearchCombos.ContainsKey(id)) {
            var style = ImGui.GetStyle();
            var widestLabel = 0f;
            foreach (var option in options)
                widestLabel = Math.Max(widestLabel, ImGui.CalcTextSize(option.Label).X);
            var popupWidth = ImGui.GetFrameHeight() + style.ItemInnerSpacing.X + widestLabel
                             + style.WindowPadding.X * 2 + style.ScrollbarSize;
            popupWidth = Math.Min(popupWidth, ImGui.GetMainViewport().Size.X * 0.5f);
            ImGui.SetNextWindowSizeConstraints(new Vector2(popupWidth, 0), new Vector2(float.MaxValue, float.MaxValue));
        }

        bool open;
        using (ImRaii.PushColor(ImGuiCol.Text, MutedTextColor, isPlaceholder)
                   .Push(ImGuiCol.Border, Style.Components.TooltipBorderColor))
        using (ImRaii.PushStyle(ImGuiStyleVar.PopupBorderSize, 1f)) {
            open = ImGui.BeginCombo(label, preview, ImGuiComboFlags.HeightLargest);
        }

        if (!open) {
            // the preview shows only the first: list them all on hover
            if (checkedCount > 1 && ImGui.IsItemHovered()) {
                var checkedLabels = new StringBuilder();
                foreach (var option in options) {
                    if (!option.Checked) continue;
                    if (checkedLabels.Length > 0) checkedLabels.Append('\n');
                    checkedLabels.Append(option.Label);
                }
                ToolTip(checkedLabels.ToString());
            }
            SearchCombos.Remove(id);
            return [];
        }

        var toggled = new List<int>();
        var close = false;
        try {
            var appearing = ImGui.IsWindowAppearing();
            if (!SearchCombos.TryGetValue(id, out var state)) {
                if (SearchCombos.Count > 64) SearchCombos.Clear();
                state = SearchCombos[id] = new SearchComboState();
            }

            if (appearing) ImGui.SetKeyboardFocusHere();
            ImGui.SetNextItemWidth(-1);
            var filterChanged = ImGui.InputTextWithHint("##search", searchHint, ref state.Filter, 128);

            if (appearing || filterChanged) {
                state.Matches.Clear();
                for (var i = 0; i < options.Count; i++) {
                    if (state.Filter.Length == 0 || options[i].Label.Contains(state.Filter, StringComparison.OrdinalIgnoreCase))
                        state.Matches.Add(i);
                }
                state.Nav = filterChanged && state.Matches.Count > 0 ? 0 : -1;
            }

            var navMoved = false;
            if (state.Matches.Count > 0) {
                if (ImGui.IsKeyPressed(ImGuiKey.DownArrow)) {
                    state.Nav = Math.Min(state.Nav + 1, state.Matches.Count - 1);
                    navMoved = true;
                } else if (ImGui.IsKeyPressed(ImGuiKey.UpArrow)) {
                    state.Nav = Math.Max(state.Nav - 1, 0);
                    navMoved = true;
                }
            }

            if (!appearing && (ImGui.IsKeyPressed(ImGuiKey.Enter) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter))) {
                if (state.Nav >= 0 && state.Nav < state.Matches.Count && options[state.Matches[state.Nav]].DisabledReason == null)
                    toggled.Add(state.Matches[state.Nav]);
            } else if (!appearing && ImGui.IsKeyPressed(ImGuiKey.Escape)) {
                close = true;
            }

            // "All": acts on the shown options that can be toggled
            if (showAll) DrawMultiComboAll(state, options, toggled);
            if (showUncheckAll) DrawMultiComboUncheckAll(options, checkedCount, uncheckAllLabel, toggled);

            var rowHeight = ImGui.GetFrameHeightWithSpacing();
            var rows = Math.Clamp(state.Matches.Count, 3, Math.Max(3, maxVisible));
            using (var child = ImRaii.Child("##multiComboList", new Vector2(-1, rows * rowHeight), false)) {
                if (child) {
                    if (state.Matches.Count == 0)
                        TextMuted(options.Count == 0 ? "No options" : "No results");

                    var drawList = ImGui.GetWindowDrawList();
                    var navHighlight = ImGui.GetColorU32(ImGuiCol.HeaderHovered);
                    for (var n = 0; n < state.Matches.Count; n++) {
                        var index = state.Matches[n];
                        var option = options[index];

                        // keyboard highlight behind the row
                        if (n == state.Nav) {
                            var rowStart = ImGui.GetCursorScreenPos();
                            drawList.AddRectFilled(rowStart,
                                rowStart + new Vector2(ImGui.GetContentRegionAvail().X, ImGui.GetFrameHeight()),
                                navHighlight, Rounding * 0.5f);
                        }

                        var on = option.Checked;
                        using (ImRaii.PushId(index))
                        using (ImRaii.Disabled(option.DisabledReason != null)) {
                            if (ImGui.Checkbox(option.Label, ref on) && !toggled.Contains(index))
                                toggled.Add(index);
                        }
                        var tooltip = option.DisabledReason ?? option.Tooltip;
                        if (tooltip != null) ToolTip(tooltip);
                        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled) && ImGui.GetIO().MouseDelta != Vector2.Zero)
                            state.Nav = n;
                        if (n == state.Nav && navMoved)
                            ImGui.SetScrollHereY();
                    }
                }
            }

            if (close) ImGui.CloseCurrentPopup();
        } finally {
            ImGui.EndCombo();
        }

        if (close) SearchCombos.Remove(id);
        return toggled;
    }

    /// <summary>
    /// "All (n/m)" checkbox above the list: checks every shown option that is not disabled, or unchecks them when
    /// they all are. Replaces <paramref name="toggled"/> with the options it flips.
    /// </summary>
    private static void DrawMultiComboAll(SearchComboState state, IReadOnlyList<MultiComboOption> options, List<int> toggled) {
        var togglable = 0;
        var togglableChecked = 0;
        foreach (var index in state.Matches) {
            if (options[index].DisabledReason != null) continue;
            togglable++;
            if (options[index].Checked) togglableChecked++;
        }

        var allOn = togglable > 0 && togglableChecked == togglable;
        var allLabel = state.Filter.Length > 0 ? "All shown" : "All";
        using (ImRaii.Disabled(togglable == 0)) {
            if (ImGui.Checkbox($"{allLabel} ({togglableChecked}/{togglable})##multiComboAll", ref allOn)) {
                toggled.Clear();
                foreach (var index in state.Matches) {
                    // all checked: uncheck them; otherwise check the unchecked ones
                    if (options[index].DisabledReason == null && options[index].Checked != allOn)
                        toggled.Add(index);
                }
            }
        }
        ImGui.Separator();
    }

    /// <summary>
    /// "Uncheck all (n)" button above the list: unchecks every checked option that is not disabled, including the
    /// ones the filter hides. Replaces <paramref name="toggled"/> with the options it flips.
    /// </summary>
    private static void DrawMultiComboUncheckAll(IReadOnlyList<MultiComboOption> options, int checkedCount, string label,
        List<int> toggled) {
        using (ImRaii.Disabled(checkedCount == 0)) {
            if (ImGui.Button($"{label} ({checkedCount})##multiComboUncheckAll", new Vector2(-1, 0))) {
                toggled.Clear();
                for (var i = 0; i < options.Count; i++) {
                    if (options[i].Checked && options[i].DisabledReason == null)
                        toggled.Add(i);
                }
            }
        }
        ImGui.Separator();
    }

    private static int IndexOfOption(List<int> matches, IReadOnlyList<string> options, string value) {
        for (var n = 0; n < matches.Count; n++) {
            if (options[matches[n]] == value) return n;
        }
        return -1;
    }
}
