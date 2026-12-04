using System;
using System.Text;

using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;

namespace ZuneCommon.Extensions;

public static class SeStringExtensions {
    /// <summary>
    /// Text of the string with the cross-world icon turned into '@' (other icons are dropped),
    /// so "Name[icon]World" reads "Name@World".
    /// </summary>
    public static string ToTextWithWorldSeparator(this SeString seString) {
        var sb = new StringBuilder();
        foreach (var payload in seString.Payloads) {
            if (payload is TextPayload textPayload) {
                sb.Append(textPayload.Text);
            } else if (payload is IconPayload { Icon: BitmapFontIcon.CrossWorld }) {
                sb.Append('@');
            }
        }
        return sb.ToString();
    }

    /// <summary>Text of the string with icons kept as their <see cref="SeIconChar"/> characters.</summary>
    public static string ToTextWithIconChars(this SeString seString) {
        var sb = new StringBuilder();
        foreach (var payload in seString.Payloads) {
            if (payload is TextPayload textPayload) {
                sb.Append(textPayload.Text);
            } else if (payload is IconPayload iconPayload
                       && Enum.TryParse<SeIconChar>(iconPayload.Icon.ToString(), out var seIconChar)) {
                sb.Append((char)seIconChar);
            }
        }
        return sb.ToString();
    }
}
