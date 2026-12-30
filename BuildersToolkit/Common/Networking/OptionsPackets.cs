using Generated;
using ProtoBuf;

namespace BuildersToolkit.Common.Networking
{
    /// <summary>
    /// A player's toolkit options, kept by the server in the world's save: the placement options, the build modes,
    /// the slot's current tool and the editor's skybox and sun. Also the XML of the saved variable.
    /// </summary>
    [ProtoContract]
    public class PlayerOptions
    {
        /// <summary>Longest tool name kept: names are short, anything longer is not one of ours.</summary>
        public const int MAX_TOOL_LENGTH = 64;

        [ProtoMember(1)] public bool KeepExisting { get; set; } = true;
        [ProtoMember(2)] public bool CopyEmpty { get; set; }
        [ProtoMember(3)] public bool AllowPartial { get; set; } = true;
        [ProtoMember(4)] public bool CopyEntities { get; set; }
        [ProtoMember(5)] public bool FastPlace { get; set; }
        [ProtoMember(6)] public bool Bulldoze { get; set; }
        [ProtoMember(7)] public bool NoUpdate { get; set; }
        [ProtoMember(8)] public bool Replace { get; set; }
        [ProtoMember(9)] public bool Angel { get; set; }
        [ProtoMember(10)] public bool NoClip { get; set; }
        [ProtoMember(11)] public bool CancelInertia { get; set; }
        [ProtoMember(12)] public bool Tinker { get; set; }
        [ProtoMember(13)] public string Tool { get; set; }
        [ProtoMember(14)] public bool Skybox { get; set; }

        /// <summary>The skybox's colour, packed with its alpha: 0 is none saved, not black.</summary>
        [ProtoMember(15)] public uint SkyboxColor { get; set; }

        [ProtoMember(16)] public int SkyboxPattern { get; set; }
        [ProtoMember(17)] public int SkyboxAxis { get; set; }
        [ProtoMember(18)] public bool NoSun { get; set; }

        /// <summary>The skybox pattern's colour, packed with its alpha: 0 is none saved, not black.</summary>
        [ProtoMember(19)] public uint SkyboxPatternColor { get; set; }

        /// <summary>The skybox, replaced or not, lights the world with <see cref="AmbientColor"/>.</summary>
        [ProtoMember(20)] public bool Ambient { get; set; }

        /// <summary>The ambient light's colour, packed with its alpha: 0 is none saved, not black.</summary>
        [ProtoMember(21)] public uint AmbientColor { get; set; }

        public bool SameAs(PlayerOptions other)
        {
            return other != null && KeepExisting == other.KeepExisting && CopyEmpty == other.CopyEmpty &&
                   AllowPartial == other.AllowPartial && CopyEntities == other.CopyEntities &&
                   FastPlace == other.FastPlace && Bulldoze == other.Bulldoze && NoUpdate == other.NoUpdate &&
                   Replace == other.Replace && Angel == other.Angel && NoClip == other.NoClip &&
                   CancelInertia == other.CancelInertia && Tinker == other.Tinker && Tool == other.Tool &&
                   Skybox == other.Skybox && SkyboxColor == other.SkyboxColor &&
                   SkyboxPatternColor == other.SkyboxPatternColor &&
                   SkyboxPattern == other.SkyboxPattern && SkyboxAxis == other.SkyboxAxis &&
                   NoSun == other.NoSun && Ambient == other.Ambient && AmbientColor == other.AmbientColor;
        }
    }

    /// <summary>
    /// From a client, its options to keep; from the server, the answer to <see cref="PlayerOptionsRequestPacket"/>:
    /// the options saved for that player, or none (<see cref="Options"/> null) to keep the defaults.
    /// </summary>
    [ProtoContract]
    [NetworkPayload(15)]
    public partial class PlayerOptionsPacket
    {
        [ProtoMember(1)] public PlayerOptions Options { get; set; }
    }

    /// <summary>A client asks for its saved options, once the toolkit's HUD is up.</summary>
    [ProtoContract]
    [NetworkPayload(16)]
    public partial class PlayerOptionsRequestPacket
    {
        [ProtoMember(1)] public bool Unused { get; set; }
    }

    /// <summary>
    /// Stop (or let again) the vanilla clipboard's copy, paste and delete keys for the sender while the toolkit's slot
    /// is selected: its own Ctrl+C, Ctrl+V and Delete work on the selection then. As <see cref="PlacerInputPacket"/>,
    /// only the server may set a player's input blacklist.
    /// </summary>
    [ProtoContract]
    [NetworkPayload(17)]
    public partial class ClipboardInputPacket
    {
        [ProtoMember(1)] public bool Block { get; set; }
    }
}
