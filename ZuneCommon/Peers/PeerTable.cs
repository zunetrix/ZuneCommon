using System;
using System.Collections.Generic;
using System.Linq;

namespace ZuneCommon.Peers;

public enum PeerStatus {
    Online,
    /// <summary>Did not answer a ping, or the heartbeat stopped. Removed after <see cref="PeerTable.StaleRemoveAfter"/>.</summary>
    Stale,
}

/// <summary>A client as last heard from. Immutable: <see cref="PeerNetwork.Peers"/> is safe to read from any thread.</summary>
public sealed record Peer(
    string InstanceId,
    bool IsLocal,
    PeerPresence Presence,
    DateTime LastSeen,
    PeerStatus Status,
    TimeSpan? RoundTrip,
    bool PingPending) {
    public bool IsOnline => Status == PeerStatus.Online;
    public ulong ContentId => Presence.ContentId;
    public string Name => Presence.Name;
}

/// <summary>
/// The known clients and their status rules, without I/O (driven by <see cref="PeerNetwork"/> on the framework thread).
/// A remote client is online until it says goodbye, unless it misses a ping (<see cref="PingTimeout"/>) or, with the
/// heartbeat on, sends nothing for three intervals; stale clients are dropped after <see cref="StaleRemoveAfter"/>.
/// </summary>
public sealed class PeerTable {
    public static readonly TimeSpan PingTimeout = TimeSpan.FromSeconds(3);
    public static readonly TimeSpan StaleRemoveAfter = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan MinHeartbeatTimeout = TimeSpan.FromSeconds(5);

    private sealed class Entry {
        public PeerPresence Presence = new();
        public DateTime LastSeen;
        public DateTime? PingSentAt;
        public long PingId;
        public TimeSpan? RoundTrip;
        public PeerStatus Status;
        public DateTime StaleSince;
    }

    private readonly string _localInstanceId;
    private readonly Dictionary<string, Entry> _entries = new();
    private IReadOnlyList<Peer> _snapshot = [];
    private bool _changed = true;

    public PeerTable(string localInstanceId) {
        _localInstanceId = localInstanceId;
    }

    /// <summary>Every known client, the local one included (when logged in), ordered by content id.</summary>
    public IReadOnlyList<Peer> Snapshot {
        get {
            if (_changed) {
                _changed = false;
                _snapshot = _entries
                    .Select(pair => new Peer(pair.Key, pair.Key == _localInstanceId, pair.Value.Presence, pair.Value.LastSeen,
                        pair.Value.Status, pair.Value.RoundTrip, pair.Value.PingSentAt != null))
                    .OrderBy(p => p.ContentId)
                    .ToList();
            }
            return _snapshot;
        }
    }

    /// <summary>Something changed since the last <see cref="Snapshot"/>.</summary>
    public bool IsChanged => _changed;

    public void SetLocal(PeerPresence? presence, DateTime now) {
        if (presence == null) {
            _changed |= _entries.Remove(_localInstanceId);
            return;
        }
        Record(_localInstanceId, presence, now);
    }

    /// <summary>A message from <paramref name="instanceId"/>: it is alive. True when it was unknown.</summary>
    public bool Record(string instanceId, PeerPresence presence, DateTime now) {
        var isNew = !_entries.TryGetValue(instanceId, out var entry);
        if (isNew) _entries[instanceId] = entry = new Entry();

        if (isNew || !entry!.Presence.SameAs(presence) || entry.Status != PeerStatus.Online || entry.PingSentAt != null)
            _changed = true;

        entry!.Presence = presence;
        entry.LastSeen = now;
        entry.Status = PeerStatus.Online;
        entry.PingSentAt = null;
        return isNew;
    }

    public void Remove(string instanceId) {
        if (instanceId != _localInstanceId)
            _changed |= _entries.Remove(instanceId);
    }

    /// <summary>Forgets every remote client.</summary>
    public void ClearRemote() {
        foreach (var key in _entries.Keys.Where(k => k != _localInstanceId).ToList())
            _entries.Remove(key);
        _changed = true;
    }

    /// <summary>A ping was sent to <paramref name="targetInstanceId"/> (empty = every remote client).</summary>
    public void PingSent(long pingId, string targetInstanceId, DateTime now) {
        foreach (var (id, entry) in _entries) {
            if (id == _localInstanceId) continue;
            if (targetInstanceId.Length > 0 && id != targetInstanceId) continue;
            entry.PingId = pingId;
            entry.PingSentAt = now;
            _changed = true;
        }
    }

    public void Pong(string instanceId, long pingId, PeerPresence presence, DateTime now) {
        TimeSpan? roundTrip = null;
        if (_entries.TryGetValue(instanceId, out var entry) && entry.PingSentAt is { } sentAt && entry.PingId == pingId)
            roundTrip = now - sentAt;

        Record(instanceId, presence, now);
        if (roundTrip != null) {
            _entries[instanceId].RoundTrip = roundTrip;
            _changed = true;
        }
    }

    /// <summary>Applies the timeouts. <paramref name="heartbeatInterval"/> Zero = the heartbeat is off.</summary>
    public void Sweep(DateTime now, TimeSpan heartbeatInterval) {
        var heartbeatTimeout = heartbeatInterval > TimeSpan.Zero
            ? TimeSpan.FromTicks(Math.Max(heartbeatInterval.Ticks * 3, MinHeartbeatTimeout.Ticks))
            : TimeSpan.Zero;
        List<string>? remove = null;

        foreach (var (id, entry) in _entries) {
            if (id == _localInstanceId) continue;

            var stale = (entry.PingSentAt is { } sentAt && now - sentAt > PingTimeout) ||
                        (heartbeatTimeout > TimeSpan.Zero && now - entry.LastSeen > heartbeatTimeout);

            if (stale && entry.Status == PeerStatus.Online) {
                entry.Status = PeerStatus.Stale;
                entry.StaleSince = now;
                _changed = true;
            }

            if (entry.Status == PeerStatus.Stale && now - entry.StaleSince > StaleRemoveAfter)
                (remove ??= []).Add(id);
        }

        if (remove == null) return;
        foreach (var id in remove) _entries.Remove(id);
        _changed = true;
    }

    /// <summary>
    /// A ping is waiting for an answer or a client is stale: <see cref="Sweep"/> may change something even with the
    /// heartbeat off.
    /// </summary>
    public bool NeedsSweep => _entries.Values.Any(e => e.PingSentAt != null || e.Status == PeerStatus.Stale);
}
