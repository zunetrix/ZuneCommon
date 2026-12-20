using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

using Dalamud.Plugin.Services;

using ZuneCommon.Game.Party;
using ZuneCommon.Hosting;
using ZuneCommon.Ipc;

namespace ZuneCommon.Peers;

public sealed class PeerNetworkOptions {
    /// <summary>IPC channel shared by the clients of one plugin (e.g. "MasterOfPuppets.Peers").</summary>
    public required string Channel { get; init; }

    /// <summary>Id of this game process for the plugin's lifetime (reuse the plugin's own, if it has one).</summary>
    public string LocalInstanceId { get; init; } = Guid.NewGuid().ToString("N");

    /// <summary>Off: says goodbye and forgets the others. Read every tick.</summary>
    public Func<bool> IsEnabled { get; init; } = () => true;

    /// <summary>
    /// Heartbeat interval, Zero = off (the default): presence is then sent only when it changes, on login and on
    /// ping. Read every tick.
    /// </summary>
    public Func<TimeSpan> HeartbeatInterval { get; init; } = () => TimeSpan.Zero;

    /// <summary>Version of the plugin data others fetch on demand (<see cref="PeerPresence.DataStamp"/>).</summary>
    public Func<ulong>? DataStamp { get; init; }
}

/// <summary>
/// Presence of the plugin's clients on this machine, event driven: a client sends <see cref="PeerMessageType.Hello"/>
/// on login (the others answer with their state), its state again only when something in it changes (zone, job,
/// level, party, data stamp; see <see cref="MarkLocalChanged"/>), and <see cref="PeerMessageType.Goodbye"/> on
/// logout or unload. Nothing is sent while nothing changes, unless the optional heartbeat is on.
/// <see cref="Ping"/> asks for an answer on demand (refreshes everyone; a client that does not answer turns stale).
/// Messages are applied on the framework thread in <see cref="Tick"/>; <see cref="Peers"/> is safe from any thread.
/// Register with <c>services.AddPeerNetwork(...)</c>.
/// </summary>
public sealed class PeerNetwork : IFrameworkTickable, IDisposable {
    private static readonly TimeSpan SweepInterval = TimeSpan.FromSeconds(1);

    private readonly PeerNetworkOptions _options;
    private readonly IClientState _clientState;
    private readonly IPlayerState _playerState;
    private readonly IPartyService _party;
    private readonly IPluginLog _log;
    private readonly IpcBus<PeerMessage, PeerMessageType> _bus;
    private readonly ConcurrentQueue<PeerMessage> _inbox = new();
    private readonly PeerTable _table;

    private IReadOnlyList<Peer> _peers = [];
    private PeerPresence? _lastSent;
    private bool _active;
    private volatile bool _dirty;
    private bool _answerHello;
    private long _pingCounter;
    private DateTime _nextHeartbeat;
    private DateTime _nextSweep;
    private bool _disposed;

    public PeerNetwork(PeerNetworkOptions options, IClientState clientState, IPlayerState playerState, IPartyService party, IPluginLog log) {
        _options = options;
        _clientState = clientState;
        _playerState = playerState;
        _party = party;
        _log = log;
        _table = new PeerTable(options.LocalInstanceId);

        _bus = new IpcBus<PeerMessage, PeerMessageType>(IpcTransportFactory.CreateForHost(options.Channel, log), log);
        foreach (var type in Enum.GetValues<PeerMessageType>())
            _bus.RegisterHandler(type, _inbox.Enqueue);

        _clientState.TerritoryChanged += OnTerritoryChanged;
        _clientState.ClassJobChanged += OnClassJobChanged;
        _clientState.LevelChanged += OnLevelChanged;
        _party.Changed += OnPartyChanged;
    }

    public string LocalInstanceId => _options.LocalInstanceId;

    public bool IsAvailable => _bus.IsAvailable;

    /// <summary>Taking part (enabled and logged in).</summary>
    public bool IsActive => _active;

