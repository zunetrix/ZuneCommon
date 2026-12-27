using System;
using System.Collections.Generic;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Plugin.Services;

using ZuneCommon.Ui;

namespace ZuneCommon.Bars;

/// <summary>
/// Draws the bars of an <see cref="IBarStore"/> and runs their buttons. Call <see cref="Draw"/> every frame from the
/// UiBuilder draw event. A host may create several instances, each with its own store (a debug page, for example).
/// </summary>
public sealed class BarsService {
    private readonly IBarStore _store;
    private readonly IBarCommandRunner _runner;
    private readonly ITextureProvider _textures;

    // Cycle mode: next line per item, for this session only
    private readonly Dictionary<Guid, int> _cycleIndex = [];
    // position last pushed to ImGui per bar: pushed again only when the stored one changes (edit, config sync)
    private readonly Dictionary<Guid, Vector2> _appliedPositions = [];
    // where each bar was when the mouse was pressed on it, on this client: moved from there = dragged, and saved
    private readonly Dictionary<Guid, Vector2> _pressPositions = [];
    // set while DrawPreview runs: clicks select instead of running, hidden items are drawn faded
    private (Guid? Selected, Action<BarItem> Click, Action<Guid, BarItem, BarDropPlace>? Drop)? _preview;
    // item dragged in a preview (the payload carries no data)
    private Guid? _previewDragged;
    private const string PreviewPayload = "BAR_PREVIEW_ITEM";
    // size of each open submenu, measured once it has its real size: keeps it on the screen
    private readonly Dictionary<Guid, Vector2> _submenuSizes = [];
    // frames each submenu has been open: its first frame is hidden and has no real size yet
    private readonly Dictionary<Guid, int> _submenuOpenFrames = [];
    // CloseOnLeave: when the mouse left each open submenu
    private readonly Dictionary<Guid, long> _submenuLeftAt = [];
    // set by an open submenu holding the mouse (itself, its button or a submenu inside it), read by its parent
    private bool _pointerInSubmenu;
    // set by a button that ran inside a submenu without StayOpen: each submenu it opened from closes, up to the bar or a
    // submenu with StayOpen (ImGui.CloseCurrentPopup closes one level only)
    private bool _closeSubmenus;
    // time the mouse may spend outside before a CloseOnLeave submenu closes: enough to cross the gap from the button
    private const int CloseOnLeaveDelayMs = 350;
    // theme colors read before a bar (or a preview) pushes its own: an unset color of a submenu or a button goes back to
    // these, not to the color its parent pushed
    private (Vector4 PopupBg, Vector4 Button, Vector4 ButtonHovered, Vector4 ButtonActive) _theme;

    /// <param name="customIcons">Folder of the images used as icons; null = game icons only.</param>
    public BarsService(IBarStore store, ITextureProvider textures, IBarCommandRunner? runner = null, IBarConditionEvaluator? evaluator = null,
        CustomIconFolder? customIcons = null) {
        _store = store;
        CustomIcons = customIcons;
        _textures = textures;
        _runner = runner ?? new ChatCommandRunner();
        Conditions = new ConditionCache(evaluator);
    }

    public ConditionCache Conditions { get; }

    /// <summary>Folder of the images used as icons (<see cref="BarIcon.File"/>); null = game icons only.</summary>
    public CustomIconFolder? CustomIcons { get; }

    /// <summary>The bars this service draws; the editor changes them in place and calls <see cref="IBarStore.Save"/>.</summary>
    public IBarStore Store => _store;

    /// <summary>False stops drawing every bar of this service.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>A button ran: the bar, the item and the text sent to the runner.</summary>
    public event Action<BarConfig, BarItem, string>? CommandRun;

    /// <summary>An item was right-clicked (the editor opens it).</summary>
    public event Action<BarConfig, BarItem>? ItemContextRequested;

    public bool IsShown(BarConfig bar) => bar.Enabled && Conditions.Evaluate(bar.Condition);

    public bool IsShown(BarItem item) => Conditions.Evaluate(item.Condition);

