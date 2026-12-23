using System.Collections.Generic;
using BuildersToolkit.Common;
using BuildersToolkit.Common.Networking;
using Generated;
using Sandbox.Definitions;
using Sandbox.ModAPI;
using VRage;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.ObjectBuilders;
using VRageMath;

namespace BuildersToolkit.Server
{
    /// <summary>
    /// Finds which armor skins a player owns, which only the game can tell: their game inventory is not open to mods.
    /// A small static grid, kept on the player so the game sends it to their client, holds one block per skin. The game
    /// only sends grids with physics, so it has some, turned off here and by every client, which also hides it
    /// (Client.Networking.SkinProbeClient): it touches nothing and is never seen. The client asks the game to skin each block;
    /// the game's server keeps a skin only if the player owns it (its inventory and DLC checks), and paints the block
    /// in any case, so a block in the request's colour has had its answer.
    /// </summary>
    public static class SkinProbe
    {
        /// <summary>The probe grid's name, by which every client hides it.</summary>
        public const string GRID_NAME = "Effatum skin probe";

        // Long enough for the game to send the grid to a far client and its requests back.
        const int TIMEOUT_TICKS = 60 * 20;

        static readonly Vector3 StartColor = new Vector3(0f, -1f, -1f);
        static readonly Vector3 RequestColor = new Vector3(0.5f, 0.25f, 0.25f);

        sealed class Probe
        {
            public IMyCubeGrid Grid;
            public List<MyAssetModifierDefinition> Skins;
            public int Ticks;
        }

        static readonly Dictionary<ulong, Probe> Running = new Dictionary<ulong, Probe>();
        static readonly Dictionary<ulong, HashSet<string>> Owned = new Dictionary<ulong, HashSet<string>>();
        static readonly List<ulong> Done = new List<ulong>();

        /// <summary>
        /// Whether <paramref name="player"/> may use the skin: by the probe's answer once there is one, else only skins
        /// of DLCs they own.
        /// </summary>
        public static bool Allows(ulong player, MyAssetModifierDefinition skin)
        {
            HashSet<string> owned;
            if (Owned.TryGetValue(player, out owned))
                return owned.Contains(skin.Id.SubtypeName);
            return skin.DLCs != null && skin.DLCs.Length > 0 && MyAPIGateway.DLC.HasDefinitionDLC(skin, player);
        }

        [NetworkCallback(typeof(SkinProbeRequestPacket), NetworkCallbackFilter.IsServer)]
        internal static void OnRequest(ReceivedPacketEventArgs args)
        {
            ulong sender = args.SenderId;
            HashSet<string> owned;
            if (Owned.TryGetValue(sender, out owned))
            {
                SendResult(sender, owned);
                return;
            }
            if (Running.ContainsKey(sender))
                return;
            IMyPlayer player = HumanPlayers.Find(sender);
            if (player == null || player.Character == null || ArmorSkins.All.Count == 0)
                return;

            IMyCubeGrid grid = Create(player.Character.GetPosition(), ArmorSkins.All);
            if (grid == null)
                return;
            Running[sender] = new Probe { Grid = grid, Skins = ArmorSkins.All };
            var packet = new SkinProbeGridPacket { GridId = grid.EntityId, ColorMaskHsv = RequestColor };
            foreach (MyAssetModifierDefinition skin in ArmorSkins.All)
                packet.Skins.Add(skin.Id.SubtypeName);
            Send(packet, sender);
        }

        static IMyCubeGrid Create(Vector3D position, List<MyAssetModifierDefinition> skins)
        {
            var builder = new MyObjectBuilder_CubeGrid
            {
                GridSizeEnum = MyCubeSize.Small,
                IsStatic = true,
                CreatePhysics = true,
                DisplayName = GRID_NAME,
                PersistentFlags = MyPersistentEntityFlags2.Enabled | MyPersistentEntityFlags2.InScene,
                PositionAndOrientation = new MyPositionAndOrientation(MatrixD.CreateTranslation(position))
            };
            for (int i = 0; i < skins.Count; i++)
                builder.CubeBlocks.Add(new MyObjectBuilder_CubeBlock
                {
                    SubtypeName = "SmallBlockArmorBlock",
                    Min = new SerializableVector3I(i, 0, 0),
                    ColorMaskHSV = StartColor
                });
            var grid = MyAPIGateway.Entities.CreateFromObjectBuilderAndAdd(builder) as IMyCubeGrid;
            if (grid == null)
                return null;
            // Before the next physics step: the grid stands on the player.
            if (grid.Physics != null)
                grid.Physics.Enabled = false;
            grid.Save = false;
            // The builder's name alone gives way to a generated one.
            grid.CustomName = GRID_NAME;
            return grid;
        }

        /// <summary>Each simulation frame: keeps the probes on their players and reads the answers.</summary>
        public static void Update()
        {
            if (Running.Count == 0)
                return;
            foreach (KeyValuePair<ulong, Probe> pair in Running)
            {
                Probe probe = pair.Value;
                if (probe.Grid.MarkedForClose || ++probe.Ticks > TIMEOUT_TICKS)
                {
                    Done.Add(pair.Key);
                    continue;
                }
                IMyPlayer player = HumanPlayers.Find(pair.Key);
                if (player != null && player.Character != null)
                    probe.Grid.SetPosition(player.Character.GetPosition());
                if (Answered(probe))
                {
                    var owned = new HashSet<string>();
                    for (int i = 0; i < probe.Skins.Count; i++)
                    {
                        IMySlimBlock block = probe.Grid.GetCubeBlock(new Vector3I(i, 0, 0));
                        if (block != null && block.SkinSubtypeId == probe.Skins[i].Id.SubtypeId)
                            owned.Add(probe.Skins[i].Id.SubtypeName);
                    }
                    Owned[pair.Key] = owned;
                    SendResult(pair.Key, owned);
                    Done.Add(pair.Key);
                }
            }
            foreach (ulong player in Done)
            {
                Probe probe = Running[player];
                Running.Remove(player);
                if (!probe.Grid.MarkedForClose)
                    probe.Grid.Close();
            }
            Done.Clear();
        }

        static bool Answered(Probe probe)
        {
            for (int i = 0; i < probe.Skins.Count; i++)
            {
                IMySlimBlock block = probe.Grid.GetCubeBlock(new Vector3I(i, 0, 0));
                if (block == null || Vector3.DistanceSquared(block.ColorMaskHSV, RequestColor) > 0.0025f)
                    return false;
            }
            return true;
        }

        static void SendResult(ulong player, HashSet<string> owned)
        {
            var packet = new SkinProbeResultPacket();
            packet.Skins.AddRange(owned);
            Send(packet, player);
        }

        static void Send(NetworkPackage packet, ulong steamId)
        {
            bool local = !MyAPIGateway.Utilities.IsDedicated && steamId == MyAPIGateway.Multiplayer.MyId;
            NetworkManager.Instance.TransmitToPlayer(packet, steamId, local);
        }

        public static void Unload()
        {
            foreach (Probe probe in Running.Values)
                if (!probe.Grid.MarkedForClose)
                    probe.Grid.Close();
            Running.Clear();
            Owned.Clear();
            Done.Clear();
        }
    }
}
