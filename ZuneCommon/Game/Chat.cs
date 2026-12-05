/*
https://git.anna.lgbt/ascclemens/XivCommon/src/branch/main/XivCommon/Functions/Chat.cs
MIT License

Copyright (c) 2021 Anna Clemens

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
*/

using System;
using System.Text;

using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Memory;

using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.UI;

namespace ZuneCommon.Game;

/// <summary>
/// Sends chat messages and commands as if typed in the chat box, through the game's own functions
/// (FFXIVClientStructs: <c>UIModule.ProcessChatBoxEntry</c>, <c>Utf8String.SanitizeString</c>), and prints to the
/// local chat log. <b>Sending can reach the server</b>: only send what the normal client could send.
/// Based on XivCommon (MIT, see the header).
/// </summary>
public static class Chat {
    private const int MaxMessageBytes = 500;

    // the entities the chat box itself accepts (same mask as XivCommon)
    private const AllowedEntities ChatBoxEntities = (AllowedEntities)0x27F;

    /// <summary>Prefix of <see cref="Print(SeString)"/> / <see cref="PrintError(SeString)"/> messages, e.g. "[MoP]". Set once by the plugin.</summary>
    public static string PrintPrefix { get; set; } = string.Empty;

    /// <summary>UIColor row of the prefix (45 = light blue).</summary>
    public static ushort PrintPrefixColor { get; set; } = 45;

    /// <summary>
    /// Queues the message to be sent on the next framework tick; safe to call from any thread.
    /// Invalid messages (see <see cref="SendMessageNow"/>) are not sent and the error is logged.
    /// </summary>
    public static void SendMessage(string message) {
        ZuneCommonServices.Framework.RunOnTick(() => {
            try {
                SendMessageNow(message);
            } catch (Exception ex) {
                ZuneCommonServices.Log.Error(ex, $"Chat: could not send message \"{message}\"");
            }
        });
    }

    /// <summary>
    /// Sends the message right away. Must be called on the framework thread.
    /// </summary>
    /// <exception cref="ArgumentException">If <paramref name="message"/> is empty, longer than 500 bytes in UTF-8, or contains invalid characters.</exception>
    public static void SendMessageNow(string message) {
        var bytes = Encoding.UTF8.GetBytes(message);
        if (bytes.Length == 0)
            throw new ArgumentException("message is empty", nameof(message));

        if (bytes.Length > MaxMessageBytes)
            throw new ArgumentException($"message is longer than {MaxMessageBytes} bytes", nameof(message));

        if (message.Length != SanitiseText(message).Length)
            throw new ArgumentException("message contained invalid characters", nameof(message));

        SendMessageUnsafe(bytes);
    }

    /// <summary>
    /// Sends raw bytes to the chat box with no checks. Must be called on the framework thread.
    /// <b>This method is unsafe</b>: it may send content to the server that the normal client could not.
    /// Prefer <see cref="SendMessage"/> / <see cref="SendMessageNow"/>.
    /// </summary>
    public static unsafe void SendMessageUnsafe(byte[] message) {
        var text = Utf8String.FromSequence(message.NullTerminate());
        UIModule.Instance()->ProcessChatBoxEntry(text);
        text->Dtor(true);
    }

    /// <summary>
    /// Removes what the chat box would not accept. The result is safe for <see cref="SendMessageNow"/>,
    /// provided it is not empty or too long.
    /// </summary>
    public static unsafe string SanitiseText(string text) {
        var utf8 = Utf8String.FromString(text);
        utf8->SanitizeString(ChatBoxEntities);
        var sanitised = utf8->ToString();
        utf8->Dtor(true);

        return sanitised;
    }

    /// <summary>Prints a message to the local chat log only (nothing is sent to the server), as an echo with the colored prefix.</summary>
    public static void Print(string message) => Print(new SeString(new TextPayload(message)));

    /// <inheritdoc cref="Print(string)"/>
    public static void Print(SeString message) {
        ZuneCommonServices.ChatGui.Print(new XivChatEntry {
            Type = XivChatType.Echo,
            Message = WithPrefix(message),
        });
    }

    /// <inheritdoc cref="Print(string)"/>
    public static void Print(SeStringBuilder message) => Print(message.BuiltString);

    /// <inheritdoc cref="Print(string)"/>
    public static void Print(StringBuilder? message) {
        if (message != null)
            Print(message.ToString());
    }

    /// <summary>Prints an error to the local chat log only (nothing is sent to the server).</summary>
    public static void PrintError(string message) => PrintError(new SeString(new TextPayload(message)));

    /// <inheritdoc cref="PrintError(string)"/>
    public static void PrintError(SeString message) {
        ZuneCommonServices.ChatGui.PrintError(WithPrefix(message));
    }

    private static SeString WithPrefix(SeString message) =>
        string.IsNullOrEmpty(PrintPrefix)
            ? message
            : new SeStringBuilder().AddUiForeground($"{PrintPrefix} ", PrintPrefixColor).Append(message).Build();
}