    /// <summary>Every known client, this one included while logged in, ordered by content id.</summary>
    public IReadOnlyList<Peer> Peers => Volatile.Read(ref _peers);

    /// <summary>The online clients (this one included), ordered by content id: every client computes the same order.</summary>
    public IReadOnlyList<Peer> OnlinePeers => Peers.Where(p => p.IsOnline).ToList();

    public Peer? Local => Peers.FirstOrDefault(p => p.IsLocal);

    public Peer? FindByContentId(ulong contentId) => Peers.FirstOrDefault(p => p.ContentId == contentId);

    /// <summary><see cref="Peers"/> changed. Raised on the framework thread.</summary>
    public event Action? Changed;

    /// <summary>The local presence may have changed (e.g. the <see cref="PeerNetworkOptions.DataStamp"/>): sent on the next tick if it did.</summary>
    public void MarkLocalChanged() => _dirty = true;

    /// <summary>Asks every client (or one) to answer now. Call from the framework thread.</summary>
    public void Ping(string targetInstanceId = "") {
        if (!_active) return;
        var pingId = ++_pingCounter;
        var now = DateTime.UtcNow;
        var presence = BuildPresence();
        _table.PingSent(targetInstanceId, now);
        // the local row refreshes too (its frame rate is only sent with a message)
        _table.SetLocal(presence, now);
        Send(PeerMessageType.Ping, presence, pingId, targetInstanceId);
        PublishIfChanged();
    }

    /// <summary>Forgets every other client (they come back on their next message or ping answer).</summary>
    public void ClearRemote() {
        _table.ClearRemote();
        PublishIfChanged();
    }

    public void Tick(IFramework framework) {
        var shouldBeActive = _options.IsEnabled() && _clientState.IsLoggedIn && _playerState.IsLoaded && _playerState.ContentId != 0;
        var now = DateTime.UtcNow;

        if (shouldBeActive != _active) {
            if (shouldBeActive) Connect(now);
            else Disconnect();
        }

        if (!_active) {
            _inbox.Clear();
            return;
        }

        while (_inbox.TryDequeue(out var message)) {
            try {
                Apply(message, now);
            } catch (Exception ex) {
                _log.Error(ex, $"[Peers] error applying {message.MessageType}");
            }
        }

        var interval = _options.HeartbeatInterval();
        var heartbeatDue = interval > TimeSpan.Zero && now >= _nextHeartbeat;

        if (_dirty || _answerHello || heartbeatDue) {
            _dirty = false;
            var presence = BuildPresence();
            if (_answerHello || heartbeatDue || !presence.SameAs(_lastSent)) {
                _answerHello = false;
                _table.SetLocal(presence, now);
                Send(PeerMessageType.State, presence);
            }
            if (heartbeatDue) _nextHeartbeat = now + interval;
        }

        if (now >= _nextSweep && (interval > TimeSpan.Zero || _table.NeedsSweep)) {
            _nextSweep = now + SweepInterval;
            _table.Sweep(now, interval);
        }

        PublishIfChanged();
    }

    private void Connect(DateTime now) {
        _active = true;
        _dirty = false;
        var presence = BuildPresence();
        _table.SetLocal(presence, now);
        Send(PeerMessageType.Hello, presence);
        _nextHeartbeat = now + _options.HeartbeatInterval();
        PublishIfChanged();
    }

    private void Disconnect() {
        _active = false;
        SendGoodbye(immediate: false);
        _table.SetLocal(null, DateTime.UtcNow);
        _table.ClearRemote();
        _lastSent = null;
        PublishIfChanged();
    }

