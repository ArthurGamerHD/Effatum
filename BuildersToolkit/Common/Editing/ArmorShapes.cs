using System.Collections.Generic;
using VRage.Game;
using VRageMath;

namespace BuildersToolkit.Common.Editing
{
    /// <summary>
    /// One armor shape turned one way, and the part of its cell it fills: <see cref="ArmorShapes.FINE"/> samples a side,
    /// indexed x + 8 (y + 8 z) along the grid's axes. A sample on the shape's surface is not filled.
    /// </summary>
    public sealed class ArmorPiece
    {
        public readonly MyCubeTopology Topology;
        public readonly MyBlockOrientation Orientation;
        public readonly ulong[] Fine;

        /// <summary>
        /// Which of the cell's 27 half-cell points (corners, edge middles, face middles and its middle) the piece
        /// takes in, its surface included, indexed x + 3 (y + 3 z) along the grid's axes. Every armor shape has its
        /// corners on these points or the quarter points between them.
        /// </summary>
        public readonly uint Points;

        public ArmorPiece(MyCubeTopology topology, MyBlockOrientation orientation, ulong[] fine, uint points)
        {
            Topology = topology;
            Orientation = orientation;
            Fine = fine;
            Points = points;
        }
    }

    /// <summary>
    /// The armor shapes a smoothed shape may use, each turned every way it can be. Round armor is left out: its curved
    /// faces do not meet the flat ones.
    /// </summary>
    public static class ArmorShapes
    {
        public const int FINE = 8;
        const int LATTICE = 5;
        const int FINE_WORDS = FINE * FINE * FINE / 64;

        // In the order pieces are tried, so that a tie goes to the plainer block.
        static readonly MyCubeTopology[] Order =
        {
            MyCubeTopology.Box, MyCubeTopology.Slope, MyCubeTopology.Corner, MyCubeTopology.InvCorner,
            MyCubeTopology.Slope2Base, MyCubeTopology.Slope2Tip, MyCubeTopology.Corner2Base, MyCubeTopology.Corner2Tip,
            MyCubeTopology.InvCorner2Base, MyCubeTopology.InvCorner2Tip, MyCubeTopology.SlopeTransition,
            MyCubeTopology.SlopeTransitionMirrored, MyCubeTopology.SlopeTransitionBase,
            MyCubeTopology.SlopeTransitionBaseMirrored, MyCubeTopology.SlopeTransitionTip,
            MyCubeTopology.SlopeTransitionTipMirrored, MyCubeTopology.SlopedCorner, MyCubeTopology.SlopedCornerBase,
            MyCubeTopology.SlopedCornerTip, MyCubeTopology.CornerSquare, MyCubeTopology.CornerSquareInverted,
            MyCubeTopology.SquareSlopedCornerBase, MyCubeTopology.SquareSlopedCornerTip,
            MyCubeTopology.SquareSlopedCornerTipInv, MyCubeTopology.RaisedSlopedCorner, MyCubeTopology.HalfBox,
            MyCubeTopology.HalfSlopeBox, MyCubeTopology.HalfSlopeInverted, MyCubeTopology.HalfSlopeCorner,
            MyCubeTopology.HalfSlopeCornerInverted, MyCubeTopology.HalfCorner, MyCubeTopology.HalfSlopedCorner,
            MyCubeTopology.HalfSlopedCornerBase
        };

