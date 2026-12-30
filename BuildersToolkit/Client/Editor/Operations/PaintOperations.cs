using System;
using System.Collections.Generic;
using BuildersToolkit.Client.Editor.ToolSettings;
using BuildersToolkit.Client.ViewModel.Editor.ToolSettings;
using BuildersToolkit.Common.Editing;
using BuildersToolkit.Common.Networking;
using Sandbox.Game;
using Sandbox.ModAPI;
using VRage;
using VRage.Game.ModAPI;
using VRage.Utils;
using VRageMath;

namespace BuildersToolkit.Client.Editor.Operations
{
    [ToolSettings]
    sealed partial class PaintOperation : IEditorOperation
    {
        readonly List<MyStringHash> _skins;
        readonly IReadOnlyList<string> _skinNames;

        public PaintOperation(Color color, List<MyStringHash> skins, IReadOnlyList<string> skinNames)
        {
            Color = color;
            _skins = skins;
            _skinNames = skinNames;
        }

        [Toggle("Set the color")]
        public bool SetColor { get; set; } = true;

        [Color("Color", VisibleWhen = nameof(SetColor))]
        public Color Color { get; set; }

        [Toggle("Set the skin", Tooltip = "Armor blocks only: others keep the skin they have")]
        public bool SetSkin { get; set; }

        [Choice("Skin", ItemsFrom = nameof(_skinNames), VisibleWhen = nameof(SetSkin))]
        public int Skin { get; set; }

        [Toggle("Armor only", Tooltip = "Machines and other blocks keep their color")]
        public bool ArmorOnly { get; set; }

        public string Name => "Paint";
        public string ApplyText => "Paint";
        public IToolSettings Settings => this;

        public void Refresh(OperationContext context)
        {
        }

        public void Apply(OperationContext context)
        {
            if (!SetColor && !SetSkin)
            {
                Hud.FailureToast.Show("Turn on the color or the skin");
                return;
            }
            var job = new RegionPaintJobPacket { Operation = (int)RegionPainting.Paint, ArmorOnly = ArmorOnly };
            if (SetColor)
                job.Colors.Add(PaintColors.ToMask(Color));
            job.SetSkin = SetSkin;
            if (SetSkin && Skin >= 0 && Skin < _skins.Count)
                job.SkinSubtypeId = _skins[Skin].String;
            context.Send(job);
        }
    }

    [ToolSettings]
    sealed partial class GradientOperation : IEditorOperation
    {
        public GradientOperation(Color color)
        {
            Colors = new ColorRamp(new ColorStop(0f, color), new ColorStop(1f, Color.White));
        }

        [Choice("Blend Mode", Tooltip = "How the gradient goes over the colors the blocks have")]
        public BlendMode BlendMode { get; set; }

        [Number("Opacity %", Minimum = 0, Maximum = 100, Increment = 5)]
        public int Opacity { get; set; } = 100;

        [Gradient("Gradient", MethodFrom = nameof(Method), StepsFrom = nameof(Stripes),
            Tooltip = "Click the bar to add a color, drag a head to move it, right-click it to remove it")]
        public ColorRamp Colors { get; set; }

        [Choice("Method", Tooltip = "How one color turns into the next")]
        public GradientMethod Method { get; set; }

        bool HasStripes => Method == GradientMethod.Stripes;

        [Number("Stripes", Minimum = 2, Maximum = RegionLimits.MAX_STEPS, VisibleWhen = nameof(HasStripes))]
        public int Stripes { get; set; } = 4;

        [Choice("Style", Items = new[]
        {
            "Linear", "Radial (Sphere)", "Radial (Cylinder)", "Angle", "Reflected", "Diamond (2D)", "Diamond (3D)"
        })]
        public GradientShape Shape { get; set; }

        bool HasDirection => Shape != GradientShape.RadialSphere;

        [Direction("Angle", VisibleWhen = nameof(HasDirection),
            Tooltip = "Turn the ball: the gradient goes the way that is under the dot. " +
                      "X is the grid's right, Y its up, Z its back")]
        public SphereAngles Direction { get; set; } = new SphereAngles(0, 90);

