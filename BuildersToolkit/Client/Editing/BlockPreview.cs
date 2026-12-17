using BuildersToolkit.Common.Grids;
using System;
using System.Collections.Generic;
using System.Linq;
using Adk.Utils;
using Sandbox.Definitions;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using VRage;
using VRage.Game;
using VRage.Game.Entity;
using VRage.ObjectBuilders;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRage.Utils;
using VRageMath;

namespace BuildersToolkit.Client.Editing
{
    /// <summary>
    /// Client-only impostors of the blocks a tool is manipulating: a copy of them on a local grid that is never saved,
    /// synced or given physics, placed <see cref="Offset"/> cells from the originals.
    /// <para>
    /// The layers, by block dithering (1 hides a block, 0 draws it whole; the sign picks one of two complementary dot
    /// patterns): a block being removed is hidden; a block being placed (its impostor) is mostly solid; a
    /// block being replaced is hidden and drawn red, mostly solid; and a placed impostor over a replaced block is
    /// mostly transparent, its dots falling in the red's gaps, so the red shows through.
    /// </para>
    /// </summary>
    public sealed class BlockPreview : IDisposable
    {
        // The two fades: high transparency keeps few of a block's pixels, low transparency most of them.
        const float HIGH_TRANSPARENCY = 0.7f;
        const float LOW_TRANSPARENCY = 0.3f;

        const float REMOVED_DITHERING = 1f;
        const float IMPOSTOR_DITHERING = LOW_TRANSPARENCY;
        const float CONFLICT_IMPOSTOR_DITHERING = HIGH_TRANSPARENCY;

        // A block being replaced: the real one hidden, a red impostor in the solid Weldless skin in its place. Opposite
        // sign to the impostor over it (the complementary dot pattern) and 1 - its value (the share of pixels it
        // leaves): the two interleave exactly instead of covering each other. Low transparency.
        const float REPLACED_HIDDEN_DITHERING = 1f;
        const float REPLACED_DITHERING = (1f - CONFLICT_IMPOSTOR_DITHERING);
        const string REPLACED_SKIN = "Weldless";
        static readonly Vector3 ReplacedColorHsv = MyColorPickerConstants.HSVToHSVOffset(new Vector3(0f, 1f, 1f));

        readonly List<IMySlimBlock> _hidden = new List<IMySlimBlock>();
        readonly List<IMySlimBlock> _impostorBlocks = new List<IMySlimBlock>();
        readonly List<IMySlimBlock> _replaced = new List<IMySlimBlock>();
        readonly List<IMySlimBlock> _replacedImpostorBlocks = new List<IMySlimBlock>();
        readonly HashSet<Vector3I> _replacedCells = new HashSet<Vector3I>();
        IMyCubeGrid _replacedImpostor;
        IMyCubeGrid _source;
        // Armor and fat blocks apart: see BlockHighlight.Show.
        readonly List<IMyCubeGrid> _impostors = new List<IMyCubeGrid>();
        // The impostors carry the selection's highlight, so copies placed elsewhere read as selected.
        readonly BlockHighlight _highlight = new BlockHighlight(Color.White, true);
        Vector3I _offset;
        bool _disposed;

        public bool IsShown => _impostors.Count > 0;

        /// <summary>Where the impostors are drawn, in cells from the originals (in the source grid's axes).</summary>
        public Vector3I Offset
        {
            get { return _offset; }
            set
            {
                if (_offset == value)
                    return;
                _offset = value;
                Follow();
                ApplyConflicts();
            }
        }

        /// <summary>
        /// Shows impostors built from <paramref name="impostors"/> (cells and orientations on <paramref name="grid"/>,
        /// before <see cref="Offset"/>), replacing any shown before, and hides <paramref name="hidden"/> (may be null)
        /// until <see cref="Clear"/>. The builders are changed: pass copies made for the preview.
        /// </summary>
        public void Show(IMyCubeGrid grid, IList<MyObjectBuilder_CubeBlock> impostors, IList<IMySlimBlock> hidden)
        {
            Clear();
            if (_disposed || grid == null)
                return;

            _source = grid;
            _offset = Vector3I.Zero;
            ReplaceImpostors(impostors);

            if (hidden != null)
            {
                foreach (var block in hidden)
                {
                    SetDithering(block, REMOVED_DITHERING);
                    _hidden.Add(block);
                }
            }
        }

