using System;
using Acrux.Controls;
using Acrux.Layout;
using VRageMath;

namespace BuildersToolkit.Client.View.Editor.Tools
{
    public sealed partial class ToolsView : UserControl
    {
        public ToolsView()
        {
            InitializeComponent();
            ToolList.SizeChanged += OnToolListSizeChanged;
        }

        // A uniform grid that takes another column whenever the width has room for one, and gives one up when it has
        // not. A cell is as wide as the first tool wants with no limit, its margins included: its bounds are the cell
        // it is stretched to, and its desired size is cut to the cell once the grid is too narrow for its columns.
        void OnToolListSizeChanged(object sender, SizeChangedEventArgs e)
        {
            var grid = ToolList.ItemsPanelRoot as UniformGrid;
            if (grid == null || !e.WidthChanged || grid.VisualChildren.Count == 0)
                return;
            float cell = grid.VisualChildren[0].Measure(new Vector2(float.PositiveInfinity)).X;
            if (cell <= 0)
                return;
            int columns = Math.Max(1, (int)(e.NewSize.X / cell));
            if (grid.Columns != columns)
                grid.Columns = columns;
        }
    }
}
