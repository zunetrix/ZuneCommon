using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiNotification;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace ZuneCommon.Ui;

/// <summary>User-facing texts of <see cref="ThemeEditor"/>. Defaults are English; set them to translated text.</summary>
public sealed class ThemeEditorTexts {
    public string BuiltInHeader { get; set; } = "Built-in";
    public string CustomHeader { get; set; } = "Custom";
    public string CopyToEdit { get; set; } = "Copy to edit";
    public string Export { get; set; } = "Export";
    public string Import { get; set; } = "Import";
    public string Duplicate { get; set; } = "Duplicate";
    public string ExportToClipboard { get; set; } = "Export to clipboard";
    public string ImportFromClipboard { get; set; } = "Import from clipboard";
    public string DeleteCtrlClick { get; set; } = "Delete (Ctrl+Click)";
    public string CopySuffix { get; set; } = "(Copy)";
    public string BuiltInReadOnly { get; set; } = "Built-in themes are read-only. Use \"Copy to edit\" to customise one.";
    public string EditorHint { get; set; } = "Colors without an override follow the Dalamud style. Changes preview live.";
    public string ResetToBase { get; set; } = "Reset to Dalamud style";
    public string RoundingAndBorders { get; set; } = "Rounding & Borders";
    public string OtherColors { get; set; } = "Other";
    public string Exported { get; set; } = "Theme '{0}' exported to clipboard";
    public string ExportFailed { get; set; } = "Failed to export theme";
    public string Imported { get; set; } = "Theme '{0}' imported";
    public string ImportFailed { get; set; } = "Clipboard does not contain a valid theme";
}

/// <summary>
/// Theme selector + editor for a settings page. Built-in themes are read-only ("Copy to edit").
/// Custom themes store only overridden values: colors without an override show the Dalamud style
/// and the reset button removes the override. Keep one instance per settings page (it holds edit state).
/// </summary>
public sealed class ThemeEditor {
    private static readonly (string Title, ImGuiCol[] Colors)[] ColorGroups = [
        ("Texts & Highlights", [ImGuiCol.Text, ImGuiCol.TextDisabled, ImGuiCol.TextSelectedBg]),
        ("Windows & Panels", [
            ImGuiCol.WindowBg, ImGuiCol.ChildBg, ImGuiCol.PopupBg, ImGuiCol.MenuBarBg, ImGuiCol.ModalWindowDimBg,
            ImGuiCol.TitleBg, ImGuiCol.TitleBgActive, ImGuiCol.TitleBgCollapsed]),
        ("Borders & Separators", [
            ImGuiCol.Border, ImGuiCol.BorderShadow, ImGuiCol.Separator, ImGuiCol.SeparatorHovered, ImGuiCol.SeparatorActive,
            ImGuiCol.ResizeGrip, ImGuiCol.ResizeGripHovered, ImGuiCol.ResizeGripActive]),
        ("Inputs & Controls", [
            ImGuiCol.FrameBg, ImGuiCol.FrameBgHovered, ImGuiCol.FrameBgActive, ImGuiCol.CheckMark, ImGuiCol.SliderGrab,
            ImGuiCol.SliderGrabActive, ImGuiCol.ScrollbarBg, ImGuiCol.ScrollbarGrab, ImGuiCol.ScrollbarGrabHovered,
            ImGuiCol.ScrollbarGrabActive, ImGuiCol.DragDropTarget]),
        ("Buttons & Headers", [
            ImGuiCol.Button, ImGuiCol.ButtonHovered, ImGuiCol.ButtonActive,
            ImGuiCol.Header, ImGuiCol.HeaderHovered, ImGuiCol.HeaderActive]),
        ("Tabs & Tables", [
            ImGuiCol.Tab, ImGuiCol.TabHovered, ImGuiCol.TabActive, ImGuiCol.TabUnfocused, ImGuiCol.TabUnfocusedActive,
            ImGuiCol.TableHeaderBg, ImGuiCol.TableBorderStrong, ImGuiCol.TableBorderLight, ImGuiCol.TableRowBg,
            ImGuiCol.TableRowBgAlt, ImGuiCol.DockingPreview, ImGuiCol.DockingEmptyBg]),
        ("Navigation & Misc", [
            ImGuiCol.NavHighlight, ImGuiCol.NavWindowingHighlight, ImGuiCol.NavWindowingDimBg, ImGuiCol.PlotLines,
            ImGuiCol.PlotLinesHovered, ImGuiCol.PlotHistogram, ImGuiCol.PlotHistogramHovered]),
    ];

