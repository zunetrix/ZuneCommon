using System;
using System.Collections.Generic;
using System.Text.Json;

using Dalamud.Bindings.ImGui;

namespace ZuneCommon.Bars;

/// <summary>
/// Copies bar items and whole bars through the system clipboard, as a prefixed JSON text: they paste into another bar,
/// another editor, another client, or a chat message for someone else to paste. Pasted copies get new ids.
/// </summary>
public static class BarClipboard {
    public const string ItemsPrefix = "ZBAR-ITEMS1:";
    public const string BarPrefix = "ZBAR1:";

    // reading the system clipboard every frame (to enable Paste) is slow: cached briefly
    private static string _cachedText = string.Empty;
    private static long _cachedAt = long.MinValue;
    private const int CacheMs = 400;

    public static void CopyItems(IEnumerable<BarItem> items) =>
        SetText(ItemsPrefix + JsonSerializer.Serialize(new List<BarItem>(items)));

    public static void CopyBar(BarConfig bar) =>
        SetText(BarPrefix + JsonSerializer.Serialize(bar));

    public static bool HasItems => ClipboardText().StartsWith(ItemsPrefix, StringComparison.Ordinal);

    public static bool HasBar => ClipboardText().StartsWith(BarPrefix, StringComparison.Ordinal);

    /// <summary>The copied items, as new copies (new ids), or false when the clipboard holds none.</summary>
    public static bool TryGetItems(out List<BarItem> items) {
        items = [];
        if (!TryRead<List<BarItem>>(ItemsPrefix, out var read) || read == null)
            return false;
        foreach (var item in read)
            items.Add(BarTree.Clone(item));
        return items.Count > 0;
    }

    /// <summary>The copied bar, as a new copy (new ids), or false when the clipboard holds none.</summary>
    public static bool TryGetBar(out BarConfig bar) {
        bar = null!;
        if (!TryRead<BarConfig>(BarPrefix, out var read) || read == null)
            return false;
        bar = BarTree.Clone(read);
        return true;
    }

    private static bool TryRead<T>(string prefix, out T? value) {
        value = default;
        var text = ClipboardText(force: true);
        if (!text.StartsWith(prefix, StringComparison.Ordinal))
            return false;
        try {
            value = JsonSerializer.Deserialize<T>(text.AsSpan(prefix.Length));
            return value != null;
        } catch (JsonException) {
            return false;
        }
    }

    private static void SetText(string text) {
        ImGui.SetClipboardText(text);
        _cachedText = text;
        _cachedAt = Environment.TickCount64;
    }

    private static string ClipboardText(bool force = false) {
        var now = Environment.TickCount64;
        if (force || now - _cachedAt > CacheMs) {
            _cachedText = ImGui.GetClipboardText() ?? string.Empty;
            _cachedAt = now;
        }
        return _cachedText;
    }
}
