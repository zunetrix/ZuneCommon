using System;
using System.Collections.Generic;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

namespace ZuneCommon.Ui;

/// <summary>Modifier keys that unlock a guarded control (<see cref="ImUi.GuardIconButton"/>); combine them to require several.</summary>
[Flags]
public enum ImUiGuardKey {
    Ctrl = 1,
    Shift = 2,
    Alt = 4,
}

/// <summary>
/// Guarded controls for destructive actions: they look disabled until the guard key (CTRL by default) is held,
/// and the tooltip says why. The tooltip is the caller's text (what the control does); the hint is added below it
/// while the key is up. The hint is <see cref="GuardHint"/> (set it once per plugin, translated), or the
/// <c>hint</c> argument of a call.
/// </summary>
public static partial class ImUi {
    /// <summary>Hint shown while the guard key is up; return translated text. Default: <see cref="DefaultGuardHint"/>.</summary>
    public static Func<ImUiGuardKey, string> GuardHint { get; set; } = DefaultGuardHint;

    /// <summary>English hint, e.g. "Hold CTRL to enable." or "Hold CTRL+SHIFT to enable.".</summary>
    public static string DefaultGuardHint(ImUiGuardKey key) => $"Hold {GuardKeyLabel(key)} to enable.";

    /// <summary>"CTRL", "SHIFT", "CTRL+ALT"...</summary>
    public static string GuardKeyLabel(ImUiGuardKey key) {
        var parts = new List<string>(3);
        if (key.HasFlag(ImUiGuardKey.Ctrl)) parts.Add("CTRL");
        if (key.HasFlag(ImUiGuardKey.Shift)) parts.Add("SHIFT");
        if (key.HasFlag(ImUiGuardKey.Alt)) parts.Add("ALT");
        return string.Join("+", parts);
    }

    /// <summary>Whether every key in <paramref name="key"/> is held.</summary>
    public static bool IsGuardHeld(ImUiGuardKey key = ImUiGuardKey.Ctrl) {
        var io = ImGui.GetIO();
        return (!key.HasFlag(ImUiGuardKey.Ctrl) || io.KeyCtrl)
            && (!key.HasFlag(ImUiGuardKey.Shift) || io.KeyShift)
            && (!key.HasFlag(ImUiGuardKey.Alt) || io.KeyAlt);
    }

    /// <summary>Icon button enabled only while <paramref name="key"/> is held.</summary>
    /// <param name="tooltip">What the button does (without the hint).</param>
    /// <param name="key">Modifier(s) to hold; CTRL by default.</param>
    /// <param name="hint">Replaces <see cref="GuardHint"/> for this control.</param>
    /// <returns>True when clicked with the key held.</returns>
    public static bool GuardIconButton(FontAwesomeIcon icon, string id, string? tooltip = null, ImUiTone tone = ImUiTone.Default,
        Vector2? size = null, ImUiGuardKey key = ImUiGuardKey.Ctrl, string? hint = null) {
        var held = IsGuardHeld(key);
        bool clicked;
        using (ImRaii.Disabled(!held))
            clicked = IconButtonStyled(icon, tone, id, size: size);
        GuardTooltip(tooltip, key, hint, held);
        return clicked && held;
    }

    /// <summary>Text button enabled only while <paramref name="key"/> is held.</summary>
    /// <inheritdoc cref="GuardIconButton" path="/param"/>
    /// <returns>True when clicked with the key held.</returns>
    public static bool GuardButton(string label, string? tooltip = null, ImUiTone tone = ImUiTone.Default, Vector2? size = null,
        ImUiGuardKey key = ImUiGuardKey.Ctrl, string? hint = null) {
        var held = IsGuardHeld(key);
        bool clicked;
        using (ImRaii.Disabled(!held))
            clicked = ButtonStyled(label, tone, size);
        GuardTooltip(tooltip, key, hint, held);
        return clicked && held;
    }

    /// <summary>Menu item (context menus) enabled only while <paramref name="key"/> is held.</summary>
    /// <inheritdoc cref="GuardIconButton" path="/param"/>
    /// <returns>True when picked with the key held.</returns>
    public static bool GuardMenuItem(string label, string? tooltip = null, ImUiGuardKey key = ImUiGuardKey.Ctrl, string? hint = null) {
        var held = IsGuardHeld(key);
        var clicked = ImGui.MenuItem(label, string.Empty, false, held);
        GuardTooltip(tooltip, key, hint, held);
        return clicked && held;
    }

    private static void GuardTooltip(string? tooltip, ImUiGuardKey key, string? hint, bool held) {
        if (held) {
            if (tooltip != null) ToolTip(tooltip);
            return;
        }
        hint ??= GuardHint(key);
        ToolTip(tooltip == null ? hint : $"{tooltip}\n{hint}");
    }
}
