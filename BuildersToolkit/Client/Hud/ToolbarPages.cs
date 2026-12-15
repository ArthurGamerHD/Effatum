using System.Collections.Generic;
using Sandbox.Game;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using VRage.Utils;

namespace BuildersToolkit.Client.Hud
{
    /// <summary>
    /// The page each toolbar shows, followed from the page controls: mods cannot read MyToolbar.CurrentPage. A
    /// toolbar starts at page 1 when the session loads (the page is not saved) and changes only through PAGE1..PAGE0
    /// and TOOLBAR_UP / TOOLBAR_DOWN (MyToolbarComponent.HandleInput); a page set by visual scripting is missed.
    /// </summary>
    public static class ToolbarPages
    {
        static readonly MyStringId[] PageControls =
        {
            MyControlsSpace.PAGE1, MyControlsSpace.PAGE2, MyControlsSpace.PAGE3, MyControlsSpace.PAGE4,
            MyControlsSpace.PAGE5, MyControlsSpace.PAGE6, MyControlsSpace.PAGE7, MyControlsSpace.PAGE8,
            MyControlsSpace.PAGE9, MyControlsSpace.PAGE0
        };

        static readonly Dictionary<IMyToolbar, int> Pages = new Dictionary<IMyToolbar, int>();

        /// <summary>The toolbar the HUD shows now, or null.</summary>
        public static IMyToolbar Current
        {
            get
            {
                var player = MyAPIGateway.Session != null ? MyAPIGateway.Session.Player : null;
                return player != null ? player.CurrentToolbar : null;
            }
        }

        public static int CurrentPage
        {
            get
            {
                var toolbar = Current;
                int page;
                return toolbar != null && Pages.TryGetValue(toolbar, out page) ? page : 0;
            }
        }

        /// <summary>Each frame, while the game (not a screen or the chat) has the keyboard.</summary>
        public static void HandleInput()
        {
            var toolbar = Current;
            var input = MyAPIGateway.Input;
            if (toolbar == null || input == null || toolbar.PageCount <= 0)
                return;

            int page;
            Pages.TryGetValue(toolbar, out page);
            for (int i = 0; i < PageControls.Length && i < toolbar.PageCount; i++)
                if (input.IsNewGameControlPressed(PageControls[i]))
                    page = i;
            if (input.IsNewGameControlPressed(MyControlsSpace.TOOLBAR_UP))
                page = Mod(page + 1, toolbar.PageCount);
            if (input.IsNewGameControlPressed(MyControlsSpace.TOOLBAR_DOWN))
                page = Mod(page - 1, toolbar.PageCount);
            Pages[toolbar] = page;
        }

        /// <summary>What page slot <paramref name="slot"/> (0 for "1") of the current page holds.</summary>
        public static bool TryGetItem(int slot, out MyToolbarItemInfo item)
        {
            item = default(MyToolbarItemInfo);
            var toolbar = Current;
            if (toolbar == null || slot < 0 || slot >= toolbar.SlotCount)
                return false;
            return toolbar.TryGetItem(CurrentPage * toolbar.SlotCount + slot, out item);
        }

        public static void Unload()
        {
            Pages.Clear();
        }

        static int Mod(int value, int count)
        {
            return (value % count + count) % count;
        }
    }
}
