using BuildersToolkit.Client.Keybinding;
using System.Collections.Generic;
using BuildersToolkit.Client.Editing;
using BuildersToolkit.Client.Hud;
using BuildersToolkit.Client.Networking;
using BuildersToolkit.Client.Tools;
using BuildersToolkit.Common.Editing;
using BuildersToolkit.Common.Grids;
using BuildersToolkit.Common.Networking;
using Sandbox.Definitions;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.Entity;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRageMath;

namespace BuildersToolkit.Client.Building
{
    /// <summary>
    /// Carries out <see cref="BuildModes"/> while the vanilla block placer is out. The placer's own place and remove
    /// clicks are switched off through the server (<see cref="PlacerInputPacket"/>) while a mode does them instead;
    /// the mouse buttons are then read directly. Places go through the placer itself (MyCubeBuilder.Add, with all its
    /// checks); removes, replaces and Angel are server jobs, with undo. Tinker takes the remove click with or without
    /// the placer.
    /// </summary>
    public sealed class BuilderAssist
    {
        const int REPEAT_FRAMES = 6;
        // Jobs waiting on the server (JobRunner takes 4 per player): a held click waits rather than piling up.
        const int MAX_PENDING = 2;
        const int ANGEL_MIN_CELLS = 1;
        const int ANGEL_MAX_CELLS = 50;
        const double ANGEL_SEARCH = 200.0;
        const float PREVIEW_ALPHA = 0.35f;
        // Angel lets the vanilla placer build the block first, wherever it can (a new grid or a nearby one), so the
        // server receives the selected skin with the placer's ownership check (mods cannot read it), then moves it.
        // Frames to wait for that block before placing without it; the grids near the player are watched for it.
        const int ANGEL_WAIT_FRAMES = 120;
        const double ANGEL_WATCH = 100.0;

        readonly List<MyEntity> _found = new List<MyEntity>();
        bool _sentPlace;
        bool _sentRemove;
        int _placeFrames;
        int _removeFrames;
        int _angelCells = 4;

        IMyCubeGrid _angelGrid;
        Vector3I _angelMin;
        Vector3I _angelMax;
        MyBlockOrientation _angelOrientation;
        bool _angelFree;

        sealed class AngelClick
        {
            public PlaceBlockJobPacket Job;
            public MyDefinitionId Block;
            public int Frames;
        }

        readonly Queue<AngelClick> _angelClicks = new Queue<AngelClick>();
        readonly List<IMyCubeGrid> _watched = new List<IMyCubeGrid>();
        readonly List<IMySlimBlock> _blocks = new List<IMySlimBlock>();
        bool _watchingEntities;

        /// <param name="cursorOut">The overlay cursor is out: the clicks are the HUD's.</param>
        public void HandleInput(bool cursorOut)
        {
            var builder = MyAPIGateway.CubeBuilder as MyCubeBuilder;
            var input = MyAPIGateway.Input;
            bool active = builder != null && builder.IsActivated && builder.CurrentBlockDefinition != null &&
                          input != null && CreativeState.IsCreative && MyAPIGateway.Gui.ActiveGamePlayScreen == null &&
                          !MyAPIGateway.Gui.ChatEntryVisible;
            bool takePlace = active && (BuildModes.FastPlace || BuildModes.Replace || BuildModes.Angel);
            bool takeRemove = active && (BuildModes.Bulldoze || BuildModes.NoUpdate);
            bool tinker = BuildModes.Tinker && input != null && CreativeState.IsCreative &&
                          MyAPIGateway.Gui.ActiveGamePlayScreen == null && !MyAPIGateway.Gui.ChatEntryVisible;
            // With the overlay cursor out (the Alt menu, Ctrl+Alt included) the clicks are the menu's: the placer's
            // place and remove are held off so a click on a button cannot build or remove behind it.
            SyncPlacerInput(takePlace || cursorOut, takeRemove || tinker || cursorOut);

            _angelGrid = null;
            UpdateAngelClicks();
            if (tinker && !cursorOut && Keybinds.BuilderAssist.Tinker.IsNewPressed())
                Tinker();
            if (!active)
                return;
            MyCubeBlockDefinition block = builder.CurrentBlockDefinition;
            if (BuildModes.Angel)
                UpdateAngel(builder, block, input);
            if (cursorOut)
                return;

            if (takePlace && Repeats(input.IsNewLeftMousePressed(), input.IsLeftMousePressed(), BuildModes.FastPlace,
                    ref _placeFrames))
                Place(builder, block);
            if (takeRemove && !tinker && Repeats(input.IsNewRightMousePressed(), input.IsRightMousePressed(),
                    BuildModes.Bulldoze, ref _removeFrames))
                Remove();
        }

        public void Draw()
        {
            if (_angelGrid == null || _angelGrid.MarkedForClose)
                return;
            Color color = _angelFree ? SelectionColors.Selected : SelectionColors.Second;
            SelectionContext.DrawRegion(_angelGrid, _angelMin, _angelMax, color, PREVIEW_ALPHA, 0.02);
        }