    // colors not listed above (e.g. added by newer ImGui versions)
    private static readonly ImGuiCol[] OtherColors = Enum.GetValues<ImGuiCol>()
        .Where(c => c is >= 0 and < ImGuiCol.Count && !ColorGroups.Any(g => g.Colors.Contains(c)))
        .Distinct()
        .ToArray();

    private static readonly Dictionary<ImGuiCol, string> ColorLabels = new();

    private static readonly FontAwesomeIcon[] CustomToolbarIcons = [
        FontAwesomeIcon.Clone, FontAwesomeIcon.FileExport, FontAwesomeIcon.FileImport, FontAwesomeIcon.Trash,
    ];

    private readonly IEditableThemeStore _store;
    private readonly Action _changed;
    private string _editingName = string.Empty;
    private string? _editingId;
    private readonly List<UiTheme> _comboThemes = new();
    private readonly List<string> _comboLabels = new();

    /// <summary>Texts shown by the editor; replace them with translated text.</summary>
    public ThemeEditorTexts Texts { get; set; } = new();

    /// <summary>Name shown for a theme (e.g. translated names of built-in themes). Default: <see cref="UiTheme.Name"/>.</summary>
    public Func<UiTheme, string> DisplayName { get; set; } = theme => theme.Name;

    /// <param name="store">Where the selection and custom themes live.</param>
    /// <param name="changed">Called after a committed change (select, add, delete, edit): save and sync the configuration.</param>
    public ThemeEditor(IEditableThemeStore store, Action changed) {
        _store = store;
        _changed = changed;
    }

    /// <summary>Draws the selector, the toolbar and, for custom themes, the color/style editor.</summary>
    public void Draw() {
        DrawSelector();
        DrawEditor();
    }

    /// <summary>Draws the color/style editor of the selected theme (read-only for built-in themes).</summary>
    public void DrawEditor() {
        ImGui.Spacing();
        DrawThemeEditor(ThemeManager.Current);
    }

    /// <summary>Draws only the selector and its toolbar (copy/export/import, rename/duplicate/delete).</summary>
    public void DrawSelector() {
        DrawThemeCombo();
        ImGui.Spacing();

        var current = ThemeManager.Current;
        if (current.IsBuiltIn)
            DrawBuiltInToolbar(current);
        else
            DrawCustomToolbar(current);
    }

    // selector
    private void DrawThemeCombo() {
        var current = ThemeManager.Current;

        // SearchCombo works on labels: custom themes get the custom header as suffix, repeated names a counter
        _comboThemes.Clear();
        _comboLabels.Clear();
        foreach (var theme in ThemeManager.BuiltIn)
            AddComboOption(theme, DisplayName(theme));
        foreach (var theme in _store.CustomThemes)
            AddComboOption(theme, $"{DisplayName(theme)} ({Texts.CustomHeader})");

        var index = _comboThemes.FindIndex(t => t.Id == current.Id);
        var selected = index >= 0 ? _comboLabels[index] : DisplayName(current);

        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
        if (!ImUi.SearchCombo("##ThemeCombo", _comboLabels, ref selected, maxVisible: 12)) return;

        var picked = _comboLabels.IndexOf(selected);
        if (picked >= 0 && _comboThemes[picked].Id != current.Id)
            Select(_comboThemes[picked]);
    }

    private void AddComboOption(UiTheme theme, string label) {
        var unique = label;
        for (var n = 2; _comboLabels.Contains(unique); n++)
            unique = $"{label} {n}";
        _comboThemes.Add(theme);
        _comboLabels.Add(unique);
    }

    private void Select(UiTheme theme) {
        _store.SelectedThemeId = theme.Id;
        _changed();
    }

