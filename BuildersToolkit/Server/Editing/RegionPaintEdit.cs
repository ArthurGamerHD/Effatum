using System.Collections.Generic;
using BuildersToolkit.Common.Editing;
using BuildersToolkit.Common.Grids;
using BuildersToolkit.Server.Jobs;
using Sandbox.Definitions;
using VRage.Game;
using VRage.Game.ModAPI;
using VRageMath;

namespace BuildersToolkit.Server.Editing
{
    /// <summary>
    /// The editor's operations that only paint a selection's blocks (<see cref="RegionPainting"/>) on the server. Undo
    /// paints the old colours back.
    /// </summary>
    public sealed class RegionPaintEdit
    {
        struct Target
        {
            public IMySlimBlock Block;
            public Vector3I Min, Max;
            // Where it lies in the player's selection, for one in a mirror: gradients, pictures and noise are mirrored too.
            public Vector3 Point;
            public Vector3 Color;
        }

        public IMyCubeGrid Grid;
        public List<BoundingBoxI> Regions;
        public RegionPainting Operation;
        public bool ArmorOnly;
        public bool UseSymmetry;
        public List<Vector3> Colors;
        public List<Vector3> OtherColors;
        public List<float> Positions;

        /// <summary>The skin Paint sets, empty for none; null leaves skins alone.</summary>
        public string Skin;

        public long Identity;
        public GradientSpace Space;
        public GradientMethod Method;
        public ImageMap Image;
        public float ImageAspect;
        public ImageSpace ImageSpace;
        public bool AcrossGrid;
        public BlendMode BlendMode;
        public float Opacity;
        public int Steps;
        public NoiseKind Noise;
        public float Scale;
        public int Octaves;
        public int Seed;
        public float Coverage;
        public bool Mix;
        public float Strength;
        public float Dither;
        public ShadeSettings Shade;

        string Label
        {
            get
            {
                switch (Operation)
                {
                    case RegionPainting.Gradient:
                        return "Gradient";
                    case RegionPainting.Image:
                        return "Image";
                    case RegionPainting.Noise:
                        return "Noise";
                    case RegionPainting.Autoshade:
                        return "Autoshade";
                    case RegionPainting.Palette:
                        return "Palette replace";
                    default:
                        return "Paint";
                }
            }
        }

