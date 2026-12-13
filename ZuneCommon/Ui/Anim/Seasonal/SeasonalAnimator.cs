using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;

using ZuneCommon.Util;

namespace ZuneCommon.Ui.Anim;

/// <summary>
/// Runs today's seasonal theme for a host window. Call <see cref="Draw"/> before the area's content each
/// frame the area is visible; nothing runs while it is not drawn. Settings are read on every call, so a
/// change (also one synced from another client) applies on the next frame.
/// </summary>
public sealed class SeasonalAnimator {
    private const long FocusCheckMs = 500;

    private readonly Func<SeasonalAnimationSettings> _settings;
    private ThemeScene? _scene;
    private int _updatedFrame = -1;
    private long _focusCheckedAt;
    private bool _gameFocused = true;
    private AnimationTheme? _preview;
    private long _previewUntil;

    /// <param name="settings">Read on every call: return the live settings object of the configuration.</param>
    public SeasonalAnimator(Func<SeasonalAnimationSettings> settings) {
        _settings = settings;
    }

    /// <summary>Show the greeting title (off by default: it competes with the host's own text).</summary>
    public bool ShowTitle { get; set; }

    /// <summary>The theme being drawn, or null.</summary>
    public AnimationTheme? Current => _scene?.Theme;

    public AnimationTheme? Previewing => _preview != null && Environment.TickCount64 < _previewUntil ? _preview : null;

    /// <summary>Shows <paramref name="theme"/> for a while, whatever the date and settings.</summary>
    public void Preview(AnimationTheme theme, float seconds = 20f) {
        _preview = theme;
        _previewUntil = Environment.TickCount64 + (long)(seconds * 1000);
    }

    public void StopPreview() => _preview = null;

    /// <summary>Updates (once per frame) and draws the scene into the area, clipped to it.</summary>
    /// <param name="intersectClip">See <see cref="ThemeScene.Draw"/>: false to draw past the current child window.</param>
    public void Draw(Vector2 origin, Vector2 size, bool intersectClip = true) {
        if (size.X < 40f || size.Y < 40f)
            return;

        var settings = _settings();
        var theme = Previewing ?? (settings.Enabled ? settings.ActiveOn(DateOnly.FromDateTime(DateTime.Now)) : null);
        if (theme == null) {
            _scene = null;
            return;
        }

        if (_scene?.Theme != theme)
            _scene = CreateScene(theme);

        _scene.Intensity = Math.Clamp(settings.Intensity, 0.1f, ParticleEffectBase.MaxIntensity);
        _scene.Paused = Previewing == null && settings.PauseWhenUnfocused && !IsGameFocused();

        var frame = ImGui.GetFrameCount();
        if (_updatedFrame != frame) {
            _updatedFrame = frame;
            _scene.Update(ImGui.GetIO().DeltaTime, size);
        }

        _scene.Draw(origin, size, intersectClip);
    }

    private ThemeScene CreateScene(AnimationTheme theme) {
        var scene = new ThemeScene(theme);
        if (!ShowTitle)
            foreach (var effect in scene.Effects)
                if (effect is TitleEffect)
                    effect.Enabled = false;
        return scene;
    }

    /// <summary>Whether this game window is the foreground window (checked twice a second).</summary>
    private bool IsGameFocused() {
        var now = Environment.TickCount64;
        if (now - _focusCheckedAt < FocusCheckMs)
            return _gameFocused;

        _focusCheckedAt = now;
        WindowsApi.GetWindowThreadProcessId(WindowsApi.GetForegroundWindow(), out var pid);
        _gameFocused = pid == Environment.ProcessId;
        return _gameFocused;
    }
}
