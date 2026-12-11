using System;
using System.Collections.Generic;

using Dalamud.Plugin;
using Dalamud.Plugin.Services;

using Microsoft.Extensions.DependencyInjection;

using ZuneCommon.Commands;
using ZuneCommon.Game.Party;
using ZuneCommon.Ipc;
using ZuneCommon.Peers;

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
    /// Lets a class take <see cref="Lazy{T}"/> of a service and resolve it on first use. For a dependency
    /// that would close a cycle: two services that call each other, but not from their constructors.
    /// </summary>
    public static IServiceCollection AddLazyResolution(this IServiceCollection services) {
        services.AddTransient(typeof(Lazy<>), typeof(LazyService<>));
        return services;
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

    /// <summary>
    /// Registers <see cref="PartyService"/> as <see cref="IPartyService"/> and as a tickable. Needs the services of
    /// <see cref="AddDalamudServices"/>. Register it before the tickables that read the party.
    /// </summary>
    public static IServiceCollection AddPartyService(this IServiceCollection services) {
        services.AddTickableSingleton<PartyService>();
        return services.AddSingleton<IPartyService>(sp => sp.GetRequiredService<PartyService>());
    }

    /// <summary>
    /// Registers <see cref="PeerNetwork"/> (singleton and tickable) with the options <paramref name="options"/> builds.
    /// Needs <see cref="AddPartyService"/>, registered before it.
    /// </summary>
    public static IServiceCollection AddPeerNetwork(this IServiceCollection services, Func<IServiceProvider, PeerNetworkOptions> options) {
        services.AddSingleton(sp => new PeerNetwork(
            options(sp),
            sp.GetRequiredService<IClientState>(),
            sp.GetRequiredService<IPlayerState>(),
            sp.GetRequiredService<IPartyService>(),
            sp.GetRequiredService<IPluginLog>()));
        return services.AddSingleton<IFrameworkTickable>(sp => sp.GetRequiredService<PeerNetwork>());
    }

    /// <summary>
    /// Registers <typeparamref name="T"/> as a singleton and also as <see cref="IIpcHandler"/> (same instance),
    /// so the plugin can hand every handler to <see cref="IpcBus{TMessage, TType}.RegisterHandlers(IEnumerable{IIpcHandler})"/>.
    /// </summary>
    public static IServiceCollection AddIpcHandler<T>(this IServiceCollection services)
        where T : class, IIpcHandler {
        services.AddSingleton<T>();
        return services.AddSingleton<IIpcHandler>(sp => sp.GetRequiredService<T>());
    }

    /// <summary>
    /// Registers <typeparamref name="T"/>, built by <paramref name="factory"/>, as a singleton and also as
    /// <see cref="IIpcHandler"/> (same instance). For handlers that are not yet built by constructor injection.
    /// </summary>
    public static IServiceCollection AddIpcHandler<T>(this IServiceCollection services, Func<IServiceProvider, T> factory)
        where T : class, IIpcHandler {
        services.AddSingleton(factory);
        return services.AddSingleton<IIpcHandler>(sp => sp.GetRequiredService<T>());
    }

    /// <summary>
    /// Registers <typeparamref name="T"/> as a singleton and also as <see cref="ISubcommandGroup"/> (same instance).
    /// Groups are listed by "help" in registration order.
    /// </summary>
    public static IServiceCollection AddSubcommandGroup<T>(this IServiceCollection services)
        where T : class, ISubcommandGroup {
        services.AddSingleton<T>();
        return services.AddSingleton<ISubcommandGroup>(sp => sp.GetRequiredService<T>());
    }

    /// <summary>
    /// Registers <typeparamref name="T"/>, built by <paramref name="factory"/>, as a singleton and also as
    /// <see cref="ISubcommandGroup"/> (same instance). For groups that are not yet built by constructor injection.
    /// </summary>
    public static IServiceCollection AddSubcommandGroup<T>(this IServiceCollection services, Func<IServiceProvider, T> factory)
        where T : class, ISubcommandGroup {
        services.AddSingleton(factory);
        return services.AddSingleton<ISubcommandGroup>(sp => sp.GetRequiredService<T>());
    }
}
