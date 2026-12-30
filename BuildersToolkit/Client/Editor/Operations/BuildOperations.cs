using System;
using System.Collections.Generic;
using BuildersToolkit.Client.Editor.ToolSettings;
using BuildersToolkit.Common.Editing;
using BuildersToolkit.Common.Networking;
using Sandbox.Definitions;
using Sandbox.ModAPI;
using VRage.Game;

namespace BuildersToolkit.Client.Editor.Operations
{
    [ToolSettings]
    sealed partial class FillOperation : IEditorOperation
    {
        [Choice("Cells", Items = new[] { "Everything", "Outline", "Walls", "Top", "Bottom" },
            Tooltip = "Which of the selection's cells are filled, up being the grid's own")]
        public FillMode Mode { get; set; }

        [Toggle("Keep Existing", Tooltip = "Cells already taken stay as they are; otherwise their blocks are replaced")]
        public bool KeepExisting { get; set; } = true;

        public string Name => "Fill";
        public string ApplyText => "Fill";
        public IToolSettings Settings => this;

        public void Refresh(OperationContext context)
        {
        }

        public void Apply(OperationContext context)
        {
            var job = new RegionBuildJobPacket
            {
                Operation = (int)RegionBuild.Fill, FillMode = (int)Mode, KeepExisting = KeepExisting
            };
            if (!context.UseFill(job))
                return;
            context.Blocks.Refresh();
            long cells = Mode == FillMode.All || context.Blocks.Cells > EditLimits.MAX_BLOCKS
                ? context.Blocks.Cells
                : context.CountCells(Mode);
            if (KeepExisting)
                cells = Math.Min(cells, context.Blocks.EmptyCells);
            context.Send(job, cells);
        }
    }

    [ToolSettings]
    sealed partial class ReplaceOperation : IEditorOperation
    {
        IReadOnlyList<MyCubeBlockDefinition> _from = new MyCubeBlockDefinition[0];
        IReadOnlyList<MyCubeBlockDefinition> _to = new MyCubeBlockDefinition[0];
        List<MyCubeBlockDefinition> _menu;
        MyCubeSize _menuSize;
        int _shownVersion = -1;
        SelectionBlocks _shownBlocks;
        MyCubeBlockDefinition _listedFor;

        [Block("From", BlocksFrom = nameof(_from), Tooltip = "The blocks of the selection to replace")]
        public MyCubeBlockDefinition From { get; set; }

        [Block("To", BlocksFrom = nameof(_to), Tooltip = "What they become: a block of the same size")]
        public MyCubeBlockDefinition To { get; set; }

        public string Name => "Replace";
        public string ApplyText => "Replace";
        public IToolSettings Settings => this;

        public void Refresh(OperationContext context)
        {
            SelectionBlocks blocks = context.Blocks;
            if (_shownBlocks != blocks || _shownVersion != blocks.Version)
            {
                _shownBlocks = blocks;
                _shownVersion = blocks.Version;
                if (_menu == null || _menuSize != context.Grid.GridSizeEnum)
                {
                    _menuSize = context.Grid.GridSizeEnum;
                    _menu = BlockMenu.List(_menuSize);
                }
                ListFrom(blocks.Kinds);
            }
            if (From == _listedFor)
                return;
            _listedFor = From;
            ListTo();
        }

        void ListFrom(List<SelectionBlocks.Kind> kinds)
        {
            var left = new HashSet<MyCubeBlockDefinition>();
            foreach (SelectionBlocks.Kind kind in kinds)
                left.Add(kind.Definition);
            var from = new List<MyCubeBlockDefinition>(kinds.Count);
            foreach (MyCubeBlockDefinition block in _menu)
                if (left.Remove(block))
                    from.Add(block);
            // Blocks that can no longer be built are not in the menu.
            from.AddRange(left);
            if (!SameBlocks(from, _from))
                _from = from;
            if (From == null || !from.Contains(From))
                From = kinds.Count > 0 ? kinds[0].Definition : null;
        }

        static bool SameBlocks(List<MyCubeBlockDefinition> a, IReadOnlyList<MyCubeBlockDefinition> b)
        {
            if (a.Count != b.Count)
                return false;
            for (int i = 0; i < a.Count; i++)
                if (a[i] != b[i])
                    return false;
            return true;
        }

