using System;
using System.Security.Cryptography;
using System.Text;

namespace ZuneCommon.Web;

/// <summary>Guards a route of <see cref="HttpRouter"/>.</summary>
public interface IHttpAuthorizer {
    /// <summary>Null when the request may go on, otherwise the response to send instead (usually 401).</summary>
    HttpResponse? Authorize(HttpRequest request);
}

/// <summary>
/// Checks <c>Authorization: Bearer &lt;token&gt;</c> against the current token, in constant time.
/// </summary>
public sealed class BearerTokenAuthorizer : IHttpAuthorizer {
    private readonly Func<string?> _token;

    /// <param name="token">Read on every request, so a changed token applies without restarting the server.</param>
    public BearerTokenAuthorizer(Func<string?> token) {
        _token = token;
    }

    /// <summary>
    /// Also accept <c>?token=</c>. Needed for WebSocket routes: browsers cannot set headers on a WebSocket.
    /// </summary>
    public bool AllowQueryToken { get; init; }

    /// <summary>Let every request through while no token is configured. Off by default.</summary>
    public bool AllowWhenTokenEmpty { get; init; }

    public string UnauthorizedMessage { get; init; } = "Invalid or missing token.";

    public HttpResponse? Authorize(HttpRequest request) =>
        IsAuthorized(request) ? null : HttpResponse.Error(401, "unauthorized", UnauthorizedMessage);

    public bool IsAuthorized(HttpRequest request) {
        var expected = _token();
        if (string.IsNullOrEmpty(expected))
            return AllowWhenTokenEmpty;

        const string prefix = "Bearer ";
        var authorization = request.Header("Authorization");
        if (authorization != null && authorization.StartsWith(prefix, StringComparison.Ordinal) &&
            TokenEquals(authorization[prefix.Length..], expected)) {
            return true;
        }

        return AllowQueryToken && request.Query("token") is { } queryToken && TokenEquals(queryToken, expected);
    }

    public static bool TokenEquals(string supplied, string expected) {
        var suppliedBytes = Encoding.UTF8.GetBytes(supplied);
        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        return suppliedBytes.Length == expectedBytes.Length &&
            CryptographicOperations.FixedTimeEquals(suppliedBytes, expectedBytes);
    }
}