        public void ReplaceImpostors(IList<MyObjectBuilder_CubeBlock> impostors)
        {
            _highlight.Clear();
            CloseImpostors();
            _impostorBlocks.Clear();
            if (_disposed || _source == null || impostors.Count == 0)
                return;

            var armor = new List<MyObjectBuilder_CubeBlock>(impostors.Count);
            var fat = new List<MyObjectBuilder_CubeBlock>();
            foreach (var builder in impostors)
                (IsArmor(builder) ? armor : fat).Add(builder);
            foreach (var group in new[] { armor, fat })
            {
                if (group.Count == 0)
                    continue;
                var impostor = CreateImpostor(_source, group);
                if (impostor == null)
                    continue;
                _impostors.Add(impostor);
                impostor.GetBlocks(_impostorBlocks);
            }
            if (_impostors.Count == 0)
                return;

            foreach (var block in _impostorBlocks)
                SetDithering(block, IMPOSTOR_DITHERING);
            Follow();
            ApplyConflicts();
            _highlight.Attach(_impostors);
        }

        void ApplyConflicts()
        {
            foreach (var block in _impostorBlocks)
            {
                float dithering = OverlapsReplaced(block.Min + _offset, block.Max + _offset)
                    ? CONFLICT_IMPOSTOR_DITHERING
                    : IMPOSTOR_DITHERING;
                if (Math.Abs(block.Dithering - Stored(dithering)) > 0.01)
                    SetDithering(block, dithering);
            }
        }

        bool OverlapsReplaced(Vector3I min, Vector3I max)
        {
            if (_replacedCells.Count == 0)
                return false;
            for (int x = min.X; x <= max.X; x++)
            for (int y = min.Y; y <= max.Y; y++)
            for (int z = min.Z; z <= max.Z; z++)
                if (_replacedCells.Contains(new Vector3I(x, y, z)))
                    return true;
            return false;
        }

        /// <summary>
        /// Marks <paramref name="blocks"/> of the shown grid as about to be replaced: hidden, with red impostors in their
        /// place (they do not follow <see cref="Offset"/>). Replaces the blocks marked before; empty clears the marks.
        /// </summary>
        public void ShowReplaced(ICollection<IMySlimBlock> blocks)
        {
            ClearReplaced();
            if (_disposed || _source == null || blocks.Count == 0)
            {
                ApplyConflicts();
                return;
            }

            var builders = new List<MyObjectBuilder_CubeBlock>(blocks.Count);
            foreach (var block in blocks)
            {
                var builder = GridBlocks.Capture(block);
                builder.SkinSubtypeId = REPLACED_SKIN;
                builder.ColorMaskHSV = ReplacedColorHsv;
                builders.Add(builder);
                SetDithering(block, REPLACED_HIDDEN_DITHERING);
                _replaced.Add(block);
                for (int x = block.Min.X; x <= block.Max.X; x++)
                for (int y = block.Min.Y; y <= block.Max.Y; y++)
                for (int z = block.Min.Z; z <= block.Max.Z; z++)
                    _replacedCells.Add(new Vector3I(x, y, z));
            }

            ApplyConflicts();

            _replacedImpostor = CreateImpostor(_source, builders);
            if (_replacedImpostor == null)
                return;
            _replacedImpostor.GetBlocks(_replacedImpostorBlocks);
            foreach (var block in _replacedImpostorBlocks)
                SetDithering(block, REPLACED_DITHERING);
            _replacedImpostor.WorldMatrix = _source.WorldMatrix;
        }

        void ClearReplaced()
        {
            foreach (var block in _replaced)
            {
                if (_hidden.Contains(block))
                    SetDithering(block, REMOVED_DITHERING);
                else
                    Reveal(block);
            }

            _replaced.Clear();
            _replacedCells.Clear();
            _replacedImpostorBlocks.Clear();
            if (_replacedImpostor != null)
                _replacedImpostor.Close();
            _replacedImpostor = null;
        }

        static void Reveal(IMySlimBlock block)
        {
            if (!block.IsDestroyed && block.CubeGrid != null && !block.CubeGrid.MarkedForClose)
                SetDithering(block, 0f);
        }

        public void Clear()
        {
            ClearReplaced();
            foreach (var block in _hidden)
                Reveal(block);
            _hidden.Clear();
            _impostorBlocks.Clear();

            _highlight.Clear();
            CloseImpostors();
            _source = null;
            _offset = Vector3I.Zero;
        }

        public void Update()
        {
            if (_source == null)
                return;
            if (_source.MarkedForClose || _source.Closed)
            {
                Clear();
                return;
            }

            Follow();
            _highlight.Update();
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            Clear();
            _highlight.Dispose();
            _disposed = true;
        }

