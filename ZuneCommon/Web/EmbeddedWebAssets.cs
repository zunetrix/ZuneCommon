using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Reflection;

namespace ZuneCommon.Web;

public sealed record WebAsset(string ContentType, byte[] Content);

/// <summary>Looks up an asset by request path, e.g. a path map in front of <see cref="EmbeddedWebAssets.TryGet"/>.</summary>
public delegate bool TryGetWebAsset(string path, out WebAsset asset);

/// <summary>
/// Reads web assets embedded in an assembly as <c>EmbeddedResource</c>. Resources are found by suffix, so the
/// assembly's root namespace does not matter: with prefix <c>RemoteControl.Web.</c>, the relative path
/// <c>shared/ui.js</c> finds <c>MyPlugin.RemoteControl.Web.shared.ui.js</c>. Contents are cached.
/// </summary>
public sealed class EmbeddedWebAssets {
    private readonly Assembly _assembly;
    private readonly string _resourcePrefix;
    private readonly string[] _resourceNames;
    private readonly ConcurrentDictionary<string, WebAsset?> _cache = new(StringComparer.Ordinal);

    public EmbeddedWebAssets(Assembly assembly, string resourcePrefix) {
        _assembly = assembly;
        _resourcePrefix = resourcePrefix;
        _resourceNames = assembly.GetManifestResourceNames();
    }

    /// <summary>
    /// Finds the asset at <paramref name="relativePath"/> (slash-separated, no leading slash). Paths with
    /// <c>..</c> or backslashes are refused.
    /// </summary>
    public bool TryGet(string relativePath, out WebAsset asset) {
        asset = null!;
        if (relativePath.Length == 0 || relativePath.Contains("..", StringComparison.Ordinal) || relativePath.Contains('\\'))
            return false;

        var found = _cache.GetOrAdd(relativePath, Load);
        if (found == null)
            return false;

        asset = found;
        return true;
    }

    private WebAsset? Load(string relativePath) {
        var suffix = _resourcePrefix + relativePath.Replace('/', '.');
        var resourceName = _resourceNames.SingleOrDefault(name => name.EndsWith(suffix, StringComparison.Ordinal));
        if (resourceName == null)
            return null;

        using var stream = _assembly.GetManifestResourceStream(resourceName);
        if (stream == null)
            return null;

        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return new WebAsset(ContentTypeFor(relativePath), memory.ToArray());
    }

    /// <summary>
    /// Maps a request path under <paramref name="prefix"/> to a relative path: <c>/shared/ui.js</c> with prefix
    /// <c>/shared/</c> gives <c>shared/ui.js</c>. False when the path is outside the prefix or unsafe.
    /// </summary>
    public static bool TryMapPrefix(string requestPath, string prefix, out string relativePath) {
        relativePath = string.Empty;
        if (!requestPath.StartsWith(prefix, StringComparison.Ordinal))
            return false;

        var subPath = requestPath[prefix.Length..];
        if (subPath.Length == 0 || subPath.Contains("..", StringComparison.Ordinal) || subPath.Contains('\\'))
            return false;

        relativePath = prefix.TrimStart('/') + subPath;
        return true;
    }

    public static string ContentTypeFor(string path) => Path.GetExtension(path).ToLowerInvariant() switch {
        ".html" or ".htm" => "text/html; charset=utf-8",
        ".js" or ".mjs" => "text/javascript; charset=utf-8",
        ".css" => "text/css; charset=utf-8",
        ".json" => "application/json; charset=utf-8",
        ".svg" => "image/svg+xml",
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".gif" => "image/gif",
        ".webp" => "image/webp",
        ".ico" => "image/x-icon",
        ".woff2" => "font/woff2",
        ".woff" => "font/woff",
        ".txt" => "text/plain; charset=utf-8",
        _ => "application/octet-stream",
    };
}
