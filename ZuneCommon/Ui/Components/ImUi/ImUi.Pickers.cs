using System.Collections.Generic;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using ZuneCommon.Extensions;

namespace ZuneCommon.Ui;

/// <summary>One choice of <see cref="ImUi.IconGridPicker"/>.</summary>
/// <param name="BreakAfter">Starts a new row after this item.</param>
public readonly record struct IconPickerItem(uint Value, uint IconId, string Tooltip, bool BreakAfter = false);

public static partial class ImUi {
    /// <summary>
    /// A game icon that opens a popup grid of icons when clicked.
    /// Returns true when an item was picked (or reset with a right click, if allowed).
    /// </summary>
    public static bool IconGridPicker(
        string popupId,
        uint currentIconId,
        string? currentTooltip,
        IReadOnlyList<IconPickerItem> items,
        out uint selectedValue,
        Vector2? size = null,
        bool allowRightClickReset = false,
        uint resetValue = 0) {
        selectedValue = resetValue;
        var changed = false;
        var iconSize = size ?? ImGuiHelpers.ScaledVector2(ImGui.GetFrameHeight(), ImGui.GetFrameHeight());
        ZuneCommonServices.TextureProvider.DrawIcon(currentIconId, iconSize);

        var iconHovered = ImGui.IsItemHovered();
        if (iconHovered && !string.IsNullOrWhiteSpace(currentTooltip))
            ToolTip(currentTooltip);

        var resetRequested = allowRightClickReset && iconHovered && ImGui.IsItemClicked(ImGuiMouseButton.Right);

        ImGui.OpenPopupOnItemClick(popupId, ImGuiPopupFlags.MouseButtonLeft);

        using var borderColor = ImRaii.PushColor(ImGuiCol.Border, Style.Components.TooltipBorderColor);
        using var popupStyle = ImRaii.PushStyle(ImGuiStyleVar.PopupBorderSize, 1)
            .Push(ImGuiStyleVar.ItemSpacing, ImGuiHelpers.ScaledVector2(ImGui.GetStyle().FramePadding.Y));
        using var popup = ImRaii.Popup(popupId);
        if (popup) {
            foreach (var item in items) {
                ZuneCommonServices.TextureProvider.DrawIcon(item.IconId, ImGuiHelpers.ScaledVector2(40, 40));
                if (ImGui.IsItemClicked()) {
                    selectedValue = item.Value;
                    changed = true;
                    ImGui.CloseCurrentPopup();
                }

                if (ImGui.IsItemHovered() && !string.IsNullOrWhiteSpace(item.Tooltip))
                    ToolTip(item.Tooltip);

                if (!item.BreakAfter)
                    ImGui.SameLine();
            }
        }

        if (resetRequested) {
            selectedValue = resetValue;
            changed = true;
        }

        return changed;
    }
}
