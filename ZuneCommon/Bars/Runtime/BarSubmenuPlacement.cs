using System.Numerics;

namespace ZuneCommon.Bars;

/// <summary>
/// Where a submenu window goes: outside the window that holds its button (the bar, or the parent submenu), on the side
/// picked by <see cref="BarSubmenuDirection"/>, centered on the button, kept on the screen. A submenu inside a submenu
/// keeps the side of the first one, so a chain of them grows away from the bar.
/// </summary>
public static class BarSubmenuPlacement {
    /// <summary>The side actually used: Auto resolved by the button's place on the screen, then flipped when it does not fit.</summary>
    public static BarSubmenuDirection Resolve(BarSubmenuDirection direction, Vector2 buttonMin, Vector2 buttonMax,
        Vector2 windowMin, Vector2 windowMax, Vector2 screenMin, Vector2 screenMax, Vector2? size) {
        if (direction == BarSubmenuDirection.Auto) {
            var center = (buttonMin + buttonMax) / 2;
            direction = center.Y > (screenMin.Y + screenMax.Y) / 2 ? BarSubmenuDirection.Above : BarSubmenuDirection.Below;
        }

        // no room on that side but room on the other one: flip
        if (size is { } s) {
            direction = direction switch {
                BarSubmenuDirection.Above when windowMin.Y - s.Y < screenMin.Y && windowMax.Y + s.Y <= screenMax.Y => BarSubmenuDirection.Below,
                BarSubmenuDirection.Below when windowMax.Y + s.Y > screenMax.Y && windowMin.Y - s.Y >= screenMin.Y => BarSubmenuDirection.Above,
                BarSubmenuDirection.Left when windowMin.X - s.X < screenMin.X && windowMax.X + s.X <= screenMax.X => BarSubmenuDirection.Right,
                BarSubmenuDirection.Right when windowMax.X + s.X > screenMax.X && windowMin.X - s.X >= screenMin.X => BarSubmenuDirection.Left,
                _ => direction,
            };
        }
        return direction;
    }

    /// <summary>
    /// Window position and pivot for ImGui.SetNextWindowPos, for a resolved side (not Auto or AtMouse). The pivot is always
    /// the side's one, so ImGui places the window with its real size even on the frame it appears (no jump). With
    /// <paramref name="size"/> (the submenu's measured size) the anchor is moved so the window stays on the screen.
    /// </summary>
    public static (Vector2 Position, Vector2 Pivot) Place(BarSubmenuDirection side, Vector2 buttonMin, Vector2 buttonMax,
        Vector2 windowMin, Vector2 windowMax, Vector2 screenMin, Vector2 screenMax, Vector2? size) {
        var center = (buttonMin + buttonMax) / 2;
        var (anchor, pivot) = side switch {
            BarSubmenuDirection.Below => (new Vector2(center.X, windowMax.Y), new Vector2(0.5f, 0f)),
            BarSubmenuDirection.Left => (new Vector2(windowMin.X, center.Y), new Vector2(1f, 0.5f)),
            BarSubmenuDirection.Right => (new Vector2(windowMax.X, center.Y), new Vector2(0f, 0.5f)),
            _ => (new Vector2(center.X, windowMin.Y), new Vector2(0.5f, 1f)),
        };

        if (size is not { } s)
            return (anchor, pivot);

        var topLeft = anchor - pivot * s;
        var kept = Vector2.Clamp(topLeft, screenMin, Vector2.Max(screenMin, screenMax - s));
        return (anchor + (kept - topLeft), pivot);
    }
}
