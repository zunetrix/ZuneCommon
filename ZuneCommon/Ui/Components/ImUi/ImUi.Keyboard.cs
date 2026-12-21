using System;
using System.Collections.Generic;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace ZuneCommon.Ui;

/// <summary>A key of an on-screen keyboard: its Windows virtual-key code, its label and its width in key units. <see cref="Vk"/> 0 is an empty gap.</summary>
public readonly record struct KeyboardKey(int Vk, string Label, float Width = 1f) {
    public bool IsGap => Vk == 0;
}

/// <summary>
/// How one key of <see cref="ImUi.Keyboard"/> is drawn, chosen by the caller for each key. The default look is the
/// key's own label with the style's button colors.
/// </summary>
/// <param name="Label">Replaces the key's label; a "\n" splits it on two lines (give the keyboard a taller key height).</param>
/// <param name="Tone">Button colors of a tone (<see cref="ImUiTone.Default"/> keeps the style's).</param>
/// <param name="Color">Button color, over <paramref name="Tone"/> (hover and click are drawn lighter).</param>
/// <param name="Highlight">Draws an accent border around the key (e.g. the keys held right now).</param>
/// <param name="Muted">Draws the key faded: a key that does nothing in this use, still clickable.</param>
/// <param name="Disabled">Not clickable.</param>
public readonly record struct KeyboardKeyLook(
    string? Label = null,
    ImUiTone Tone = ImUiTone.Default,
    Vector4? Color = null,
    string? Tooltip = null,
    bool Highlight = false,
    bool Muted = false,
    bool Disabled = false);

/// <summary>Key layouts for <see cref="ImUi.Keyboard"/> (US ANSI, Windows virtual-key codes).</summary>
public static class KeyboardLayouts {
    private static KeyboardKey K(int vk, string label, float width = 1f) => new(vk, label, width);
    private static KeyboardKey Gap(float width) => new(0, string.Empty, width);

    /// <summary>Function row to the bottom row (Esc, F1-F12, numbers, letters, modifiers and space).</summary>
    public static readonly KeyboardKey[][] Main = [
        [K(0x1B, "Esc"), Gap(.5f), K(0x70, "F1"), K(0x71, "F2"), K(0x72, "F3"), K(0x73, "F4"),
         Gap(.25f), K(0x74, "F5"), K(0x75, "F6"), K(0x76, "F7"), K(0x77, "F8"),
         Gap(.25f), K(0x78, "F9"), K(0x79, "F10"), K(0x7A, "F11"), K(0x7B, "F12")],
        [K(0xC0, "`"), K(0x31, "1"), K(0x32, "2"), K(0x33, "3"), K(0x34, "4"), K(0x35, "5"), K(0x36, "6"),
         K(0x37, "7"), K(0x38, "8"), K(0x39, "9"), K(0x30, "0"), K(0xBD, "-"), K(0xBB, "="), K(0x08, "Back", 2f)],
        [K(0x09, "Tab", 1.5f), K(0x51, "Q"), K(0x57, "W"), K(0x45, "E"), K(0x52, "R"), K(0x54, "T"),
         K(0x59, "Y"), K(0x55, "U"), K(0x49, "I"), K(0x4F, "O"), K(0x50, "P"), K(0xDB, "["), K(0xDD, "]"), K(0xDC, "\\", 1.5f)],
        [K(0x14, "Caps", 1.75f), K(0x41, "A"), K(0x53, "S"), K(0x44, "D"), K(0x46, "F"), K(0x47, "G"),
         K(0x48, "H"), K(0x4A, "J"), K(0x4B, "K"), K(0x4C, "L"), K(0xBA, ";"), K(0xDE, "'"), K(0x0D, "Enter", 2.25f)],
        [K(0xA0, "LShift", 2.25f), K(0x5A, "Z"), K(0x58, "X"), K(0x43, "C"), K(0x56, "V"), K(0x42, "B"),
         K(0x4E, "N"), K(0x4D, "M"), K(0xBC, ","), K(0xBE, "."), K(0xBF, "/"), K(0xA1, "RShift", 2.75f)],
        [K(0xA2, "LCtrl", 1.5f), K(0x5B, "Win", 1.25f), K(0xA4, "LAlt", 1.25f), K(0x20, "Space", 6.25f),
         K(0xA5, "RAlt", 1.25f), K(0x5C, "Win", 1.25f), K(0x5D, "Menu", 1.25f), K(0xA3, "RCtrl", 1.5f)],
    ];

    /// <summary>
    /// The block right of <see cref="Main"/>: print screen row, Insert/Home/PgUp/Del/End/PgDn and the arrows.
    /// An empty row is a vertical gap.
    /// </summary>
    public static readonly KeyboardKey[][] Navigation = [
        [K(0x2C, "Prt"), K(0x91, "Scr"), K(0x13, "Brk")],
        [],
        [K(0x2D, "Ins"), K(0x24, "Home"), K(0x21, "PgUp")],
        [K(0x2E, "Del"), K(0x23, "End"), K(0x22, "PgDn")],
        [],
        [Gap(1f), K(0x26, "↑")],
        [K(0x25, "←"), K(0x28, "↓"), K(0x27, "→")],
    ];

