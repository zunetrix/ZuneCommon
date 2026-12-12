using System.Collections.Generic;

using Dalamud.Plugin.Services;

using FFXIVClientStructs.FFXIV.Client.Game.Group;
using FFXIVClientStructs.FFXIV.Client.UI.Info;

using Lumina.Excel.Sheets;

namespace ZuneCommon.Game.Party;

/// <summary>
/// Reads the party from game memory: the local party (<see cref="GroupManager"/>, what Dalamud's IPartyList shows),
/// or, when that is empty, the cross-world party (<see cref="InfoProxyCrossRealm"/>), which IPartyList does not see
/// outside duties. Framework thread only.
/// </summary>
public static unsafe class PartyReader {
    /// <summary>
    /// Reads every member. <paramref name="localContentId"/> is the local player (IPlayerState.ContentId).
    /// False while the game lists a member whose content id is not known yet: read again later.
    /// </summary>
    public static bool TryRead(ulong localContentId, IDataManager? data, out PartySnapshot snapshot) {
        snapshot = PartySnapshot.Empty;
        var members = new List<PartyMember>(8);
        ulong leader = 0;
        long partyId = 0;
        var isCrossWorld = false;

        var manager = GroupManager.Instance();
        var group = manager == null ? null : &manager->MainGroup;

        if (group != null && group->MemberCount > 0) {
            partyId = group->PartyId;
            for (var i = 0; i < group->MemberCount; i++) {
                var m = group->GetPartyMemberByIndex(i);
                if (m == null) continue;
                if (m->ContentId == 0) return false;
                var isLeader = i == group->PartyLeaderIndex;
                if (isLeader) leader = m->ContentId;
                members.Add(new PartyMember(m->ContentId, m->NameString, m->HomeWorld, WorldName(data, m->HomeWorld),
                    m->ClassJob, m->Level, isLeader));
            }
        } else if (InfoProxyCrossRealm.IsCrossRealmParty() && InfoProxyCrossRealm.Instance() is var proxy && proxy != null) {
            isCrossWorld = true;
            var memberCount = InfoProxyCrossRealm.GetGroupMemberCount(proxy->LocalPlayerGroupIndex);
            for (var i = 0u; i < memberCount; i++) {
                var m = InfoProxyCrossRealm.GetGroupMember(i, proxy->LocalPlayerGroupIndex);
                if (m == null) continue;
                if (m->ContentId == 0) return false;
                if (m->IsPartyLeader) leader = m->ContentId;
                var world = (uint)(ushort)m->HomeWorld;
                members.Add(new PartyMember(m->ContentId, m->NameString, world, WorldName(data, world),
                    m->ClassJobId, m->Level, m->IsPartyLeader));
            }
        }

        if (members.Count > 0)
            snapshot = new PartySnapshot([.. members], localContentId, leader, partyId, isCrossWorld);
        return true;
    }

    private static string WorldName(IDataManager? data, uint worldId) {
        if (data == null || worldId == 0) return string.Empty;
        return data.GetExcelSheet<World>().GetRowOrDefault(worldId)?.Name.ToString() ?? string.Empty;
    }
}
