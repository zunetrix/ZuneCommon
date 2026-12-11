using System;
using System.Threading;

using Dalamud.Game.Chat;
using Dalamud.Plugin.Services;

using ZuneCommon.Hosting;

namespace ZuneCommon.Game.Party;

/// <summary>The party, cached for any thread, and its changes.</summary>
public interface IPartyService {
    /// <summary>The latest snapshot (<see cref="PartySnapshot.Empty"/> when logged out). Safe from any thread.</summary>
    PartySnapshot Current { get; }

    /// <summary>Members joined or left, or the leader, a job or a level changed. Raised on the framework thread.</summary>
    event Action<PartyChange>? Changed;

    /// <summary>Reads the party again on the next framework tick.</summary>
    void RequestRefresh();
}

/// <summary>
/// Keeps <see cref="IPartyService.Current"/> up to date without reading the whole party every frame:
/// party chat messages, zone changes and login read it on the next tick; otherwise a cheap
/// <see cref="PartySignature"/> (no allocation) is compared every <see cref="CheckInterval"/>, catching what has no
/// message (Party Finder, cross-world parties, content ids resolved late). The full read only runs when it changed.
/// Register with <c>services.AddPartyService()</c>.
/// </summary>
public sealed class PartyService : IPartyService, IFrameworkTickable, IDisposable {
    public static readonly TimeSpan CheckInterval = TimeSpan.FromMilliseconds(500);

    // party log messages: join, leave, leader changes, disband
    private static readonly ushort[] PartyLogMessageIds = [60, 61, 64, 65, 66, 68, 69, 70, 71, 72, 73];

    private readonly IClientState _clientState;
    private readonly IPlayerState _playerState;
    private readonly IChatGui _chatGui;
    private readonly IDataManager _data;
    private readonly IPluginLog _log;

    private PartySnapshot _current = PartySnapshot.Empty;
    private PartySignature _lastSignature;
    private volatile bool _dirty = true;
    private long _nextCheck;

    public PartyService(IClientState clientState, IPlayerState playerState, IChatGui chatGui, IDataManager data, IPluginLog log) {
        _clientState = clientState;
        _playerState = playerState;
        _chatGui = chatGui;
        _data = data;
        _log = log;

        _clientState.Login += OnLogin;
        _clientState.TerritoryChanged += OnTerritoryChanged;
        _chatGui.LogMessage += OnLogMessage;
    }

    public PartySnapshot Current => Volatile.Read(ref _current);

    public event Action<PartyChange>? Changed;

    public void RequestRefresh() => _dirty = true;

    public void Tick(IFramework framework) {
        if (!_clientState.IsLoggedIn || !_playerState.IsLoaded) {
            if (!ReferenceEquals(Current, PartySnapshot.Empty)) {
                _lastSignature = default;
                Publish(PartySnapshot.Empty);
            }
            return;
        }

        var now = Environment.TickCount64;
        if (!_dirty && now < _nextCheck) return;
        _nextCheck = now + (long)CheckInterval.TotalMilliseconds;

        var signature = PartyReader.ReadSignature();
        // content ids not resolved yet: keep the last snapshot, the next check tries again
        if (signature.Incomplete) return;

        var localContentId = _playerState.ContentId;
        if (signature == _lastSignature && Current.LocalContentId == localContentId) {
            _dirty = false;
            return;
        }

        _dirty = false;
        _lastSignature = signature;
        Publish(PartyReader.Read(localContentId, _data));
    }

    private void Publish(PartySnapshot snapshot) {
        var previous = Current;
        Volatile.Write(ref _current, snapshot);

        try {
            Changed?.Invoke(new PartyChange(previous, snapshot));
        } catch (Exception ex) {
            _log.Error(ex, "PartyService: error in a Changed handler");
        }
    }

    private void OnLogin() => _dirty = true;

    private void OnTerritoryChanged(uint territoryId) => _dirty = true;

    private void OnLogMessage(ILogMessage message) {
        if (Array.IndexOf(PartyLogMessageIds, (ushort)message.LogMessageId) >= 0)
            _dirty = true;
    }

    public void Dispose() {
        _clientState.Login -= OnLogin;
        _clientState.TerritoryChanged -= OnTerritoryChanged;
        _chatGui.LogMessage -= OnLogMessage;
    }
}
