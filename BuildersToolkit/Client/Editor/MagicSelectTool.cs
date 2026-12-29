using System.Collections.Generic;
using BuildersToolkit.Client.Editor.ToolSettings;
using BuildersToolkit.Client.Helpers;
using BuildersToolkit.Client.Hud;
using BuildersToolkit.Client.Keybinding;
using BuildersToolkit.Client.Tools;
using Sandbox.Definitions;
using VRage.Game.ModAPI;
using VRageMath;

namespace BuildersToolkit.Client.Editor
{
    /// <summary>How Magic Select tells which blocks are like the one clicked.</summary>
    enum MagicCompare
    {
        Block,
        Variants,
        Type,
        Category,
        Color,
        Skin,
        ArmorOnly,
        Any
    }

    /// <summary>
    /// Magic Select (Axiom's): a click on a block of the context grid selects the blocks joined to it that are like it
    /// (<see cref="MagicSelectSettings"/>), spreading from block to block, and joins them to the selection by its mode.
    /// </summary>
    sealed class MagicSelectTool : IEditorTool
    {
        const float HOVER_ALPHA = 0.2f;

        // The block categories of the G menu that sort blocks by use; armor has a section of its own.
        const string USE_CATEGORY = "Section1_Position3_";
        const string ARMOR_CATEGORY = "Section1_Position2_Armorblocks";

        static Dictionary<string, string> _categories;

        readonly IMyCubeGrid _grid;
        readonly EditorSelection _selection;
        readonly MagicSelectSettings _settings = new MagicSelectSettings();
        // The selection's confirm count after a click that reached the limit.
        int _limitedConfirm = -1;
        readonly HashSet<IMySlimBlock> _found = new HashSet<IMySlimBlock>();
        readonly Queue<IMySlimBlock> _open = new Queue<IMySlimBlock>();
        readonly List<Vector3I> _steps = new List<Vector3I>();

        public MagicSelectTool(IMyCubeGrid grid, EditorSelection selection, SelectionSettings selectionSettings)
        {
            _grid = grid;
            _selection = selection;
            Settings = new IToolSettings[] { _settings, selectionSettings };
        }

        public const string NAME = "Magic Select";

        public const string ICON = "BuildersToolkit_MagicSelect";

        public const string DESCRIPTION =
            "Selects the blocks joined to the one clicked that are like it: the same block, its variants, type, " +
            "category, colour or skin, any armor, or the whole grid. Range lets the search jump gaps; Surface Only " +
            "keeps to blocks with an open face. Joins them to the selection by the mode.";

        public string Name => NAME;

        public string Icon => ICON;

        public string Description => DESCRIPTION;

        public IReadOnlyList<IToolSettings> Settings { get; }

        public string Status
        {
            get
            {
                if (_selection.IsEmpty)
                    return "Click a block to select the blocks like it";
                return _selection.HasConfirmed && _selection.ConfirmCount == _limitedConfirm
                    ? _selection.Status + ", stopped at the limit"
                    : _selection.Status;
            }
        }

        public void HandleInput(EditorAim aim, bool free)
        {
            if (!free || !Keybinds.Editor.UseTool.IsNewPressed() || aim.AnyBlock == null || aim.AnyBlock.CubeGrid != _grid)
                return;
            var region = new CellSet();
            int count = Select(aim.AnyBlock, region);
            if (count == 0)
            {
                FailureToast.Show("No block there is like the one clicked");
                return;
            }
            _selection.Apply(region);
            _limitedConfirm = count >= _settings.Limit ? _selection.ConfirmCount : -1;
            AudioHelper.Play(AudioHelper.HudClick);
        }

        // Spreads from the start by the steps the settings allow, to blocks like it, up to the limit.
        int Select(IMySlimBlock start, CellSet region)
        {
            _found.Clear();
            _open.Clear();
            Steps(_steps);
            if (!Accepts(start, start))
                return 0;
            _found.Add(start);
            _open.Enqueue(start);
            int limit = _settings.Limit;
            while (_open.Count > 0 && _found.Count < limit)
            {
                IMySlimBlock block = _open.Dequeue();
                Vector3I min = block.Min, max = block.Max;
                for (int x = min.X; x <= max.X && _found.Count < limit; x++)
                for (int y = min.Y; y <= max.Y && _found.Count < limit; y++)
                for (int z = min.Z; z <= max.Z && _found.Count < limit; z++)
                    foreach (Vector3I step in _steps)
                    {
                        IMySlimBlock next = _grid.GetCubeBlock(new Vector3I(x, y, z) + step);
                        if (next == null || _found.Contains(next) || !Accepts(start, next))
                            continue;
                        _found.Add(next);
                        _open.Enqueue(next);
                        if (_found.Count >= limit)
                            break;
                    }
            }
            foreach (IMySlimBlock block in _found)
                region.AddDisjoint(new BoundingBoxI(block.Min, block.Max));
            int count = _found.Count;
            _found.Clear();
            _open.Clear();
            return count;
        }

