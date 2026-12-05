using System;
using System.Collections.Generic;

using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;

namespace ZuneCommon.Game;

/// <summary>
/// Clickable links in chat messages: <see cref="Register(Action)"/> an action once, then add it to messages with
/// <see cref="ChatLinkExtensions.AddLink"/>.
/// <para>
/// Every link keeps a handler registered in Dalamud until <see cref="Remove"/> or <see cref="RemoveAll"/> (call it on
/// plugin dispose), so register fixed actions once ("open settings") instead of one link per printed message.
/// </para>
/// <example><code>
/// var openSettings = ChatLinks.Register(() => windows.Open&lt;SettingsWindow&gt;());
/// Chat.Print(new SeStringBuilder().AddText("Tunnel stopped. ").AddLink(openSettings, "Open settings"));
/// </code></example>
/// </summary>
public static class ChatLinks {
    /// <summary>UIColor row of link text (500 = the yellow Dalamud uses for its own links).</summary>
    public const ushort DefaultColor = 500;

    private static readonly Dictionary<uint, DalamudLinkPayload> Links = [];
    private static uint _nextId = 1;

    /// <summary>Registers <paramref name="action"/>, run when the link is clicked.</summary>
    public static DalamudLinkPayload Register(Action action) => Register((_, _) => action());

    /// <summary>Registers a handler that also receives the command id and the clicked message.</summary>
    public static DalamudLinkPayload Register(Action<uint, SeString> handler) {
        lock (Links) {
            var id = _nextId++;
            var payload = ZuneCommonServices.ChatGui.AddChatLinkHandler(id, handler);
            Links[id] = payload;
            return payload;
        }
    }

    /// <summary>Unregisters one link; clicking it in old messages does nothing afterwards.</summary>
    public static void Remove(DalamudLinkPayload link) {
        lock (Links) {
            if (Links.Remove(link.CommandId))
                ZuneCommonServices.ChatGui.RemoveChatLinkHandler(link.CommandId);
        }
    }

    /// <summary>Unregisters every link of this plugin. Call it on plugin dispose.</summary>
    public static void RemoveAll() {
        lock (Links) {
            Links.Clear();
            ZuneCommonServices.ChatGui.RemoveChatLinkHandler();
        }
    }
}

public static class ChatLinkExtensions {
    /// <summary>Appends <paramref name="text"/> as a clickable link that runs <paramref name="link"/>.</summary>
    /// <param name="color">UIColor row of the text; <see cref="ChatLinks.DefaultColor"/> by default.</param>
    /// <param name="brackets">Wraps the text in [ ] like Dalamud's own links.</param>
    public static SeStringBuilder AddLink(this SeStringBuilder builder, DalamudLinkPayload link, string text,
        ushort color = ChatLinks.DefaultColor, bool brackets = true) {
        if (brackets) builder.AddText("[");
        builder.Add(link);
        builder.AddUiForeground(text, color);
        builder.Add(RawPayload.LinkTerminator);
        if (brackets) builder.AddText("]");
        return builder;
    }
}
