using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;

namespace ZuneCommon.Ui.Anim;

/// <summary>Fixed tiny stars in the upper part of the area that twinkle; a few bigger ones get a cross glint.</summary>
public sealed class StarfieldEffect : ParticleEffect<StarfieldEffect.Star> {
    public struct Star {
        public Vector2 Pos;
        public float Size;
        public float Speed;
        public float Phase;
        public bool Glint;
    }

    public StarfieldEffect(uint color, int stars = 45) : base("Stars", stars) {
        Color = color;
    }

    public uint Color;
    public float Alpha = 0.8f;
    /// <summary>Stars keep to this fraction of the height, from the top.</summary>
    public float Band = 0.55f;

    protected override void OnStart() {
        for (var i = 0; i < Limit; i++) {
            TrySpawn(new Star {
                Pos = new Vector2(Fx.Range(0f, Size.X), Size.Y * Band * Fx.Rand01() * Fx.Rand01() + 2f),
                Size = Fx.Range(1f, 2f) * Scale,
                Speed = Fx.Range(1.5f, 4f),
                Phase = Fx.Range(0f, MathF.Tau),
                Glint = Fx.Chance(0.12f),
            });
        }
    }

    protected override bool RestartOnResize => true;

    protected override void OnUpdate(float dt) { }

    public override void DrawShapes(ImDrawListPtr dl, Vector2 origin) {
        for (var i = 0; i < Pool.Count; i++) {
            ref var s = ref Pool[i];
            var tw = 0.5f + 0.5f * MathF.Sin(Time * s.Speed + s.Phase);
            var a = Alpha * (0.25f + 0.75f * tw * tw);
            var c = Fx.WithAlpha(Color, a);
            var p = origin + s.Pos;
            var h = new Vector2(s.Size * 0.5f);
            dl.AddRectFilled(p - h, p + h, c);

            if (s.Glint && tw > 0.7f) {
                var len = s.Size * 3.5f * tw;
                var gc = Fx.WithAlpha(Color, a * 0.6f);
                dl.AddLine(p - new Vector2(len, 0f), p + new Vector2(len, 0f), gc, 1f);
                dl.AddLine(p - new Vector2(0f, len), p + new Vector2(0f, len), gc, 1f);
            }
        }
    }
}
