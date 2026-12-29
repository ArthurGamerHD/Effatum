using System.Collections.Generic;
using BuildersToolkit.Client.Editor.ToolSettings;
using BuildersToolkit.Client.Helpers;
using BuildersToolkit.Client.Keybinding;
using BuildersToolkit.Client.Tools;
using BuildersToolkit.Common.Editing;
using BuildersToolkit.Common.Grids;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using VRageMath;

namespace BuildersToolkit.Client.Editor
{
    /// <summary>
    /// Text: a click on a face starts a placement (<see cref="TextPlacement"/>) of the text typed in the tool's
    /// settings, in the game's symbol blocks lying on that face. Until then the cursor shows the text's box.
    /// </summary>
    sealed class TextTool : IEditorTool
    {
        const float HOVER_ALPHA = 0.1f;

        readonly IMyCubeGrid _grid;
        readonly TextSettings _settings;
        readonly TextPlacement _placement;
        readonly List<TextCell> _cells = new List<TextCell>();
        string _missing = "";
        string _missingOf;
        bool _hasText;
        TextSpec _hovered;

        /// <param name="placement">The editor's text placement, which takes the input while it floats.</param>
        public TextTool(IMyCubeGrid grid, TextPlacement placement)
        {
            _grid = grid;
            _placement = placement;
            _settings = new TextSettings();
            Settings = new IToolSettings[] { _settings };
        }

        public const string NAME = "Text";

        public const string ICON = "T";

        public const string DESCRIPTION =
            "Writes with the game's letter, number and symbol blocks: type the text in the tool's settings, then click " +
            "a face to float it there. While it floats, its settings change it live and the gizmo moves and turns it; " +
            "Paste builds it. Characters shown red have no block behind them to attach to.";

        public string Name => NAME;

        public string Icon => ICON;

        public string Description => DESCRIPTION;

        public IReadOnlyList<IToolSettings> Settings { get; }

        public string Status =>
            (_placement.IsActive
                ? _placement.Count + (_placement.Count == 1 ? " block" : " blocks") +
                  (_placement.UnsupportedCount > 0 ? ", " + _placement.UnsupportedCount + " without support" : "")
                : "Click a face to place the text there") + Missing();

        // The characters typed that the game has no block for, which the text leaves out.
        string Missing()
        {
            string text = _settings.Content;
            if (_missingOf == text)
                return _missing;
            _missingOf = text;
            string missing = "";
            foreach (char typed in text)
                if (!char.IsWhiteSpace(typed) && TextCells.Normalize(typed) == '\0' && missing.IndexOf(typed) < 0)
                    missing += typed;
            _missing = missing.Length == 0 ? "" : "; no block for " + missing;
            return _missing;
        }

        public void HandleInput(EditorAim aim, bool free)
        {
            _hasText = aim.IsSet && !_grid.MarkedForClose;
            if (!_hasText)
                return;
            Vector3I cell, face, right, up;
            aim.GetFace(_grid, out cell, out face);
            Upright(face, out right, out up);
            _hovered = _settings.Spec(cell + face, right, up);
            if (!free || !Keybinds.Editor.UseTool.IsNewPressed())
                return;
            _placement.Begin(_settings, _hovered.Anchor, right, up);
            _hasText = false;
            AudioHelper.Play(AudioHelper.HudClick);
        }

        // Of the four ways a text can lie on the face, the one that reads best from the camera.
        void Upright(Vector3I face, out Vector3I right, out Vector3I up)
        {
            MatrixD camera = MyAPIGateway.Session.Camera.WorldMatrix;
            MatrixD toGrid = MatrixD.Transpose(_grid.WorldMatrix);
            Vector3D cameraRight = Vector3D.TransformNormal(camera.Right, toGrid);
            Vector3D cameraUp = Vector3D.TransformNormal(camera.Up, toGrid);
            Vector3I tried = face.X != 0 ? Vector3I.UnitY : Vector3I.UnitX;
            right = tried;
            up = GridRotation.Cross(face, tried);
            double best = double.MinValue;
            for (int i = 0; i < 4; i++)
            {
                Vector3I triedUp = GridRotation.Cross(face, tried);
                double score = Vector3D.Dot((Vector3D)tried, cameraRight) + Vector3D.Dot((Vector3D)triedUp, cameraUp);
                if (score > best)
                {
                    best = score;
                    right = tried;
                    up = triedUp;
                }
                tried = triedUp;
            }
        }

        public void Draw(EditorAim aim)
        {
            if (!_hasText || !aim.IsSet)
                return;
            TextCells.GetCells(_hovered, _cells);
            BoundingBoxI box = TextCells.Bounds(_hovered, _cells);
            SelectionContext.DrawRegion(_grid, box.Min, box.Max, HOVER_ALPHA);
        }

        public bool Confirm()
        {
            return false;
        }

        // Another tool, a cleared selection or the editor closing drops the floating text: its settings go with the tool.
        public void Cancel()
        {
            _hasText = false;
            _placement.End();
        }
    }
}
