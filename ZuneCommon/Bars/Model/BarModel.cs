using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace ZuneCommon.Bars;

/// <summary>
/// One bar of buttons. Bars are shared by every client of a host; <see cref="Condition"/> decides where it shows.
/// Every member is a property, so the host's serializer does not need IncludeFields.
/// </summary>
public sealed class BarConfig
{
    [JsonPropertyName("id")]
    public Guid Id { get; set; } = Guid.NewGuid();

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;

    /// <summary>Expression for the host's <see cref="IBarConditionEvaluator"/>; empty = always shown.</summary>
    [JsonPropertyName("condition")]
    public string Condition { get; set; } = string.Empty;

    [JsonPropertyName("placement")]
    public BarPlacement Placement { get; set; } = new();

    [JsonPropertyName("layout")]
    public BarLayout Layout { get; set; } = new();

    /// <summary>The bar cannot be dragged.</summary>
    [JsonPropertyName("locked")]
    public bool Locked { get; set; }

    /// <summary>Mouse input goes through the bar to the game; its buttons cannot be clicked.</summary>
    [JsonPropertyName("clickThrough")]
    public bool ClickThrough { get; set; }

    /// <summary>Side where the submenus of this bar open, unless a submenu sets its own <see cref="BarSubmenu.Direction"/>.</summary>
    [JsonPropertyName("submenuDirection")]
    public BarSubmenuDirection SubmenuDirection { get; set; } = BarSubmenuDirection.Auto;

    [JsonPropertyName("items")]
    public List<BarItem> Items { get; set; } = [];
}

/// <summary>Where a submenu opens, next to the button that opens it.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<BarSubmenuDirection>))]
public enum BarSubmenuDirection
{
    /// <summary>Above when the button is in the lower half of the screen, below otherwise.</summary>
    Auto,
    Above,
    Below,
    Left,
    Right,
    /// <summary>At the mouse cursor, over the button.</summary>
    AtMouse,
}

[JsonConverter(typeof(JsonStringEnumConverter<BarItemKind>))]
public enum BarItemKind
{
    Button,
    Submenu,
    Spacer,
}

/// <summary>Which lines of <see cref="BarItem.Command"/> a click runs.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<BarCommandMode>))]
public enum BarCommandMode
{
    /// <summary>Every line, in order.</summary>
    All,
    /// <summary>One line per click: the first, then the next, wrapping around.</summary>
    Cycle,
    /// <summary>One random line per click.</summary>
    Random,
}

public sealed class BarItem
{
    [JsonPropertyName("id")]
    public Guid Id { get; set; } = Guid.NewGuid();

    [JsonPropertyName("kind")]
    public BarItemKind Kind { get; set; } = BarItemKind.Button;

    /// <summary>Text of a button without icon, and the tooltip title of one with an icon.</summary>
    [JsonPropertyName("label")]
    public string Label { get; set; } = string.Empty;

    [JsonPropertyName("tooltip")]
    public string Tooltip { get; set; } = string.Empty;

    /// <summary>Null: a text button.</summary>
    [JsonPropertyName("icon")]
    public BarIcon? Icon { get; set; }

    /// <summary>Text color of a text button, tint of an icon (ABGR, as ImGui).</summary>
    [JsonPropertyName("color")]
    public uint Color { get; set; } = 0xFFFFFFFF;

    /// <summary>Background of this button (ABGR); null = its bar's or submenu's <see cref="BarLayout.ButtonColor"/>.</summary>
    [JsonPropertyName("buttonColor")]
    public uint? ButtonColor { get; set; }

    /// <summary>One or more lines, run by the host's <see cref="IBarCommandRunner"/>. Lines starting with // are comments.</summary>
    [JsonPropertyName("command")]
    public string Command { get; set; } = string.Empty;

    [JsonPropertyName("mode")]
    public BarCommandMode Mode { get; set; } = BarCommandMode.All;

    /// <summary>
    /// Width and height of a <see cref="BarItemKind.Spacer"/>, before scaling. 0 on an axis = automatic:
    /// half an icon (or the text button width) across, one frame high.
    /// </summary>
    [JsonPropertyName("spacerSize")]
    public BarPoint SpacerSize { get; set; } = new(0, 0);

    /// <summary>Expression for the host's <see cref="IBarConditionEvaluator"/>; empty = always shown.</summary>
    [JsonPropertyName("condition")]
    public string Condition { get; set; } = string.Empty;

    /// <summary>Items and layout of a <see cref="BarItemKind.Submenu"/>.</summary>
    [JsonPropertyName("submenu")]
    public BarSubmenu? Submenu { get; set; }
}

public sealed class BarSubmenu
{
    /// <summary>The same layout type as a bar.</summary>
    [JsonPropertyName("layout")]
    public BarLayout Layout { get; set; } = new() { Columns = 1 };

    /// <summary>Side where this submenu opens; null = inherit: the parent submenu's side, or the bar's <see cref="BarConfig.SubmenuDirection"/>.</summary>
    [JsonPropertyName("direction")]
    public BarSubmenuDirection? Direction { get; set; }

    /// <summary>Opens when the mouse is over its button, without a click.</summary>
    [JsonPropertyName("openOnHover")]
    public bool OpenOnHover { get; set; }

    /// <summary>Closes shortly after the mouse leaves both its button and the submenu (and the submenus open inside it).</summary>
    [JsonPropertyName("closeOnLeave")]
    public bool CloseOnLeave { get; set; }

