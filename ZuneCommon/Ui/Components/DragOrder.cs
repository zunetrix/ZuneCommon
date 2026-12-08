using System;
using System.Collections.Generic;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

namespace ZuneCommon.Ui;

/// <summary>Texts of <see cref="DragOrder{T}"/>; return translated text.</summary>
public static class DragOrderTexts {
    public static Func<string> Hint { get; set; } = () => "Drag to change the order";
}

/// <summary>
/// Reorder a list by dragging a handle: call <see cref="Handle"/> in every row (keys must be stable and unique),
/// then <see cref="End{TItem}(IList{TItem})"/> after the list. Rows move live as the mouse passes over them; no drag and drop payload.
/// Keep one instance per list.
/// </summary>
public sealed class DragOrder<T> where T : notnull {
    private readonly List<(T Key, float Top, float Bottom)> _rows = [];
    private int _frame = -1;
    private bool _dragging;
    private T? _dragged;

    public bool IsDragging => _dragging;

    /// <summary>Draws the handle of the row with <paramref name="key"/>.</summary>
    public void Handle(T key, bool enabled = true, string? tooltip = null) {
        if (_frame != ImGui.GetFrameCount()) {
            _frame = ImGui.GetFrameCount();
            _rows.Clear();
        }

        var active = _dragging && EqualityComparer<T>.Default.Equals(_dragged, key);
        using (ImRaii.Disabled(!enabled))
            ImUi.IconButton(FontAwesomeIcon.GripVertical, $"dragOrder{key}", color: active ? ImUi.AccentColor : null);
        if (!enabled)
            return;

        if (ImGui.IsItemHovered() || active) {
            ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeNs);
            if (!_dragging) ImUi.ToolTip(tooltip ?? DragOrderTexts.Hint());
        }
        if (!_dragging && ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
            (_dragging, _dragged) = (true, key);

        var pad = ImGui.GetStyle().ItemSpacing.Y / 2;
        _rows.Add((key, ImGui.GetItemRectMin().Y - pad, ImGui.GetItemRectMax().Y + pad));
    }

    /// <summary>Call after the rows. Gives the move to apply this frame, if any.</summary>
    public bool End(out int from, out int to) {
        from = to = -1;
        if (!ImGui.IsMouseDragging(ImGuiMouseButton.Left)) {
            (_dragging, _dragged) = (false, default);
        } else if (_dragging && _frame == ImGui.GetFrameCount()) {
            from = _rows.FindIndex(x => EqualityComparer<T>.Default.Equals(x.Key, _dragged));
            var y = ImGui.GetMousePos().Y;
            to = _rows.FindIndex(x => y >= x.Top && y < x.Bottom);
        }
        return from >= 0 && to >= 0 && from != to;
    }

    /// <summary>Call after the rows: moves the dragged item in <paramref name="list"/> (one row per item, drawn in list order).</summary>
    /// <returns>True when the list changed (save it).</returns>
    public bool End<TItem>(IList<TItem> list) {
        if (!End(out var from, out var to))
            return false;
        var item = list[from];
        list.RemoveAt(from);
        list.Insert(to, item);
        return true;
    }
}
