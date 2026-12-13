using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace ZuneCommon.Ui.Anim;

public enum GlyphMotion {
    /// <summary>Spawn above the area and fall.</summary>
    Fall,
    /// <summary>Spawn below the area and rise.</summary>
    Rise,
    /// <summary>Spawn on the left or right edge and cross the area.</summary>
    Cross,
}

/// <summary>
/// FontAwesome glyphs that fall, rise or cross the area with sway, spin, pulse, flicker and an
/// optional soft glow. One class covers hearts, gifts, ghosts, crows, fish...
/// </summary>
public sealed class FloatingGlyphEffect : ParticleEffect<FloatingGlyphEffect.Item> {
    public struct Item {
        public Vector2 Pos;
        public Vector2 Vel;
        public float Age;
        public float Life;
        public float Size;
        public float Rotation;
        public float Spin;
        public float Phase;
        public float Depth;
        public uint Color;
        public byte Icon;
        public bool FacingRight;
    }

    private float _spawnAcc;

    public FloatingGlyphEffect(string name, FontAwesomeIcon[] icons, uint[] colors, int maxParticles = 30) : base(name, maxParticles) {
        Icons = icons;
        Colors = colors;
    }

    public FontAwesomeIcon[] Icons { get; }
    public uint[] Colors { get; }

    public GlyphMotion Motion = GlyphMotion.Fall;
    public float SpawnRate = 1f;
    public float SpeedMin = 30f;
    public float SpeedMax = 60f;
    public float SizeMin = 12f;
    public float SizeMax = 22f;
    public float SwayAmp = 18f;
    public float SwayFreq = 1.2f;
    /// <summary>Max spin in rad/s; 0 keeps glyphs upright (they still tilt with the sway when <see cref="Tilt"/> is set).</summary>
    public float SpinMax;
    public float Tilt;
    /// <summary>Scale pulse amount (0.15 = ±15%), e.g. a heartbeat.</summary>
    public float Pulse;
    public float PulseSpeed = 5f;
    /// <summary>Alpha flicker amount (0..1), e.g. ghosts phasing.</summary>
    public float Flicker;
    public float Alpha = 0.9f;
    public float Glow;
    /// <summary>For <see cref="GlyphMotion.Cross"/>: true when the glyph art faces left, so it is mirrored when moving right.</summary>
    public bool ArtFacesLeft;
    /// <summary>Crossing glyphs keep to this fraction of the height, from the top.</summary>
    public float CrossBand = 0.6f;
    /// <summary>How many to place on the first frame (fraction of the cap).</summary>
    public float Prefill = 0.3f;

    protected override void OnStart() {
        var n = (int)(Limit * Prefill);
        for (var i = 0; i < n; i++)
            Spawn(prefill: true);
    }

    protected override void OnUpdate(float dt) {
        var spawns = Spawns(ref _spawnAcc, SpawnRate, dt);
        for (var i = 0; i < spawns; i++)
            Spawn(prefill: false);

        var margin = SizeMax * Scale * 2f;
        for (var i = Pool.Count - 1; i >= 0; i--) {
            ref var p = ref Pool[i];
            p.Age += dt;
            p.Pos += p.Vel * dt;
            p.Rotation += p.Spin * dt;

            var outside = p.Pos.Y < -margin || p.Pos.Y > Size.Y + margin || p.Pos.X < -margin || p.Pos.X > Size.X + margin;
            if (p.Age >= p.Life || (outside && p.Age > 1f))
                Pool.RemoveAt(i);
        }
    }

