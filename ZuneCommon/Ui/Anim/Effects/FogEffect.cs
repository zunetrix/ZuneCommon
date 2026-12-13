using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;

namespace ZuneCommon.Ui.Anim;

/// <summary>Low fog: a dozen large, very faint puffs drifting sideways near the bottom and wrapping around.</summary>
public sealed class FogEffect : ParticleEffect<FogEffect.Puff> {
    public struct Puff {
        public Vector2 Pos;
        public float Speed;
        public float Radius;
        public float Phase;
    }

    public FogEffect(uint color, int puffs = 12) : base("Fog", puffs) {
        Color = color;
    }

    public uint Color;
    public float Alpha = 0.07f;
    /// <summary>Fog keeps to this fraction of the height, from the bottom.</summary>
    public float Band = 0.4f;

    protected override bool RestartOnResize => true;

    protected override void OnStart() {
        for (var i = 0; i < Limit; i++) {
            TrySpawn(new Puff {
                Pos = new Vector2(Fx.Range(0f, Size.X), Size.Y * (1f - Fx.Range(0f, Band))),
                Speed = Fx.Range(6f, 18f) * (Fx.Chance(0.5f) ? 1f : -1f) * Scale,
                Radius = Fx.Range(70f, 130f) * Scale,
                Phase = Fx.Range(0f, MathF.Tau),
            });
        }
    }

    protected override void OnUpdate(float dt) {
        for (var i = 0; i < Pool.Count; i++) {
            ref var p = ref Pool[i];
            p.Pos.X += p.Speed * dt;
            var span = Size.X + p.Radius * 2f;
            if (p.Pos.X > Size.X + p.Radius)
                p.Pos.X -= span;
            else if (p.Pos.X < -p.Radius)
                p.Pos.X += span;
        }
    }

    public override void DrawShapes(ImDrawListPtr dl, Vector2 origin) {
        for (var i = 0; i < Pool.Count; i++) {
            ref var p = ref Pool[i];
            var a = Alpha * (0.6f + 0.4f * MathF.Sin(Time * 0.4f + p.Phase));
            dl.AddCircleFilled(origin + p.Pos, p.Radius, Fx.WithAlpha(Color, a), 24);
        }
    }
}
