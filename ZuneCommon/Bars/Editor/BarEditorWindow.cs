using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;

using ZuneCommon.Ui;

namespace ZuneCommon.Bars;

/// <summary>
/// Editor of one bar at a time (a combo at the top switches bars): the bar's items and submenus as a tree on the left
/// (drag and drop to reorder or nest; cut, copy, paste and move to another bar), a preview and the properties of the
/// selection on the right. Every change is saved through the service's store. The host creates one per service and adds
/// it to its window system; hook <see cref="BarsService.ItemContextRequested"/> to <see cref="Open"/> so a right-click on
/// a bar opens the item here. <see cref="BarListView"/> lists the bars and opens them here.
/// </summary>
public sealed partial class BarEditorWindow : ThemedWindow {
    private readonly BarsService _bars;
    private readonly IBarConditionCatalog? _catalog;
    private readonly Action<IconPick?, Action<IconPick>>? _pickIcon;

    private Guid? _barId;
    // null: the bar itself (root node)
    private Guid? _selectedItemId;
    // tree nodes to open on the next frame (path to a newly selected item)
    private readonly HashSet<Guid> _openRequests = [];
    // structural changes (add, move, delete, paste) run after the tree is drawn, never while its lists are iterated
    private Action? _deferred;
    private float _treeWidth = 280f;

    /// <param name="name">Window title and ImGui id ("Bar Editor###MyPluginBarEditor"); unique per editor.</param>
    /// <param name="catalog">Condition kinds for the builder; null = expression text only.</param>
    /// <param name="pickIcon">Opens an icon picker with the current icon and a callback, usually
    /// <see cref="IconPickerDialogWindow.Open(IconPick?, CustomIconFolder?, Action{IconPick})"/>; null = icon id field only.</param>
    public BarEditorWindow(string name, BarsService bars, IBarConditionCatalog? catalog = null, Action<IconPick?, Action<IconPick>>? pickIcon = null)
        : base(name) {
        _bars = bars;
        _catalog = catalog;
        _pickIcon = pickIcon;

        Size = ImGuiHelpers.ScaledVector2(900, 600);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints {
            MinimumSize = ImGuiHelpers.ScaledVector2(600, 360),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
        };
    }

    public BarsService Bars => _bars;

    /// <summary>
    /// A condition as the builder reads it (character names instead of ids); the expression itself when the builder
    /// cannot read it, or when there is no catalog.
    /// </summary>
    public string DescribeCondition(string condition) {
        var kinds = _catalog?.Kinds ?? [];
        return kinds.Count > 0 && BarConditionRows.TryParse(condition, kinds, out var rows) && rows.Rows.Count > 0
            ? rows.Describe(kinds)
            : condition;
    }

    private IList<BarConfig> AllBars => _bars.Store.Bars;

    /// <summary>Opens the editor on a bar, or on an item of a bar (its tree path is expanded).</summary>
    public void Open(BarConfig? bar = null, BarItem? item = null) {
        if (item != null && BarTree.Find(AllBars, item.Id) is { } location) {
            _barId = location.Bar.Id;
            _selectedItemId = item.Id;
            RevealInTree(item.Id);
        } else if (bar != null) {
            _barId = bar.Id;
            _selectedItemId = null;
        }
        IsOpen = true;
        BringToFront();
    }

    /// <summary>Adds a bar named "Bar N" near the top-left third of the screen.</summary>
    public static BarConfig CreateBar(IList<BarConfig> bars) {
        var viewport = ImGui.GetMainViewport();
        var bar = new BarConfig { Name = $"Bar {bars.Count + 1}" };
        bar.Placement.SetScreenPosition(viewport.Pos + viewport.Size / 3, viewport.Pos, viewport.Size);
        bars.Add(bar);
        return bar;
    }

    private BarConfig? CurrentBar {
        get {
            if (_barId is { } id && BarTree.FindBar(AllBars, id) is { } bar)
                return bar;
            // the bar was deleted (here, in the list, or by a config sync): fall back to the first one
            var first = AllBars.FirstOrDefault();
            _barId = first?.Id;
            _selectedItemId = null;
            return first;
        }
    }

    /// <summary>The selected item, or null when the bar itself is selected (or the item is gone).</summary>
    private BarItem? SelectedItem(BarConfig bar) {
        if (_selectedItemId is not { } id)
            return null;
        if (BarTree.Find(AllBars, id) is { } location && location.Bar == bar)
            return location.Item;
        _selectedItemId = null;
        return null;
    }

