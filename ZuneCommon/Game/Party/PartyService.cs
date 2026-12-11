using System;
using System.Threading;

using Dalamud.Game.Chat;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;

using ZuneCommon.Hosting;

namespace ZuneCommon.Game.Party;

/// <summary>The party, cached for any thread, and its changes.</summary>
public interface IPartyService {
    /// <summary>The latest snapshot (<see cref="PartySnapshot.Empty"/> when logged out). Safe from any thread.</summary>
    PartySnapshot Current { get; }

    /// <summary>A refresh found a different party (members, leader, or a member's job or level). Raised on the framework thread.</summary>
    event Action<PartyChange>? Changed;

    /// <summary>Reads the party again on the next framework tick.</summary>
    void RequestRefresh();
}

/// <summary>
/// Keeps <see cref="IPartyService.Current"/> up to date, event driven: nothing is read until party log messages
/// (join, leave, leader, disband), a zone change, login or a cross-world party condition change mark it stale; then the
/// next tick compares a cheap <see cref="PartySignature"/> (no allocation) and reads the members only when it differs.
/// While the game lists members whose content id is not known yet, it tries again every <see cref="RetryInterval"/>
/// until they are. Logout publishes <see cref="PartySnapshot.Empty"/>. Use <see cref="IPartyService.RequestRefresh"/>
/// for anything else. Register with <c>services.AddPartyService()</c>.
/// </summary>
public sealed class PartyService : IPartyService, IFrameworkTickable, IDisposable {
    public static readonly TimeSpan RetryInterval = TimeSpan.FromMilliseconds(500);

    // party log messages: join, leave, leader changes, disband
    private static readonly ushort[] PartyLogMessageIds = [60, 61, 64, 65, 66, 68, 69, 70, 71, 72, 73];

    private readonly IClientState _clientState;
    private readonly IPlayerState _playerState;
    private readonly IChatGui _chatGui;
    private readonly IDataManager _data;
    private readonly ICondition _condition;
    private readonly IPluginLog _log;

    private PartySnapshot _current = PartySnapshot.Empty;
    private PartySignature _lastSignature;
    private volatile bool _dirty = true;
    private long _retryAt;

    public PartyService(IClientState clientState, IPlayerState playerState, IChatGui chatGui, IDataManager data, ICondition condition, IPluginLog log) {
        _clientState = clientState;
        _playerState = playerState;
        _chatGui = chatGui;
        _data = data;
        _condition = condition;
        _log = log;

        _clientState.Login += OnLogin;
        _clientState.TerritoryChanged += OnTerritoryChanged;
        _chatGui.LogMessage += OnLogMessage;
        _condition.ConditionChange += OnConditionChange;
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

        if (!_dirty) return;

        var now = Environment.TickCount64;
        if (now < _retryAt) return;

        var signature = PartyReader.ReadSignature();
        if (signature.Incomplete) {
            // content ids not resolved yet: keep the last snapshot and try again shortly
            _retryAt = now + (long)RetryInterval.TotalMilliseconds;
            return;
        }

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

    private void OnConditionChange(ConditionFlag flag, bool value) {
        if (flag == ConditionFlag.ParticipatingInCrossWorldPartyOrAlliance)
            _dirty = true;
    }

    private void OnLogMessage(ILogMessage message) {
        if (Array.IndexOf(PartyLogMessageIds, (ushort)message.LogMessageId) >= 0)
            _dirty = true;
    }

    public void Dispose() {
        _clientState.Login -= OnLogin;
        _clientState.TerritoryChanged -= OnTerritoryChanged;
        _chatGui.LogMessage -= OnLogMessage;
        _condition.ConditionChange -= OnConditionChange;
    }
}
