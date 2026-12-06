using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ZuneCommon.Web;

/// <summary>
/// A complete response returned by a handler. <see cref="HttpServer"/> adds Content-Length, Content-Type,
/// its default headers (which <see cref="Headers"/> override) and <c>Connection: close</c>.
/// </summary>
public sealed class HttpResponse {
    public const string JsonContentType = "application/json; charset=utf-8";

    /// <summary>camelCase, case-insensitive reads, nulls omitted on write.</summary>
    public static JsonSerializerOptions DefaultJsonOptions { get; } = new() {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly Dictionary<string, string> _headers = new(StringComparer.OrdinalIgnoreCase);

    public HttpResponse(int statusCode, string contentType, byte[] body) {
        StatusCode = statusCode;
        ContentType = contentType;
        Body = body;
    }

    public int StatusCode { get; }

    public string ContentType { get; }

    public byte[] Body { get; }

    public IReadOnlyDictionary<string, string> Headers => _headers;

    /// <summary>Sets a header, replacing the server default of the same name.</summary>
    public HttpResponse WithHeader(string name, string value) {
        _headers[name] = value;
        return this;
    }

    public static HttpResponse Bytes(int statusCode, string contentType, byte[] body) => new(statusCode, contentType, body);

    public static HttpResponse Text(int statusCode, string text, string contentType = "text/plain; charset=utf-8") =>
        new(statusCode, contentType, Encoding.UTF8.GetBytes(text));

    public static HttpResponse Json<T>(int statusCode, T value, JsonSerializerOptions? options = null) =>
        new(statusCode, JsonContentType, JsonSerializer.SerializeToUtf8Bytes(value, options ?? DefaultJsonOptions));

    public static HttpResponse Ok<T>(T value, JsonSerializerOptions? options = null) => Json(200, value, options);

    public static HttpResponse NoContent() => new(204, JsonContentType, Array.Empty<byte>());

    /// <summary>JSON error body: <c>{"code": ..., "message": ...}</c>.</summary>
    public static HttpResponse Error(int statusCode, string code, string message) =>
        Json(statusCode, new HttpError(code, message));

    public static string ReasonPhrase(int statusCode) => statusCode switch {
        101 => "Switching Protocols",
        200 => "OK",
        201 => "Created",
        204 => "No Content",
        304 => "Not Modified",
        400 => "Bad Request",
        401 => "Unauthorized",
        403 => "Forbidden",
        404 => "Not Found",
        405 => "Method Not Allowed",
        409 => "Conflict",
        410 => "Gone",
        413 => "Payload Too Large",
        429 => "Too Many Requests",
        500 => "Internal Server Error",
        503 => "Service Unavailable",
        _ => "Error",
    };
}

/// <summary>Body of <see cref="HttpResponse.Error"/>.</summary>
public sealed record HttpError(
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("message")] string Message);

/// <summary>Thrown by handlers to answer with an error; <see cref="HttpServer"/> turns it into <see cref="HttpResponse.Error"/>.</summary>
public class HttpException : Exception {
    public HttpException(int statusCode, string code, string message) : base(message) {
        StatusCode = statusCode;
        Code = code;
    }

    public int StatusCode { get; }

    public string Code { get; }
}