        [Toggle("Align with selection", Tooltip = "Off: the gradient spans the whole grid, and paints the selection's part")]
        public bool AlignWithSelection { get; set; } = true;

        [Number("Scale %", Minimum = 1, Maximum = 400, Increment = 10)]
        public int Scale { get; set; } = 100;

        [Cells("Offset %", Tooltip = "Moves the middle right, up and back, -100 to 100")]
        public Vector3I Offset { get; set; }

        [Number("Dither %", Minimum = 0, Maximum = 100, Increment = 5, Tooltip = "Mixes neighboring shades at random, so bands blend")]
        public int Dither { get; set; }

        [Toggle("Armor only", Tooltip = "Machines and other blocks keep their color")]
        public bool ArmorOnly { get; set; }

        public string Name => "Gradient";
        public string ApplyText => "Paint Gradient";
        public IToolSettings Settings => this;

        public void Refresh(OperationContext context)
        {
        }

        partial void OnRefresh()
        {
            Offset = Vector3I.Min(Vector3I.Max(Offset, new Vector3I(-100)), new Vector3I(100));
        }

        public void Apply(OperationContext context)
        {
            var job = new RegionPaintJobPacket
            {
                Operation = (int)RegionPainting.Gradient, Shape = (int)Shape, Method = (int)Method,
                Steps = Math.Max(2, Math.Min(RegionLimits.MAX_STEPS, Stripes)), Dither = Percent.Share(Dither),
                ArmorOnly = ArmorOnly, Azimuth = Direction.Azimuth, Elevation = Direction.Elevation,
                Stretch = Math.Max(1, Math.Min(400, Scale)) / 100f, Offset = (Vector3)Offset / 100f,
                AcrossGrid = !AlignWithSelection, BlendMode = (int)BlendMode, Opacity = Percent.Share(Opacity)
            };
            for (int i = 0; i < Colors.Count; i++)
            {
                job.Colors.Add(PaintColors.ToMask(Colors[i].Color));
                job.Positions.Add(Colors[i].Position);
            }
            context.Send(job);
        }
    }

    // Axiom's Noise Fill.
    [ToolSettings]
    sealed partial class NoiseOperation : IEditorOperation
    {
        static readonly Random Random = new Random();
        static readonly Color Unpainted = new Color(70, 76, 80);

        NoiseSettings _drawn;

        public NoiseOperation(Color color)
        {
            Color = color;
        }

        [Pattern(Tooltip = "The pattern, a square per block")]
        public PatternImage Preview { get; private set; }

        [Choice("Style", Items = new[] { "Patches", "Mix" }, Tooltip = "Patches of the color, or shades between the two")]
        public int Style { get; set; }

        [Color("Color")]
        public Color Color { get; set; }

        [Toggle("Second color", Tooltip = "Otherwise the other blocks keep theirs")]
        public bool HasOther { get; set; }

        [Color("Other color", VisibleWhen = nameof(HasOther))]
        public Color Other { get; set; } = Color.Gray;

        bool HasPatches => Style == 0;

        [Number("Coverage %", Minimum = 0, Maximum = 100, Increment = 5, VisibleWhen = nameof(HasPatches),
            Tooltip = "How many of the blocks the patches take")]
        public int Coverage { get; set; } = 50;

        [Section("Noise")]
        [Choice("Type", Items = new[] { "Smooth", "Cells", "White" })]
        public NoiseKind Kind { get; set; }

        bool HasScale => Kind != NoiseKind.White;

        [Number("Scale", Minimum = 1, Maximum = RegionLimits.MAX_SCALE, VisibleWhen = nameof(HasScale),
            Tooltip = "How large the patches are, in blocks")]
        public float Scale { get; set; } = 8f;

        [Number("Octaves", Minimum = 1, Maximum = RegionLimits.MAX_OCTAVES, VisibleWhen = nameof(HasScale),
            Tooltip = "Layers of finer detail")]
        public int Octaves { get; set; } = 1;

