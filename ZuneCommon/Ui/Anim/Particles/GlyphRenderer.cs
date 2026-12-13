using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace ZuneCommon.Ui.Anim;

/// <summary>
/// Draws FontAwesome glyphs as particles: one textured quad per glyph, cheaper than a filled circle.
/// Call only while the icon font is pushed (the scene does it for the glyph pass).
/// </summary>
public static class GlyphRenderer {
    private readonly struct GlyphInfo(byte[] utf8, Vector2 sizePerPx) {
        public readonly byte[] Utf8 = utf8;
        public readonly Vector2 SizePerPx = sizePerPx;
    }

    private static readonly Dictionary<FontAwesomeIcon, GlyphInfo> Cache = new();

    /// <summary>Draws <paramref name="icon"/> centred on <paramref name="center"/> at font size <paramref name="size"/>.</summary>
    public static void Draw(ImDrawListPtr dl, ImFontPtr font, FontAwesomeIcon icon, Vector2 center, float size, uint color,
        float rotation = 0f, bool flipX = false) {
        if ((color & 0xFF000000) == 0 || size < 1f)
            return;

        var info = Get(icon);
        var start = dl.VtxBuffer.Size;
        dl.AddText(font, size, center - info.SizePerPx * (size * 0.5f), color, info.Utf8, 0f);

        if (rotation != 0f || flipX)
            Transform(dl, start, center, rotation, flipX);
    }

    /// <summary>Rotates (and mirrors) the vertices added since <paramref name="start"/> around <paramref name="center"/>.</summary>
    public static unsafe void Transform(ImDrawListPtr dl, int start, Vector2 center, float rotation, bool flipX = false) {
        ref var buffer = ref dl.VtxBuffer;
        var data = buffer.Data;
        var (sin, cos) = MathF.SinCos(rotation);

        for (var i = start; i < buffer.Size; i++) {
            var p = data[i].Pos - center;
            if (flipX)
                p.X = -p.X;
            data[i].Pos = center + Fx.Rotate(p, sin, cos);
        }
    }

    private static GlyphInfo Get(FontAwesomeIcon icon) {
        if (Cache.TryGetValue(icon, out var info))
            return info;

        var text = icon.ToIconString();
        var fontSize = Math.Max(1f, ImGui.GetFontSize());
        info = new GlyphInfo(Encoding.UTF8.GetBytes(text), ImGui.CalcTextSize(text) / fontSize);
        Cache[icon] = info;
        return info;
    }
}
