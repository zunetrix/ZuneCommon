using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;

namespace ZuneCommon.Ui.Anim;

public enum FireworkShape {
    Sphere,
    Ring,
    /// <summary>Slow golden sparks with a long life that droop like willow branches.</summary>
    Willow,
    Heart,
}

/// <summary>
/// Rockets climb from the bottom and burst into sparks. Sparks are drawn as short streaks along their
/// velocity (no trail history), start white-hot and cool to their colour; each burst uses two palette colours.
/// A brief soft flash marks every burst.
/// </summary>
public sealed class FireworkEffect : ParticleEffect<FireworkEffect.Spark> {
    public struct Spark {
        public Vector2 Pos;
        public Vector2 Vel;
        public float Age;
        public float Life;
        public float Size;
        public float Drag;
        public float Phase;
        public uint Color;
        public bool Twinkle;
    }

    private struct Rocket {
        public Vector2 Pos;
        public Vector2 Vel;
        public float BurstY;
        public FireworkShape Shape;
    }

    private struct Flash {
        public Vector2 Pos;
        public float Age;
        public float Radius;
        public uint Color;
    }

    private const float Gravity = 90f;
    private const float FlashLife = 0.35f;
    private static readonly uint WhiteHot = Fx.Hex(0xFFF8E8);

    private readonly ParticlePool<Rocket> _rockets = new(8);
    private readonly ParticlePool<Flash> _flashes = new(8);
    private float _launchAcc;

    public FireworkEffect(uint[] palette, int maxParticles = 360) : base("Fireworks", maxParticles) {
        Palette = palette;
    }

    public uint[] Palette { get; }
    public FireworkShape[] Shapes = [FireworkShape.Sphere, FireworkShape.Sphere, FireworkShape.Ring, FireworkShape.Willow];
    public float LaunchRate = 0.9f;
    public int SparksPerBurst = 55;

    public override int Count => base.Count + _rockets.Count;

    public override void Burst() => Launch();

    public override void Clear() {
        _rockets.Clear();
        _flashes.Clear();
        base.Clear();
    }

    protected override void OnUpdate(float dt) {
        var launches = Spawns(ref _launchAcc, LaunchRate, dt);
        for (var i = 0; i < launches; i++)
            Launch();

        UpdateRockets(dt);
        UpdateSparks(dt);

        for (var i = _flashes.Count - 1; i >= 0; i--) {
            ref var f = ref _flashes[i];
            f.Age += dt;
            if (f.Age >= FlashLife)
                _flashes.RemoveAt(i);
        }
    }

    private void Launch() {
        if (Size.Y < 2f)
            return;

        var burstY = Size.Y * Fx.Range(0.15f, 0.45f);
        var rise = Size.Y - burstY;
        // v² = 2·g·h, so the rocket stalls at about the burst height (with a margin).
        var speed = MathF.Sqrt(2f * Gravity * Scale * rise) * 1.08f;

        _rockets.TryAdd(new Rocket {
            Pos = new Vector2(Size.X * Fx.Range(0.15f, 0.85f), Size.Y + 4f),
            Vel = new Vector2(Fx.Range(-18f, 18f) * Scale, -speed),
            BurstY = burstY,
            Shape = Fx.Pick(Shapes),
        });
    }

    private void UpdateRockets(float dt) {
        for (var i = _rockets.Count - 1; i >= 0; i--) {
            ref var r = ref _rockets[i];
            r.Vel.Y += Gravity * Scale * dt;
            r.Pos += r.Vel * dt;

            // Small fading trail sparks behind the rocket.
            if (Fx.Chance(0.6f))
                TrySpawn(new Spark {
                    Pos = r.Pos,
                    Vel = new Vector2(Fx.Range(-10f, 10f), Fx.Range(10f, 30f)) * Scale,
                    Life = Fx.Range(0.25f, 0.45f),
                    Size = 1.2f * Scale,
                    Drag = 2f,
                    Color = Fx.Hex(0xFFD27A),
                });

            if (r.Pos.Y <= r.BurstY || r.Vel.Y > -20f * Scale) {
                Explode(r.Pos, r.Shape);
                _rockets.RemoveAt(i);
            }
        }
    }