        // Offsets to the cells searched around each cell: along the axes only, or every way with Corners, out to
        // Range; Up, Down and Horizontal (by the grid's axes) keep the ways allowed.
        void Steps(List<Vector3I> steps)
        {
            steps.Clear();
            int range = _settings.Range;
            for (int x = -range; x <= range; x++)
            for (int y = -range; y <= range; y++)
            for (int z = -range; z <= range; z++)
            {
                int axes = (x != 0 ? 1 : 0) + (y != 0 ? 1 : 0) + (z != 0 ? 1 : 0);
                if (axes == 0 || (axes > 1 && !_settings.Corners))
                    continue;
                if ((y > 0 && !_settings.Up) || (y < 0 && !_settings.Down) || ((x != 0 || z != 0) && !_settings.Horizontal))
                    continue;
                steps.Add(new Vector3I(x, y, z));
            }
        }

        bool Accepts(IMySlimBlock start, IMySlimBlock block)
        {
            if (_settings.SurfaceOnly && !IsOnSurface(block))
                return false;
            var a = (MyCubeBlockDefinition)start.BlockDefinition;
            var b = (MyCubeBlockDefinition)block.BlockDefinition;
            switch (_settings.Compare)
            {
                case MagicCompare.Block:
                    return a.Id == b.Id;
                case MagicCompare.Variants:
                    return a.BlockVariantsGroup != null ? a.BlockVariantsGroup == b.BlockVariantsGroup : a.Id == b.Id;
                case MagicCompare.Type:
                    return a.Id.TypeId == b.Id.TypeId;
                case MagicCompare.Category:
                    return Category(a) == Category(b);
                case MagicCompare.Color:
                    return Vector3.DistanceSquared(start.ColorMaskHSV, block.ColorMaskHSV) < 1e-6f;
                case MagicCompare.Skin:
                    return start.SkinSubtypeId == block.SkinSubtypeId;
                case MagicCompare.ArmorOnly:
                    return b.CubeDefinition != null && block.FatBlock == null;
                default:
                    return true;
            }
        }

        // A face of the block is open: no block in the cell beside it.
        bool IsOnSurface(IMySlimBlock block)
        {
            Vector3I min = block.Min, max = block.Max;
            for (int x = min.X; x <= max.X; x++)
            for (int y = min.Y; y <= max.Y; y++)
            for (int z = min.Z; z <= max.Z; z++)
            {
                var cell = new Vector3I(x, y, z);
                for (int i = 0; i < 6; i++)
                {
                    Vector3I side = cell + Base6Directions.IntDirections[i];
                    if (side.X >= min.X && side.X <= max.X && side.Y >= min.Y && side.Y <= max.Y && side.Z >= min.Z &&
                        side.Z <= max.Z)
                        continue;
                    if (_grid.GetCubeBlock(side) == null)
                        return true;
                }
            }
            return false;
        }

        static string Category(MyCubeBlockDefinition definition)
        {
            if (_categories == null)
            {
                _categories = new Dictionary<string, string>();
                foreach (MyGuiBlockCategoryDefinition category in MyDefinitionManager.Static.GetCategories().Values)
                {
                    if (category.Name != ARMOR_CATEGORY && !category.Name.StartsWith(USE_CATEGORY))
                        continue;
                    foreach (string id in category.ItemIds)
                        if (!_categories.ContainsKey(id))
                            _categories[id] = category.Name;
                }
            }
            string name;
            string key = definition.Id.TypeId.ToString().Replace("MyObjectBuilder_", "") + "/" + definition.Id.SubtypeName;
            return _categories.TryGetValue(key, out name) ? name : key;
        }

        /// <summary>Forgets the block categories, read from the definitions once per session.</summary>
        public static void Unload()
        {
            _categories = null;
        }

        public void Draw(EditorAim aim)
        {
            if (aim.AnyBlock != null && aim.AnyBlock.CubeGrid == _grid)
                SelectionContext.DrawRegion(_grid, aim.AnyBlock.Min, aim.AnyBlock.Max, Color.White, HOVER_ALPHA, 0.02);
        }

        public bool Confirm()
        {
            return false;
        }

        public void Cancel()
        {
        }
    }
}
