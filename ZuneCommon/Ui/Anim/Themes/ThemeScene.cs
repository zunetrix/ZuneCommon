using System.Collections.Generic;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace ZuneCommon.Ui.Anim;

/// <summary>
/// A running theme: updates its effects and draws them into an area. Draw it before the area's
/// content so the content stays on top. Shapes go first, then every glyph in one icon-font pass.
/// </summary>
public sealed class ThemeScene {
    private readonly IParticleEffect[] _effects;

    public ThemeScene(AnimationTheme theme) {
        Theme = theme;
        _effects = theme.CreateEffects();
    }

    public AnimationTheme Theme { get; }
    public IReadOnlyList<IParticleEffect> Effects => _effects;

    /// <summary>0..2: scales spawn rates and particle caps.</summary>
    public float Intensity = 1f;
    public float TimeScale = 1f;
    public bool Paused;

    public int ParticleCount {
        get {
            var n = 0;
            foreach (var e in _effects)
                n += e.Count;
            return n;
        }
    }

    public void Update(float dt, Vector2 size) {
        if (Paused)
            return;

        var ctx = new FxContext(size, Intensity, ImGuiHelpers.GlobalScale);
        foreach (var e in _effects)
            e.Update(dt * TimeScale, ctx);
    }

    /// <summary>Draws into the current window's draw list, clipped to the area.</summary>
    /// <param name="intersectClip">
    /// False lets the area reach past the current window's clip rect: a child window can draw over its whole
    /// parent (for example from inside an opaque sidebar panel, before the panel's items).
    /// </param>
    public void Draw(Vector2 origin, Vector2 size, bool intersectClip = true) {
        var dl = ImGui.GetWindowDrawList();
        dl.PushClipRect(origin, origin + size, intersectClip);

        foreach (var e in _effects)
            if (e.Enabled)
                e.DrawShapes(dl, origin);

        // PushFont also binds the icon font's texture on this window's draw list.
        using (ImRaii.PushFont(UiBuilder.IconFont)) {
            var font = ImGui.GetFont();
            foreach (var e in _effects)
                if (e.Enabled)
                    e.DrawGlyphs(dl, origin, font);
        }

        dl.PopClipRect();
    }

    public void Burst() {
        foreach (var e in _effects)
            if (e.Enabled)
                e.Burst();
    }

    public void Clear() {
        foreach (var e in _effects)
            e.Clear();
    }
}
