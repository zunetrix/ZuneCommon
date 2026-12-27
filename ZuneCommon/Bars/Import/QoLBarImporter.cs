using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.Json;

using ZuneCommon.Ui;

namespace ZuneCommon.Bars;

/// <summary>A bar found in QoL Bar's configuration file.</summary>
public sealed record QoLBarFileBar(int Index, string Name, int Items, bool Hidden, JsonElement Source);

/// <summary>What an import produced, and what it could not carry over.</summary>
public sealed class QoLBarImportResult {
    public List<BarConfig> Bars { get; } = [];

    /// <summary>One line per thing that was dropped or changed: "5 buttons use //m, which does not run here".</summary>
    public List<string> Notes { get; } = [];
}

/// <summary>
/// Converts QoL Bar bars and shortcuts into <see cref="BarConfig"/>: from an export string (QoL Bar's Export button:
/// Base64 of GZip-compressed JSON) or from its configuration file. Written from the format, not from its code.
/// What has no equivalent here (conditions, hotkeys, docking, some icon options...) is dropped and listed in the notes.
/// </summary>
public static class QoLBarImporter {
    // QoL Bar enums, by declaration order
    private const int TypeCommand = 0, TypeCategory = 1, TypeSpacer = 2;
    private const int DockTop = 0, DockRight = 1, DockBottom = 2, DockLeft = 3, DockUndocked = 4;
    private const int VisibilitySlide = 0;

    /// <summary>
    /// QoL Bar icon buttons are one text line high: its 17 px font plus the frame padding (3 px above and below with
    /// Dalamud's style). The icon size here is set directly, so imported bars get that instead of the default.
    /// </summary>
    public const float IconSize = 23;

    /// <summary>Reads an export string of a bar or of a single shortcut (which becomes a bar with that one item).</summary>
    /// <param name="screen">Game window size, to turn QoL Bar's relative positions into pixels.</param>
    /// <param name="monitor">Size of the main monitor: QoL Bar places an undocked bar in fractions of it; null = <paramref name="screen"/>.</param>
    /// <param name="icons">Brings the custom icons ("::-5") in; null = they are dropped.</param>
    /// <exception cref="FormatException">Not a QoL Bar export string, or an old format.</exception>
    public static QoLBarImportResult FromExportString(string text, Vector2 screen, Vector2? monitor = null, QoLBarIcons? icons = null) {
        string json;
        try {
            var bytes = Convert.FromBase64String(text.Trim());
            using var input = new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress);
            using var reader = new StreamReader(input, Encoding.UTF8);
            json = reader.ReadToEnd();
        } catch (Exception e) when (e is FormatException or InvalidDataException) {
            throw new FormatException("This is not a QoL Bar export string (use the Export button of QoL Bar).", e);
        }

        using var document = ParseJson(json);
        var root = document.RootElement;
        var result = new QoLBarImportResult();
        var notes = new Notes(icons);

        if (TryGet(root, "b2", out var bar)) {
            result.Bars.Add(ConvertBar(bar, screen, monitor ?? screen, notes));
        } else if (TryGet(root, "s2", out var shortcut)) {
            var item = ConvertShortcut(shortcut, notes);
            result.Bars.Add(new BarConfig {
                Name = item.Label.Length > 0 ? item.Label : "QoL Bar shortcut",
                Items = [item],
            });
        } else if (TryGet(root, "b1", out _) || TryGet(root, "s1", out _)) {
            throw new FormatException("This export string uses an old QoL Bar format: import it in QoL Bar and export it again.");
        } else if (TryGet(root, "cs", out _)) {
            throw new FormatException("This export string is a QoL Bar condition set, not a bar.");
        } else {
            throw new FormatException("This export string has no bar or shortcut.");
        }

