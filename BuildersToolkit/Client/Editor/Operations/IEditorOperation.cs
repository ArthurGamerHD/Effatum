using System.Collections.Generic;
using System;
using BuildersToolkit.Client.Editing;
using BuildersToolkit.Client.Networking;
using BuildersToolkit.Client.Hud;
using BuildersToolkit.Client.Editor.ToolSettings;
using BuildersToolkit.Common.Editing;
using BuildersToolkit.Common.Grids;
using BuildersToolkit.Common.Networking;
using VRage;
using VRage.Game.ModAPI;
using VRageMath;

namespace BuildersToolkit.Client.Editor.Operations
{
    interface IEditorOperation
    {
        string Name { get; }

        // Null for one that changes nothing.
        string ApplyText { get; }

        IToolSettings Settings { get; }

        // Each frame while shown, before the settings' own refresh.
        void Refresh(OperationContext context);

        void Apply(OperationContext context);
    }

    sealed class OperationContext
    {
        readonly EditorSelection _selection;

        public OperationContext(IMyCubeGrid grid, EditorSelection selection, EditorFill fill, SelectionBlocks blocks)
        {
            Grid = grid;
            Fill = fill;
            Blocks = blocks;
            _selection = selection;
        }

        public IMyCubeGrid Grid { get; }

        public EditorFill Fill { get; }

        public SelectionBlocks Blocks { get; }

        public void Send(RegionBuildJobPacket job, long blocks)
        {
            if (Prepare(job))
                Ask(blocks, () => JobClient.Send(job));
        }

        public void Send(RegionPaintJobPacket job)
        {
            SelectionBlocks counted = Blocks;
            if (Prepare(job))
                Ask(counted.Count, () => JobClient.Send(job, result =>
                {
                    counted.Invalidate();
                    if (result.Success)
                        _selection.ShowPaint();
                }));
        }

        /// <summary>The block, skin and colour of the Fill window; false when there is no block to fill with.</summary>
        public bool UseFill(RegionBuildJobPacket job)
        {
            if (Fill.Block == null)
            {
                FailureToast.Show("Pick a block in the Fill window first");
                return false;
            }
            job.TypeId = Fill.Block.Id.TypeId.ToString();
            job.SubtypeId = Fill.Block.Id.SubtypeName;
            job.ColorMaskHsv = Fill.ColorMaskHsv;
            job.SkinSubtypeId = Fill.Skin.String;
            return true;
        }

        // What a gradient or picture is laid in, as the server has it.
        public BoundingBoxI Bounds(bool acrossGrid)
        {
            return acrossGrid
                ? new BoundingBoxI(Grid.Min, Grid.Max)
                : CellBoxes.Bounds(new List<BoundingBoxI>(_selection.ConfirmedRegions));
        }

        public int CountCells(FillMode mode)
        {
            return RegionCells.Fill(_selection.ConfirmedRegions, mode).Count;
        }

        // A selection by Magic Select is a box per block: joined, far more fit in one job.
        bool Prepare(IRegionJobPacket job)
        {
            List<BoundingBoxI> regions = CellBoxes.Merge(_selection.ConfirmedRegions);
            var mirrors = new List<CellTransform>();
            LocalSymmetry.GetMirrors(Grid, mirrors);
            if (regions.Count > RegionLimits.MAX_REGIONS)
            {
                FailureToast.Show("The selection is in too many pieces: use Box Select, or fewer blocks at once");
                return false;
            }
            if (!RegionBlocks.FitsMirrored(regions, mirrors))
            {
                FailureToast.Show("The selection is too large for one operation");
                return false;
            }
            job.GridId = Grid.EntityId;
            job.UseSymmetry = LocalSymmetry.IsOn;
            foreach (BoundingBoxI region in regions)
            {
                job.RegionMins.Add(new SerializableVector3I(region.Min.X, region.Min.Y, region.Min.Z));
                job.RegionMaxes.Add(new SerializableVector3I(region.Max.X, region.Max.Y, region.Max.Z));
            }
            return true;
        }

        void Ask(long blocks, Action send)
        {
            var mirrors = new List<CellTransform>();
            LocalSymmetry.GetMirrors(Grid, mirrors);
            blocks *= mirrors.Count + 1;
            if (blocks > EditLimits.MAX_BLOCKS)
            {
                FailureToast.Show("That is up to " + blocks + " blocks, more than " + EditLimits.MAX_BLOCKS + " at once");
                return;
            }
            EditorConfirm.AskForLarge((int)blocks, send);
        }
    }
}
