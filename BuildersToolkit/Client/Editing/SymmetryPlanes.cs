using VRage.Game;
using VRage.Game.ModAPI;
using VRage.Utils;
using VRageMath;
using VRageRender;

namespace BuildersToolkit.Client.Editing
{
    /// <summary>
    /// The grid's symmetry planes as the game draws them while its symmetry mode is on (MyCubeBuilder.DrawSymmetryPlane):
    /// X red, Y green, Z blue, a sheet through the plane as big as the grid's bounds plus a cell on every side. The game
    /// draws debug triangles, which mods cannot: these are the same quads as LDR billboards, drawn after tone mapping
    /// as debug draws are, so the scene's exposure does not dim them.
    /// </summary>
    public static class SymmetryPlanes
    {
        const float ALPHA = 0.1f;
        // The game's debug draws blend in linear space and billboards in sRGB, so the colour's 10% share is 0.1 encoded
        // to sRGB. Measured in game against the game's own triangles: the same pixels from black to white.
        const float SHARE = 0.35f;
        // An odd plane sits on the cell border; the game nudges it by a hair past half a cell.
        const float ODD_OFFSET = 0.50025f;

        static readonly MyStringId Material = MyStringId.GetOrCompute("Square");

        public static void Draw(IMyCubeGrid grid)
        {
            if (grid == null || !LocalSymmetry.IsOn)
                return;
            if (grid.XSymmetryPlane.HasValue)
                DrawPlane(grid, 0, grid.XSymmetryPlane.Value, grid.XSymmetryOdd);
            if (grid.YSymmetryPlane.HasValue)
                DrawPlane(grid, 1, grid.YSymmetryPlane.Value, grid.YSymmetryOdd);
            if (grid.ZSymmetryPlane.HasValue)
                DrawPlane(grid, 2, grid.ZSymmetryPlane.Value, grid.ZSymmetryOdd);
        }

        // As the game's: the plane's own axis keeps the plane's position (less the bounds' centre, which is added back
        // with the corners), the other two span the bounds grown by a cell. Z's odd nudge goes the other way, as in the
        // game.
        static void DrawPlane(IMyCubeGrid grid, int axis, Vector3I plane, bool odd)
        {
            BoundingBox bounds = grid.LocalAABB;
            float size = grid.GridSize;
            Vector3 center = plane * size;
            Vector3 half = bounds.HalfExtents + new Vector3(size);
            float offset = odd ? size * ODD_OFFSET : 0f;
            Vector3 a, b, c, d;
            Vector4 color;
            switch (axis)
            {
                case 0:
                    color = new Vector4(1f, 0f, 0f, ALPHA);
                    center = new Vector3(center.X - (bounds.Center.X + offset), 0f, 0f);
                    a = new Vector3(0f, half.Y, half.Z);
                    b = new Vector3(0f, -half.Y, half.Z);
                    c = new Vector3(0f, half.Y, -half.Z);
                    d = new Vector3(0f, -half.Y, -half.Z);
                    break;
                case 1:
                    color = new Vector4(0f, 1f, 0f, ALPHA);
                    center = new Vector3(0f, center.Y - (bounds.Center.Y + offset), 0f);
                    a = new Vector3(half.X, 0f, half.Z);
                    b = new Vector3(-half.X, 0f, half.Z);
                    c = new Vector3(half.X, 0f, -half.Z);
                    d = new Vector3(-half.X, 0f, -half.Z);
                    break;
                default:
                    color = new Vector4(0f, 0f, 1f, ALPHA);
                    center = new Vector3(0f, 0f, center.Z - (bounds.Center.Z - offset));
                    a = new Vector3(half.X, half.Y, 0f);
                    b = new Vector3(-half.X, half.Y, 0f);
                    c = new Vector3(half.X, -half.Y, 0f);
                    d = new Vector3(-half.X, -half.Y, 0f);
                    break;
            }
            Vector3 origin = bounds.Center + center;
            MatrixD world = grid.WorldMatrix;
            // The game's two triangles, (a, b, c) and (c, b, d), as one quad around its edge.
            var quad = new MyQuadD
            {
                Point0 = Vector3D.Transform(origin + a, world),
                Point1 = Vector3D.Transform(origin + b, world),
                Point2 = Vector3D.Transform(origin + d, world),
                Point3 = Vector3D.Transform(origin + c, world)
            };
            Vector3D position = Vector3D.Transform(origin, world);
            var premultiplied = new Vector4(color.X * SHARE, color.Y * SHARE, color.Z * SHARE, ALPHA);
            MyTransparentGeometry.AddQuad(Material, ref quad, premultiplied, ref position, -1,
                MyBillboard.BlendTypeEnum.LDR);
        }
    }
}
