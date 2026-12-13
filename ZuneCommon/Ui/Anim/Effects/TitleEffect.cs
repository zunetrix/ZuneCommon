using System;
using System.Numerics;
using System.Text;

using Dalamud.Bindings.ImGui;

namespace ZuneCommon.Ui.Anim;

public enum TitleStyle {
    /// <summary>Letters bob in a wave and the palette sweeps across them.</summary>
    Wave,
    /// <summary>A bright highlight sweeps across a steady palette gradient.</summary>
    Shimmer,
    /// <summary>Letters flicker like candlelight.</summary>
    Flicker,
    /// <summary>April Fools: letters jitter and the whole line flips upside down now and then.</summary>
    Prank,
}

/// <summary>
/// The theme greeting, one quad per letter in the default font, with a drop shadow.
/// Letter widths are measured once per font size.
/// </summary>
public sealed class TitleEffect : ParticleEffectBase {
    private readonly byte[][] _letters;
    private readonly string _text;
    private float[]? _widths;
    private float _measuredAt;

    public TitleEffect(string text, uint[] palette, TitleStyle style) : base("Title") {
        _text = text;
        Palette = palette;
        Style = style;
        _letters = new byte[text.Length][];
        for (var i = 0; i < text.Length; i++)
            _letters[i] = Encoding.UTF8.GetBytes(text[i].ToString());
    }

    public uint[] Palette { get; }
    public TitleStyle Style;
    /// <summary>Vertical centre as a fraction of the height.</summary>
    public float Y = 0.14f;
    public float FontScale = 1.5f;

    public override int Count => 0;

    protected override void OnUpdate(float dt) { }

    public override void DrawShapes(ImDrawListPtr dl, Vector2 origin) {
        var font = ImGui.GetFont();
        var size = ImGui.GetFontSize() * FontScale;
        var widths = Measure(size);

        var total = 0f;
        foreach (var w in widths)
            total += w;

        // Shrink to fit a narrow area (a sidebar), keeping a margin.
        var fit = Math.Min(1f, Size.X * 0.92f / Math.Max(1f, total));
        size *= fit;
        total *= fit;

        var center = origin + new Vector2(Size.X * 0.5f, Size.Y * Y);
        var x = center.X - total * 0.5f;
        var top = center.Y - size * 0.5f;
        var start = dl.VtxBuffer.Size;

        for (var i = 0; i < _letters.Length; i++) {
            var offset = Vector2.Zero;
            var color = LetterColor(i, out var alpha);

            switch (Style) {
                case TitleStyle.Wave:
                    offset.Y = MathF.Sin(Time * 3f - i * 0.45f) * size * 0.08f;
                    break;
                case TitleStyle.Prank:
                    // Each letter jumps to a new random-looking spot a few times per second.
                    var tick = MathF.Floor(Time * 6f);
                    offset = new Vector2(Hash(i, tick) - 0.5f, Hash(i + 31, tick) - 0.5f) * size * 0.12f;
                    break;
            }

            var pos = new Vector2(x, top) + offset;
            var c = Fx.WithAlpha(color, alpha);
            dl.AddText(font, size, pos + new Vector2(1.5f, 2f) * Scale, Fx.WithAlpha(0u, 0.55f * alpha), _letters[i], 0f);
            dl.AddText(font, size, pos, c, _letters[i], 0f);
            x += widths[i] * fit;
        }

        if (Style == TitleStyle.Prank) {
            var angle = PrankRotation();
            if (angle != 0f)
                GlyphRenderer.Transform(dl, start, center, angle);
        }
    }

    private uint LetterColor(int i, out float alpha) {
        alpha = 1f;
        var n = Palette.Length;
        switch (Style) {
            case TitleStyle.Shimmer: {
                var baseColor = Palette[i * n / Math.Max(1, _letters.Length)];
                // A highlight band moving left to right every 3 s.
                var band = (Time * 0.33f % 1.4f) * _letters.Length - i * 1f;
                var glow = MathF.Max(0f, 1f - MathF.Abs(band - _letters.Length * 0.2f) / 2.5f);
                return Fx.Lerp(baseColor, Fx.Hex(0xFFFFFF), glow * 0.8f);
            }
            case TitleStyle.Flicker: {
                alpha = 0.75f + 0.25f * MathF.Sin(Time * 9f + i * 1.7f) * MathF.Sin(Time * 2.3f + i);
                return Palette[i % n];
            }
            default: {
                var t = Time * 1.5f + i * 0.35f;
                var a = (int)MathF.Floor(t) % n;
                return Fx.Lerp(Palette[a], Palette[(a + 1) % n], t - MathF.Floor(t));
            }
        }
    }

    /// <summary>Every 8 s: flip over in 0.5 s, hold upside down for 2 s, flip back.</summary>
    private float PrankRotation() {
        var t = Time % 8f - 5f;
        if (t < 0f)
            return 0f;
        float k;
        if (t < 0.5f)
            k = t / 0.5f;
        else if (t < 2.5f)
            k = 1f;
        else if (t < 3f)
            k = 1f - (t - 2.5f) / 0.5f;
        else
            return 0f;
        k = k * k * (3f - 2f * k); // smoothstep
        return k * MathF.PI;
    }

    private static float Hash(int i, float tick) {
        var h = MathF.Sin(i * 12.9898f + tick * 78.233f) * 43758.547f;
        return h - MathF.Floor(h);
    }

    private float[] Measure(float size) {
        if (_widths != null && Math.Abs(_measuredAt - size) < 0.01f)
            return _widths;

        _measuredAt = size;
        _widths = new float[_letters.Length];
        var k = size / Math.Max(1f, ImGui.GetFontSize());
        for (var i = 0; i < _text.Length; i++)
            _widths[i] = ImGui.CalcTextSize(_text[i].ToString()).X * k;
        return _widths;
    }
}
