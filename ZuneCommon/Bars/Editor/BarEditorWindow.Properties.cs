using System;
using System.Globalization;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using ZuneCommon.Ui;

namespace ZuneCommon.Bars;

public sealed partial class BarEditorWindow {
    private const float LabelWidth = 120f;

    // index 0 = inherit, then BarSubmenuDirection in order
    private static readonly string[] SubmenuDirectionLabels =
        ["Inherit (parent submenu / bar)", "Auto (away from the screen edge)", "Above", "Below", "Left", "Right", "At the mouse"];

    private void DrawRightPane(BarConfig bar) {
        using var pane = ImRaii.Child("##barProperties", Vector2.Zero, false);
        if (!pane)
            return;

        var item = SelectedItem(bar);
        DrawPreview(bar, item);

        if (item != null)
            DrawItemProperties(bar, item);
        else
            DrawBarProperties(bar);
    }

    /// <summary>
    /// The bar as it looks, or the submenu holding the selected item (a submenu shows its own items). Click to select.
    /// </summary>
    private void DrawPreview(BarConfig bar, BarItem? item) {
        if (!ImUi.Section("Preview##barPreview"))
            return;

        // the level being edited: inside a selected submenu, or where the selected item is
        var level = item?.Kind == BarItemKind.Submenu ? item : item != null ? BarTree.Find(AllBars, item.Id)?.Parent : null;
        var layout = level?.Submenu?.Layout ?? bar.Layout;
        var items = level?.Submenu?.Items ?? bar.Items;

        if (level != null) {
            if (ImGui.SmallButton("Up"))
                _selectedItemId = BarTree.Find(AllBars, level.Id)?.Parent?.Id;
            ImGui.SameLine();
            ImUi.TextMuted($"Submenu: {TreeLabel(level)}");
        }

        // the background as the bar draws it: its color, faded by its opacity, or none
        var background = layout.BackgroundColor is { } own ? ImGui.ColorConvertU32ToFloat4(own) : ImGui.GetStyle().Colors[(int)ImGuiCol.WindowBg];
        background.W *= BarsService.Opacity(layout);
        using (ImRaii.PushColor(ImGuiCol.ChildBg, background, !layout.NoBackground))
        using (var frame = ImRaii.Child("##previewFrame", new Vector2(-1, PreviewHeight(layout, items.Count)), true, ImGuiWindowFlags.HorizontalScrollbar)) {
            if (frame) {
                if (items.Count == 0)
                    ImUi.TextMuted("Empty. Add items with the tree toolbar.");
                else
                    _bars.DrawPreview(layout, items, _selectedItemId,
                        clicked => {
                            _selectedItemId = clicked.Id;
                            RevealInTree(clicked.Id);
                        },
                        (draggedId, target, place) => _deferred = () => {
                            if (BarTree.MoveItem(AllBars, draggedId, bar.Id, target.Id, place) && place == BarDropPlace.Into)
                                _openRequests.Add(target.Id);
                        });
            }
        }
        ImUi.TextMuted("Click to select, drag to reorder (onto the middle of a submenu to put it inside). Faded items are hidden on this client.");
    }

    private static float PreviewHeight(BarLayout layout, int count) {
        var scale = ImGuiHelpers.GlobalScale * layout.Scale;
        var rows = layout.Columns > 0 ? Math.Max(1, (count + layout.Columns - 1) / layout.Columns) : 1;
        var rowHeight = MathF.Max(layout.IconSize * scale, ImGui.GetFrameHeight() * layout.FontScale * layout.Scale) + layout.Spacing.Y * scale;
        var height = rows * rowHeight + ImGui.GetStyle().WindowPadding.Y * 2 + ImGui.GetStyle().ScrollbarSize;
        return Math.Clamp(height, 60f * ImGuiHelpers.GlobalScale, 260f * ImGuiHelpers.GlobalScale);
    }

