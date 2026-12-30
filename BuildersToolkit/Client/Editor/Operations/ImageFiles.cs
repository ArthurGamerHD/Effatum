using System;
using System.Collections.Generic;
using System.IO;
using Adk.Image;
using Adk.Image.Dds;
using Adk.Image.Png;
using BuildersToolkit.Common.Editing;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using VRage.Library.Utils;

namespace BuildersToolkit.Client.Editor.Operations
{
    // The pictures in the mod's own storage folder, the only one a mod may read the player's files from.
    static class ImageFiles
    {
        // What a picture is kept at: blocks show far less, and a photo would fill the memory.
        const int MAX_SIDE = 1024;

        public static string Folder
        {
            get
            {
                IMyGamePaths paths = MyAPIGateway.Utilities.GamePaths;
                return Path.Combine(paths.UserDataPath, "Storage", paths.ModScopeName).Replace('\\', '/').TrimEnd('/');
            }
        }

        // As the player's file manager knows it: under Wine, z: is the whole disk.
        public static string ShownFolder
        {
            get
            {
                string folder = Folder;
                return folder.StartsWith("z:", StringComparison.OrdinalIgnoreCase) ? folder.Substring(2) : folder;
            }
        }

        public static List<string> List()
        {
            var names = new List<string>();
            string folder = Folder;
            foreach (string path in PathUtils.GetFilesRecursively(folder, "*"))
            {
                string name = Path.GetFileName(path);
                // Files in folders below cannot be read by the storage API.
                if (IsPicture(name) && string.Equals(Path.GetDirectoryName(path).Replace('\\', '/').TrimEnd('/'), folder,
                        StringComparison.OrdinalIgnoreCase))
                    names.Add(name);
            }
            names.Sort(StringComparer.OrdinalIgnoreCase);
            return names;
        }

        static bool IsPicture(string name)
        {
            // The skies EditorSkybox draws are kept here too.
            return HasExtension(name, ".png") ||
                   HasExtension(name, ".dds") && !name.StartsWith(EditorSkybox.FILE_PREFIX, StringComparison.OrdinalIgnoreCase);
        }

        static bool HasExtension(string name, string extension)
        {
            return name.EndsWith(extension, StringComparison.OrdinalIgnoreCase);
        }

        // Slow: not on the game's thread.
        public static ImageMap Read(string name)
        {
            byte[] data;
            using (BinaryReader reader = MyAPIGateway.Utilities.ReadBinaryFileInLocalStorage(name, typeof(ImageFiles)))
                data = reader.ReadBytes((int)reader.BaseStream.Length);
            ImageMap image;
            if (HasExtension(name, ".dds"))
            {
                RawRgbaBitmap bitmap = DdsDecoder.Decode(data);
                image = new ImageMap(bitmap.Width, bitmap.Height, bitmap.Pixels);
            }
            else
            {
                RawPngBitmap bitmap = RawPngBitmap.Load(data);
                image = new ImageMap(bitmap.Width, bitmap.Height, bitmap.Pixels);
            }
            float scale = Math.Min(1f, (float)MAX_SIDE / Math.Max(image.Width, image.Height));
            return image.Reduce((int)Math.Round(image.Width * scale), (int)Math.Round(image.Height * scale));
        }
    }
}