        [Number("Seed", Minimum = 0, Maximum = 999999, IsLong = true)]
        public int Seed { get; set; } = Random.Next(1000000);

        [Button("Randomize Seed")]
        public void Randomize()
        {
            Seed = Random.Next(1000000);
        }

        [Toggle("Armor only", Tooltip = "Machines and other blocks keep their color")]
        public bool ArmorOnly { get; set; }

        public string Name => "Noise";
        public string ApplyText => "Paint Noise";
        public IToolSettings Settings => this;

        public void Refresh(OperationContext context)
        {
            var settings = new NoiseSettings
            {
                Kind = Kind, Scale = ValidScale, Octaves = ValidOctaves, Seed = Seed,
                Coverage = Percent.Share(Coverage), Mix = !HasPatches, Color = Color,
                Other = HasOther ? Other : Unpainted
            };
            if (Preview != null && settings.Equals(_drawn))
                return;
            _drawn = settings;
            Preview = settings.Draw();
        }

        float ValidScale => Math.Max(1f, Math.Min(RegionLimits.MAX_SCALE, Scale));
        int ValidOctaves => Math.Max(1, Math.Min(RegionLimits.MAX_OCTAVES, Octaves));

        public void Apply(OperationContext context)
        {
            var job = new RegionPaintJobPacket
            {
                Operation = (int)RegionPainting.Noise, Mix = !HasPatches, Coverage = Percent.Share(Coverage),
                Noise = (int)Kind, Scale = ValidScale,
                Octaves = ValidOctaves, Seed = Seed, ArmorOnly = ArmorOnly
            };
            job.Colors.Add(PaintColors.ToMask(Color));
            if (HasOther)
                job.OtherColors.Add(PaintColors.ToMask(Other));
            context.Send(job);
        }
    }

    // Axiom's Autoshade picks darker blocks; armor is painted instead.
    [ToolSettings]
    sealed partial class AutoshadeOperation : IEditorOperation
    {
        const int CUSTOM = 0, SUN = 1, CAMERA = 2, NONE = 4;

        [Choice("Light", Items = new[] { "Custom", "Sun", "Camera", "Above", "None" },
            Tooltip = "Where it comes from: a side you pick, the sun as it stands, the camera, or straight above the grid")]
        public int Light { get; set; } = CUSTOM;

        bool IsCustom => Light == CUSTOM;
        bool HasLight => Light != NONE;

        [Direction("Light from", VisibleWhen = nameof(IsCustom),
            Tooltip = "Turn the ball: the light comes from the side that is under the dot. " +
                      "X is the grid's right, Y its up, Z its back")]
        public SphereAngles Direction { get; set; } = new SphereAngles(45, 45);

        [Number("Ambient %", Minimum = 0, Maximum = 100, Increment = 5, VisibleWhen = nameof(HasLight),
            Tooltip = "The light that reaches the sides in shadow")]
        public int Ambient { get; set; } = 40;

        [Number("Occlusion %", Minimum = 0, Maximum = 100, Increment = 5, Tooltip = "How dark corners and hollows get")]
        public int Occlusion { get; set; } = 60;

        [Section("Shadow")]
        [Color("Shadow color")]
        public Color Shadow { get; set; } = Color.Black;

        [Number("Strength %", Minimum = 0, Maximum = 100, Increment = 5, Tooltip = "How much of it the darkest blocks take")]
        public int Strength { get; set; } = 60;

        [Number("Dither %", Minimum = 0, Maximum = 100, Increment = 5, Tooltip = "Mixes neighboring shades at random")]
        public int Dither { get; set; }

        [Toggle("Armor only", Tooltip = "Machines and other blocks keep their color")]
        public bool ArmorOnly { get; set; } = true;

        public string Name => "Autoshade";
        public string ApplyText => "Shade";
        public IToolSettings Settings => this;

        public void Refresh(OperationContext context)
        {
        }