        public void Unload()
        {
            SyncPlacerInput(false, false);
            _angelClicks.Clear();
            Unwatch();
            if (_watchingEntities)
                MyAPIGateway.Entities.OnEntityAdd -= OnEntityAdd;
            _watchingEntities = false;
        }

        void SyncPlacerInput(bool place, bool remove)
        {
            if (place == _sentPlace && remove == _sentRemove)
                return;
            _sentPlace = place;
            _sentRemove = remove;
            JobClient.Notify(new PlacerInputPacket { BlockPlace = place, BlockRemove = remove });
        }

        // On the click, then every few frames while held when the mode repeats.
        static bool Repeats(bool pressedNow, bool held, bool repeat, ref int frames)
        {
            if (pressedNow)
            {
                frames = 0;
                return true;
            }
            if (!held || !repeat || ++frames < REPEAT_FRAMES)
                return false;
            frames = 0;
            return true;
        }

        void Place(MyCubeBuilder builder, MyCubeBlockDefinition block)
        {
            IMyCubeGrid grid;
            Vector3I cell;
            bool aimed = TryGetAimed(out grid, out cell);
            if (BuildModes.Replace && aimed && grid != null)
            {
                if (JobClient.PendingCount < MAX_PENDING && grid.GridSizeEnum == block.CubeSize)
                    JobClient.Send(new ReplaceJobPacket
                    {
                        GridId = grid.EntityId, Cell = cell, Mode = (int)ReplaceMode.Single,
                        TypeId = block.Id.TypeId.ToString(), SubtypeId = block.Id.SubtypeName,
                        UseSymmetry = LocalSymmetry.IsOn
                    });
                return;
            }

            if (BuildModes.Angel && !aimed)
            {
                if (_angelGrid != null && _angelFree && JobClient.PendingCount + _angelClicks.Count < MAX_PENDING)
                    AngelPlace(builder, block);
                return;
            }

            builder.Add();
        }

        // Queued before Add: a listen host spawns the block within the call.
        void AngelPlace(MyCubeBuilder builder, MyCubeBlockDefinition block)
        {
            var job = new PlaceBlockJobPacket
            {
                GridId = _angelGrid.EntityId, Min = _angelMin,
                Forward = (int)_angelOrientation.Forward, Up = (int)_angelOrientation.Up,
                TypeId = block.Id.TypeId.ToString(), SubtypeId = block.Id.SubtypeName,
                ColorMaskHsv = MyAPIGateway.Session.Player.SelectedBuildColor
            };
            _angelClicks.Enqueue(new AngelClick { Job = job, Block = block.Id, Frames = ANGEL_WAIT_FRAMES });
            Watch();
            builder.Add();
        }

        void UpdateAngelClicks()
        {
            if (_angelClicks.Count == 0)
                return;
            AngelClick click = _angelClicks.Peek();
            if (--click.Frames > 0)
                return;
            _angelClicks.Dequeue();
            JobClient.Send(click.Job);
            if (_angelClicks.Count == 0)
                Unwatch();
        }

        void Watch()
        {
            if (!_watchingEntities)
            {
                MyAPIGateway.Entities.OnEntityAdd += OnEntityAdd;
                _watchingEntities = true;
            }
            var camera = MyAPIGateway.Session.Camera;
            if (camera == null)
                return;
            var sphere = new BoundingSphereD(camera.WorldMatrix.Translation, ANGEL_WATCH);
            _found.Clear();
            MyGamePruningStructure.GetAllTopMostEntitiesInSphere(ref sphere, _found);
            foreach (var entity in _found)
            {
                var grid = entity as IMyCubeGrid;
                if (grid == null || grid.MarkedForClose || _watched.Contains(grid))
                    continue;
                grid.OnBlockAdded += OnBlockAdded;
                _watched.Add(grid);
            }
            _found.Clear();
        }

        void Unwatch()
        {
            foreach (var grid in _watched)
                grid.OnBlockAdded -= OnBlockAdded;
            _watched.Clear();
        }

        void OnEntityAdd(IMyEntity entity)
        {
            var grid = entity as IMyCubeGrid;
            if (grid == null || _angelClicks.Count == 0)
                return;
            _blocks.Clear();
            grid.GetBlocks(_blocks);
            foreach (var block in _blocks)
                if (TryMove(block))
                    break;
            _blocks.Clear();
        }

        void OnBlockAdded(IMySlimBlock block)
        {
            TryMove(block);
        }

        bool TryMove(IMySlimBlock block)
        {
            if (_angelClicks.Count == 0)
                return false;
            AngelClick click = _angelClicks.Peek();
            var player = MyAPIGateway.Session.Player;
            if (player == null || block.BuiltBy != player.IdentityId || block.BlockDefinition.Id != click.Block)
                return false;
            _angelClicks.Dequeue();
            click.Job.SourceGridId = block.CubeGrid.EntityId;
            click.Job.SourceCell = block.Position;
            JobClient.Send(click.Job);
            if (_angelClicks.Count == 0)
                Unwatch();
            return true;
        }

