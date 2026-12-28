using Generated;
using ProtoBuf;
using VRage;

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

    /// <summary>
    /// The editor's Move: the grid, with the grids joined to it as asked (Common.Grids.GridLinks), turns about its
    /// origin to <see cref="Forward"/> and <see cref="Up"/>, then shifts by <see cref="Offset"/> metres in the world
    /// (Common.Grids.MoveTransform). Links to grids left behind are let go first. Undo puts the grids back (the links
    /// stay let go).
    /// </summary>
    [ProtoContract]
    [NetworkPayload(25)]
    public partial class GridMoveJobPacket : IJobPacket
    {
        [ProtoMember(1)] public string RequestId { get; set; }
        [ProtoMember(2)] public long GridId { get; set; }
        [ProtoMember(3)] public SerializableVector3D Offset { get; set; }

        /// <summary>Grids held by connectors come along; else the connections open.</summary>
        [ProtoMember(4)] public bool IncludeConnected { get; set; }

        /// <summary>Grids held by landing gear and magnetic plates come along; else the locks open.</summary>
        [ProtoMember(10)] public bool IncludeMagnetic { get; set; }

        /// <summary>Grids on rotors, hinges, pistons and suspensions come along; else the parts detach.</summary>
        [ProtoMember(5)] public bool IncludeMechanical { get; set; }

        /// <summary>Refuse a destination where a block would overlap another grid's or the terrain.</summary>
        [ProtoMember(6)] public bool CheckCollision { get; set; }

        /// <summary>Where the grid's forward turns to, in its own frame: unit, at right angles to <see cref="Up"/>.</summary>
        [ProtoMember(7)] public SerializableVector3D Forward { get; set; }

        /// <summary>Where the grid's up turns to, in its own frame.</summary>
        [ProtoMember(8)] public SerializableVector3D Up { get; set; }
    }

    /// <summary>
    /// The editor's Move Pivot: the grid's origin goes to <see cref="Cell"/>, its axes turn to <see cref="AxisX"/> and
    /// <see cref="AxisY"/>, while every block stays where it is in the world. The game cannot move a grid's blocks in place, so the server merges the grid into a new one whose origin
    /// is there: the grid's entity id changes (IMyCubeGrid.OnGridMerge names the new grid).
    /// </summary>
    [ProtoContract]
    [NetworkPayload(26)]
    public partial class GridPivotJobPacket : IJobPacket
    {
        [ProtoMember(1)] public string RequestId { get; set; }
        [ProtoMember(2)] public long GridId { get; set; }
        [ProtoMember(3)] public SerializableVector3I Cell { get; set; }

        /// <summary>
        /// The new grid's +X and +Y axes, each a signed unit axis of the grid as it is now; both zero (as from an older
        /// client) keeps the axes.
        /// </summary>
        [ProtoMember(4)] public SerializableVector3I AxisX { get; set; }

        [ProtoMember(5)] public SerializableVector3I AxisY { get; set; }
    }

    /// <summary>
    /// Link: the part at <see cref="FirstCell"/> of the first grid joins the part at
    /// <see cref="SecondCell"/> of the second: a rotor, hinge or suspension base and a rotor or hinge head or wheel, a
    /// piston base and a piston head, or two connectors. Either part may come first; the grid that is free to move is
    /// brought to the other.
    /// </summary>
    [ProtoContract]
    [NetworkPayload(27)]
    public partial class LinkJobPacket : IJobPacket
    {
        [ProtoMember(1)] public string RequestId { get; set; }
        [ProtoMember(2)] public long FirstGridId { get; set; }
        [ProtoMember(3)] public SerializableVector3I FirstCell { get; set; }
        [ProtoMember(4)] public long SecondGridId { get; set; }
        [ProtoMember(5)] public SerializableVector3I SecondCell { get; set; }

        /// <summary>Links even what would be refused, where the parts stand.</summary>
        [ProtoMember(6)] public bool Force { get; set; }

        /// <summary>Parts joined another way are brought together by the joints between them.</summary>
        [ProtoMember(7)] public bool AllowLoops { get; set; }
    }

    /// <summary>The grid becomes a station, or a ship.</summary>
    [ProtoContract]
    [NetworkPayload(35)]
    public partial class GridConvertJobPacket : IJobPacket
    {
        [ProtoMember(1)] public string RequestId { get; set; }
        [ProtoMember(2)] public long GridId { get; set; }
        [ProtoMember(3)] public bool ToStatic { get; set; }
    }

    /// <summary>From the server: it made a grid a station or a ship, for every client to do the same.</summary>
    [ProtoContract]
    [NetworkPayload(36)]
    public partial class GridConvertedPacket
    {
        [ProtoMember(1)] public long GridId { get; set; }
        [ProtoMember(2)] public bool IsStatic { get; set; }
    }

    /// <summary>The part at <see cref="Cell"/> is parted from the head, base or connector it is joined to.</summary>
    [ProtoContract]
    [NetworkPayload(34)]
    public partial class UnlinkJobPacket : IJobPacket
    {
        [ProtoMember(1)] public string RequestId { get; set; }
        [ProtoMember(2)] public long GridId { get; set; }
        [ProtoMember(3)] public SerializableVector3I Cell { get; set; }
    }
}
