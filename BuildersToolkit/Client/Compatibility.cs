using System;
using System.Collections.Generic;
using System.IO;
using Adk.Utils;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Utils;

namespace BuildersToolkit.Client
{
    /// <summary>
    /// Other mods this one gives way to, from Data/Compatibility.xml in the mod's own folder, read once on load.
    /// </summary>
    public sealed class Compatibility
    {
        const string FILE = "Data/Compatibility.xml";

        static Compatibility _current = new Compatibility();

        public static Compatibility Current => _current;

        /// <summary>Workshop ids of mods with their own block picker (BlockPicker).</summary>
        public List<ulong> KnownBlockPickerMods { get; set; } = new List<ulong>();

        public static void Load(MyObjectBuilder_Checkpoint.ModItem mod)
        {
            _current = new Compatibility();
            try
            {
                if (!MyAPIGateway.Utilities.FileExistsInModLocation(FILE, mod))
                    return;
                string xml;
                using (TextReader reader = MyAPIGateway.Utilities.ReadFileInModLocation(FILE, mod))
                    xml = reader.ReadToEnd();
                _current = MyAPIGateway.Utilities.SerializeFromXML<Compatibility>(xml) ?? new Compatibility();
            }
            catch (Exception e)
            {
                LogHelper.Log(MyLogSeverity.Error, "BuildersToolkit: could not read " + FILE + ": " + e.Message);
            }
        }
    }
}
