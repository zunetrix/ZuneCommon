using System;
using System.Numerics;

namespace ZuneCommon.Ui;

/// <summary>
/// Temporary message shown as a full-width colored banner (save results, validation errors...).
/// The message clears itself after <see cref="DisplayDuration"/>. Call <see cref="Draw"/> every frame where it should appear.
/// </summary>
public class MessageBanner {
    private string _message = string.Empty;
    private Vector4 _color = Style.Colors.Violet;
    private DateTime _shownAt = DateTime.MinValue;

    public MessageBanner(int displayDurationMs = 5000) {
        DisplayDuration = TimeSpan.FromMilliseconds(displayDurationMs);
    }

    public TimeSpan DisplayDuration { get; set; }

    /// <summary>Whether a message is currently visible.</summary>
    public bool HasMessage => !string.IsNullOrEmpty(_message) && DateTime.UtcNow - _shownAt < DisplayDuration;

    public void Show(string message, Vector4 color) {
        _message = message;
        _color = color;
        _shownAt = DateTime.UtcNow;
    }

    /// <summary>Neutral message (violet).</summary>
    public void Show(string message) => Show(message, Style.Colors.Violet);

    public void ShowSuccess(string message) => Show(message, Style.Colors.GrassGreen);

    public void ShowError(string message) => Show(message, Style.Colors.RedVivid);

    public void ShowWarning(string message) => Show(message, Style.Colors.Yellow);

    public void Clear() => _message = string.Empty;

    public void Draw() {
        if (HasMessage)
            ImUi.DrawColoredBanner(_message, _color);
    }
}
