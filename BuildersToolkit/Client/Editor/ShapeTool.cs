using System;
using System.Collections.Generic;
using BuildersToolkit.Client.Editor.ToolSettings;
using BuildersToolkit.Client.Helpers;
using BuildersToolkit.Client.Keybinding;
using BuildersToolkit.Client.Tools;
using BuildersToolkit.Common.Editing;
using VRage.Game.ModAPI;
using VRageMath;

namespace BuildersToolkit.Client.Editor
{
    /// <summary>
    /// Shape: a click on a face starts a placement (<see cref="ShapePlacement"/>) of a sphere, cube, cylinder, cone or
    /// pyramid standing on it, centred on the aimed block. Until then the cursor shows the shape's box.
    /// </summary>
    sealed class ShapeTool : IEditorTool
    {
        const float HOVER_ALPHA = 0.1f;

        readonly IMyCubeGrid _grid;
        readonly ShapeSettings _settings;
        readonly ShapePlacement _placement;
        bool _hasShape;
        ShapeSpec _hovered;

        /// <param name="placement">The editor's shape placement, which takes the input while it floats.</param>
        public ShapeTool(IMyCubeGrid grid, ShapePlacement placement)
        {
            _grid = grid;
            _placement = placement;
            _settings = new ShapeSettings();
            Settings = new IToolSettings[] { _settings };
        }

        public const string NAME = "Shape";

        public const string ICON = "BuildersToolkit_Shape";

        public const string DESCRIPTION =
            "Places a sphere, cube, cylinder, cone or pyramid of blocks: click a face to float one there, standing on " +
            "it. While it floats, its settings change it live and the gizmo moves and turns it; Paste builds it.";

        public string Name => NAME;

        public string Icon => ICON;

        public string Description => DESCRIPTION;

        public IReadOnlyList<IToolSettings> Settings { get; }

        public string Status => !_placement.IsActive ? "Click a face to place the shape there"
            : _placement.Count > EditLimits.MAX_BLOCKS
                ? _placement.Count + " blocks: at most " + EditLimits.MAX_BLOCKS + " at once"
                : _placement.Count + (_placement.Count == 1 ? " block" : " blocks");

        public void HandleInput(EditorAim aim, bool free)
        {
            _hasShape = aim.IsSet && !_grid.MarkedForClose;
            if (!_hasShape)
                return;
            Vector3I cell, face;
            aim.GetFace(_grid, out cell, out face);
            _hovered = _settings.Spec(cell + face, face);
            if (!free || !Keybinds.Editor.UseTool.IsNewPressed())
                return;
            _placement.Begin(_settings, _hovered.Anchor, face);
            _hasShape = false;
            AudioHelper.Play(AudioHelper.HudClick);
        }

        public void Draw(EditorAim aim)
        {
            if (!_hasShape || !aim.IsSet)
                return;
            BoundingBoxI box = ShapeCells.Bounds(_hovered);
            SelectionContext.DrawRegion(_grid, box.Min, box.Max, HOVER_ALPHA);
        }

        public bool Confirm()
        {
            return false;
        }

        // Another tool, a cleared selection or the editor closing drops the floating shape: its settings go with the tool.
        public void Cancel()
        {
            _hasShape = false;
            _placement.End();
        }
    }
}
