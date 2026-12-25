using System.Collections.Generic;
using BuildersToolkit.Client.Editing;
using BuildersToolkit.Client.Editor.ToolSettings;
using BuildersToolkit.Client.Keybinding;
using BuildersToolkit.Common.Editing;
using VRage.Game.ModAPI;
using VRageMath;

namespace BuildersToolkit.Client.Tools
{
    /// <summary>
    /// Link from the toolbar: left-click picks a rotor, hinge, suspension or piston part or a connector, left-click on
    /// the part it should join links the two; right-click parts the aimed part from what it is joined to, or away from
    /// any part drops the pick. Each link and unlink is one Ctrl+Z step.
    /// </summary>
    public sealed class WorldLinkTool : InGameToolBase
    {
        readonly LinkPicker _picker = new LinkPicker();

        IMySlimBlock Aimed => Selection.AimGrid != null ? Selection.AimGrid.GetCubeBlock(Selection.AimCell) : null;

        protected override void OnActivated()
        {
            // Clicks belong to this tool: the selection only tracks the aim.
            Selection.IsLocked = true;
        }

        protected override void OnDeactivated()
        {
            _picker.Clear();
            Selection.IsLocked = false;
        }

        public override void HandleInput()
        {
            _picker.Validate();
            // Never forced: only the editor shows that option, and it can break grids.
            if (Keybinds.Link.Pick.IsNewPressed())
                _picker.Click(Aimed, false, LinkSettings.AreLoopsAllowed);
            else if (Keybinds.Link.Unlink.IsNewPressed())
                _picker.Unlink(Aimed);
        }

        public override void Draw()
        {
            IMySlimBlock aimed = Aimed;
            _picker.Draw(aimed);
            IMySlimBlock held = HeldBy(aimed);
            if (held != null && !_picker.IsWaiting)
                LinkPicker.DrawPart(held, Color.White);
        }

        public override void GetHints(List<ToolHint> hints)
        {
            IMySlimBlock aimed = Aimed;
            Keybinds.Link.Pick.AddHint(hints, _picker.CanLink(aimed) ? "Link" : "Select Part");
            if (HeldBy(aimed) != null)
                Keybinds.Link.Unlink.AddHint(hints, "Unlink");
            else if (_picker.HasPick && LinkPicker.KindOf(aimed) == LinkPart.None)
                Keybinds.Link.Unlink.AddHint(hints, "Clear Pick");
        }

        static IMySlimBlock HeldBy(IMySlimBlock block)
        {
            IMyCubeBlock held = block != null && block.FatBlock != null ? LinkParts.HeldBy(block.FatBlock) : null;
            return held != null ? held.SlimBlock : null;
        }
    }
}
