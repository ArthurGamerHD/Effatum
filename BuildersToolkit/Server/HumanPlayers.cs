using System.Collections.Generic;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;

namespace BuildersToolkit.Server
{
    /// <summary>
    /// The player a Steam id sends from. Bots (wolves, spiders, drones) share the host's Steam id, so a lookup by id
    /// alone can land on one of them.
    /// </summary>
    public static class HumanPlayers
    {
        static readonly List<IMyPlayer> Found = new List<IMyPlayer>();

        public static IMyPlayer Find(ulong steamId)
        {
            Found.Clear();
            MyAPIGateway.Players.GetPlayers(Found, p => p.SteamUserId == steamId && !p.IsBot);
            IMyPlayer player = Found.Count > 0 ? Found[0] : null;
            Found.Clear();
            return player;
        }
    }
}
