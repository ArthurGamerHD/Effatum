using System;
using System.Collections.Generic;
using BuildersToolkit.Common.Editing;
using VRageMath;

namespace BuildersToolkit.Client.Editor.ToolSettings
{
    /// <summary>
    /// Shape's options: the shape, its size (one diameter, or each way apart with Separate XYZ), its own numbers and
    /// hollow or solid; the Fill window gives its block, skin and colour. They outlive the tool, which is made again
    /// for each context grid; each shape keeps its own numbers.
    /// </summary>
    [ToolSettings]
    sealed partial class ShapeSettings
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

        string _countText = "Click a face to place the shape there";

        [Section("Shape")]
        [Choice("Shape", Items = new[]
        {
            "Sphere", "Cuboid", "Octahedron", "Cylinder", "Supersphere", "Supercylinder", "Capsule", "Tube", "Cone",
            "Pyramid", "Torus", "Dodecahedron", "Icosahedron", "Disk", "Plane", "Regular Polygon", "Superellipse",
            "Archimedean Spiral"
        })]
        public ShapeKind Kind
        {
            get { return _kind; }
            set { _kind = value; }
        }

        [Toggle("Separate XYZ", Tooltip = "Width, height and depth set apart; otherwise one diameter every way")]
        public bool SeparateXyz
        {
            get { return _separateXyz; }
            set { _separateXyz = value; }
        }

        bool UsesDiameter => !_separateXyz;

        [Number("Diameter", Minimum = 1, Maximum = ShapeCells.MAX_EXTENT, VisibleWhen = nameof(UsesDiameter),
            Tooltip = "The shape's size every way, in blocks")]
        public int Diameter
        {
            get { return _diameter; }
            set { _diameter = ExactDiameter(Clamp(value), _diameter); }
        }

        // A torus's height is its ring's.
        bool HasHeight => !ShapeCells.IsFlat(_kind) && _kind != ShapeKind.Torus;

        [Cells("Size", VisibleWhen = nameof(SeparateXyz), YEnabledWhen = nameof(HasHeight),
            Tooltip = "Width and depth across the face the shape stands on, height out from it, in blocks")]
        public Vector3I Size
        {
            get { return _size; }
            set { _size = Exact(new Vector3I(Clamp(value.X), Clamp(value.Y), Clamp(value.Z)), _size); }
        }

        bool HasParameter => ShapeCells.Parameters(_kind).Length > 0;

        string ParameterLabel => HasParameter ? ShapeCells.Parameters(_kind)[0].Label : "";

        [Number("", LabelFrom = nameof(ParameterLabel), VisibleWhen = nameof(HasParameter))]
        public double Parameter
        {
            get { return NumbersOf(_kind)[0]; }
            set
            {
                if (HasParameter)
                    NumbersOf(_kind)[0] = ShapeCells.Parameters(_kind)[0].Clamp((float)value);
            }
        }

        bool IsTorus => _kind == ShapeKind.Torus;

        [Toggle("Separate HV", VisibleWhen = nameof(IsTorus), Tooltip = "The ring's thickness up set apart from across")]
        public bool SeparateHv
        {
            get { return _separateHv; }
            set { _separateHv = value; }
        }

        bool HasParameter2 => ShapeCells.Parameters(_kind).Length > 1 && _separateHv;

        string Parameter2Label => ShapeCells.Parameters(_kind).Length > 1 ? ShapeCells.Parameters(_kind)[1].Label : "";

        [Number("", LabelFrom = nameof(Parameter2Label), VisibleWhen = nameof(HasParameter2))]
        public double Parameter2
        {
            get { return NumbersOf(_kind)[1]; }
            set
            {
                if (ShapeCells.Parameters(_kind).Length > 1)
                    NumbersOf(_kind)[1] = ShapeCells.Parameters(_kind)[1].Clamp((float)value);
            }
        }

        bool CanSmooth => ShapeCells.CanSmooth(_kind);

        [Toggle("Smooth edges", VisibleWhen = nameof(CanSmooth),
            Tooltip = "Edges get the armor slope or corner that fits the shape best (armor blocks only)")]
        public bool Smooth
        {
            get { return _smooth; }
            set { _smooth = value; }
        }

        bool ShowsExact => _smooth && ShapeCells.CanSmooth(_kind) && ShapeCells.HasExactProportions(_kind, NumbersOf(_kind)[0]);

        [Toggle("Exact proportions", VisibleWhen = nameof(ShowsExact),
            Tooltip = "Sizes snap to the proportions armor blocks build exactly, with no stepped faces")]
        public bool ExactProportions
        {
            get { return _exact; }
            set { _exact = value; }
        }

        bool CanHollow => ShapeCells.CanHollow(_kind);

        [Toggle("Hollow", VisibleWhen = nameof(CanHollow), Tooltip = "Only the shape's walls are built")]
        public bool Hollow
        {
            get { return _hollow; }
            set { _hollow = value; }
        }

        bool ShowsThickness => _hollow && ShapeCells.CanHollow(_kind);

        [Number("Wall thickness", Minimum = 1, VisibleWhen = nameof(ShowsThickness),
            Tooltip = "How thick the walls are, in blocks")]
        public int Thickness
        {
            get { return _thickness; }
            set { _thickness = Clamp(value); }
        }

        [Text]
        public string CountText => _countText;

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
            _countText = count == null ? "Click a face to place the shape there"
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
                return;
            }
            int diameter = Math.Max(size.X, Math.Max(size.Y, size.Z));
            // Every exact shape's diameter is an even width: an odd one between two keeps the nearer the current.
            if (KeepsExact() && diameter % 2 != 0)
                diameter = _diameter <= diameter - 1 ? diameter - 1 : diameter + 1;
            _diameter = diameter;
        }

        // Picking a shape, smoothing or exact proportions may change the sizes armor makes exactly.
        partial void OnRefresh()
        {
            _diameter = ExactDiameter(_diameter, _diameter);
            _size = Exact(_size, _size);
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

        static int Clamp(int value)
        {
            return Math.Max(1, Math.Min(ShapeCells.MAX_EXTENT, value));
        }
    }
}