    private void Apply(PeerMessage message, DateTime now) {
        var sender = message.SenderInstanceId;
        if (string.IsNullOrEmpty(sender) || sender == _options.LocalInstanceId) return;
        if (message.TargetInstanceId.Length > 0 && message.TargetInstanceId != _options.LocalInstanceId) {
            // a ping or pong for another client still proves the sender is alive
            if (message.Presence != null && message.MessageType != PeerMessageType.Pong) _table.Record(sender, message.Presence, now);
            return;
        }

        switch (message.MessageType) {
            case PeerMessageType.Hello:
                if (message.Presence == null) return;
                _table.Record(sender, message.Presence, now);
                _answerHello = true;
                break;

            case PeerMessageType.State:
                if (message.Presence != null) _table.Record(sender, message.Presence, now);
                break;

            case PeerMessageType.Ping:
                if (message.Presence != null) _table.Record(sender, message.Presence, now);
                Send(PeerMessageType.Pong, BuildPresence(), message.PingId, sender);
                break;

            case PeerMessageType.Pong:
                if (message.Presence != null) _table.Pong(sender, message.Presence, now);
                break;

            case PeerMessageType.Goodbye:
                _table.Remove(sender);
                break;
        }
    }

    /// <summary>
    /// The game's frame rate (updated by the game once per second) and whether its window is in the background.
    /// Call from the framework thread.
    /// </summary>
    public static unsafe (float FrameRate, bool WindowInactive) ReadFrameRate() {
        var framework = FFXIVClientStructs.FFXIV.Client.System.Framework.Framework.Instance();
        return framework == null ? (0, false) : (framework->FrameRate, framework->WindowInactive);
    }

    private PeerPresence BuildPresence() {
        var party = _party.Current;
        var (frameRate, windowInactive) = ReadFrameRate();
        return new PeerPresence {
            InstanceId = _options.LocalInstanceId,
            ContentId = _playerState.ContentId,
            Name = _playerState.CharacterName,
            HomeWorldId = _playerState.HomeWorld.RowId,
            CurrentWorldId = _playerState.CurrentWorld.RowId,
            ClassJobId = _playerState.ClassJob.RowId,
            Level = (byte)_playerState.Level,
            TerritoryId = _clientState.TerritoryType,
            PartyMemberIds = [.. party.MemberCids],
            PartyLeaderId = party.LeaderContentId,
            DataStamp = _options.DataStamp?.Invoke() ?? 0,
            FrameRate = frameRate,
            WindowInactive = windowInactive,
        };
    }

    private void Send(PeerMessageType type, PeerPresence presence, long pingId = 0, string target = "") {
        if (type != PeerMessageType.Ping && type != PeerMessageType.Pong) _lastSent = presence;
        _bus.Broadcast(IpcBus<PeerMessage, PeerMessageType>.Serialize(new PeerMessage {
            MessageType = type,
            SenderInstanceId = _options.LocalInstanceId,
            Presence = presence,
            PingId = pingId,
            TargetInstanceId = target,
        }));
    }

    private void SendGoodbye(bool immediate) {
        var serialized = IpcBus<PeerMessage, PeerMessageType>.Serialize(new PeerMessage {
            MessageType = PeerMessageType.Goodbye,
            SenderInstanceId = _options.LocalInstanceId,
        });
        if (immediate) _bus.PublishNow(serialized, TimeSpan.FromMilliseconds(500));
        else _bus.Broadcast(serialized);
    }

    private void PublishIfChanged() {
        if (!_table.IsChanged) return;
        Volatile.Write(ref _peers, _table.Snapshot);
        try {
            Changed?.Invoke();
        } catch (Exception ex) {
            _log.Error(ex, "[Peers] error in a Changed handler");
        }
    }

    private void OnTerritoryChanged(uint territoryId) => _dirty = true;

    private void OnClassJobChanged(uint classJobId) => _dirty = true;

    private void OnLevelChanged(uint classJobId, uint level) => _dirty = true;

    private void OnPartyChanged(PartyChange change) {
        if (change.MembersChanged || change.LeaderChanged) _dirty = true;
    }

    public void Dispose() {
        if (_disposed) return;
        _disposed = true;

        _clientState.TerritoryChanged -= OnTerritoryChanged;
        _clientState.ClassJobChanged -= OnClassJobChanged;
        _clientState.LevelChanged -= OnLevelChanged;
        _party.Changed -= OnPartyChanged;

        if (_active) SendGoodbye(immediate: true);
        _bus.Dispose();
    }
}
