using System;
using BuildersToolkit.Client.Building;
using BuildersToolkit.Client.Editing;
using BuildersToolkit.Client.Tools;
using BuildersToolkit.Common.Networking;
using Generated;
using Sandbox.ModAPI;

namespace BuildersToolkit.Client.Networking
{
    /// <summary>
    /// The player's options (placement options, build modes, the slot's tool) as the server keeps them in the save:
    /// loaded once the HUD is up, then sent back whenever they change, however they were changed (buttons, Ctrl+O,
    /// the picker). Nothing is sent before the saved ones arrive, so defaults never overwrite them.
    /// </summary>
    public static class OptionsSync
    {
        // Clicking through the buttons sends one update, not one per click.
        static readonly TimeSpan SendDelay = TimeSpan.FromSeconds(1);

        static ToolRegistry s_tools;
        static bool s_loaded;
        static bool s_requested;
        static PlayerOptions s_sent;
        static PlayerOptions s_pending;
        static DateTime s_changedAt;

        public static void Start(ToolRegistry tools)
        {
            s_tools = tools;
            s_loaded = false;
            s_sent = null;
            s_pending = null;
            s_requested = false;
        }

        /// <summary>Each frame: sends the options a moment after they last changed.</summary>
        public static void Update()
        {
            // Start can run inside LoadData (Acrux calls back at once when it is already loaded), where a message to
            // the server is handled locally before the mods' handlers exist, and the game's loading fails.
            if (!s_requested && s_tools != null)
            {
                s_requested = true;
                JobClient.Notify(new PlayerOptionsRequestPacket());
            }
            if (!s_loaded)
                return;
            PlayerOptions current = Capture();
            DateTime now = MyAPIGateway.Session.GameDateTime;
            if (s_pending == null || !current.SameAs(s_pending))
            {
                s_pending = current;
                s_changedAt = now;
            }

            if (s_pending.SameAs(s_sent) || now - s_changedAt < SendDelay)
                return;
            s_sent = s_pending;
            JobClient.Notify(new PlayerOptionsPacket { Options = s_sent });
        }

        public static void Unload()
        {
            s_tools = null;
            s_loaded = false;
            s_requested = false;
            s_sent = null;
            s_pending = null;
        }

        [NetworkCallback(typeof(PlayerOptionsPacket), NetworkCallbackFilter.FromServer | NetworkCallbackFilter.IsClient)]
        internal static void OnLoaded(ReceivedPacketEventArgs args)
        {
            var packet = args.UnWrap<PlayerOptionsPacket>();
            if (packet == null || s_tools == null || s_loaded)
                return;
            if (packet.Options != null)
                Apply(packet.Options);
            s_loaded = true;
            s_sent = Capture();
            s_pending = s_sent;
        }

        static void Apply(PlayerOptions options)
        {
            PlacementOptions.KeepExisting = options.KeepExisting;
            PlacementOptions.CopyEmpty = options.CopyEmpty;
            PlacementOptions.AllowPartial = options.AllowPartial;
            PlacementOptions.CopyEntities = options.CopyEntities;
            BuildModes.FastPlace = options.FastPlace;
            BuildModes.Bulldoze = options.Bulldoze;
            BuildModes.NoUpdate = options.NoUpdate;
            BuildModes.Replace = options.Replace;
            BuildModes.Angel = options.Angel;
            BuildModes.NoClip = options.NoClip;
            BuildModes.CancelInertia = options.CancelInertia;
            BuildModes.Tinker = options.Tinker;
            for (int i = 0; i < s_tools.Tools.Count; i++)
                if (s_tools.Tools[i].Name == options.Tool)
                    s_tools.Select(i);
        }

        static PlayerOptions Capture()
        {
            var current = s_tools.Current;
            return new PlayerOptions
            {
                KeepExisting = PlacementOptions.KeepExisting,
                CopyEmpty = PlacementOptions.CopyEmpty,
                AllowPartial = PlacementOptions.AllowPartial,
                CopyEntities = PlacementOptions.CopyEntities,
                FastPlace = BuildModes.FastPlace,
                Bulldoze = BuildModes.Bulldoze,
                NoUpdate = BuildModes.NoUpdate,
                Replace = BuildModes.Replace,
                Angel = BuildModes.Angel,
                NoClip = BuildModes.NoClip,
                CancelInertia = BuildModes.CancelInertia,
                Tinker = BuildModes.Tinker,
                Tool = current != null ? current.Name : null
            };
        }
    }
}
