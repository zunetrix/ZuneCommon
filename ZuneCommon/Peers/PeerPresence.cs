using System;
using System.Linq;

using ProtoBuf;

using ZuneCommon.Ipc;

namespace ZuneCommon.Peers;

/// <summary>
/// What a client says about itself: small, sent only when it changes (plus the optional heartbeat and ping answers).
/// Received instances are shared between threads: do not change them.
/// </summary>
[ProtoContract]
public sealed class PeerPresence {
    [ProtoMember(1)] public string InstanceId { get; set; } = string.Empty;
    [ProtoMember(2)] public ulong ContentId { get; set; }
    [ProtoMember(3)] public string Name { get; set; } = string.Empty;
    [ProtoMember(4)] public uint HomeWorldId { get; set; }
    [ProtoMember(5)] public uint CurrentWorldId { get; set; }
    [ProtoMember(6)] public uint ClassJobId { get; set; }
    [ProtoMember(7)] public byte Level { get; set; }
    [ProtoMember(8)] public uint TerritoryId { get; set; }
    [ProtoMember(9)] public ulong[] PartyMemberIds { get; set; } = [];
    [ProtoMember(10)] public ulong PartyLeaderId { get; set; }
    /// <summary>
    /// Version of plugin data the others fetch on demand (e.g. unlocked emotes): when it changes they know their copy
    /// is out of date. 0 = none.
    /// </summary>
    [ProtoMember(11)] public ulong DataStamp { get; set; }
    /// <summary>
    /// Frames per second when the presence was built. Not part of <see cref="SameAs"/> (it would send every tick):
    /// it is as fresh as the last message (change, heartbeat or ping answer). 0 = unknown (older client).
    /// </summary>
    [ProtoMember(12)] public float FrameRate { get; set; }
    /// <summary>The game window was in the background when the presence was built (the game may cap its FPS then).</summary>
    [ProtoMember(13)] public bool WindowInactive { get; set; }

    public bool IsPartyLeader => PartyLeaderId != 0 && PartyLeaderId == ContentId;

    public bool IsInPartyWith(ulong contentId) => contentId != 0 && Array.IndexOf(PartyMemberIds ?? [], contentId) >= 0;

    /// <summary>Same values (used to send only what changed).</summary>
    public bool SameAs(PeerPresence? other) =>
        other != null &&
        InstanceId == other.InstanceId &&
        ContentId == other.ContentId &&
        Name == other.Name &&
        HomeWorldId == other.HomeWorldId &&
        CurrentWorldId == other.CurrentWorldId &&
        ClassJobId == other.ClassJobId &&
        Level == other.Level &&
        TerritoryId == other.TerritoryId &&
        PartyLeaderId == other.PartyLeaderId &&
        DataStamp == other.DataStamp &&
        (PartyMemberIds ?? []).SequenceEqual(other.PartyMemberIds ?? []);
}

public enum PeerMessageType {
    /// <summary>The sender logged in or connected: everyone answers with <see cref="State"/>.</summary>
    Hello = 1,
    /// <summary>The sender's presence changed (or the heartbeat, when it is on).</summary>
    State = 2,
    /// <summary>Asks everyone (or <see cref="PeerMessage.TargetInstanceId"/>) to answer with <see cref="Pong"/>.</summary>
    Ping = 3,
    Pong = 4,
    /// <summary>The sender logged out, unloaded or turned the network off.</summary>
    Goodbye = 5,
}

[ProtoContract]
public sealed class PeerMessage : IIpcMessage<PeerMessageType> {
    [ProtoMember(1)] public PeerMessageType MessageType { get; set; }
    [ProtoMember(2)] public string SenderInstanceId { get; set; } = string.Empty;
    /// <summary>The sender's presence (all types but <see cref="PeerMessageType.Goodbye"/>).</summary>
    [ProtoMember(3)] public PeerPresence? Presence { get; set; }
    /// <summary>Ping/Pong: id of the ping being answered.</summary>
    [ProtoMember(4)] public long PingId { get; set; }
    /// <summary>Empty = everyone.</summary>
    [ProtoMember(5)] public string TargetInstanceId { get; set; } = string.Empty;
}
