using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Dalamud.Plugin.Services;

using Microsoft.Extensions.DependencyInjection;

namespace ZuneCommon.Hosting;

/// <summary>
/// Runs the lifecycle of the plugin's services:
/// starts every <see cref="IHostedService"/> in registration order, then drives every <see cref="IFrameworkTickable"/>
/// from one framework update; on stop, unsubscribes and stops the services in reverse order.
/// Disposing the services is left to the <see cref="IServiceProvider"/> that built them.
/// </summary>
public sealed class PluginHost {
    private readonly IServiceProvider _services;
    private readonly IFramework _framework;
    private readonly IPluginLog _log;
    private IReadOnlyList<IHostedService> _hostedServices = [];
    private IReadOnlyList<IFrameworkTickable> _tickables = [];
    private bool _started;

    public PluginHost(IServiceProvider services) {
        _services = services;
        _framework = services.GetRequiredService<IFramework>();
        _log = services.GetRequiredService<IPluginLog>();
    }

    public async Task StartAsync(CancellationToken cancellationToken = default) {
        if (_started) return;
        _started = true;

        _hostedServices = _services.GetServices<IHostedService>().ToList();
        foreach (var service in _hostedServices) {
            cancellationToken.ThrowIfCancellationRequested();
            await service.StartAsync(cancellationToken).ConfigureAwait(false);
        }

        _tickables = _services.GetServices<IFrameworkTickable>().ToList();
        if (_tickables.Count > 0)
            _framework.Update += OnFrameworkUpdate;
    }

    public async Task StopAsync(CancellationToken cancellationToken = default) {
        if (!_started) return;
        _started = false;

        _framework.Update -= OnFrameworkUpdate;

        for (var i = _hostedServices.Count - 1; i >= 0; i--) {
            var service = _hostedServices[i];
            try {
                await service.StopAsync(cancellationToken).ConfigureAwait(false);
            } catch (Exception ex) {
                _log.Error(ex, $"PluginHost: error stopping {service.GetType().Name}");
            }
        }
    }

    private void OnFrameworkUpdate(IFramework framework) {
        foreach (var tickable in _tickables) {
            try {
                tickable.Tick(framework);
            } catch (Exception ex) {
                _log.Error(ex, $"PluginHost: error in {tickable.GetType().Name}.Tick");
            }
        }
    }
}
