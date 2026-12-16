using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Serialization;
using Adk.Utils;
using BuildersToolkit.Client.Keybinding;
using Sandbox.ModAPI;
using VRage.Utils;

namespace BuildersToolkit.Client
{
    /// <summary>
    /// Developer settings, with no in-game control: edit Settings.xml in the mod's local storage (written with the
    /// defaults on the first load) and reload the world.
    /// </summary>
    public sealed class UserSettings
    {
        const string FILE = "Settings.xml";

        static UserSettings _current = new UserSettings();

        public static UserSettings Current => _current;

        /// <summary>
        /// The selected blocks' highlight cycles between the two corners' colours instead of staying purple. Off by
        /// default: every colour change turns the highlight on again, which leaks a game event handler unless the
        /// HighlightLeakFix plugin is loaded (see BlockHighlight.Recolor).
        /// </summary>
        public bool MultiColorHighlight { get; set; }

        /// <summary>
        /// The player's keybinds, over the mod's Data/Keybinds.xml: an action listed here keeps only these chords
        /// (see <see cref="Keybinding.Keybinds"/>).
        /// </summary>
        [XmlArray("Keybinds")]
        [XmlArrayItem("Context")]
        public List<KeybindContext> Keybinds { get; set; } = new List<KeybindContext>();

        public static void Load()
        {
            _current = new UserSettings();
            try
            {
                if (!MyAPIGateway.Utilities.FileExistsInLocalStorage(FILE, typeof(UserSettings)))
                {
                    Save();
                    return;
                }
                string xml;
                using (TextReader reader = MyAPIGateway.Utilities.ReadFileInLocalStorage(FILE, typeof(UserSettings)))
                    xml = reader.ReadToEnd();
                _current = MyAPIGateway.Utilities.SerializeFromXML<UserSettings>(xml) ?? new UserSettings();
            }
            catch (Exception e)
            {
                LogHelper.Log(MyLogSeverity.Error,"BuildersToolkit: could not read " + FILE + ", using defaults: " + e.Message);
            }
        }

        public static void Save()
        {
            try
            {
                using (TextWriter writer = MyAPIGateway.Utilities.WriteFileInLocalStorage(FILE, typeof(UserSettings)))
                    writer.Write(MyAPIGateway.Utilities.SerializeToXML(_current));
            }
            catch (Exception e)
            {
                LogHelper.Log(MyLogSeverity.Error,"BuildersToolkit: could not write " + FILE + ": " + e.Message);
            }
        }
    }
}
