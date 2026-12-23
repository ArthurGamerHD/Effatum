using Sandbox.ModAPI;
using VRage.Game;
using VRage.Utils;
using VRageMath;
using VRageRender;

namespace BuildersToolkit.Client.Editor
{
    /// <summary>
    /// Text drawn in the world: each character a billboard textured with its glyph in the game's own font sheet
    /// (Fonts/white/FontDataPA-0.dds, through the BuildersToolkit_Font material), facing the camera. Mods cannot use
    /// the render proxy's debug text, which is not whitelisted.
    /// </summary>
    static class WorldText
    {
        const float SHEET = 1024f;
        const float LINE = 37f;

        static readonly MyStringId Material = MyStringId.GetOrCompute("BuildersToolkit_Font");
        static readonly MyStringId Backing = MyStringId.GetOrCompute("Square");

        // From the font's FontDataPA.xml, for ' ' to '~': origin x, origin y, width, height, advance, left bearing, in
        // sheet pixels. Characters outside are drawn as '?'.
        static readonly short[] Glyphs =
        {
            0, 0, 15, 45, 8, -7,
            15, 0, 24, 45, 8, -7,
            39, 0, 25, 45, 10, -7,
            64, 0, 35, 45, 19, -7,
            99, 0, 36, 45, 20, -7,
            135, 0, 39, 45, 24, -7,
            174, 0, 35, 45, 20, -7,
            209, 0, 22, 45, 6, -7,
            231, 0, 24, 45, 9, -7,
            255, 0, 24, 45, 9, -7,
            279, 0, 26, 45, 11, -7,
            305, 0, 34, 45, 18, -7,
            339, 0, 25, 45, 9, -7,
            364, 0, 25, 45, 10, -7,
            389, 0, 25, 45, 9, -7,
            414, 0, 30, 45, 14, -7,
            444, 0, 35, 45, 19, -7,
            479, 0, 24, 45, 9, -7,
            503, 0, 34, 45, 19, -7,
            537, 0, 33, 45, 17, -7,
            570, 0, 34, 45, 19, -7,
            604, 0, 35, 45, 19, -7,
            639, 0, 35, 45, 19, -7,
            674, 0, 31, 45, 16, -7,
            705, 0, 35, 45, 19, -7,
            740, 0, 35, 45, 19, -7,
            775, 0, 25, 45, 9, -7,
            800, 0, 25, 45, 9, -7,
            825, 0, 34, 45, 18, -7,
            859, 0, 34, 45, 18, -7,
            893, 0, 34, 45, 18, -7,
            927, 0, 31, 45, 16, -7,
            958, 0, 40, 45, 25, -7,
            0, 45, 37, 45, 21, -7,
            37, 45, 37, 45, 21, -7,
            74, 45, 35, 45, 19, -7,
            109, 45, 37, 45, 21, -7,
            146, 45, 34, 45, 18, -7,
            180, 45, 32, 45, 17, -7,
            212, 45, 36, 45, 20, -7,
            248, 45, 35, 45, 20, -7,
            283, 45, 24, 45, 8, -7,
            307, 45, 31, 45, 16, -7,
            338, 45, 33, 45, 17, -7,
            371, 45, 30, 45, 15, -7,
            401, 45, 42, 45, 26, -7,
            443, 45, 37, 45, 21, -7,
            480, 45, 37, 45, 21, -7,
            517, 45, 35, 45, 20, -7,
            552, 45, 37, 45, 21, -7,
            589, 45, 37, 45, 21, -7,
            626, 45, 37, 45, 21, -7,
            663, 45, 32, 45, 17, -7,
            695, 45, 36, 45, 20, -7,
            731, 45, 35, 45, 20, -7,
            766, 45, 47, 45, 31, -7,
            813, 45, 35, 45, 19, -7,
            848, 45, 36, 45, 20, -7,
            884, 45, 35, 45, 19, -7,
            919, 45, 25, 45, 9, -7,
            944, 45, 28, 45, 12, -7,
            972, 45, 25, 45, 9, -7,
            0, 90, 34, 45, 18, -7,
            34, 90, 31, 45, 15, -7,
            65, 90, 23, 45, 8, -7,
            88, 90, 33, 45, 17, -7,
            121, 90, 33, 45, 17, -7,
            154, 90, 32, 45, 16, -7,
            186, 90, 33, 45, 17, -7,
            219, 90, 33, 45, 17, -7,
            252, 90, 24, 45, 9, -7,
            276, 90, 33, 45, 17, -7,
            309, 90, 33, 45, 17, -7,
            342, 90, 23, 45, 8, -7,
            365, 90, 23, 45, 8, -7,
            388, 90, 32, 45, 17, -7,
            420, 90, 23, 45, 8, -7,
            443, 90, 42, 45, 27, -7,
            485, 90, 33, 45, 17, -7,
            518, 90, 33, 45, 17, -7,
            551, 90, 33, 45, 17, -7,
            584, 90, 33, 45, 17, -7,
            617, 90, 25, 45, 10, -7,
            642, 90, 33, 45, 17, -7,
            675, 90, 25, 45, 9, -7,
            700, 90, 33, 45, 17, -7,
            733, 90, 30, 45, 15, -7,
            763, 90, 42, 45, 27, -7,
            805, 90, 31, 45, 15, -7,
            836, 90, 33, 45, 17, -7,
            869, 90, 31, 45, 16, -7,
            900, 90, 25, 45, 9, -7,
            925, 90, 22, 45, 6, -7,
            947, 90, 25, 45, 9, -7,
            972, 90, 34, 45, 18, -7,
        };

