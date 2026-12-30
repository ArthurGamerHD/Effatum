using System;
using System.Collections.Generic;
using BuildersToolkit.Common.Editing;
using BuildersToolkit.Common.Grids;
using BuildersToolkit.Common;
using BuildersToolkit.Common.Networking;
using BuildersToolkit.Server.Editing;
using BuildersToolkit.Server.Jobs;
using Generated;
using Sandbox.Definitions;
using Sandbox.Game;
using Sandbox.ModAPI;
using VRage;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRage.Utils;
using VRageMath;

namespace BuildersToolkit.Server
{
    /// <summary>
    /// The server's side of the tools: receives the players' jobs, checks them and the sender's rights, runs them and
    /// answers the sender. Nothing a client sends is trusted beyond the coordinates and options of a job; each player
    /// has their own undo history.
    /// </summary>
    public static class JobServer
    {
        const int MAX_COPIES = 512;
        const int MAX_OFFSET = 2048;
        const int MAX_SOURCE_EXTENT = 512;
        const int MAX_COPY_REGIONS = 1024;

        const int MAINTENANCE_TICKS = 600;
        const string BUSY = "Too many edits are waiting: try again in a moment";

        static readonly Dictionary<ulong, UndoHistory> Histories = new Dictionary<ulong, UndoHistory>();
        static int _tick;

        public static void Load()
        {
            if (!MyAPIGateway.Session.IsServer)
                return;
            SnapshotFiles.Load();
            JobRunner.Finished += Reply;
            JobRunner.StillWorking += ReportStillWorking;
            JobRunner.Stepped += ReportStep;
        }

        public static void Unload()
        {
            JobRunner.Clear();
            GridSync.Clear();
            StaticRestore.Clear();
            PasteEdit.Clear();
            foreach (var history in Histories.Values)
                history.Dispose();
            Histories.Clear();
            if (MyAPIGateway.Session != null && MyAPIGateway.Session.IsServer)
                SnapshotFiles.Unload();
        }

        /// <summary>Each simulation frame: drops expired snapshots and the histories of players who left.</summary>
        public static void Update()
        {
            JobRunner.Update();
            GridSync.Flush();
            StaticRestore.Update();
            // A running job may have a history's files open on a worker thread.
            if (Histories.Count == 0 || ++_tick < MAINTENANCE_TICKS || JobRunner.IsBusy)
                return;
            _tick = 0;

            var online = new HashSet<ulong>();
            var players = new List<IMyPlayer>();
            MyAPIGateway.Players.GetPlayers(players);
            foreach (var player in players)
                online.Add(player.SteamUserId);

            DateTime now = DateTime.UtcNow;
            var gone = new List<ulong>();
            foreach (var pair in Histories)
            {
                if (!online.Contains(pair.Key))
                    gone.Add(pair.Key);
                else
                    pair.Value.Prune(now);
            }

            foreach (ulong player in gone)
            {
                Histories[player].Dispose();
                Histories.Remove(player);
                PasteEdit.Forget(player);
            }
        }

        // Offline and on a listen host, the local player's jobs arrive flagged as from the server, so the filters only
        // require running on the server; the sender is checked by its Steam id instead.
        [NetworkCallback(typeof(PlacementJobPacket), NetworkCallbackFilter.IsServer)]
        internal static void OnPlacementJob(ReceivedPacketEventArgs args)
        {
            var job = args.UnWrap<PlacementJobPacket>();
            if (job == null)
                return;
            IMyCubeGrid grid;
            string denied;
            if (!TryGetEditableGrid(args.SenderId, job.GridId, out grid, out denied))
            {
                Reply(args.SenderId, job.RequestId, false, JobOutcome.Failed(denied));
                return;
            }

            GridRotation rotation;
            var source = new BoundingBoxI(job.SourceMin, job.SourceMax);
            var offsets = new List<Vector3I>();
            if (!Enum.IsDefined(typeof(PlacementKind), job.Kind) ||
                !TryGetRotation(job, out rotation) || !IsValidBox(source) || !TryGetOffsets(job, offsets))
            {
                Reply(args.SenderId, job.RequestId, false, JobOutcome.Failed("Invalid job"));
                return;
            }

            var settings = new PlacementSettings
            {
                Kind = (PlacementKind)job.Kind,
                KeepExisting = job.KeepExisting,
                AllowPartial = job.AllowPartial,
                CopyEmpty = job.CopyEmpty
            };
            Build(args.SenderId, job, grid, context => PlacementEdit.Run(context, grid, source, rotation,
                offsets, job.UseSymmetry, settings, job.CopyEntities));
        }

        [NetworkCallback(typeof(EraseJobPacket), NetworkCallbackFilter.IsServer)]
        internal static void OnEraseJob(ReceivedPacketEventArgs args)
        {
            var job = args.UnWrap<EraseJobPacket>();
            if (job == null)
                return;
            IMyCubeGrid grid;
            string denied;
            if (!TryGetEditableGrid(args.SenderId, job.GridId, out grid, out denied))
            {
                Reply(args.SenderId, job.RequestId, false, JobOutcome.Failed(denied));
                return;
            }

            var box = new BoundingBoxI(job.Min, job.Connected ? job.Min : job.Max);
            if (!IsValidBox(box))
            {
                Reply(args.SenderId, job.RequestId, false, JobOutcome.Failed("Invalid job"));
                return;
            }

            Run(args.SenderId, job.RequestId, grid,
                context => EraseExtrudeEdits.Erase(context, grid, job.Connected, box, job.UseSymmetry,
                    job.SplitCheck));
        }

        [NetworkCallback(typeof(CopyJobPacket), NetworkCallbackFilter.IsServer)]
        internal static void OnCopyJob(ReceivedPacketEventArgs args)
        {
            var job = args.UnWrap<CopyJobPacket>();
            if (job == null)
                return;
            IMyCubeGrid grid;
            string denied;
            if (!TryGetEditableGrid(args.SenderId, job.GridId, out grid, out denied))
            {
                Reply(args.SenderId, job.RequestId, false, JobOutcome.Failed(denied));
                return;
            }

            var box = new BoundingBoxI(job.Min, job.Max);
            List<BoundingBoxI> regions;
            if (!IsValidBox(box) || !TryGetRegions(job, box, out regions))
            {
                Reply(args.SenderId, job.RequestId, false, JobOutcome.Failed("Invalid job"));
                return;
            }

            ulong sender = args.SenderId;
            bool copyEmpty = job.CopyEmpty;
            bool cut = job.Cut;
            bool toDuplicate = job.ToDuplicate;
            Run(sender, job.RequestId, grid,
                context => PasteEdit.Copy(context, sender, grid, regions, copyEmpty, cut, toDuplicate,
                    job.UseSymmetry));
        }