        result.Notes.AddRange(notes.Lines());
        return result;
    }

    /// <summary>The bars of QoL Bar's configuration file (QoLBar.json), to pick from.</summary>
    /// <exception cref="FormatException">The file is not a QoL Bar configuration.</exception>
    public static List<QoLBarFileBar> ReadConfig(string json) {
        using var document = ParseJson(json);
        if (!TryGet(document.RootElement, "BarCfgs", out var bars) || bars.ValueKind != JsonValueKind.Array)
            throw new FormatException("This file has no QoL Bar bars (BarCfgs).");
        return bars.EnumerateArray()
            .Select((bar, i) => new QoLBarFileBar(i, Str(bar, "n", string.Empty), CountItems(bar), Bool(bar, "h", false), bar.Clone()))
            .ToList();
    }

    /// <summary>Converts bars picked from <see cref="ReadConfig"/>.</summary>
    /// <inheritdoc cref="FromExportString" path="/param[@name='screen' or @name='monitor' or @name='icons']"/>
    public static QoLBarImportResult FromConfig(IEnumerable<QoLBarFileBar> bars, Vector2 screen, Vector2? monitor = null, QoLBarIcons? icons = null) {
        var result = new QoLBarImportResult();
        var notes = new Notes(icons);
        foreach (var bar in bars)
            result.Bars.Add(ConvertBar(bar.Source, screen, monitor ?? screen, notes));
        result.Notes.AddRange(notes.Lines());
        return result;
    }

    // conversion

    internal static BarConfig ConvertBar(JsonElement source, Vector2 screen, Vector2 monitor, Notes notes) {
        var bar = new BarConfig {
            Name = Str(source, "n", string.Empty),
            Enabled = !Bool(source, "h", false),
            Locked = Bool(source, "l", false),
            ClickThrough = Bool(source, "cT", false),
            Layout = new BarLayout {
                Columns = Int(source, "co", 0),
                ButtonWidth = Int(source, "bW", 100),
                IconSize = IconSize,
                Scale = Float(source, "s", 1f),
                FontScale = Float(source, "fS", 1f),
                Spacing = Point(source, "sp", new BarPoint(8, 4)),
                NoBackground = Bool(source, "nB", false),
            },
            Placement = Placement(source, screen, monitor),
            // QoL Bar opens categories away from the edge the bar is docked to
            SubmenuDirection = Int(source, "d", DockBottom) switch {
                DockTop => BarSubmenuDirection.Below,
                DockBottom => BarSubmenuDirection.Above,
                DockLeft => BarSubmenuDirection.Right,
                DockRight => BarSubmenuDirection.Left,
                _ => BarSubmenuDirection.Auto,
            },
        };
        if (bar.Name.Length == 0) bar.Name = "QoL Bar";

        if (!bar.Enabled) notes.HiddenBars++;
        if (Int(source, "c", -1) >= 0) notes.Conditions++;
        if (Int(source, "k", 0) != 0) notes.Hotkeys++;
        var dock = Int(source, "d", DockBottom);
        if (dock != DockUndocked) notes.DockedBars++;
        if (dock != DockUndocked && Int(source, "v", 2) == VisibilitySlide) notes.SlidingBars++;

        bar.Items = ConvertList(source, notes);
        return bar;
    }

    private static List<BarItem> ConvertList(JsonElement owner, Notes notes) =>
        TryGet(owner, "sL", out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Select(s => ConvertShortcut(s, notes)).ToList()
            : [];

    internal static BarItem ConvertShortcut(JsonElement source, Notes notes) {
        var type = Int(source, "t", TypeCommand);
        var item = new BarItem {
            Color = UInt(source, "cl", 0xFFFFFFFF),
        };

        ParseName(Str(source, "n", string.Empty), out var label, out var tooltip, out var iconId, out var iconArgs);
        item.Label = label;
        item.Tooltip = tooltip;
        IconPick? pick = iconId switch {
            >= 0 => new IconPick((uint)iconId.Value),
            < 0 when notes.Icons != null => new IconPick(0, notes.Icons.Import((uint)-(long)iconId.Value)),
            _ => null,
        };
        if (iconId < 0 && pick == null) notes.CustomIcons++;
        if (pick is { } picked) {
            item.Icon = new BarIcon {
                Pick = picked,
                Zoom = Float(source, "iZ", 1f),
                Offset = Point(source, "iO", new BarPoint(0, 0)),
                HighRes = iconArgs.Contains('h'),
            };
            if (iconArgs.Any(c => c is 'g' or 'r' or 'f' or 'n')) notes.IconOptions++;
        }

        if (Int(source, "k", 0) != 0) notes.Hotkeys++;
        if (Float(source, "iR", 0f) != 0f) notes.IconRotations++;
        if (Int(source, "clA", 0) != 0) notes.ColorAnimations++;
        if (UInt(source, "cdA", 0) != 0) notes.Cooldowns++;

        var mode = Int(source, "m", 0);
        switch (type) {
            case TypeSpacer:
                item.Kind = BarItemKind.Spacer;
                break;
            case TypeCategory:
                item.Kind = BarItemKind.Submenu;
                item.Submenu = new BarSubmenu {
                    Layout = new BarLayout {
                        Columns = Int(source, "cC", 1),
                        ButtonWidth = Int(source, "cW", 140),
                        IconSize = IconSize,
                        Scale = Float(source, "cS", 1f),
                        FontScale = Float(source, "cF", 1f),
                        Spacing = Point(source, "cSp", new BarPoint(8, 4)),
                        NoBackground = Bool(source, "cNB", false),
                    },
                    StayOpen = Bool(source, "cSO", false),
                    OpenOnHover = Bool(source, "cH", false),
                    CloseOnLeave = Bool(source, "cHC", false),
                    Items = ConvertList(source, notes),
                };
                if (mode != 0) notes.CategoryModes++;
                if (Str(source, "c", string.Empty).Trim().Length > 0) notes.CategoryCommands++;
                break;
            default:
                item.Kind = BarItemKind.Button;
                item.Command = Str(source, "c", string.Empty).Replace("\r\n", "\n");
                item.Mode = mode switch { 1 => BarCommandMode.Cycle, 2 => BarCommandMode.Random, _ => BarCommandMode.All };
                // raw lines: BarCommandText.Lines drops // comments, and //m looks like one
                if (item.Command.Split('\n').Any(l => l.TrimStart().StartsWith("//m", StringComparison.OrdinalIgnoreCase)))
                    notes.GameMacros++;
                break;
        }
        return item;
    }

    /// <summary>
    /// QoL Bar names: "text##tooltip" for a text button, "label::[args]iconId##tooltip" for an icon, where the args are
    /// letters (f, n, l, h, g, r) before the icon id.
    /// </summary>
    internal static void ParseName(string name, out string label, out string tooltip, out int? iconId, out string iconArgs) {
        iconId = null;
        iconArgs = string.Empty;
        var hash = name.IndexOf("##", StringComparison.Ordinal);
        tooltip = hash >= 0 ? name[(hash + 2)..] : string.Empty;
        var shown = hash >= 0 ? name[..hash] : name;

        var colons = shown.IndexOf("::", StringComparison.Ordinal);
        if (colons < 0) {
            label = shown;
            return;
        }

        var subName = shown[..colons];
        var icon = shown[(colons + 2)..];
        var start = 0;
        while (start < icon.Length && "fnlhgr".Contains(icon[start])) start++;
        iconArgs = icon[..start];
        // negative = a custom icon; 0 is an icon of the game
        if (int.TryParse(icon[start..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var id)) iconId = id;

        // the icon button shows no text here: its label is the tooltip title
        label = subName.Length > 0 ? subName : tooltip;
        if (label == tooltip) tooltip = string.Empty;
        if (iconId == null) label = label.Length > 0 ? label : shown;
    }

    /// <summary>The pixel position below, also as a fraction of the game window: the bar follows a resize of the window.</summary>
    private static BarPlacement Placement(JsonElement source, Vector2 screen, Vector2 monitor) {
        var placement = new BarPlacement();
        placement.SetScreenPosition(Position(source, screen, monitor).ToVector2(), Vector2.Zero, screen);
        return placement;
    }

    /// <summary>
    /// Pixel position in the game window from QoL Bar's: a fraction of the game window from the edge the bar is docked to,
    /// or, undocked, a fraction of the main monitor from the top-left corner (as QoL Bar places it). The bar size is unknown
    /// here, so a docked position is approximate.
    /// </summary>
    private static BarPoint Position(JsonElement source, Vector2 screen, Vector2 monitor) {
        var p = Point(source, "p", new BarPoint(0, 0));
        var align = Int(source, "a", 1) switch { 0 => 0f, 2 => 1f, _ => 0.5f };
        var dock = Int(source, "d", DockBottom);
        var offset = p.ToVector2() * (dock == DockUndocked ? monitor : screen);
        var position = dock switch {
            DockTop => new Vector2(screen.X * align, 0) + offset,
            DockRight => new Vector2(screen.X, screen.Y * align) + offset,
            DockLeft => new Vector2(0, screen.Y * align) + offset,
            DockUndocked => offset,
            _ => new Vector2(screen.X * align, screen.Y) + offset,
        };
        // keep a corner of it on the screen
        var margin = new Vector2(80, 40);
        position = Vector2.Clamp(position, Vector2.Zero, Vector2.Max(Vector2.Zero, screen - margin));
        return new BarPoint(MathF.Round(position.X), MathF.Round(position.Y));
    }

    private static int CountItems(JsonElement owner) {
        if (!TryGet(owner, "sL", out var list) || list.ValueKind != JsonValueKind.Array) return 0;
        return list.EnumerateArray().Sum(s => 1 + CountItems(s));
    }

    // JSON helpers: QoL Bar leaves out values equal to their default, so every read has one

    private static JsonDocument ParseJson(string json) {
        try {
            return JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        } catch (JsonException e) {
            throw new FormatException("The QoL Bar data is not valid JSON.", e);
        }
    }

    private static bool TryGet(JsonElement e, string name, out JsonElement value) {
        value = default;
        return e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out value) && value.ValueKind != JsonValueKind.Null;
    }

    private static string Str(JsonElement e, string name, string fallback) =>
        TryGet(e, name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? fallback : fallback;

    private static bool Bool(JsonElement e, string name, bool fallback) =>
        TryGet(e, name, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : fallback;

    private static int Int(JsonElement e, string name, int fallback) =>
        TryGet(e, name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : fallback;

    private static uint UInt(JsonElement e, string name, uint fallback) =>
        TryGet(e, name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetUInt32(out var i) ? i : fallback;

    private static float Float(JsonElement e, string name, float fallback) =>
        TryGet(e, name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetSingle() : fallback;

    /// <summary>A [x, y] array (Spacing, IconOffset, Position).</summary>
    private static BarPoint Point(JsonElement e, string name, BarPoint fallback) {
        if (!TryGet(e, name, out var v)) return fallback;
        // full exports may wrap arrays: { "$type": ..., "$values": [...] }
        if (v.ValueKind == JsonValueKind.Object && v.TryGetProperty("$values", out var values)) v = values;
        if (v.ValueKind != JsonValueKind.Array || v.GetArrayLength() < 2) return fallback;
        return new BarPoint(v[0].GetSingle(), v[1].GetSingle());
    }

    /// <summary>Counts what was dropped, then words it.</summary>
    internal sealed class Notes(QoLBarIcons? icons) {
        public QoLBarIcons? Icons { get; } = icons;
        public int HiddenBars, Conditions, Hotkeys, DockedBars, SlidingBars;
        public int IconOptions, IconRotations, ColorAnimations, Cooldowns, CustomIcons;
        public int CategoryModes, CategoryCommands, GameMacros;

        public IEnumerable<string> Lines() {
            if (HiddenBars > 0) yield return $"{HiddenBars} bar(s) were hidden in QoL Bar: imported turned off.";
            if (Conditions > 0) yield return $"{Conditions} bar condition set(s) not converted: set a condition in the bar editor if needed.";
            if (Hotkeys > 0) yield return $"{Hotkeys} hotkey(s) dropped.";
            if (DockedBars > 0) yield return $"{DockedBars} bar(s) were docked to a screen edge: placed near it, drag them where you want.";
            if (SlidingBars > 0) yield return $"{SlidingBars} bar(s) slid in on hover: they are always shown here.";
            if (CategoryModes > 0) yield return $"{CategoryModes} categor(ies) ran one of their buttons (incremental / random): they open as a submenu.";
            if (CategoryCommands > 0) yield return $"{CategoryCommands} categor(ies) had a command of their own: dropped.";
            if (GameMacros > 0) yield return $"{GameMacros} button(s) use //m (QoL Bar's game macro syntax), which does not run here: edit them.";
            if (CustomIcons > 0) yield return $"{CustomIcons} custom icon(s) dropped.";
            if (Icons is { Missing.Count: > 0 }) yield return $"{Icons.Missing.Count} custom icon(s) without their image: put {string.Join(", ", Icons.Missing)} in the icon folder (bar editor > Custom image... > Open folder).";
            if (IconOptions > 0) yield return $"{IconOptions} icon(s) with frame / grayscale / flip options: shown plain.";
            if (IconRotations > 0) yield return $"{IconRotations} icon rotation(s) dropped.";
            if (ColorAnimations > 0) yield return $"{ColorAnimations} color animation(s) dropped.";
            if (Cooldowns > 0) yield return $"{Cooldowns} cooldown display(s) dropped.";
        }
    }
}
