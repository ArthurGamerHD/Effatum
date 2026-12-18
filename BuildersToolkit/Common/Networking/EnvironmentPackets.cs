using Generated;
using ProtoBuf;
using VRage;

namespace BuildersToolkit.Common.Networking
{
    /// <summary>
    /// A change from the editor's Environment panel, for the server to make (<c>EnvironmentServer</c>).
    /// </summary>
    [ProtoContract]
    [NetworkPayload(23)]
    public partial class EnvironmentPacket
    {
        public const int SUN_ANGLE = 0;
        public const int SUN_MOVES = 1;
        public const int WEATHER = 2;
        public const int WEATHER_FROZEN = 3;

        /// <summary>One of the constants above.</summary>
        [ProtoMember(1)] public int Change { get; set; }

        /// <summary>SUN_ANGLE: degrees along the sun's daily turn.</summary>
        [ProtoMember(2)] public float SunAngle { get; set; }

        /// <summary>SUN_MOVES and WEATHER_FROZEN: the setting's new value.</summary>
        [ProtoMember(3)] public bool Enabled { get; set; }

        /// <summary>WEATHER: the weather's subtype, or empty to clear the weather at <see cref="Position"/>.</summary>
        [ProtoMember(4)] public string Weather { get; set; }

        [ProtoMember(5)] public SerializableVector3D Position { get; set; }
    }

    /// <summary>
    /// From the server: the sun and weather settings after a change, for every client to apply (each works out its own
    /// sun), or a notice for the player whose change failed.
    /// </summary>
    [ProtoContract]
    [NetworkPayload(24)]
    public partial class EnvironmentStatePacket
    {
        /// <summary>The game time the sun's place follows (MySession.ElapsedGameTime), in ticks; 0 leaves it.</summary>
        [ProtoMember(1)] public long GameTimeTicks { get; set; }

        [ProtoMember(2)] public bool SunMoves { get; set; }
        [ProtoMember(3)] public bool WeatherSystem { get; set; }

        /// <summary>When set, the packet is only this message for its player.</summary>
        [ProtoMember(4)] public string Notice { get; set; }
    }
}
