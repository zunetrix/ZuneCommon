using System;

using Dalamud.Plugin;
using Dalamud.Plugin.Services;

using Microsoft.Extensions.DependencyInjection;

namespace ZuneCommon.Hosting;

public static class ServiceCollectionExtensions {
    /// <summary>
    /// Registers a Dalamud service (e.g. <see cref="IFramework"/>) resolved from the plugin interface,
    /// so classes can take it as a constructor parameter.
    /// </summary>
    public static IServiceCollection AddDalamudService<T>(this IServiceCollection services, IDalamudPluginInterface pluginInterface)
        where T : class {
        return services.AddSingleton(_ =>
            pluginInterface.GetService(typeof(T)) as T
            ?? throw new InvalidOperationException($"Dalamud service {typeof(T).Name} is not available"));
    }

    /// <summary>
    /// Registers the plugin interface and the Dalamud services most plugins use.
    /// Add others with <see cref="AddDalamudService{T}"/>.
    /// </summary>
    public static IServiceCollection AddDalamudServices(this IServiceCollection services, IDalamudPluginInterface pluginInterface) {
        services.AddSingleton(pluginInterface);
        services.AddSingleton(pluginInterface.UiBuilder);
        return services
            .AddDalamudService<IPluginLog>(pluginInterface)
            .AddDalamudService<IFramework>(pluginInterface)
            .AddDalamudService<IClientState>(pluginInterface)
            .AddDalamudService<IPlayerState>(pluginInterface)
            .AddDalamudService<IObjectTable>(pluginInterface)
            .AddDalamudService<IPartyList>(pluginInterface)
            .AddDalamudService<ICondition>(pluginInterface)
            .AddDalamudService<IChatGui>(pluginInterface)
            .AddDalamudService<ICommandManager>(pluginInterface)
            .AddDalamudService<IDataManager>(pluginInterface)
            .AddDalamudService<IGameGui>(pluginInterface)
            .AddDalamudService<ITextureProvider>(pluginInterface)
            .AddDalamudService<IGameInteropProvider>(pluginInterface)
            .AddDalamudService<ISigScanner>(pluginInterface)
            .AddDalamudService<IKeyState>(pluginInterface)
            .AddDalamudService<IToastGui>(pluginInterface)
            .AddDalamudService<INotificationManager>(pluginInterface);
    }

    /// <summary>
    /// Registers <typeparamref name="T"/> as a singleton and also as <see cref="IHostedService"/>
    /// (same instance), so <see cref="PluginHost"/> starts and stops it.
    /// </summary>
    public static IServiceCollection AddHostedSingleton<T>(this IServiceCollection services)
        where T : class, IHostedService {
        services.AddSingleton<T>();
        return services.AddSingleton<IHostedService>(sp => sp.GetRequiredService<T>());
    }

    /// <summary>
    /// Registers <typeparamref name="T"/> as a singleton and also as <see cref="IFrameworkTickable"/> (same instance).
    /// </summary>
    public static IServiceCollection AddTickableSingleton<T>(this IServiceCollection services)
        where T : class, IFrameworkTickable {
        services.AddSingleton<T>();
        return services.AddSingleton<IFrameworkTickable>(sp => sp.GetRequiredService<T>());
    }
}
