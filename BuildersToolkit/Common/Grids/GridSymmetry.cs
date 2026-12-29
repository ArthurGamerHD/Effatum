using System.Collections.Generic;
using VRage.Game.ModAPI;
using VRageMath;

namespace BuildersToolkit.Common.Grids
{
    /// <summary>
    /// The vanilla symmetry mode's mirrors of a grid: while symmetry is on (the player's cube builder UseSymmetry, which
    /// the client sends with each job) each set plane mirrors, and so does every combination of them (XY, YZ, XZ,
    /// XYZ), as MyCubeBuilderGizmo does.
    /// </summary>
    public static class GridSymmetry
    {
        public static void GetMirrors(IMyCubeGrid grid, bool useSymmetry, List<CellTransform> mirrors)
        {
            mirrors.Clear();
            if (grid == null || !useSymmetry)
                return;

            var planes = new List<CellTransform>(3);
            // Vanilla's MirrorBlockByPlane: c' = 2p - c, then one cell less on X and Y, one more on Z, for odd planes.
            if (grid.XSymmetryPlane.HasValue)
                planes.Add(Plane(Vector3I.UnitX, grid.XSymmetryPlane.Value.X, grid.XSymmetryOdd ? -1 : 0));
            if (grid.YSymmetryPlane.HasValue)
                planes.Add(Plane(Vector3I.UnitY, grid.YSymmetryPlane.Value.Y, grid.YSymmetryOdd ? -1 : 0));
            if (grid.ZSymmetryPlane.HasValue)
                planes.Add(Plane(Vector3I.UnitZ, grid.ZSymmetryPlane.Value.Z, grid.ZSymmetryOdd ? 1 : 0));

            // Every non-empty combination of the planes; mirrors on different axes commute.
            for (int mask = 1; mask < 1 << planes.Count; mask++)
            {
                var mirror = new CellTransform(GridRotation.Identity, Vector3I.Zero);
                for (int i = 0; i < planes.Count; i++)
                    if ((mask & (1 << i)) != 0)
                        mirror = mirror.Then(planes[i]);
                mirrors.Add(mirror);
            }
        }

        /// <summary>The box, and its image in each mirror.</summary>
        public static BoundingBoxI[] Regions(BoundingBoxI box, List<CellTransform> mirrors)
        {
            var regions = new BoundingBoxI[mirrors.Count + 1];
            regions[0] = box;
            for (int i = 0; i < mirrors.Count; i++)
                regions[i + 1] = mirrors[i].Transform(box.Min, box.Max);
            return regions;
        }

        static CellTransform Plane(Vector3I axis, int position, int oddShift)
        {
            return new CellTransform(GridRotation.Mirror(axis), axis * (2 * position + oddShift));
        }
    }
}
