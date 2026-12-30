using System;
using System.Collections.Generic;
using System.IO;
using Adk.Image;
using Adk.Utils;
using BuildersToolkit.Client.Hud;
using Sandbox.Definitions;
using Sandbox.ModAPI;
using VRage;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.Library.Utils;
using VRage.Utils;
using VRageMath;

namespace BuildersToolkit.Client.Editor
{
    /// <summary>
    /// Replaces the world's skybox with a drawn one (<see cref="SkyboxDesign"/>), its indirect light, or both, for this
    /// player only; the server keeps the choice with the player's options (OptionsSync). The game sends the environment definition's texture path to the renderer every frame, so a
    /// new path there is a new sky; the path is of a cube map written to the mod's local storage.
    /// </summary>
    static class EditorSkybox
    {
        // A change is drawn once it rests this long: each new texture shows black while it loads.
        static readonly TimeSpan Settle = TimeSpan.FromSeconds(0.2);
        // Longer for a new light on the world's own sky: each one copies its file, over 100 MB for the vanilla sky.
        static readonly TimeSpan CopySettle = TimeSpan.FromSeconds(0.5);
        static readonly SkyboxDesign DefaultDesign = new SkyboxDesign { Background = new Color(48, 48, 48), PatternColor = new Color(64, 64, 64), Pattern = SkyboxPattern.Grid, Axis = SkyboxAxis.Colored, AmbientColor = Color.White };

        // ImageFiles leaves these out of the pictures it lists.
        public const string FILE_PREFIX = "skybox-";

        static MyEnvironmentDefinition _environment;
        static string _originalTexture;
        static MyOrientation _originalOrientation;
        static string _file;
        static SkyboxDesign? _drawn;
        // The sky shown is the drawn one, not a copy of the world's.
        static bool _drawnReplaced;
        static DateTime _drawAt;
        static bool _drawing;
        // Goes up when the sky is put back: a drawing begun before it is not shown.
        static int _run;
        static bool _leftoversDeleted;

        /// <summary>The sky is replaced. The indirect light alone is <see cref="SkyboxDesign.HasAmbient"/>.</summary>
        public static bool IsEnabled { get; private set; }

        public static SkyboxDesign Design { get; private set; } = DefaultDesign;

        public static void Enable()
        {
            if (IsEnabled || !Begin())
                return;
            _drawAt = DateTime.UtcNow;
            IsEnabled = true;
        }

        public static void Disable()
        {
            if (!IsEnabled)
                return;
            IsEnabled = false;
            _drawAt = DateTime.UtcNow;
            if (!Design.HasAmbient)
                Restore();
        }

        // Keeps the world's own sky, to put back. False when it can't be changed.
        static bool Begin()
        {
            if (_environment != null)
                return true;
            MyEnvironmentDefinition environment = MyDefinitionManager.Static.EnvironmentDefinition;
            if (environment == null)
                return false;
            // The session's own skybox wins over the definition's, and is saved with the world, so it is left alone.
            // Only the checkpoint shows it to mods.
            if (!string.IsNullOrEmpty(MyAPIGateway.Session.GetCheckpoint(null).CustomSkybox))
            {
                FailureToast.Show("This world sets its own skybox, which can't be changed");
                return false;
            }
            DeleteLeftovers();
            _environment = environment;
            _originalTexture = environment.EnvironmentTexture;
            _originalOrientation = environment.EnvironmentOrientation;
            return true;
        }

        static void Restore()
        {
            if (_environment == null)
                return;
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
            if (design.HasAmbient && !Design.HasAmbient && !Begin())
                design.HasAmbient = false;
            Design = design;
            _drawAt = DateTime.UtcNow + (IsEnabled ? Settle : CopySettle);
            if (!IsEnabled && !design.HasAmbient)
                Restore();
        }

        /// <summary>Each frame.</summary>
        public static void Update()
        {
            if (_environment != null && !_drawing && DateTime.UtcNow >= _drawAt &&
                !(_drawn.HasValue && _drawnReplaced == IsEnabled && _drawn.Value.Equals(Design)))
                Draw(Design, IsEnabled);
        }

        public static void Unload()
        {
            IsEnabled = false;
            Restore();
            _drawing = false;
            _leftoversDeleted = false;
            Design = DefaultDesign;
        }

