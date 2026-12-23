using System;
using System.Collections.Generic;
using Acrux.Controls;
using BuildersToolkit.Client.View.Editor.ToolSettings;
using BuildersToolkit.Client.ViewModel.Editor.ToolSettings;
using BuildersToolkit.Common.Editing;
using VRageMath;

namespace BuildersToolkit.Client.Editor.ToolSettings
{
    /// <summary>
    /// Shape's options: the shape, its size (one diameter, or each way apart with Separate XYZ), its own numbers and
    /// hollow or solid; the Fill window gives its block, skin and colour. They outlive the tool, which is made again
    /// for each context grid; each shape keeps its own numbers.
    /// </summary>
    sealed class ShapeSettings : IToolSettings
    {
        const int DEFAULT_SIZE = 9;

        static ShapeKind _kind = ShapeKind.Sphere;
        static bool _separateXyz;
        static int _diameter = DEFAULT_SIZE;
        static Vector3I _size = new Vector3I(DEFAULT_SIZE);
        Vector3I _dragStart;
        static bool _hollow;
        static int _thickness = 1;
        static bool _separateHv;
        static bool _smooth = true;
        static bool _exact = true;
        static readonly Dictionary<ShapeKind, float[]> Numbers = new Dictionary<ShapeKind, float[]>();

        readonly ShapeSettingsViewModel _model;
        ShapeKind _shownKind;

        public ShapeSettings()
        {
            _model = new ShapeSettingsViewModel
            {
                ShapeIndex = (int)_kind,
                SeparateXyz = _separateXyz,
                Diameter = _diameter,
                Width = _size.X,
                Height = _size.Y,
                Depth = _size.Z,
                Hollow = _hollow,
                Thickness = _thickness,
                SeparateHv = _separateHv,
                Smooth = _smooth,
                ExactProportions = _exact
            };
            ShowKind(_kind);
            View = new ShapeSettingsView { DataContext = _model };
        }

        public UserControl View { get; }

        public ShapeKind Kind => _kind;

        public bool SeparateXyz => _separateXyz;

        /// <summary>The shape as set, at <paramref name="anchor"/> on <paramref name="face"/>.</summary>
        public ShapeSpec Spec(Vector3I anchor, Vector3I face)
        {
            float[] numbers = NumbersOf(_kind);
            Vector3I size = _separateXyz ? _size : new Vector3I(_diameter);
            if (KeepsExact())
                size = ShapeCells.ExactSize(_kind, numbers[0], size, 0, size.X);
            return new ShapeSpec
            {
                Kind = _kind,
                Anchor = anchor,
                Face = face,
                Size = size,
                Hollow = _hollow && ShapeCells.CanHollow(_kind),
                Thickness = _thickness,
                Parameter = numbers[0],
                Parameter2 = numbers[1],
                SeparateHv = _separateHv,
                Smooth = _smooth && ShapeCells.CanSmooth(_kind)
            };
        }

        /// <summary>The floating shape's block count, or null while there is none.</summary>
        public void ShowCount(int? count)
        {
            _model.CountText = count == null ? "Click a face to place the shape there"
                : count.Value > EditLimits.MAX_BLOCKS
                    ? count.Value + " blocks: at most " + EditLimits.MAX_BLOCKS + " at once"
                    : count.Value + " blocks";
        }

        /// <summary>The floating shape's handles are taking hold: its sizes are measured from here.</summary>
        public void BeginDrag()
        {
            _dragStart = _size;
        }

        /// <summary>
        /// The floating shape was resized by its handles. Without Separate XYZ, the largest way gives the diameter.
        /// With Exact Proportions the size goes to the nearest exact one, so a drag changes it only past halfway.
        /// </summary>
        public void SetSize(Vector3I size)
        {
            if (_separateXyz)
            {
                if (KeepsExact())
                    size = ShapeCells.NearestExactSize(_kind, NumbersOf(_kind)[0], size, _dragStart, _size);
                _size = size;
                size = _size;
                _model.Width = size.X;
                _model.Height = size.Y;
                _model.Depth = size.Z;
                return;
            }
            int diameter = Math.Max(size.X, Math.Max(size.Y, size.Z));
            // Every exact shape's diameter is an even width: an odd one between two keeps the nearer the current.
            if (KeepsExact() && diameter % 2 != 0)
                diameter = _diameter <= diameter - 1 ? diameter - 1 : diameter + 1;
            _diameter = diameter;
            _model.Diameter = _diameter;
        }