    private void DrawBarProperties(BarConfig bar) {
        if (ImUi.Section("Bar##barSection")) {
            var name = bar.Name;
            if (Field("Name") && ImGui.InputText("##name", ref name, 128)) { bar.Name = name; Changed(); }

            Row("Options");
            var enabled = bar.Enabled;
            if (ImGui.Checkbox("Enabled##enabled", ref enabled)) { bar.Enabled = enabled; Changed(); }
            ImUi.ToolTip("Off: the bar is not shown on any client.");
            ImGui.SameLine();
            var locked = bar.Locked;
            if (ImGui.Checkbox("Locked##locked", ref locked)) { bar.Locked = locked; Changed(); }
            ImUi.ToolTip("A locked bar cannot be dragged.");
            ImGui.SameLine();
            var clickThrough = bar.ClickThrough;
            if (ImGui.Checkbox("Click-through##clickThrough", ref clickThrough)) { bar.ClickThrough = clickThrough; Changed(); }
            ImUi.ToolTip("Mouse input goes through the bar to the game: its buttons cannot be clicked.");

            var submenuDirection = bar.SubmenuDirection;
            if (Field("Submenus open") && ImUi.EnumCombo("##submenuDirection", ref submenuDirection,
                    labelsOverride: ["Auto (away from the screen edge)", "Above", "Below", "Left", "Right", "At the mouse"])) {
                bar.SubmenuDirection = submenuDirection;
                Changed();
            }
            ImUi.HelpMarker("Side of the bar where its submenus open, centered on their button. Auto: above when the bar is in the "
                + "lower half of the screen, below otherwise. A submenu inside a submenu opens on the same side, past its parent.\n"
                + "Each submenu can choose its own side (select it, Submenu section).");
        }

        if (ImUi.Section("Position##barPosition")) {
            // pixels of this game window; stored as a fraction of it too, so the bar follows a resize and other window sizes
            var viewport = ImGui.GetMainViewport();
            var position = BarsService.ScreenPosition(bar.Placement) - viewport.Pos;
            var defaultPosition = new BarPlacement().Position.ToVector2();
            if (ImUi.StepSlider2("position", ref position, Vector2.Zero, Vector2.Max(viewport.Size, Vector2.One), 1f, defaultPosition,
                    "%.0f", Row("Top-left"), "Top-left corner of the bar, in pixels of the game window. The bar keeps the same place "
                    + "of the window when it is resized, and on clients with another window size. Dragging the bar also moves it.")) {
                BarsService.SetScreenPosition(bar.Placement, viewport.Pos + position);
                Changed();
            }
        }

        if (ImUi.Section("Layout##barLayout"))
            DrawLayout(bar.Layout, new BarLayout());

        if (ImUi.Section("Visibility##barVisibility"))
            DrawConditionEditor(bar, bar.Condition, value => bar.Condition = value);
    }

