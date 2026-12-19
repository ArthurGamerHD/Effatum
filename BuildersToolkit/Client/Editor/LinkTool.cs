using System.Collections.Generic;
using System;
using BuildersToolkit.Client.Editing;
using BuildersToolkit.Client.Editor.ToolSettings;
using BuildersToolkit.Client.Helpers;
using BuildersToolkit.Client.Hud;
using BuildersToolkit.Client.Keybinding;
using BuildersToolkit.Client.Networking;
using BuildersToolkit.Client.Tools;
using BuildersToolkit.Common.Editing;
using BuildersToolkit.Common.Networking;
using VRage.Game.ModAPI;
using VRageMath;
using VRageRender;

namespace BuildersToolkit.Client.Editor
{
    /// <summary>
    /// Link: a click on a rotor, hinge or suspension (base, head or wheel), a piston (base or head) or a connector picks
    /// it, on any grid; a click on the part it joins (a head for a base, a base for a head, another connector) links
    /// the two (Server.Editing.LinkEdit), bringing the grid free to move to the other. A click on another part of the
    /// same kind picks it instead; a click on anything else drops the pick.
    /// </summary>
    sealed class LinkTool : IEditorTool
    {
        const float HOVER_ALPHA = 0.2f;
        const float PICKED_ALPHA = 0.3f;
        const double INFLATE = 0.05;

        readonly Action _holdCamera;
        readonly Action _releaseCamera;
        IMySlimBlock _picked;
        LinkPart _pickedKind;
        bool _waiting;

        public LinkTool(Action holdCamera, Action releaseCamera)
        {
            _holdCamera = holdCamera;
            _releaseCamera = releaseCamera;
            Settings = new IToolSettings[] { new LinkSettings(this) };
        }

        /// <summary>What the tool waits for, for its settings window.</summary>
        public string Status
        {
            get
            {
                if (_waiting)
                    return "Linking...";
                if (_picked == null)
                    return "Click a rotor, hinge, suspension, piston or connector (base, head or wheel).";
                IMyCubeGrid grid = _picked.CubeGrid;
                return "Picked: " + PartName(_pickedKind) + " on " + (grid.CustomName ?? grid.DisplayName) +
                       ".\nNow click " + (_pickedKind == LinkPart.Connector ? "another connector"
                           : LinkParts.IsBase(_pickedKind) ? "a head to attach" : "a base to attach to") + ".";
            }
        }

        static string PartName(LinkPart part)
        {
            switch (part)
            {
                case LinkPart.RotorBase: return "rotor base";
                case LinkPart.RotorHead: return "rotor head";
                case LinkPart.PistonBase: return "piston base";
                case LinkPart.PistonHead: return "piston head";
                default: return "connector";
            }
        }

        public string Name => "Link";

        public string Icon => "BuildersToolkit_Link";

        public IReadOnlyList<IToolSettings> Settings { get; }

        public string Description => "Links mechanical parts: click a rotor, hinge, suspension or piston (its base, its " +
                                     "head or a wheel) or a connector, on any grid, then the part it should join: a head " +
                                     "for a base, a base for a head, or another connector. The grid free to move is " +
                                     "brought to the other one; parts already joined elsewhere are detached first. " +
                                     "Undo parts them and puts the grids back.";

        public void HandleInput(EditorAim aim, bool free)
        {
            if (_picked != null && IsGone(_picked))
                Cancel();
            if (_waiting || !free || !Keybinds.Editor.UseTool.IsNewPressed())
                return;
            IMySlimBlock aimed = aim.AnyBlock;
            LinkPart kind = KindOf(aimed);
            if (kind == LinkPart.None)
            {
                Cancel();
                return;
            }
            if (_picked == null || aimed == _picked || !LinkParts.Matches(_pickedKind, kind))
            {
                _picked = aimed;
                _pickedKind = kind;
                AudioHelper.Play(AudioHelper.HudClick);
                return;
            }
            Send(_picked, aimed);
        }

        void Send(IMySlimBlock first, IMySlimBlock second)
        {
            _waiting = true;
            _holdCamera();
            JobClient.Send(new LinkJobPacket
            {
                FirstGridId = first.CubeGrid.EntityId, FirstCell = first.Position,
                SecondGridId = second.CubeGrid.EntityId, SecondCell = second.Position
            }, result =>
            {
                _waiting = false;
                _releaseCamera();
                if (result.Success)
                    Cancel();
            });
            AudioHelper.Play(AudioHelper.HudClick);
        }

        static LinkPart KindOf(IMySlimBlock block)
        {
            return block != null && block.FatBlock != null ? LinkParts.KindOf(block.FatBlock) : LinkPart.None;
        }

        static bool IsGone(IMySlimBlock block)
        {
            return block.IsDestroyed || block.CubeGrid.MarkedForClose || block.CubeGrid.GetCubeBlock(block.Position) != block;
        }

        public void Draw(EditorAim aim)
        {
            IMySlimBlock aimed = aim.AnyBlock;
            LinkPart kind = KindOf(aimed);
            if (!_waiting && kind != LinkPart.None && aimed != _picked)
            {
                bool joins = _picked != null && LinkParts.Matches(_pickedKind, kind);
                SelectionContext.DrawRegion(aimed.CubeGrid, aimed.Min, aimed.Max,
                    joins ? SelectionColors.Second : Color.White, HOVER_ALPHA, INFLATE);
            }
            if (_picked != null && !IsGone(_picked))
                SelectionContext.DrawRegion(_picked.CubeGrid, _picked.Min, _picked.Max, SelectionColors.First,
                    PICKED_ALPHA, INFLATE, true, null, MyBillboard.BlendTypeEnum.PostPP);
        }

        public bool Confirm()
        {
            return false;
        }

        public void Cancel()
        {
            _picked = null;
            _pickedKind = LinkPart.None;
        }
    }
}
