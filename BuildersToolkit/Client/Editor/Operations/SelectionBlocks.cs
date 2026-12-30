using System;
using System.Collections.Generic;
using BuildersToolkit.Common.Editing;
using BuildersToolkit.Common.Grids;
using Sandbox.Definitions;
using VRage.Game;
using VRage.Game.ModAPI;
using VRageMath;

namespace BuildersToolkit.Client.Editor.Operations
{
    sealed class SelectionBlocks : IDisposable
    {
        const int WAIT_FRAMES = 20;
        // Colours are told apart to this many parts of their range, as finely as the game sends them.
        const float COLOR_PARTS = 1000f;

        public struct Kind
        {
            public MyCubeBlockDefinition Definition;
            public int Count;
        }

        public struct Paint
        {
            public Vector3 ColorMaskHsv;
            public int Count;
        }

        readonly IMyCubeGrid _grid;
        readonly EditorSelection _selection;
        int _countedVersion = -1;
        int _wait;
        bool _dirty = true;

        public SelectionBlocks(IMyCubeGrid grid, EditorSelection selection)
        {
            _grid = grid;
            _selection = selection;
            grid.OnBlockAdded += OnBlockChanged;
            grid.OnBlockRemoved += OnBlockChanged;
        }

        /// <summary>Goes up when the lists were made again.</summary>
        public int Version { get; private set; }

        public List<Kind> Kinds { get; private set; } = new List<Kind>();

        public List<Paint> Paints { get; private set; } = new List<Paint>();

        public int Count { get; private set; }

        public int Pcu { get; private set; }

        public float Mass { get; private set; }

        public long Cells { get; private set; }

        public long EmptyCells { get; private set; }

        /// <summary>The blocks were painted, which the grid does not tell.</summary>
        public void Invalidate()
        {
            _dirty = true;
        }

        /// <summary>Each frame the lists are used.</summary>
        public void Refresh()
        {
            if (_wait > 0)
                _wait--;
            if (_countedVersion == _selection.Version && (!_dirty || _wait > 0))
                return;
            _countedVersion = _selection.Version;
            _dirty = false;
            _wait = WAIT_FRAMES;
            CountBlocks();
            Version++;
        }

        void CountBlocks()
        {
            var kinds = new Dictionary<MyCubeBlockDefinition, int>();
            var paints = new Dictionary<Vector3I, Paint>(Vector3I.Comparer);
            Count = 0;
            Pcu = 0;
            Mass = 0f;
            Cells = 0;
            EmptyCells = 0;
            if (_selection.HasConfirmed && CellBoxes.Volume(CellBoxes.Bounds(_selection.ConfirmedRegions)) <=
                RegionLimits.MAX_BOUNDS)
            {
                var mask = new CellMask(_selection.ConfirmedRegions);
                Cells = CellBoxes.Volume(_selection.ConfirmedRegions);
                EmptyCells = Cells;
                foreach (IMySlimBlock block in RegionBlocks.In(_grid, mask))
                {
                    var definition = (MyCubeBlockDefinition)block.BlockDefinition;
                    int count;
                    kinds.TryGetValue(definition, out count);
                    kinds[definition] = count + 1;
                    Vector3 color = block.ColorMaskHSV;
                    Vector3I key = Vector3I.Round(color * COLOR_PARTS);
                    Paint paint;
                    if (!paints.TryGetValue(key, out paint))
                        paint.ColorMaskHsv = color;
                    paint.Count++;
                    paints[key] = paint;
                    Count++;
                    Pcu += definition.PCU;
                    Mass += block.Mass;
                    foreach (Vector3I cell in RegionBlocks.Cells(block))
                        if (mask.Contains(cell))
                            EmptyCells--;
                }
            }

            Kinds = new List<Kind>(kinds.Count);
            foreach (KeyValuePair<MyCubeBlockDefinition, int> pair in kinds)
                Kinds.Add(new Kind { Definition = pair.Key, Count = pair.Value });
            Kinds.Sort((a, b) => a.Count != b.Count
                ? b.Count.CompareTo(a.Count)
                : string.CompareOrdinal(a.Definition.Id.SubtypeName, b.Definition.Id.SubtypeName));
            Paints = new List<Paint>(paints.Values);
            Paints.Sort((a, b) => b.Count.CompareTo(a.Count));
        }

        void OnBlockChanged(IMySlimBlock block)
        {
            _dirty = true;
        }

        public void Dispose()
        {
            _grid.OnBlockAdded -= OnBlockChanged;
            _grid.OnBlockRemoved -= OnBlockChanged;
        }
    }
}
