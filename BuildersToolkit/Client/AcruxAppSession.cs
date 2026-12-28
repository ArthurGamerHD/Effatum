using BuildersToolkit.Client.Helpers;
using BuildersToolkit.Client;
using BuildersToolkit.Client.Building;
using BuildersToolkit.Client.Editor;
using System;
using System.IO;
using Acrux.Styling;
using Adk.Utils;
using Acrux.Toolkit;
using BuildersToolkit.Client.Hud;
using BuildersToolkit.Client.Keybinding;
using BuildersToolkit.Client.Networking;
using BuildersToolkit.Common;
using BuildersToolkit.Server;
using Generated;
using BuildersToolkit.Client.Tools;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.Components;
using VRage.Utils;

namespace BuildersToolkit
{
    /// <summary>
    /// Connects this mod to the Acrux UI mod. No Acrux type may be touched before <see cref="IsUiReady"/>:
    /// mods load in any order, so the toolkit may announce itself after this LoadData.
    /// </summary>
    [MySessionComponentDescriptor(MyUpdateOrder.Simulation)]
    public sealed class AcruxAppSession : MySessionComponentBase
    {
        // Private mod-message channels: mod messages are global, so every mod needs its own. dotnet new picked these at
        // random; keep them unique if you copy this file into another mod.
        const long TOOLKIT_REPLY_CHANNEL = 416057421156671083L;

        // The jobs' network channel; also picked at random, keep it unique between mods.
        const ushort NETWORK_CHANNEL = 48217;

        NetworkManager _network;

        public static AcruxAppSession Instance { get; private set; }

        /// <summary>The Acrux UI API is connected; the HUD may build its views.</summary>
        public static bool IsUiReady { get; private set; }

        public MyObjectBuilder_Checkpoint.ModItem Mod { get; private set; }

        public static ToolRegistry Tools { get; private set; }

        HudOverlay _hud;
        static bool _noticesShown;

        public override void LoadData()
        {
            LogHelper.LogInfo("Init - Version " + Constants.VersionName);
            
            Instance = this;
            Mod = ModContext.ModItem;
            _network = new NetworkManager(new NetworkParameters(NETWORK_CHANNEL, 48 * 1024, 4 * 1024 * 1024, 128));
            _network.Init();
            JobServer.Load();
            if (MyAPIGateway.Utilities.IsDedicated)
                return;

            Ui.ClientName = "Effatum";
            AcruxUiToolkitClient.Connect(TOOLKIT_REPLY_CHANNEL, OnUiReady);

            UserSettings.Load();
            Keybinds.Load(Mod);
            ModTexts.Load(ModContext.ModPathData);
        }

        void OnUiReady()
        {
            // Style sources are read from this mod first, then from the toolkit (its Fluent theme lives there).
            StyleSheet.SourceLoader = LoadModFile;
            StyleSheet.SourceLoadFailed = (source, error) =>
                LogHelper.Log(MyLogSeverity.Warning,"BuildersToolkit: skipped style '" + source + "': " + error.Message);

            IsUiReady = true;
            Tools = CreateTools();
            _hud = new HudOverlay(Tools);
            OptionsSync.Start(Tools);
        }

        static ToolRegistry CreateTools()
        {
            var tools = new ToolRegistry();
            tools.Register("Move", "BuildersToolkit_Move",
                "Moves the selected blocks to a new place, turning or flipping them on the way.", new MoveTool());
            tools.Register("Clone", "BuildersToolkit_Clone",
                "Places copies of the selected blocks, keeping the originals.", new CloneTool());
            tools.Register("Stack", "BuildersToolkit_Stack",
                "Repeats the selected blocks side by side along the axes you scroll.", new StackTool());
            tools.Register("Smear", "BuildersToolkit_Smear",
                "Drags copies of the selected blocks along the camera direction, diagonals included.", new SmearTool());
            tools.Register("Extrude", "BuildersToolkit_Extrude",
                "Grows or shrinks the aimed face of connected blocks by one layer.", new ExtrudeTool());
            tools.Register("Link", "BuildersToolkit_Link",
                "Joins a rotor, hinge, suspension or piston to its head, or two connectors, and parts them again.",
                new WorldLinkTool());
            tools.Register("Erase", "Cross",
                "Removes connected blocks of the aimed type, or every block inside a selection.", new EraseTool());
            return tools;
        }

        public override void Simulate()
        {
            if (MyAPIGateway.Session.IsServer)
            {
                JobServer.Update();
                CharacterParking.Update();
                SkinProbe.Update();
            }
            else
            {
                StaticRestoreClient.Update();
                BlocksAddedClient.Update();
            }
            WorldEnvironment.Update();
            if (!MyAPIGateway.Utilities.IsDedicated)
            {
                SkinProbeClient.Update();
                EditorSun.Update();
            }
        }

        public override void HandleInput()
        {
            ShowNotices();
            if (_hud != null)
                _hud.HandleInput();
            SpectatorSpeedHold.Remember();
            OptionsSync.Update();
        }

        // Notices made while loading wait for the player: chat written on the loading screen is never seen. Written to
        // this client's chat only.
        static void ShowNotices()
        {
            if (_noticesShown || MyAPIGateway.Session?.Player?.Character == null)
                return;
            _noticesShown = true;
            foreach (string notice in Keybinds.TakeNotices())
                MyAPIGateway.Utilities.ShowMessage("Effatum", notice);
        }

        public override void Draw()
        {
            ParkedCharacters.Update();
            EditorSkybox.Update();
            EditorSun.Update();
            EditorScreen.DrawWorld();
            if (_hud != null)
                _hud.Draw();
        }

        string LoadModFile(string path)
        {
            path = path.TrimStart('/');
            if (!MyAPIGateway.Utilities.FileExistsInModLocation(path, Mod))
                return null;
            using (TextReader reader = MyAPIGateway.Utilities.ReadFileInModLocation(path, Mod))
                return reader.ReadToEnd();
        }

        protected override void UnloadData()
        {
            _noticesShown = false;
            if (!MyAPIGateway.Utilities.IsDedicated)
            {
                if (IsUiReady)
                {
                    ConfigScreen.Unload();
                    EditorScreen.Unload();
                    if (_hud != null)
                        _hud.Dispose();
                    _hud = null;
                    StyleSheet.SourceLoader = null;
                    StyleSheet.SourceLoadFailed = null;
                }

                AcruxUiToolkitClient.Disconnect();
            }

            if (_network != null)
                _network.Dispose();
            _network = null;
            JobServer.Unload();
            CharacterParking.Unload();
            EnvironmentServer.Unload();
            SkinProbe.Unload();
            SkinProbeClient.Unload();
            ArmorSkins.Unload();
            BuildersToolkit.Client.Editor.MagicSelectTool.Unload();
            WorldEnvironment.Unload();
            EditorSkybox.Unload();
            EditorSun.Unload();
            ParkedCharacters.Unload();
            JobClient.Unload();
            OptionsSync.Unload();
            StaticRestoreClient.Unload();
            BlocksAddedClient.Unload();
            AudioHelper.Unload();
            FailureToast.Unload();
            ToolbarPages.Unload();
            BlockStageMemory.Unload();
            KeybindActions.Clear();
            Keybinds.Unload();
            BuildModes.Unload();

            IsUiReady = false;
            Tools = null;
            Instance = null;
        }
    }
}