        // The editor's selection is several boxes, each inside the job's box.
        static bool TryGetRegions(CopyJobPacket job, BoundingBoxI box, out List<BoundingBoxI> regions)
        {
            regions = new List<BoundingBoxI>();
            int count = job.RegionMins != null ? job.RegionMins.Count : 0;
            if (count == 0)
            {
                regions.Add(box);
                return true;
            }
            if (job.RegionMaxes == null || job.RegionMaxes.Count != count || count > MAX_COPY_REGIONS)
                return false;
            for (int i = 0; i < count; i++)
            {
                var region = new BoundingBoxI(job.RegionMins[i], job.RegionMaxes[i]);
                if (!IsValidBox(region) || box.Contains(region) != ContainmentType.Contains)
                    return false;
                regions.Add(region);
            }
            return true;
        }

        [NetworkCallback(typeof(PasteJobPacket), NetworkCallbackFilter.IsServer)]
        internal static void OnPasteJob(ReceivedPacketEventArgs args)
        {
            var job = args.UnWrap<PasteJobPacket>();
            if (job == null)
                return;
            IMyCubeGrid grid;
            string denied;
            if (!TryGetEditableGrid(args.SenderId, job.GridId, out grid, out denied))
            {
                Reply(args.SenderId, job.RequestId, false, JobOutcome.Failed(denied));
                return;
            }

            ClipboardContent content;
            if (!PasteEdit.TryGet(args.SenderId, job.FromDuplicate, out content))
            {
                Reply(args.SenderId, job.RequestId, false,
                    JobOutcome.Failed(job.FromDuplicate ? "Nothing to duplicate" : "The clipboard is empty"));
                return;
            }
            if (content.GridSize != grid.GridSizeEnum)
            {
                Reply(args.SenderId, job.RequestId, false,
                    JobOutcome.Failed("The clipboard holds blocks of the other grid size"));
                return;
            }

            Vector3I x = job.RotationX, y = job.RotationY, z = job.RotationZ;
            var rotation = new GridRotation(x, y, z);
            Vector3I anchor = job.Anchor;
            if (!IsUnitAxis(x) || !IsUnitAxis(y) || !IsUnitAxis(z) || Math.Abs(rotation.Determinant) != 1 ||
                !IsNearGrid(grid, anchor))
            {
                Reply(args.SenderId, job.RequestId, false, JobOutcome.Failed("Invalid job"));
                return;
            }

            CellTransform placement = content.Placement(rotation, anchor);
            Build(args.SenderId, job, grid, context => PasteEdit.Paste(context, grid, content, placement,
                job.KeepExisting, job.AllowPartial, job.UseSymmetry));
        }

        [NetworkCallback(typeof(ExtrudeJobPacket), NetworkCallbackFilter.IsServer)]
        internal static void OnExtrudeJob(ReceivedPacketEventArgs args)
        {
            var job = args.UnWrap<ExtrudeJobPacket>();
            if (job == null)
                return;
            IMyCubeGrid grid;
            string denied;
            if (!TryGetEditableGrid(args.SenderId, job.GridId, out grid, out denied))
            {
                Reply(args.SenderId, job.RequestId, false, JobOutcome.Failed(denied));
                return;
            }

            Vector3I face = job.Face;
            if (!IsUnitAxis(face))
            {
                Reply(args.SenderId, job.RequestId, false, JobOutcome.Failed("Invalid job"));
                return;
            }

            Build(args.SenderId, job, grid, context => EraseExtrudeEdits.Extrude(context, grid, job.Cell, face,
                job.Intrude, job.UseSymmetry, job.MaxBlocks));
        }

        [NetworkCallback(typeof(ReplaceJobPacket), NetworkCallbackFilter.IsServer)]
        internal static void OnReplaceJob(ReceivedPacketEventArgs args)
        {
            var job = args.UnWrap<ReplaceJobPacket>();
            if (job == null)
                return;
            IMyCubeGrid grid;
            string denied;
            if (!TryGetEditableGrid(args.SenderId, job.GridId, out grid, out denied))
            {
                Reply(args.SenderId, job.RequestId, false, JobOutcome.Failed(denied));
                return;
            }

            MyCubeBlockDefinition replacement;
            if (!Enum.IsDefined(typeof(ReplaceMode), job.Mode) ||
                !TryGetBuildable(args.SenderId, job.TypeId, job.SubtypeId, grid, out replacement, out denied))
            {
                Reply(args.SenderId, job.RequestId, false, JobOutcome.Failed(denied ?? "Invalid job"));
                return;
            }

            long identity = MyAPIGateway.Players.TryGetIdentityId(args.SenderId);
            Build(args.SenderId, job, grid, context => ReplaceEdit.Run(context, grid, job.Cell,
                (ReplaceMode)job.Mode, replacement, identity, job.UseSymmetry));
        }

        [NetworkCallback(typeof(PaintJobPacket), NetworkCallbackFilter.IsServer)]
        internal static void OnPaintJob(ReceivedPacketEventArgs args)
        {
            var job = args.UnWrap<PaintJobPacket>();
            if (job == null)
                return;
            IMyCubeGrid grid;
            string denied;
            if (!TryGetEditableGrid(args.SenderId, job.GridId, out grid, out denied))
            {
                Reply(args.SenderId, job.RequestId, false, JobOutcome.Failed(denied));
                return;
            }

            Vector3 color = job.ColorMaskHsv;
            if (!Enum.IsDefined(typeof(PaintMode), job.Mode) || !IsValidColor(color))
            {
                Reply(args.SenderId, job.RequestId, false, JobOutcome.Failed("Invalid job"));
                return;
            }

            Run(args.SenderId, job.RequestId, grid, context => PaintEdit.Run(context, grid, job.Cell,
                (PaintMode)job.Mode, color, job.UseSymmetry));
        }

        static bool TryGetDefinition(string typeId, string subtypeId, out MyCubeBlockDefinition definition)
        {
            definition = null;
            MyDefinitionId id;
            return !string.IsNullOrEmpty(typeId) &&
                   MyDefinitionId.TryParse(typeId + "/" + (subtypeId ?? string.Empty), out id) &&
                   MyDefinitionManager.Static.TryGetCubeBlockDefinition(id, out definition);
        }

