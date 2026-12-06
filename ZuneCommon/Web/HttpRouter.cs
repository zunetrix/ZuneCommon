using System;
using System.Collections.Generic;
using System.Threading.Tasks;

using ZuneCommon.Web.WebSockets;

namespace ZuneCommon.Web;

public delegate Task<HttpResponse> HttpHandler(HttpRequest request);

/// <summary>Returns a response, or null to let the next route try.</summary>
public delegate Task<HttpResponse?> HttpOptionalHandler(HttpRequest request);

/// <summary>Runs one accepted WebSocket until it closes, usually <see cref="WebSocketHub.HandleAsync"/>.</summary>
public delegate Task WebSocketHandler(WebSocketSession session);

/// <summary>
/// Routes requests to handlers. Routes are tried in registration order; the first match wins, and its authorizer
/// runs before its handler. A router is itself a handler (<see cref="HandleAsync"/>), so one can be mounted under a
/// prefix of another.
/// </summary>
/// <example>
/// <code>
/// var api = new HttpRouter()
///     .MapGet("/api/v1/status", _ => Task.FromResult(HttpResponse.Ok(status)));
/// var router = new HttpRouter()
///     .MapAssets(assets.TryGet)
///     .MapPrefix("/api/", api.HandleAsync, auth)
///     .MapWebSocket("/ws", hub.HandleAsync, wsAuth);
/// </code>
/// </example>
public sealed class HttpRouter {
    private readonly List<Route> _routes = [];

    /// <summary>Answer when no route matches.</summary>
    public HttpHandler NotFound { get; set; } =
        _ => Task.FromResult(HttpResponse.Error(404, "not_found", "Unknown endpoint."));

    /// <summary>Exact method and path.</summary>
    public HttpRouter Map(string method, string path, HttpHandler handler, IHttpAuthorizer? auth = null) {
        var upperMethod = method.ToUpperInvariant();
        return Add(request => request.Method == upperMethod && request.Path == path, handler, auth);
    }

    public HttpRouter MapGet(string path, HttpHandler handler, IHttpAuthorizer? auth = null) =>
        Map("GET", path, handler, auth);

    public HttpRouter MapPost(string path, HttpHandler handler, IHttpAuthorizer? auth = null) =>
        Map("POST", path, handler, auth);

    /// <summary>Any method on any path starting with <paramref name="prefix"/> (ordinal).</summary>
    public HttpRouter MapPrefix(string prefix, HttpHandler handler, IHttpAuthorizer? auth = null) =>
        Add(request => request.Path.StartsWith(prefix, StringComparison.Ordinal), handler, auth);

    /// <summary>Any request <paramref name="predicate"/> accepts.</summary>
    public HttpRouter MapWhen(Func<HttpRequest, bool> predicate, HttpHandler handler, IHttpAuthorizer? auth = null) =>
        Add(predicate, handler, auth);

    /// <summary>
    /// A handler that decides by itself whether it handles the request: a null result moves on to the next route.
    /// </summary>
    public HttpRouter MapOptional(HttpOptionalHandler handler) {
        _routes.Add(new Route(_ => true, null, handler, null, null));
        return this;
    }

    /// <summary>
    /// Serves GET requests <paramref name="tryGet"/> finds, e.g. <see cref="EmbeddedWebAssets.TryGet"/> behind a
    /// path map. <paramref name="decorate"/> can add headers per asset.
    /// </summary>
    public HttpRouter MapAssets(TryGetWebAsset tryGet, Action<HttpRequest, HttpResponse>? decorate = null) =>
        MapOptional(request => {
            if (request.Method != "GET" || !tryGet(request.Path, out var asset))
                return Task.FromResult<HttpResponse?>(null);

            var response = HttpResponse.Bytes(200, asset.ContentType, asset.Content);
            decorate?.Invoke(request, response);
            return Task.FromResult<HttpResponse?>(response);
        });

    /// <summary>
    /// WebSocket upgrade on an exact path. Requests to the path that are not upgrades get 400.
    /// </summary>
    public HttpRouter MapWebSocket(string path, WebSocketHandler handler, IHttpAuthorizer? auth = null) {
        _routes.Add(new Route(request => request.Path == path, null, null, handler, auth));
        return this;
    }

    /// <summary>Runs the request through the routes. A WebSocket route answers 400 here; only the server upgrades.</summary>
    public async Task<HttpResponse> HandleAsync(HttpRequest request) {
        var result = await DispatchAsync(request);
        return result.Response ?? HttpResponse.Error(400, "invalid_request", "Expected a WebSocket upgrade request.");
    }

    internal async Task<RouteResult> DispatchAsync(HttpRequest request) {
        foreach (var route in _routes) {
            if (route.Optional != null) {
                var optional = await route.Optional(request);
                if (optional != null)
                    return new RouteResult(optional, null);
                continue;
            }

            if (!route.Match(request))
                continue;

            if (route.Auth?.Authorize(request) is { } denied)
                return new RouteResult(denied, null);

            if (route.WebSocket != null)
                return new RouteResult(null, route.WebSocket);

            return new RouteResult(await route.Handler!(request), null);
        }

        return new RouteResult(await NotFound(request), null);
    }

    private HttpRouter Add(Func<HttpRequest, bool> match, HttpHandler handler, IHttpAuthorizer? auth) {
        _routes.Add(new Route(match, handler, null, null, auth));
        return this;
    }

    private sealed record Route(
        Func<HttpRequest, bool> Match,
        HttpHandler? Handler,
        HttpOptionalHandler? Optional,
        WebSocketHandler? WebSocket,
        IHttpAuthorizer? Auth);

    /// <summary>Exactly one of the two is set.</summary>
    internal readonly record struct RouteResult(HttpResponse? Response, WebSocketHandler? WebSocket);
}
