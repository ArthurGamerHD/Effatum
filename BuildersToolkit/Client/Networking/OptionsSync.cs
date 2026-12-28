using System;
using BuildersToolkit.Client.Building;
using BuildersToolkit.Client.Editing;
using BuildersToolkit.Client.Editor;
using BuildersToolkit.Client.Tools;
using BuildersToolkit.Common.Networking;
using Generated;
using VRageMath;

namespace BuildersToolkit.Client.Networking
{
    /// <summary>
    /// The player's options (placement options, build modes, the slot's tool, the sky) as the server keeps them in
    /// the save: loaded once the HUD is up, then sent back whenever they change, however they were changed (buttons,
    /// Ctrl+O, the picker). Nothing is sent before the saved ones arrive, so defaults never overwrite them.
    /// </summary>
    public static class OptionsSync
    {
        // Clicking through the buttons sends one update, not one per click.
        static readonly TimeSpan SendDelay = TimeSpan.FromSeconds(1);

        static ToolRegistry _tools;
        static bool _loaded;
        static bool _requested;
        static PlayerOptions _sent;
        static PlayerOptions _pending;
        static DateTime _changedAt;

        public static void Start(ToolRegistry tools)
        {
            _tools = tools;
            _loaded = false;
            _sent = null;
            _pending = null;
            _requested = false;
        }

        /// <summary>Each frame: sends the options a moment after they last changed.</summary>
        public static void Update()
        {
            // Start can run inside LoadData (Acrux calls back at once when it is already loaded), where a message to
            // the server is handled locally before the mods' handlers exist, and the game's loading fails.
            if (!_requested && _tools != null)
            {
                _requested = true;
                JobClient.Notify(new PlayerOptionsRequestPacket());
            }
            if (!_loaded)
                return;
            PlayerOptions current = Capture();
            DateTime now = DateTime.UtcNow;
            if (_pending == null || !current.SameAs(_pending))
            {
                _pending = current;
                _changedAt = now;
            }

            if (_pending.SameAs(_sent) || now - _changedAt < SendDelay)
                return;
            _sent = _pending;
            JobClient.Notify(new PlayerOptionsPacket { Options = _sent });
        }

        public static void Unload()
        {
            _tools = null;
            _loaded = false;
            _requested = false;
            _sent = null;
            _pending = null;
        }

        [NetworkCallback(typeof(PlayerOptionsPacket), NetworkCallbackFilter.FromServer | NetworkCallbackFilter.IsClient)]
        internal static void OnLoaded(ReceivedPacketEventArgs args)
        {
            var packet = args.UnWrap<PlayerOptionsPacket>();
            if (packet == null || _tools == null || _loaded)
                return;
            if (packet.Options != null)
                Apply(packet.Options);
            _loaded = true;
            _sent = Capture();
            _pending = _sent;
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
            for (int i = 0; i < _tools.Tools.Count; i++)
                if (_tools.Tools[i].Name == options.Tool)
                    _tools.Select(i);
            if (options.SkyboxColor != 0)
                EditorSkybox.SetDesign(new SkyboxDesign
                {
                    Background = new Color(options.SkyboxColor),
                    PatternColor = options.SkyboxPatternColor != 0
                        ? new Color(options.SkyboxPatternColor)
                        : EditorSkybox.Design.PatternColor,
                    Pattern = (SkyboxPattern)options.SkyboxPattern,
                    Axis = (SkyboxAxis)options.SkyboxAxis,
                    HasAmbient = options.Ambient,
                    AmbientColor = options.AmbientColor != 0
                        ? new Color(options.AmbientColor)
                        : EditorSkybox.Design.AmbientColor
                });
            if (options.Skybox)
                EditorSkybox.Enable();
            EditorSun.SetOff(options.NoSun);
        }

        static PlayerOptions Capture()
        {
            var current = _tools.Current;
            SkyboxDesign skybox = EditorSkybox.Design;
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
                Tool = current != null ? current.Name : null,
                Skybox = EditorSkybox.IsEnabled,
                SkyboxColor = skybox.Background.PackedValue,
                SkyboxPatternColor = skybox.PatternColor.PackedValue,
                SkyboxPattern = (int)skybox.Pattern,
                SkyboxAxis = (int)skybox.Axis,
                Ambient = skybox.HasAmbient,
                AmbientColor = skybox.AmbientColor.PackedValue,
                NoSun = EditorSun.IsOff
            };
        }
    }
}
