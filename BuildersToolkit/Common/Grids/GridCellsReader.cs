using System.Collections.Generic;
using BuildersToolkit.Common.Editing;
using Sandbox.Definitions;
using VRage.Game;
using VRage.Game.ModAPI;
using VRageMath;

namespace BuildersToolkit.Common.Grids
{
    /// <summary>Takes <see cref="GridCells"/> and <see cref="ShapedCells"/> from a grid, on the main thread.</summary>
    public static class GridCellsReader
    {
        public static GridCells Read(IMyCubeGrid grid, BoundingBoxI box)
        {
            var cells = new GridCells(box);
            var blocks = new List<IMySlimBlock>();
            grid.GetBlocks(blocks);
            foreach (IMySlimBlock block in blocks)
            {
                Vector3I min = Vector3I.Max(block.Min, box.Min), max = Vector3I.Min(block.Max, box.Max);
                if (min.X > max.X || min.Y > max.Y || min.Z > max.Z)
                    continue;
                var definition = (MyCubeBlockDefinition)block.BlockDefinition;
                bool armor = IsArmor(block);
                for (int x = min.X; x <= max.X; x++)
                for (int y = min.Y; y <= max.Y; y++)
                for (int z = min.Z; z <= max.Z; z++)
                {
                    var cell = new Vector3I(x, y, z);
                    cells.Set(cell, armor, SealedSides(block, definition, cell));
                }
            }
            return cells;
        }

        public static ShapedCells ReadShapes(IMyCubeGrid grid, BoundingBoxI box)
        {
            var cells = new ShapedCells(box);
            var blocks = new List<IMySlimBlock>();
            grid.GetBlocks(blocks);
            foreach (IMySlimBlock block in blocks)
            {
                var definition = (MyCubeBlockDefinition)block.BlockDefinition;
                bool armor = IsArmor(block);
                if (armor && block.Min == block.Max)
                {
                    ArmorPiece piece = ArmorShapes.Piece(Flat(definition.CubeDefinition.CubeTopology), block.Orientation);
                    if (piece != null)
                    {
                        cells.Set(block.Min, piece);
                        continue;
                    }
                }
                Vector3I min = Vector3I.Max(block.Min, box.Min), max = Vector3I.Min(block.Max, box.Max);
                for (int x = min.X; x <= max.X; x++)
                for (int y = min.Y; y <= max.Y; y++)
                for (int z = min.Z; z <= max.Z; z++)
                {
                    var cell = new Vector3I(x, y, z);
                    cells.SetWhole(cell, SealedSides(block, definition, cell) != GridCells.ALL_SIDES);
                }
            }
            return cells;
        }

        // Round armor turns the way its flat likeness does.
        static MyCubeTopology Flat(MyCubeTopology topology)
        {
            switch (topology)
            {
                case MyCubeTopology.RoundSlope:
                    return MyCubeTopology.Slope;
                case MyCubeTopology.RoundCorner:
                    return MyCubeTopology.Corner;
                case MyCubeTopology.RoundInvCorner:
                    return MyCubeTopology.InvCorner;
                default:
                    return topology;
            }
        }

        public static bool IsArmor(IMySlimBlock block)
        {
            return block.FatBlock == null && ((MyCubeBlockDefinition)block.BlockDefinition).CubeDefinition != null;
        }

        // As the game's gas system reads the definition (MyGridGasSystem.IsAirtightBlock), but a door never seals: open
        // or closed, a room behind one can be reached.
        static int SealedSides(IMySlimBlock block, MyCubeBlockDefinition definition, Vector3I cell)
        {
            if (block.BuildLevelRatio < 1f || definition.IsAirTight == false)
                return 0;
            if (definition.IsAirTight == true)
                return GridCells.ALL_SIDES;
            if (definition.IsCubePressurized == null)
                return 0;
            Matrix toLocal;
            block.Orientation.GetMatrix(out toLocal);
            toLocal = Matrix.Transpose(toLocal);
            Vector3 offset = Vector3.Transform((Vector3)(cell - block.Position), toLocal);
            Vector3I local = Vector3I.Round(offset + (Vector3)definition.Center);
            Dictionary<Vector3I, MyCubeBlockDefinition.MyCubePressurizationMark> marks;
            if (!definition.IsCubePressurized.TryGetValue(local, out marks))
                return 0;
            int sides = 0;
            for (int i = 0; i < 6; i++)
            {
                Vector3I side = Vector3I.Round(Vector3.Transform((Vector3)Base6Directions.IntDirections[i], toLocal));
                MyCubeBlockDefinition.MyCubePressurizationMark mark;
                if (marks.TryGetValue(side, out mark) &&
                    mark == MyCubeBlockDefinition.MyCubePressurizationMark.PressurizedAlways)
                    sides |= 1 << i;
            }
            return sides;
        }
    }
}
