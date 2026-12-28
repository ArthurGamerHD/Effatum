using System;
using System.IO;
using Adk.Utils;
using BuildersToolkit.Client.Hud;
using Sandbox.Definitions;
using Sandbox.ModAPI;
using VRage;
using VRage.Game.ModAPI;
using VRage.Utils;
using VRageMath;

namespace BuildersToolkit.Client.Editor
{
    /// <summary>
    /// Replaces the world's skybox with a drawn one (<see cref="SkyboxDesign"/>), for this player only; the server
    /// keeps the choice with the player's options (OptionsSync). The game sends the environment definition's texture path to the renderer every frame, so a
    /// new path there is a new sky; the path is of a cube map written to the mod's local storage.
    /// </summary>
    static class EditorSkybox
    {
        // A change is drawn once it rests this long: each new texture shows black while it loads.
        static readonly TimeSpan Settle = TimeSpan.FromSeconds(0.2);
        static readonly SkyboxDesign DefaultDesign = new SkyboxDesign { Background = new Color(48, 48, 48), PatternColor = new Color(64, 64, 64), Pattern = SkyboxPattern.Grid, Axis = SkyboxAxis.Colored, AmbientColor = Color.White };

        static MyEnvironmentDefinition _environment;
        static string _originalTexture;
        static MyOrientation _originalOrientation;
        static string _file;
        static SkyboxDesign? _drawn;
        static DateTime _drawAt;
        static bool _drawing;
        // Goes up when the sky is put back: a drawing begun before it is not shown.
        static int _run;

        public static bool IsEnabled { get; private set; }

        public static SkyboxDesign Design { get; private set; } = DefaultDesign;

        public static void Enable()
        {
            if (IsEnabled)
                return;
            MyEnvironmentDefinition environment = MyDefinitionManager.Static.EnvironmentDefinition;
            if (environment == null)
                return;
            // The session's own skybox wins over the definition's, and is saved with the world, so it is left alone.
            // Only the checkpoint shows it to mods.
            if (!string.IsNullOrEmpty(MyAPIGateway.Session.GetCheckpoint(null).CustomSkybox))
            {
                FailureToast.Show("This world sets its own skybox, which can't be replaced");
                return;
            }
            _environment = environment;
            _originalTexture = environment.EnvironmentTexture;
            _originalOrientation = environment.EnvironmentOrientation;
            _drawAt = DateTime.UtcNow;
            IsEnabled = true;
        }

        public static void Disable()
        {
            if (!IsEnabled)
                return;
            IsEnabled = false;
            _run++;
            _environment.EnvironmentTexture = _originalTexture;
            _environment.EnvironmentOrientation = _originalOrientation;
            _environment = null;
            _originalTexture = null;
            _drawn = null;
            Delete(_file);
            _file = null;
        }

        public static void SetDesign(SkyboxDesign design)
        {
            design.Background.A = 255;
            design.PatternColor.A = 255;
            design.AmbientColor.A = 255;
            if (design.Equals(Design))
                return;
            Design = design;
            _drawAt = DateTime.UtcNow + Settle;
        }

        /// <summary>Each frame.</summary>
        public static void Update()
        {
            if (IsEnabled && !_drawing && DateTime.UtcNow >= _drawAt && !(_drawn.HasValue && _drawn.Value.Equals(Design)))
                Draw(Design);
        }

        public static void Unload()
        {
            Disable();
            _drawing = false;
            Design = DefaultDesign;
        }

        static void Draw(SkyboxDesign design)
        {
            // The renderer keeps textures by path, so each design has its own file.
            string file = "skybox-" + design.Name + ".dds";
            // The renderer finds the ambient light by the skybox's name, so a new light needs the same sky under a new
            // name: copied, as drawing it is slow.
            string same = _drawn.HasValue && _drawn.Value.HasSameSky(design) && _file != file ? _file : null;
            int run = _run;
            Exception failure = null;
            _drawing = true;
            MyAPIGateway.Parallel.StartBackground(() =>
            {
                try
                {
                    if (design.HasAmbient)
                        Write(AmbientFile(file), design.EncodeAmbient());
                    if (same != null)
                        Copy(same, file);
                    else
                        Write(file, design.Encode());
                }
                catch (Exception e)
                {
                    failure = e;
                }
            }, () =>
            {
                // Unloaded meanwhile: the API is gone.
                if (MyAPIGateway.Utilities == null)
                    return;
                _drawing = false;
                if (run != _run)
                {
                    if (file != _file)
                        Delete(file);
                    // Being read, it may have outlived Disable.
                    if (same != _file)
                        Delete(same);
                    return;
                }
                if (failure != null)
                {
                    LogHelper.Log(MyLogSeverity.Error,
                        "BuildersToolkit: could not write " + file + ": " + failure.Message);
                    FailureToast.Show("The skybox image could not be saved");
                    Disable();
                    return;
                }
                Show(design, file);
            });
        }

        // The renderer lights the world from the file of this name beside the skybox, when there is one, instead of from
        // the skybox itself (MyRender11, SkyboxIndirect).
        static string AmbientFile(string file)
        {
            return Path.GetFileNameWithoutExtension(file) + "Indirect.dds";
        }

        static void Write(string file, byte[] data)
        {
            using (BinaryWriter writer =
                   MyAPIGateway.Utilities.WriteBinaryFileInLocalStorage(file, typeof(EditorSkybox)))
                writer.Write(data);
        }

        static void Copy(string from, string to)
        {
            using (BinaryReader reader =
                   MyAPIGateway.Utilities.ReadBinaryFileInLocalStorage(from, typeof(EditorSkybox)))
            using (BinaryWriter writer =
                   MyAPIGateway.Utilities.WriteBinaryFileInLocalStorage(to, typeof(EditorSkybox)))
                reader.BaseStream.CopyTo(writer.BaseStream);
        }

        static void Show(SkyboxDesign design, string file)
        {
            IMyGamePaths paths = MyAPIGateway.Utilities.GamePaths;
            _environment.EnvironmentTexture = Path.Combine(paths.UserDataPath, "Storage", paths.ModScopeName, file);
            // The vanilla sky is turned; this one's sides face the world's axes.
            _environment.EnvironmentOrientation = new MyOrientation(0f, 0f, 0f);
            if (_file != file)
                Delete(_file);
            _file = file;
            _drawn = design;
        }

        static void Delete(string file)
        {
            if (file == null)
                return;
            try
            {
                MyAPIGateway.Utilities.DeleteFileInLocalStorage(file, typeof(EditorSkybox));
                MyAPIGateway.Utilities.DeleteFileInLocalStorage(AmbientFile(file), typeof(EditorSkybox));
            }
            catch (Exception e)
            {
                LogHelper.Log(MyLogSeverity.Warning, "BuildersToolkit: could not delete " + file + ": " + e.Message);
            }
        }
    }
}
