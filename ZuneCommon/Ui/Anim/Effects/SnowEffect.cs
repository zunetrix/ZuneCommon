using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace ZuneCommon.Ui.Anim;

/// <summary>
/// Snow in three depth layers (far = small, slow, faint). A few near flakes are FontAwesome
/// snowflakes that spin; the rest are dots (tiny ones as quads, which are cheaper than circles).
/// </summary>
public sealed class SnowEffect : ParticleEffect<SnowEffect.Flake> {
    public struct Flake {
        public Vector2 Pos;
        public float Fall;
        public float Drift;
        public float SwayAmp;
        public float SwayFreq;
        public float Phase;
        public float Size;
        public float Alpha;
        public float Rotation;
        public float Spin;
        public byte Layer;
        public bool Glyph;
    }

    private static readonly float[] LayerSpeed = [0.45f, 0.7f, 1f];
    private static readonly float[] LayerAlpha = [0.35f, 0.6f, 0.9f];
    private static readonly float[] LayerSizeMin = [1f, 1.8f, 2.6f];
    private static readonly float[] LayerSizeMax = [1.6f, 2.6f, 3.8f];

    private float _spawnAcc;

    public SnowEffect(int maxParticles = 220) : base("Snow", maxParticles) { }

    public float SpawnRate = 40f;
    public float FallSpeed = 55f;
    public float Wind = 6f;
    public float GlyphChance = 0.12f;
    public uint Color = Fx.Hex(0xFFFFFF);
    public uint GlyphColor = Fx.Hex(0xDDF1FF);

    protected override void OnStart() {
        // Pre-fill about two thirds of the cap at random heights.
        var n = Limit * 2 / 3;
        for (var i = 0; i < n; i++)
            Spawn(Fx.Range(-10f, Size.Y));
    }

    protected override void OnUpdate(float dt) {
        var spawns = Spawns(ref _spawnAcc, SpawnRate, dt);
        for (var i = 0; i < spawns; i++)
            Spawn(-12f * Scale);

        for (var i = Pool.Count - 1; i >= 0; i--) {
            ref var p = ref Pool[i];

            var sway = MathF.Sin(Time * p.SwayFreq + p.Phase) * p.SwayAmp;
            p.Pos.X += (p.Drift + Wind * Scale + sway) * dt;
            p.Pos.Y += p.Fall * dt;
            p.Rotation += p.Spin * dt;

            // Wrap sideways so wind never empties a border.
            if (p.Pos.X < -20f)
                p.Pos.X += Size.X + 40f;
            else if (p.Pos.X > Size.X + 20f)
                p.Pos.X -= Size.X + 40f;

            if (p.Pos.Y > Size.Y + 20f * Scale)
                Pool.RemoveAt(i);
        }
    }

    private void Spawn(float y) {
        var layer = (byte)(Fx.Rand01() < 0.4f ? 0 : Fx.Rand01() < 0.6f ? 1 : 2);
        var glyph = layer == 2 && Fx.Chance(GlyphChance);
        var speed = LayerSpeed[layer];

        TrySpawn(new Flake {
            Pos = new Vector2(Fx.Range(0f, Size.X), y),
            Fall = FallSpeed * Scale * speed * Fx.Range(0.8f, 1.2f),
            Drift = Fx.Range(-6f, 6f) * Scale,
            SwayAmp = Fx.Range(6f, 22f) * Scale * speed,
            SwayFreq = Fx.Range(0.6f, 1.6f),
            Phase = Fx.Range(0f, MathF.Tau),
            Size = glyph ? Fx.Range(10f, 17f) * Scale : Fx.Range(LayerSizeMin[layer], LayerSizeMax[layer]) * Scale,
            Alpha = LayerAlpha[layer] * Fx.Range(0.85f, 1f),
            Rotation = Fx.Range(0f, MathF.Tau),
            Spin = Fx.Range(-1.2f, 1.2f),
            Layer = layer,
            Glyph = glyph,
        });
    }

    public override void DrawShapes(ImDrawListPtr dl, Vector2 origin) {
        // Far to near, so near flakes blend over far ones.
        for (byte layer = 0; layer < 3; layer++) {
            for (var i = 0; i < Pool.Count; i++) {
                ref var p = ref Pool[i];
                if (p.Layer != layer || p.Glyph)
                    continue;

                var c = Fx.WithAlpha(Color, p.Alpha);
                var pos = origin + p.Pos;
                if (p.Size < 2.2f) {
                    var h = new Vector2(p.Size * 0.5f);
                    dl.AddRectFilled(pos - h, pos + h, c);
                } else {
                    dl.AddCircleFilled(pos, p.Size * 0.5f, c, 6);
                }
            }
        }
    }

    public override void DrawGlyphs(ImDrawListPtr dl, Vector2 origin, ImFontPtr iconFont) {
        for (var i = 0; i < Pool.Count; i++) {
            ref var p = ref Pool[i];
            if (p.Glyph)
                GlyphRenderer.Draw(dl, iconFont, FontAwesomeIcon.Snowflake, origin + p.Pos, p.Size, Fx.WithAlpha(GlyphColor, p.Alpha), p.Rotation);
        }
    }
}
