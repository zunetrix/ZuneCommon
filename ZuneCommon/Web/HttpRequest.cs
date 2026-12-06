using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;

namespace ZuneCommon.Web;

/// <summary>An HTTP request read by <see cref="HttpServer"/>. Headers are case-insensitive.</summary>
public sealed class HttpRequest {
    private Dictionary<string, string>? _query;

    public HttpRequest(
        string method,
        string target,
        IReadOnlyDictionary<string, string> headers,
        byte[] body,
        string socketAddress,
        CancellationToken aborted = default) {
        Method = method;
        Target = target;
        Headers = headers;
        Body = body;
        SocketAddress = socketAddress;
        Aborted = aborted;

        var queryIndex = target.IndexOf('?');
        Path = queryIndex < 0 ? target : target[..queryIndex];
        QueryString = queryIndex < 0 ? string.Empty : target[(queryIndex + 1)..];
    }

    /// <summary>Upper-case method, e.g. <c>GET</c>.</summary>
    public string Method { get; }

    /// <summary>Raw request target: path and query, e.g. <c>/api/v1/playlist?playlistId=4</c>.</summary>
    public string Target { get; }

    /// <summary><see cref="Target"/> without the query string. Not unescaped.</summary>
    public string Path { get; }

    /// <summary>The query string without the leading <c>?</c>, or empty.</summary>
    public string QueryString { get; }

    public IReadOnlyDictionary<string, string> Headers { get; }

    public byte[] Body { get; }

    /// <summary>Address of the TCP peer. Behind a tunnel this is the tunnel process; see <see cref="ClientAddress"/>.</summary>
    public string SocketAddress { get; }

    /// <summary>Cancelled when the server shuts down. Long-polling handlers should observe it.</summary>
    public CancellationToken Aborted { get; }

    public string UserAgent => Header("User-Agent") ?? "Unknown";

    /// <summary>Best guess of the caller's address; see <see cref="ResolveClientAddress"/>.</summary>
    public string ClientAddress => ResolveClientAddress(Headers, SocketAddress);

    public string? Header(string name) => Headers.TryGetValue(name, out var value) ? value : null;

    /// <summary>The first value of query parameter <paramref name="name"/>, unescaped, or null.</summary>
    public string? Query(string name) {
        _query ??= ParseQuery(QueryString);
        return _query.TryGetValue(name, out var value) ? value : null;
    }

    /// <summary>
    /// Deserializes the body as JSON.
    /// </summary>
    /// <exception cref="HttpException">400 when the body is empty or <c>null</c>.</exception>
    /// <exception cref="JsonException">The body is not valid JSON; the server answers 400.</exception>
    public T ReadJson<T>(JsonSerializerOptions? options = null) {
        if (Body.Length == 0)
            throw new HttpException(400, "invalid_request", "Request body is required.");

        return JsonSerializer.Deserialize<T>(Body, options ?? HttpResponse.DefaultJsonOptions)
            ?? throw new HttpException(400, "invalid_request", "Request body is required.");
    }

    /// <summary>
    /// The caller's address. A loopback listener only sees remote callers through a tunnel, so this prefers the
    /// header Cloudflare sets, then the entry the nearest proxy appended to X-Forwarded-For (earlier entries can be
    /// supplied by the caller), then the socket address.
    /// </summary>
    public static string ResolveClientAddress(IReadOnlyDictionary<string, string> headers, string socketAddress) {
        if (headers.TryGetValue("CF-Connecting-IP", out var cloudflare) && !string.IsNullOrWhiteSpace(cloudflare))
            return cloudflare.Trim();

        if (headers.TryGetValue("X-Forwarded-For", out var forwarded) && !string.IsNullOrWhiteSpace(forwarded)) {
            var last = forwarded
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .LastOrDefault();
            if (!string.IsNullOrEmpty(last))
                return last;
        }

        return socketAddress;
    }

    private static Dictionary<string, string> ParseQuery(string query) {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (query.Length == 0)
            return result;

        foreach (var pair in query.Split('&')) {
            var separator = pair.IndexOf('=');
            var name = separator < 0 ? pair : pair[..separator];
            if (name.Length == 0)
                continue;

            var value = separator < 0 ? string.Empty : pair[(separator + 1)..];
            result.TryAdd(Unescape(name), Unescape(value));
        }

        return result;
    }

    private static string Unescape(string value) => Uri.UnescapeDataString(value.Replace('+', ' '));
}