    // toolbars
    private void DrawBuiltInToolbar(UiTheme theme) {
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var width = (ImGui.GetContentRegionAvail().X - spacing * 2) / 3f;

        if (ImGui.Button($"{Texts.CopyToEdit}##CopyBuiltInTheme", new Vector2(width, 0)))
            AddCustom(theme.Clone($"{DisplayName(theme)} {Texts.CopySuffix}"));

        ImGui.SameLine();
        using (ImRaii.Disabled(theme.Id == ThemeManager.DefaultThemeId)) {
            if (ImGui.Button($"{Texts.Export}##ExportBuiltInTheme", new Vector2(width, 0)))
                ExportToClipboard(theme);
        }

        ImGui.SameLine();
        if (ImGui.Button($"{Texts.Import}##ImportBuiltInTheme", new Vector2(width, 0)))
            ImportFromClipboard();
    }

    private void DrawCustomToolbar(UiTheme theme) {
        if (_editingId != theme.Id) {
            _editingId = theme.Id;
            _editingName = theme.Name;
        }

        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var buttonsWidth = CustomToolbarIcons.Sum(icon => ImUi.GetIconButtonWidth(icon) + spacing);
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - buttonsWidth);
        if (ImGui.InputText("##ThemeName", ref _editingName, 64) && !string.IsNullOrWhiteSpace(_editingName))
            theme.Name = _editingName.Trim();
        if (ImGui.IsItemDeactivatedAfterEdit())
            _changed();

        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.Clone, "##DuplicateTheme", Texts.Duplicate)) {
            AddCustom(theme.Clone($"{theme.Name} {Texts.CopySuffix}"));
            return;
        }

        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.FileExport, "##ExportTheme", Texts.ExportToClipboard))
            ExportToClipboard(theme);

        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.FileImport, "##ImportTheme", Texts.ImportFromClipboard)) {
            ImportFromClipboard();
            return;
        }

        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.Trash, "##DeleteTheme", Texts.DeleteCtrlClick) && ImGui.GetIO().KeyCtrl) {
            _store.CustomThemes.Remove(theme);
            _store.SelectedThemeId = ThemeManager.FallbackThemeId;
            _changed();
        }
    }

    private void AddCustom(UiTheme theme) {
        _store.CustomThemes.Add(theme);
        Select(theme);
    }

    // editor
    private void DrawThemeEditor(UiTheme theme) {
        var readOnly = theme.IsBuiltIn;
        ImGui.TextDisabled(readOnly ? Texts.BuiltInReadOnly : Texts.EditorHint);
        ImGui.Spacing();

        var changed = false;
        foreach (var (title, colors) in ColorGroups)
            changed |= DrawColorGroup(theme, title, colors, readOnly);
        if (OtherColors.Length > 0)
            changed |= DrawColorGroup(theme, Texts.OtherColors, OtherColors, readOnly);
        changed |= DrawStyleGroup(theme, readOnly);

        // values preview live every frame; persist/sync only once an edit is committed
        if (changed)
            _changed();
    }

    private bool DrawColorGroup(UiTheme theme, string title, ImGuiCol[] colors, bool readOnly) {
        var overrides = colors.Count(theme.Colors.ContainsKey);
        if (!ImUi.Section($"{title} ({overrides}/{colors.Length})###grp_{title}", defaultOpen: false)) return false;

        using var table = ImRaii.Table($"##tbl_{title}", readOnly ? 2 : 3, ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.PadOuterX);
        if (!table) return false;

        ImGui.TableSetupColumn("Property", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("Color", ImGuiTableColumnFlags.WidthFixed, 220f * ImGuiHelpers.GlobalScale);
        if (!readOnly)
            ImGui.TableSetupColumn("##reset", ImGuiTableColumnFlags.WidthFixed, ImUi.GetIconButtonWidth(FontAwesomeIcon.Undo));

        var committed = false;
        foreach (var col in colors) {
            if (readOnly) DrawColorRowReadOnly(theme, col);
            else committed |= DrawColorRow(theme, col);
        }
        return committed;
    }

    // built-in themes: swatch + hex, nothing editable (their Colors must not be mutated)
    private static void DrawColorRowReadOnly(UiTheme theme, ImGuiCol col) {
        var isOverridden = theme.Colors.TryGetValue(col, out var value);
        if (!isOverridden) value = ThemeManager.GetBaseColor(col);

        DrawColorLabel(col, isOverridden);

        ImGui.TableNextColumn();
        ImGui.ColorButton($"##col_{col}", value, ImGuiColorEditFlags.AlphaPreviewHalf, new Vector2(ImGui.GetFrameHeight() * 2f, ImGui.GetFrameHeight()));
        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        var hex = $"#{(int)(value.X * 255f + 0.5f):X2}{(int)(value.Y * 255f + 0.5f):X2}{(int)(value.Z * 255f + 0.5f):X2}{(int)(value.W * 255f + 0.5f):X2}";
        if (isOverridden) ImGui.TextUnformatted(hex);
        else ImGui.TextDisabled(hex);
    }

    private static void DrawColorLabel(ImGuiCol col, bool isOverridden) {
        var label = GetLabel(col);
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        if (isOverridden) ImGui.TextUnformatted(label);
        else ImGui.TextDisabled(label);
    }

    private bool DrawColorRow(UiTheme theme, ImGuiCol col) {
        var isOverridden = theme.Colors.TryGetValue(col, out var value);
        if (!isOverridden) value = ThemeManager.GetBaseColor(col);

        DrawColorLabel(col, isOverridden);

        ImGui.TableNextColumn();
        ImGui.SetNextItemWidth(-1);
        if (ImGui.ColorEdit4($"##col_{col}", ref value, ImGuiColorEditFlags.AlphaPreviewHalf | ImGuiColorEditFlags.AlphaBar))
            theme.Colors[col] = value;
        var committed = ImGui.IsItemDeactivatedAfterEdit();

        ImGui.TableNextColumn();
        using (ImRaii.Disabled(!isOverridden)) {
            if (ImUi.IconButton(FontAwesomeIcon.Undo, $"##rst_{col}", Texts.ResetToBase)) {
                theme.Colors.Remove(col);
                committed = true;
            }
        }
        return committed;
    }

    private bool DrawStyleGroup(UiTheme theme, bool readOnly) {
        var vars = ThemeManager.EditableStyleVars;
        var overrides = vars.Count(v => theme.StyleVars.ContainsKey(v.Var));
        if (!ImUi.Section($"{Texts.RoundingAndBorders} ({overrides}/{vars.Count})###grp_style", defaultOpen: false)) return false;

        using var disabled = ImRaii.Disabled(readOnly);
        var committed = false;
        foreach (var (var, label, min, max) in vars) {
            var enabled = theme.StyleVars.TryGetValue(var, out var value);
            if (!enabled) value = ThemeManager.GetBaseStyleVar(var);

            if (ImGui.Checkbox($"##en_{var}", ref enabled)) {
                if (enabled) theme.StyleVars[var] = value;
                else theme.StyleVars.Remove(var);
                committed = true;
            }
            ImUi.ToolTip(label);

            ImGui.SameLine();
            using (ImRaii.Disabled(!enabled)) {
                ImGui.SetNextItemWidth(220f * ImGuiHelpers.GlobalScale);
                if (ImGui.SliderFloat($"{label}##sty_{var}", ref value, min, max, "%.1f"))
                    theme.StyleVars[var] = value;
                committed |= ImGui.IsItemDeactivatedAfterEdit();
            }
        }
        return committed;
    }

    private static string GetLabel(ImGuiCol col) {
        if (ColorLabels.TryGetValue(col, out var label)) return label;
        return ColorLabels[col] = Regex.Replace(col.ToString(), "(?<=[a-z])(?=[A-Z])", " ");
    }

    // import / export
    private void ExportToClipboard(UiTheme theme) {
        try {
            ImGui.SetClipboardText(theme.ExportToString());
            Notify(string.Format(Texts.Exported, DisplayName(theme)), NotificationType.Success);
        } catch (Exception ex) {
            ZuneCommonServices.Log.Error(ex, "Failed to export theme");
            Notify(Texts.ExportFailed, NotificationType.Error);
        }
    }

    private void ImportFromClipboard() {
        try {
            var imported = UiTheme.ImportFromString(ImGui.GetClipboardText());
            AddCustom(imported);
            Notify(string.Format(Texts.Imported, imported.Name), NotificationType.Success);
        } catch (Exception ex) {
            ZuneCommonServices.Log.Error(ex, "Failed to import theme");
            Notify(Texts.ImportFailed, NotificationType.Error);
        }
    }

    private static void Notify(string content, NotificationType type) =>
        ZuneCommonServices.Notifications.AddNotification(new Notification { Content = content, Type = type });
}
