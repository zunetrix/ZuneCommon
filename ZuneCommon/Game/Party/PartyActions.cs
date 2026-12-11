using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Client.UI.Info;

using ZuneCommon.Extensions;

namespace ZuneCommon.Game.Party;

/// <summary>
/// Party actions (invite, kick, promote, leave). Framework thread only.
/// References: ChatTwo GameFunctions/Party.cs, AutoDuty multibox.
/// </summary>
public static unsafe class PartyActions {
    /// <summary>
    /// Invites a character, choosing how: same current world (or unknown) by name and home world; another world by
    /// content id (<see cref="InviteByContentId"/> with world 0 works on any world except the local one).
    /// </summary>
    public static bool Invite(string name, uint homeWorldId, uint currentWorldId, ulong contentId, uint localWorldId) {
        if (contentId == 0 || currentWorldId == 0 || currentWorldId == localWorldId)
            return InviteByName(name, (ushort)homeWorldId, contentId);
        return InviteByContentId(contentId);
    }

    /// <summary>Invites by name and home world. Only works when the target is on the local player's current world.</summary>
    public static bool InviteByName(string name, ushort homeWorldId, ulong contentId = 0) {
        name = name.Trim();
        if (name.Length == 0) return false;
        return InfoProxyPartyInvite.Instance()->InviteToParty(contentId, name, homeWorldId);
    }

    /// <summary>
    /// Invites by content id. <paramref name="worldId"/> must be the target's current world; 0 works on any world
    /// except the local player's.
    /// </summary>
    public static bool InviteByContentId(ulong contentId, ushort worldId = 0) {
        if (contentId == 0) return false;
        return InfoProxyPartyInvite.Instance()->InviteToPartyContentId(contentId, worldId);
    }

    /// <summary>Invites a character in the same instance (duty) by content id.</summary>
    public static bool InviteInInstance(ulong contentId) {
        if (contentId == 0) return false;
        return InfoProxyPartyInvite.Instance()->InviteToPartyInInstanceByContentId(contentId);
    }

    public static void Kick(string name, ulong contentId) {
        fixed (byte* namePtr = name.ToTerminatedBytes()) {
            AgentPartyMember.Instance()->Kick(namePtr, 0, contentId);
        }
    }

    public static void Promote(string name, ulong contentId) {
        fixed (byte* namePtr = name.ToTerminatedBytes()) {
            AgentPartyMember.Instance()->Promote(namePtr, 0, contentId);
        }
    }

    public static bool Leave() => InfoProxyPartyMember.Instance()->LeaveParty();

    /// <summary>Name and home world of the pending party invite, if any.</summary>
    public static bool TryGetPendingInviter(out string name, out uint worldId) {
        var proxy = InfoProxyPartyInvite.Instance();
        name = proxy->InviterName.ToString();
        worldId = proxy->InviterWorldId;
        return !string.IsNullOrEmpty(name) && worldId != 0;
    }
}
