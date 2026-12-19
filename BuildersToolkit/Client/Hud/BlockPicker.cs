using BuildersToolkit.Client.Building;
using BuildersToolkit.Client.Helpers;
using BuildersToolkit.Client.Keybinding;
using Sandbox.Definitions;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using VRage;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.Game.ModAPI.Interfaces;
using VRage.Utils;
using VRageMath;

namespace BuildersToolkit.Client.Hud
{
    /// <summary>
    /// <see cref="Keybinds.Global.BlockPicker"/> takes the block under the crosshair into the cube builder, as
    /// dragging it onto the toolbar would, without the cursor, and onto the toolbar's current page if it is not there
    /// yet and a slot is free. Mods that pick blocks on Ctrl+G move it to Ctrl+F (a ModOverride of Data/Keybinds.xml).
    /// </summary>
    public static class BlockPicker
    {
        const double REACH = 100.0;

        /// <summary>Each frame, while the game (not a screen or the chat) has the keyboard.</summary>
        public static void HandleInput()
        {
            var input = MyAPIGateway.Input;
            var session = MyAPIGateway.Session;
            if (input == null || session == null || session.Player == null || !Keybinds.Global.BlockPicker.IsNewPressed() ||
                session.Player.Controller?.ControlledEntity is IMyShipController)
                return;

            var definition = GetAimedBlock()?.BlockDefinition as MyCubeBlockDefinition;
            if (definition == null)
                return;
            if (!definition.Public && !(session.CreativeMode || session.EnableCopyPaste))
            {
                MyAPIGateway.Utilities.ShowNotification("This block cannot be built", 2000, "Red");
                return;
            }
            ulong steamId = session.Player.SteamUserId;
            if (MyAPIGateway.DLC != null && !MyAPIGateway.DLC.HasDefinitionDLC(definition, steamId))
            {
                var dlc = MyAPIGateway.DLC.GetFirstMissingDefinitionDLC(definition, steamId);
                if (dlc != null)
                    MyAPIGateway.Utilities.ShowNotification(
                        string.Format(MyTexts.Get(MyStringId.GetOrCompute("RequiresDlc")).ToString(),
                            MyTexts.Get(dlc.DisplayName)), 2000, "Red");
                return;
            }

            Pick(definition);
        }

        static void Pick(MyCubeBlockDefinition definition)
        {
            PutOnToolbar(definition);
            // The colour tool first puts the character in the mode the cube builder builds from.
            MyCubeBuilder.Static.ActivateColorTool();
            // Activating the group's main block keeps the wheel cycling through its variants.
            var primary = definition.BlockVariantsGroup?.PrimaryGUIBlock;
            if (primary != null)
            {
                MyCubeBuilder.Static.Activate(primary.Id, true);
                MyCubeBuilder.Static.CubeBuilderState.CurrentBlockDefinition = definition;
            }
            else
            {
                MyCubeBuilder.Static.Activate(definition.Id);
            }
            AudioHelper.Play(AudioHelper.HudClick);
        }

        // A slot of the current page already holding the block or its group is selected by the game itself once the
        // block is in the builder (MyToolbarItemCubeBlock.Update); otherwise the first empty slot takes it. Mods can
        // neither select a character toolbar slot (Trigger refuses it) nor turn its page.
        static void PutOnToolbar(MyCubeBlockDefinition definition)
        {
            var player = MyAPIGateway.Session?.Player;
            var toolbar = player?.CharacterToolbar;
            if (toolbar == null || player.CurrentToolbar != toolbar)
                return;

            int first = ToolbarPages.CurrentPage * toolbar.SlotCount;
            int empty = -1;
            for (int i = first; i < first + toolbar.SlotCount; i++)
            {
                MyToolbarItemInfo item;
                if (!toolbar.TryGetItem(i, out item))
                {
                    if (empty < 0)
                        empty = i;
                    continue;
                }
                MyCubeBlockDefinition held;
                if (item.Kind == MyToolbarItemKind.Definition &&
                    MyDefinitionManager.Static.TryGetCubeBlockDefinition(item.DefinitionId, out held) &&
                    (held == definition || held.BlockVariantsGroup != null &&
                        held.BlockVariantsGroup == definition.BlockVariantsGroup))
                    return;
            }

            if (empty >= 0)
                toolbar.BeginChanges().Set(empty, MyToolbarItemInfo.Definition(BlockStageMemory.SlotBlock(definition).Id))
                    .Apply();
        }

        static IMySlimBlock GetAimedBlock()
        {
            var camera = MyAPIGateway.Session.Camera;
            if (camera == null || MyAPIGateway.Physics == null)
                return null;
            Vector3D from = camera.WorldMatrix.Translation;
            IHitInfo hit;
            if (!MyAPIGateway.Physics.CastRay(from, from + camera.WorldMatrix.Forward * REACH, out hit))
                return null;
            Vector3I cell;
            return AimHit.GetBlock(hit, out cell);
        }
    }
}
