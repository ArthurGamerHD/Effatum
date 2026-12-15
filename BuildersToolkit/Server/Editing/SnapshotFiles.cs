using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Adk.Utils;
using Sandbox.ModAPI;
using VRage.Utils;

namespace BuildersToolkit.Server.Editing
{
    /// <summary>
    /// Undo snapshots offloaded to the mod's local storage. Storage files cannot be listed, so an index names every
    /// live one: files left by a crash are deleted on the next load.
    /// </summary>
    public static class SnapshotFiles
    {
        const string INDEX = "undo-snapshots.index";

        static readonly HashSet<string> Live = new HashSet<string>();
        static readonly string SessionTag = Guid.NewGuid().ToString("N").Substring(0, 8);
        static int _next;

        public static void Load()
        {
            Live.Clear();
            var utilities = MyAPIGateway.Utilities;
            if (!utilities.FileExistsInLocalStorage(INDEX, typeof(SnapshotFiles)))
                return;
            using (TextReader reader = utilities.ReadFileInLocalStorage(INDEX, typeof(SnapshotFiles)))
            {
                string name;
                while ((name = reader.ReadLine()) != null)
                    if (name.Length > 0 && utilities.FileExistsInLocalStorage(name, typeof(SnapshotFiles)))
                        utilities.DeleteFileInLocalStorage(name, typeof(SnapshotFiles));
            }

            WriteIndex();
        }

        public static void Unload()
        {
            foreach (string name in Live)
                DeleteFile(name);
            Live.Clear();
            WriteIndex();
        }

        public static string Write(ulong owner, byte[] data)
        {
            string name = "undo-" + owner + "-" + SessionTag + "-" + ++_next + ".bin";
            using (BinaryWriter writer = MyAPIGateway.Utilities.WriteBinaryFileInLocalStorage(name, typeof(SnapshotFiles)))
            {
                writer.Write(data.Length);
                writer.Write(data);
            }

            Live.Add(name);
            WriteIndex();
            return name;
        }

        /// <summary>The file's data, or null if it is gone; the file is deleted either way.</summary>
        public static byte[] Take(string name)
        {
            byte[] data = null;
            try
            {
                if (MyAPIGateway.Utilities.FileExistsInLocalStorage(name, typeof(SnapshotFiles)))
                    using (BinaryReader reader =
                           MyAPIGateway.Utilities.ReadBinaryFileInLocalStorage(name, typeof(SnapshotFiles)))
                        data = reader.ReadBytes(reader.ReadInt32());
            }
            catch (Exception e)
            {
                LogHelper.Log(MyLogSeverity.Error,"BuildersToolkit: undo snapshot '" + name + "' unreadable: " + e.Message);
            }

            Delete(name);
            return data;
        }

        public static void Delete(string name)
        {
            if (!Live.Remove(name))
                return;
            DeleteFile(name);
            WriteIndex();
        }

        static void DeleteFile(string name)
        {
            if (MyAPIGateway.Utilities.FileExistsInLocalStorage(name, typeof(SnapshotFiles)))
                MyAPIGateway.Utilities.DeleteFileInLocalStorage(name, typeof(SnapshotFiles));
        }

        static void WriteIndex()
        {
            var text = new StringBuilder();
            foreach (string name in Live)
                text.AppendLine(name);
            using (TextWriter writer = MyAPIGateway.Utilities.WriteFileInLocalStorage(INDEX, typeof(SnapshotFiles)))
                writer.Write(text.ToString());
        }
    }
}