    /// <summary>Runs the button as if clicked, following its <see cref="BarItem.Mode"/>.</summary>
    public void Run(BarConfig bar, BarItem item) {
        var lines = BarCommandText.Lines(item.Command);
        if (lines.Count == 0)
            return;

        var text = item.Mode switch {
            BarCommandMode.Cycle => NextCycleLine(item, lines),
            BarCommandMode.Random => lines[System.Random.Shared.Next(lines.Count)],
            _ => string.Join('\n', lines),
        };

        try {
            _runner.Run(text, item);
            CommandRun?.Invoke(bar, item, text);
        } catch (Exception ex) {
            ZuneCommonServices.Log.Error(ex, $"[Bars] running \"{item.Label}\" failed");
        }
    }

    private string NextCycleLine(BarItem item, List<string> lines) {
        var index = _cycleIndex.GetValueOrDefault(item.Id) % lines.Count;
        _cycleIndex[item.Id] = index + 1;
        return lines[index];
    }

    public void Draw() {
        if (!Enabled)
            return;

        var bars = _store.Bars;
        for (var i = 0; i < bars.Count; i++) {
            var bar = bars[i];
            if (IsShown(bar))
                DrawBar(bar);
        }
    }

    /// <summary>
    /// Draws <paramref name="items"/> with <paramref name="layout"/> inside the current window, as on the bar, for an editor:
    /// nothing runs, submenus do not open, items hidden by their condition are faded, spacers are outlined, and a click
    /// calls <paramref name="click"/>. With <paramref name="drop"/>, items can be dragged onto each other: it receives the
    /// dragged item id, the target and the place (left or right part: before or after; middle of a submenu: into).
    /// </summary>
    public void DrawPreview(BarLayout layout, List<BarItem> items, Guid? selectedId, Action<BarItem> click,
        Action<Guid, BarItem, BarDropPlace>? drop = null) {
        var scale = ImGuiHelpers.GlobalScale * layout.Scale;
        _preview = (selectedId, click, drop);
        ReadTheme();
        try {
            using var style = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, layout.Spacing.ToVector2() * scale)
                .Push(ImGuiStyleVar.Alpha, Opacity(layout));
            ImGui.SetWindowFontScale(layout.FontScale * layout.Scale);
            DrawItems(null, items, layout, scale, stayOpen: true, parentSide: null);
        } finally {
            ImGui.SetWindowFontScale(1f);
            _preview = null;
            // forgotten after the items are drawn, not before: ImGui delivers the payload on the frame the button is
            // released, so clearing it first made the target skip the delivery
            if (!ImGui.IsMouseDown(ImGuiMouseButton.Left))
                _previewDragged = null;
        }
    }

    /// <summary>Opacity of a layout, kept visible (a bar at 0 could not be found to edit it).</summary>
    public static float Opacity(BarLayout layout) => Math.Clamp(layout.Opacity, 0.05f, 1f);

    private void ReadTheme() {
        var colors = ImGui.GetStyle().Colors;
        _theme = (colors[(int)ImGuiCol.PopupBg], colors[(int)ImGuiCol.Button], colors[(int)ImGuiCol.ButtonHovered], colors[(int)ImGuiCol.ButtonActive]);
    }

    /// <summary>Top-left corner of a bar in this game window, in screen pixels.</summary>
    public static Vector2 ScreenPosition(BarPlacement placement) {
        var viewport = ImGui.GetMainViewport();
        return placement.ScreenPosition(viewport.Pos, viewport.Size);
    }

    /// <summary>Places a bar at <paramref name="screenPosition"/> of this game window (also kept as a fraction of it).</summary>
    public static void SetScreenPosition(BarPlacement placement, Vector2 screenPosition) {
        var viewport = ImGui.GetMainViewport();
        placement.SetScreenPosition(screenPosition, viewport.Pos, viewport.Size);
    }

    private void DrawBar(BarConfig bar) {
        var layout = bar.Layout;
        var scale = ImGuiHelpers.GlobalScale * layout.Scale;
        // from the stored fraction of the game window: changes when the window is resized, and then the bar follows it
        var stored = ScreenPosition(bar.Placement);

        if (!_appliedPositions.TryGetValue(bar.Id, out var applied) || applied != stored) {
            ImGui.SetNextWindowPos(stored);
            _appliedPositions[bar.Id] = stored;
        }

        var flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings
            | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav;
        if (bar.Locked) flags |= ImGuiWindowFlags.NoMove;
        if (layout.NoBackground) flags |= ImGuiWindowFlags.NoBackground;
        if (bar.ClickThrough) flags |= ImGuiWindowFlags.NoInputs;

        ReadTheme();
        using var style = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, layout.Spacing.ToVector2() * scale)
            .Push(ImGuiStyleVar.WindowPadding, layout.Spacing.ToVector2() * scale)
            .Push(ImGuiStyleVar.Alpha, Opacity(layout));
        using var background = ImRaii.PushColor(ImGuiCol.WindowBg, layout.BackgroundColor ?? 0, layout.BackgroundColor.HasValue);

        if (ImGui.Begin($"##ZuneBar{bar.Id}", flags)) {
            ImGui.SetWindowFontScale(layout.FontScale * layout.Scale);
            using (ImRaii.PushId(bar.Id.ToString()))
                DrawItems(bar, bar.Items, layout, scale, stayOpen: true, parentSide: null);
            // the chain of submenus closed up to the bar
            _closeSubmenus = false;

            // dragged on this client: pressed on the bar, then released somewhere else. A position that differs for any
            // other reason (ImGui keeping the bar inside a smaller game window) is not saved: with synced bars it would
            // overwrite the position another client just set.
            var position = ImGui.GetWindowPos();
            if (ImGui.IsMouseClicked(ImGuiMouseButton.Left) && ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem))
                _pressPositions[bar.Id] = position;
            else if (!ImGui.IsMouseDown(ImGuiMouseButton.Left) && _pressPositions.Remove(bar.Id, out var pressedAt)
                     && !bar.Locked && position != pressedAt && position != stored) {
                SetScreenPosition(bar.Placement, position);
                _appliedPositions[bar.Id] = ScreenPosition(bar.Placement);
                _store.Save();
            }
        }
        ImGui.End();
    }

    /// <param name="parentSide">Side the submenu holding these items opened on; null for the bar itself.</param>
    private void DrawItems(BarConfig? bar, List<BarItem> items, BarLayout layout, float scale, bool stayOpen, BarSubmenuDirection? parentSide) {
        var drawn = 0;
        for (var i = 0; i < items.Count; i++) {
            var item = items[i];
            var shown = IsShown(item);
            if (!shown && _preview == null)
                continue;

            if (drawn > 0 && (layout.Columns <= 0 || drawn % layout.Columns != 0))
                ImGui.SameLine();
            drawn++;

            using var id = ImRaii.PushId(item.Id.ToString());
            using var faded = ImRaii.PushStyle(ImGuiStyleVar.Alpha, ImGui.GetStyle().Alpha * 0.35f, !shown);
            DrawItem(bar, item, layout, scale, stayOpen, parentSide);
        }
    }

    private void DrawItem(BarConfig? bar, BarItem item, BarLayout layout, float scale, bool stayOpen, BarSubmenuDirection? parentSide) {
        var iconSize = new Vector2(layout.IconSize * scale);
        var hasIcon = item.Icon != null;

        bool clicked;
        // the button: read right after drawing it, before the tooltip window
        Vector2 buttonMin = default, buttonMax = default;
        var hovered = false;
        if (item.Kind == BarItemKind.Spacer) {
            var size = hasIcon || layout.ButtonWidth <= 0
                ? new Vector2(iconSize.X / 2, ImGui.GetFrameHeight())
                : new Vector2(layout.ButtonWidth * scale, ImGui.GetFrameHeight());
            if (item.SpacerSize.X > 0) size.X = item.SpacerSize.X * scale;
            if (item.SpacerSize.Y > 0) size.Y = item.SpacerSize.Y * scale;
            if (_preview == null) {
                ImGui.Dummy(size);
                return;
            }
            // in a preview a spacer can be selected and dragged
            clicked = ImGui.InvisibleButton("##spacer", size);
            ImGui.GetWindowDrawList().AddRect(ImGui.GetItemRectMin(), ImGui.GetItemRectMax(), ImGui.GetColorU32(ImGuiCol.Border));
        } else {
            var buttonColor = item.ButtonColor ?? layout.ButtonColor;
            clicked = hasIcon ? IconButton(item, item.Icon!, iconSize, buttonColor) : TextButton(item, layout, scale, buttonColor);
            buttonMin = ImGui.GetItemRectMin();
            buttonMax = ImGui.GetItemRectMax();
            // an open submenu blocks hovering the rest of the bar: hover still has to reach another submenu button
            hovered = ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenBlockedByPopup);
            if (ImGui.IsItemHovered() && _previewDragged == null)
                DrawTooltip(item, hasIcon);
        }

        if (_preview is { } preview) {
            if (preview.Selected == item.Id)
                ImGui.GetWindowDrawList().AddRect(ImGui.GetItemRectMin(), ImGui.GetItemRectMax(),
                    ImGui.GetColorU32(ImGuiCol.DragDropTarget), 3f * ImGuiHelpers.GlobalScale, ImDrawFlags.None, 2f * ImGuiHelpers.GlobalScale);
            if (preview.Drop != null)
                PreviewDragAndDrop(item, preview.Drop);
            if (clicked)
                preview.Click(item);
            return;
        }

        if (bar == null)
            return;
        if (ImGui.IsItemClicked(ImGuiMouseButton.Right))
            ItemContextRequested?.Invoke(bar, item);

        if (item.Kind == BarItemKind.Submenu) {
            DrawSubmenu(bar, item, clicked, hovered, buttonMin, buttonMax, parentSide);
            return;
        }

        if (clicked) {
            Run(bar, item);
            // closes this submenu and the ones it opened from, up to the bar or a submenu that stays open (DrawSubmenu)
            if (!stayOpen)
                _closeSubmenus = true;
        }
    }

    private void DrawSubmenu(BarConfig bar, BarItem item, bool clicked, bool hovered, Vector2 buttonMin, Vector2 buttonMax,
        BarSubmenuDirection? parentSide) {
        const string popupId = "##submenu";
        // the window holding the button: the bar or the parent submenu
        var windowMin = ImGui.GetWindowPos();
        var windowMax = windowMin + ImGui.GetWindowSize();

        var submenu = item.Submenu;
        if (clicked || (submenu is { OpenOnHover: true } && hovered && !ImGui.IsPopupOpen(popupId)))
            ImGui.OpenPopup(popupId);
        if (submenu == null)
            return;

        // its own side, else the side its parent opened on, else the bar's
        var requested = submenu.Direction ?? parentSide ?? bar.SubmenuDirection;

        // a closed submenu forgets its size: the next opening may have other items or another scale
        if (!ImGui.IsPopupOpen(popupId)) {
            _submenuSizes.Remove(item.Id);
            _submenuOpenFrames.Remove(item.Id);
        }

        // placed every frame, so it follows a bar being dragged; AtMouse leaves ImGui's own placement
        BarSubmenuDirection? side = null;
        if (requested != BarSubmenuDirection.AtMouse && ImGui.IsPopupOpen(popupId)) {
            var viewport = ImGui.GetMainViewport();
            var screenMin = viewport.Pos;
            var screenMax = viewport.Pos + viewport.Size;
            Vector2? size = _submenuSizes.TryGetValue(item.Id, out var known) ? known : null;
            side = BarSubmenuPlacement.Resolve(requested, buttonMin, buttonMax, windowMin, windowMax, screenMin, screenMax, size);
            var (position, pivot) = BarSubmenuPlacement.Place(side.Value, buttonMin, buttonMax, windowMin, windowMax, screenMin, screenMax, size);
            ImGui.SetNextWindowPos(position, ImGuiCond.Always, pivot);
        }

        var scale = ImGuiHelpers.GlobalScale * submenu.Layout.Scale;
        // its own look, not its parent's: opacity and background are set again (the parent's are still pushed)
        using var style = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, submenu.Layout.Spacing.ToVector2() * scale)
            .Push(ImGuiStyleVar.WindowPadding, submenu.Layout.Spacing.ToVector2() * scale)
            .Push(ImGuiStyleVar.Alpha, Opacity(submenu.Layout));
        using var background = ImRaii.PushColor(ImGuiCol.PopupBg,
            submenu.Layout.BackgroundColor is { } own ? ImGui.ColorConvertU32ToFloat4(own) : _theme.PopupBg);
        var flags = submenu.Layout.NoBackground ? ImGuiWindowFlags.NoBackground : ImGuiWindowFlags.None;
        using var popup = ImRaii.Popup(popupId, flags);
        if (!popup)
            return;

        var popupMin = ImGui.GetWindowPos();
        var popupMax = popupMin + ImGui.GetWindowSize();
        // the size is real from the second frame on (the first one is hidden while ImGui measures it)
        var openFrames = _submenuOpenFrames[item.Id] = _submenuOpenFrames.GetValueOrDefault(item.Id) + 1;
        if (openFrames >= 2)
            _submenuSizes[item.Id] = ImGui.GetWindowSize();
        ImGui.SetWindowFontScale(submenu.Layout.FontScale * submenu.Layout.Scale);

        var outer = _pointerInSubmenu;
        _pointerInSubmenu = false;
        DrawItems(bar, submenu.Items, submenu.Layout, scale, submenu.StayOpen, side);
        // a button ran in here or in a submenu opened from here: close, unless this one stays open
        if (_closeSubmenus) {
            if (submenu.StayOpen)
                _closeSubmenus = false;
            else
                ImGui.CloseCurrentPopup();
        }
        var inside = _pointerInSubmenu
            || ImGui.IsMouseHoveringRect(popupMin, popupMax, false)
            || ImGui.IsMouseHoveringRect(buttonMin, buttonMax, false);
        _pointerInSubmenu = outer || inside;

        if (submenu.CloseOnLeave)
            CloseWhenLeft(item.Id, inside);
    }

    private void CloseWhenLeft(Guid id, bool inside) {
        if (inside) {
            _submenuLeftAt.Remove(id);
            return;
        }
        var now = Environment.TickCount64;
        if (!_submenuLeftAt.TryGetValue(id, out var leftAt)) {
            _submenuLeftAt[id] = now;
        } else if (now - leftAt >= CloseOnLeaveDelayMs) {
            _submenuLeftAt.Remove(id);
            ImGui.CloseCurrentPopup();
        }
    }

    private void PreviewDragAndDrop(BarItem item, Action<Guid, BarItem, BarDropPlace> drop) {
        using (var source = ImRaii.DragDropSource()) {
            if (source) {
                _previewDragged = item.Id;
                ImGui.SetDragDropPayload(PreviewPayload, default, 0);
                ImGui.TextUnformatted(item.Kind == BarItemKind.Spacer ? "(spacer)" : item.Label.Length > 0 ? item.Label : "(icon)");
            }
        }

        if (_previewDragged is not { } dragged || dragged == item.Id)
            return;
        using var target = ImRaii.DragDropTarget();
        if (!target)
            return;

        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        var t = (ImGui.GetMousePos().X - min.X) / MathF.Max(1f, max.X - min.X);
        var place = item.Kind == BarItemKind.Submenu
            ? t < 0.3f ? BarDropPlace.Before : t > 0.7f ? BarDropPlace.After : BarDropPlace.Into
            : t < 0.5f ? BarDropPlace.Before : BarDropPlace.After;

        var color = ImGui.GetColorU32(ImGuiCol.DragDropTarget);
        var thickness = 3f * ImGuiHelpers.GlobalScale;
        var drawList = ImGui.GetWindowDrawList();
        if (place == BarDropPlace.Into)
            drawList.AddRect(min, max, color, 3f * ImGuiHelpers.GlobalScale, ImDrawFlags.None, thickness);
        else {
            var x = place == BarDropPlace.Before ? min.X - thickness : max.X + thickness;
            drawList.AddLine(new Vector2(x, min.Y), new Vector2(x, max.Y), color, thickness);
        }

        if (PreviewDelivered()) {
            _previewDragged = null;
            drop(dragged, item, place);
        }
    }

    private static unsafe bool PreviewDelivered() {
        var payload = ImGui.AcceptDragDropPayload(PreviewPayload, ImGuiDragDropFlags.AcceptNoDrawDefaultRect);
        return !payload.IsNull && payload.IsDelivery();
    }

    /// <param name="background">Drawn behind the icon; null = none (an icon button has no background by default).</param>
    private bool IconButton(BarItem item, BarIcon icon, Vector2 size, uint? background) {
        var clicked = ImGui.InvisibleButton("##button", size);
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();

        // colors through GetColorU32: they follow the opacity (style alpha), raw ones would not
        var drawList = ImGui.GetWindowDrawList();
        if (background is { } bg)
            drawList.AddRectFilled(min, max, ImGui.GetColorU32(ImGui.ColorConvertU32ToFloat4(bg)), ImGui.GetStyle().FrameRounding);
        DrawIcon(drawList, icon, min, max, ImGui.GetColorU32(ImGui.ColorConvertU32ToFloat4(item.Color)));

        if (ImGui.IsItemActive())
            drawList.AddRectFilled(min, max, ImGui.GetColorU32(new Vector4(0, 0, 0, 0.25f)));
        else if (ImGui.IsItemHovered())
            drawList.AddRectFilled(min, max, ImGui.GetColorU32(new Vector4(1, 1, 1, 0.19f)));

        return clicked;
    }

    /// <summary>Draws an icon as its button shows it: the game icon or the image, with zoom and offset.</summary>
    /// <param name="tint">Packed color, style alpha already applied (<c>ImGui.GetColorU32</c>).</param>
    internal void DrawIcon(ImDrawListPtr drawList, BarIcon icon, Vector2 min, Vector2 max, uint tint) {
        if (icon.IsCustom) {
            CustomIconFolder.Draw(drawList, CustomIcons, icon.File!, min, max, tint, icon.Zoom, icon.Offset.ToVector2());
            return;
        }

        var wrap = _textures.GetFromGameIcon(new GameIconLookup(icon.IconId, hiRes: icon.HighRes)).GetWrapOrEmpty();
        var half = 0.5f / MathF.Max(icon.Zoom, 0.01f);
        var center = new Vector2(0.5f + icon.Offset.X, 0.5f + icon.Offset.Y);
        drawList.AddImage(wrap.Handle, min, max, center - new Vector2(half), center + new Vector2(half), tint);
    }

    /// <param name="background">Button color; null = the theme's. Hovered is lighter, pressed darker.</param>
    private bool TextButton(BarItem item, BarLayout layout, float scale, uint? background) {
        var (normal, hovered, active) = background is { } bg
            ? ButtonShades(ImGui.ColorConvertU32ToFloat4(bg))
            : (_theme.Button, _theme.ButtonHovered, _theme.ButtonActive);
        using var color = ImRaii.PushColor(ImGuiCol.Text, ImGui.ColorConvertU32ToFloat4(item.Color))
            .Push(ImGuiCol.Button, normal)
            .Push(ImGuiCol.ButtonHovered, hovered)
            .Push(ImGuiCol.ButtonActive, active);
        return ImGui.Button($"{item.Label}##button", new Vector2(layout.ButtonWidth * scale, 0));
    }

    /// <summary>A button color and its hovered (toward white) and pressed (darker) shades, alpha kept.</summary>
    public static (Vector4 Normal, Vector4 Hovered, Vector4 Active) ButtonShades(Vector4 color) {
        var rgb = new Vector3(color.X, color.Y, color.Z);
        var hovered = rgb + (Vector3.One - rgb) * 0.15f;
        var active = rgb * 0.8f;
        return (color, new Vector4(hovered, color.W), new Vector4(active, color.W));
    }

    private static void DrawTooltip(BarItem item, bool hasIcon) {
        var title = hasIcon ? item.Label : string.Empty;
        if (title.Length == 0 && item.Tooltip.Length == 0)
            return;

        // readable whatever the bar's opacity
        using var opaque = ImRaii.PushStyle(ImGuiStyleVar.Alpha, 1f);
        using var tooltip = ImRaii.Tooltip();
        if (title.Length > 0)
            ImGui.TextUnformatted(title);
        if (item.Tooltip.Length > 0)
            ImGui.TextUnformatted(item.Tooltip);
    }
}