        // A block the player could build here: public, enabled, theirs to use (DLC) and of the grid's size.
        static bool TryGetBuildable(ulong sender, string typeId, string subtypeId, IMyCubeGrid grid,
            out MyCubeBlockDefinition definition, out string denied)
        {
            denied = null;
            if (!TryGetDefinition(typeId, subtypeId, out definition) || !definition.Public || !definition.Enabled)
            {
                denied = "Unknown block";
                return false;
            }

            if (definition.CubeSize != grid.GridSizeEnum)
            {
                denied = "That block is for the other grid size";
                return false;
            }

            if (!MyAPIGateway.DLC.HasDefinitionDLC(definition, sender))
            {
                denied = "That block needs a DLC you do not own";
                return false;
            }

            return true;
        }

        [NetworkCallback(typeof(PlaceBlockJobPacket), NetworkCallbackFilter.IsServer)]
        internal static void OnPlaceBlockJob(ReceivedPacketEventArgs args)
        {
            var job = args.UnWrap<PlaceBlockJobPacket>();
            if (job == null)
                return;
            IMyCubeGrid grid;
            string denied;
            if (!TryGetEditableGrid(args.SenderId, job.GridId, out grid, out denied))
            {
                Reply(args.SenderId, job.RequestId, false, JobOutcome.Failed(denied));
                return;
            }

            MyCubeBlockDefinition definition;
            if (!TryGetBuildable(args.SenderId, job.TypeId, job.SubtypeId, grid, out definition, out denied))
            {
                Reply(args.SenderId, job.RequestId, false, JobOutcome.Failed(denied));
                return;
            }

            var forward = (Base6Directions.Direction)job.Forward;
            var up = (Base6Directions.Direction)job.Up;
            Vector3I min = job.Min;
            if (!Enum.IsDefined(typeof(Base6Directions.Direction), forward) ||
                !Enum.IsDefined(typeof(Base6Directions.Direction), up) ||
                Base6Directions.GetAxis(forward) == Base6Directions.GetAxis(up) ||
                !IsNearGrid(grid, min))
            {
                Reply(args.SenderId, job.RequestId, false, JobOutcome.Failed("Invalid job"));
                return;
            }

            long identity = MyAPIGateway.Players.TryGetIdentityId(args.SenderId);
            var orientation = new MyBlockOrientation(forward, up);
            Vector3 color = job.ColorMaskHsv;
            IMySlimBlock source = PlacedBlock(job.SourceGridId, job.SourceCell, definition, identity, min, grid);
            Run(args.SenderId, job.RequestId, grid,
                context => PlaceBlockEdit.Run(context, grid, definition, min, orientation, color, identity, source));
        }

        [NetworkCallback(typeof(ShapeJobPacket), NetworkCallbackFilter.IsServer)]
        internal static void OnShapeJob(ReceivedPacketEventArgs args)
        {
            var job = args.UnWrap<ShapeJobPacket>();
            if (job == null)
                return;
            IMyCubeGrid grid;
            string denied;
            if (!TryGetEditableGrid(args.SenderId, job.GridId, out grid, out denied))
            {
                Reply(args.SenderId, job.RequestId, false, JobOutcome.Failed(denied));
                return;
            }

            MyCubeBlockDefinition definition;
            if (!TryGetBuildable(args.SenderId, job.TypeId, job.SubtypeId, grid, out definition, out denied))
            {
                Reply(args.SenderId, job.RequestId, false, JobOutcome.Failed(denied));
                return;
            }

            if (definition.Size != Vector3I.One)
            {
                Reply(args.SenderId, job.RequestId, false, JobOutcome.Failed("Shapes are built of one-cell blocks"));
                return;
            }

            var spec = new ShapeSpec
            {
                Kind = (ShapeKind)job.Kind, Anchor = job.Anchor, Face = job.Face, Size = job.Size,
                Hollow = job.Hollow, Thickness = job.Thickness, Parameter = job.Parameter,
                Parameter2 = job.Parameter2, SeparateHv = job.SeparateHv, Smooth = job.Smooth
            };
            if (!ShapeCells.IsValid(spec) || !IsNearGrid(grid, spec.Anchor))
            {
                Reply(args.SenderId, job.RequestId, false, JobOutcome.Failed("Invalid job"));
                return;
            }

            MyStringHash skin;
            if (!TryGetSkin(args.SenderId, job.SkinSubtypeId, out skin))
            {
                Reply(args.SenderId, job.RequestId, false, JobOutcome.Failed("That skin is not yours to use"));
                return;
            }

            ulong sender = args.SenderId;
            Dictionary<MyCubeTopology, MyCubeBlockDefinition> family = spec.Smooth
                ? ArmorFamily.Of(definition, block => MyAPIGateway.DLC.HasDefinitionDLC(block, sender))
                : new Dictionary<MyCubeTopology, MyCubeBlockDefinition> { { MyCubeTopology.Box, definition } };
            MyCubeBlockDefinition column =
                ArmorFamily.Column(definition, block => MyAPIGateway.DLC.HasDefinitionDLC(block, sender));
            long identity = MyAPIGateway.Players.TryGetIdentityId(args.SenderId);
            Vector3 color = job.ColorMaskHsv;
            Build(args.SenderId, job, grid,
                context => ShapeEdit.Run(context, grid, spec, definition, family, column, color, skin, identity,
                    job.KeepExisting, job.UseSymmetry));
        }