        /// <summary>Draws <paramref name="text"/> centred on <paramref name="centre"/>, a line <paramref name="height"/> metres tall.</summary>
        /// <param name="backing">A plate drawn behind the text, if given.</param>
        public static void Draw(string text, Vector3D centre, float height, Color color, Color? backing = null)
        {
            var view = MyAPIGateway.Session?.Camera;
            if (view == null)
                return;
            MatrixD camera = view.WorldMatrix;
            Vector3 right = camera.Right;
            Vector3 up = camera.Up;
            float scale = height / LINE;
            float width = 0;
            foreach (char c in text)
                width += Glyphs[Index(c) + 4];
            Vector3D pen = centre - right * (width * scale / 2) + up * (height / 2);
            Vector4 tint = color.ToVector4();
            if (backing.HasValue)
            {
                // A hair behind the glyphs, so sorting by distance keeps them in front.
                float pad = height * 0.25f;
                Vector3D behind = centre + camera.Forward * (height * 0.1);
                MyTransparentGeometry.AddBillboardOriented(Backing, backing.Value.ToVector4(), behind, right, up,
                    width * scale / 2 + pad, height / 2 + pad * 0.5f, Vector2.Zero, MyBillboard.BlendTypeEnum.PostPP);
            }
            foreach (char c in text)
            {
                int i = Index(c);
                float ox = Glyphs[i], oy = Glyphs[i + 1], w = Glyphs[i + 2], h = Glyphs[i + 3];
                Vector3D topLeft = pen + right * (Glyphs[i + 5] * scale);
                Vector3D topRight = topLeft + right * (w * scale);
                Vector3D bottomLeft = topLeft - up * (h * scale);
                Vector3D bottomRight = topRight - up * (h * scale);
                var uv0 = new Vector2(ox / SHEET, oy / SHEET);
                var uv1 = new Vector2((ox + w) / SHEET, (oy + h) / SHEET);
                Vector3 normal = -camera.Forward;
                float distance = (float)Vector3D.DistanceSquared(camera.Translation, centre);
                AddTriangle(topLeft, topRight, bottomRight, uv0, new Vector2(uv1.X, uv0.Y), uv1, normal, tint, distance);
                AddTriangle(topLeft, bottomRight, bottomLeft, uv0, uv1, new Vector2(uv0.X, uv1.Y), normal, tint, distance);
                pen += right * (Glyphs[i + 4] * scale);
            }
        }

        // A billboard of our own, as Rich HUD Framework draws its glyphs: MyTransparentGeometry.AddTriangleBillboard is
        // marked obsolete. Each is new: the renderer keeps the ones added in a frame until it has drawn them. Its
        // Reflectivity stays 0: a reflective billboard is at least that opaque over its whole quad, so each glyph's
        // cell would show as a box.
        static void AddTriangle(Vector3D p0, Vector3D p1, Vector3D p2, Vector2 uv0, Vector2 uv1, Vector2 uv2, Vector3 normal,
            Vector4 color, float distanceSquared)
        {
            MyTransparentGeometry.AddBillboard(new MyTriangleBillboard
            {
                BlendType = MyBillboard.BlendTypeEnum.PostPP,
                Position0 = p0,
                Position1 = p1,
                Position2 = p2,
                Position3 = p0,
                UV0 = uv0,
                UV1 = uv1,
                UV2 = uv2,
                Normal0 = normal,
                Material = Material,
                Color = color,
                ColorIntensity = 1f,
                DistanceSquared = distanceSquared,
                CustomViewProjection = -1
            }, false);
        }

        static int Index(char c)
        {
            return (c < ' ' || c > '~' ? '?' - ' ' : c - ' ') * 6;
        }
    }
}