    private void DrawItemProperties(BarConfig bar, BarItem item) {
        if (ImUi.Section("Item##itemSection")) {
            var kind = item.Kind;
            if (Field("Type") && ImUi.EnumCombo("##kind", ref kind)) {
                item.Kind = kind;
                if (kind == BarItemKind.Submenu)
                    item.Submenu ??= new BarSubmenu();
                Changed();
            }
            if (item.Kind == BarItemKind.Submenu)
                ImUi.HelpMarker("A submenu opens its own bar when clicked. Its command is kept, but not run.");

            if (item.Kind == BarItemKind.Spacer) {
                var spacerSize = item.SpacerSize.ToVector2();
                if (ImUi.StepSlider2("spacerSize", ref spacerSize, Vector2.Zero, new Vector2(512), 1f, Vector2.Zero, "%.0f", Row("Size"),
                        "Width and height of the spacer, before scaling. 0 = automatic (half an icon across, one line high).")) {
                    item.SpacerSize = BarPoint.From(spacerSize);
                    Changed();
                }
            }

            if (item.Kind != BarItemKind.Spacer) {
                var label = item.Label;
                if (Field("Label") && ImGui.InputText("##label", ref label, 128)) { item.Label = label; Changed(); }
                ImUi.HelpMarker("Text of a button without icon; tooltip title of a button with an icon.");

                var tooltip = item.Tooltip;
                if (Field("Tooltip") && ImGui.InputTextMultiline("##tooltip", ref tooltip, 1024, new Vector2(-1, ImGui.GetTextLineHeight() * 2.5f))) {
                    item.Tooltip = tooltip;
                    Changed();
                }

                var color = ImGui.ColorConvertU32ToFloat4(item.Color);
                if (Field("Color") && ImGui.ColorEdit4("##color", ref color, ImGuiColorEditFlags.AlphaBar)) {
                    item.Color = ImGui.ColorConvertFloat4ToU32(color);
                    Changed();
                }
                if (ImGui.IsItemClicked(ImGuiMouseButton.Right) && item.Color != 0xFFFFFFFF) {
                    item.Color = 0xFFFFFFFF;
                    Changed();
                }
                ImUi.HelpMarker("Text color of a text button, tint of an icon. Right-click the color to reset it to white.");

                if (item.Kind == BarItemKind.Button || item.Kind == BarItemKind.Submenu) {
                    var buttonColor = item.ButtonColor;
                    var inherited = BarTree.Find(AllBars, item.Id)?.Parent?.Submenu?.Layout.ButtonColor ?? bar.Layout.ButtonColor;
                    if (OptionalColor("Background", "itemButtonColor", ref buttonColor, ThemeButtonColor(inherited),
                            "Background of this button. Reset: the button color of its bar or submenu (Layout, Look).")) {
                        item.ButtonColor = buttonColor;
                        Changed();
                    }
                }
            }
        }

        if (item.Kind != BarItemKind.Spacer && ImUi.Section("Icon##itemIcon"))
            DrawIcon(item);

        if (item.Kind == BarItemKind.Button && ImUi.Section("Command##itemCommand"))
            DrawCommand(bar, item);

        if (item.Kind == BarItemKind.Submenu && ImUi.Section("Submenu##itemSubmenu")) {
            var submenu = item.Submenu ??= new BarSubmenu();
            var stayOpen = submenu.StayOpen;
            if (Field("Stay open") && ImGui.Checkbox("##stayOpen", ref stayOpen)) { submenu.StayOpen = stayOpen; Changed(); }
            ImUi.HelpMarker("Clicking a button inside does not close the submenu.");

            Row("Hover");
            var openOnHover = submenu.OpenOnHover;
            if (ImGui.Checkbox("Open on hover##openOnHover", ref openOnHover)) { submenu.OpenOnHover = openOnHover; Changed(); }
            ImUi.ToolTip("Opens when the mouse is over its button, without a click.");
            ImGui.SameLine();
            var closeOnLeave = submenu.CloseOnLeave;
            if (ImGui.Checkbox("Close when the mouse leaves##closeOnLeave", ref closeOnLeave)) { submenu.CloseOnLeave = closeOnLeave; Changed(); }
            ImUi.ToolTip("Closes shortly after the mouse leaves its button and the submenu (a submenu open inside it counts as inside).");

            var directionIndex = submenu.Direction is { } own ? (int)own + 1 : 0;
            if (Field("Opens") && ImGui.Combo("##submenuOwnDirection", ref directionIndex, SubmenuDirectionLabels, SubmenuDirectionLabels.Length)) {
                submenu.Direction = directionIndex == 0 ? null : (BarSubmenuDirection)(directionIndex - 1);
                Changed();
            }
            ImUi.HelpMarker("Side where this submenu opens. Inherit: the side of the submenu it is in, or the bar's \"Submenus open\" "
                + "(select the bar to change that). The submenus inside this one follow its side unless they set their own.");
            ImUi.TextMuted($"{submenu.Items.Count} item(s). Add with the tree toolbar while the submenu is selected, or drop items on it.");
            DrawLayout(submenu.Layout, new BarSubmenu().Layout);
        }

        if (ImUi.Section("Visibility##itemVisibility"))
            DrawConditionEditor(item, item.Condition, value => item.Condition = value);
    }

    private void DrawIcon(BarItem item) {
        var icon = item.Icon;
        var size = new Vector2(48 * ImGuiHelpers.GlobalScale);

        ImGui.Dummy(size);
        var min = ImGui.GetItemRectMin();
        if (icon != null)
            _bars.DrawIcon(ImGui.GetWindowDrawList(), icon, min, min + size, ImGui.GetColorU32(ImGui.ColorConvertU32ToFloat4(item.Color)));
        else
            ImGui.GetWindowDrawList().AddRect(min, min + size, ImGui.GetColorU32(ImGuiCol.Border), 4f);

        ImGui.SameLine();
        using (ImRaii.Group()) {
            if (_pickIcon != null) {
                if (ImUi.IconButton(FontAwesomeIcon.Image, "pickIcon", "Pick a game icon"))
                    PickIcon(item, icon is { IsCustom: false } ? icon.Pick : null);
                if (_bars.CustomIcons != null) {
                    ImGui.SameLine();
                    if (ImGui.Button("Custom image...##pickCustom"))
                        PickIcon(item, icon is { IsCustom: true } ? icon.Pick : IconPick.AnyImage);
                    if (ImGui.IsItemHovered())
                        ImUi.ToolTip("Use an image of your own: pick one already added, or add a file.");
                }
            }
            if (icon != null) {
                if (_pickIcon != null)
                    ImGui.SameLine();
                if (ImUi.IconButton(FontAwesomeIcon.Times, "clearIcon", "Remove the icon (text button)")) {
                    item.Icon = null;
                    Changed();
                    return;
                }
            }

            if (icon is { IsCustom: true }) {
                ImGui.TextUnformatted(icon.File!);
                if (_bars.CustomIcons?.Resolve(icon.File) == null) {
                    ImGui.SameLine();
                    ImGui.TextColored(FalseColor, "not in the icon folder");
                }
            } else {
                // text, not a number field: 0 is an icon, so no icon has to look different ("none")
                var id = icon?.IconId.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
                ImGui.SetNextItemWidth(120 * ImGuiHelpers.GlobalScale);
                if (ImGui.InputTextWithHint("Icon id##iconId", "none", ref id, 10, ImGuiInputTextFlags.CharsDecimal)
                    && uint.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var typed)) {
                    (item.Icon ??= new BarIcon()).Pick = new IconPick(typed);
                    Changed();
                }
            }
        }

