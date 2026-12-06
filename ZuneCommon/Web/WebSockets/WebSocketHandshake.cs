using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace ZuneCommon.Web.WebSockets;

/// <summary>RFC 6455 opening handshake, used by <see cref="HttpServer"/> to upgrade a plain HTTP connection.</summary>
public static class WebSocketHandshake {
    private const string HandshakeGuid = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";

    /// <summary>
    /// Whether the request asks for a WebSocket upgrade. Header values are read as case-insensitive token lists,
    /// because tunnels (cloudflared, ngrok) rewrite casing and may append tokens.
    /// </summary>
    public static bool IsUpgradeRequest(string method, IReadOnlyDictionary<string, string> headers) =>
        string.Equals(method, "GET", StringComparison.OrdinalIgnoreCase)
        && headers.TryGetValue("Upgrade", out var upgrade)
        && ContainsToken(upgrade, "websocket")
        && headers.TryGetValue("Sec-WebSocket-Key", out var key)
        && !string.IsNullOrWhiteSpace(key);

    public static string ComputeAcceptKey(string secWebSocketKey) {
        var hash = SHA1.HashData(Encoding.ASCII.GetBytes(secWebSocketKey.Trim() + HandshakeGuid));
        return Convert.ToBase64String(hash);
    }

    public static byte[] BuildHandshakeResponse(string acceptKey) =>
        Encoding.ASCII.GetBytes(
            "HTTP/1.1 101 Switching Protocols\r\n" +
            "Upgrade: websocket\r\n" +
            "Connection: Upgrade\r\n" +
            $"Sec-WebSocket-Accept: {acceptKey}\r\n" +
            "\r\n");

    private static bool ContainsToken(string headerValue, string token) {
        foreach (var part in headerValue.Split(',')) {
            if (string.Equals(part.Trim(), token, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }
}
