namespace ZuneCommon.Ui;

/// <summary>
/// ImGui ids for windows built by ZuneCommon. Every Dalamud plugin draws in the same ImGui context, so two
/// plugins that both use ZuneCommon would otherwise share (and draw into) one window. Each plugin loads its
/// own copy of ZuneCommon, so the plugin's internal name set at <see cref="ZuneCommonServices.Initialize"/> tells them apart.
/// </summary>
public static class WindowIds {
    /// <summary>The <c>###</c> id part for <paramref name="id"/>, unique to the plugin using this copy of ZuneCommon.</summary>
    public static string For(string id) => $"###{ZuneCommonServices.PluginInterface?.InternalName ?? "Zune"}_{id}";
}
