using Generated;
using ProtoBuf;

namespace BuildersToolkit.Common.Networking
{
    /// <summary>
    /// A client opened (<see cref="Park"/>) or closed the full-screen editor: the server parks the sender's character
    /// for that time, hidden, still and untouchable, with its needs held where they were.
    /// </summary>
    [ProtoContract]
    [NetworkPayload(21)]
    public partial class EditorParkPacket
    {
        [ProtoMember(1)] public bool Park { get; set; }
    }

    /// <summary>From the server: a character was parked or released, for every client to hide or show it.</summary>
    [ProtoContract]
    [NetworkPayload(22)]
    public partial class ParkedCharacterPacket
    {
        [ProtoMember(1)] public long EntityId { get; set; }
        [ProtoMember(2)] public bool Parked { get; set; }
    }
}
