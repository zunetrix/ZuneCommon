using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace ZuneCommon.Ui.Anim;

/// <summary>A glyph placed at a fixed spot of the area, as a fraction of its size (0,0 top-left, 1,1 bottom-right).</summary>
/// <param name="Anchor">Where the glyph's centre goes, as a fraction of the area.</param>
/// <param name="Size">Font size in unscaled pixels.</param>
/// <param name="Delay">Seconds before it fades in.</param>
public readonly record struct DecorGlyph(FontAwesomeIcon Icon, Vector2 Anchor, float Size, uint Color, float Delay = 0f);

/// <summary>
/// Scenery: a few fixed glyphs (snowmen and trees on the snow, a moon, a cat...) that fade in, sway
/// gently around their base and can glow. A glyph anchored at the bottom edge sits on it.
/// </summary>
public sealed class DecorGlyphEffect : ParticleEffectBase {
    private readonly DecorGlyph[] _items;

    public DecorGlyphEffect(string name, params DecorGlyph[] items) : base(name) {
        _items = items;
    }

    /// <summary>Sway in radians around the glyph's base.</summary>
    public float Sway = 0.04f;
    public float SwaySpeed = 0.8f;
    public float Glow;
    public float Alpha = 0.95f;
    public float FadeIn = 2f;

    public override int Count => _items.Length;

    protected override void OnUpdate(float dt) { }

    private float AlphaOf(in DecorGlyph d) => Alpha * Math.Clamp((Time - d.Delay) / Math.Max(0.01f, FadeIn), 0f, 1f);

    /// <summary>Centre of the glyph: anchored at the bottom edge it is raised to sit on it.</summary>
    private Vector2 CenterOf(in DecorGlyph d, Vector2 origin) {
        var size = d.Size * Scale;
        var c = origin + d.Anchor * Size;
        if (d.Anchor.Y >= 0.999f)
            c.Y -= size * 0.5f;
        return c;
    }

    public override void DrawShapes(ImDrawListPtr dl, Vector2 origin) {
        if (Glow <= 0f)
            return;

        foreach (ref readonly var d in _items.AsSpan()) {
            var a = AlphaOf(d) * Glow;
            if (a > 0.01f)
                dl.AddCircleFilled(CenterOf(d, origin), d.Size * Scale * 0.9f, Fx.WithAlpha(d.Color, a * 0.5f), 24);
        }
    }

    public override void DrawGlyphs(ImDrawListPtr dl, Vector2 origin, ImFontPtr iconFont) {
        for (var i = 0; i < _items.Length; i++) {
            ref readonly var d = ref _items[i];
            var a = AlphaOf(d);
            if (a <= 0f)
                continue;

            var size = d.Size * Scale;
            var center = CenterOf(d, origin);
            var start = dl.VtxBuffer.Size;
            GlyphRenderer.Draw(dl, iconFont, d.Icon, center, size, Fx.WithAlpha(d.Color, a));

            // Rotate around the base, not the centre, so it rocks instead of spinning.
            var angle = MathF.Sin(Time * SwaySpeed + i * 1.9f) * Sway;
            if (angle != 0f)
                GlyphRenderer.Transform(dl, start, center + new Vector2(0f, size * 0.5f), angle);
        }
    }
}
