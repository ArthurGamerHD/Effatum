using System.Collections.Generic;
using Generated;
using ProtoBuf;

namespace BuildersToolkit.Common.Networking
{
    /// <summary>The probe grid the server makes (<c>Server.SkinProbe</c>), as every client knows it.</summary>
    public static class SkinProbeGrid
    {
        /// <summary>The grid's name, by which every client hides it.</summary>
        public const string NAME = "Effatum skin probe";
    }

    /// <summary>
    /// A client asks which armor skins its player owns (<c>Server.SkinProbe</c>). Answered by a
    /// <see cref="SkinProbeGridPacket"/>, or straight by a <see cref="SkinProbeResultPacket"/> once known.
    /// </summary>
    [ProtoContract]
    [NetworkPayload(30)]
    public partial class SkinProbeRequestPacket
    {
    }

    /// <summary>
    /// From the server: the hidden probe grid made for the player. The client asks the game to skin block
    /// (i, 0, 0) with <see cref="Skins"/>[i] in <see cref="ColorMaskHsv"/>; the game's server keeps each skin only if
    /// the player owns it.
    /// </summary>
    [ProtoContract]
    [NetworkPayload(31)]
    public partial class SkinProbeGridPacket
    {
        [ProtoMember(1)] public long GridId { get; set; }
        [ProtoMember(2)] public List<string> Skins { get; set; }

        /// <summary>The colour the requests paint in, which tells the server a block's request has arrived.</summary>
        [ProtoMember(3)] public VRage.SerializableVector3 ColorMaskHsv { get; set; }

        public SkinProbeGridPacket()
        {
            Skins = new List<string>();
        }
    }

    /// <summary>From the server: the armor skins the player owns, which its jobs accept.</summary>
    [ProtoContract]
    [NetworkPayload(32)]
    public partial class SkinProbeResultPacket
    {
        [ProtoMember(1)] public List<string> Skins { get; set; }

        public SkinProbeResultPacket()
        {
            Skins = new List<string>();
        }
    }
}