        void Follow()
        {
            if (_source == null)
                return;
            if (_replacedImpostor != null)
                _replacedImpostor.WorldMatrix = _source.WorldMatrix;
            if (_impostors.Count == 0)
                return;
            MatrixD matrix = _source.WorldMatrix;
            matrix.Translation += Vector3D.TransformNormal((Vector3D)_offset * _source.GridSize, _source.WorldMatrix);
            foreach (var impostor in _impostors)
                impostor.WorldMatrix = matrix;
        }

        void CloseImpostors()
        {
            foreach (var impostor in _impostors)
                impostor.Close();
            _impostors.Clear();
        }

        // Blocks drawn by their grid's cells (no entity of their own): armor, built from the plain builder. The game
        // gives a block an entity for a derived builder or a model of its own (MySlimBlock.Init).
        internal static bool IsArmor(MyObjectBuilder_CubeBlock builder)
        {
            if (builder.GetType() != typeof(MyObjectBuilder_CubeBlock))
                return false;
            MyCubeBlockDefinition definition;
            return MyDefinitionManager.Static.TryGetCubeBlockDefinition(builder.GetId(), out definition) &&
                   definition.CubeDefinition != null;
        }

        // A local grid holding copies of the blocks at their own cells: no physics, not saved, not synced.
        internal static IMyCubeGrid CreateImpostor(IMyCubeGrid grid, IList<MyObjectBuilder_CubeBlock> blocks)
        {
            var builder = new MyObjectBuilder_CubeGrid
            {
                GridSizeEnum = grid.GridSizeEnum,
                IsStatic = true,
                CreatePhysics = false,
                DestructibleBlocks = false,
                PersistentFlags = MyPersistentEntityFlags2.InScene,
                PositionAndOrientation = new MyPositionAndOrientation(grid.WorldMatrix)
            };
            foreach (var copy in blocks)
            {
                PrepareCopy(copy);
                builder.CubeBlocks.Add(copy);
            }

            try
            {
                MyAPIGateway.Entities.RemapObjectBuilder(builder);
                var entity = MyAPIGateway.Entities.CreateFromObjectBuilder(builder);
                if (entity == null)
                    return null;
                entity.Save = false;
                entity.Flags &= ~EntityFlags.Sync;
                entity.Render.CastShadows = false;
                MyAPIGateway.Entities.AddEntity(entity);
                return entity as MyCubeGrid;
            }
            catch (Exception e)
            {
                LogHelper.Log(MyLogSeverity.Warning,"BuildersToolkit: could not create block impostors: " + e);
                return null;
            }
        }

        // Copies are only for looking at: prepared as the projector prepares a blueprint and switched off, so lights,
        // thrusters, scripts, timers and the like do nothing.
        internal static void PrepareCopy(MyObjectBuilder_CubeBlock copy)
        {
            copy.SetupForProjector();
            var functional = copy as MyObjectBuilder_FunctionalBlock;
            if (functional != null)
                functional.Enabled = false;
        }

        // Armor edges are drawn whole over a see-through block unless its dithering is negative
        // (MyCubeGrid.UpdateDirty adds them for Dithering >= 0), which draws it as a hologram instead.
        internal static void SetDithering(IMySlimBlock block, float dithering)
        {
            block.Dithering = Stored(dithering);

            var entity = block.FatBlock as MyEntity;
            if (entity != null)
            {
                SubpartTransparency(block.FatBlock as MyEntity, dithering); // subparts does not support dithering, instead it needs to be drawn translucent
                entity.Render.CastShadows = dithering == 0f;
                entity.Render.RemoveRenderObjects();
                entity.Render.AddRenderObjects();
            }


            block.UpdateVisual();
        }

        internal static void SubpartTransparency(MyEntity entity, float transparency)
        {
            if (entity == null)
                return;

            foreach (var myEntitySubpart in entity.Subparts)
            {
                myEntitySubpart.Value.Render.Transparency = Math.Abs(transparency);
                myEntitySubpart.Value.Render.CastShadows = transparency <= 0;
                myEntitySubpart.Value.Render.RemoveRenderObjects();
                myEntitySubpart.Value.Render.AddRenderObjects();
                SubpartTransparency(myEntitySubpart.Value, transparency); // recursive
            }
        }
                
        internal static void SetShadowCasting(MyEntity part, bool castShadows)
        {
            part.Render.CastShadows = castShadows;
            foreach (var subpart in part.Subparts)
                SetShadowCasting(subpart.Value, castShadows); // recursive
        }

        static float Stored(float dithering)
        {
            return -Math.Abs(dithering);
        }
    }
}