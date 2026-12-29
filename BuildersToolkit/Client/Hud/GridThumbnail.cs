using System;
using System.Collections.Generic;
using Adk.Utils;
using BuildersToolkit.Client.Editing;
using Sandbox.Game.Entities;
using Sandbox.Game.Lights;
using Sandbox.ModAPI;
using VRage;
using VRage.Game;
using VRage.Game.Entity;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRage.ObjectBuilders;
using VRage.Utils;
using VRageMath;
using VRageRender;

namespace BuildersToolkit.Client.Hud
{
    /// <summary>
    /// A small 3D model of some blocks shown in a screen rectangle, over the world: a plate half a metre in front of
    /// the camera covers the rectangle, and a scaled-down, client-only copy of the blocks floats just in front of it.
    /// Nothing in the world can come between the camera and something that close, and the screen-space HUD draws over
    /// both, so a view with no background over the rectangle frames it.
    /// </summary>
    public sealed class GridThumbnail : IDisposable
    {
        const double PLATE_DISTANCE = 0.5;
        // The model, at any turn, fills this share of the rectangle, and its back stays this share of the way to the
        // plate.
        const double FIT = 0.9;
        const double PLATE_CLEARANCE = 0.95;
        const double TILT = 0.35;
        const int SUBPART_FRAMES = 60;
        // The fit checks the box's corners at this many spins, refined in this many halvings.
        const int FIT_SPINS = 32;
        const int FIT_STEPS = 20;
        // Closer than the camera's near plane would cut into the model.
        const double NEAR = 0.06;
        // A light rig of its own, many times brighter than the sun or the surroundings at that size, so the model looks
        // the same in a lit hangar or in a ship's shadow. Distances in model radii.
        const double LIGHT_DISTANCE = 4;
        const float LIGHT_RANGE = 10f;
        const float KEY_INTENSITY = 5f;
        const float FILL_INTENSITY = 2f;

        static readonly MyStringId PlateMaterial = MyStringId.GetOrCompute("Square");

        readonly List<MyEntity> _subparts = new List<MyEntity>();
        readonly List<uint> _pushedParents = new List<uint>();
        readonly List<MyEntity> _turretParts = new List<MyEntity>();
        IMyCubeGrid _grid;
        MyLight _key;
        MyLight _fill;
        BoundingBoxD _localBox;
        MatrixD _orientation = MatrixD.Identity;
        readonly List<Vector3D> _fitPoints = new List<Vector3D>();
        Vector4D _fitRect;
        double _fitScale;
        double _fitDepth;
        int _generation;
        int _subpartFrames;
        bool _hidden;

        public bool IsShown => _grid != null;

        /// <summary>
        /// Builds the model from <paramref name="blocks"/> (cells of a <paramref name="size"/> grid), replacing any
        /// shown before. The copies are prepared like <see cref="BlockPreview"/>'s; the model appears once it is built.
        /// </summary>
        /// <param name="seen">
        /// The blocks' grid as the player saw it, in the camera's frame: the model faces the same way, turned to the
        /// nearest square angle.
        /// </param>
        public void Show(MyCubeSize size, List<MyObjectBuilder_CubeBlock> blocks, MatrixD seen)
        {
            Clear();
            _orientation = NearestAxisTurn(seen);
            _fitRect = default(Vector4D);
            var camera = MyAPIGateway.Session?.Camera;
            if (camera == null || blocks.Count == 0)
                return;
            var builder = new MyObjectBuilder_CubeGrid
            {
                GridSizeEnum = size,
                IsStatic = false,
                CreatePhysics = false,
                DestructibleBlocks = false,
                PersistentFlags = MyPersistentEntityFlags2.InScene,
                PositionAndOrientation = new MyPositionAndOrientation(camera.WorldMatrix)
            };
            foreach (var copy in blocks)
            {
                BlockPreview.PrepareCopy(copy);
                builder.CubeBlocks.Add(copy);
            }

            int generation = ++_generation;
            try
            {
                MyAPIGateway.Entities.RemapObjectBuilder(builder);
                MyAPIGateway.Entities.CreateFromObjectBuilderParallel(builder, false,
                    entity => OnCreated(entity, generation));
            }
            catch (Exception e)
            {
                LogHelper.Log(MyLogSeverity.Warning, "BuildersToolkit: could not create the grid thumbnail: " + e);
            }
        }

