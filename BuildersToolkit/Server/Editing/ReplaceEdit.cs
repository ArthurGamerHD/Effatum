using System;
using System.Collections.Generic;
using BuildersToolkit.Common.Editing;
using BuildersToolkit.Common.Grids;
using BuildersToolkit.Server.Jobs;
using Sandbox.Common.ObjectBuilders;
using Sandbox.Definitions;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.ObjectBuilders;
using VRageMath;

namespace BuildersToolkit.Server.Editing
{
    /// <summary>
    /// Replace on the server: blocks become another block definition in place, keeping their orientation, paint and
    /// owner. A replacement of the same block type keeps the old block's settings too, only its subtype changing; one of
    /// another type keeps what both types have (name, on/off, and for rotors, hinges and pistons their top part, angle
    /// or extension, speed and limits).
    /// Adapted from the Block Replacer mod (Steam Workshop 2949996994), reused with its author's permission.
    /// </summary>
    public static class ReplaceEdit
    {
        const string LABEL = "Replace";

        /// <summary>What one block becomes; a colour or skin left out stays.</summary>
        public struct Change
        {
            public IMySlimBlock Block;
            public MyCubeBlockDefinition Definition;
            public Vector3? Color;
            public string Skin;
        }

        public static IEnumerable<JobStep> Run(JobContext context, IMyCubeGrid grid, Vector3I cell, ReplaceMode mode,
            MyCubeBlockDefinition replacement, long identity, bool useSymmetry)
        {
            var mirrors = new List<CellTransform>();
            GridSymmetry.GetMirrors(grid, useSymmetry, mirrors);
            var targets = new List<IMySlimBlock>(ReplaceSets.Find(grid, cell, mode, mirrors));
            targets.RemoveAll(block => block.BlockDefinition.Id == replacement.Id);
            if (targets.Count == 0)
            {
                context.Outcome = JobOutcome.Nothing("Nothing to replace here");
                yield break;
            }

            var changes = new List<Change>(targets.Count);
            foreach (var block in targets)
                changes.Add(new Change { Block = block, Definition = replacement });
            foreach (var step in Run(context, grid, LABEL, "Replaced ", changes, identity))
                yield return step;
        }

        /// <param name="label">What undo calls the edit.</param>
        /// <param name="done">The answer's verb, before the number of blocks.</param>
        public static IEnumerable<JobStep> Run(JobContext context, IMyCubeGrid grid, string label, string done,
            List<Change> changes, long identity)
        {
            if (PlacementEdit.CountBlocks(grid) <= 1)
            {
                context.Outcome = JobOutcome.Failed("Cannot replace the only block of a grid");
                yield break;
            }

            // Every replacement where its block was; one whose cells are taken by a block staying, or by another
            // replacement, is left out.
            var freed = new HashSet<IMySlimBlock>();
            foreach (Change change in changes)
                freed.Add(change.Block);
            var claimed = new HashSet<Vector3I>();
            var removed = new List<IMySlimBlock>(changes.Count);
            var builders = new List<MyObjectBuilder_CubeBlock>(changes.Count);
            var footprints = new List<BoundingBoxI>(changes.Count);
            var regions = new List<BoundingBoxI>(changes.Count);
            int skipped = 0;
            bool inPlace = true;
            foreach (Change change in changes)
            {
                IMySlimBlock block = change.Block;
                var builder = Build(change, identity);
                BoundingBoxI cells = builder != null
                    ? Footprint(builder.Min, builder.BlockOrientation, change.Definition)
                    : default(BoundingBoxI);
                if (builder == null || !Fits(grid, cells, freed, claimed))
                {
                    skipped++;
                    continue;
                }

                removed.Add(block);
                builders.Add(builder);
                regions.Add(new BoundingBoxI(block.Min, block.Max));
                footprints.Add(cells);
                if (cells.Max != block.Max)
                {
                    regions.Add(cells);
                    inPlace = false;
                }
                yield return JobStep.Next;
            }

            if (builders.Count == 0)
            {
                context.Outcome = JobOutcome.Failed("The replacement does not fit where the blocks are");
                yield break;
            }

            int shapes = JobLimits.EstimateShapes(grid);
            string tooBig;
            if (!JobLimits.FitsGrid(shapes, shapes - JobLimits.EstimateShapes(removed) +
                                            JobLimits.EstimateShapes(builders), out tooBig))
            {
                context.Outcome = JobOutcome.Failed(tooBig);
                yield break;
            }

            var support = new SupportCheck();
            foreach (var step in support.Run(context, grid, builders, removed, true))
                yield return step;
            if (support.Stops)
                yield break;
            KeepOriginals(grid, support, removed, builders, footprints);

            foreach (var step in context.History.Snapshot(grid, label,
                         (inPlace ? CellBoxes.Merge(regions) : regions).ToArray()))
                yield return step;
            yield return JobStep.InBackground(context.History.OffloadOld);

            // A batch of blocks goes in one split, and their replacements in the same step, with the other replaced
            // blocks they overlap: the plain removal PlacementEdit.Remove falls back to is tested for disconnected
            // parts after the frame, so no frame may end with a hole the replace is about to fill. The grid never
            // empties either, which would delete it.
            var clearing = new HashSet<IMySlimBlock>(removed);
            var batch = new List<IMySlimBlock>();
            int failed = 0;
            for (int start = 0; start < builders.Count; start += PlacementEdit.REMOVE_BATCH)
            {
                if (grid.Closed)
                    break;
                int end = Math.Min(builders.Count, start + PlacementEdit.REMOVE_BATCH);
                batch.Clear();
                for (int i = start; i < end; i++)
                {
                    if (clearing.Remove(removed[i]))
                        batch.Add(removed[i]);
                    CollectCells(grid, footprints[i], clearing, batch);
                }
                PlacementEdit.Remove(grid, batch, 0, batch.Count);
                for (int i = start; i < end; i++)
                    if (grid.Closed || GridSync.AddBlock(grid, builders[i]) == null)
                        failed++;
                yield return JobStep.Next;
            }

            if (failed > 0)
                context.Outcome = JobOutcome.DoneWithError(failed + " blocks could not be replaced: Ctrl+Z to undo");
            else if (skipped > 0)
                context.Outcome = JobOutcome.Done(done + builders.Count + " blocks; " + skipped +
                                                  " did not fit and were left");
            else
                context.Outcome = JobOutcome.Done(done + builders.Count + " blocks");
        }