    /// <summary>The label of <paramref name="vk"/> in these layouts, or its hex code.</summary>
    public static string LabelOf(int vk) {
        foreach (var rows in new[] { Main, Navigation })
            foreach (var row in rows)
                foreach (var key in row)
                    if (key.Vk == vk) return key.Label;
        return $"0x{vk:X2}";
    }
}

public static partial class ImUi {
    // Widths in key units of the two blocks, for fitting the keyboard to the available width
    private const float KeyboardMainUnits = 15f;
    private const float KeyboardNavigationUnits = 3f;
    private const float KeyboardBlockGapUnits = 0.6f;

    /// <summary>
    /// Draws an on-screen keyboard (<see cref="KeyboardLayouts.Main"/>, and <see cref="KeyboardLayouts.Navigation"/>
    /// to its right) and returns the virtual-key code of the key clicked this frame, 0 if none.
    /// <paramref name="look"/> decides, per key, its label, colors, tooltip, highlight and state.
    /// </summary>
    /// <param name="id">Unique id of this keyboard in the window.</param>
    /// <param name="keyUnit">Width of a one-unit key (unscaled); null fits the keyboard to the available width.</param>
    /// <param name="keyHeight">Height of a key (unscaled); taller for two-line labels.</param>
    public static int Keyboard(
        string id,
        Func<KeyboardKey, KeyboardKeyLook>? look = null,
        bool navigation = true,
        float? keyUnit = null,
        float keyHeight = 24f) {
        var scale = ImGuiHelpers.GlobalScale;
        var gap = 2f * scale;
        var totalUnits = KeyboardMainUnits + (navigation ? KeyboardBlockGapUnits + KeyboardNavigationUnits : 0f);
        var unit = keyUnit is { } fixedUnit
            ? fixedUnit * scale
            : Math.Clamp(ImGui.GetContentRegionAvail().X / totalUnits, 18f * scale, 48f * scale);
        var height = keyHeight * scale;

        using var idScope = ImRaii.PushId(id);
        var clicked = 0;

        using (ImRaii.Group())
            DrawKeyboardBlock(KeyboardLayouts.Main, look, unit, height, gap, ref clicked);

        if (navigation) {
            ImGui.SameLine(0, unit * KeyboardBlockGapUnits);
            using (ImRaii.Group())
                DrawKeyboardBlock(KeyboardLayouts.Navigation, look, unit, height, gap, ref clicked);
        }

        return clicked;
    }

    private static void DrawKeyboardBlock(
        IReadOnlyList<KeyboardKey[]> rows,
        Func<KeyboardKey, KeyboardKeyLook>? look,
        float unit,
        float height,
        float gap,
        ref int clicked) {
        foreach (var row in rows) {
            if (row.Length == 0) {
                ImGui.Dummy(new Vector2(0, gap * 3f));
                continue;
            }

            var first = true;
            foreach (var key in row) {
                if (!first) ImGui.SameLine(0, gap);
                first = false;

                var size = new Vector2(key.Width * unit - gap, height);
                if (key.IsGap) {
                    ImGui.Dummy(size);
                    continue;
                }

                if (DrawKeyboardKey(key, look?.Invoke(key) ?? default, size))
                    clicked = key.Vk;
            }
            ImGui.Dummy(new Vector2(0, gap));
        }
    }

    private static bool DrawKeyboardKey(KeyboardKey key, KeyboardKeyLook look, Vector2 size) {
        var (normal, hovered, active) = ToneButtonColors(look.Tone);
        if (look.Color is { } color) {
            normal = color;
            hovered = Lighten(color, 0.12f);
            active = Lighten(color, 0.24f);
        }

        bool pressed;
        using (ImRaii.Disabled(look.Disabled))
        using (ImRaii.PushStyle(ImGuiStyleVar.Alpha, ImGui.GetStyle().Alpha * 0.45f, look.Muted))
        using (ImRaii.PushStyle(ImGuiStyleVar.FramePadding, new Vector2(2f, 1f) * ImGuiHelpers.GlobalScale))
        using (ImRaii.PushColor(ImGuiCol.Button, normal)
            .Push(ImGuiCol.ButtonHovered, hovered)
            .Push(ImGuiCol.ButtonActive, active))
        using (ImRaii.PushId(key.Vk)) {
            // The id is pushed, not appended: a label ending in '#' ("C#") followed by "##" would read as "###"
            pressed = ImGui.Button(look.Label ?? key.Label, size);
        }

        if (look.Highlight) {
            ImGui.GetWindowDrawList().AddRect(ImGui.GetItemRectMin(), ImGui.GetItemRectMax(),
                U32(AccentColor), ImGui.GetStyle().FrameRounding, ImDrawFlags.None, 2f * ImGuiHelpers.GlobalScale);
        }

        if (look.Tooltip != null)
            ToolTip(look.Tooltip);

        return pressed;
    }

    private static Vector4 Lighten(Vector4 color, float amount) =>
        new(MathF.Min(1f, color.X + amount), MathF.Min(1f, color.Y + amount), MathF.Min(1f, color.Z + amount), color.W);
}