        void Remove()
        {
            IMyCubeGrid grid;
            Vector3I cell;
            if (!TryGetAimed(out grid, out cell) || grid == null || JobClient.PendingCount >= MAX_PENDING)
                return;
            JobClient.Send(new EraseJobPacket
            {
                GridId = grid.EntityId, Connected = false, Min = cell, Max = cell, UseSymmetry = LocalSymmetry.IsOn,
                SplitCheck = !BuildModes.NoUpdate
            });
        }

        void Tinker()
        {
            IMyCubeGrid grid;
            Vector3I cell;
            if (!TryGetAimed(out grid, out cell) || grid == null || JobClient.PendingCount >= MAX_PENDING)
                return;
            JobClient.Send(new TinkerJobPacket { GridId = grid.EntityId, Cell = cell });
        }

        // What the placer aims at within its reach: true for anything hit, with the grid and cell when it is a block.
        static bool TryGetAimed(out IMyCubeGrid grid, out Vector3I cell)
        {
            grid = null;
            cell = Vector3I.Zero;
            var camera = MyAPIGateway.Session.Camera;
            if (camera == null)
                return false;
            Vector3D from = camera.WorldMatrix.Translation;
            Vector3D to = from + camera.WorldMatrix.Forward * MyCubeBuilder.IntersectionDistance;
            IHitInfo hit;
            if (!MyAPIGateway.Physics.CastRay(from, to, out hit) || hit == null)
                return false;
            IMySlimBlock block = AimHit.GetBlock(hit, out cell);
            if (block != null)
                grid = block.CubeGrid;
            return true;
        }

        // The distance has its own wheel chord: the wheel alone is the placer's block variants. The block takes the
        // placer's rotation, turned to the nearest of the grid's axes.
        void UpdateAngel(MyCubeBuilder builder, MyCubeBlockDefinition block, VRage.ModAPI.IMyInput input)
        {
            int wheel = Keybinds.BuilderAssist.AngelDistance.Wheel();
            if (wheel != 0)
            {
                SpectatorSpeedHold.Hold();
                _angelCells = MathHelper.Clamp(_angelCells + (wheel > 0 ? 1 : -1), ANGEL_MIN_CELLS, ANGEL_MAX_CELLS);
            }

            IMyCubeGrid aimedGrid;
            Vector3I aimedCell;
            var camera = MyAPIGateway.Session.Camera;
            if (camera == null || TryGetAimed(out aimedGrid, out aimedCell))
                return;

            float cellSize = MyDefinitionManager.Static.GetCubeSize(block.CubeSize);
            Vector3D point = camera.WorldMatrix.Translation + camera.WorldMatrix.Forward * (_angelCells * cellSize);
            IMyCubeGrid grid = FindNearestGrid(point, block.CubeSize);
            if (grid == null)
                return;

            MyOrientedBoundingBoxD box = builder.GetBuildBoundingBox();
            MatrixD rotation = MatrixD.CreateFromQuaternion(box.Orientation);
            MatrixD gridRotation = grid.WorldMatrix.GetOrientation();
            MatrixD local = rotation * MatrixD.Transpose(gridRotation);
            Base6Directions.Direction forward = Base6Directions.GetClosestDirection((Vector3)local.Forward);
            Base6Directions.Direction up = Base6Directions.GetClosestDirection((Vector3)local.Up);
            if (Base6Directions.GetAxis(forward) == Base6Directions.GetAxis(up))
                up = Base6Directions.GetPerpendicular(forward);
            _angelOrientation = new MyBlockOrientation(forward, up);

            Vector3I extent = BlockFootprint.Extent(_angelOrientation, block);
            _angelMin = grid.WorldToGridInteger(point) - extent / 2;
            _angelMax = _angelMin + extent;
            _angelFree = GridBlocks.IsFree(grid, _angelMin, _angelMax, null);
            _angelGrid = grid;
        }

        IMyCubeGrid FindNearestGrid(Vector3D point, MyCubeSize size)
        {
            var sphere = new BoundingSphereD(point, ANGEL_SEARCH);
            _found.Clear();
            MyGamePruningStructure.GetAllTopMostEntitiesInSphere(ref sphere, _found);
            IMyCubeGrid nearest = null;
            double best = double.MaxValue;
            foreach (var entity in _found)
            {
                var grid = entity as IMyCubeGrid;
                if (grid == null || grid.Physics == null || grid.MarkedForClose || grid.GridSizeEnum != size)
                    continue;
                BoundingBoxD bounds = grid.WorldAABB;
                double distance = Vector3D.DistanceSquared(Vector3D.Clamp(point, bounds.Min, bounds.Max), point);
                if (distance < best)
                {
                    best = distance;
                    nearest = grid;
                }
            }
            _found.Clear();
            return nearest;
        }
    }
}
