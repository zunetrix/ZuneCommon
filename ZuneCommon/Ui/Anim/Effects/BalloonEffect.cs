using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;

namespace ZuneCommon.Ui.Anim;

/// <summary>Party balloons rising with a sway: a circle, a shine, a knot and a string that trails behind.</summary>
public sealed class BalloonEffect : ParticleEffect<BalloonEffect.Balloon> {
    public struct Balloon {
        public Vector2 Pos;
        public float Speed;
        public float Radius;
        public float Phase;
        public uint Color;
    }

    private float _spawnAcc;

    public BalloonEffect(uint[] palette, int maxParticles = 14) : base("Balloons", maxParticles) {
        Palette = palette;
    }

    public uint[] Palette { get; }
    public float SpawnRate = 0.8f;
    public float Alpha = 0.9f;

    public override void Burst() {
        for (var i = 0; i < 6; i++)
            Spawn(Size.Y + Fx.Range(10f, 80f) * Scale);
    }

    protected override void OnStart() {
        for (var i = 0; i < Limit / 3; i++)
            Spawn(Fx.Range(Size.Y * 0.3f, Size.Y));
    }

    protected override void OnUpdate(float dt) {
        var spawns = Spawns(ref _spawnAcc, SpawnRate, dt);
        for (var i = 0; i < spawns; i++)
            Spawn(Size.Y + 30f * Scale);

        for (var i = Pool.Count - 1; i >= 0; i--) {
            ref var b = ref Pool[i];
            b.Pos.Y -= b.Speed * dt;
            if (b.Pos.Y < -b.Radius * 6f)
                Pool.RemoveAt(i);
        }
    }

    private void Spawn(float y) {
        TrySpawn(new Balloon {
            Pos = new Vector2(Fx.Range(0.05f, 0.95f) * Size.X, y),
            Speed = Fx.Range(35f, 60f) * Scale,
            Radius = Fx.Range(9f, 15f) * Scale,
            Phase = Fx.Range(0f, MathF.Tau),
            Color = Fx.Pick(Palette),
        });
    }

    public override void DrawShapes(ImDrawListPtr dl, Vector2 origin) {
        var stringColor = Fx.WithAlpha(Fx.Hex(0xDDDDDD), 0.5f);
        for (var i = 0; i < Pool.Count; i++) {
            ref var b = ref Pool[i];
            var sway = MathF.Sin(Time * 1.3f + b.Phase);
            var c = origin + b.Pos + new Vector2(sway * 12f * Scale, 0f);
            var r = b.Radius;

            // String: lags behind the sway, so it bends.
            var knot = c + new Vector2(0f, r * 1.1f);
            var mid = knot + new Vector2(-sway * 6f * Scale, r * 1.5f);
            var tail = knot + new Vector2(-sway * 2f * Scale, r * 3.2f);
            dl.AddBezierQuadratic(knot, mid, tail, stringColor, 1f, 8);

            // Slightly taller than wide: a circle stretched by its knot.
            dl.AddCircleFilled(c, r, Fx.WithAlpha(b.Color, Alpha), 16);
            dl.AddTriangleFilled(knot + new Vector2(-r * 0.2f, 0f), knot + new Vector2(r * 0.2f, 0f), c + new Vector2(0f, r * 0.85f), Fx.WithAlpha(b.Color, Alpha));
            dl.AddCircleFilled(c + new Vector2(-r * 0.35f, -r * 0.4f), r * 0.22f, Fx.WithAlpha(Fx.Hex(0xFFFFFF), 0.45f * Alpha), 8);
        }
    }
}
