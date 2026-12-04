using System.Threading;
using System.Threading.Tasks;

namespace ZuneCommon.Hosting;

/// <summary>
/// A service with a start/stop lifecycle, run by <see cref="PluginHost"/>.
/// Subscribe to events and start servers in <see cref="StartAsync"/>; undo it in <see cref="StopAsync"/>.
/// Register it as itself and as <see cref="IHostedService"/> (see <c>AddHostedSingleton</c>).
/// </summary>
public interface IHostedService {
    Task StartAsync(CancellationToken cancellationToken);

    Task StopAsync(CancellationToken cancellationToken);
}
