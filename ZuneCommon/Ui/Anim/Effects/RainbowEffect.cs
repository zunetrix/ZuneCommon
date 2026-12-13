using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;

namespace ZuneCommon.Ui.Anim;

/// <summary>A rainbow arc that draws itself from left to right when the theme starts, then shimmers softly.</summary>
public sealed class RainbowEffect : ParticleEffectBase {
    public static readonly uint[] PrideColors =
        [Fx.Hex(0xE40303), Fx.Hex(0xFF8C00), Fx.Hex(0xFFED00), Fx.Hex(0x008026), Fx.Hex(0x24408E), Fx.Hex(0x732982)];

    public RainbowEffect(uint[]? bands = null) : base("Rainbow") {
        Bands = bands ?? PrideColors;
    }

    public uint[] Bands { get; }
    /// <summary>Centre of the arc as a fraction of the area (below the bottom edge for a low arc).</summary>
    public Vector2 Center = new(0.5f, 1.1f);
    /// <summary>Outer radius as a fraction of the area width.</summary>
    public float Radius = 0.45f;
    public float BandWidth = 7f;
    public float Alpha = 0.35f;
    public float GrowTime = 2.5f;

    public override int Count => 0;

    protected override void OnUpdate(float dt) { }

    public override void DrawShapes(ImDrawListPtr dl, Vector2 origin) {
        var t = Math.Clamp(Time / GrowTime, 0f, 1f);
        t = 1f - (1f - t) * (1f - t);
        if (t <= 0f)
            return;

        var c = origin + Center * Size;
        var outer = Radius * Size.X;
        var w = BandWidth * Scale;
        var from = MathF.PI;
        var to = MathF.PI + MathF.PI * t;

        for (var i = 0; i < Bands.Length; i++) {
            var r = outer - (i + 0.5f) * w;
            if (r <= w)
                break;
            var a = Alpha * (0.85f + 0.15f * MathF.Sin(Time * 1.2f + i * 0.8f));
            dl.PathArcTo(c, r, from, to, 48);
            dl.PathStroke(Fx.WithAlpha(Bands[i], a), ImDrawFlags.None, w);
        }
    }
}