    private void Spawn(bool prefill) {
        var speed = Fx.Range(SpeedMin, SpeedMax) * Scale;
        var size = Fx.Range(SizeMin, SizeMax) * Scale;
        var depth = (size / Scale - SizeMin) / Math.Max(1f, SizeMax - SizeMin); // bigger = nearer = brighter
        var pos = Vector2.Zero;
        var vel = Vector2.Zero;
        var right = false;

        switch (Motion) {
            case GlyphMotion.Fall:
                pos = new Vector2(Fx.Range(0f, Size.X), prefill ? Fx.Range(0f, Size.Y) : -size);
                vel = new Vector2(Fx.Range(-8f, 8f) * Scale, speed);
                break;
            case GlyphMotion.Rise:
                pos = new Vector2(Fx.Range(0f, Size.X), prefill ? Fx.Range(0f, Size.Y) : Size.Y + size);
                vel = new Vector2(Fx.Range(-8f, 8f) * Scale, -speed);
                break;
            case GlyphMotion.Cross:
                right = Fx.Chance(0.5f);
                pos = new Vector2(prefill ? Fx.Range(0f, Size.X) : right ? -size : Size.X + size, Fx.Range(0.05f, CrossBand) * Size.Y);
                vel = new Vector2(right ? speed : -speed, Fx.Range(-6f, 6f) * Scale);
                break;
        }

        // Long enough to cross the area plus margin.
        var distance = Motion == GlyphMotion.Cross ? Size.X : Size.Y;
        var life = (distance + size * 4f) / Math.Max(1f, speed) + 1f;

        TrySpawn(new Item {
            Pos = pos,
            Vel = vel,
            Age = prefill ? Fx.Range(0.5f, 1f) : 0f,
            Life = life,
            Size = size,
            Rotation = SpinMax > 0f ? Fx.Range(0f, MathF.Tau) : 0f,
            Spin = Fx.Range(-SpinMax, SpinMax),
            Phase = Fx.Range(0f, MathF.Tau),
            Depth = 0.55f + 0.45f * Math.Clamp(depth, 0f, 1f),
            Color = Fx.Pick(Colors),
            Icon = (byte)Random.Shared.Next(Icons.Length),
            FacingRight = right,
        });
    }

    private float AlphaOf(in Item p) {
        var a = Alpha * p.Depth * Fx.FadeInOut(p.Age, p.Life, 0.6f, 0.8f);
        if (Flicker > 0f)
            a *= 1f - Flicker * (0.5f + 0.5f * MathF.Sin(Time * 1.7f + p.Phase * 3f));
        return a;
    }

    private Vector2 PosOf(in Item p, Vector2 origin) {
        var sway = MathF.Sin(Time * SwayFreq + p.Phase) * SwayAmp * Scale;
        return Motion == GlyphMotion.Cross
            ? origin + p.Pos + new Vector2(0f, sway)
            : origin + p.Pos + new Vector2(sway, 0f);
    }

    public override void DrawShapes(ImDrawListPtr dl, Vector2 origin) {
        if (Glow <= 0f)
            return;

        for (var i = 0; i < Pool.Count; i++) {
            ref var p = ref Pool[i];
            var a = AlphaOf(p) * Glow;
            if (a > 0.01f)
                dl.AddCircleFilled(PosOf(p, origin), p.Size * 0.85f, Fx.WithAlpha(p.Color, a * 0.5f), 12);
        }
    }

    public override void DrawGlyphs(ImDrawListPtr dl, Vector2 origin, ImFontPtr iconFont) {
        for (var i = 0; i < Pool.Count; i++) {
            ref var p = ref Pool[i];
            var size = p.Size;
            if (Pulse > 0f) {
                // Two quick beats then a rest, like a heartbeat.
                var beat = MathF.Max(0f, MathF.Sin(Time * PulseSpeed + p.Phase));
                size *= 1f + Pulse * beat * beat * beat;
            }

            var rotation = p.Rotation;
            if (Tilt > 0f)
                rotation += MathF.Cos(Time * SwayFreq + p.Phase) * Tilt;

            var flip = Motion == GlyphMotion.Cross && p.FacingRight == ArtFacesLeft;
            GlyphRenderer.Draw(dl, iconFont, Icons[p.Icon], PosOf(p, origin), size, Fx.WithAlpha(p.Color, AlphaOf(p)), rotation, flip);
        }
    }
}
