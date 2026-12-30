using System;
using System.Collections.Generic;
using BuildersToolkit.Client.Helpers;
using BuildersToolkit.Client.Networking;
using BuildersToolkit.Client.ViewModel.Editor.Operations;
using BuildersToolkit.Common.Editing;
using BuildersToolkit.Common.Networking;
using VRage.Game.ModAPI;
using VRage.Utils;
using VRageMath;

namespace BuildersToolkit.Client.Editor.Operations
{
    // After Axiom's Operations menu. Axiom's for terrain, water, biomes and block updates have nothing to work on here.
    sealed class EditorOperations : IDisposable
    {
        readonly OperationViewModel _model;
        readonly EditorFill _fill;
        readonly FillOperation _fillOperation = new FillOperation();
        readonly Dictionary<EditorOperation, IEditorOperation> _operations;
        IEditorOperation _current;
        OperationContext _context;

        public EditorOperations(OperationViewModel model, EditorFill fill, List<MyStringHash> skins,
            IReadOnlyList<string> skinNames)
        {
            _model = model;
            _fill = fill;
            Color color = PaintColors.ToColor(fill.ColorMaskHsv);
            _operations = new Dictionary<EditorOperation, IEditorOperation>
            {
                { EditorOperation.Fill, _fillOperation },
                { EditorOperation.FillOutline, _fillOperation },
                { EditorOperation.FillWalls, _fillOperation },
                { EditorOperation.FillTop, _fillOperation },
                { EditorOperation.FillBottom, _fillOperation },
                { EditorOperation.Replace, new ReplaceOperation() },
                { EditorOperation.ConvertArmor, new ConvertArmorOperation() },
                { EditorOperation.Hollow, new HollowOperation() },
                { EditorOperation.FillGaps, new FillGapsOperation() },
                { EditorOperation.Paint, new PaintOperation(color, skins, skinNames) },
                { EditorOperation.Gradient, new GradientOperation(color) },
                { EditorOperation.Image, new ImageOperation() },
                { EditorOperation.Noise, new NoiseOperation(color) },
                { EditorOperation.Autoshade, new AutoshadeOperation() },
                { EditorOperation.PaletteReplace, new PaletteOperation() },
                { EditorOperation.Analyze, new AnalyzeOperation() }
            };
            JobClient.Undone += OnUndone;
        }

        /// <summary>The context grid changed (null: none).</summary>
        public void UseContext(IMyCubeGrid grid, EditorSelection selection)
        {
            _context?.Blocks.Dispose();
            _context = grid != null && selection != null
                ? new OperationContext(grid, selection, _fill, new SelectionBlocks(grid, selection))
                : null;
        }

        /// <summary>From the menu or a key, with a confirmed selection.</summary>
        public void Start(EditorOperation operation)
        {
            if (_context == null)
                return;
            AudioHelper.Play(AudioHelper.HudClick);
            IEditorOperation started;
            if (!_operations.TryGetValue(operation, out started))
            {
                RunNow(operation);
                return;
            }
            if (started == _fillOperation)
                _fillOperation.Mode = ModeOf(operation);
            _current = started;
            _model.IsAvailable = true;
            _model.IsOpen = true;
        }

        void RunNow(EditorOperation operation)
        {
            _context.Blocks.Refresh();
            if (operation == EditorOperation.FillNearest)
                _context.Send(new RegionBuildJobPacket { Operation = (int)RegionBuild.FillNearest },
                    _context.Blocks.EmptyCells);
            else if (operation == EditorOperation.FillUnreachable)
            {
                var job = new RegionBuildJobPacket { Operation = (int)RegionBuild.FillUnreachable };
                if (_context.UseFill(job))
                    _context.Send(job, 0);
            }
        }

        static FillMode ModeOf(EditorOperation operation)
        {
            switch (operation)
            {
                case EditorOperation.FillOutline:
                    return FillMode.Outline;
                case EditorOperation.FillWalls:
                    return FillMode.Walls;
                case EditorOperation.FillTop:
                    return FillMode.Top;
                case EditorOperation.FillBottom:
                    return FillMode.Bottom;
                default:
                    return FillMode.All;
            }
        }

        public void Apply()
        {
            if (_context == null || _current == null || !_model.IsAvailable)
                return;
            AudioHelper.Play(AudioHelper.HudClick);
            _context.Blocks.Refresh();
            _current.Apply(_context);
        }

        /// <summary>Each frame.</summary>
        /// <param name="canOperate">Cells are confirmed, and no placement floats.</param>
        public void Refresh(bool canOperate)
        {
            _model.IsAvailable = canOperate && _context != null && _current != null;
            if (!_model.IsShown)
                return;
            _context.Blocks.Refresh();
            _model.OperationName = _current.Name.ToUpperInvariant();
            _model.HasApply = _current.ApplyText != null;
            _model.ApplyText = _current.ApplyText ?? "";
            _current.Refresh(_context);
            _current.Settings.Refresh();
            if (!ReferenceEquals(_model.Rows, _current.Settings.Rows))
                _model.Rows = _current.Settings.Rows;
        }

        void OnUndone()
        {
            _context?.Blocks.Invalidate();
        }

        public void Dispose()
        {
            JobClient.Undone -= OnUndone;
            _context?.Blocks.Dispose();
            _context = null;
        }
    }
}