    private void Explode(Vector2 pos, FireworkShape shape) {
        var colorA = Fx.Pick(Palette);
        var colorB = Fx.Pick(Palette);
        var count = (int)(SparksPerBurst * Math.Clamp(Intensity, 0.4f, 1.5f));
        var baseSpeed = Fx.Range(90f, 130f) * Scale;

        _flashes.TryAdd(new Flash { Pos = pos, Radius = Fx.Range(40f, 60f) * Scale, Color = colorA });

        for (var i = 0; i < count; i++) {
            var angle = (float)i / count * MathF.Tau + Fx.Range(-0.05f, 0.05f);
            var dir = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            Vector2 vel;
            float life;
            float drag;
            var color = Fx.Chance(0.5f) ? colorA : colorB;

            switch (shape) {
                case FireworkShape.Ring:
                    vel = dir * baseSpeed * Fx.Range(0.95f, 1.05f);
                    life = Fx.Range(1.0f, 1.3f);
                    drag = 1.6f;
                    break;
                case FireworkShape.Willow:
                    vel = dir * baseSpeed * Fx.Range(0.3f, 0.8f);
                    life = Fx.Range(1.8f, 2.6f);
                    drag = 0.8f;
                    color = Fx.Hex(0xFFC857);
                    break;
                case FireworkShape.Heart: {
                    // Parametric heart, y flipped for screen space.
                    var t = angle;
                    var s = MathF.Sin(t);
                    var hx = 16f * s * s * s;
                    var hy = -(13f * MathF.Cos(t) - 5f * MathF.Cos(2f * t) - 2f * MathF.Cos(3f * t) - MathF.Cos(4f * t));
                    vel = new Vector2(hx, hy) / 16f * baseSpeed;
                    life = Fx.Range(1.1f, 1.4f);
                    drag = 1.8f;
                    break;
                }
                default:
                    vel = dir * baseSpeed * MathF.Sqrt(Fx.Rand01()) * 1.2f;
                    life = Fx.Range(0.9f, 1.4f);
                    drag = 1.4f;
                    break;
            }

            if (!TrySpawn(new Spark {
                Pos = pos,
                Vel = vel,
                Life = life,
                Size = Fx.Range(1.6f, 2.4f) * Scale,
                Drag = drag,
                Phase = Fx.Range(0f, MathF.Tau),
                Color = color,
                Twinkle = shape == FireworkShape.Willow || Fx.Chance(0.25f),
            }))
                break;
        }
    }

    private void UpdateSparks(float dt) {
        var gravity = Gravity * 0.55f * Scale;
        for (var i = Pool.Count - 1; i >= 0; i--) {
            ref var p = ref Pool[i];
            p.Age += dt;
            if (p.Age >= p.Life) {
                Pool.RemoveAt(i);
                continue;
            }

            p.Vel *= MathF.Exp(-p.Drag * dt);
            p.Vel.Y += gravity * dt;
            p.Pos += p.Vel * dt;
        }
    }

    public override void DrawShapes(ImDrawListPtr dl, Vector2 origin) {
        for (var i = 0; i < _flashes.Count; i++) {
            ref var f = ref _flashes[i];
            var t = f.Age / FlashLife;
            var a = (1f - t) * (1f - t) * 0.35f;
            dl.AddCircleFilled(origin + f.Pos, f.Radius * (0.6f + 0.4f * t), Fx.WithAlpha(f.Color, a), 20);
        }

        for (var i = 0; i < Pool.Count; i++) {
            ref var p = ref Pool[i];
            var t = p.Age / p.Life;
            var alpha = 1f - t * t;
            if (p.Twinkle && t > 0.5f && MathF.Sin(p.Age * 38f + p.Phase) < 0f)
                alpha *= 0.25f;

            var color = Fx.WithAlpha(Fx.Lerp(WhiteHot, p.Color, t * 6f), alpha);
            var pos = origin + p.Pos;
            var streak = p.Vel * 0.045f;

            if (streak.LengthSquared() > 4f)
                dl.AddLine(pos - streak, pos, color, p.Size);
            else {
                var h = new Vector2(p.Size * 0.5f);
                dl.AddRectFilled(pos - h, pos + h, color);
            }
        }

        for (var i = 0; i < _rockets.Count; i++) {
            ref var r = ref _rockets[i];
            var pos = origin + r.Pos;
            dl.AddLine(pos, pos - r.Vel * 0.04f, Fx.WithAlpha(Fx.Hex(0xFFE2A0), 0.8f), 2f * Scale);
            dl.AddCircleFilled(pos, 2f * Scale, Fx.WithAlpha(WhiteHot, 1f), 6);
        }
    }
}
