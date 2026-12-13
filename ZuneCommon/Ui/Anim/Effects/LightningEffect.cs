using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;

namespace ZuneCommon.Ui.Anim;

/// <summary>
/// Now and then a jagged bolt with a double flicker of the whole area. Nothing is drawn between strikes.
/// The bolt is about ten line segments, regenerated per strike.
/// </summary>
public sealed class LightningEffect : ParticleEffectBase {
    private const int Segments = 10;
    private const float StrikeLife = 0.45f;

    private readonly Vector2[] _bolt = new Vector2[Segments + 1];
    private float _next = 3f;
    private float _age = StrikeLife;

    public LightningEffect(uint color) : base("Lightning") {
        Color = color;
    }

    public uint Color;
    public float IntervalMin = 7f;
    public float IntervalMax = 15f;
    public float FlashAlpha = 0.22f;

    public override int Count => _age < StrikeLife ? 1 : 0;

    public override void Burst() => Strike();

    public override void Clear() {
        _next = 3f;
        _age = StrikeLife;
        base.Clear();
    }

    protected override void OnUpdate(float dt) {
        _age += dt;
        _next -= dt * Math.Max(0.1f, Intensity);
        if (_next <= 0f)
            Strike();
    }

    private void Strike() {
        _next = Fx.Range(IntervalMin, IntervalMax);
        _age = 0f;

        var x = Size.X * Fx.Range(0.15f, 0.85f);
        var bottom = Size.Y * Fx.Range(0.4f, 0.7f);
        for (var i = 0; i <= Segments; i++) {
            var t = (float)i / Segments;
            x += Fx.Range(-1f, 1f) * 22f * Scale;
            _bolt[i] = new Vector2(x, t * bottom);
        }
    }

    /// <summary>Two flickers: a strong one, a gap, a weaker one.</summary>
    private float Flicker() {
        var t = _age;
        if (t < 0.08f)
            return 1f;
        if (t < 0.15f)
            return 0.15f;
        if (t < 0.24f)
            return 0.7f;
        return Math.Max(0f, 0.7f * (1f - (t - 0.24f) / (StrikeLife - 0.24f)));
    }

    public override void DrawShapes(ImDrawListPtr dl, Vector2 origin) {
        if (_age >= StrikeLife)
            return;

        var f = Flicker();
        dl.AddRectFilled(origin, origin + Size, Fx.WithAlpha(Color, FlashAlpha * f));

        var glow = Fx.WithAlpha(Color, 0.35f * f);
        var core = Fx.WithAlpha(Fx.Hex(0xFFFFFF), 0.95f * f);
        for (var i = 0; i < Segments; i++) {
            var a = origin + _bolt[i];
            var b = origin + _bolt[i + 1];
            dl.AddLine(a, b, glow, 6f * Scale);
            dl.AddLine(a, b, core, 1.6f * Scale);
        }
    }
}
