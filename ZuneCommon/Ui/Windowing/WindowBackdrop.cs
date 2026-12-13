using System.Numerics;

namespace ZuneCommon.Ui;

/// <summary>
/// Something drawn behind host windows (a seasonal animation). A host window calls <see cref="IWindowBackdrop.BeginWindow"/>
/// first thing in its Draw and <see cref="IWindowBackdrop.EndWindow"/> last; opaque panels inside it (the sidebar)
/// call <see cref="IWindowBackdrop.DrawPanel"/> before their items, since they would hide what the window drew.
/// </summary>
public interface IWindowBackdrop {
    /// <param name="key">Unique per host window: each host has its own scene, sized to it.</param>
    void BeginWindow(string key);

    void EndWindow();

    /// <summary>Inside an opaque panel of the current host window, before its items. Ignored outside a host.</summary>
    void DrawPanel(string panelKey, Vector2 pos, Vector2 size, bool collapsed);
}

/// <summary>The plugin's backdrop, used by ZuneCommon's sidebar and detached page windows. Each plugin loads its own copy of ZuneCommon.</summary>
public static class WindowBackdrop {
    public static IWindowBackdrop? Current { get; set; }
}
