using System;
using System.Linq;

using Dalamud.Game.Chat;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;

using Lumina.Text.ReadOnly;

using ZuneCommon.Extensions;

namespace ZuneCommon.Game;

/// <summary>
/// Resolves who sent a chat message as "Name@World", the same form rolls and party lists use.
/// The sender text the game gives can carry icons (party slot number, cross-world glyph between name and world),
/// and same-world senders come without a world; reading the player link of the message avoids both.
/// </summary>
public static class ChatSender {
    // cross-world glyphs the game puts between name and world
    private static readonly char[] CrossWorldSeparators = ['', '', ''];

    /// <summary>
    /// "Name@World" of the sender: from the player link of the message when there is one, otherwise from the sender
    /// text with leading icons removed and the cross-world glyph turned into '@'. A same-world sender without a
    /// player link gives just "Name". Empty when there is no sender (system messages).
    /// </summary>
    public static string GetFullName(IChatMessage message) {
        var name = GetPlayerLinkName(message.Sender);
        if (name.Length > 0)
            return name;

        name = FromText(message.OriginalSender.ExtractText());
        if (name.Length > 0)
            return name;

        return FromText(message.Sender.ToTextWithWorldSeparator());
    }

    /// <summary>"Name@World" from the first player link (<see cref="PlayerPayload"/>) of the string, or empty.</summary>
    public static string GetPlayerLinkName(SeString sender) {
        foreach (var payload in sender.Payloads.OfType<PlayerPayload>()) {
            var name = FormatNameWorld(payload.PlayerName, payload.World.ValueNullable?.Name.ToString(), payload.DisplayedName);
            if (name.Length > 0)
                return name;
        }

        return string.Empty;
    }

    /// <summary>Sender text as the game shows it: leading icons removed, cross-world glyph as '@'.</summary>
    public static string FromText(string text) => NormalizeWorldSeparator(StripLeadingIcons(text));

    /// <summary>"Name@World", or <paramref name="fallback"/> (normalized) when the world is unknown, else the name alone.</summary>
    public static string FormatNameWorld(string name, string? world, string? fallback = null) {
        name = NormalizeWorldSeparator(name);
        world = NormalizeWorldSeparator(world ?? string.Empty);

        if (name.Length > 0 && world.Length > 0)
            return $"{name}@{world}";

        fallback = NormalizeWorldSeparator(fallback ?? string.Empty);
        return fallback.Length > 0 ? fallback : name;
    }

    /// <summary>Turns the game's cross-world glyphs into '@' and trims the spaces around it ("Name  World" -> "Name@World").</summary>
    public static string NormalizeWorldSeparator(string name) {
        if (string.IsNullOrWhiteSpace(name))
            return string.Empty;

        var normalized = name.Trim();
        foreach (var separator in CrossWorldSeparators)
            normalized = normalized.Replace(separator, '@');

        normalized = normalized
            .Replace(" @", "@", StringComparison.Ordinal)
            .Replace("@ ", "@", StringComparison.Ordinal);

        while (normalized.Contains("@@", StringComparison.Ordinal))
            normalized = normalized.Replace("@@", "@", StringComparison.Ordinal);

        return normalized;
    }

    /// <summary>Removes what precedes the first letter (party slot numbers and other icons the game prefixes to names).</summary>
    public static string StripLeadingIcons(string text) {
        var i = 0;
        while (i < text.Length && !char.IsLetter(text[i])) i++;
        return i > 0 ? text[i..] : text;
    }

    /// <summary>The name without its "@World" part.</summary>
    public static string GetBaseName(string fullName) {
        fullName = NormalizeWorldSeparator(fullName);
        var at = fullName.LastIndexOf('@');
        return at >= 0 ? fullName[..at].Trim() : fullName;
    }
}
