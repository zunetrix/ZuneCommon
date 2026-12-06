using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace ZuneCommon.Web;

public sealed record ActiveClient(string UserAgent, string Address, DateTime LastActive);

/// <summary>Recent HTTP callers by address, for a "connected clients" list in the settings.</summary>
public sealed class ActiveClientTracker {
    private readonly ConcurrentDictionary<string, ActiveClient> _clients = new();

    /// <summary>Clients idle longer than this are dropped by <see cref="Snapshot"/>.</summary>
    public TimeSpan IdleTimeout { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Raised (on a thread-pool thread) whenever the collection changes. Subscribers take a new
    /// <see cref="Snapshot"/>.
    /// </summary>
    public event Action? Changed;

    public void Touch(string address, string userAgent) {
        _clients[address] = new ActiveClient(userAgent, address, DateTime.Now);
        Changed?.Invoke();
    }

    /// <summary>Clients seen within <see cref="IdleTimeout"/>, most recent first.</summary>
    public List<ActiveClient> Snapshot() {
        var cutoff = DateTime.Now - IdleTimeout;
        var removed = false;
        foreach (var (address, client) in _clients) {
            if (client.LastActive < cutoff) {
                _clients.TryRemove(address, out _);
                removed = true;
            }
        }

        if (removed)
            Changed?.Invoke();

        return _clients.Values.OrderByDescending(client => client.LastActive).ToList();
    }
}
