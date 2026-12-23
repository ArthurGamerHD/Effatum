using System.Collections.Generic;
using Adk.Mvvm;

namespace BuildersToolkit.Client.ViewModel.Editor.ToolSettings
{
    /// <summary>
    /// Shape's section of the tool settings window (<see cref="View.Editor.ToolSettings.ShapeSettingsView"/>): the
    /// shape, its size (one diameter, or each way apart), its own number and hollow or solid; the Fill window gives
    /// its block.
    /// </summary>
    public sealed partial class ShapeSettingsViewModel : ObservableObject
    {
        /// <summary>In the order of <see cref="Common.Editing.ShapeKind"/>.</summary>
        [PreviewWith("Sphere")]
        public IReadOnlyList<string> Shapes { get; } = new[]
        {
            "Sphere", "Cuboid", "Octahedron", "Cylinder", "Supersphere", "Supercylinder", "Capsule", "Tube", "Cone",
            "Pyramid", "Torus", "Dodecahedron", "Icosahedron", "Disk", "Plane", "Regular Polygon", "Superellipse",
            "Archimedean Spiral"
        };

        [PreviewWith(0)] [ObservableProperty]
        int _shapeIndex;

        /// <summary>Separate XYZ: width, height and depth apart; otherwise one diameter every way.</summary>
        [PreviewWith(false)] [ObservableProperty]
        bool _separateXyz;

        /// <summary>One diameter sizes the shape (Separate XYZ is off).</summary>
        [PreviewWith(true)] [ObservableProperty]
        bool _usesDiameter;

        [PreviewWith(9.0)] [ObservableProperty]
        double _diameter;

        /// <summary>Across the face, one way.</summary>
        [PreviewWith(9.0)] [ObservableProperty]
        double _width;

        /// <summary>Out from the face.</summary>
        [PreviewWith(9.0)] [ObservableProperty]
        double _height;

        /// <summary>Across the face, the other way.</summary>
        [PreviewWith(9.0)] [ObservableProperty]
        double _depth;

        /// <summary>The shape has a height of its own: separate sizes, and not a flat shape.</summary>
        [PreviewWith(false)] [ObservableProperty]
        bool _hasHeight;

        /// <summary>The shape has a number of its own (<see cref="ParameterLabel"/>).</summary>
        [PreviewWith(false)] [ObservableProperty]
        bool _hasParameter;

        [PreviewWith("Sides")] [ObservableProperty]
        string _parameterLabel;

        [PreviewWith(3.0)] [ObservableProperty]
        double _parameter;

        /// <summary>Edge cells take the armor slope or corner that fits best.</summary>
        [PreviewWith(true)] [ObservableProperty]
        bool _smooth;

        [PreviewWith(true)] [ObservableProperty]
        bool _canSmooth;


        /// <summary>The shape is held to the sizes armor makes exactly.</summary>
        [PreviewWith(true)] [ObservableProperty]
        bool _exactProportions;

        /// <summary>Smoothing is on and the shape has exact sizes.</summary>
        [PreviewWith(true)] [ObservableProperty]
        bool _showsExact;

        /// <summary>A torus: its ring may be set apart up and across (Separate HV).</summary>
        [PreviewWith(false)] [ObservableProperty]
        bool _isTorus;

        [PreviewWith(false)] [ObservableProperty]
        bool _separateHv;

        /// <summary>The shape's second number shows (a torus's, with Separate HV).</summary>
        [PreviewWith(false)] [ObservableProperty]
        bool _hasParameter2;

        [PreviewWith("Outer")] [ObservableProperty]
        string _parameter2Label;

        [PreviewWith(7.0)] [ObservableProperty]
        double _parameter2;

        [PreviewWith(true)] [ObservableProperty]
        bool _canHollow;

        [PreviewWith(false)] [ObservableProperty]
        bool _hollow;

        /// <summary>Hollow is on and means something for the shape.</summary>
        [PreviewWith(false)] [ObservableProperty]
        bool _showsThickness;

        [PreviewWith(1.0)] [ObservableProperty]
        double _thickness;

        [PreviewWith("369 blocks")] [ObservableProperty]
        string _countText;
    }
}
