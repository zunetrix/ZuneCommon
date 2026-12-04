using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.IO.Compression;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;

using Dalamud.Bindings.ImGui;


using Newtonsoft.Json;

namespace ZuneCommon.Ui;

/// <summary>
/// A UI theme: a sparse set of ImGui color / style overrides.
/// Anything not present falls back to the Dalamud style, so partial themes are valid.
/// Keys are serialized by enum name, which keeps saved themes stable across ImGui enum reorders.
/// </summary>
public class UiTheme {
    public const string BuiltInPrefix = "builtin:";

    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string Name { get; set; } = "Custom Theme";
    public Dictionary<ImGuiCol, Vector4> Colors { get; set; } = new();
    public Dictionary<ImGuiStyleVar, float> StyleVars { get; set; } = new();

    [JsonIgnore]
    public bool IsBuiltIn { get; init; }

    public UiTheme Clone(string name) => new() {
        Name = name,
        Colors = new Dictionary<ImGuiCol, Vector4>(Colors),
        StyleVars = new Dictionary<ImGuiStyleVar, float>(StyleVars),
    };

    public string ExportToString() => CompressToBase64(JsonConvert.SerializeObject(this, Formatting.Indented, JsonSettings));

    /// <summary>Accepts the compressed export string or raw JSON (optionally wrapped in a ``` code block).</summary>
    public static UiTheme ImportFromString(string input) {
        var json = DecodeImportString(input);
        var theme = JsonConvert.DeserializeObject<UiTheme>(json, JsonSettings) ?? throw new ArgumentException("Invalid theme data.");
        theme.Id = Guid.NewGuid().ToString();
        if (string.IsNullOrWhiteSpace(theme.Name))
            theme.Name = "Imported Theme";
        theme.Colors ??= new();
        theme.StyleVars = (theme.StyleVars ?? new())
            .Where(kv => ThemeManager.IsSupportedStyleVar(kv.Key))
            .ToDictionary(kv => kv.Key, kv => kv.Value);
        return theme;
    }

    /// <summary>The JSON inside an import string: strips a ``` code block, then decompresses unless it is raw JSON.</summary>
    private static string DecodeImportString(string input) {
        if (string.IsNullOrWhiteSpace(input))
            throw new ArgumentException("Theme import string is empty.");

        input = Regex.Replace(input.Trim(), @"^```[a-zA-Z]*\r?\n?|```$", string.Empty, RegexOptions.Multiline).Trim();
        return input.StartsWith('{') && input.EndsWith('}') ? input : DecompressFromBase64(input);
    }

    // export format: indented JSON, gzip, base64

    private static readonly JsonSerializerSettings JsonSettings = new() {
        TypeNameHandling = TypeNameHandling.None,
        TypeNameAssemblyFormatHandling = TypeNameAssemblyFormatHandling.Simple,
    };

    private static string CompressToBase64(string input) {
        var bytes = Encoding.UTF8.GetBytes(input);
        using var ms = new MemoryStream();
        using (var gs = new GZipStream(ms, CompressionMode.Compress))
            gs.Write(bytes, 0, bytes.Length);
        return Convert.ToBase64String(ms.ToArray());
    }

    private static string DecompressFromBase64(string input) {
        var data = Convert.FromBase64String(input.Trim());
        using var ms = new MemoryStream(data);
        using var gs = new GZipStream(ms, CompressionMode.Decompress);
        using var reader = new StreamReader(gs, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
