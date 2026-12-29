using System.Collections.Generic;
using System;
using BuildersToolkit.Client.Editing;
using BuildersToolkit.Client.Editor.ToolSettings;
using BuildersToolkit.Client.Helpers;
using BuildersToolkit.Client.Hud;
using BuildersToolkit.Client.Keybinding;
using BuildersToolkit.Client.Tools;
using VRage.Game.ModAPI;
using VRageMath;
using VRageRender;

namespace BuildersToolkit.Client.Editor
{
    /// <summary>
    /// Box Select: the selection is the box between two blocks. A click on the first block, then one on the second; or a
    /// drag from one to the other, released over it. Until the second, the box follows the cursor. A box made carries
    /// Axiom's handles (<see cref="CellGizmo"/>), which take the mouse before a new box does.
    /// </summary>
    sealed class BoxSelectTool : IEditorTool
    {
        // As the in-game selection (SelectionContext): the hovered block's walls, the corners' tinted boxes.
        const float HOVER_ALPHA = 0.2f;
        const float CORNER_ALPHA = 0.25f;
        const double INFLATE = 0.02;
        const double CORNER_INFLATE = 0.05;

        readonly IMyCubeGrid _grid;
        readonly EditorSelection _selection;
        readonly CellGizmo _gizmo;
        bool _picking;
        bool _held;
        Vector3I _firstMin;
        Vector3I _firstMax;

        /// <param name="selectionSettings">The selection's section, which the tools that select share.</param>
        /// <param name="shrink">Box Select's Shrink, as the editor does it.</param>
        public BoxSelectTool(IMyCubeGrid grid, EditorSelection selection, SelectionSettings selectionSettings,
            Action shrink)
        {
            _grid = grid;
            _selection = selection;
            _gizmo = new CellGizmo(grid, selection);
            Settings = new IToolSettings[] { new BoxInputSettings(selection, shrink), selectionSettings };
        }

        public const string NAME = "Box Select";

        public const string ICON = "BuildersToolkit_BoxSelection";

        public const string DESCRIPTION =
            "Selects the box between two blocks: click one corner, then the other, or drag from one to the other. " +
            "Drag the arrows or squares on a corner to resize the box, or on its centre to move it; click a corner or " +
            "the centre to put them there. Confirm joins the box to the selection by the mode.";

        public string Name => NAME;

        public string Icon => ICON;

        public string Description => DESCRIPTION;

        public IReadOnlyList<IToolSettings> Settings { get; }

        public string Status => _selection.Status;

        public void HandleInput(EditorAim aim, bool free)
        {
            if (!_picking && _gizmo.HandleInput(aim, free))
                return;
            Keybind use = Keybinds.Editor.UseTool;
            if (_held && !use.IsHeld(false))
            {
                _held = false;
                // Released over another block than the one pressed on: a drag, which ends the box there.
                if (_picking && aim.IsSet && (aim.Min != _firstMin || aim.Max != _firstMax))
                    Complete(aim);
            }
            if (!free || !use.IsNewPressed())
                return;
            if (!aim.IsSet)
            {
                _picking = false;
                return;
            }
            if (_picking)
            {
                Complete(aim);
                return;
            }
            _picking = true;
            _held = true;
            _firstMin = aim.Min;
            _firstMax = aim.Max;
            _selection.ClearBox();
            AudioHelper.Play(AudioHelper.HudClick);
        }

        void Complete(EditorAim aim)
        {
            _picking = false;
            _held = false;
            _selection.Set(_firstMin, _firstMax, aim.Min, aim.Max);
            _gizmo.Reset();
            AudioHelper.Play(AudioHelper.HudClick);
        }

        public void Draw(EditorAim aim)
        {
            if (!_picking)
            {
                if (aim.IsSet && !_gizmo.HasMouse)
                    SelectionContext.DrawRegion(_grid, aim.Min, aim.Max, HOVER_ALPHA);
                _gizmo.Draw();
                return;
            }
            if (aim.IsSet)
            {
                SelectionContext.DrawRegion(_grid, Vector3I.Min(_firstMin, aim.Min), Vector3I.Max(_firstMax, aim.Max),
                    SelectionColors.Cycle(), HOVER_ALPHA, INFLATE);
                DrawCorner(aim.Min, aim.Max, SelectionColors.Second);
            }
            DrawCorner(_firstMin, _firstMax, SelectionColors.First);
        }

        // After the highlight pass, as the in-game corners, so nothing covers them.
        void DrawCorner(Vector3I min, Vector3I max, Color color)
        {
            SelectionContext.DrawRegion(_grid, min, max, color, CORNER_ALPHA, CORNER_INFLATE, false, null,
                MyBillboard.BlendTypeEnum.PostPP);
        }

        public bool Confirm()
        {
            return false;
        }

        public void Cancel()
        {
            _picking = false;
            _held = false;
            _gizmo.Cancel();
        }
    }
}
