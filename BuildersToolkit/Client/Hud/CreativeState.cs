using Sandbox.ModAPI;

namespace BuildersToolkit.Client.Hud
{
    /// <summary>Whether the local player builds in creative: a creative world, or admin creative tools turned on.</summary>
    public static class CreativeState
    {
        /// <summary>
        /// The ModAPI has no CreativeToolsEnabled, but IMySession.EnableCopyPaste is MySession.IsCopyPastingEnabled:
        /// (CreativeToolsEnabled(me) &amp;&amp; HasCreativeRights) || (CreativeMode &amp;&amp; Settings.EnableCopyPaste).
        /// Outside a creative world the second term is false, so EnableCopyPaste is exactly "admin creative tools on".
        /// </summary>
        public static bool IsCreative
        {
            get
            {
                var session = MyAPIGateway.Session;
                return session != null && (session.CreativeMode || session.EnableCopyPaste);
            }
        }
    }
}