    /// <summary>Clicking a button inside does not close the submenu.</summary>
    [JsonPropertyName("stayOpen")]
    public bool StayOpen { get; set; }

    [JsonPropertyName("items")]
    public List<BarItem> Items { get; set; } = [];
}

/// <summary>
/// Where a bar is. <see cref="Relative"/> keeps it at the same place of the game window when the window is resized, and
/// on clients with other window sizes; <see cref="Position"/> is the fallback for bars saved before it existed.
/// Read and write it with <see cref="ScreenPosition"/> and <see cref="SetScreenPosition"/>.
/// </summary>
public sealed class BarPlacement
{
    /// <summary>Top-left corner of the bar, in pixels, on the client that placed it last.</summary>
    [JsonPropertyName("position")]
    public BarPoint Position { get; set; } = new(200, 200);

    /// <summary>Top-left corner of the bar as a fraction of the game window (0..1 on each axis); null = use <see cref="Position"/>.</summary>
    [JsonPropertyName("relative")]
    public BarPoint? Relative { get; set; }

    /// <summary>Top-left corner in screen pixels, in the game window at <paramref name="windowPos"/> of <paramref name="windowSize"/>.</summary>
    public System.Numerics.Vector2 ScreenPosition(System.Numerics.Vector2 windowPos, System.Numerics.Vector2 windowSize) =>
        Relative is { } r && windowSize.X > 0 && windowSize.Y > 0
            ? windowPos + r.ToVector2() * windowSize
            : Position.ToVector2();

    /// <summary>Places the top-left corner at <paramref name="screenPosition"/> (pixels) of the game window given.</summary>
    public void SetScreenPosition(System.Numerics.Vector2 screenPosition, System.Numerics.Vector2 windowPos, System.Numerics.Vector2 windowSize) {
        Position = BarPoint.From(screenPosition);
        Relative = windowSize.X > 0 && windowSize.Y > 0
            ? BarPoint.From((screenPosition - windowPos) / windowSize)
            : null;
    }
}

public sealed class BarLayout
{
    /// <summary>Items per row; 0 = all on one row.</summary>
    [JsonPropertyName("columns")]
    public int Columns { get; set; }

    /// <summary>Width of text buttons, before scaling; 0 = fit the label.</summary>
    [JsonPropertyName("buttonWidth")]
    public float ButtonWidth { get; set; }

    /// <summary>Side of icon buttons, before scaling.</summary>
    [JsonPropertyName("iconSize")]
    public float IconSize { get; set; } = 40;

    [JsonPropertyName("scale")]
    public float Scale { get; set; } = 1;

    [JsonPropertyName("fontScale")]
    public float FontScale { get; set; } = 1;

    /// <summary>Gap between items, before scaling.</summary>
    [JsonPropertyName("spacing")]
    public BarPoint Spacing { get; set; } = new(4, 4);

    [JsonPropertyName("noBackground")]
    public bool NoBackground { get; set; }

    /// <summary>Color behind the items (ABGR, as ImGui; its alpha makes it see-through); null = the theme's.</summary>
    [JsonPropertyName("backgroundColor")]
    public uint? BackgroundColor { get; set; }

    /// <summary>Background of the buttons (ABGR); null = the theme's. A button can set its own <see cref="BarItem.ButtonColor"/>.</summary>
    [JsonPropertyName("buttonColor")]
    public uint? ButtonColor { get; set; }

    /// <summary>Opacity of everything drawn (background, buttons, icons, text): 1 = opaque.</summary>
    [JsonPropertyName("opacity")]
    public float Opacity { get; set; } = 1;
}

public sealed class BarIcon
{
    /// <summary>Icon of the game; 0 is an icon too. Not used when <see cref="File"/> is set.</summary>
    [JsonPropertyName("id")]
    public uint IconId { get; set; }

    /// <summary>Image of the host's <see cref="Ui.CustomIconFolder"/> ("heal.png"); null = the game icon <see cref="IconId"/>.</summary>
    [JsonPropertyName("file")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? File { get; set; }

    [JsonIgnore]
    public bool IsCustom => !string.IsNullOrEmpty(File);

    /// <summary>What is shown: the game icon or the image. Setting it keeps zoom and offset, and never leaves both set.</summary>
    [JsonIgnore]
    public Ui.IconPick Pick {
        get => IsCustom ? new Ui.IconPick(0, File) : new Ui.IconPick(IconId);
        set {
            File = string.IsNullOrEmpty(value.File) ? null : value.File;
            IconId = File == null ? value.IconId : 0;
        }
    }

    /// <summary>1 = whole icon; 2 = the center half.</summary>
    [JsonPropertyName("zoom")]
    public float Zoom { get; set; } = 1;

    /// <summary>Shift of the visible area, in icon widths (0.1 = a tenth of the icon).</summary>
    [JsonPropertyName("offset")]
    public BarPoint Offset { get; set; } = new(0, 0);

    [JsonPropertyName("hr")]
    public bool HighRes { get; set; } = false;
}

/// <summary>
/// A 2D value. Not <see cref="System.Numerics.Vector2"/>: its X and Y are fields, which System.Text.Json skips by default.
/// </summary>
public readonly record struct BarPoint(
    [property: JsonPropertyName("x")] float X,
    [property: JsonPropertyName("y")] float Y)
{
    public System.Numerics.Vector2 ToVector2() => new(X, Y);

    public static BarPoint From(System.Numerics.Vector2 v) => new(v.X, v.Y);
}