        /// <summary>
        /// Places the plate over <paramref name="plate"/> and the model inside <paramref name="model"/> (pixels in the
        /// camera's viewport), turned <paramref name="spin"/> radians about the screen's vertical; call every frame
        /// while shown, or hide it.
        /// </summary>
        /// <param name="plateColor">Premultiplied by its alpha, as the post-processed billboards blend.</param>
        public void Draw(RectangleF plate, RectangleF model, double spin, Vector4 plateColor)
        {
            if (_grid == null)
                return;
            if (_grid.Closed)
            {
                _grid = null;
                return;
            }
            var camera = MyAPIGateway.Session?.Camera;
            if (camera == null)
                return;
            SetHidden(false);

            DrawPlate(plate, plateColor);

            MatrixD view = camera.WorldMatrix;
            Vector2 viewport = camera.ViewportSize;
            double tanV = Math.Tan(MathHelper.ToRadians(camera.FieldOfViewAngle) / 2);
            double tanH = tanV * viewport.X / viewport.Y;

            MatrixD world = Place(view, ToTangent(model, viewport, tanH, tanV), spin);
            _grid.WorldMatrix = world;
            Light(view, Vector3D.Transform(_localBox.Center, world), _localBox.HalfExtents.Length() * _fitScale);

            if (_subpartFrames > 0)
            {
                _subpartFrames--;
                FixParentedSubparts(ref world);
                ShowTurretParts();
            }
        }

        /// <param name="color">Premultiplied by its alpha, as the post-processed billboards blend.</param>
        public static void DrawPlate(RectangleF plate, Vector4 color)
        {
            var camera = MyAPIGateway.Session?.Camera;
            if (camera == null)
                return;
            MatrixD view = camera.WorldMatrix;
            Vector2 viewport = camera.ViewportSize;
            double tanV = Math.Tan(MathHelper.ToRadians(camera.FieldOfViewAngle) / 2);
            double tanH = tanV * viewport.X / viewport.Y;
            Vector4D plateRay = ToTangent(plate, viewport, tanH, tanV);
            var plateCenter = view.Translation + PLATE_DISTANCE * (view.Forward + view.Right * plateRay.X + view.Up * plateRay.Y);
            MyTransparentGeometry.AddBillboardOriented(PlateMaterial, color, plateCenter,
                (Vector3)view.Left, (Vector3)view.Up, (float)(PLATE_DISTANCE * plateRay.Z),
                (float)(PLATE_DISTANCE * plateRay.W), Vector2.Zero, MyBillboard.BlendTypeEnum.PostPP);
        }

        // Left alone, the model would stay where the camera last was.
        public void Hide()
        {
            if (_grid != null && !_grid.Closed)
                SetHidden(true);
            SwitchLights(false);
        }

        public void Clear()
        {
            _generation++;
            if (_grid != null && !_grid.Closed)
                _grid.Close();
            _grid = null;
            RemoveLights();
            _subparts.Clear();
            _pushedParents.Clear();
            _turretParts.Clear();
        }

        public void Dispose()
        {
            Clear();
        }

        void OnCreated(IMyEntity entity, int generation)
        {
            if (entity == null)
                return;
            if (generation != _generation)
            {
                entity.Close();
                return;
            }

            entity.Save = false;
            entity.Flags &= ~EntityFlags.Sync;
            entity.Render.CastShadows = false;
            // A preview grid is left out of explosions, weather, targeting, safe zones and the trash cleaner.
            ((MyCubeGrid)entity).IsPreview = true;
            _grid = (IMyCubeGrid)entity;
            BlockPreview.FixBounds(_grid);
            _localBox = entity.LocalAABB;
            _fitRect = default(Vector4D);
            // Added while visible: blocks get their render objects only when the grid is visible as they enter the
            // scene, and showing it later does not create them. Then out of sight until the first draw places it.
            _hidden = false;
            MyAPIGateway.Entities.AddEntity(entity);
            SetHidden(true);
            CollectSubparts();
        }