        public void Apply(OperationContext context)
        {
            IMyCubeGrid grid = context.Grid;
            Vector3 light = Vector3.Up;
            if (Light == CUSTOM)
                light = Direction.Forward;
            else if (Light == SUN)
                light = (Vector3)Vector3D.TransformNormal((Vector3D)MyVisualScriptLogicProvider.GetSunDirection(),
                    grid.WorldMatrixNormalizedInv);
            else if (Light == CAMERA)
                light = (Vector3)(Vector3D.Transform(MyAPIGateway.Session.Camera.Position,
                    grid.WorldMatrixNormalizedInv) / grid.GridSize);
            var job = new RegionPaintJobPacket
            {
                Operation = (int)RegionPainting.Autoshade, Sun = HasLight, FromPoint = Light == CAMERA, Light = light,
                Ambient = Percent.Share(Ambient), Occlusion = Percent.Share(Occlusion),
                Strength = Percent.Share(Strength), Dither = Percent.Share(Dither), ArmorOnly = ArmorOnly
            };
            job.Colors.Add(PaintColors.ToMask(Shadow));
            context.Send(job);
        }
    }

    // The rows are the selection's colours, so they are made here, not by the code generator.
    sealed class PaletteOperation : IEditorOperation, IToolSettings
    {
        const int MAX_COLORS = 48;

        readonly List<Vector3> _colors = new List<Vector3>();
        readonly List<Color> _shown = new List<Color>();
        List<SettingRowViewModel> _rows = new List<SettingRowViewModel>();
        SelectionBlocks _shownBlocks;
        int _shownVersion = -1;

        public string Name => "Palette Replace";
        public string ApplyText => "Replace Colors";
        public IToolSettings Settings => this;
        public IReadOnlyList<SettingRowViewModel> Rows => _rows;

        public void Refresh()
        {
        }

        // Colours still there keep what was picked for them.
        public void Refresh(OperationContext context)
        {
            SelectionBlocks blocks = context.Blocks;
            if (_shownBlocks == blocks && _shownVersion == blocks.Version)
                return;
            _shownBlocks = blocks;
            _shownVersion = blocks.Version;
            var rows = new List<SettingRowViewModel>();
            var colors = new List<Vector3>();
            var shown = new List<Color>();
            for (int i = 0; i < blocks.Paints.Count && i < MAX_COLORS; i++)
            {
                SelectionBlocks.Paint paint = blocks.Paints[i];
                int known = _colors.FindIndex(color => PaintSets.SameColor(color, paint.ColorMaskHsv));
                Color own = PaintColors.ToColor(paint.ColorMaskHsv);
                ColorRowViewModel row = known >= 0 ? (ColorRowViewModel)_rows[known] : new ColorRowViewModel { Color = own };
                row.Label = RegionBlocks.Count(paint.Count);
                rows.Add(row);
                colors.Add(paint.ColorMaskHsv);
                shown.Add(own);
            }
            _colors.Clear();
            _colors.AddRange(colors);
            _shown.Clear();
            _shown.AddRange(shown);
            if (rows.Count > 0)
                rows.Add(new ButtonRowViewModel
                {
                    Label = "Reset Changes", Command = new Acrux.Core.Input.DelegateCommand(_ => Reset())
                });
            _rows = rows;
        }

        void Reset()
        {
            for (int i = 0; i < _colors.Count; i++)
                ((ColorRowViewModel)_rows[i]).Color = _shown[i];
        }

        public void Apply(OperationContext context)
        {
            var job = new RegionPaintJobPacket { Operation = (int)RegionPainting.Palette };
            for (int i = 0; i < _colors.Count; i++)
            {
                Color picked = ((ColorRowViewModel)_rows[i]).Color;
                if (picked == _shown[i])
                    continue;
                job.Colors.Add(_colors[i]);
                job.OtherColors.Add(PaintColors.ToMask(picked));
            }
            if (job.Colors.Count == 0)
            {
                Hud.FailureToast.Show("Pick another color for one of them first");
                return;
            }
            context.Send(job);
        }
    }

    static class Percent
    {
        public static float Share(int percent)
        {
            return Math.Max(0, Math.Min(100, percent)) / 100f;
        }
    }
}
