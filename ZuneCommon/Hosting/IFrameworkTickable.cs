using Dalamud.Plugin.Services;

namespace ZuneCommon.Hosting;

/// <summary>
/// A service updated on every Dalamud framework tick. <see cref="PluginHost"/> calls every registered
/// tickable from a single <see cref="IFramework.Update"/> subscription, in registration order.
/// </summary>
public interface IFrameworkTickable {
    void Tick(IFramework framework);
}
