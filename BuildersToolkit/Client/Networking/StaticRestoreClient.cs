using System.Collections.Generic;
using BuildersToolkit.Common.Grids;
using BuildersToolkit.Common.Networking;
using Generated;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;

namespace BuildersToolkit.Client.Networking
{
    /// <summary>
    /// The client's half of the server's StaticRestore, and of its conversions a player asked for. The
    /// restore packet and the game's own convert-to-ship event travel separately: a grid still static when the packet
    /// arrives is watched until the game converts it.
    /// </summary>
    internal static class StaticRestoreClient
    {
        const int WATCH_TICKS = 300;

        static readonly Dictionary<IMyCubeGrid, int> Watched = new Dictionary<IMyCubeGrid, int>();
        static readonly List<IMyCubeGrid> Converted = new List<IMyCubeGrid>();
        static readonly List<IMyCubeGrid> Grids = new List<IMyCubeGrid>();

        [NetworkCallback(typeof(StaticRestorePacket), NetworkCallbackFilter.FromServer | NetworkCallbackFilter.IsClient)]
        internal static void OnRestore(ReceivedPacketEventArgs args)
        {
            // An offline game or listen host is the server, which restored the grid itself.
            if (MyAPIGateway.Session.IsServer)
                return;
            var grid = MyAPIGateway.Entities.GetEntityById(args.UnWrap<StaticRestorePacket>().GridId) as IMyCubeGrid;
            if (grid == null || grid.Closed)
                return;
            if (!grid.IsStatic)
            {
                StationConversion.MakeStatic(grid);
                return;
            }
            if (!Watched.ContainsKey(grid))
                grid.OnIsStaticChanged += OnStaticChanged;
            Watched[grid] = WATCH_TICKS;
        }

        [NetworkCallback(typeof(GridConvertedPacket), NetworkCallbackFilter.FromServer | NetworkCallbackFilter.IsClient)]
        internal static void OnConverted(ReceivedPacketEventArgs args)
        {
            if (MyAPIGateway.Session.IsServer)
                return;
            var packet = args.UnWrap<GridConvertedPacket>();
            var grid = MyAPIGateway.Entities.GetEntityById(packet.GridId) as IMyCubeGrid;
            if (grid == null || grid.Closed)
                return;
            // A watch left from an earlier split would turn the ship back into a station.
            Unwatch(grid);
            Converted.Remove(grid);
            if (packet.IsStatic)
                StationConversion.MakeStatic(grid);
            else
                StationConversion.MakeShip(grid);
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
                    StationConversion.MakeStatic(grid);
                    Unwatch(grid);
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

        internal static void Unload()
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
            if (Watched.Remove(grid))
                grid.OnIsStaticChanged -= OnStaticChanged;
        }
    }
}
