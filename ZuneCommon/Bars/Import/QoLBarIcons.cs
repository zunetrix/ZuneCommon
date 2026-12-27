using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

using ZuneCommon.Ui;

namespace ZuneCommon.Bars;

/// <summary>
/// The custom icons of one QoL Bar import. QoL Bar names them by number: "::-5" is the image 5.png (or 5.jpg...) of its
/// icon folder. Here each becomes an image "qol-5.png" of the host's <see cref="CustomIconFolder"/>.
/// </summary>
public sealed class QoLBarIcons {
    private readonly CustomIconFolder _target;
    private readonly string? _sourceFolder;
    private readonly IReadOnlySet<string> _reserved;
    private readonly Dictionary<uint, string> _names = [];
    private readonly List<string> _missing = [];

    /// <param name="sourceFolder">QoL Bar's icon folder, to copy the images from; null = do not copy: an export string from
    /// someone else has their numbers, and the images with these numbers here may be other ones.</param>
    /// <param name="reserved">Images the existing bars point to: a missing one is not taken by another icon.</param>
    public QoLBarIcons(CustomIconFolder target, string? sourceFolder, IReadOnlySet<string>? reserved = null) {
        _target = target;
        _sourceFolder = sourceFolder;
        _reserved = reserved ?? new HashSet<string>();
    }

    /// <summary>Images the imported bars point to that have to be added by hand.</summary>
    public IReadOnlyList<string> Missing => _missing;

    /// <summary>The image name for QoL Bar's custom icon <paramref name="number"/> (5 for "::-5"), copied when it can be.</summary>
    public string Import(uint number) {
        if (_names.TryGetValue(number, out var known))
            return known;

        var name = Copy(number);
        if (name == null) {
            // never the name of an image already here: it would show that one instead
            name = _target.FreeName($"qol-{number}.png", _reserved);
            _missing.Add(name);
        }
        return _names[number] = name;
    }

    private string? Copy(uint number) {
        if (_sourceFolder == null)
            return null;
        var file = CustomIconFolder.ListImages(_sourceFolder).FirstOrDefault(f =>
            uint.TryParse(Path.GetFileNameWithoutExtension(f), NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n == number);
        if (file == null)
            return null;
        try {
            return _target.Import(Path.Combine(_sourceFolder, file), $"qol-{number}{Path.GetExtension(file).ToLowerInvariant()}", _reserved);
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
            ZuneCommonServices.Log?.Error(e, $"Failed to copy the QoL Bar icon {file}");
            return null;
        }
    }
}