        [NetworkCallback(typeof(TextJobPacket), NetworkCallbackFilter.IsServer)]
        internal static void OnTextJob(ReceivedPacketEventArgs args)
        {
            var job = args.UnWrap<TextJobPacket>();
            if (job == null)
                return;
            IMyCubeGrid grid;
            string denied;
            if (!TryGetEditableGrid(args.SenderId, job.GridId, out grid, out denied))
            {
                Reply(args.SenderId, job.RequestId, false, JobOutcome.Failed(denied));
                return;
            }

            var spec = new TextSpec
            {
                Text = job.Text, Anchor = job.Anchor, Right = job.Right, Up = job.Up, Align = (TextAlign)job.Align,
                LetterSpacing = job.LetterSpacing, LineSpacing = job.LineSpacing
            };
            Vector3 color = job.ColorMaskHsv;
            if (!TextCells.IsValid(spec) || !IsNearGrid(grid, spec.Anchor) || !IsValidColor(color))
            {
                Reply(args.SenderId, job.RequestId, false, JobOutcome.Failed("Invalid job"));
                return;
            }

            var cells = new List<TextCell>();
            TextCells.GetCells(spec, cells);
            BoundingBoxI bounds = TextCells.Bounds(spec, cells);
            if (cells.Count == 0)
            {
                Reply(args.SenderId, job.RequestId, false, JobOutcome.Failed("The text is empty"));
                return;
            }
            if (!IsNearGrid(grid, bounds.Min) || !IsNearGrid(grid, bounds.Max))
            {
                Reply(args.SenderId, job.RequestId, false, JobOutcome.Failed("The text reaches too far from the grid"));
                return;
            }

            var blocks = new Dictionary<char, MyCubeBlockDefinition>();
            foreach (TextCell cell in cells)
            {
                if (blocks.ContainsKey(cell.Character))
                    continue;
                MyDefinitionId id = TextCells.BlockId(cell.Character, grid.GridSizeEnum);
                MyCubeBlockDefinition definition;
                if (!TryGetBuildable(args.SenderId, id.TypeId.ToString(), id.SubtypeName, grid, out definition,
                        out denied))
                {
                    Reply(args.SenderId, job.RequestId, false, JobOutcome.Failed(cell.Character + ": " + denied));
                    return;
                }
                blocks[cell.Character] = definition;
            }

            MyStringHash skin;
            if (!TryGetSkin(args.SenderId, job.SkinSubtypeId, out skin))
            {
                Reply(args.SenderId, job.RequestId, false, JobOutcome.Failed("That skin is not yours to use"));
                return;
            }

            long identity = MyAPIGateway.Players.TryGetIdentityId(args.SenderId);
            Build(args.SenderId, job, grid,
                context =>
                {
                    var mirrors = new List<CellTransform>();
                    GridSymmetry.GetMirrors(grid, job.UseSymmetry, mirrors);
                    var all = new List<TextCell>(cells);
                    foreach (List<TextCell> copy in TextCells.GetCopies(spec, cells, mirrors))
                        all.AddRange(copy);
                    return TextEdit.Run(context, grid, GridSymmetry.Regions(bounds, mirrors), all, blocks, color, skin,
                        identity, job.KeepExisting);
                });
        }

        // An armor skin the sender owns, as SkinProbe found.
        static bool TryGetSkin(ulong sender, string subtypeId, out MyStringHash skin)
        {
            skin = MyStringHash.NullOrEmpty;
            if (string.IsNullOrEmpty(subtypeId))
                return true;
            MyAssetModifierDefinition definition = ArmorSkins.Find(subtypeId);
            if (definition == null || !SkinProbe.Allows(sender, definition))
                return false;
            skin = definition.Id.SubtypeId;
            return true;
        }

        // The block the vanilla placer built for an Angel click: only one the sender built, of the requested type,
        // near the place it moves to, is taken (and removed) by the job.
        const double MAX_ANGEL_SOURCE = 200.0;

        static IMySlimBlock PlacedBlock(long gridId, Vector3I cell, MyCubeBlockDefinition definition, long identity,
            Vector3I target, IMyCubeGrid targetGrid)
        {
            if (gridId == 0 || identity == 0)
                return null;
            var grid = MyAPIGateway.Entities.GetEntityById(gridId) as IMyCubeGrid;
            if (grid == null || grid.MarkedForClose)
                return null;
            IMySlimBlock block = grid.GetCubeBlock(cell);
            if (block == null || block.BuiltBy != identity || block.BlockDefinition.Id != definition.Id)
                return null;
            Vector3D at = targetGrid.GridIntegerToWorld(target);
            if (Vector3D.Distance(grid.GridIntegerToWorld(block.Position), at) > MAX_ANGEL_SOURCE)
                return null;
            return block;
        }

        [NetworkCallback(typeof(TinkerJobPacket), NetworkCallbackFilter.IsServer)]
        internal static void OnTinkerJob(ReceivedPacketEventArgs args)
        {
            var job = args.UnWrap<TinkerJobPacket>();
            if (job == null)
                return;
            IMyCubeGrid grid;
            string denied;
            if (!TryGetEditableGrid(args.SenderId, job.GridId, out grid, out denied))
            {
                Reply(args.SenderId, job.RequestId, false, JobOutcome.Failed(denied));
                return;
            }

            Vector3I cell = job.Cell;
            Run(args.SenderId, job.RequestId, grid, context => TinkerEdit.Run(context, grid, cell));
        }

        // The editor drags grids within sight of its camera, not across the world.
        const double MAX_MOVE = 100000.0;

        [NetworkCallback(typeof(GridMoveJobPacket), NetworkCallbackFilter.IsServer)]
        internal static void OnGridMoveJob(ReceivedPacketEventArgs args)
        {
            var job = args.UnWrap<GridMoveJobPacket>();
            if (job == null)
                return;
            IMyCubeGrid grid;
            string denied;
            if (!TryGetEditableGrid(args.SenderId, job.GridId, out grid, out denied) ||
                !CanEditGroup(args.SenderId, grid, out denied))
            {
                Reply(args.SenderId, job.RequestId, false, JobOutcome.Failed(denied));
                return;
            }

            Vector3D offset = job.Offset;
            Vector3D forward = job.Forward, up = job.Up;
            if (!offset.IsValid() || offset.Length() > MAX_MOVE || !forward.IsValid() || !up.IsValid() ||
                Math.Abs(forward.Length() - 1) > 1e-3 || Math.Abs(up.Length() - 1) > 1e-3 ||
                Math.Abs(Vector3D.Dot(forward, up)) > 1e-3)
            {
                Reply(args.SenderId, job.RequestId, false, JobOutcome.Failed("Invalid job"));
                return;
            }

            MatrixD rotation = MatrixD.CreateWorld(Vector3D.Zero, forward, up);
            Run(args.SenderId, job.RequestId, grid, context => GridMoveEdits.Move(context, grid, rotation, offset,
                job.IncludeConnected, job.IncludeMagnetic, job.IncludeMechanical, job.CheckCollision));
        }

        [NetworkCallback(typeof(GridConvertJobPacket), NetworkCallbackFilter.IsServer)]
        internal static void OnGridConvertJob(ReceivedPacketEventArgs args)
        {
            var job = args.UnWrap<GridConvertJobPacket>();
            if (job == null)
                return;
            IMyCubeGrid grid;
            string denied;
            if (!TryGetEditableGrid(args.SenderId, job.GridId, out grid, out denied))
            {
                Reply(args.SenderId, job.RequestId, false, JobOutcome.Failed(denied));
                return;
            }

            Run(args.SenderId, job.RequestId, grid, context => GridMoveEdits.Convert(context, grid, job.ToStatic));
        }