        // The same type keeps the block's own builder (its settings), only the subtype changing; another type starts
        // from a new builder, keeping paint, skin and owner (from Block Replacer's ReplaceBlocksInGrid).
        static MyObjectBuilder_CubeBlock Build(Change change, long identity)
        {
            IMySlimBlock block = change.Block;
            MyCubeBlockDefinition replacement = change.Definition;
            MyObjectBuilder_CubeBlock old = GridBlocks.Capture(block);
            MyObjectBuilder_CubeBlock builder;
            if (block.BlockDefinition.Id.TypeId == replacement.Id.TypeId)
            {
                builder = old;
                builder.SubtypeName = replacement.Id.SubtypeName;
            }
            else
            {
                builder = MyObjectBuilderSerializer.CreateNewObject(replacement.Id) as MyObjectBuilder_CubeBlock;
                if (builder == null)
                    return null;
                builder.ColorMaskHSV = old.ColorMaskHSV;
                builder.SkinSubtypeId = old.SkinSubtypeId;
                builder.Owner = old.Owner != 0 ? old.Owner : identity;
                builder.BuiltBy = old.BuiltBy != 0 ? old.BuiltBy : identity;
                builder.ShareMode = old.ShareMode;
                CopyShared(old, builder);
            }

            if (change.Color.HasValue)
                builder.ColorMaskHSV = change.Color.Value;
            if (change.Skin != null)
                builder.SkinSubtypeId = change.Skin;
            builder.EntityId = 0;
            builder.Min = old.Min;
            builder.BlockOrientation = old.BlockOrientation;
            builder.IntegrityPercent = 1f;
            builder.BuildPercent = 1f;
            return builder;
        }