        static void Draw(SkyboxDesign design, bool replaced)
        {
            // The renderer keeps textures by path, and never again loads one whose file it once missed (it looks again
            // after the file is deleted, when the world unloads), so no name is used twice.
            string file = FILE_PREFIX + (replaced ? design.Name : design.AmbientName) + "-" +
                          DateTime.UtcNow.Ticks.ToString("x") + ".dds";
            // The renderer finds the ambient light by the skybox's name, so a new light needs the same sky under a new
            // name: copied, as drawing it is slow.
            string same = replaced && _drawn.HasValue && _drawnReplaced && _drawn.Value.HasSameSky(design)
                ? _file
                : null;
            string original = _originalTexture;
            var mods = new List<MyObjectBuilder_Checkpoint.ModItem>(MyAPIGateway.Session.Mods);
            int run = _run;
            Exception failure = null;
            _drawing = true;
            MyAPIGateway.Parallel.StartBackground(() =>
            {
                try
                {
                    if (design.HasAmbient)
                        Write(AmbientFile(file), design.EncodeAmbient());
                    if (!replaced)
                        CopyOriginal(original, mods, file);
                    else if (same != null)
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
                    Delete(file);
                    // Being read, it may have outlived Restore.
                    if (same != _file)
                        Delete(same);
                    return;
                }
                if (failure != null)
                {
                    LogHelper.Log(MyLogSeverity.Error,
                        "BuildersToolkit: could not write " + file + ": " + failure.Message);
                    FailureToast.Show("The skybox image could not be saved");
                    Delete(file);
                    IsEnabled = false;
                    SkyboxDesign off = Design;
                    off.HasAmbient = false;
                    Design = off;
                    Restore();
                    return;
                }
                Show(design, replaced, file);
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
                Copy(reader, to);
        }

        static void Copy(BinaryReader reader, string to)
        {
            using (BinaryWriter writer =
                   MyAPIGateway.Utilities.WriteBinaryFileInLocalStorage(to, typeof(EditorSkybox)))
                reader.BaseStream.CopyTo(writer.BaseStream);
        }

        static void CopyOriginal(string texture, List<MyObjectBuilder_Checkpoint.ModItem> mods, string to)
        {
            using (BinaryReader reader = OpenOriginal(texture, mods))
                Copy(reader, to);
        }

        // The game expands a mod's texture to its full path, and leaves its own relative to Content. The mod is matched
        // by its folder's name: on Linux, GetPath may be Windows-shaped while the definition's path is native.
        static BinaryReader OpenOriginal(string texture, List<MyObjectBuilder_Checkpoint.ModItem> mods)
        {
            string relative, failure;
            if (!ContentTexturePath.TryNormalize(texture, out relative, out failure))
                throw new FileNotFoundException(failure);
            string path = texture.Replace('\\', '/');
            int root = path.IndexOf("/Textures/", StringComparison.OrdinalIgnoreCase);
            if (root > 0)
            {
                string owner = LastSegment(path.Substring(0, root));
                foreach (MyObjectBuilder_Checkpoint.ModItem mod in mods)
                    if (string.Equals(LastSegment(mod.GetPath().Replace('\\', '/')), owner,
                            StringComparison.OrdinalIgnoreCase))
                        return MyAPIGateway.Utilities.ReadBinaryFileInModLocation(relative, mod);
            }
            return MyAPIGateway.Utilities.ReadBinaryFileInGameContent(relative);
        }

        static string LastSegment(string path)
        {
            path = path.TrimEnd('/');
            return path.Substring(path.LastIndexOf('/') + 1);
        }

        static void Show(SkyboxDesign design, bool replaced, string file)
        {
            IMyGamePaths paths = MyAPIGateway.Utilities.GamePaths;
            _environment.EnvironmentTexture = Path.Combine(paths.UserDataPath, "Storage", paths.ModScopeName, file);
            // The vanilla sky is turned; the drawn one's sides face the world's axes.
            _environment.EnvironmentOrientation = replaced ? new MyOrientation(0f, 0f, 0f) : _originalOrientation;
            Delete(_file);
            _file = file;
            _drawn = design;
            _drawnReplaced = replaced;
        }

        // The files of a session that ended in a crash. Once a session, before its first drawing.
        static void DeleteLeftovers()
        {
            if (_leftoversDeleted)
                return;
            _leftoversDeleted = true;
            try
            {
                IMyGamePaths paths = MyAPIGateway.Utilities.GamePaths;
                string folder = Path.Combine(paths.UserDataPath, "Storage", paths.ModScopeName);
                foreach (string path in PathUtils.GetFilesRecursively(folder, FILE_PREFIX + "*.dds"))
                    MyAPIGateway.Utilities.DeleteFileInLocalStorage(Path.GetFileName(path), typeof(EditorSkybox));
            }
            catch (Exception e)
            {
                LogHelper.Log(MyLogSeverity.Warning, "BuildersToolkit: could not delete old skyboxes: " + e.Message);
            }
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