        // Each shape as the game draws it, before the block is turned: the samples inside its closed surface of tiles,
        // worked out once from the game's own tile models.
        static readonly Dictionary<MyCubeTopology, ulong[]> Shapes = new Dictionary<MyCubeTopology, ulong[]>
        {
            {
                MyCubeTopology.Box, Bits(
                0xFFFFFFFFFFFFFFFF, 0xFFFFFFFFFFFFFFFF, 0xFFFFFFFFFFFFFFFF, 0xFFFFFFFFFFFFFFFF,
                0xFFFFFFFFFFFFFFFF, 0xFFFFFFFFFFFFFFFF, 0xFFFFFFFFFFFFFFFF, 0xFFFFFFFFFFFFFFFF)
            },
            {
                MyCubeTopology.Slope, Bits(
                0x00FFFFFFFFFFFFFF, 0x0000FFFFFFFFFFFF, 0x000000FFFFFFFFFF, 0x00000000FFFFFFFF,
                0x0000000000FFFFFF, 0x000000000000FFFF, 0x00000000000000FF, 0x0000000000000000)
            },
            {
                MyCubeTopology.Corner, Bits(
                0x0080C0E0F0F8FCFE, 0x000080C0E0F0F8FC, 0x00000080C0E0F0F8, 0x0000000080C0E0F0,
                0x000000000080C0E0, 0x00000000000080C0, 0x0000000000000080, 0x0000000000000000)
            },
            {
                MyCubeTopology.InvCorner, Bits(
                0xFF7F3F1F0F070301, 0xFFFF7F3F1F0F0703, 0xFFFFFF7F3F1F0F07, 0xFFFFFFFF7F3F1F0F,
                0xFFFFFFFFFF7F3F1F, 0xFFFFFFFFFFFF7F3F, 0xFFFFFFFFFFFFFF7F, 0xFFFFFFFFFFFFFFFF)
            },
            {
                MyCubeTopology.Slope2Base, Bits(
                0xFFFFFFFFFFFFFFFF, 0x00FFFFFFFFFFFFFF, 0x00FFFFFFFFFFFFFF, 0x0000FFFFFFFFFFFF,
                0x0000FFFFFFFFFFFF, 0x000000FFFFFFFFFF, 0x000000FFFFFFFFFF, 0x00000000FFFFFFFF)
            },
            {
                MyCubeTopology.Slope2Tip, Bits(
                0x00000000FFFFFFFF, 0x0000000000FFFFFF, 0x0000000000FFFFFF, 0x000000000000FFFF,
                0x000000000000FFFF, 0x00000000000000FF, 0x00000000000000FF, 0x0000000000000000)
            },
            {
                MyCubeTopology.Corner2Base, Bits(
                0x00030F3FFFFFFFFF, 0x0000030F3FFFFFFF, 0x000000030F3FFFFF, 0x00000000030F3FFF,
                0x0000000000030F3F, 0x000000000000030F, 0x0000000000000003, 0x0000000000000000)
            },
            {
                MyCubeTopology.Corner2Tip, Bits(
                0x000000000080C0E0, 0x000000000080C0E0, 0x00000000000080C0, 0x00000000000080C0,
                0x0000000000000080, 0x0000000000000080, 0x0000000000000000, 0x0000000000000000)
            },
            {
                MyCubeTopology.InvCorner2Base, Bits(
                0xFFFFFFFFFF7F3F1F, 0xFFFFFFFFFF7F3F1F, 0xFFFFFFFFFFFF7F3F, 0xFFFFFFFFFFFF7F3F,
                0xFFFFFFFFFFFFFF7F, 0xFFFFFFFFFFFFFF7F, 0xFFFFFFFFFFFFFFFF, 0xFFFFFFFFFFFFFFFF)
            },
            {
                MyCubeTopology.InvCorner2Tip, Bits(
                0xFF7F3F1F0F070301, 0xFF7F3F1F0F070301, 0xFFFF7F3F1F0F0703, 0xFFFF7F3F1F0F0703,
                0xFFFFFF7F3F1F0F07, 0xFFFFFF7F3F1F0F07, 0xFFFFFFFF7F3F1F0F, 0xFFFFFFFF7F3F1F0F)
            },
            {
                MyCubeTopology.HalfBox, Bits(
                0xFFFFFFFFFFFFFFFF, 0xFFFFFFFFFFFFFFFF, 0xFFFFFFFFFFFFFFFF, 0xFFFFFFFFFFFFFFFF,
                0x0000000000000000, 0x0000000000000000, 0x0000000000000000, 0x0000000000000000)
            },
            {
                MyCubeTopology.HalfSlopeBox, Bits(
                0x0000000000FFFFFF, 0x000000000000FFFF, 0x00000000000000FF, 0x0000000000000000,
                0x0000000000000000, 0x0000000000000000, 0x0000000000000000, 0x0000000000000000)
            },
            {
                MyCubeTopology.HalfSlopeInverted, Bits(
                0x0F1F3F7FFFFFFFFF, 0x0F1F3F7FFFFFFFFF, 0x0F1F3F7FFFFFFFFF, 0x0F1F3F7FFFFFFFFF,
                0x0F1F3F7FFFFFFFFF, 0x0F1F3F7FFFFFFFFF, 0x0F1F3F7FFFFFFFFF, 0x0F1F3F7FFFFFFFFF)
            },
            {
                MyCubeTopology.HalfSlopeCorner, Bits(
                0x0000000000000000, 0x0000000000000000, 0x0000000000000000, 0x0000000000000000,
                0x0000000000000000, 0x0000000000000080, 0x00000000000080C0, 0x000000000080C0E0)
            },
            {
                MyCubeTopology.HalfSlopeCornerInverted, Bits(
                0xF8FCFEFFFFFFFFFF, 0xFCFEFFFFFFFFFFFF, 0xFEFFFFFFFFFFFFFF, 0xFFFFFFFFFFFFFFFF,
                0xFFFFFFFFFFFFFFFF, 0xFFFFFFFFFFFFFFFF, 0xFFFFFFFFFFFFFFFF, 0xFFFFFFFFFFFFFFFF)
            },
            {
                MyCubeTopology.SlopedCornerTip, Bits(
                0x0000000000000000, 0x0000000000000000, 0x0000000000000001, 0x0000000000000003,
                0x0000000000000107, 0x000000000000030F, 0x000000000001071F, 0x0000000000030F3F)
            },
            {
                MyCubeTopology.SlopedCornerBase, Bits(
                0xFFFFFFFFFFFFFFFF, 0xFEFFFFFFFFFFFFFF, 0xFCFFFFFFFFFFFFFF, 0xF8FEFFFFFFFFFFFF,
                0xF0FCFFFFFFFFFFFF, 0xE0F8FEFFFFFFFFFF, 0xC0F0FCFFFFFFFFFF, 0x80E0F8FEFFFFFFFF)
            },
            {
                MyCubeTopology.SlopedCorner, Bits(
                0x00030F3FFFFFFFFF, 0x0001071F7FFFFFFF, 0x0000030F3FFFFFFF, 0x000001071F7FFFFF,
                0x000000030F3FFFFF, 0x00000001071F7FFF, 0x00000000030F3FFF, 0x0000000001071F7F)
            },
            {
                MyCubeTopology.HalfSlopedCornerBase, Bits(
                0x00000000FFFFFFFF, 0x000000007FFFFFFF, 0x000000003FFFFFFF, 0x000000001F7FFFFF,
                0x000000000F3FFFFF, 0x00000000071F7FFF, 0x00000000030F3FFF, 0x0000000001071F7F)
            },
            {
                MyCubeTopology.HalfCorner, Bits(
                0x000000007F7F7F7F, 0x000000003F3F3F3F, 0x000000001F1F1F1F, 0x000000000F0F0F0F,
                0x0000000007070707, 0x0000000003030303, 0x0000000001010101, 0x0000000000000000)
            },
            {
                MyCubeTopology.CornerSquare, Bits(
                0x000103070F1F3F7F, 0x000003070F1F3F7F, 0x000000070F1F3F7F, 0x000000000F1F3F7F,
                0x00000000001F3F7F, 0x0000000000003F7F, 0x000000000000007F, 0x0000000000000000)
            },
            {
                MyCubeTopology.CornerSquareInverted, Bits(
                0x00FFFFFFFFFFFFFF, 0x0001FFFFFFFFFFFF, 0x000103FFFFFFFFFF, 0x00010307FFFFFFFF,
                0x000103070FFFFFFF, 0x000103070F1FFFFF, 0x000103070F1F3FFF, 0x000103070F1F3F7F)
            },
            {
                MyCubeTopology.HalfSlopedCorner, Bits(
                0x00030F3F7F7F7F7F, 0x0001071F3F3F3F3F, 0x0000030F1F1F1F1F, 0x000001070F0F0F0F,
                0x0000000307070707, 0x0000000103030303, 0x0000000001010101, 0x0000000000000000)
            },
            {
                MyCubeTopology.RaisedSlopedCorner, Bits(
                0x00030F3FFFFFFFFF, 0x0001071FFFFFFFFF, 0x0000030FFFFFFFFF, 0x00000107FFFFFFFF,
                0x00000003FFFFFFFF, 0x00000001FFFFFFFF, 0x00000000FFFFFFFF, 0x00000000FFFFFFFF)
            },
            {
                MyCubeTopology.SlopeTransition, Bits(
                0x00030F3FFFFFFFFF, 0x0000071F7FFFFFFF, 0x0000000F3FFFFFFF, 0x000000001F7FFFFF,
                0x00000000003FFFFF, 0x0000000000007FFF, 0x00000000000000FF, 0x0000000000000000)
            },
            {
                MyCubeTopology.SlopeTransitionBase, Bits(
                0xFFFFFFFFFFFFFFFF, 0x00FFFFFFFFFFFFFF, 0x003FFFFFFFFFFFFF, 0x00003FFFFFFFFFFF,
                0x00000F3FFFFFFFFF, 0x0000000F3FFFFFFF, 0x000000030F3FFFFF, 0x00000000030F3FFF)
            },
            {
                MyCubeTopology.SlopeTransitionBaseMirrored, Bits(
                0x00000000030F3FFF, 0x000000030F3FFFFF, 0x0000000F3FFFFFFF, 0x00000F3FFFFFFFFF,
                0x00003FFFFFFFFFFF, 0x003FFFFFFFFFFFFF, 0x00FFFFFFFFFFFFFF, 0xFFFFFFFFFFFFFFFF)
            },
            {
                MyCubeTopology.SlopeTransitionMirrored, Bits(
                0x0000000000000000, 0x00000000000000FF, 0x0000000000007FFF, 0x00000000003FFFFF,
                0x000000001F7FFFFF, 0x0000000F3FFFFFFF, 0x0000071F7FFFFFFF, 0x00030F3FFFFFFFFF)
            },
            {
                MyCubeTopology.SlopeTransitionTip, Bits(
                0x00000000FFFFFFFF, 0x0000000000FFFFFF, 0x00000000003FFFFF, 0x0000000000003FFF,
                0x0000000000000F3F, 0x000000000000000F, 0x0000000000000003, 0x0000000000000000)
            },
            {
                MyCubeTopology.SlopeTransitionTipMirrored, Bits(
                0x0000000000000000, 0x0000000000000003, 0x000000000000000F, 0x0000000000000F3F,
                0x0000000000003FFF, 0x00000000003FFFFF, 0x0000000000FFFFFF, 0x00000000FFFFFFFF)
            },
            {
                MyCubeTopology.SquareSlopedCornerBase, Bits(
                0x01071F7FFFFFFFFF, 0x00071F7FFFFFFFFF, 0x00071F7FFFFFFFFF, 0x00001F7FFFFFFFFF,
                0x00001F7FFFFFFFFF, 0x0000007FFFFFFFFF, 0x0000007FFFFFFFFF, 0x00000000FFFFFFFF)
            },
            {
                MyCubeTopology.SquareSlopedCornerTip, Bits(
                0x0000000001071F7F, 0x0000000000071F7F, 0x0000000000071F7F, 0x0000000000001F7F,
                0x0000000000001F7F, 0x000000000000007F, 0x000000000000007F, 0x0000000000000000)
            },
            {
                MyCubeTopology.SquareSlopedCornerTipInv, Bits(
                0x00000000FFFFFFFF, 0x0000000001FFFFFF, 0x0000000001FFFFFF, 0x000000000107FFFF,
                0x000000000107FFFF, 0x0000000001071FFF, 0x0000000001071FFF, 0x0000000001071F7F)
            },
        };

