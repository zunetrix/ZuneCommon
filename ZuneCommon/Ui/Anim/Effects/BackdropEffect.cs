using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;

namespace ZuneCommon.Ui.Anim;

/// <summary>
/// The theme's mood for a handful of quads: a vertical gradient tint and an optional vignette
/// (four edge gradients), both breathing slowly.
/// </summary>
public sealed class BackdropEffect : ParticleEffectBase {
    public BackdropEffect(uint top, uint bottom) : base("Backdrop") {
        Top = top;
        Bottom = bottom;
    }

    public uint Top;
    public uint Bottom;
    /// <summary>Alpha of the gradient at its strongest end.</summary>
    public float Alpha = 0.18f;
    public uint Vignette;
    public float VignetteAlpha;
    public float VignetteWidth = 0.22f;
    /// <summary>Breathing amount (0..1) and speed.</summary>
    public float Breath = 0.25f;
    public float BreathSpeed = 0.6f;

    public override int Count => 0;

    protected override void OnUpdate(float dt) { }

    public override void DrawShapes(ImDrawListPtr dl, Vector2 origin) {
        if (Size.X < 2f)
            return;

        var k = 1f - Breath * (0.5f + 0.5f * MathF.Sin(Time * BreathSpeed));
        var max = origin + Size;

        var top = Fx.WithAlpha(Top, Alpha * k);
        var bottom = Fx.WithAlpha(Bottom, Alpha * k);
        dl.AddRectFilledMultiColor(origin, max, top, top, bottom, bottom);

        if (VignetteAlpha <= 0f)
            return;

        var edge = Fx.WithAlpha(Vignette, VignetteAlpha * k);
        var clear = Fx.WithAlpha(Vignette, 0f);
        var w = Math.Min(Size.X, Size.Y) * VignetteWidth;
        // Order of corners: upper-left, upper-right, bottom-right, bottom-left.
        dl.AddRectFilledMultiColor(origin, new Vector2(max.X, origin.Y + w), edge, edge, clear, clear);
        dl.AddRectFilledMultiColor(new Vector2(origin.X, max.Y - w), max, clear, clear, edge, edge);
        dl.AddRectFilledMultiColor(origin, new Vector2(origin.X + w, max.Y), edge, clear, clear, edge);
        dl.AddRectFilledMultiColor(new Vector2(max.X - w, origin.Y), max, clear, edge, edge, clear);
    }
}
