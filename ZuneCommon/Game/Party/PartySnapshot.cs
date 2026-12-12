using System;
using System.Collections.Generic;

namespace ZuneCommon.Game.Party;

/// <summary>A party member as the game lists it (local party or cross-world party).</summary>
/// <param name="HomeWorld">Name of the home world, empty when unknown.</param>
public readonly record struct PartyMember(
    ulong ContentId,
    string Name,
    uint HomeWorldId,
    string HomeWorld,
    uint ClassJobId,
    byte Level,
    bool IsLeader) {
    /// <summary>"Name·World", or just the name when the world is unknown.</summary>
    public string NameAndWorld => HomeWorld.Length > 0 ? $"{Name}·{HomeWorld}" : Name;
}

/// <summary>
/// The party at one moment. Immutable, so it can be read from any thread: take <see cref="IPartyService.Current"/>
/// once and read every value from that one snapshot.
/// </summary>
public sealed class PartySnapshot {
    public static readonly PartySnapshot Empty = new([], 0, 0, 0, false);

    private readonly PartyMember[] _members;
    private readonly ulong[] _memberCids;

    public PartySnapshot(PartyMember[] members, ulong localContentId, ulong leaderContentId, long partyId, bool isCrossWorld) {
        _members = members;
        _memberCids = Array.ConvertAll(members, m => m.ContentId);
        LocalContentId = localContentId;
        LeaderContentId = leaderContentId;
        PartyId = partyId;
        IsCrossWorld = isCrossWorld;
    }

    /// <summary>Members in party list order, the local player included. Empty when not in a party.</summary>
    public IReadOnlyList<PartyMember> Members => _members;

    /// <summary>Content ids of <see cref="Members"/>, same order.</summary>
    public IReadOnlyList<ulong> MemberCids => _memberCids;

    public int Count => _members.Length;

    /// <summary>Content id of the local player when the snapshot was taken.</summary>
    public ulong LocalContentId { get; }

    /// <summary>Content id of the party leader, 0 when not in a party.</summary>
    public ulong LeaderContentId { get; }

    /// <summary>The game's party id (local parties); 0 for a cross-world party outside duties.</summary>
    public long PartyId { get; }

    /// <summary>The party is a cross-world party.</summary>
    public bool IsCrossWorld { get; }

    /// <summary>At least two members.</summary>
    public bool IsInParty => _members.Length > 1;

    /// <summary>In a party and the local player leads it.</summary>
    public bool IsPartyLeader => IsInParty && LocalContentId != 0 && LeaderContentId == LocalContentId;

    /// <summary>Same members (and their values), leader, local player, party id and kind.</summary>
    public bool SameAs(PartySnapshot other) =>
        ReferenceEquals(this, other) ||
        (LocalContentId == other.LocalContentId &&
         LeaderContentId == other.LeaderContentId &&
         PartyId == other.PartyId &&
         IsCrossWorld == other.IsCrossWorld &&
         _members.AsSpan().SequenceEqual(other._members));

    public bool Contains(ulong contentId) => contentId != 0 && Array.IndexOf(_memberCids, contentId) >= 0;

    public bool TryGet(ulong contentId, out PartyMember member) {
        var index = contentId == 0 ? -1 : Array.IndexOf(_memberCids, contentId);
        member = index >= 0 ? _members[index] : default;
        return index >= 0;
    }

    /// <summary>The member with this name (and home world, unless <paramref name="homeWorldId"/> is 0).</summary>
    public bool TryFind(string name, uint homeWorldId, out PartyMember member) {
        foreach (var m in _members) {
            if (m.Name == name && (homeWorldId == 0 || m.HomeWorldId == homeWorldId)) {
                member = m;
                return true;
            }
        }
        member = default;
        return false;
    }

    public PartyMember? Leader => TryGet(LeaderContentId, out var m) ? m : null;

    public PartyMember? Local => TryGet(LocalContentId, out var m) ? m : null;
}

/// <summary>What changed between two snapshots. Raised on the framework thread.</summary>
public sealed class PartyChange {
    public PartyChange(PartySnapshot previous, PartySnapshot current) {
        Previous = previous;
        Current = current;

        var joined = new List<PartyMember>();
        foreach (var m in current.Members) {
            if (!previous.Contains(m.ContentId))
                joined.Add(m);
        }

        var left = new List<PartyMember>();
        foreach (var m in previous.Members) {
            if (!current.Contains(m.ContentId))
                left.Add(m);
        }

        Joined = joined;
        Left = left;
    }

    public PartySnapshot Previous { get; }
    public PartySnapshot Current { get; }
    public IReadOnlyList<PartyMember> Joined { get; }
    public IReadOnlyList<PartyMember> Left { get; }
    public bool LeaderChanged => Previous.LeaderContentId != Current.LeaderContentId;
    public bool MembersChanged => Joined.Count > 0 || Left.Count > 0;
}
