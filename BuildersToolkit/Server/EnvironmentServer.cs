using System.Collections.Generic;
using BuildersToolkit.Common;
using BuildersToolkit.Common.Networking;
using Generated;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using VRageMath;

namespace BuildersToolkit.Server
{
    /// <summary>
    /// Makes the editor's Environment changes: the sun's place and movement and the weather. The sun's settings go to
    /// every client after; the game syncs the weather itself.
    /// </summary>
    public static class EnvironmentServer
    {
        // How long set weather lasts while the weather system runs; frozen, it stays.
        const int WEATHER_SECONDS = 3600;

        static readonly List<IMyPlayer> Players = new List<IMyPlayer>();

        [NetworkCallback(typeof(EnvironmentPacket), NetworkCallbackFilter.IsServer)]
        internal static void OnRequest(ReceivedPacketEventArgs args)
        {
            var request = args.UnWrap<EnvironmentPacket>();
            if (request == null)
                return;
            string denied;
            if (!JobServer.CanUseTools(args.SenderId, out denied))
            {
                Tell(args.SenderId, denied);
                return;
            }

            EnvironmentStatePacket state = WorldEnvironment.Current();
            switch (request.Change)
            {
                case EnvironmentPacket.SUN_ANGLE:
                    state.GameTimeTicks = WorldEnvironment.GameTimeFor(request.SunAngle);
                    break;
                case EnvironmentPacket.SUN_MOVES:
                    state.SunMoves = request.Enabled;
                    break;
                case EnvironmentPacket.WEATHER_FROZEN:
                    state.WeatherSystem = !request.Enabled;
                    break;
                case EnvironmentPacket.WEATHER:
                    SetWeather(args.SenderId, request.Weather, request.Position);
                    return;
                default:
                    return;
            }
            WorldEnvironment.Apply(state);
            Broadcast(state);
        }

        static void SetWeather(ulong sender, string weather, Vector3D position)
        {
            var effects = MyAPIGateway.Session.WeatherEffects;
            if (effects == null)
                return;
            if (string.IsNullOrEmpty(weather))
            {
                if (!effects.RemoveWeather(position))
                    Tell(sender, "There is no weather here to clear");
                return;
            }
            // Radius 0: the game's own, by the planet's atmosphere.
            if (!effects.SetWeather(weather, 0f, position, false, Vector3D.Zero, WEATHER_SECONDS))
                Tell(sender, "The weather can't change here: it needs a planet, and some planets keep theirs");
        }

        static void Tell(ulong player, string notice)
        {
            Send(new EnvironmentStatePacket { Notice = notice }, player);
        }

        // The server applied the state already.
        static void Broadcast(EnvironmentStatePacket state)
        {
            Players.Clear();
            MyAPIGateway.Players.GetPlayers(Players);
            foreach (IMyPlayer player in Players)
                if (MyAPIGateway.Utilities.IsDedicated || player.SteamUserId != MyAPIGateway.Multiplayer.MyId)
                    Send(state, player.SteamUserId);
            Players.Clear();
        }

        static void Send(EnvironmentStatePacket packet, ulong steamId)
        {
            bool local = !MyAPIGateway.Utilities.IsDedicated && steamId == MyAPIGateway.Multiplayer.MyId;
            NetworkManager.Instance.TransmitToPlayer(packet, steamId, local);
        }

        public static void Unload()
        {
            Players.Clear();
        }
    }
}
