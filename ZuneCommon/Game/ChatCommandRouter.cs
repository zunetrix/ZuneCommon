using System;
using System.Collections.Generic;
using System.Linq;

using Dalamud.Game.Chat;
using Dalamud.Game.Text;
using Dalamud.Plugin.Services;

using ZuneCommon.Extensions;

namespace ZuneCommon.Game;

/// <summary>A chat command received by <see cref="ChatCommandRouter"/>.</summary>
/// <param name="Command">The first token of the message (matched case-insensitively).</param>
/// <param name="Args">The remaining tokens.</param>
/// <param name="Sender">The sender, as resolved by <see cref="ChatCommandRouter.SenderResolver"/>.</param>
/// <param name="ChatType">The channel the message came from.</param>
/// <param name="Message">The original chat message; null when routed with <see cref="ChatCommandRouter.Route(string, string, XivChatType)"/> directly.</param>
public sealed record ChatCommandContext(
    string Command,
    string[] Args,
    string Sender,
    XivChatType ChatType,
    IHandleableChatMessage? Message);

/// <summary>
/// Turns chat messages into commands: listens to <see cref="IChatGui.ChatMessage"/>, filters by channel and sender,
/// splits the text into tokens and calls the handler registered for the first token.
/// The handlers, the accepted channels/senders and the tokenizer are the plugin's; this class only routes.
/// </summary>
public sealed class ChatCommandRouter : IDisposable {
    private readonly IChatGui _chatGui;
    private readonly IPluginLog _log;
    private readonly Dictionary<string, Action<ChatCommandContext>> _handlers = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>When it returns false, messages are ignored (e.g. a "listen to chat" setting).</summary>
    public Func<bool>? Enabled { get; set; }

    /// <summary>Channels to listen to. Default: none (set it to enable the router).</summary>
    public Func<XivChatType, bool> ChannelFilter { get; set; } = _ => false;

    /// <summary>Senders allowed to run commands, after <see cref="SenderResolver"/>. Default: everyone.</summary>
    public Func<string, bool>? SenderFilter { get; set; }

    /// <summary>Resolves the sender name. Default: the sender text, with the cross-world icon as '@'.</summary>
    public Func<IChatMessage, string> SenderResolver { get; set; } = message => message.Sender.ToTextWithWorldSeparator();

    /// <summary>Text of the message to parse. Default: the message text, with the cross-world icon as '@'.</summary>
    public Func<IChatMessage, string> TextSelector { get; set; } = message => message.Message.ToTextWithWorldSeparator();

    /// <summary>Splits the text into tokens; the first one is the command. Default: split on whitespace.</summary>
    public Func<string, IReadOnlyList<string>> Tokenizer { get; set; } = SplitOnWhitespace;

    public ChatCommandRouter(IChatGui chatGui, IPluginLog log) {
        _chatGui = chatGui;
        _log = log;
        _chatGui.ChatMessage += OnChatMessage;
    }

    public IReadOnlyCollection<string> Commands => _handlers.Keys;

    /// <summary>Registers the handler of a command, replacing any previous one.</summary>
    public ChatCommandRouter Register(string command, Action<ChatCommandContext> handler) {
        _handlers[command] = handler;
        return this;
    }

    public bool Unregister(string command) => _handlers.Remove(command);

    public void Dispose() {
        _chatGui.ChatMessage -= OnChatMessage;
        _handlers.Clear();
    }

    private void OnChatMessage(IHandleableChatMessage message) {
        if (message.IsHandled) return;
        if (Enabled != null && !Enabled()) return;
        if (!ChannelFilter(message.LogKind)) return;

        Route(TextSelector(message), () => SenderResolver(message), message.LogKind, message);
    }

    /// <summary>
    /// Routes a text as if it was received from chat (channel and enabled checks are not applied).
    /// </summary>
    /// <returns>True when a handler was found and called.</returns>
    public bool Route(string text, string sender, XivChatType chatType) =>
        Route(text, () => sender, chatType, null);

    private bool Route(string text, Func<string> resolveSender, XivChatType chatType, IHandleableChatMessage? message) {
        var tokens = Tokenizer(text);
        if (tokens.Count == 0 || !_handlers.TryGetValue(tokens[0], out var handler))
            return false;

        // resolved only for known commands: it can be costly and most chat lines are not commands
        var sender = resolveSender();
        if (SenderFilter != null && !SenderFilter(sender))
            return false;

        var context = new ChatCommandContext(tokens[0], tokens.Skip(1).ToArray(), sender, chatType, message);
        _log.Verbose($"ChatCommandRouter: [{context.Command}] from {sender} ({chatType}): {string.Join("|", context.Args)}");

        try {
            handler(context);
        } catch (Exception ex) {
            _log.Error(ex, $"ChatCommandRouter: error in the handler of '{context.Command}'");
        }

        return true;
    }

    private static IReadOnlyList<string> SplitOnWhitespace(string text) =>
        text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