        void SetHidden(bool hidden)
        {
            if (_hidden == hidden)
                return;
            _hidden = hidden;
            _grid.Visible = !hidden;
            // A preview grid keeps its turrets' parts hidden (see ShowTurretParts): shown again, they need one more pass.
            if (!hidden)
                _subpartFrames = Math.Max(_subpartFrames, 1);
        }

        void Light(MatrixD view, Vector3D centre, double radius)
        {
            Vector3D toCamera = Vector3D.Normalize(view.Translation - centre);
            if (_key == null)
            {
                _key = AddLight(KEY_INTENSITY);
                _fill = AddLight(FILL_INTENSITY);
            }
            PlaceLight(_key, centre + Vector3D.Normalize(toCamera + view.Up + view.Left) * radius * LIGHT_DISTANCE, radius);
            PlaceLight(_fill, centre + Vector3D.Normalize(toCamera + view.Right - view.Up * 0.3) * radius * LIGHT_DISTANCE,
                radius);
        }

        static MyLight AddLight(float intensity)
        {
            MyLight light = MyLights.AddLight();
            light.Start("BuildersToolkit thumbnail");
            light.Color = Color.White;
            light.Intensity = intensity;
            light.Falloff = 1f;
            return light;
        }

        static void PlaceLight(MyLight light, Vector3D position, double radius)
        {
            light.Position = position;
            light.Range = (float)(radius * LIGHT_RANGE);
            light.LightOn = true;
            light.UpdateLight();
        }

        void SwitchLights(bool on)
        {
            if (_key == null)
                return;
            _key.LightOn = on;
            _key.UpdateLight();
            _fill.LightOn = on;
            _fill.UpdateLight();
        }

        void RemoveLights()
        {
            if (_key == null)
                return;
            MyLights.RemoveLight(_key);
            MyLights.RemoveLight(_fill);
            _key = null;
            _fill = null;
        }

        // (x, y) of the rectangle's centre and (x, y) of its half-size, in tangent space: a point (x, y) lies on the
        // ray forward + right * x + up * y.
        static Vector4D ToTangent(RectangleF rect, Vector2 viewport, double tanH, double tanV)
        {
            double x0 = (rect.X / viewport.X * 2 - 1) * tanH;
            double x1 = ((rect.X + rect.Width) / viewport.X * 2 - 1) * tanH;
            double y0 = (1 - rect.Y / viewport.Y * 2) * tanV;
            double y1 = (1 - (rect.Y + rect.Height) / viewport.Y * 2) * tanV;
            return new Vector4D((x0 + x1) / 2, (y0 + y1) / 2, Math.Abs(x1 - x0) / 2, Math.Abs(y1 - y0) / 2);
        }

        // On the ray through the rectangle's centre, as large as fits it at any spin, and in front of the plate. Facing
        // along that ray, upright on the screen: the model is seen as from straight ahead wherever the rectangle is,
        // and reads the same wherever the player looks.
        MatrixD Place(MatrixD view, Vector4D rect, double spin)
        {
            // In the camera's frame: forward is -Z.
            Vector3D ray = Vector3D.Normalize(new Vector3D(rect.X, rect.Y, -1));
            MatrixD facing = MatrixD.CreateWorld(Vector3D.Zero, ray, Vector3D.Normalize(Vector3D.Up - ray.Y * ray));
            double back = PLATE_DISTANCE / -ray.Z * PLATE_CLEARANCE;
            if (rect != _fitRect)
            {
                _fitRect = rect;
                _fitScale = FitScale(rect, ray, facing, back, out _fitDepth);
            }

            MatrixD turn = _orientation * MatrixD.CreateRotationY(spin) * MatrixD.CreateRotationX(TILT) * facing;
            MatrixD camera = view;
            camera.Translation = Vector3D.Zero;
            Vector3D centre = ray * (back - _fitScale * _fitDepth);
            return MatrixD.CreateTranslation(-_localBox.Center) * MatrixD.CreateScale(_fitScale) * turn *
                   MatrixD.CreateTranslation(centre) * camera * MatrixD.CreateTranslation(view.Translation);
        }

