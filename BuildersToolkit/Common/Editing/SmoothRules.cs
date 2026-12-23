using System.Collections.Generic;
using VRage.Game;
using VRageMath;

namespace BuildersToolkit.Common.Editing
{
    /// <summary>
    /// How <see cref="ShapeCells.GetBlocks"/> smooths one kind of shape. Each family of shapes has its own rules,
    /// derived from the family it is most like, so a change made for one family leaves the others as they were.
    /// </summary>
    public class SmoothRules
    {
        /// <summary>The rules for a shape, the same on every machine for the same spec.</summary>
        public static SmoothRules For(ShapeSpec spec)
        {
            switch (spec.Kind)
            {
                case ShapeKind.Sphere:
                case ShapeKind.Capsule:
                    return RoundRules.Instance;
                case ShapeKind.Torus:
                    return TorusRules.Instance;
                case ShapeKind.Supersphere:
                    return spec.Parameter < 1f ? (SmoothRules)ConcaveRules.Instance : SuperRoundRules.Instance;
                case ShapeKind.Cylinder:
                case ShapeKind.Tube:
                    return ColumnRules.Instance;
                case ShapeKind.Supercylinder:
                    return spec.Parameter < 1f ? ConcaveColumnRules.Instance : ColumnRules.Instance;
                case ShapeKind.Disk:
                case ShapeKind.Plane:
                case ShapeKind.RegularPolygon:
                    return FlatRules.Instance;
                case ShapeKind.Superellipse:
                    return spec.Parameter < 1f ? ConcaveFlatRules.Instance : FlatRules.Instance;
                case ShapeKind.Cone:
                    return spec.Parameter > 0f ? DomeRules.Instance : PointedRules.Instance;
                default:
                    return FacetedRules.Instance;
            }
        }

        public static readonly SmoothRules Default = new SmoothRules();

        /// <summary>Whether the shape may be built of this armor shape.</summary>
        public virtual bool Uses(MyCubeTopology topology) => true;

        /// <summary>Only pieces the same all along the shape's axis: the shape is a profile drawn across its face.</summary>
        public virtual bool OnlyAlongAxis => false;

        /// <summary>Of <paramref name="pieces"/>, those these rules build with, in their order (a full block is
        /// always among them where it is among the pieces).</summary>
        public IList<ArmorPiece> Usable(IList<ArmorPiece> pieces, Vector3I face)
        {
            var usable = new List<ArmorPiece>(pieces.Count);
            int axis = face.X != 0 ? 0 : face.Y != 0 ? 1 : 2;
            foreach (ArmorPiece piece in pieces)
                if (piece.Topology == MyCubeTopology.Box ||
                    Uses(piece.Topology) && (!OnlyAlongAxis || SameAlong(piece.Fine, axis)))
                    usable.Add(piece);
            return usable;
        }

        /// <summary>Whether a piece's samples are the same all along the axis (0 X, 1 Y, 2 Z).</summary>
        public static bool SameAlong(ulong[] fine, int axis)
        {
            const int side = ArmorShapes.FINE;
            for (int i = 0; i < side * side * side; i++)
            {
                int at = axis == 0 ? i % side : axis == 1 ? i / side % side : i / (side * side);
                if (at == 0)
                    continue;
                int first = i - at * (axis == 0 ? 1 : axis == 1 ? side : side * side);
                if ((fine[i >> 6] >> (i & 63) & 1) != (fine[first >> 6] >> (first & 63) & 1))
                    return false;
            }
            return true;
        }

        /// <summary>A point turned off its first side costs this many uneven cells per unit of how sure it was.</summary>
        public virtual double SureCost => 2;

        /// <summary>A point unlike both its neighbours along an axis, a spike or a notch, costs this many uneven cells
        /// while uneven cells are evened out.</summary>
        public virtual double SpikeEvenCost => 0.5;

        /// <summary>While uneven cells are mended, one uneven cell weighs as much as this many spikes.</summary>
        public virtual int UnevenPerSpike => 4;

        /// <summary>A spike costs this many misfit samples (of 512 a cell) while the blocks are fitted to the shape.</summary>
        public virtual int SpikeMisfit => 64;

        /// <summary>A piece whose faces all turn fully against the shape's surface costs this many misfit samples;
        /// one whose faces lie along it, none. 0 fits by filled samples alone.</summary>
        public virtual int AngleMisfit => 2048;

        /// <summary>An uneven cell costs this many misfit samples while fitting.</summary>
        public virtual int UnevenMisfit => 128;

        public virtual int FitPasses => 8;

        /// <summary>Fitting never leaves more cells uneven than it found.</summary>
        public virtual bool FitKeepsEven => true;

        /// <summary>Points alone from the start (a cone's tip) are the shape's own and cost nothing.</summary>
        public virtual bool KeepStartingSpikes => true;

        /// <summary>Below this share of the shape about it, a point alone from the start is a tip of the shape.</summary>
        public virtual double TipShare => 0.25;

        /// <summary>Points only turn toward the shape's middle: an outer surface only shrinks, a hole's only grows.</summary>
        public virtual bool TowardMiddle => true;

        /// <summary>An outside point turned off may turn back on where the shape took it in from the start.</summary>
        public virtual bool MayTurnBack => false;

