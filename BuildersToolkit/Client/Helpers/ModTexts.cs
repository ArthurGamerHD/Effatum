using System;
using System.IO;
using Adk.Utils;
using VRage;
using VRage.Utils;

namespace BuildersToolkit.Client.Helpers
{
    /// <summary>
    /// Adds the mod's texts (Data/Localization/MyTexts.resx, English only) to the game's MyTexts, where the views look
    /// them up (View.Converters.LocKeyConverter). The game loads only .sbl localization bundles from mods, into their
    /// own contexts, so a mod's MyTexts entries are its own to load.
    /// </summary>
    static class ModTexts
    {
        public static void Load(string modPathData)
        {
            try
            {
                string path = Path.Combine(modPathData, "Localization");
                // Linux-native game paths mix separators; the file system wants one kind.
                if (path.EndsWith("/Localization", StringComparison.Ordinal))
                    path = path.Replace("\\", "/");
                MyTexts.LoadTexts(path);
            }
            catch (Exception e)
            {
                LogHelper.Log(MyLogSeverity.Warning, "BuildersToolkit: could not load the mod's texts: " + e.Message);
            }
        }
    }
}