        // The quarter-cell points of each shape, its surface included, 5 a side indexed x + 5 (y + 5 z), worked out
        // from the same tile models.
        static readonly Dictionary<MyCubeTopology, ulong[]> Lattices = new Dictionary<MyCubeTopology, ulong[]>
        {
            { MyCubeTopology.Box, Bits(0xFFFFFFFFFFFFFFFF, 0x1FFFFFFFFFFFFFFF) },
            { MyCubeTopology.Slope, Bits(0xFFFC1FFFFFFFFFFF, 0x000001F0001FF801) },
            { MyCubeTopology.Corner, Bits(0x0C7010C73D0C73DF, 0x000001000010C001) },
            { MyCubeTopology.InvCorner, Bits(0xF79FFF79C7F79C61, 0x1FFFFFFFFFFF7FFF) },
            { MyCubeTopology.Slope2Base, Bits(0xFFFC1FFFFFFFFFFF, 0x0007FFF003FFF83F) },
            { MyCubeTopology.Slope2Tip, Bits(0x0FFC0007FE007FFF, 0x000001F00000F800) },
            { MyCubeTopology.Corner2Base, Bits(0x13FC013FFE13FFFF, 0x0000001000013800) },
            { MyCubeTopology.Corner2Tip, Bits(0x086000043000431C, 0x0000010000008000) },
            { MyCubeTopology.InvCorner2Base, Bits(0xFFBFFFFBCFFFFDE7, 0x1FFFFFFFFFFF7FFF) },
            { MyCubeTopology.InvCorner2Tip, Bits(0xF38FEF38C3F79C61, 0x1FFFDE7FFDE71FFE) },
            { MyCubeTopology.HalfBox, Bits(0xFFFFFFFFFFFFFFFF, 0x00000000000007FF) },
            { MyCubeTopology.HalfSlopeBox, Bits(0x007C0007FE007FFF, 0x0000000000000000) },
            { MyCubeTopology.HalfSlopeInverted, Bits(0xFFFCEFFFFE77FFFF, 0x077FFFF3BFFFF9DF) },
            { MyCubeTopology.HalfSlopeCorner, Bits(0x0040000000000000, 0x000431C00010C000) },
            { MyCubeTopology.HalfSlopeCornerInverted, Bits(0xFFFFDFFFFFCF7FFF, 0x1FFFFFFFFFFFFFFF) },
            { MyCubeTopology.SlopedCornerTip, Bits(0x009C000006000001, 0x00004FF000037800) },
            { MyCubeTopology.SlopedCornerBase, Bits(0xFFFFDFFFFFFFFFFF, 0x10E7FFFC7BFFFF3F) },
            { MyCubeTopology.SlopedCorner, Bits(0x7FFC037FFE13FFFF, 0x00004FF0006FF802) },
            { MyCubeTopology.HalfSlopedCornerBase, Bits(0x7FFC007FFE007FFF, 0x00004FF0006FF800) },
            { MyCubeTopology.HalfCorner, Bits(0x739C007BDE007FFF, 0x0000421000631800) },
            { MyCubeTopology.CornerSquare, Bits(0x77FC033BFE119DFF, 0x000001F0000FF800) },
            { MyCubeTopology.CornerSquareInverted, Bits(0xFFFC3FFFFFFFFFFF, 0x0119DFF08CFFF847) },
            { MyCubeTopology.HalfSlopedCorner, Bits(0x739C037BDE13FFFF, 0x0000421000631802) },
            { MyCubeTopology.RaisedSlopedCorner, Bits(0xFFFC03FFFE13FFFF, 0x0007FFF003FFF803) },
            { MyCubeTopology.SlopeTransition, Bits(0x7FFC037FFE13FFFF, 0x000001F0000FF800) },
            { MyCubeTopology.SlopeTransitionBase, Bits(0xFFFC1FFFFFFFFFFF, 0x00004FF000FFF80F) },
            { MyCubeTopology.SlopeTransitionBaseMirrored, Bits(0xFFFC003FFE0004FF, 0x1FFFFFF07FFFF80F) },
            { MyCubeTopology.SlopeTransitionMirrored, Bits(0x7FFC0003FE00001F, 0x013FFFF00DFFF800) },
            { MyCubeTopology.SlopeTransitionTip, Bits(0x03FC0007FE007FFF, 0x0000001000003800) },
            { MyCubeTopology.SlopeTransitionTipMirrored, Bits(0x03FC00000E000001, 0x0007FFF0001FF800) },
            { MyCubeTopology.SquareSlopedCornerBase, Bits(0xFFFC07FFFE13FFFF, 0x0007FFF003FFF80F) },
            { MyCubeTopology.SquareSlopedCornerTip, Bits(0x03FC0001FE0004FF, 0x000001F00000F800) },
            { MyCubeTopology.SquareSlopedCornerTipInv, Bits(0x1FFC000FFE007FFF, 0x00004FF00027F800) },
        };

