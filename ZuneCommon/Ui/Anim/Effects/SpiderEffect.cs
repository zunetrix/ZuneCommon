using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace ZuneCommon.Ui.Anim;

/// <summary>A few spiders drop on a thread from the top edge, bob for a while and climb back up.</summary>
public sealed class SpiderEffect : ParticleEffect<SpiderEffect.Spider> {
    public struct Spider {
        public float X;
        public float Y;
        public float TargetY;
        public float Hang;
        public float Phase;
        public float Size;
        public bool Climbing;
    }

    private float _spawnAcc;

    public SpiderEffect(uint color, int maxSpiders = 3) : base("Spiders", maxSpiders) {
        Color = color;
    }

    public uint Color;
    public float SpawnRate = 0.12f;
    public float Speed = 70f;

    public override void Burst() => Spawn();

    protected override void OnUpdate(float dt) {
        if (Spawns(ref _spawnAcc, SpawnRate, dt) > 0)
            Spawn();

        for (var i = Pool.Count - 1; i >= 0; i--) {
            ref var s = ref Pool[i];
            if (s.Climbing) {
                s.Y -= Speed * 0.6f * Scale * dt;
                if (s.Y < -s.Size)
                    Pool.RemoveAt(i);
            } else if (s.Y < s.TargetY) {
                s.Y = Math.Min(s.TargetY, s.Y + Speed * Scale * dt);
            } else {
                s.Hang -= dt;
                if (s.Hang <= 0f)
                    s.Climbing = true;
            }
        }
    }

    private void Spawn() {
        TrySpawn(new Spider {
            X = Size.X * Fx.Range(0.08f, 0.92f),
            Y = -10f * Scale,
            TargetY = Size.Y * Fx.Range(0.12f, 0.4f),
            Hang = Fx.Range(3f, 7f),
            Phase = Fx.Range(0f, MathF.Tau),
            Size = Fx.Range(13f, 18f) * Scale,
        });
    }

    private Vector2 BodyPos(in Spider s, Vector2 origin) {
        // A small bounce on the thread while hanging.
        var bob = s.Y >= s.TargetY && !s.Climbing ? MathF.Sin(Time * 2.4f + s.Phase) * 4f * Scale : 0f;
        return origin + new Vector2(s.X, s.Y + bob);
    }

    public override void DrawShapes(ImDrawListPtr dl, Vector2 origin) {
        var thread = Fx.WithAlpha(Fx.Hex(0xDDDDDD), 0.45f);
        for (var i = 0; i < Pool.Count; i++) {
            ref var s = ref Pool[i];
            var body = BodyPos(s, origin);
            dl.AddLine(new Vector2(body.X, origin.Y), body - new Vector2(0f, s.Size * 0.4f), thread, 1f);
        }
    }

    public override void DrawGlyphs(ImDrawListPtr dl, Vector2 origin, ImFontPtr iconFont) {
        for (var i = 0; i < Pool.Count; i++) {
            ref var s = ref Pool[i];
            var sway = MathF.Sin(Time * 1.3f + s.Phase) * 0.15f;
            GlyphRenderer.Draw(dl, iconFont, FontAwesomeIcon.Spider, BodyPos(s, origin), s.Size, Fx.WithAlpha(Color, 0.95f), sway);
        }
    }
}
