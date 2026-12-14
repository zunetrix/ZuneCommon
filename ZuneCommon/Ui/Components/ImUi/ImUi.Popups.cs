using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

namespace ZuneCommon.Ui;

public static partial class ImUi {
    /// <summary>
    /// An open (or closed) popup begun by <see cref="Popup"/> or <see cref="ContextMenu"/>. Use with using: it ends
    /// the popup and pops its border when disposed, and converts to true while the popup is open.
    /// </summary>
    public readonly struct PopupScope(bool open, IDisposable border) : IDisposable {
        public bool Success => open;

        public static implicit operator bool(PopupScope scope) => scope.Success;

        public void Dispose() {
            if (open) ImGui.EndPopup();
            border.Dispose();
        }
    }

    /// <summary>
    /// The popup border of <see cref="ToolTip(string, int, bool, bool)"/> (1px, <see cref="ComponentsPalette.TooltipBorderColor"/>), for popups
    /// begun another way (combo, menu, modal). ImGui reads it when the popup begins; while pushed it also reaches the
    /// menus opened inside. <paramref name="border"/> false pushes no border at all.
    /// </summary>
    public static IDisposable PushPopupBorder(bool border = true) {
        var color = ImRaii.PushColor(ImGuiCol.Border, Style.Components.TooltipBorderColor, border);
        var style = ImRaii.PushStyle(ImGuiStyleVar.PopupBorderSize, border ? 1f : 0f);
        return new PopupBorder(color, style);
    }

    /// <summary>
    /// Begins the popup <paramref name="id"/> (opened with ImGui.OpenPopup) with the tooltip border, or none when
    /// <paramref name="border"/> is false. The border stays pushed until the scope is disposed, so the menus opened
    /// inside have it too.
    /// </summary>
    public static PopupScope Popup(string id, ImGuiWindowFlags flags = ImGuiWindowFlags.None, bool border = true) {
        var popupBorder = PushPopupBorder(border);
        return new PopupScope(ImGui.BeginPopup(id, flags), popupBorder);
    }

    /// <summary>
    /// Context menu of the last drawn item: opens on right-click (or the button in <paramref name="flags"/>) and
    /// begins the popup, with the tooltip border, or none when <paramref name="border"/> is false.
    /// </summary>
    public static PopupScope ContextMenu(string id, ImGuiPopupFlags flags = ImGuiPopupFlags.MouseButtonRight, bool border = true) {
        var popupBorder = PushPopupBorder(border);
        return new PopupScope(ImGui.BeginPopupContextItem(id, flags), popupBorder);
    }

    /// <summary>
    /// Menu row with an icon column and a short label: a selectable that closes the popup when clicked. Grayed out
    /// and not clickable when <paramref name="enabled"/> is false (the tooltip still shows).
    /// </summary>
    /// <returns>True when clicked.</returns>
    public static bool IconMenuItem(FontAwesomeIcon icon, string label, bool enabled = true, string? tooltip = null, bool selected = false) {
        var iconColumn = ImGui.GetFontSize() * 1.5f;
        var textSize = ImGui.CalcTextSize(label);
        var pos = ImGui.GetCursorScreenPos();

        var flags = enabled ? ImGuiSelectableFlags.None : ImGuiSelectableFlags.Disabled;
        var clicked = ImGui.Selectable($"##{label}", selected, flags, new Vector2(iconColumn + textSize.X, 0));
        if (tooltip != null) ToolTip(tooltip);

        var color = ImGui.GetColorU32(enabled ? ImGuiCol.Text : ImGuiCol.TextDisabled);
        var drawList = ImGui.GetWindowDrawList();
        var iconSize = CalcIconSize(icon);
        DrawIcon(drawList, icon, pos + new Vector2((iconColumn - IconGap - iconSize.X) * 0.5f, (textSize.Y - iconSize.Y) * 0.5f), color);
        drawList.AddText(pos + new Vector2(iconColumn, 0), color, label);
        return clicked;
    }

    private sealed class PopupBorder(IDisposable color, IDisposable style) : IDisposable {
        public void Dispose() {
            style.Dispose();
            color.Dispose();
        }
    }
}