        static readonly Dictionary<MyCubeTopology, List<ArmorPiece>> Turned =
            new Dictionary<MyCubeTopology, List<ArmorPiece>>();

        static readonly Dictionary<ulong, List<ArmorPiece>> Sets = new Dictionary<ulong, List<ArmorPiece>>();

        public static bool IsSupported(MyCubeTopology topology)
        {
            return Shapes.ContainsKey(topology);
        }

        /// <summary>
        /// Every piece the topologies make, each way they turn, a turn that fills the same samples as an earlier piece
        /// left out. In a fixed order, so the client and the server pick alike.
        /// </summary>
        public static List<ArmorPiece> Pieces(ICollection<MyCubeTopology> available)
        {
            ulong key = 0;
            foreach (MyCubeTopology topology in available)
                if (IsSupported(topology))
                    key |= 1UL << (int)topology;
            List<ArmorPiece> pieces;
            if (Sets.TryGetValue(key, out pieces))
                return pieces;

            pieces = new List<ArmorPiece>();
            foreach (MyCubeTopology topology in Order)
            {
                if ((key & (1UL << (int)topology)) == 0)
                    continue;
                foreach (ArmorPiece piece in TurnedPieces(topology))
                {
                    bool repeated = false;
                    foreach (ArmorPiece earlier in pieces)
                        if (SameFill(earlier.Fine, piece.Fine))
                        {
                            repeated = true;
                            break;
                        }
                    if (!repeated)
                        pieces.Add(piece);
                }
            }
            Sets[key] = pieces;
            return pieces;
        }

