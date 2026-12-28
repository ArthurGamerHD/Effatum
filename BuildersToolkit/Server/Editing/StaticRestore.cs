using System.Collections.Generic;
using BuildersToolkit.Common.Grids;
using BuildersToolkit.Common.Networking;
using Generated;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using VRageMath;

namespace BuildersToolkit.Server.Editing
{
    /// <summary>
    /// Keeps a station static when blocks are split off it (see PlacementEdit.Remove). A split marks the station for
    /// the convert-to-ship test; when the game converts it, the server converts it back the next frame and tells the
    /// clients to do the same.
    /// </summary>
    internal static class StaticRestore
    {
        // The test is scheduled after the split's frame (MyCubeGrid.TestDynamic, CheckConvertToDynamic).
        const int WATCH_TICKS = 60;

        static readonly Dictionary<IMyCubeGrid, int> Watched = new Dictionary<IMyCubeGrid, int>();
        static readonly List<IMyCubeGrid> Converted = new List<IMyCubeGrid>();
        static readonly List<IMyCubeGrid> Grids = new List<IMyCubeGrid>();
        static readonly List<IMyPlayer> Players = new List<IMyPlayer>();

        internal static void Watch(IMyCubeGrid grid)
        {
            if (!Watched.ContainsKey(grid))
                grid.OnIsStaticChanged += OnStaticChanged;
            Watched[grid] = WATCH_TICKS;
        }

        /// <summary>Makes the grid a station or a ship, here and on the clients, as a player asked.</summary>
        internal static void Convert(IMyCubeGrid grid, bool toStatic)
        {
            if (grid.Closed || grid.IsStatic == toStatic)
                return;
            // A watch left from an earlier split would turn the ship back into a station.
            if (Watched.ContainsKey(grid))
                Unwatch(grid);
            Converted.Remove(grid);
            if (toStatic)
                StationConversion.MakeStatic(grid);
            else
                StationConversion.MakeShip(grid);
            if (grid.IsStatic == toStatic)
                Notify(grid, new GridConvertedPacket { GridId = grid.EntityId, IsStatic = toStatic });
        }

        // Raised inside MyCubeGrid.OnConvertToDynamic, before it changes the physics: the grid is restored next frame.
        static void OnStaticChanged(IMyCubeGrid grid, bool isStatic)
        {
            if (!isStatic && !Converted.Contains(grid))
                Converted.Add(grid);
        }

        internal static void Update()
        {
            if (Converted.Count > 0)
            {
                foreach (var grid in Converted)
                {
                    if (grid.Closed || grid.IsStatic)
                        continue;
                    StationConversion.MakeStatic(grid);
                    Notify(grid, new StaticRestorePacket { GridId = grid.EntityId });
                }
                Converted.Clear();
            }

            if (Watched.Count == 0)
                return;
            Grids.Clear();
            Grids.AddRange(Watched.Keys);
            foreach (var grid in Grids)
            {
                int left = Watched[grid] - 1;
                if (left > 0 && !grid.Closed)
                    Watched[grid] = left;
                else
                    Unwatch(grid);
            }
            Grids.Clear();
        }

        internal static void Clear()
        {
            Grids.Clear();
            Grids.AddRange(Watched.Keys);
            foreach (var grid in Grids)
                Unwatch(grid);
            Grids.Clear();
            Converted.Clear();
        }

        static void Unwatch(IMyCubeGrid grid)
        {
            grid.OnIsStaticChanged -= OnStaticChanged;
            Watched.Remove(grid);
        }

        // The players in sync range, who have the grid. The others receive it as it is when they come near;
        // the grid's radius covers a player near its edge.
        static void Notify(IMyCubeGrid grid, NetworkPackage packet)
        {
            ulong server = MyAPIGateway.Multiplayer.ServerId;
            BoundingSphereD volume = grid.WorldVolume;
            double range = MyAPIGateway.Session.SessionSettings.SyncDistance + volume.Radius;
            double rangeSquared = range * range;
            Players.Clear();
            MyAPIGateway.Players.GetPlayers(Players);
            foreach (var player in Players)
            {
                if (player.SteamUserId == server)
                    continue;
                if (Vector3D.DistanceSquared(player.GetPosition(), volume.Center) <= rangeSquared)
                    NetworkManager.Instance.TransmitToPlayer(packet, player.SteamUserId);
            }
            Players.Clear();
        }
    }
}