        public void Refresh()
        {
            if (_model.ShapeIndex >= 0 && Enum.IsDefined(typeof(ShapeKind), _model.ShapeIndex))
                _kind = (ShapeKind)_model.ShapeIndex;
            if (_kind != _shownKind)
                ShowKind(_kind);
            _separateXyz = _model.SeparateXyz;
            _hollow = _model.Hollow;
            _thickness = Clamp(_model.Thickness);
            _separateHv = _model.SeparateHv;
            _smooth = _model.Smooth;
            _exact = _model.ExactProportions;

            ShapeParameter[] parameters = ShapeCells.Parameters(_kind);
            float[] numbers = NumbersOf(_kind);
            if (parameters.Length > 0)
                numbers[0] = parameters[0].Clamp((float)_model.Parameter);
            if (parameters.Length > 1)
                numbers[1] = parameters[1].Clamp((float)_model.Parameter2);

            _diameter = ExactDiameter(Clamp(_model.Diameter), _diameter);
            _size = Exact(new Vector3I(Clamp(_model.Width), Clamp(_model.Height), Clamp(_model.Depth)), _size);

            _model.Diameter = _diameter;
            _model.Width = _size.X;
            _model.Height = _size.Y;
            _model.Depth = _size.Z;
            _model.Thickness = _thickness;
            _model.Parameter = numbers[0];
            _model.Parameter2 = numbers[1];
            _model.UsesDiameter = !_separateXyz;
            bool flat = ShapeCells.IsFlat(_kind);
            // A torus's height is its ring's.
            _model.HasHeight = !flat && _kind != ShapeKind.Torus;
            _model.ShowsThickness = _hollow && ShapeCells.CanHollow(_kind);
            _model.HasParameter2 = parameters.Length > 1 && _separateHv;
            _model.ShowsExact = _smooth && ShapeCells.CanSmooth(_kind) &&
                                ShapeCells.HasExactProportions(_kind, numbers[0]);
        }

        // Exact Proportions holds the shape to the sizes armor makes exactly, which only smoothing builds.
        bool KeepsExact()
        {
            return _exact && _smooth && ShapeCells.HasExactProportions(_kind, NumbersOf(_kind)[0]);
        }

        // The size as set, held to an exact one led by the way changed since the last.
        Vector3I Exact(Vector3I wanted, Vector3I last)
        {
            if (!KeepsExact())
                return wanted;
            int driver = wanted.X != last.X ? 0 : wanted.Y != last.Y ? 1 : wanted.Z != last.Z ? 2 : 0;
            int previous = driver == 0 ? last.X : driver == 1 ? last.Y : last.Z;
            return ShapeCells.ExactSize(_kind, NumbersOf(_kind)[0], wanted, driver, previous);
        }

        // One diameter sizes every way: held to an exact size's width.
        int ExactDiameter(int wanted, int last)
        {
            if (!KeepsExact())
                return wanted;
            return ShapeCells.ExactSize(_kind, NumbersOf(_kind)[0], new Vector3I(wanted), 0, last).X;
        }

        // The rows the shape has, with its own numbers.
        void ShowKind(ShapeKind kind)
        {
            _shownKind = kind;
            ShapeParameter[] parameters = ShapeCells.Parameters(kind);
            float[] numbers = NumbersOf(kind);
            _model.HasParameter = parameters.Length > 0;
            _model.ParameterLabel = parameters.Length > 0 ? parameters[0].Label : "";
            _model.Parameter2Label = parameters.Length > 1 ? parameters[1].Label : "";
            _model.Parameter = numbers[0];
            _model.Parameter2 = numbers[1];
            _model.IsTorus = kind == ShapeKind.Torus;
            _model.CanHollow = ShapeCells.CanHollow(kind);
            _model.CanSmooth = ShapeCells.CanSmooth(kind);
        }

        static float[] NumbersOf(ShapeKind kind)
        {
            float[] numbers;
            if (Numbers.TryGetValue(kind, out numbers))
                return numbers;
            ShapeParameter[] parameters = ShapeCells.Parameters(kind);
            numbers = new[]
            {
                parameters.Length > 0 ? parameters[0].Initial : 0f,
                parameters.Length > 1 ? parameters[1].Initial : 0f
            };
            Numbers[kind] = numbers;
            return numbers;
        }

        static int Clamp(double value)
        {
            if (double.IsNaN(value))
                return 1;
            return Math.Max(1, Math.Min(ShapeCells.MAX_EXTENT, (int)Math.Round(value)));
        }
    }
}