        [NetworkCallback(typeof(GridPivotJobPacket), NetworkCallbackFilter.IsServer)]
        internal static void OnGridPivotJob(ReceivedPacketEventArgs args)
        {
            var job = args.UnWrap<GridPivotJobPacket>();
            if (job == null)
                return;
            IMyCubeGrid grid;
            string denied;
            if (!TryGetEditableGrid(args.SenderId, job.GridId, out grid, out denied))
            {
                Reply(args.SenderId, job.RequestId, false, JobOutcome.Failed(denied));
                return;
            }

            Vector3I cell = job.Cell;
            if (!IsNearGrid(grid, cell))
            {
                Reply(args.SenderId, job.RequestId, false, JobOutcome.Failed("Invalid job"));
                return;
            }

            Vector3I x = job.AxisX, y = job.AxisY;
            GridRotation axes = x == Vector3I.Zero && y == Vector3I.Zero
                ? GridRotation.Identity
                : new GridRotation(x, y, GridRotation.Cross(x, y));
            if (!IsTurn(axes))
            {
                Reply(args.SenderId, job.RequestId, false, JobOutcome.Failed("Invalid job"));
                return;
            }

            Run(args.SenderId, job.RequestId, grid, context => GridMoveEdits.MovePivot(context, grid, cell, axes));
        }

        // Signed unit axes, at right angles: a quarter-turn rotation.
        static bool IsTurn(GridRotation axes)
        {
            return IsUnitAxis(axes.X) && IsUnitAxis(axes.Y) && GridRotation.Dot(axes.X, axes.Y) == 0 &&
                   axes.Determinant == 1;
        }

        [NetworkCallback(typeof(LinkJobPacket), NetworkCallbackFilter.IsServer)]
        internal static void OnLinkJob(ReceivedPacketEventArgs args)
        {
            var job = args.UnWrap<LinkJobPacket>();
            if (job == null)
                return;
            IMyCubeGrid first, second;
            string denied;
            if (!TryGetEditableGrid(args.SenderId, job.FirstGridId, out first, out denied) ||
                !TryGetEditableGrid(args.SenderId, job.SecondGridId, out second, out denied) ||
                !CanEditGroup(args.SenderId, first, out denied) || !CanEditGroup(args.SenderId, second, out denied))
            {
                Reply(args.SenderId, job.RequestId, false, JobOutcome.Failed(denied));
                return;
            }

            Vector3I firstCell = job.FirstCell, secondCell = job.SecondCell;
            Run(args.SenderId, job.RequestId, first, context =>
                Link(context, first, firstCell, second, secondCell, job.Force, job.AllowLoops));
        }

        // The blocks are found when the job starts: the grids may have changed while it waited.
        static IEnumerable<JobStep> Link(JobContext context, IMyCubeGrid firstGrid, Vector3I firstCell,
            IMyCubeGrid secondGrid, Vector3I secondCell, bool force, bool allowLoops)
        {
            IMySlimBlock first = firstGrid.GetCubeBlock(firstCell);
            IMySlimBlock second = secondGrid.MarkedForClose ? null : secondGrid.GetCubeBlock(secondCell);
            if (first == null || second == null || first.FatBlock == null || second.FatBlock == null)
            {
                context.Outcome = JobOutcome.Failed("A part is gone");
                return new JobStep[0];
            }

            return LinkEdit.Run(context, first.FatBlock, second.FatBlock, force, allowLoops);
        }

        [NetworkCallback(typeof(UnlinkJobPacket), NetworkCallbackFilter.IsServer)]
        internal static void OnUnlinkJob(ReceivedPacketEventArgs args)
        {
            var job = args.UnWrap<UnlinkJobPacket>();
            if (job == null)
                return;
            IMyCubeGrid grid;
            string denied;
            if (!TryGetEditableGrid(args.SenderId, job.GridId, out grid, out denied) ||
                !CanEditGroup(args.SenderId, grid, out denied))
            {
                Reply(args.SenderId, job.RequestId, false, JobOutcome.Failed(denied));
                return;
            }

            Vector3I cell = job.Cell;
            Run(args.SenderId, job.RequestId, grid, context => Unlink(context, grid, cell));
        }

        static IEnumerable<JobStep> Unlink(JobContext context, IMyCubeGrid grid, Vector3I cell)
        {
            IMySlimBlock block = grid.GetCubeBlock(cell);
            if (block == null || block.FatBlock == null)
            {
                context.Outcome = JobOutcome.Failed("The part is gone");
                return new JobStep[0];
            }

            return LinkEdit.Unlink(context, block.FatBlock);
        }

        // Move, Link and Unlink reach every grid joined to the one picked: none of them may be an enemy's.
        static bool CanEditGroup(ulong sender, IMyCubeGrid grid, out string denied)
        {
            denied = null;
            if (MyAPIGateway.Session.GetUserPromoteLevel(sender) >= MyPromoteLevel.SpaceMaster)
                return true;
            var group = new List<IMyCubeGrid>();
            MyAPIGateway.GridGroups.GetGroup(grid, GridLinkTypeEnum.Physical, group);
            foreach (IMyCubeGrid member in group)
            {
                if (!IsEnemyGrid(sender, member))
                    continue;
                denied = "A grid joined to this one belongs to an enemy";
                return false;
            }

            return true;
        }

        // Angel places blocks off the grid, but not across the world.
        static bool IsNearGrid(IMyCubeGrid grid, Vector3I cell)
        {
            Vector3I below = grid.Min - cell;
            Vector3I above = cell - grid.Max;
            return Vector3I.Max(below, above).AbsMax() < MAX_SOURCE_EXTENT;
        }

        [NetworkCallback(typeof(PlacerInputPacket), NetworkCallbackFilter.IsServer)]
        internal static void OnPlacerInput(ReceivedPacketEventArgs args)
        {
            var request = args.UnWrap<PlacerInputPacket>();
            long identity = MyAPIGateway.Players.TryGetIdentityId(args.SenderId);
            if (request == null || identity == 0)
                return;
            string denied;
            bool allowed = CanUseTools(args.SenderId, out denied);
            // enabled: the control works; the call raises a broadcast that the sender's game applies to itself.
            MyVisualScriptLogicProvider.SetPlayerInputBlacklistState(MyControlsSpace.PRIMARY_TOOL_ACTION.String,
                identity, !(allowed && request.BlockPlace));
            MyVisualScriptLogicProvider.SetPlayerInputBlacklistState(MyControlsSpace.SECONDARY_TOOL_ACTION.String,
                identity, !(allowed && request.BlockRemove));
        }