        /// <summary>Every surface only shrinks, whichever way the box's middle lies: the shape is solid (a hollow is
        /// smoothed as its solid less its hole), so a torus's inner side is an outside one.</summary>
        public virtual bool OnlyShrink => false;

        /// <summary>A hole's surface grows only over points whose half-cell the shape fills at least this much.</summary>
        public virtual double GrowShare => 0.25;

        /// <summary>Only flat faces on the box's sides count as whole; a round side just touching the box does not.</summary>
        public virtual bool ClampFlatFacesOnly => true;

        /// <summary>A patch the shape touches on its box's side, smaller than a cell's face, is left off: it could
        /// only be built as a small pyramid.</summary>
        public virtual bool DropSmallPlateaus => true;

        /// <summary>A cell left only one whole face, of its neighbour's block, is empty, not uneven: a flat side
        /// across the grid may stand on a cell's face.</summary>
        public virtual bool FaceOnlyEmpty => false;

        /// <summary>A cell whose points make no piece takes the piece nearest the shape's angle instead of staying empty.</summary>
        public virtual bool RoundUneven => true;

        /// <summary>A piece in a cell the shape does not reach at all is left out.</summary>
        public virtual bool DropOutside => true;

        /// <summary>After the shape's mirrors are kept, points of cells still left with no piece turn alone.</summary>
        public virtual bool BreakSymmetry => true;

        /// <summary>Mending weighs a point with many mirror images by the cells about it alone, not about every image:
        /// many times faster, a little rougher.</summary>
        public virtual bool LocalMending => true;
    }

    /// <summary>Spheres and other round solids.</summary>
    public class RoundRules : SmoothRules
    {
        public static readonly RoundRules Instance = new RoundRules();
    }

    /// <summary>
    /// Superspheres: their sides flatten out, so the bands between them meet at long shallow steps, which fitting
    /// may leave uneven for a moment to smooth.
    /// </summary>
    public class SuperRoundRules : RoundRules
    {
        public new static readonly SuperRoundRules Instance = new SuperRoundRules();

        public override bool FitKeepsEven => false;

        public override bool LocalMending => false;
    }

    /// <summary>A ring: its inner side faces the box's middle, yet is an outside of the ring like the rest.</summary>
    public class TorusRules : RoundRules
    {
        public new static readonly TorusRules Instance = new TorusRules();

        public override bool OnlyShrink => true;

        public override bool MayTurnBack => true;
    }

    /// <summary>
    /// Shapes whose profile across the face runs unchanged along the axis: built only of full and half blocks and
    /// straight slopes, 1:1 and the base and tip of 2:1, each standing along the axis.
    /// </summary>
    public class ProfileRules : RoundRules
    {
        public new static readonly ProfileRules Instance = new ProfileRules();

        public override bool Uses(MyCubeTopology topology)
        {
            return topology == MyCubeTopology.HalfBox || topology == MyCubeTopology.Slope ||
                   topology == MyCubeTopology.Slope2Base || topology == MyCubeTopology.Slope2Tip;
        }

        public override bool OnlyAlongAxis => true;

        public override bool FaceOnlyEmpty => true;
    }

    /// <summary>Round shapes straight along their axis: cylinders and tubes.</summary>
    public class ColumnRules : ProfileRules
    {
        public new static readonly ColumnRules Instance = new ColumnRules();
    }

    /// <summary>Round shapes one cell thick.</summary>
    public class FlatRules : ProfileRules
    {
        public new static readonly FlatRules Instance = new FlatRules();
    }

    /// <summary>Shapes of flat faces: cuboids, pyramids and polyhedra.</summary>
    public class FacetedRules : SmoothRules
    {
        public static readonly FacetedRules Instance = new FacetedRules();

        // Flat faces leave nothing to even out where mirrors meet; turning points alone only roughens them.
        public override bool BreakSymmetry => false;
    }

    /// <summary>Shapes ending in a point: cones.</summary>
    public class PointedRules : SmoothRules
    {
        public static readonly PointedRules Instance = new PointedRules();

        public override bool OnlyShrink => true;

        public override bool MayTurnBack => true;
    }

    /// <summary>Cones rounded toward a dome: their sides bend, and points turned back on there leave notches.</summary>
    public class DomeRules : PointedRules
    {
        public new static readonly DomeRules Instance = new DomeRules();

        public override bool MayTurnBack => false;
    }

    /// <summary>
    /// Superspheres whose exponent below 1 pinches their sides inward, to a star: sharp creases all over, where the
    /// way to the box's middle says little of which side is out, so points turn either way.
    /// </summary>
    public class ConcaveRules : SmoothRules
    {
        public static readonly ConcaveRules Instance = new ConcaveRules();

        public override bool TowardMiddle => false;
    }

    /// <summary>Supercylinders pinched to a star across.</summary>
    public class ConcaveColumnRules : ColumnRules
    {
        public new static readonly ConcaveColumnRules Instance = new ConcaveColumnRules();
    }

    /// <summary>Superellipses pinched to a star.</summary>
    public class ConcaveFlatRules : FlatRules
    {
        public new static readonly ConcaveFlatRules Instance = new ConcaveFlatRules();
    }
}
