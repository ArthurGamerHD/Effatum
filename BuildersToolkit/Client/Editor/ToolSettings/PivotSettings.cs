using System;
using Acrux.Controls;
using BuildersToolkit.Client.View.Editor.ToolSettings;
using BuildersToolkit.Client.ViewModel.Editor.ToolSettings;
using VRageMath;

namespace BuildersToolkit.Client.Editor.ToolSettings
{
    /// <summary>
    /// Move Pivot's new pivot: the numbers, edited since the last refresh, set it; otherwise they show it.
    /// </summary>
    sealed class PivotSettings : IToolSettings
    {
        readonly PivotTool _tool;
        readonly PivotSettingsViewModel _model;
        bool _shown;
        Vector3I _shownPivot;

        public PivotSettings(PivotTool tool)
        {
            _tool = tool;
            _model = new PivotSettingsViewModel(() => tool.Confirm(), tool.Cancel);
            View = new PivotSettingsView { DataContext = _model };
        }

        public UserControl View { get; }

        public void Refresh()
        {
            var typed = new Vector3I(Whole(_model.Pivot0), Whole(_model.Pivot1), Whole(_model.Pivot2));
            if (_shown && typed != _shownPivot)
                _tool.Pending = typed;
            _model.HasPendingPivot = _tool.Pending != Vector3I.Zero;
            if (_shown && _tool.Pending == _shownPivot)
                return;
            _shown = true;
            _shownPivot = _tool.Pending;
            _model.Pivot0 = _shownPivot.X;
            _model.Pivot1 = _shownPivot.Y;
            _model.Pivot2 = _shownPivot.Z;
        }

        static int Whole(double value)
        {
            return (int)Math.Round(value);
        }
    }
}
