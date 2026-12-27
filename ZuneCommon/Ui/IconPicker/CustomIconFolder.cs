using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace ZuneCommon.Ui;

/// <summary>An icon of the game (<see cref="IconId"/>, 0 included), or an image of a <see cref="CustomIconFolder"/> when <see cref="File"/> is set.</summary>
public readonly record struct IconPick(uint IconId, string? File = null) {
    /// <summary>No image in particular: opens the picker on the custom images.</summary>
    public static readonly IconPick AnyImage = new(0, string.Empty);
}

/// <summary>
/// A folder of images usable as icons, each known by its file name ("heal.png"). The folder is listed again when a file
/// is not found, at most every <see cref="RescanMs"/>: an image added by another client, or by hand, shows up by itself.
/// Used from the draw thread.
/// </summary>
public sealed class CustomIconFolder {
    private const int RescanMs = 2000;

    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase) {
        ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp", ".tif", ".tiff",
    };

    private List<string> _files = [];
    private HashSet<string> _names = new(StringComparer.OrdinalIgnoreCase);
    private long? _scannedAt;

    /// <param name="path">The folder; it is created when first needed (<see cref="EnsureExists"/>), not here.</param>
    public CustomIconFolder(string path) {
        FolderPath = path;
    }

    public string FolderPath { get; }

    /// <summary>File names of the images, sorted.</summary>
    public IReadOnlyList<string> Files {
        get {
            if (_scannedAt == null) Refresh();
            return _files;
        }
    }

    /// <summary>Lists the folder again.</summary>
    public void Refresh() {
        _files = ListImages(FolderPath);
        _names = new HashSet<string>(_files, StringComparer.OrdinalIgnoreCase);
        _scannedAt = Environment.TickCount64;
    }

    /// <summary>Creates the folder if needed; false when it cannot be created.</summary>
    public bool EnsureExists() {
        try {
            Directory.CreateDirectory(FolderPath);
            return true;
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
            ZuneCommonServices.Log?.Error(e, $"Failed to create the icon folder {FolderPath}");
            return false;
        }
    }

    /// <summary>
    /// Full path of an image of the folder, or null when it is not there. Names come from configurations and pasted text:
    /// only names found in the folder resolve, so a path or ".." never leads out of it.
    /// </summary>
    public string? Resolve(string? fileName) {
        if (string.IsNullOrEmpty(fileName))
            return null;
        if (_scannedAt == null || (!_names.Contains(fileName) && Environment.TickCount64 - _scannedAt > RescanMs))
            Refresh();
        return _names.Contains(fileName) ? Path.Combine(FolderPath, fileName) : null;
    }

    /// <summary>File dialog filter: the image types, or every file.</summary>
    public static string DialogFilter => $"Images{{{string.Join(",", Extensions)}}},.*";

    /// <summary>
    /// The name to use an image picked anywhere as an icon: one already in the folder is used as it is, any other is
    /// copied in (<see cref="Import"/>), so an icon never points outside the folder.
    /// </summary>
    /// <exception cref="IOException">Not an image type, or it cannot be read or copied.</exception>
    /// <exception cref="UnauthorizedAccessException">The image cannot be read or copied.</exception>
    public string Add(string sourcePath) {
        var source = Path.GetFullPath(sourcePath);
        var name = Path.GetFileName(source);
        if (!Extensions.Contains(Path.GetExtension(name)))
            throw new IOException($"{name} is not a supported image ({string.Join(", ", Extensions)})");
        if (!File.Exists(source))
            throw new FileNotFoundException($"{name} was not found", source);

        var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(FolderPath));
        if (!string.Equals(Path.GetDirectoryName(source), folder, StringComparison.OrdinalIgnoreCase))
            return Import(source, name);
        Refresh();
        return name;
    }

    /// <summary>
    /// Copies an image into the folder and returns its name there: <paramref name="name"/>, or "name-2", "name-3"... when
    /// that one is another image or is in <paramref name="reserved"/>. An identical image already there is reused.
    /// </summary>
    /// <param name="reserved">Names other icons point to while their image is missing.</param>
    /// <exception cref="IOException">The image cannot be read or copied.</exception>
    /// <exception cref="UnauthorizedAccessException">The image cannot be read or copied.</exception>
    public string Import(string sourcePath, string name, IReadOnlySet<string>? reserved = null) {
        Directory.CreateDirectory(FolderPath);
        foreach (var candidate in Candidates(name)) {
            var target = Path.Combine(FolderPath, candidate);
            if (File.Exists(target)) {
                if (SameContent(sourcePath, target)) return candidate;
                continue;
            }
            if (reserved?.Contains(candidate) == true) continue;
            File.Copy(sourcePath, target, overwrite: false);
            Refresh();
            return candidate;
        }
        throw new IOException($"No free name for {name}"); // not reached: the candidates never end
    }

    /// <summary>The name, or "name-2", "name-3"..., that no image here and no name in <paramref name="reserved"/> uses.</summary>
    public string FreeName(string name, IReadOnlySet<string>? reserved = null) =>
        Candidates(name).First(c => reserved?.Contains(c) != true && !File.Exists(Path.Combine(FolderPath, c)));

    /// <summary>File names of the images directly in a folder, sorted; empty when it cannot be read.</summary>
    public static List<string> ListImages(string folder) {
        try {
            if (!Directory.Exists(folder)) return [];
            return Directory.EnumerateFiles(folder)
                .Select(path => Path.GetFileName(path))
                .Where(name => Extensions.Contains(Path.GetExtension(name)))
                .Order(StringComparer.OrdinalIgnoreCase)
                .ToList();
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
            ZuneCommonServices.Log?.Error(e, $"Failed to list the icon folder {folder}");
            return [];
        }
    }

    private static IEnumerable<string> Candidates(string name) {
        yield return name;
        for (var i = 2; ; i++)
            yield return $"{Path.GetFileNameWithoutExtension(name)}-{i}{Path.GetExtension(name)}";
    }

    private static bool SameContent(string a, string b) =>
        new FileInfo(a).Length == new FileInfo(b).Length && File.ReadAllBytes(a).AsSpan().SequenceEqual(File.ReadAllBytes(b));

    // drawing

    /// <summary>Draws an image of the folder inside a rectangle, whole and centered; a "?" when it is missing or unreadable.</summary>
    /// <param name="tint">Packed color, style alpha already applied (<c>ImGui.GetColorU32</c>).</param>
    /// <param name="zoom">1 = the whole image fits, 2 = twice as large, cut at the rectangle.</param>
    /// <param name="offset">Shift of the visible area, in rectangle widths at zoom 1.</param>
    public static void Draw(ImDrawListPtr drawList, CustomIconFolder? folder, string file, Vector2 min, Vector2 max,
        uint tint, float zoom = 1f, Vector2 offset = default) {
        Exception? error = null;
        if (folder?.Resolve(file) is { } path) {
            if (ZuneCommonServices.TextureProvider.GetFromFile(path).TryGetWrap(out var wrap, out error)) {
                var (imageMin, imageMax) = Fit(min, max, wrap.Size, zoom, offset);
                drawList.PushClipRect(min, max, true);
                drawList.AddImage(wrap.Handle, imageMin, imageMax, Vector2.Zero, Vector2.One, tint);
                drawList.PopClipRect();
                return;
            }
            if (error == null)
                return; // still loading
        }

        drawList.AddRect(min, max, ImGui.GetColorU32(ImGuiCol.TextDisabled), 4f * ImGuiHelpers.GlobalScale);
        drawList.AddText((min + max - ImGui.CalcTextSize("?")) / 2, ImGui.GetColorU32(ImGuiCol.TextDisabled), "?");
    }

    /// <summary>Where an image goes to fit a rectangle with its proportions kept, then zoomed and shifted (it may stick out).</summary>
    public static (Vector2 Min, Vector2 Max) Fit(Vector2 min, Vector2 max, Vector2 image, float zoom, Vector2 offset) {
        var box = max - min;
        zoom = MathF.Max(zoom, 0.01f);
        var size = image.X > 0 && image.Y > 0
            ? image * MathF.Min(box.X / image.X, box.Y / image.Y) * zoom
            : box * zoom;
        var center = (min + max) / 2 - offset * box * zoom;
        return (center - size / 2, center + size / 2);
    }
}
