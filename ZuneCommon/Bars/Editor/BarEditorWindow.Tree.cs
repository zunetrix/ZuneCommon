using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using ZuneCommon.Ui;

namespace ZuneCommon.Bars;

public sealed partial class BarEditorWindow {
    private const string ItemPayload = "BAR_ITEM";

    // the item being dragged: the payload carries no data, the id is kept here
    private Guid? _draggedItemId;

    private void DrawTreePane(BarConfig bar) {
        using var pane = ImRaii.Child("##barTree", new Vector2(_treeWidth * ImGuiHelpers.GlobalScale, -1), true);
        if (!pane)
            return;

        using var list = ImRaii.Child("##barTreeList", Vector2.Zero, false);
        if (!list)
            return;

        DrawRootNode(bar);
        foreach (var item in bar.Items)
            DrawItemNode(bar, item);

        ImGui.Dummy(new Vector2(0, ImGui.GetFrameHeight()));
        ImUi.TextMuted("Drag to reorder. Drop on the middle of a button or submenu to put it inside. Right-click for cut, copy, paste and move.");
    }

    /// <summary>
    /// Full-width row above the tree and the properties: history, add, edit. Its groups wrap to the next line in a narrow
    /// window instead of being cut, and it ends with what the buttons act on.
    /// </summary>
    private void DrawToolbar(BarConfig bar) {
        var item = SelectedItem(bar);

        using (ImRaii.Disabled(!CanUndo)) {
            if (ImUi.IconButton(FontAwesomeIcon.Undo, "undo", $"Undo (Ctrl+Z), {_undo.Count} step(s)"))
                _pendingHistory = -1;
        }
        ImGui.SameLine();
        using (ImRaii.Disabled(!CanRedo)) {
            if (ImUi.IconButton(FontAwesomeIcon.Redo, "redo", $"Redo (Ctrl+Y), {_redo.Count} step(s)"))
                _pendingHistory = 1;
        }
        ToolbarGroup(3);
        ImGui.TextDisabled("|");
        ImGui.SameLine();

        if (ImUi.IconButton(FontAwesomeIcon.PlusSquare, "addButton", AddTooltip("button", item)))
            _deferred = () => AddItem(bar, BarItemKind.Button);
        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.FolderPlus, "addSubmenu", AddTooltip("submenu", item)))
            _deferred = () => AddItem(bar, BarItemKind.Submenu);
        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.ArrowsAltH, "addSpacer", AddTooltip("spacer", item)))
            _deferred = () => AddItem(bar, BarItemKind.Spacer);

        ToolbarGroup(7);
        ImGui.TextDisabled("|");

        using (ImRaii.Disabled(item == null)) {
            ImGui.SameLine();
            if (ImUi.IconButton(FontAwesomeIcon.Cut, "cut", "Cut (Ctrl+X)") && item != null)
                _deferred = () => Cut(item);
            ImGui.SameLine();
            if (ImUi.IconButton(FontAwesomeIcon.Copy, "copy", "Copy (Ctrl+C)") && item != null)
                BarClipboard.CopyItems([item]);
        }
        ImGui.SameLine();
        using (ImRaii.Disabled(!BarClipboard.HasItems)) {
            if (ImUi.IconButton(FontAwesomeIcon.Paste, "paste", PasteTooltip(item)))
                _deferred = () => Paste(bar);
        }

        using (ImRaii.Disabled(item == null)) {
            ImGui.SameLine();
            if (ImUi.IconButton(FontAwesomeIcon.Clone, "duplicate", "Duplicate (Ctrl+D)") && item != null)
                _deferred = () => Duplicate(item);
            ImGui.SameLine();
            if (ImUi.IconButton(FontAwesomeIcon.ShareSquare, "moveTo", "Move to another bar"))
                ImGui.OpenPopup("##moveTo");
            ImGui.SameLine();
            if (ImUi.GuardIconButton(FontAwesomeIcon.Trash, "delete", "Delete (Delete key)", ImUiTone.Danger) && item != null)
                _deferred = () => Delete(item);
        }

        // what the buttons act on
        var target = item == null ? $"Bar: {BarName(bar)}" : $"Selected: {TreeLabel(item)}";
        var targetWidth = ImGui.CalcTextSize(target).X;
        ImGui.SameLine();
        if (ImGui.GetContentRegionAvail().X < targetWidth + ImGui.GetStyle().ItemSpacing.X * 2)
            ImGui.NewLine();
        else
            ImGui.SameLine(0, ImGui.GetStyle().ItemSpacing.X * 3);
        ImGui.AlignTextToFramePadding();
        ImUi.TextMuted(target);

        using var popup = ImRaii.Popup("##moveTo");
        if (popup.Success && item != null)
            DrawMoveToMenu(bar, item);
    }

    /// <summary>Continues the line, or starts a new one when the next <paramref name="buttons"/> icon buttons would not fit.</summary>
    private static void ToolbarGroup(int buttons) {
        var width = buttons * (ImGui.GetFrameHeight() + ImGui.GetStyle().ItemSpacing.X);
        ImGui.SameLine();
        if (ImGui.GetContentRegionAvail().X < width)
            ImGui.NewLine();
    }

    private static string AddTooltip(string what, BarItem? selected) => selected switch {
        null => $"Add a {what} at the end of the bar",
        { Kind: BarItemKind.Submenu } => $"Add a {what} inside the selected submenu",
        _ => $"Add a {what} after the selected item",
    };

    private static string PasteTooltip(BarItem? selected) => selected switch {
        null => "Paste at the end of the bar (Ctrl+V)",
        { Kind: BarItemKind.Submenu } => "Paste inside the selected submenu (Ctrl+V)",
        _ => "Paste after the selected item (Ctrl+V)",
    };

    private void DrawRootNode(BarConfig bar) {
        var flags = ImGuiTreeNodeFlags.Leaf | ImGuiTreeNodeFlags.NoTreePushOnOpen | ImGuiTreeNodeFlags.SpanAvailWidth;
        if (_selectedItemId == null) flags |= ImGuiTreeNodeFlags.Selected;

        ImGui.TreeNodeEx($"{BarName(bar)} (bar settings)###root", flags);
        if (ImGui.IsItemClicked())
            _selectedItemId = null;

        // dropping an item on the bar moves it to the end of the bar
        if (_draggedItemId is { } draggedId) {
            using var target = ImRaii.DragDropTarget();
            if (target) {
                DrawDropIndicator(BarDropPlace.Into);
                if (Delivered(ItemPayload))
                    _deferred = () => BarTree.MoveItem(AllBars, draggedId, bar.Id, null, BarDropPlace.Into);
            }
        }

        using var context = ImRaii.ContextPopupItem("##rootContext");
        if (!context)
            return;
        using (ImRaii.Disabled(!BarClipboard.HasItems)) {
            if (ImGui.MenuItem("Paste at the end"))
                _deferred = () => Paste(bar, atEnd: true);
        }
        if (ImGui.MenuItem("Copy the whole bar"))
            BarClipboard.CopyBar(bar);
    }

    private void DrawItemNode(BarConfig bar, BarItem item) {
        using var id = ImRaii.PushId(item.Id.ToString());

        var children = item.Kind == BarItemKind.Submenu ? item.Submenu?.Items : null;
        var flags = ImGuiTreeNodeFlags.OpenOnArrow | ImGuiTreeNodeFlags.OpenOnDoubleClick | ImGuiTreeNodeFlags.SpanAvailWidth;
        if (_selectedItemId == item.Id) flags |= ImGuiTreeNodeFlags.Selected;
        if (children is not { Count: > 0 }) flags |= ImGuiTreeNodeFlags.Leaf;
        if (_openRequests.Remove(item.Id)) ImGui.SetNextItemOpen(true);

        var label = TreeLabel(item);
        bool open;
        using (ImRaii.PushColor(ImGuiCol.Text, ImUi.MutedTextColor, !_bars.IsShown(item) || item.Kind == BarItemKind.Spacer))
            open = ImGui.TreeNodeEx($"{label}###item", flags);

        if ((ImGui.IsItemClicked() || ImGui.IsItemClicked(ImGuiMouseButton.Right)) && !ImGui.IsItemToggledOpen())
            _selectedItemId = item.Id;
        if (item.Kind == BarItemKind.Submenu)
            DrawRowIcon(FontAwesomeIcon.LayerGroup);

        ItemDragSource(item, label);
        ItemDropTarget(bar, item);
        DrawItemContextMenu(bar, item);

        if (!open)
            return;
        if (children != null)
            foreach (var child in children)
                DrawItemNode(bar, child);
        ImGui.TreePop();
    }

    private void DrawItemContextMenu(BarConfig bar, BarItem item) {
        using var context = ImRaii.ContextPopupItem("##itemContext");
        if (!context)
            return;

        if (ImGui.MenuItem("Cut", "Ctrl+X"))
            _deferred = () => Cut(item);
        if (ImGui.MenuItem("Copy", "Ctrl+C"))
            BarClipboard.CopyItems([item]);
        using (ImRaii.Disabled(!BarClipboard.HasItems)) {
            if (ImGui.MenuItem(item.Kind == BarItemKind.Submenu ? "Paste inside" : "Paste after", "Ctrl+V"))
                _deferred = () => Paste(bar);
        }
        if (ImGui.MenuItem("Duplicate", "Ctrl+D"))
            _deferred = () => Duplicate(item);

        using (var menu = ImRaii.Menu("Move to bar")) {
            if (menu)
                DrawMoveToMenu(bar, item);
        }

        ImGui.Separator();
        if (ImUi.GuardMenuItem("Delete"))
            _deferred = () => Delete(item);
    }

    private void DrawMoveToMenu(BarConfig bar, BarItem item) {
        var any = false;
        foreach (var other in AllBars) {
            if (other == bar)
                continue;
            any = true;
            using var id = ImRaii.PushId(other.Id.ToString());
            if (ImGui.MenuItem(BarName(other)))
                _deferred = () => {
                    RememberOtherBar(other);
                    BarTree.MoveItem(AllBars, item.Id, other.Id, null, BarDropPlace.Into);
                };
        }
        if (!any)
            ImUi.TextMuted("No other bar.");
    }

    private static string TreeLabel(BarItem item) {
        var name = item.Label.Length > 0 ? item.Label
            : item.Icon is { } icon ? (icon.IsCustom ? icon.File! : $"Icon {icon.IconId}")
            : "(no label)";
        return item.Kind == BarItemKind.Spacer ? "(spacer)" : name;
    }

    /// <summary>Draws an icon at the right end of the last tree row (the game font has no arrow glyphs).</summary>
    private static void DrawRowIcon(FontAwesomeIcon icon) {
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        var text = icon.ToIconString();
        using var font = ImRaii.PushFont(UiBuilder.IconFont);
        var size = ImGui.CalcTextSize(text);
        var position = new Vector2(max.X - size.X - ImGui.GetStyle().FramePadding.X, min.Y + (max.Y - min.Y - size.Y) / 2);
        ImGui.GetWindowDrawList().AddText(position, ImGui.GetColorU32(ImUi.MutedTextColor), text);
    }

    // drag and drop

    private void ItemDragSource(BarItem item, string label) {
        using var source = ImRaii.DragDropSource();
        if (!source)
            return;
        _draggedItemId = item.Id;
        ImGui.SetDragDropPayload(ItemPayload, default, 0);
        ImGui.TextUnformatted(label);
    }

    private void ItemDropTarget(BarConfig bar, BarItem target) {
        if (_draggedItemId is not { } draggedId || draggedId == target.Id)
            return;
        using var dropTarget = ImRaii.DragDropTarget();
        if (!dropTarget)
            return;

        // never into its own submenu
        if (BarTree.Find(AllBars, draggedId) is not { } dragged || BarTree.Contains(dragged.Item, target.Id))
            return;

        var place = DropPlaceAtMouse(allowInto: target.Kind != BarItemKind.Spacer);
        DrawDropIndicator(place);
        if (!Delivered(ItemPayload))
            return;

        _deferred = () => {
            if (BarTree.MoveItem(AllBars, draggedId, bar.Id, target.Id, place) && place == BarDropPlace.Into)
                _openRequests.Add(target.Id);
        };
    }

    private static BarDropPlace DropPlaceAtMouse(bool allowInto) {
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        var t = (ImGui.GetMousePos().Y - min.Y) / MathF.Max(1f, max.Y - min.Y);
        if (!allowInto)
            return t < 0.5f ? BarDropPlace.Before : BarDropPlace.After;
        return t < 0.3f ? BarDropPlace.Before : t > 0.7f ? BarDropPlace.After : BarDropPlace.Into;
    }

    private static void DrawDropIndicator(BarDropPlace place) {
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        var color = ImGui.GetColorU32(ImGuiCol.DragDropTarget);
        var thickness = 2f * ImGuiHelpers.GlobalScale;
        var drawList = ImGui.GetWindowDrawList();
        switch (place) {
            case BarDropPlace.Before:
                drawList.AddLine(min, new Vector2(max.X, min.Y), color, thickness);
                break;
            case BarDropPlace.After:
                drawList.AddLine(new Vector2(min.X, max.Y), max, color, thickness);
                break;
            default:
                drawList.AddRect(min, max, color, 3f * ImGuiHelpers.GlobalScale, ImDrawFlags.None, thickness);
                break;
        }
    }

    private static unsafe bool Delivered(string type) {
        var payload = ImGui.AcceptDragDropPayload(type, ImGuiDragDropFlags.AcceptNoDrawDefaultRect);
        return !payload.IsNull && payload.IsDelivery();
    }

    // structural actions (run deferred)

    /// <summary>
    /// Where new or pasted items go: inside the selected submenu, after the selected item, or at the end of the bar.
    /// </summary>
    private (System.Collections.Generic.List<BarItem> List, int Index) InsertionPoint(BarConfig bar, bool atEnd = false) {
        var selected = atEnd ? null : SelectedItem(bar);
        if (selected?.Kind == BarItemKind.Submenu) {
            var items = (selected.Submenu ??= new BarSubmenu()).Items;
            _openRequests.Add(selected.Id);
            return (items, items.Count);
        }
        if (selected != null && BarTree.Find(AllBars, selected.Id) is { } location)
            return (location.List, location.Index + 1);
        return (bar.Items, bar.Items.Count);
    }

    private void AddItem(BarConfig bar, BarItemKind kind) {
        var item = new BarItem {
            Kind = kind,
            Label = kind switch {
                BarItemKind.Button => "New button",
                BarItemKind.Submenu => "New submenu",
                _ => string.Empty,
            },
            Submenu = kind == BarItemKind.Submenu ? new BarSubmenu() : null,
        };

        var (list, index) = InsertionPoint(bar);
        list.Insert(index, item);
        _selectedItemId = item.Id;
        RevealInTree(item.Id);
    }

    private void Paste(BarConfig bar, bool atEnd = false) {
        if (!BarClipboard.TryGetItems(out var items))
            return;
        var (list, index) = InsertionPoint(bar, atEnd);
        list.InsertRange(index, items);
        _selectedItemId = items[0].Id;
        RevealInTree(items[0].Id);
    }

    private void Cut(BarItem item) {
        BarClipboard.CopyItems([item]);
        Delete(item);
    }

    private void Duplicate(BarItem item) {
        if (BarTree.Find(AllBars, item.Id) is not { } location)
            return;
        var copy = BarTree.Clone(item);
        location.List.Insert(location.Index + 1, copy);
        _selectedItemId = copy.Id;
        RevealInTree(copy.Id);
    }

    private void Delete(BarItem item) {
        if (BarTree.Find(AllBars, item.Id) is not { } location)
            return;
        location.List.RemoveAt(location.Index);
        _selectedItemId = location.Parent?.Id;
    }
}
