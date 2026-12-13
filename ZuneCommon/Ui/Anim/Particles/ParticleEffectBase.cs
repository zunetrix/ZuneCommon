using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;

namespace ZuneCommon.Ui.Anim;

public abstract class ParticleEffectBase : IParticleEffect {
    /// <summary>A hitch (loading screen, alt-tab) is simulated as at most this many seconds.</summary>
    public const float MaxDeltaTime = 0.1f;

    /// <summary>Spawns past this in one frame are dropped instead of arriving as a burst.</summary>
    public const int MaxSpawnsPerFrame = 12;

    /// <summary>Intensity goes up to 2, so pools hold twice <see cref="ParticleEffect{T}.MaxParticles"/>.</summary>
    public const float MaxIntensity = 2f;

    private bool _enabled = true;
    private bool _started;
    private Vector2 _startSize;

    protected ParticleEffectBase(string name) {
        Name = name;
    }

    public string Name { get; }

    public bool Enabled {
        get => _enabled;
        set {
            if (_enabled == value)
                return;
            _enabled = value;
            if (!value)
                Clear();
        }
    }

    public abstract int Count { get; }

    /// <summary>True for effects placed once in <see cref="OnStart"/> that must be re-placed after a resize.</summary>
    protected virtual bool RestartOnResize => false;

    /// <summary>Seconds since the effect started.</summary>
    protected float Time { get; private set; }
    protected Vector2 Size { get; private set; }
    protected float Intensity { get; private set; } = 1f;
    protected float Scale { get; private set; } = 1f;

    public void Update(float dt, in FxContext ctx) {
        if (!_enabled || ctx.Size.X < 2f || ctx.Size.Y < 2f)
            return;

        dt = Math.Clamp(dt, 0f, MaxDeltaTime);
        Time += dt;
        Size = ctx.Size;
        Intensity = ctx.Intensity;
        Scale = ctx.Scale;

        // Effects laid out once (stars, fog, ground) start over when the area changes a lot.
        if (_started && RestartOnResize && (MathF.Abs(ctx.Size.X - _startSize.X) > _startSize.X * 0.2f || MathF.Abs(ctx.Size.Y - _startSize.Y) > _startSize.Y * 0.2f))
            Clear();

        if (!_started) {
            _started = true;
            _startSize = ctx.Size;
            OnStart();
        }

        OnUpdate(dt);
    }

    public virtual void DrawShapes(ImDrawListPtr dl, Vector2 origin) { }
    public virtual void DrawGlyphs(ImDrawListPtr dl, Vector2 origin, ImFontPtr iconFont) { }
    public virtual void Burst() { }

    public virtual void Clear() {
        Time = 0f;
        _started = false;
    }

    /// <summary>First frame with a known size: pre-fill so the area is not empty when the theme starts.</summary>
    protected virtual void OnStart() { }

    protected abstract void OnUpdate(float dt);

    /// <summary>How many to spawn this frame for <paramref name="perSecond"/> (scaled by intensity).</summary>
    protected int Spawns(ref float accumulator, float perSecond, float dt) {
        accumulator += perSecond * Intensity * dt;
        var n = (int)accumulator;
        accumulator -= n;
        return Math.Min(n, MaxSpawnsPerFrame);
    }
}

/// <summary>An effect whose particles live in one <see cref="ParticlePool{T}"/>.</summary>
public abstract class ParticleEffect<T> : ParticleEffectBase where T : struct {
    protected ParticleEffect(string name, int maxParticles) : base(name) {
        MaxParticles = maxParticles;
        Pool = new ParticlePool<T>((int)(maxParticles * MaxIntensity));
    }

    protected ParticlePool<T> Pool { get; }

    /// <summary>Cap at intensity 1; the live cap scales with intensity.</summary>
    public int MaxParticles { get; }

    public override int Count => Pool.Count;

    protected int Limit => Math.Max(1, (int)(MaxParticles * Intensity));

    protected bool TrySpawn(in T particle) => Pool.TryAdd(particle, Limit);

    public override void Clear() {
        Pool.Clear();
        base.Clear();
    }
}
