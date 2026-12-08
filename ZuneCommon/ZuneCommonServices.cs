using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace ZuneCommon;

/// <summary>
/// Dalamud services used by the static helpers of this library (ImUi, Chat, Coroutine, NativeFileDialogs...).
/// Classes with a constructor take what they need as parameters instead.
/// Call <see cref="Initialize"/> once, at the start of the plugin constructor.
/// </summary>
public sealed class ZuneCommonServices {
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IChatGui ChatGui { get; private set; } = null!;
    [PluginService] internal static INotificationManager Notifications { get; private set; } = null!;
    [PluginService] internal static ITextureProvider TextureProvider { get; private set; } = null!;
    [PluginService] internal static IDataManager DataManager { get; private set; } = null!;
    internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;

    public static void Initialize(IDalamudPluginInterface pluginInterface) {
        PluginInterface = pluginInterface;
        pluginInterface.Create<ZuneCommonServices>();
    }
}
