using System;
using System.IO;
using Adk.Utils;
using Sandbox.ModAPI;
using VRage.Input;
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

        /// <summary>With Ctrl, takes the block under the crosshair into the cube builder (BlockPicker).</summary>
        public MyKeys BlockPickerKey { get; set; } = MyKeys.G;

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

        static void Save()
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
