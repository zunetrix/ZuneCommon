using System;
using System.Collections.Generic;

using Dalamud.Game.ClientState.Keys;
using Dalamud.Plugin.Services;

using ZuneCommon.Util;

namespace ZuneCommon.Ui;

/// <summary>
/// Reads keys for a plugin window and keeps them from the game while the window wants them.
/// <para>
/// Dalamud passes letter, number and most other non-modifier keys to ImGui only while a text field is being edited, so
/// <c>ImGui.IsKeyPressed</c> never sees them in a plain window, and the game still acts on them (movement, keybinds).
/// This reads the physical key state on <see cref="IFramework.Update"/>, before the game handles its input, and clears
/// the watched keys from the game's key state (the technique of ChatTwo's keybinds).
/// </para>
/// <para>
/// Usage: give the keys to watch with <see cref="SetKeys"/>; call <see cref="Capture"/> on every frame the window
/// wants them (focused, no text field active). Then read <see cref="Pressed"/>/<see cref="IsDown"/> in Draw, or handle
/// <see cref="KeyChanged"/> (raised on the framework thread). A frame without <see cref="Capture"/> releases the keys
/// (raising <see cref="KeyChanged"/> with false for those held) and gives them back to the game.
/// </para>
/// </summary>
public sealed class GameKeyCapture : IDisposable {
    // Typematic repeat of Pressed(vk, repeat: true): first repeat after this delay, then at this interval
    private const long RepeatDelayMs = 400;
    private const long RepeatIntervalMs = 45;

    private readonly IFramework _framework;
    private readonly IKeyState _keyState;
    private readonly HashSet<int> _keys = [];
    private readonly Dictionary<int, long> _downSince = []; // held keys: when they went down
    private readonly Dictionary<int, long> _nextRepeat = [];
    private readonly HashSet<int> _pressedThisFrame = [];
    private long _frame;
    private long _captureFrame = -10;

    /// <summary>A watched key went down (true) or up (false). Raised on the framework thread, before Draw.</summary>
    public event Action<int, bool>? KeyChanged;

    public GameKeyCapture(IFramework framework, IKeyState keyState) {
        _framework = framework;
        _keyState = keyState;
        _framework.Update += OnUpdate;
    }

    /// <summary>True while the keys are read (and kept from the game): <see cref="Capture"/> was called last frame.</summary>
    public bool Active => _frame - _captureFrame <= 1;

    /// <summary>Replaces the watched keys (virtual-key codes; 0 is ignored). Held keys no longer watched are released.</summary>
    public void SetKeys(IEnumerable<int> vks) {
        var next = new HashSet<int>(vks);
        next.Remove(0);
        if (next.SetEquals(_keys)) return;
        foreach (var vk in _keys)
            if (!next.Contains(vk)) Release(vk);
        _keys.Clear();
        _keys.UnionWith(next);
    }

    /// <summary>Call on every frame the window wants the keys (it is focused and no text field is active).</summary>
    public void Capture() => _captureFrame = _frame;

    /// <summary>
    /// True on the frame the key went down; with <paramref name="repeat"/>, also every few frames while it stays down
    /// (like text repeat). Always false for a key not watched or while not capturing.
    /// </summary>
    public bool Pressed(int vk, bool repeat = false) {
        if (_pressedThisFrame.Contains(vk)) return true;
        if (!repeat || !_nextRepeat.TryGetValue(vk, out var next)) return false;
        var now = Environment.TickCount64;
        if (now < next) return false;
        _nextRepeat[vk] = now + RepeatIntervalMs;
        return true;
    }

    /// <summary>Whether a watched key is held (as read this frame).</summary>
    public bool IsDown(int vk) => _downSince.ContainsKey(vk);

    /// <summary>The physical state of any key now (modifiers included); it is not kept from the game.</summary>
    public static bool IsPhysicallyDown(int vk) => vk != 0 && (WindowsApi.GetAsyncKeyState(vk) & 0x8000) != 0;

    /// <summary>Whether the game window is the foreground window (key states of other apps are not ours).</summary>
    public static bool IsGameForeground() => WindowsApi.IsOwnProcessForeground();

    private void OnUpdate(IFramework framework) {
        _frame++;
        _pressedThisFrame.Clear();

        if (!Active || !IsGameForeground()) {
            if (_downSince.Count > 0)
                foreach (var vk in new List<int>(_downSince.Keys)) Release(vk);
            return;
        }

        var now = Environment.TickCount64;
        foreach (var vk in _keys) {
            var down = IsPhysicallyDown(vk);
            if (_keyState.IsVirtualKeyValid(vk))
                _keyState[(VirtualKey)vk] = false; // the game does not see it this frame
            if (down && !_downSince.ContainsKey(vk)) {
                _downSince[vk] = now;
                _nextRepeat[vk] = now + RepeatDelayMs;
                _pressedThisFrame.Add(vk);
                KeyChanged?.Invoke(vk, true);
            } else if (!down && _downSince.ContainsKey(vk)) {
                Release(vk);
            }
        }
    }

    private void Release(int vk) {
        _nextRepeat.Remove(vk);
        if (_downSince.Remove(vk))
            KeyChanged?.Invoke(vk, false);
    }

    public void Dispose() {
        _framework.Update -= OnUpdate;
        foreach (var vk in new List<int>(_downSince.Keys)) Release(vk);
    }
}
