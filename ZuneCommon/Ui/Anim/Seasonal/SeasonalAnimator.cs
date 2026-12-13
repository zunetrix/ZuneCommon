using System;
using System.Collections.Generic;
using System.Numerics;

using Dalamud.Bindings.ImGui;

using ZuneCommon.Util;

namespace ZuneCommon.Ui.Anim;

/// <summary>
/// Runs today's seasonal theme behind host windows (<see cref="IWindowBackdrop"/>; set it as
/// <see cref="WindowBackdrop.Current"/>). Each host window and, in sidebar mode, each sidebar panel has its own
/// scene sized to it; a scene updates once per frame and only while its window is drawn, so a closed window costs
/// nothing. Settings are read on every call, so a change (also one synced from another client) applies on the next frame.
/// </summary>
public sealed class SeasonalAnimator : IWindowBackdrop {
    private const long FocusCheckMs = 500;
    /// <summary>A scene not drawn for this many frames (its window closed) is dropped.</summary>
    private const int DropAfterFrames = 600;

    private sealed class Slot {
        public ThemeScene? Scene;
        public int UpdatedFrame = -1;
        public int DrawnFrame;
    }

    private readonly record struct Host(string Key, Vector2 Min, Vector2 Size);

    private readonly Func<SeasonalAnimationSettings> _settings;
    private readonly Dictionary<string, Slot> _slots = new();
    private readonly Stack<Host> _hosts = new();
    private readonly List<string> _drop = new();
    private int _prunedFrame;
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

    public AnimationTheme? Previewing => _preview != null && Environment.TickCount64 < _previewUntil ? _preview : null;

    /// <summary>Shows <paramref name="theme"/> for a while, whatever the date and settings.</summary>
    public void Preview(AnimationTheme theme, float seconds = 20f) {
        _preview = theme;
        _previewUntil = Environment.TickCount64 + (long)(seconds * 1000);
    }

    public void StopPreview() => _preview = null;

    /// <summary>The theme to draw now: the preview, else today's theme when enabled.</summary>
    public AnimationTheme? CurrentTheme() {
        var settings = _settings();
        return Previewing ?? (settings.Enabled ? settings.ActiveOn(DateOnly.FromDateTime(DateTime.Now)) : null);
    }

    public void BeginWindow(string key) {
        var host = new Host(key, ImGui.GetCursorScreenPos(), ImGui.GetContentRegionAvail());
        _hosts.Push(host);

        // Sidebar mode draws only in the panels; otherwise the window first, under everything it draws next.
        if (_settings().Area != SeasonalAnimationArea.Sidebar)
            Draw(host.Key, host.Min, host.Size);
    }

    public void EndWindow() {
        if (_hosts.Count > 0)
            _hosts.Pop();
    }

    public void DrawPanel(string panelKey, Vector2 pos, Vector2 size, bool collapsed) {
        if (_hosts.Count == 0)
            return;

        var host = _hosts.Peek();
        switch (_settings().Area) {
            case SeasonalAnimationArea.Sidebar when !collapsed:
                Draw($"{host.Key}/{panelKey}", pos, size);
                break;
            case SeasonalAnimationArea.Window:
                // The host's scene again, clipped to the panel that hides it.
                Draw(host.Key, host.Min, host.Size);
                break;
        }
    }

    /// <summary>Updates the scene <paramref name="key"/> (once per frame) and draws it into the area, clipped to it.</summary>
    public void Draw(string key, Vector2 origin, Vector2 size, bool intersectClip = true) {
        if (size.X < 40f || size.Y < 40f)
            return;

        var frame = ImGui.GetFrameCount();
        Prune(frame);

        var theme = CurrentTheme();
        if (!_slots.TryGetValue(key, out var slot)) {
            if (theme == null)
                return;
            _slots[key] = slot = new Slot();
        }

        slot.DrawnFrame = frame;
        if (theme == null) {
            slot.Scene = null;
            return;
        }

        if (slot.Scene?.Theme != theme)
            slot.Scene = CreateScene(theme);

        var scene = slot.Scene;
        var settings = _settings();
        scene.Intensity = Math.Clamp(settings.Intensity, 0.1f, ParticleEffectBase.MaxIntensity);
        scene.Paused = Previewing == null && settings.PauseWhenUnfocused && !IsGameFocused();

        if (slot.UpdatedFrame != frame) {
            slot.UpdatedFrame = frame;
            scene.Update(ImGui.GetIO().DeltaTime, size);
        }

        scene.Draw(origin, size, intersectClip);
    }

    /// <summary>Drops the scenes of windows that are no longer drawn (checked every few seconds).</summary>
    private void Prune(int frame) {
        if (frame - _prunedFrame < DropAfterFrames / 2)
            return;
        _prunedFrame = frame;

        foreach (var (key, slot) in _slots)
            if (frame - slot.DrawnFrame > DropAfterFrames)
                _drop.Add(key);
        foreach (var key in _drop)
            _slots.Remove(key);
        _drop.Clear();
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