        public IEnumerable<JobStep> Run(JobContext context)
        {
            var mirrors = new List<CellTransform>();
            GridSymmetry.GetMirrors(Grid, UseSymmetry, mirrors);
            if (!RegionBlocks.FitsMirrored(Regions, mirrors))
            {
                context.Outcome = JobOutcome.Failed("The selection is too large with its mirrors");
                yield break;
            }
            CellMask mask = null, own = null;
            yield return JobStep.InBackground(() =>
            {
                mask = new CellMask(RegionCells.Union(Regions, mirrors));
                own = mirrors.Count == 0 ? mask : new CellMask(Regions);
            });

            var targets = new List<Target>();
            foreach (IMySlimBlock block in RegionBlocks.In(Grid, mask))
                if (!ArmorOnly || GridCellsReader.IsArmor(block))
                    targets.Add(new Target
                    {
                        Block = block, Min = block.Min, Max = block.Max, Color = block.ColorMaskHSV,
                        Point = Point(block, own, mirrors)
                    });
            if (targets.Count == 0)
            {
                context.Outcome = JobOutcome.Nothing("Nothing to paint in the selection");
                yield break;
            }

            ShapedCells shapes = null;
            if (Operation == RegionPainting.Autoshade)
            {
                var margin = new Vector3I(RegionShade.REACH + 1);
                var box = new BoundingBoxI(Grid.Min - margin, Grid.Max + margin);
                if (CellBoxes.Volume(box) > GridCells.MAX_CELLS)
                {
                    context.Outcome = JobOutcome.Failed("The grid is too large for this operation");
                    yield break;
                }
                shapes = GridCellsReader.ReadShapes(Grid, box);
                yield return JobStep.Next;
            }

            BoundingBoxI bounds = AcrossGrid ? new BoundingBoxI(Grid.Min, Grid.Max) : CellBoxes.Bounds(Regions);
            Vector3[] colors = null;
            yield return JobStep.InBackground(() => colors = GetColors(targets, shapes, bounds));

            var painted = new List<IMySlimBlock>();
            var byColor = new Dictionary<Vector3, List<Vector3I>>();
            var rebuilt = new List<ReplaceEdit.Change>();
            for (int i = 0; i < targets.Count; i++)
            {
                IMySlimBlock block = targets[i].Block;
                if (Grid.GetCubeBlock(targets[i].Min) != block)
                    continue;
                // The game skins blocks only for the player asking (it checks their inventory), never for a server's
                // mod: armor is built again in the skin. Machines are not, they would lose their links.
                if (Skin != null && GridCellsReader.IsArmor(block))
                {
                    if (block.SkinSubtypeId.String != Skin || !PaintSets.SameColor(targets[i].Color, colors[i]))
                        rebuilt.Add(new ReplaceEdit.Change
                        {
                            Block = block, Definition = (MyCubeBlockDefinition)block.BlockDefinition, Color = colors[i],
                            Skin = Skin
                        });
                    continue;
                }
                if (PaintSets.SameColor(targets[i].Color, colors[i]))
                    continue;
                painted.Add(block);
                List<Vector3I> cells;
                if (!byColor.TryGetValue(colors[i], out cells))
                    byColor[colors[i]] = cells = new List<Vector3I>();
                cells.Add(targets[i].Min);
            }
            if (painted.Count == 0 && rebuilt.Count == 0)
            {
                context.Outcome = JobOutcome.Nothing("The blocks look like that already");
                yield break;
            }

            if (rebuilt.Count == 0)
                context.History.SnapshotColors(Grid, Label, painted);
            else
            {
                foreach (var step in ReplaceEdit.Run(context, Grid, Label, "Painted ", rebuilt, Identity))
                    yield return step;
                if (!context.Outcome.Success || Grid.Closed)
                    yield break;
                if (painted.Count > 0)
                    context.History.RecordColors(painted);
            }
            yield return JobStep.Next;

            // One request per box of blocks alike.
            int requests = 0;
            foreach (KeyValuePair<Vector3, List<Vector3I>> pair in byColor)
                foreach (BoundingBoxI box in CellBoxes.Merge(pair.Value))
                {
                    if (Grid.Closed)
                        yield break;
                    Grid.ColorBlocks(box.Min, box.Max, pair.Key);
                    if (++requests % UndoHistory.PAINT_BATCH == 0)
                        yield return JobStep.Next;
                }
            if (!context.Outcome.IsError)
                context.Outcome = JobOutcome.Done("Painted " + RegionBlocks.Count(painted.Count + rebuilt.Count));
        }

        static Vector3 Point(IMySlimBlock block, CellMask own, List<CellTransform> mirrors)
        {
            Vector3I min = block.Min, max = block.Max;
            if (!own.Intersects(min, max))
                foreach (CellTransform mirror in mirrors)
                {
                    // A mirror is its own inverse.
                    BoundingBoxI source = mirror.Transform(min, max);
                    if (!own.Intersects(source.Min, source.Max))
                        continue;
                    min = source.Min;
                    max = source.Max;
                    break;
                }
            return (Vector3)(min + max) * 0.5f;
        }

