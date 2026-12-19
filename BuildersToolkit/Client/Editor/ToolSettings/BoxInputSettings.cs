using System;
using Acrux.Controls;
using BuildersToolkit.Client.Editing;
using BuildersToolkit.Client.View.Editor.ToolSettings;
using BuildersToolkit.Client.ViewModel.Editor.ToolSettings;
using VRageMath;

namespace BuildersToolkit.Client.Editor.ToolSettings
{
    /// <summary>
    /// Box Select's numbers: edited since the last refresh, they set the box; otherwise they show it. Position & Size
    /// gives the lowest cell and the size, Start & End the box's two ends.
    /// </summary>
    sealed class BoxInputSettings : IToolSettings
    {
        readonly EditorSelection _selection;
        readonly BoxInputSettingsViewModel _model;
        bool _shown;
        bool _shownStartEnd;
        Vector3I _shownFirst;
        Vector3I _shownSecond;

        public BoxInputSettings(EditorSelection selection, Action shrink)
        {
            _selection = selection;
            _model = new BoxInputSettingsViewModel(shrink);
            View = new BoxInputSettingsView { DataContext = _model };
        }

        public UserControl View { get; }

        public void Refresh()
        {
            bool startEnd = _model.BoxInputIndex == 1;
            if (!_shown || startEnd != _shownStartEnd)
            {
                _shownStartEnd = startEnd;
                _shown = false;
                _model.FirstLabel = startEnd ? "Start" : "Position";
                _model.SecondLabel = startEnd ? "End" : "Size";
            }
            _model.HasBox = _selection.HasBox;
            var first = new Vector3I(Whole(_model.First0), Whole(_model.First1), Whole(_model.First2));
            var second = new Vector3I(Whole(_model.Second0), Whole(_model.Second1), Whole(_model.Second2));
            if (_shown && _selection.HasBox && (first != _shownFirst || second != _shownSecond))
            {
                if (startEnd)
                    _selection.SetCorners(first, second);
                else
                    _selection.SetBounds(first, first + Vector3I.Max(second, Vector3I.One) - Vector3I.One);
            }

            Vector3I shownFirst = Vector3I.Zero;
            Vector3I shownSecond = Vector3I.Zero;
            if (_selection.HasBox)
            {
                shownFirst = startEnd ? _selection.First : _selection.Min;
                shownSecond = startEnd ? _selection.Second : _selection.Size;
            }
            if (_shown && shownFirst == _shownFirst && shownSecond == _shownSecond)
                return;
            _shown = true;
            _shownFirst = shownFirst;
            _shownSecond = shownSecond;
            _model.First0 = shownFirst.X;
            _model.First1 = shownFirst.Y;
            _model.First2 = shownFirst.Z;
            _model.Second0 = shownSecond.X;
            _model.Second1 = shownSecond.Y;
            _model.Second2 = shownSecond.Z;
        }

        static int Whole(double value)
        {
            return (int)Math.Round(value);
        }
    }
}
