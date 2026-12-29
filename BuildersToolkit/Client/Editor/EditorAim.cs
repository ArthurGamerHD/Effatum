using System;
using System.Collections.Generic;
using BuildersToolkit.Client.Building;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using VRageMath;

namespace BuildersToolkit.Client.Editor
{
    /// <summary>The block under the editor's cursor, on its context grid.</summary>
    sealed class EditorAim
    {
        const double REACH = 1000.0;

        static readonly List<IHitInfo> Hits = new List<IHitInfo>();

        public bool IsSet { get; private set; }

        /// <summary>The aimed block's cells, inclusive: a block of several cells is aimed at whole.</summary>
        public Vector3I Min { get; private set; }

        public Vector3I Max { get; private set; }

        /// <summary>Where the ray met the aimed block, in the world; while <see cref="IsSet"/>.</summary>
        public Vector3D HitPosition { get; private set; }

        /// <summary>The aimed face's normal, in the world; while <see cref="IsSet"/>.</summary>
        public Vector3D HitNormal { get; private set; }

        /// <summary>
        /// The nearest block under the cursor on any grid, the context grid's included; null when there is none or
        /// the cursor is off the world.
        /// </summary>
        public IMySlimBlock AnyBlock { get; private set; }

        /// <summary>The cell of <see cref="AnyBlock"/>'s grid the ray met, while it is set.</summary>
        public Vector3I AnyCell { get; private set; }

        /// <summary>Where the ray met <see cref="AnyBlock"/>, in the world, while it is set.</summary>
        public Vector3D AnyHitPosition { get; private set; }

        /// <summary>Whether <see cref="Ray"/> is there: the camera was.</summary>
        public bool HasRay { get; private set; }

        /// <summary>From the camera through the cursor, in the world; kept over the panels and during camera drags.</summary>
        public RayD Ray { get; private set; }

        /// <summary>The aimed face on <paramref name="grid"/>, the one last updated with; while <see cref="IsSet"/>.</summary>
        /// <param name="cell">The aimed block's cell behind the face.</param>
        /// <param name="face">The face's outward normal, a signed unit axis.</param>
        public void GetFace(IMyCubeGrid grid, out Vector3I cell, out Vector3I face)
        {
            Vector3D normal = Vector3D.TransformNormal(HitNormal, MatrixD.Transpose(grid.WorldMatrix));
            Vector3D abs = Vector3D.Abs(normal);
            face = abs.X >= abs.Y && abs.X >= abs.Z ? new Vector3I(Math.Sign(normal.X), 0, 0)
                : abs.Y >= abs.Z ? new Vector3I(0, Math.Sign(normal.Y), 0)
                : new Vector3I(0, 0, Math.Sign(normal.Z));
            cell = grid.WorldToGridInteger(HitPosition - HitNormal * grid.GridSize * 0.25);
        }

        public void Clear()
        {
            IsSet = false;
            AnyBlock = null;
            HasRay = false;
        }

        /// <param name="cursor">In window pixels.</param>
        /// <param name="free">Whether the cursor is on the world: the block under it is looked for only then.</param>
        public void Update(IMyCubeGrid grid, Vector2 cursor, bool free)
        {
            IsSet = false;
            AnyBlock = null;
            HasRay = false;
            var camera = MyAPIGateway.Session?.Camera;
            if (camera == null || MyAPIGateway.Physics == null)
                return;
            LineD line = camera.WorldLineFromScreen(cursor);
            Vector3D direction = Vector3D.Normalize(line.To - line.From);
            HasRay = true;
            Ray = new RayD(line.From, direction);
            if (!free)
                return;
            Hits.Clear();
            MyAPIGateway.Physics.CastRay(line.From, line.From + direction * REACH, Hits);
            // The nearest hit decides: another grid or the ground in front hides the context grid. The parked
            // character does not.
            foreach (IHitInfo hit in Hits)
            {
                if (hit.HitEntity is IMyCharacter)
                    continue;
                Vector3I cell;
                IMySlimBlock block = AimHit.GetBlock(hit, out cell);
                if (block != null)
                {
                    AnyBlock = block;
                    AnyCell = cell;
                    AnyHitPosition = hit.Position;
                }
                if (block != null && block.CubeGrid == grid)
                {
                    IsSet = true;
                    Min = block.Min;
                    Max = block.Max;
                    HitPosition = hit.Position;
                    HitNormal = hit.Normal;
                }
                break;
            }
            Hits.Clear();
        }
    }
}
