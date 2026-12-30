using System.Collections.Generic;
using System;
using BuildersToolkit.Client.Editor.ToolSettings;
using BuildersToolkit.Client.Keybinding;
using VRage.Game.ModAPI;
using VRage.Game;
using VRage.Utils;
using VRageMath;
using VRageRender;

namespace BuildersToolkit.Client.Editor
{
    /// <summary>
    /// Stands in for a tool that works on the context grid while the editor has none: a click on any grid makes it the
    /// context grid, and the tool itself takes over.
    /// </summary>
    sealed class ContextPickTool : IEditorTool
    {
        const float LINE_WIDTH = 0.02f;

        static readonly MyStringId Material = MyStringId.GetOrCompute("Square");
        static readonly IToolSettings[] NoSettings = new IToolSettings[0];

        readonly Action<IMyCubeGrid> _pick;

        /// <param name="pick">Makes the grid clicked the context grid.</param>
        public ContextPickTool(string name, string icon, string description, Action<IMyCubeGrid> pick)
        {
            Name = name;
            Icon = icon;
            Description = description + " Works on one grid: click it first.";
            _pick = pick;
        }

        public string Name { get; }

        public string Icon { get; }

        public string Description { get; }

        public IReadOnlyList<IToolSettings> Settings => NoSettings;

        public string Status => "Click a grid to work on it";

        public void HandleInput(EditorAim aim, bool free)
        {
            if (free && aim.AnyBlock != null && Keybinds.Editor.UseTool.IsNewPressed())
                _pick(aim.AnyBlock.CubeGrid);
        }

        public void Draw(EditorAim aim)
        {
            if (aim.AnyBlock != null)
                DrawBounds(aim.AnyBlock.CubeGrid);
        }

        public static void DrawBounds(IMyCubeGrid grid)
        {
            MatrixD matrix = grid.WorldMatrix;
            var box = new BoundingBoxD(grid.LocalAABB.Min, grid.LocalAABB.Max);
            Color color = Color.White;
            MySimpleObjectDraw.DrawTransparentBox(ref matrix, ref box, ref color, MySimpleObjectRasterizer.Wireframe, 1,
                LINE_WIDTH, null, Material, false, -1, MyBillboard.BlendTypeEnum.PostPP);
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
