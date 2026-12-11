using System.Collections.Generic;

using Dalamud.Plugin.Services;

using FFXIVClientStructs.FFXIV.Client.Game.Group;
using FFXIVClientStructs.FFXIV.Client.UI.Info;

using Lumina.Excel.Sheets;

namespace ZuneCommon.Game.Party;

/// <summary>
/// Cheap summary of the party: changes when a member joins or leaves, the leader changes or a member changes
/// job or level. Read without allocating, to decide whether a full <see cref="PartyReader.Read"/> is needed.
/// </summary>
/// <param name="Incomplete">The game lists members whose content id is not known yet: read again later.</param>
public readonly record struct PartySignature(int Count, ulong LeaderContentId, ulong Hash, bool IsCrossWorld, bool Incomplete);

/// <summary>
/// Reads the party from game memory: the local party (<see cref="GroupManager"/>, what Dalamud's IPartyList shows),
/// or, when that is empty, the cross-world party (<see cref="InfoProxyCrossRealm"/>), which IPartyList does not see
/// outside duties. Framework thread only.
/// </summary>
public static unsafe class PartyReader {
    private enum Source {
        None,
        Group,
        CrossRealm,
    }

    public static PartySignature ReadSignature() {
        var source = GetSource(out var group, out var proxy);
        ulong hash = 14695981039346656037UL;
        ulong leader = 0;
        var count = 0;
        var incomplete = false;

        switch (source) {
            case Source.Group:
                for (var i = 0; i < group->MemberCount; i++) {
                    var m = group->GetPartyMemberByIndex(i);
                    if (m == null) continue;
                    if (m->ContentId == 0) { incomplete = true; continue; }
                    count++;
                    hash = Mix(hash, m->ContentId, m->ClassJob, m->Level);
                    if (i == group->PartyLeaderIndex) leader = m->ContentId;
                }
                break;

            case Source.CrossRealm:
                var memberCount = InfoProxyCrossRealm.GetGroupMemberCount(proxy->LocalPlayerGroupIndex);
                for (var i = 0u; i < memberCount; i++) {
                    var m = InfoProxyCrossRealm.GetGroupMember(i, proxy->LocalPlayerGroupIndex);
                    if (m == null) continue;
                    if (m->ContentId == 0) { incomplete = true; continue; }
                    count++;
                    hash = Mix(hash, m->ContentId, m->ClassJobId, m->Level);
                    if (m->IsPartyLeader) leader = m->ContentId;
                }
                break;
        }

        return new PartySignature(count, leader, hash, source == Source.CrossRealm, incomplete);
    }

    /// <summary>Reads every member. <paramref name="localContentId"/> is the local player (IPlayerState.ContentId).</summary>
    public static PartySnapshot Read(ulong localContentId, IDataManager? data = null) {
        var source = GetSource(out var group, out var proxy);
        if (source == Source.None) return PartySnapshot.Empty;

        var members = new List<PartyMember>(8);
        ulong leader = 0;
        long partyId = 0;

        if (source == Source.Group) {
            partyId = group->PartyId;
            for (var i = 0; i < group->MemberCount; i++) {
                var m = group->GetPartyMemberByIndex(i);
                if (m == null || m->ContentId == 0) continue;
                var isLeader = i == group->PartyLeaderIndex;
                if (isLeader) leader = m->ContentId;
                members.Add(new PartyMember(m->ContentId, m->NameString, m->HomeWorld, WorldName(data, m->HomeWorld),
                    m->ClassJob, m->Level, isLeader));
            }
        } else {
            var memberCount = InfoProxyCrossRealm.GetGroupMemberCount(proxy->LocalPlayerGroupIndex);
            for (var i = 0u; i < memberCount; i++) {
                var m = InfoProxyCrossRealm.GetGroupMember(i, proxy->LocalPlayerGroupIndex);
                if (m == null || m->ContentId == 0) continue;
                if (m->IsPartyLeader) leader = m->ContentId;
                var world = (uint)(ushort)m->HomeWorld;
                members.Add(new PartyMember(m->ContentId, m->NameString, world, WorldName(data, world),
                    m->ClassJobId, m->Level, m->IsPartyLeader));
            }
        }

        return members.Count == 0
            ? PartySnapshot.Empty
            : new PartySnapshot([.. members], localContentId, leader, partyId, source == Source.CrossRealm);
    }

    private static Source GetSource(out GroupManager.Group* group, out InfoProxyCrossRealm* proxy) {
        proxy = null;
        var manager = GroupManager.Instance();
        group = manager == null ? null : &manager->MainGroup;
        if (group != null && group->MemberCount > 0) return Source.Group;

        if (!InfoProxyCrossRealm.IsCrossRealmParty()) return Source.None;
        proxy = InfoProxyCrossRealm.Instance();
        return proxy == null ? Source.None : Source.CrossRealm;
    }

    private static ulong Mix(ulong hash, ulong contentId, byte classJob, byte level) {
        const ulong prime = 1099511628211UL;
        hash = (hash ^ contentId) * prime;
        hash = (hash ^ classJob) * prime;
        return (hash ^ level) * prime;
    }

    private static string WorldName(IDataManager? data, uint worldId) {
        if (data == null || worldId == 0) return string.Empty;
        return data.GetExcelSheet<World>().GetRowOrDefault(worldId)?.Name.ToString() ?? string.Empty;
    }
}