        // The largest scale at which the model's box, at every spin, stays inside the rectangle (shrunk by FIT) and,
        // pushed back against the plate, in front of it. depth: how far the box reaches behind its centre, at scale 1.
        double FitScale(Vector4D rect, Vector3D ray, MatrixD facing, double back, out double depth)
        {
            _fitPoints.Clear();
            depth = 0;
            Vector3D half = _localBox.HalfExtents;
            for (int i = 0; i < FIT_SPINS; i++)
            {
                MatrixD turn = _orientation * MatrixD.CreateRotationY(MathHelper.TwoPi * i / FIT_SPINS) *
                               MatrixD.CreateRotationX(TILT) * facing;
                for (int corner = 0; corner < 8; corner++)
                {
                    var point = new Vector3D((corner & 1) == 0 ? -half.X : half.X, (corner & 2) == 0 ? -half.Y : half.Y,
                        (corner & 4) == 0 ? -half.Z : half.Z);
                    point = Vector3D.TransformNormal(point, turn);
                    depth = Math.Max(depth, Vector3D.Dot(point, ray));
                    _fitPoints.Add(point);
                }
            }

            double low = 0, high = back / Math.Max(_localBox.HalfExtents.Length(), 0.001);
            for (int step = 0; step < FIT_STEPS; step++)
            {
                double scale = (low + high) / 2;
                if (Fits(rect, ray, back, depth, scale))
                    low = scale;
                else
                    high = scale;
            }
            return low;
        }

        bool Fits(Vector4D rect, Vector3D ray, double back, double depth, double scale)
        {
            Vector3D centre = ray * (back - scale * depth);
            foreach (var point in _fitPoints)
            {
                Vector3D p = centre + point * scale;
                if (p.Z > -NEAR)
                    return false;
                if (Math.Abs(p.X / -p.Z - rect.X) > rect.Z * FIT || Math.Abs(p.Y / -p.Z - rect.Y) > rect.W * FIT)
                    return false;
            }
            return true;
        }

        static MatrixD NearestAxisTurn(MatrixD rotation)
        {
            Vector3 forward = Base6Directions.GetVector(Base6Directions.GetClosestDirection((Vector3)rotation.Forward));
            Vector3D up = rotation.Up - Vector3D.Dot(rotation.Up, forward) * (Vector3D)forward;
            return MatrixD.CreateWorld(Vector3D.Zero, forward,
                Base6Directions.GetVector(Base6Directions.GetClosestDirection((Vector3)up)));
        }

        void CollectSubparts()
        {
            var blocks = new List<IMySlimBlock>();
            _grid.GetBlocks(blocks, b => b.FatBlock != null);
            foreach (var block in blocks)
            {
                int first = _subparts.Count;
                Collect((MyEntity)block.FatBlock);
                if (block.FatBlock is IMyLargeTurretBase)
                    for (int i = first; i < _subparts.Count; i++)
                        _turretParts.Add(_subparts[i]);
            }
            _subpartFrames = SUBPART_FRAMES;
        }

        void Collect(MyEntity entity)
        {
            foreach (var subpart in entity.Subparts.Values)
            {
                _subparts.Add(subpart);
                _pushedParents.Add(uint.MaxValue);
                Collect(subpart);
            }
        }

        // Doors and turrets hang their render object on the grid's render cell in their first update and send a
        // relative transform only when they move; the one the renderer derives from a full-size subpart and a scaled
        // grid draws them at full size. A transform relative to the grid holds at any scale: once per parent.
        void FixParentedSubparts(ref MatrixD gridWorld)
        {
            MatrixD gridInverse = MatrixD.Invert(gridWorld);
            for (int i = 0; i < _subparts.Count; i++)
            {
                var subpart = _subparts[i];
                uint[] parents = subpart.Render.ParentIDs;
                if (parents == null || parents.Length == 0 || parents[0] == uint.MaxValue ||
                    parents[0] == _pushedParents[i])
                    continue;
                Matrix local = subpart.PositionComp.WorldMatrixRef * gridInverse;
                subpart.Render.UpdateRenderObjectLocal(local);
                _pushedParents[i] = parents[0];
            }
        }

        // On a preview grid a turret's barrel hides its entity (MyLargeBarrelBase.UpdatePreviewState), the turret's
        // head and barrel with it; the thumbnail shows the whole turret.
        void ShowTurretParts()
        {
            foreach (var part in _turretParts)
                if (!part.Render.Visible)
                    part.Render.Visible = true;
        }
    }
}
