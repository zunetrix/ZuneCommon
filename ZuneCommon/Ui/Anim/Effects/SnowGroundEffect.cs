using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;

namespace ZuneCommon.Ui.Anim;

/// <summary>Snow piling up along the bottom edge: overlapping circles that grow to a soft, uneven bank.</summary>
public sealed class SnowGroundEffect : ParticleEffect<SnowGroundEffect.Mound> {
    public struct Mound {
        public float X;
        public float Radius;
        public float Delay;
    }

    public SnowGroundEffect(uint color) : base("Snow ground", 64) {
        Color = color;
    }

    public uint Color;
    public float Alpha = 0.85f;
    /// <summary>Seconds for the bank to reach full height.</summary>
    public float GrowTime = 25f;
    public float Height = 16f;

    protected override bool RestartOnResize => true;

    protected override void OnStart() {
        var step = 34f * Scale;
        var x = -step * 0.5f;
        while (x < Size.X + step && Pool.Count < Pool.Capacity) {
            Pool.TryAdd(new Mound {
                X = x,
                Radius = Fx.Range(0.9f, 1.6f) * Height * Scale,
                Delay = Fx.Range(0f, 0.35f),
            });
            x += step * Fx.Range(0.7f, 1.1f);
        }
    }

    protected override void OnUpdate(float dt) { }

    public override void DrawShapes(ImDrawListPtr dl, Vector2 origin) {
        var c = Fx.WithAlpha(Color, Alpha);
        var bottom = origin.Y + Size.Y;
        for (var i = 0; i < Pool.Count; i++) {
            ref var m = ref Pool[i];
            // Ease-out growth, each mound starting a little later.
            var t = Math.Clamp(Time / GrowTime - m.Delay, 0f, 1f);
            t = 1f - (1f - t) * (1f - t);
            var r = m.Radius * t;
            if (r < 1f)
                continue;
            dl.AddCircleFilled(new Vector2(origin.X + m.X, bottom + r * 0.45f), r, c, 20);
        }
    }
}