        // The samples sit evenly about the cell's middle, so a quarter turn moves each onto another exactly.
        static List<ArmorPiece> TurnedPieces(MyCubeTopology topology)
        {
            List<ArmorPiece> pieces;
            if (Turned.TryGetValue(topology, out pieces))
                return pieces;
            pieces = new List<ArmorPiece>();
            ulong[] shape = Shapes[topology];
            foreach (Base6Directions.Direction forward in Base6Directions.EnumDirections)
            foreach (Base6Directions.Direction up in Base6Directions.EnumDirections)
            {
                if (up == forward || up == Base6Directions.GetOppositeDirection(forward))
                    continue;
                var orientation = new MyBlockOrientation(forward, up);
                Matrix turn;
                orientation.GetMatrix(out turn);
                var fine = new ulong[FINE_WORDS];
                for (int i = 0; i < FINE * FINE * FINE; i++)
                {
                    if ((shape[i >> 6] & (1UL << (i & 63))) == 0)
                        continue;
                    var point = new Vector3(Centre(i % FINE), Centre(i / FINE % FINE), Centre(i / (FINE * FINE)));
                    Vector3 turned = Vector3.TransformNormal(point, turn);
                    int index = Sample(turned.X) + FINE * (Sample(turned.Y) + FINE * Sample(turned.Z));
                    fine[index >> 6] |= 1UL << (index & 63);
                }

                // The lattice points turn the same way, onto each other.
                ulong[] lattice = Lattices[topology];
                var turnedLattice = new bool[LATTICE * LATTICE * LATTICE];
                for (int i = 0; i < turnedLattice.Length; i++)
                {
                    if ((lattice[i >> 6] & (1UL << (i & 63))) == 0)
                        continue;
                    var point = new Vector3(i % LATTICE - 2, i / LATTICE % LATTICE - 2, i / (LATTICE * LATTICE) - 2);
                    Vector3 turned = Vector3.TransformNormal(point, turn);
                    int x = (int)System.Math.Round(turned.X) + 2, y = (int)System.Math.Round(turned.Y) + 2,
                        z = (int)System.Math.Round(turned.Z) + 2;
                    turnedLattice[x + LATTICE * (y + LATTICE * z)] = true;
                }
                uint points = 0;
                for (int z = 0; z < 3; z++)
                for (int y = 0; y < 3; y++)
                for (int x = 0; x < 3; x++)
                    if (turnedLattice[x * 2 + LATTICE * (y * 2 + LATTICE * z * 2)])
                        points |= 1u << (x + 3 * (y + 3 * z));
                pieces.Add(new ArmorPiece(topology, orientation, fine, points));
            }
            Turned[topology] = pieces;
            return pieces;
        }

        static float Centre(int sample)
        {
            return sample + 0.5f - FINE * 0.5f;
        }

        static int Sample(float centre)
        {
            return (int)System.Math.Round(centre - 0.5f + FINE * 0.5f);
        }

        static bool SameFill(ulong[] a, ulong[] b)
        {
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i])
                    return false;
            return true;
        }

        static ulong[] Bits(params ulong[] words)
        {
            return words;
        }
    }
}