        Vector3[] GetColors(List<Target> targets, ShapedCells shapes, BoundingBoxI bounds)
        {
            var colors = new Vector3[targets.Count];
            switch (Operation)
            {
                case RegionPainting.Gradient:
                    List<Color> stops = Colors.ConvertAll(PaintColors.ToColor);
                    for (int i = 0; i < colors.Length; i++)
                        colors[i] = Graded(targets[i], bounds, stops);
                    break;
                case RegionPainting.Image:
                    for (int i = 0; i < colors.Length; i++)
                        colors[i] = Pictured(targets[i], bounds);
                    break;
                case RegionPainting.Noise:
                    var noise = new float[targets.Count];
                    for (int i = 0; i < noise.Length; i++)
                        noise[i] = RegionPaint.Noise(targets[i].Point, Noise, Scale, Octaves, Seed);
                    float[] ranks = RegionPaint.Ranks(noise);
                    for (int i = 0; i < colors.Length; i++)
                    {
                        Vector3 other = OtherColors.Count > 0 ? OtherColors[0] : targets[i].Color;
                        colors[i] = Mix ? PaintColors.Mix(Colors[0], other, ranks[i])
                            : ranks[i] < Coverage ? Colors[0] : other;
                    }
                    break;
                case RegionPainting.Autoshade:
                    Shaded(targets, shapes, colors);
                    break;
                case RegionPainting.Palette:
                    for (int i = 0; i < colors.Length; i++)
                    {
                        colors[i] = targets[i].Color;
                        for (int j = 0; j < Colors.Count; j++)
                            if (PaintSets.SameColor(targets[i].Color, Colors[j]))
                            {
                                colors[i] = OtherColors[j];
                                break;
                            }
                    }
                    break;
                default:
                    for (int i = 0; i < colors.Length; i++)
                        colors[i] = Colors.Count > 0 ? Colors[0] : targets[i].Color;
                    break;
            }
            return colors;
        }

        Vector3 Graded(Target target, BoundingBoxI bounds, List<Color> stops)
        {
            int index;
            float amount;
            RegionPaint.Locate(Positions, Dithered(Space.At(bounds, target.Point), target), Method, Steps, out index,
                out amount);
            // The colour asked for, not one that went through a rounding.
            if (Covers(Opacity) && (amount <= 0f || amount >= 1f))
                return Colors[amount <= 0f ? index : index + 1];
            return Blended(target, ColorBlending.Mix(stops[index], stops[index + 1], amount, Method), Opacity);
        }

        Vector3 Pictured(Target target, BoundingBoxI bounds)
        {
            float u, v;
            if (!ImageSpace.TryLocate(bounds, target.Point, ImageAspect, out u, out v))
                return target.Color;
            Color pixel = Image.At(u, v);
            return Blended(target, new Color(pixel.R, pixel.G, pixel.B), Opacity * pixel.A / 255f);
        }

        bool Covers(float opacity)
        {
            return BlendMode == BlendMode.Normal && opacity >= 1f;
        }

        Vector3 Blended(Target target, Color over, float opacity)
        {
            if (Covers(opacity))
                return PaintColors.ToMask(over);
            Color below = PaintColors.ToColor(target.Color);
            Color blended = ColorBlending.Blend(below, over, BlendMode, opacity, Chance(target, Seed + 1));
            return blended == below ? target.Color : PaintColors.ToMask(blended);
        }

        // The best lit block keeps its colour, the darkest takes the most of the shadows' colour.
        void Shaded(List<Target> targets, ShapedCells shapes, Vector3[] colors)
        {
            var light = new float[targets.Count];
            float darkest = float.MaxValue, brightest = 0f;
            for (int i = 0; i < light.Length; i++)
            {
                light[i] = RegionShade.Light(shapes, targets[i].Min, targets[i].Max, Shade);
                if (light[i] < 0f)
                    continue;
                darkest = MathHelper.Min(darkest, light[i]);
                brightest = MathHelper.Max(brightest, light[i]);
            }
            float range = brightest - darkest;
            for (int i = 0; i < light.Length; i++)
            {
                colors[i] = targets[i].Color;
                if (light[i] < 0f || range < 0.001f)
                    continue;
                float shadow = Dithered(1f - (light[i] - darkest) / range, targets[i]);
                colors[i] = PaintColors.Mix(targets[i].Color, Colors[0], shadow * Strength);
            }
        }

        float Dithered(float value, Target target)
        {
            if (Dither <= 0f)
                return value;
            return MathHelper.Clamp(value + (Chance(target, Seed) - 0.5f) * Dither, 0f, 1f);
        }

        static float Chance(Target target, int seed)
        {
            var at = Vector3I.Round(target.Point * 2f);
            return RegionPaint.Hash(at.X, at.Y, at.Z, seed);
        }
    }
}