        // Rotor, advanced rotor and hinge are different types (the advanced stator derives from the stator), as are
        // the piston bases: the new base attaches to the old one's top part (TopBlockId, MyMechanicalConnectionBlockBase
        // .UpdateAttachState) at the same angle or extension, so the top does not jump, and keeps turning as it did.
        static void CopyShared(MyObjectBuilder_CubeBlock old, MyObjectBuilder_CubeBlock builder)
        {
            var oldTerminal = old as MyObjectBuilder_TerminalBlock;
            var terminal = builder as MyObjectBuilder_TerminalBlock;
            if (oldTerminal != null && terminal != null)
            {
                terminal.CustomName = oldTerminal.CustomName;
                terminal.ShowOnHUD = oldTerminal.ShowOnHUD;
                terminal.ShowInTerminal = oldTerminal.ShowInTerminal;
                terminal.ShowInToolbarConfig = oldTerminal.ShowInToolbarConfig;
                terminal.ShowInInventory = oldTerminal.ShowInInventory;
            }

            var oldFunctional = old as MyObjectBuilder_FunctionalBlock;
            var functional = builder as MyObjectBuilder_FunctionalBlock;
            if (oldFunctional != null && functional != null)
                functional.Enabled = oldFunctional.Enabled;

            var oldMechanical = old as MyObjectBuilder_MechanicalConnectionBlock;
            var mechanical = builder as MyObjectBuilder_MechanicalConnectionBlock;
            if (oldMechanical == null || mechanical == null)
                return;
            mechanical.TopBlockId = oldMechanical.TopBlockId;

            mechanical.ShareInertiaTensor = oldMechanical.ShareInertiaTensor;
            mechanical.SafetyDetach = oldMechanical.SafetyDetach;

            var oldStator = old as MyObjectBuilder_MotorStator;
            var stator = builder as MyObjectBuilder_MotorStator;
            if (oldStator != null && stator != null)
            {
                stator.Force = oldStator.Force;
                stator.Friction = oldStator.Friction;
                stator.TargetVelocity = oldStator.TargetVelocity;
                stator.MinAngle = oldStator.MinAngle;
                stator.MaxAngle = oldStator.MaxAngle;
                stator.CurrentAngle = oldStator.CurrentAngle;
                stator.LimitsActive = oldStator.LimitsActive;
                stator.DummyDisplacement = oldStator.DummyDisplacement;
                stator.RotorLock = oldStator.RotorLock;
                stator.Torque = oldStator.Torque;
                stator.BrakingTorque = oldStator.BrakingTorque;
            }

            var oldPiston = old as MyObjectBuilder_PistonBase;
            var piston = builder as MyObjectBuilder_PistonBase;
            if (oldPiston != null && piston != null)
            {
                piston.Velocity = oldPiston.Velocity;
                piston.MaxLimit = oldPiston.MaxLimit;
                piston.MinLimit = oldPiston.MinLimit;
                piston.Reverse = oldPiston.Reverse;
                piston.CurrentPosition = oldPiston.CurrentPosition;
                piston.MaxImpulseAxis = oldPiston.MaxImpulseAxis;
                piston.MaxImpulseNonAxis = oldPiston.MaxImpulseNonAxis;
            }
        }

        // A replacement left out leaves its block standing, so one that would need that block's cells is left out too.
        static void KeepOriginals(IMyCubeGrid grid, SupportCheck support, List<IMySlimBlock> removed,
            List<MyObjectBuilder_CubeBlock> builders, List<BoundingBoxI> footprints)
        {
            var staying = new HashSet<IMySlimBlock>();
            for (int i = 0; i < builders.Count; i++)
                if (support.LeavesOut(builders[i]))
                    staying.Add(removed[i]);
            var there = new HashSet<IMySlimBlock>();
            for (int before = -1; before != staying.Count;)
            {
                before = staying.Count;
                for (int i = builders.Count - 1; i >= 0; i--)
                {
                    there.Clear();
                    GridBlocks.GetObstacles(grid, footprints[i].Min, footprints[i].Max, null, there);
                    if (!staying.Contains(removed[i]) && !there.Overlaps(staying))
                        continue;
                    staying.Add(removed[i]);
                    removed.RemoveAt(i);
                    builders.RemoveAt(i);
                    footprints.RemoveAt(i);
                }
            }
        }

        // The cells a block of the definition takes at min, as the game lays it out (MySlimBlock.ComputeMax).
        static BoundingBoxI Footprint(Vector3I min, SerializableBlockOrientation orientation,
            MyCubeBlockDefinition definition)
        {
            return new BoundingBoxI(min,
                BlockFootprint.Max(min, new MyBlockOrientation(orientation.Forward, orientation.Up), definition));
        }

        static void CollectCells(IMyCubeGrid grid, BoundingBoxI cells, HashSet<IMySlimBlock> clearing,
                                 List<IMySlimBlock> batch)
        {
            for (int x = cells.Min.X; x <= cells.Max.X; x++)
            for (int y = cells.Min.Y; y <= cells.Max.Y; y++)
            for (int z = cells.Min.Z; z <= cells.Max.Z; z++)
            {
                IMySlimBlock block = grid.GetCubeBlock(new Vector3I(x, y, z));
                if (block != null && clearing.Remove(block))
                    batch.Add(block);
            }
        }

        static bool Fits(IMyCubeGrid grid, BoundingBoxI cells, HashSet<IMySlimBlock> freed, HashSet<Vector3I> claimed)
        {
            for (int x = cells.Min.X; x <= cells.Max.X; x++)
            for (int y = cells.Min.Y; y <= cells.Max.Y; y++)
            for (int z = cells.Min.Z; z <= cells.Max.Z; z++)
            {
                var c = new Vector3I(x, y, z);
                if (claimed.Contains(c))
                    return false;
                IMySlimBlock there = grid.GetCubeBlock(c);
                if (there != null && !freed.Contains(there))
                    return false;
            }

            for (int x = cells.Min.X; x <= cells.Max.X; x++)
            for (int y = cells.Min.Y; y <= cells.Max.Y; y++)
            for (int z = cells.Min.Z; z <= cells.Max.Z; z++)
                claimed.Add(new Vector3I(x, y, z));
            return true;
        }
    }
}