        // The client moves its character itself (NoClip); the server's copy follows, so it is not pulled back. The
        // client reports every few frames; at the spectator's top speed (800 km/s) that is far apart, and only
        // players with creative tools may NoClip, who can go anywhere anyway: this only rejects nonsense.
        const double MAX_PHASE = 100000.0;

        [NetworkCallback(typeof(PhasePacket), NetworkCallbackFilter.IsServer)]
        internal static void OnPhase(ReceivedPacketEventArgs args)
        {
            var request = args.UnWrap<PhasePacket>();
            string denied;
            if (request == null || args.SenderId == MyAPIGateway.Multiplayer.MyId ||
                !CanUseTools(args.SenderId, out denied))
                return;
            IMyPlayer player = HumanPlayers.Find(args.SenderId);
            var character = player != null ? player.Character : null;
            Vector3D position = request.Position;
            if (character == null || character.IsDead ||
                Vector3D.Distance(character.GetPosition(), position) > MAX_PHASE)
                return;
            MatrixD world = character.WorldMatrix;
            world.Translation = position;
            character.Teleport(world);
        }

        [NetworkCallback(typeof(UndoJobPacket), NetworkCallbackFilter.IsServer)]
        internal static void OnUndoJob(ReceivedPacketEventArgs args)
        {
            var job = args.UnWrap<UndoJobPacket>();
            if (job == null)
                return;
            string denied;
            if (!CanUseTools(args.SenderId, out denied))
            {
                Reply(args.SenderId, job.RequestId, true, JobOutcome.Failed(denied));
                return;
            }

            UndoHistory history = GetHistory(args.SenderId);
            Func<JobContext, IEnumerable<JobStep>> apply = job.Redo
                ? (Func<JobContext, IEnumerable<JobStep>>)history.Redo
                : history.Undo;
            if (!JobRunner.Enqueue(args.SenderId, job.RequestId, true, history, apply))
                Reply(args.SenderId, job.RequestId, true, JobOutcome.Failed(BUSY));
        }

        [NetworkCallback(typeof(RegionBuildJobPacket), NetworkCallbackFilter.IsServer)]
        internal static void OnRegionBuildJob(ReceivedPacketEventArgs args)
        {
            var job = args.UnWrap<RegionBuildJobPacket>();
            IMyCubeGrid grid;
            List<BoundingBoxI> regions;
            if (job == null || !TryGetRegionJob(args.SenderId, job, out grid, out regions))
                return;

            ulong sender = args.SenderId;
            var operation = (RegionBuild)job.Operation;
            string denied = null;
            MyStringHash skin = MyStringHash.NullOrEmpty;
            MyCubeBlockDefinition block = null, from = null;
            bool fills = operation == RegionBuild.Fill || operation == RegionBuild.FillGaps ||
                         operation == RegionBuild.FillUnreachable;
            int widest = operation == RegionBuild.Hollow ? RegionCells.MAX_WALL : RegionCells.MAX_GAP;
            Vector3 color = job.ColorMaskHsv;
            if (!Enum.IsDefined(typeof(RegionBuild), job.Operation) || !Enum.IsDefined(typeof(FillMode), job.FillMode) ||
                !IsValidColor(color) ||
                (operation == RegionBuild.Hollow || operation == RegionBuild.FillGaps) &&
                (job.Width < 1 || job.Width > widest))
                denied = "Invalid job";
            else if ((fills || operation == RegionBuild.Replace) &&
                     !TryGetBuildable(sender, job.TypeId, job.SubtypeId, grid, out block, out denied))
                denied = denied ?? "Invalid job";
            else if (fills && block.Size != Vector3I.One)
                denied = "Selections are filled with one-cell blocks";
            else if (fills && !TryGetSkin(sender, job.SkinSubtypeId, out skin))
                denied = "That skin is not yours to use";
            else if (operation == RegionBuild.Replace && !TryGetDefinition(job.FromTypeId, job.FromSubtypeId, out from))
                denied = "Unknown block";
            if (denied != null)
            {
                Reply(sender, job.RequestId, false, JobOutcome.Failed(denied));
                return;
            }

            var edit = new RegionBuildEdit
            {
                Grid = grid, Regions = regions, Operation = operation, FillMode = (FillMode)job.FillMode,
                KeepExisting = job.KeepExisting, Width = job.Width, ArmorOnly = job.ArmorOnly, ToHeavy = job.ToHeavy,
                UseSymmetry = job.UseSymmetry, Block = block, From = from, Color = color, Skin = skin,
                Identity = MyAPIGateway.Players.TryGetIdentityId(sender),
                Usable = definition => definition.Public && definition.Enabled &&
                                       MyAPIGateway.DLC.HasDefinitionDLC(definition, sender)
            };
            Build(sender, job, grid, edit.Run);
        }

