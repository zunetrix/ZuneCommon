using System;
using System.IO;
using System.Text;
using System.Threading;

using Newtonsoft.Json;

namespace ZuneCommon.Util;

/// <summary>
/// JSON and text files shared by several game clients (multibox) or written while the game runs.
/// <list type="bullet">
/// <item>Writes are atomic: a temporary file next to the target, then a replace. A crash or a concurrent reader
/// never sees a half-written file.</item>
/// <item>Reads share the file (read/write/delete), so another client saving at the same time does not fail them.</item>
/// <item>Missing folders are created on save.</item>
/// </list>
/// </summary>
public static class JsonFile {
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>Default settings: no type names (safe to load across assemblies/versions).</summary>
    public static JsonSerializerSettings DefaultSettings { get; } = new() {
        TypeNameHandling = TypeNameHandling.None,
        TypeNameAssemblyFormatHandling = TypeNameAssemblyFormatHandling.Simple,
    };

    /// <summary>Serializes <paramref name="value"/> (indented) and writes it atomically.</summary>
    public static void Save<T>(string path, T value, JsonSerializerSettings? settings = null) =>
        WriteAllTextAtomic(path, JsonConvert.SerializeObject(value, Formatting.Indented, settings ?? DefaultSettings));

    /// <summary>Reads and deserializes the file. Returns default when it does not exist; throws when it is invalid.</summary>
    public static T? Load<T>(string path, JsonSerializerSettings? settings = null) =>
        File.Exists(path) ? JsonConvert.DeserializeObject<T>(ReadAllTextShared(path), settings ?? DefaultSettings) : default;

    /// <summary>Like <see cref="Load{T}"/>, but logs and returns false instead of throwing.</summary>
    public static bool TryLoad<T>(string path, out T? value, JsonSerializerSettings? settings = null) {
        try {
            value = Load<T>(path, settings);
            return value != null;
        } catch (Exception ex) {
            ZuneCommonServices.Log.Error(ex, $"JsonFile: could not load {path}");
            value = default;
            return false;
        }
    }

    /// <summary>Reads the whole file (encoding from the BOM, UTF-8 otherwise) without locking it for other processes.</summary>
    public static string ReadAllTextShared(string path) {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    /// <summary>Writes UTF-8 text (no BOM) through a temporary file, then replaces the target.</summary>
    public static void WriteAllTextAtomic(string path, string text) {
        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        // unique name: two clients saving the same file must not share the temporary file
        var tempPath = $"{fullPath}.{Guid.NewGuid():N}.tmp";
        try {
            File.WriteAllText(tempPath, text, Utf8NoBom);
            MoveWithRetry(tempPath, fullPath);
        } finally {
            if (File.Exists(tempPath))
                File.Delete(tempPath);
        }
    }

    // a reader that opened the target without FileShare.Delete blocks the replace for a moment
    private static void MoveWithRetry(string source, string destination) {
        const int attempts = 5;
        for (var i = 1; ; i++) {
            try {
                File.Move(source, destination, overwrite: true);
                return;
            } catch (IOException) when (i < attempts) {
                Thread.Sleep(20 * i);
            } catch (UnauthorizedAccessException) when (i < attempts) {
                Thread.Sleep(20 * i);
            }
        }
    }
}
