using System.Collections.Generic;
using System;
using BuildersToolkit.Client.Editor.ToolSettings;
using BuildersToolkit.Client.Keybinding;
using VRage.Game.ModAPI;

namespace BuildersToolkit.Client.Editor
{
    /// <summary>
    /// Target: a click on another grid makes it the context grid in place of the current one, and stays the current
    /// tool. A click on the context grid itself does nothing, so its selection is kept.
    /// </summary>
    sealed class TargetTool : IEditorTool
    {
        static readonly IToolSettings[] NoSettings = new IToolSettings[0];

        readonly IMyCubeGrid _grid;
        readonly Action<IMyCubeGrid> _pick;

        /// <param name="grid">The context grid; null for none.</param>
        /// <param name="pick">Makes the grid clicked the context grid.</param>
        public TargetTool(IMyCubeGrid grid, Action<IMyCubeGrid> pick)
        {
            _grid = grid;
            _pick = pick;
        }

        public string Name => "Target";

        public string Icon => "BuildersToolkit_Target";

        public string Description =>
            "Picks the grid the editor works on: click another ship or station to work on it instead. The selection " +
            "on the previous one is cleared.";

        public IReadOnlyList<IToolSettings> Settings => NoSettings;

        public string Status => _grid == null ? "Click a grid to work on it" : "Click another grid to work on it instead";

        public void HandleInput(EditorAim aim, bool free)
        {
            if (free && IsOnOther(aim) && Keybinds.Editor.UseTool.IsNewPressed())
                _pick(aim.AnyBlock.CubeGrid);
        }

        public void Draw(EditorAim aim)
        {
            if (IsOnOther(aim))
                ContextPickTool.DrawBounds(aim.AnyBlock.CubeGrid);
        }

        bool IsOnOther(EditorAim aim)
        {
            return aim.AnyBlock != null && aim.AnyBlock.CubeGrid != _grid;
        }

        public bool Confirm()
        {
            return false;
        }

        public void Cancel()
        {
        }
    }
}