    public override void Draw() {
        var bar = CurrentBar;
        DrawHeader(bar);

        if (bar == null) {
            ImUi.TextMuted("No bars yet. Create one with +.");
        } else {
            DrawToolbar(bar);
            ImGui.Separator();
            DrawTreePane(bar);
            ImGui.SameLine();
            DrawSplitter();
            ImGui.SameLine();
            DrawRightPane(bar);
            HandleShortcuts(bar);
        }

        if (_deferred != null) {
            var action = _deferred;
            _deferred = null;
            action();
            Changed();
        }

        ApplyPendingHistory();
        EndFrameHistory();

        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left))
            _draggedItemId = null;
    }

    /// <summary>Every edit ends here: records it for undo, then saves.</summary>
    private void Changed() {
        RecordChange();
        _bars.Store.Save();
    }

    private void DrawHeader(BarConfig? bar) {
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Bar");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(260 * ImGuiHelpers.GlobalScale);
        var labels = BarLabels();
        var selected = bar == null ? string.Empty : labels[AllBars.IndexOf(bar)];
        if (ImUi.SearchCombo("##bar", labels, ref selected, "Pick a bar...", searchHint: "Search bars...")) {
            var index = labels.IndexOf(selected);
            if (index >= 0) {
                _barId = AllBars[index].Id;
                _selectedItemId = null;
            }
        }

        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.Plus, "newBar", "New bar"))
            _deferred = () => {
                var created = CreateBar(AllBars);
                _barId = created.Id;
                _selectedItemId = null;
            };

        if (bar != null) {
            ImGui.SameLine();
            var shown = _bars.IsShown(bar);
            ImGui.TextColored(shown ? TrueColor : FalseColor, shown ? "shown on this client" : bar.Enabled ? "hidden on this client" : "disabled");
        }

        ImGui.Separator();
    }

    private static string BarName(BarConfig bar) => bar.Name.Length > 0 ? bar.Name : "(unnamed bar)";

    /// <summary>One label per bar, in order; repeated names get " (2)", " (3)"... so each label picks one bar.</summary>
    private List<string> BarLabels() {
        var labels = new List<string>(AllBars.Count);
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var bar in AllBars) {
            var name = BarName(bar);
            var count = seen[name] = seen.GetValueOrDefault(name) + 1;
            labels.Add(count > 1 ? $"{name} ({count})" : name);
        }
        return labels;
    }

    /// <summary>Opens every submenu above the item.</summary>
    private void RevealInTree(Guid itemId) {
        var parent = BarTree.Find(AllBars, itemId)?.Parent;
        while (parent != null) {
            _openRequests.Add(parent.Id);
            parent = BarTree.Find(AllBars, parent.Id)?.Parent;
        }
    }

    private void DrawSplitter() {
        var width = 6f * ImGuiHelpers.GlobalScale;
        using (ImRaii.PushStyle(ImGuiStyleVar.FramePadding, Vector2.Zero)) {
            ImGui.InvisibleButton("##treeSplitter", new Vector2(width, -1));
            if (ImGui.IsItemHovered() || ImGui.IsItemActive())
                ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeEw);
            if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
                _treeWidth = Math.Clamp(_treeWidth + ImGui.GetIO().MouseDelta.X / ImGuiHelpers.GlobalScale, 180f, 600f);
        }
    }

    /// <summary>Ctrl+Z/Y, Ctrl+X/C/V/D and Delete, while this window has focus and no text field is being edited.</summary>
    private void HandleShortcuts(BarConfig bar) {
        if (!ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows) || ImGui.GetIO().WantTextInput)
            return;

        var item = SelectedItem(bar);
        var io = ImGui.GetIO();
        var ctrl = io.KeyCtrl;
        if (ctrl && ImGui.IsKeyPressed(ImGuiKey.Z, false))
            _pendingHistory = io.KeyShift ? 1 : -1;
        else if (ctrl && ImGui.IsKeyPressed(ImGuiKey.Y, false))
            _pendingHistory = 1;
        if (ctrl && ImGui.IsKeyPressed(ImGuiKey.V, false))
            _deferred = () => Paste(bar);
        if (item == null)
            return;
        if (ctrl && ImGui.IsKeyPressed(ImGuiKey.C, false))
            BarClipboard.CopyItems([item]);
        else if (ctrl && ImGui.IsKeyPressed(ImGuiKey.X, false))
            _deferred = () => Cut(item);
        else if (ctrl && ImGui.IsKeyPressed(ImGuiKey.D, false))
            _deferred = () => Duplicate(item);
        else if (ImGui.IsKeyPressed(ImGuiKey.Delete, false))
            _deferred = () => Delete(item);
    }
}
