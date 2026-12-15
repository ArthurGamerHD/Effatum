using HarmonyLib;
using VRage.Plugins;

namespace HighlightLeakFix;

public sealed class Plugin : IPlugin
{
    const string HARMONY_ID = "HighlightLeakFix";

    Harmony _harmony;

    public void Init(object gameInstance)
    {
        _harmony = new Harmony(HARMONY_ID);
        _harmony.PatchAll(typeof(Plugin).Assembly);
    }

    public void Update()
    {
    }

    public void Dispose()
    {
        _harmony?.UnpatchAll(HARMONY_ID);
        _harmony = null;
    }
}