        [NetworkCallback(typeof(RegionPaintJobPacket), NetworkCallbackFilter.IsServer)]
        internal static void OnRegionPaintJob(ReceivedPacketEventArgs args)
        {
            var job = args.UnWrap<RegionPaintJobPacket>();
            IMyCubeGrid grid;
            List<BoundingBoxI> regions;
            if (job == null || !TryGetRegionJob(args.SenderId, job, out grid, out regions))
                return;

            List<Vector3> colors, others;
            if (!TryGetColors(job.Colors, out colors) || !TryGetColors(job.OtherColors, out others) ||
                !IsValidPainting(job, colors.Count, others.Count))
            {
                Reply(args.SenderId, job.RequestId, false, JobOutcome.Failed("Invalid job"));
                return;
            }

            MyStringHash skin = MyStringHash.NullOrEmpty;
            if (job.SetSkin && !TryGetSkin(args.SenderId, job.SkinSubtypeId, out skin))
            {
                Reply(args.SenderId, job.RequestId, false, JobOutcome.Failed("That skin is not yours to use"));
                return;
            }

            var edit = new RegionPaintEdit
            {
                Grid = grid, Regions = regions, Operation = (RegionPainting)job.Operation, ArmorOnly = job.ArmorOnly,
                UseSymmetry = job.UseSymmetry, Colors = colors, OtherColors = others,
                Positions = job.Positions,
                Skin = job.SetSkin && job.Operation == (int)RegionPainting.Paint ? skin.String ?? "" : null,
                Identity = MyAPIGateway.Players.TryGetIdentityId(args.SenderId),
                Space = new GradientSpace
                {
                    Shape = (GradientShape)job.Shape, Direction = new SphereAngles(job.Azimuth, job.Elevation),
                    Scale = job.Stretch, Offset = job.Offset
                },
                Image = job.Operation == (int)RegionPainting.Image
                    ? new ImageMap(job.ImageWidth, job.ImageHeight, job.ImagePixels)
                    : null,
                ImageAspect = job.ImageAspect,
                ImageSpace = new ImageSpace
                {
                    Projection = (ImageProjection)job.Projection, Fit = (ImageFit)job.Fit, Scale = job.Stretch,
                    Direction = new SphereAngles(job.Azimuth, job.Elevation), Rotation = job.Rotation,
                    Offset = new Vector2(job.Offset.X, job.Offset.Y), Mirror = job.Mirror, Repeat = job.Repeat
                },
                AcrossGrid = job.AcrossGrid, BlendMode = (BlendMode)job.BlendMode, Opacity = job.Opacity,
                Method = (GradientMethod)job.Method, Steps = job.Steps, Noise = (NoiseKind)job.Noise, Scale = job.Scale,
                Octaves = job.Octaves, Seed = job.Seed, Coverage = job.Coverage, Mix = job.Mix,
                Strength = job.Strength, Dither = job.Dither,
                Shade = new ShadeSettings
                {
                    Sun = job.Sun, FromPoint = job.FromPoint, Light = job.Light, Ambient = job.Ambient,
                    Occlusion = job.Occlusion
                }
            };
            Run(args.SenderId, job.RequestId, grid, edit.Run);
        }

        // The grid and the selection of an operation; answers the sender itself when they will not do.
        static bool TryGetRegionJob(ulong sender, IRegionJobPacket job, out IMyCubeGrid grid,
            out List<BoundingBoxI> regions)
        {
            regions = new List<BoundingBoxI>();
            string denied;
            if (TryGetEditableGrid(sender, job.GridId, out grid, out denied) && !TryGetRegions(job, grid, regions))
                denied = "Invalid job";
            if (denied == null)
                return true;
            Reply(sender, job.RequestId, false, JobOutcome.Failed(denied));
            return false;
        }

        static bool TryGetRegions(IRegionJobPacket job, IMyCubeGrid grid, List<BoundingBoxI> regions)
        {
            int count = job.RegionMins != null ? job.RegionMins.Count : 0;
            if (count == 0 || count > RegionLimits.MAX_REGIONS || job.RegionMaxes == null ||
                job.RegionMaxes.Count != count)
                return false;
            for (int i = 0; i < count; i++)
            {
                var region = new BoundingBoxI(job.RegionMins[i], job.RegionMaxes[i]);
                if (!IsValidBox(region) || !IsNearGrid(grid, region.Min) || !IsNearGrid(grid, region.Max))
                    return false;
                regions.Add(region);
            }
            return CellBoxes.Volume(regions) <= RegionLimits.MAX_CELLS &&
                   CellBoxes.Volume(CellBoxes.Bounds(regions)) <= RegionLimits.MAX_BOUNDS;
        }

        static bool TryGetColors(List<SerializableVector3> packed, out List<Vector3> colors)
        {
            colors = new List<Vector3>();
            if (packed == null)
                return true;
            if (packed.Count > RegionLimits.MAX_PALETTE)
                return false;
            foreach (SerializableVector3 color in packed)
            {
                if (!IsValidColor(color))
                    return false;
                colors.Add(color);
            }
            return true;
        }

        static bool IsValidPainting(RegionPaintJobPacket job, int colors, int others)
        {
            if (!IsShare(job.Coverage) || !IsShare(job.Strength) || !IsShare(job.Dither) || !IsShare(job.Ambient) ||
                !IsShare(job.Occlusion))
                return false;
            switch ((RegionPainting)job.Operation)
            {
                case RegionPainting.Paint:
                    return colors == 1 || colors == 0 && job.SetSkin;
                case RegionPainting.Gradient:
                    return IsValidRamp(job.Positions, colors) && Enum.IsDefined(typeof(GradientShape), job.Shape) &&
                           Enum.IsDefined(typeof(GradientMethod), job.Method) && job.Steps >= 0 &&
                           job.Steps <= RegionLimits.MAX_STEPS && IsValidPlacement(job);
                case RegionPainting.Image:
                    return IsValidImage(job) && IsValidPlacement(job) &&
                           Enum.IsDefined(typeof(ImageProjection), job.Projection) &&
                           Enum.IsDefined(typeof(ImageFit), job.Fit) && job.Rotation >= 0 && job.Rotation <= 360;
                case RegionPainting.Noise:
                    return colors == 1 && others <= 1 && Enum.IsDefined(typeof(NoiseKind), job.Noise) &&
                           job.Scale >= 1f && job.Scale <= RegionLimits.MAX_SCALE && job.Octaves >= 1 &&
                           job.Octaves <= RegionLimits.MAX_OCTAVES;
                case RegionPainting.Autoshade:
                    return colors == 1 && ((Vector3)job.Light).IsValid();
                case RegionPainting.Palette:
                    return colors > 0 && colors == others;
                default:
                    return false;
            }
        }

        static bool IsValidPlacement(RegionPaintJobPacket job)
        {
            var offset = (Vector3)job.Offset;
            return Enum.IsDefined(typeof(BlendMode), job.BlendMode) && IsShare(job.Opacity) &&
                   new SphereAngles(job.Azimuth, job.Elevation).IsValid && job.Stretch >= 0.01f &&
                   job.Stretch <= RegionLimits.MAX_STRETCH && offset.IsValid() && Vector3.Abs(offset).Max() <= 1f;
        }

        static bool IsValidImage(RegionPaintJobPacket job)
        {
            return job.ImageWidth >= 1 && job.ImageWidth <= RegionLimits.MAX_IMAGE && job.ImageHeight >= 1 &&
                   job.ImageHeight <= RegionLimits.MAX_IMAGE && job.ImagePixels != null &&
                   job.ImagePixels.Length == job.ImageWidth * job.ImageHeight * 4 && job.ImageAspect >= 0.0001f &&
                   job.ImageAspect <= 10000f;
        }

