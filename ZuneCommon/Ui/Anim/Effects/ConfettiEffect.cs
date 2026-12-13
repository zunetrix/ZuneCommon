using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;

namespace ZuneCommon.Ui.Anim;

/// <summary>
/// Paper confetti: each piece is one quad that spins and "flips" (its width follows a cosine, which reads
/// as a 3D tumble and shades the colour). A negative <see cref="Gravity"/> makes it fall upwards.
/// </summary>
public sealed class ConfettiEffect : ParticleEffect<ConfettiEffect.Piece> {
    public struct Piece {
        public Vector2 Pos;
        public Vector2 Vel;
        public float Rotation;
        public float Spin;
        public float Flip;
        public float FlipSpeed;
        public float Phase;
        public Vector2 HalfSize;
        public uint Color;
    }

    private float _spawnAcc;

    public ConfettiEffect(uint[] palette, int maxParticles = 140) : base("Confetti", maxParticles) {
        Palette = palette;
    }

    public uint[] Palette { get; }
    public float SpawnRate = 18f;
    /// <summary>Terminal fall speed (px/s); negative rises.</summary>
    public float Gravity = 60f;
    public float Alpha = 0.95f;

    private bool Rising => Gravity < 0f;

    public override void Burst() {
        // A cannon from both bottom corners (or top corners when rising).
        var y = Rising ? -4f : Size.Y + 4f;
        for (var side = 0; side < 2; side++) {
            for (var i = 0; i < 30; i++) {
                var angle = (side == 0 ? -MathF.PI / 3f : -MathF.PI * 2f / 3f) + Fx.Range(-0.35f, 0.35f);
                var speed = Fx.Range(260f, 420f) * Scale;
                var vel = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * speed;
                if (Rising)
                    vel.Y = -vel.Y;
                Spawn(new Vector2(side == 0 ? 0f : Size.X, y), vel);
            }
        }
    }

    protected override void OnUpdate(float dt) {
        var spawns = Spawns(ref _spawnAcc, SpawnRate, dt);
        for (var i = 0; i < spawns; i++) {
            var y = Rising ? Size.Y + 8f * Scale : -8f * Scale;
            Spawn(new Vector2(Fx.Range(0f, Size.X), y), new Vector2(Fx.Range(-20f, 20f), Gravity * Fx.Range(0.6f, 1f)) * Scale);
        }

        var terminal = Gravity * Scale;
        for (var i = Pool.Count - 1; i >= 0; i--) {
            ref var p = ref Pool[i];

            // Ease the velocity towards the terminal fall (air drag) with a flutter sideways.
            var k = 1f - MathF.Exp(-2.2f * dt);
            p.Vel.Y += (terminal - p.Vel.Y) * k;
            p.Vel.X += (MathF.Sin(Time * 2f + p.Phase) * 25f * Scale - p.Vel.X) * k;
            p.Pos += p.Vel * dt;
            p.Rotation += p.Spin * dt;
            p.Flip += p.FlipSpeed * dt;

            var margin = 24f * Scale;
            if (p.Pos.Y > Size.Y + margin * 2f || p.Pos.Y < -margin * 2f || p.Pos.X < -margin * 4f || p.Pos.X > Size.X + margin * 4f)
                Pool.RemoveAt(i);
        }
    }

    private void Spawn(Vector2 pos, Vector2 vel) {
        TrySpawn(new Piece {
            Pos = pos,
            Vel = vel,
            Rotation = Fx.Range(0f, MathF.Tau),
            Spin = Fx.Range(-4f, 4f),
            Flip = Fx.Range(0f, MathF.Tau),
            FlipSpeed = Fx.Range(4f, 9f),
            Phase = Fx.Range(0f, MathF.Tau),
            HalfSize = new Vector2(Fx.Range(2.5f, 4f), Fx.Range(1.2f, 2f)) * Scale,
            Color = Fx.Pick(Palette),
        });
    }

    public override void DrawShapes(ImDrawListPtr dl, Vector2 origin) {
        for (var i = 0; i < Pool.Count; i++) {
            ref var p = ref Pool[i];
            var flip = MathF.Cos(p.Flip);
            // The back side is darker: shade by how edge-on the piece is.
            var shade = 0.55f + 0.45f * MathF.Abs(flip);
            var color = Fx.WithAlpha(Fx.Lerp(0, p.Color, shade), Alpha);

            var (sin, cos) = MathF.SinCos(p.Rotation);
            var hx = Fx.Rotate(new Vector2(p.HalfSize.X * MathF.Max(0.15f, MathF.Abs(flip)), 0f), sin, cos);
            var hy = Fx.Rotate(new Vector2(0f, p.HalfSize.Y), sin, cos);
            var c = origin + p.Pos;
            dl.AddQuadFilled(c - hx - hy, c + hx - hy, c + hx + hy, c - hx + hy, color);
        }
    }
}
