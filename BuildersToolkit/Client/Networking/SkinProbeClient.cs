using System.Collections.Generic;
using BuildersToolkit.Client.Editing;
using BuildersToolkit.Common.Networking;
using BuildersToolkit.Server;
using Generated;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRageMath;

namespace BuildersToolkit.Client.Networking
{
    /// <summary>
    /// The client's half of the server's SkinProbe: asks once the player has a character, turns off the physics of and
    /// hides every probe grid the game sends (other players' too), and asks the game to skin its own probe's blocks.
    /// </summary>
    internal static class SkinProbeClient
    {
        // Asked again while unanswered: the server makes no probe while the player has no character.
        const int RETRY_TICKS = 60 * 30;
        const int MAX_TRIES = 5;
        // The game sends a far client the grid some frames after the packet.
        const int GRID_WAIT_TICKS = 60 * 15;

        static bool _hooked;
        static int _tries;
        static int _wait;
        static int _askTicks;
        static SkinProbeGridPacket _pending;
        static readonly List<IMyCubeGrid> Added = new List<IMyCubeGrid>();

        /// <summary>The armor skins the player owns, by subtype name; null until the server answers.</summary>
        public static HashSet<string> Owned { get; private set; }

        [NetworkCallback(typeof(SkinProbeGridPacket), NetworkCallbackFilter.FromServer | NetworkCallbackFilter.IsClient)]
        internal static void OnGrid(ReceivedPacketEventArgs args)
        {
            _pending = args.UnWrap<SkinProbeGridPacket>();
            _wait = 0;
        }

        [NetworkCallback(typeof(SkinProbeResultPacket), NetworkCallbackFilter.FromServer | NetworkCallbackFilter.IsClient)]
        internal static void OnResult(ReceivedPacketEventArgs args)
        {
            var result = args.UnWrap<SkinProbeResultPacket>();
            if (result != null)
                Owned = new HashSet<string>(result.Skins);
        }

        /// <summary>Each simulation frame on a player's game.</summary>
        public static void Update()
        {
            if (!_hooked)
            {
                _hooked = true;
                MyAPIGateway.Entities.OnEntityAdd += OnEntityAdd;
            }
            HideAdded();
            Ask();
            if (_pending != null)
                SendRequests();
        }

        static void Ask()
        {
            if (Owned != null || _tries >= MAX_TRIES || MyAPIGateway.Session.Player?.Character == null)
                return;
            if (_pending != null || _askTicks++ % RETRY_TICKS != 0)
                return;
            _tries++;
            JobClient.Notify(new SkinProbeRequestPacket());
        }

        static void SendRequests()
        {
            var grid = MyAPIGateway.Entities.GetEntityById(_pending.GridId) as IMyCubeGrid;
            if (grid == null || grid.MarkedForClose)
            {
                if (++_wait > GRID_WAIT_TICKS)
                    _pending = null;
                return;
            }
            Hide(grid);
            Vector3 color = _pending.ColorMaskHsv;
            for (int i = 0; i < _pending.Skins.Count; i++)
            {
                var cell = new Vector3I(i, 0, 0);
                grid.SkinBlocks(cell, cell, color, _pending.Skins[i]);
            }
            _pending = null;
        }

        static void OnEntityAdd(IMyEntity entity)
        {
            var grid = entity as IMyCubeGrid;
            if (grid == null || (grid.DisplayName != SkinProbe.GRID_NAME && grid.CustomName != SkinProbe.GRID_NAME))
                return;
            // At once, before the next physics step: the grid stands on its player.
            if (grid.Physics != null)
                grid.Physics.Enabled = false;
            Added.Add(grid);
        }

        // On the next frame: the game adds a grid's blocks after the grid.
        static void HideAdded()
        {
            if (Added.Count == 0)
                return;
            foreach (IMyCubeGrid grid in Added)
                if (!grid.MarkedForClose)
                    Hide(grid);
            Added.Clear();
        }

        static readonly List<IMySlimBlock> Blocks = new List<IMySlimBlock>();

        static void Hide(IMyCubeGrid grid)
        {
            grid.GetBlocks(Blocks);
            foreach (IMySlimBlock block in Blocks)
                BlockPreview.SetDithering(block, 1f);
            Blocks.Clear();
        }

        public static void Unload()
        {
            if (_hooked)
                MyAPIGateway.Entities.OnEntityAdd -= OnEntityAdd;
            _hooked = false;
            _tries = 0;
            _wait = 0;
            _askTicks = 0;
            _pending = null;
            Owned = null;
            Added.Clear();
            Blocks.Clear();
        }
    }
}