        if (item.Icon is not { } current)
            return;

        var zoom = current.Zoom;
        if (ImUi.StepSlider("zoom", ref zoom, 0.5f, 3f, 0.05f, 1f, "%.2f", Row("Zoom"), "1 = whole icon, 2 = its center half.")) {
            current.Zoom = zoom;
            Changed();
        }

        var offset = current.Offset.ToVector2();
        if (ImUi.StepSlider2("offset", ref offset, new Vector2(-0.5f), new Vector2(0.5f), 0.01f, Vector2.Zero, "%.2f", Row("Offset"),
                "Moves the visible area of a zoomed icon, in icon widths.")) {
            current.Offset = BarPoint.From(offset);
            Changed();
        }

        if (current.IsCustom)
            return; // an image has one resolution

        var highRes = current.HighRes;
        if (Field("High resolution") && ImGui.Checkbox("##highRes", ref highRes)) { current.HighRes = highRes; Changed(); }
    }

    /// <param name="initial">Where the picker opens: a game icon, or an image for the custom ones.</param>
    private void PickIcon(BarItem item, IconPick? initial) =>
        _pickIcon?.Invoke(initial, picked => {
            (item.Icon ??= new BarIcon()).Pick = picked;
            Changed();
        });

    private void DrawCommand(BarConfig bar, BarItem item) {
        var command = item.Command;
        if (ImGui.InputTextMultiline("##command", ref command, 8192, new Vector2(-1, ImGui.GetTextLineHeightWithSpacing() * 7))) {
            item.Command = command;
            Changed();
        }
        ImUi.TextMuted("One command per line. Lines starting with // are comments.");

        var mode = item.Mode;
        if (Field("Mode") && ImUi.EnumCombo("##mode", ref mode, labelsOverride: ["All lines", "One per click (cycle)", "One at random"])) {
            item.Mode = mode;
            Changed();
        }

        if (ImUi.IconButton(FontAwesomeIcon.Play, "runNow", "Run it now, as a click would"))
            _bars.Run(bar, item);
    }

    /// <param name="defaults">Values a right-click resets to (a bar and a submenu have different defaults).</param>
    private void DrawLayout(BarLayout layout, BarLayout defaults) {
        ImUi.SectionLabel("Arrangement");

        var columns = layout.Columns;
        if (ImUi.StepSlider("columns", ref columns, 0, 24, 1, defaults.Columns, "%d", Row("Columns"),
                "Items per row. 0 = all on one row.")) {
            layout.Columns = columns;
            Changed();
        }

        var spacing = layout.Spacing.ToVector2();
        if (ImUi.StepSlider2("spacing", ref spacing, Vector2.Zero, new Vector2(64), 1f, defaults.Spacing.ToVector2(), "%.0f", Row("Spacing"),
                "Gap between items, and the margin around them, before scaling.")) {
            layout.Spacing = BarPoint.From(spacing);
            Changed();
        }

        ImUi.SectionLabel("Size");

        var scale = layout.Scale;
        if (ImUi.StepSlider("scale", ref scale, 0.25f, 4f, 0.05f, defaults.Scale, "%.2f", Row("Scale"),
                "Scales everything: icons, buttons, text and spacing.")) {
            layout.Scale = scale;
            Changed();
        }

        var iconSize = layout.IconSize;
        if (ImUi.StepSlider("iconSize", ref iconSize, 12f, 160f, 1f, defaults.IconSize, "%.0f px", Row("Icon size"),
                "Side of icon buttons, before scaling.")) {
            layout.IconSize = iconSize;
            Changed();
        }

        var buttonWidth = layout.ButtonWidth;
        if (ImUi.StepSlider("buttonWidth", ref buttonWidth, 0f, 600f, 5f, defaults.ButtonWidth,
                buttonWidth <= 0 ? "fit the label" : "%.0f px", Row("Button width"),
                "Width of text buttons, before scaling. 0 = fit the label.")) {
            layout.ButtonWidth = buttonWidth;
            Changed();
        }

        var fontScale = layout.FontScale;
        if (ImUi.StepSlider("fontScale", ref fontScale, 0.25f, 4f, 0.05f, defaults.FontScale, "%.2f", Row("Font scale"),
                "Text size, on top of Scale.")) {
            layout.FontScale = fontScale;
            Changed();
        }

        ImUi.SectionLabel("Look");

        var noBackground = layout.NoBackground;
        if (Field("No background") && ImGui.Checkbox("##noBackground", ref noBackground)) { layout.NoBackground = noBackground; Changed(); }
        ImUi.HelpMarker("Only the buttons are drawn, without the window behind them.");

        using (ImRaii.Disabled(layout.NoBackground)) {
            var backgroundColor = layout.BackgroundColor;
            if (OptionalColor("Background", "backgroundColor", ref backgroundColor, ImGui.GetStyle().Colors[(int)ImGuiCol.WindowBg],
                    "Color behind the buttons. Lower its alpha (A) to see the game through it. Reset: the theme's.")) {
                layout.BackgroundColor = backgroundColor;
                Changed();
            }
        }

        var buttonColor = layout.ButtonColor;
        if (OptionalColor("Buttons", "buttonColor", ref buttonColor, ThemeButtonColor(null),
                "Background of the buttons (icon buttons get it behind the icon). Hovered is lighter, pressed darker. "
                + "A button can set its own (select it). Reset: the theme's, and none behind icons.")) {
            layout.ButtonColor = buttonColor;
            Changed();
        }

        var opacity = layout.Opacity;
        if (ImUi.StepSlider("opacity", ref opacity, 0.05f, 1f, 0.05f, defaults.Opacity, "%.2f", Row("Opacity"),
                "Transparency of everything: background, buttons, icons and text. 1 = opaque. A submenu has its own.")) {
            layout.Opacity = opacity;
            Changed();
        }
    }

    private static Vector4 ThemeButtonColor(uint? color) =>
        color is { } c ? ImGui.ColorConvertU32ToFloat4(c) : ImGui.GetStyle().Colors[(int)ImGuiCol.Button];

    /// <summary>
    /// A color that may be unset (null: inherited or the theme's). While unset the edit shows <paramref name="fallback"/>;
    /// the button next to it unsets it.
    /// </summary>
    private static bool OptionalColor(string label, string id, ref uint? value, Vector4 fallback, string help) {
        var changed = false;
        ImGui.SetNextItemWidth(Row(label) - ImGui.GetFrameHeight() - ImGui.GetStyle().ItemSpacing.X);
        var color = value is { } set ? ImGui.ColorConvertU32ToFloat4(set) : fallback;
        if (ImGui.ColorEdit4($"##{id}", ref color, ImGuiColorEditFlags.AlphaBar | ImGuiColorEditFlags.AlphaPreviewHalf)) {
            value = ImGui.ColorConvertFloat4ToU32(color);
            changed = true;
        }
        ImGui.SameLine();
        using (ImRaii.Disabled(value == null)) {
            if (ImUi.IconButton(FontAwesomeIcon.Undo, $"{id}Reset", value == null ? "Not set" : "Reset")) {
                value = null;
                changed = true;
            }
        }
        ImUi.HelpMarker(help);
        return changed;
    }

    /// <summary>Label on the left, the next control filling the rest of the line. Always true (reads as a guard).</summary>
    private static bool Field(string label) {
        ImGui.SetNextItemWidth(Row(label));
        return true;
    }

    /// <summary>Label on the left; returns the width left for the control, keeping room for a help marker.</summary>
    private static float Row(string label) {
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(label);
        ImGui.SameLine(LabelWidth * ImGuiHelpers.GlobalScale);
        var helpWidth = ImGui.CalcTextSize("(?)").X + ImGui.GetStyle().ItemSpacing.X * 2;
        return MathF.Max(120f * ImGuiHelpers.GlobalScale, ImGui.GetContentRegionAvail().X - helpWidth);
    }
}