        static bool IsValidRamp(List<float> positions, int colors)
        {
            if (colors < ColorRamp.MIN_STOPS || colors > ColorRamp.MAX_STOPS || positions == null ||
                positions.Count != colors)
                return false;
            for (int i = 0; i < colors; i++)
                if (!IsShare(positions[i]) || i > 0 && positions[i] < positions[i - 1])
                    return false;
            return true;
        }

        // False for NaN too.
        static bool IsShare(float value)
        {
            return value >= 0f && value <= 1f;
        }

        // Jobs wait their turn: the grid is checked again when one starts.
        static void Build(ulong sender, IBuildJobPacket job, IMyCubeGrid grid,
            Func<JobContext, IEnumerable<JobStep>> edit)
        {
            bool leaveUnsupported = job.LeaveUnsupported;
            Run(sender, job.RequestId, grid, context =>
            {
                context.LeaveUnsupported = leaveUnsupported;
                return edit(context);
            });
        }

        static void Run(ulong sender, string requestId, IMyCubeGrid grid, Func<JobContext, IEnumerable<JobStep>> edit)
        {
            if (!JobRunner.Enqueue(sender, requestId, false, GetHistory(sender), context =>
                    grid.MarkedForClose ? GridGone(context) : edit(context)))
                Reply(sender, requestId, false, JobOutcome.Failed(BUSY));
        }

        static IEnumerable<JobStep> GridGone(JobContext context)
        {
            context.Outcome = JobOutcome.Failed("The grid is gone");
            yield break;
        }

        static void ReportStillWorking(ulong sender, string requestId)
        {
            NetworkManager.Instance.TransmitToPlayer(new JobStillWorkingPacket { RequestId = requestId }, sender, true);
        }

        static void ReportStep(ulong sender, string requestId, int step, int steps)
        {
            NetworkManager.Instance.TransmitToPlayer(
                new JobStepPacket { RequestId = requestId, Step = step, Steps = steps }, sender, true);
        }

        static void Reply(ulong sender, string requestId, bool isUndo, JobOutcome outcome)
        {
            UndoHistory history;
            if (Histories.TryGetValue(sender, out history))
                history.Prune(DateTime.UtcNow);
            var result = new JobResultPacket
            {
                RequestId = requestId,
                Success = outcome.Success,
                IsUndo = isUndo,
                Message = outcome.Message ?? string.Empty,
                IsError = outcome.IsError,
                Asks = outcome.Asks,
                UndoCount = history != null ? history.Count : 0,
                RedoCount = history != null ? history.RedoCount : 0
            };
            // sendToSender: the local player of an offline game or listen host is the server itself.
            NetworkManager.Instance.TransmitToPlayer(result, sender, true);
        }

        static UndoHistory GetHistory(ulong sender)
        {
            UndoHistory history;
            if (!Histories.TryGetValue(sender, out history))
                Histories[sender] = history = new UndoHistory(sender);
            return history;
        }

        // Creative rights as the game grants them: a creative world, or space master and up (creative tools).
        internal static bool CanUseTools(ulong sender, out string denied)
        {
            denied = null;
            if (MyAPIGateway.Players.TryGetIdentityId(sender) == 0)
            {
                denied = "Unknown player";
                return false;
            }

            if (MyAPIGateway.Session.CreativeMode ||
                MyAPIGateway.Session.GetUserPromoteLevel(sender) >= MyPromoteLevel.SpaceMaster)
                return true;
            denied = "The toolkit needs creative mode or creative tools";
            return false;
        }

        static bool TryGetEditableGrid(ulong sender, long gridId, out IMyCubeGrid grid, out string denied)
        {
            grid = null;
            if (!CanUseTools(sender, out denied))
                return false;

            IMyEntity entity;
            grid = MyAPIGateway.Entities.TryGetEntityById(gridId, out entity) ? entity as IMyCubeGrid : null;
            // Projections have no physics: they are not real blocks to edit.
            if (grid == null || grid.MarkedForClose || grid.Physics == null)
            {
                denied = "The grid is gone";
                return false;
            }

            if (MyAPIGateway.Session.GetUserPromoteLevel(sender) >= MyPromoteLevel.SpaceMaster)
                return true;
            if (IsEnemyGrid(sender, grid))
            {
                denied = "This grid belongs to an enemy";
                return false;
            }

            return true;
        }

        static bool IsEnemyGrid(ulong sender, IMyCubeGrid grid)
        {
            if (grid.BigOwners.Count == 0)
                return false;
            IMyPlayer player = HumanPlayers.Find(sender);
            if (player == null)
                return true;
            foreach (long owner in grid.BigOwners)
                if (player.GetRelationTo(owner) != MyRelationsBetweenPlayerAndBlock.Enemies)
                    return false;
            return true;
        }

        static bool TryGetRotation(PlacementJobPacket job, out GridRotation rotation)
        {
            Vector3I x = job.RotationX, y = job.RotationY, z = job.RotationZ;
            rotation = new GridRotation(x, y, z);
            return IsUnitAxis(x) && IsUnitAxis(y) && IsUnitAxis(z) && Math.Abs(rotation.Determinant) == 1;
        }

        static bool TryGetOffsets(PlacementJobPacket job, List<Vector3I> offsets)
        {
            if (job.Offsets == null || job.Offsets.Count == 0 || job.Offsets.Count > MAX_COPIES)
                return false;
            foreach (SerializableVector3I offset in job.Offsets)
            {
                Vector3I value = offset;
                if (Vector3I.Abs(value).AbsMax() > MAX_OFFSET)
                    return false;
                offsets.Add(value);
            }

            return true;
        }

        static bool IsValidBox(BoundingBoxI box)
        {
            Vector3I size = box.Max - box.Min;
            return size.X >= 0 && size.Y >= 0 && size.Z >= 0 && size.AbsMax() < MAX_SOURCE_EXTENT;
        }

        static bool IsValidColor(Vector3 colorMaskHsv)
        {
            return colorMaskHsv.IsValid() && colorMaskHsv.X >= 0f && colorMaskHsv.X <= 1f &&
                   Math.Abs(colorMaskHsv.Y) <= 1f && Math.Abs(colorMaskHsv.Z) <= 1f;
        }

        static bool IsUnitAxis(Vector3I v)
        {
            return Math.Abs(v.X) + Math.Abs(v.Y) + Math.Abs(v.Z) == 1;
        }
    }
}