        // The block chosen before stays if it fits; otherwise the one most alike is.
        void ListTo()
        {
            var to = new List<MyCubeBlockDefinition>();
            MyCubeBlockDefinition chosen = null, alike = null;
            if (From != null)
            {
                ulong player = MyAPIGateway.Multiplayer.MyId;
                foreach (MyCubeBlockDefinition block in _menu)
                {
                    if (block == From || block.Size != From.Size || !MyAPIGateway.DLC.HasDefinitionDLC(block, player))
                        continue;
                    to.Add(block);
                    if (block == To)
                        chosen = block;
                    if (alike == null || Likeness(block, From) > Likeness(alike, From))
                        alike = block;
                }
            }
            _to = to;
            To = chosen ?? alike;
        }

        static int Likeness(MyCubeBlockDefinition block, MyCubeBlockDefinition from)
        {
            int likeness = 0;
            if (block.CubeDefinition != null && from.CubeDefinition != null)
                likeness += block.CubeDefinition.CubeTopology == from.CubeDefinition.CubeTopology ? 8 : 2;
            if (block.BlockVariantsGroup != null && block.BlockVariantsGroup == from.BlockVariantsGroup)
                likeness += 4;
            if (block.Id.TypeId == from.Id.TypeId)
                likeness += 1;
            return likeness;
        }

        public void Apply(OperationContext context)
        {
            if (From == null || To == null)
                return;
            context.Send(new RegionBuildJobPacket
            {
                Operation = (int)RegionBuild.Replace,
                FromTypeId = From.Id.TypeId.ToString(), FromSubtypeId = From.Id.SubtypeName,
                TypeId = To.Id.TypeId.ToString(), SubtypeId = To.Id.SubtypeName
            }, context.Blocks.Count);
        }
    }

    // Axiom's Type Replace.
    [ToolSettings]
    sealed partial class ConvertArmorOperation : IEditorOperation
    {
        [Choice("Into", Items = new[] { "Heavy Armor", "Light Armor" }, Tooltip = "Slopes, corners and panels keep their shape")]
        public int Into { get; set; }

        public string Name => "Convert Armor";
        public string ApplyText => "Convert";
        public IToolSettings Settings => this;

        public void Refresh(OperationContext context)
        {
        }

        public void Apply(OperationContext context)
        {
            context.Send(new RegionBuildJobPacket { Operation = (int)RegionBuild.ConvertArmor, ToHeavy = Into == 0 },
                context.Blocks.Count);
        }
    }

    [ToolSettings]
    sealed partial class HollowOperation : IEditorOperation
    {
        [Number("Wall thickness", Minimum = 1, Maximum = RegionCells.MAX_WALL, Tooltip = "How many blocks deep stay, counted from every open side")]
        public int Wall { get; set; } = 1;

        [Toggle("Armor only", Tooltip = "Machines and other blocks inside stay, with the armor around them")]
        public bool ArmorOnly { get; set; } = true;

        public string Name => "Hollow";
        public string ApplyText => "Hollow";
        public IToolSettings Settings => this;

        public void Refresh(OperationContext context)
        {
        }

        public void Apply(OperationContext context)
        {
            context.Send(new RegionBuildJobPacket
            {
                Operation = (int)RegionBuild.Hollow, Width = Math.Max(1, Math.Min(RegionCells.MAX_WALL, Wall)),
                ArmorOnly = ArmorOnly
            }, context.Blocks.Count);
        }
    }

    [ToolSettings]
    sealed partial class FillGapsOperation : IEditorOperation
    {
        [Number("Widest gap", Minimum = 1, Maximum = RegionCells.MAX_GAP, Tooltip = "Gaps up to this many blocks across are filled")]
        public int Width { get; set; } = 1;

        public string Name => "Fill Gaps";
        public string ApplyText => "Fill Gaps";
        public IToolSettings Settings => this;

        public void Refresh(OperationContext context)
        {
        }

        public void Apply(OperationContext context)
        {
            var job = new RegionBuildJobPacket
            {
                Operation = (int)RegionBuild.FillGaps, Width = Math.Max(1, Math.Min(RegionCells.MAX_GAP, Width))
            };
            if (context.UseFill(job))
                context.Send(job, 0);
        }
    }
}
