using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using ZuneCommon.Ui;

namespace ZuneCommon.Bars;

public sealed partial class BarEditorWindow {
    private sealed class ConditionEditorState {
        // the expression the rows were built from / last wrote; another value means it changed elsewhere (sync, undo)
        public string Source = string.Empty;
        public BarConditionRows? Rows;
        public bool Advanced;
    }

    // per bar or item being edited; dropped with them
    private readonly ConditionalWeakTable<object, ConditionEditorState> _conditionStates = new();

    private static readonly Vector4 TrueColor = new(0.45f, 0.85f, 0.45f, 1f);
    private static readonly Vector4 FalseColor = new(0.95f, 0.45f, 0.45f, 1f);

    private void DrawConditionEditor(object owner, string condition, Action<string> set) {
        var kinds = _catalog?.Kinds ?? [];
        var state = _conditionStates.GetValue(owner, _ => new ConditionEditorState { Source = "\0" });

        if (state.Source != condition) {
            var first = state.Source == "\0";
            state.Source = condition;
            if (kinds.Count > 0 && BarConditionRows.TryParse(condition, kinds, out var rows)) {
                state.Rows = rows;
                if (first) state.Advanced = false;
            } else {
                state.Rows = null;
                state.Advanced = true;
            }
        }

        void Write(string value) {
            state.Source = value;
            set(value);
            Changed();
        }

        if (kinds.Count == 0 || state.Advanced || state.Rows == null)
            DrawConditionText(state, kinds, condition, Write);
        else
            DrawConditionRows(state.Rows, kinds, Write, () => state.Advanced = true);

        DrawConditionResult(condition);
    }

    private void DrawConditionRows(BarConditionRows rows, IReadOnlyList<BarConditionKind> kinds, Action<string> write, Action switchToText) {
        var changed = false;

        if (rows.Rows.Count == 0) {
            ImUi.TextMuted("Always shown. Add a condition to show it only when it is true.");
        } else if (rows.Rows.Count > 1) {
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted("Show when");
            ImGui.SameLine();
            var join = rows.Join;
            ImGui.SetNextItemWidth(160 * ImGuiHelpers.GlobalScale);
            if (ImUi.EnumCombo("##join", ref join, labelsOverride: ["all of these are true", "any of these is true"])) {
                rows.Join = join;
                changed = true;
            }
        }

        var remove = -1;
        for (var i = 0; i < rows.Rows.Count; i++) {
            using var id = ImRaii.PushId(i);
            var row = rows.Rows[i];
            var kind = kinds.FirstOrDefault(k => k.Id == row.KindId) ?? kinds[0];

            var not = row.Not;
            if (ImGui.Checkbox("not##not", ref not)) {
                row.Not = not;
                changed = true;
            }

            ImGui.SameLine();
            ImGui.SetNextItemWidth(150 * ImGuiHelpers.GlobalScale);
            using (var combo = ImRaii.Combo("##kind", kind.Label)) {
                if (combo) {
                    foreach (var option in kinds) {
                        if (ImGui.Selectable(option.Label, option.Id == kind.Id) && option.Id != kind.Id) {
                            row.KindId = option.Id;
                            row.Value = DefaultValue(option);
                            changed = true;
                        }
                    }
                }
            }

            if (kind.ValueMode != BarConditionValueMode.None) {
                ImGui.SameLine();
                ImGui.SetNextItemWidth(MathF.Max(120f, ImGui.GetContentRegionAvail().X - ImGui.GetFrameHeight() - ImGui.GetStyle().ItemSpacing.X));
                changed |= DrawConditionValue(kind, row);
            }

            ImGui.SameLine();
            if (ImUi.IconButton(FontAwesomeIcon.Times, "removeRow", "Remove this condition"))
                remove = i;
        }

        if (remove >= 0) {
            rows.Rows.RemoveAt(remove);
            changed = true;
        }

        if (ImUi.IconButton(FontAwesomeIcon.Plus, "addRow", "Add a condition")) {
            rows.Rows.Add(new BarConditionRow { KindId = kinds[0].Id, Value = DefaultValue(kinds[0]) });
            changed = true;
        }
        ImGui.SameLine();
        if (ImGui.SmallButton("Edit as text"))
            switchToText();

        if (changed)
            write(rows.Format(kinds));
    }

    private static bool DrawConditionValue(BarConditionKind kind, BarConditionRow row) {
        if (kind.ValueMode == BarConditionValueMode.Text) {
            var text = row.Value;
            if (!ImGui.InputText("##value", ref text, 256))
                return false;
            row.Value = text.Replace("\"", string.Empty);
            return true;
        }

        var values = kind.Values?.Invoke() ?? [];
        var labels = values.Select(v => v.Label).ToList();
        var current = values.FirstOrDefault(v => v.Value == row.Value);
        // a value no longer in the list (a removed character) still shows what is stored
        var selected = current?.Label ?? (row.Value.Length > 0 ? $"{row.Value} (unknown)" : string.Empty);
        if (!ImUi.SearchCombo("##value", labels, ref selected, "Pick..."))
            return false;

        var picked = values.FirstOrDefault(v => v.Label == selected);
        if (picked == null)
            return false;
        row.Value = picked.Value;
        return true;
    }

    private static string DefaultValue(BarConditionKind kind) =>
        kind.ValueMode == BarConditionValueMode.List ? kind.Values?.Invoke().FirstOrDefault()?.Value ?? string.Empty : string.Empty;

    private void DrawConditionText(ConditionEditorState state, IReadOnlyList<BarConditionKind> kinds, string condition, Action<string> write) {
        var text = condition;
        if (ImGui.InputTextMultiline("##conditionText", ref text, 2048, new Vector2(-1, ImGui.GetTextLineHeightWithSpacing() * 3)))
            write(text);

        if (string.IsNullOrWhiteSpace(condition))
            ImUi.TextMuted("Empty: always shown.");

        if (kinds.Count == 0)
            return;

        var parsed = BarConditionRows.TryParse(condition, kinds, out var rows);
        using (ImRaii.Disabled(!parsed)) {
            if (ImGui.SmallButton("Edit as list")) {
                state.Rows = rows;
                state.Advanced = false;
            }
        }
        if (!parsed && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip("The list editor reads conditions joined only by and, or only by or, with no parentheses, and of the kinds it lists.");
    }

    private void DrawConditionResult(string condition) {
        if (string.IsNullOrWhiteSpace(condition))
            return;
        if (!_bars.Conditions.HasEvaluator) {
            ImUi.TextMuted("This plugin evaluates no conditions: always shown.");
            return;
        }

        var result = _bars.Conditions.Evaluate(condition);
        ImGui.TextUnformatted("Now on this client:");
        ImGui.SameLine();
        ImGui.TextColored(result ? TrueColor : FalseColor, result ? "shown" : "hidden");
    }
}
