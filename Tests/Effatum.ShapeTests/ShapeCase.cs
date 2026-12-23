using System.Collections.Generic;
using BuildersToolkit.Common.Editing;
using VRageMath;

namespace Effatum.ShapeTests
{
    /// <summary>One shape of the battery, named for its images and baseline.</summary>
    public sealed class ShapeCase
    {
        public readonly string Name;
        public readonly ShapeSpec Spec;

        ShapeCase(string name, ShapeSpec spec)
        {
            Name = name;
            Spec = spec;
        }

        public override string ToString() => Name;

        static ShapeCase Make(string name, ShapeKind kind, int x, int y, int z, int thickness = 0, float parameter = -1,
            float parameter2 = -1, Vector3I? face = null)
        {
            ShapeParameter[] parameters = ShapeCells.Parameters(kind);
            var spec = new ShapeSpec
            {
                Kind = kind,
                Anchor = Vector3I.Zero,
                Face = face ?? Vector3I.Up,
                Size = new Vector3I(x, y, z),
                Hollow = thickness > 0,
                Thickness = thickness > 0 ? thickness : 1,
                Parameter = parameter >= 0 ? parameter : parameters.Length > 0 ? parameters[0].Initial : 0,
                Parameter2 = parameter2 >= 0 ? parameter2 : parameters.Length > 1 ? parameters[1].Initial : 0,
                Smooth = true
            };
            return new ShapeCase(name, spec);
        }

        /// <summary>The battery: shapes users reported, then each kind at a few sizes and settings.</summary>
        public static readonly ShapeCase[] All =
        {
            // Reported: outward spikes on the rims, and an inner rim going in, out and in again.
            Make("disk-33-hollow-3", ShapeKind.Disk, 33, 1, 33, 3),
            Make("supercylinder-30-exp4-hollow-2", ShapeKind.Supercylinder, 30, 6, 30, 2, 4),

            Make("disk-20", ShapeKind.Disk, 20, 1, 20),
            Make("disk-33", ShapeKind.Disk, 33, 1, 33),
            Make("disk-40x24-hollow-2", ShapeKind.Disk, 40, 1, 24, 2),
            Make("superellipse-30-exp4", ShapeKind.Superellipse, 30, 1, 30, 0, 4),
            Make("superellipse-30-exp0.7", ShapeKind.Superellipse, 30, 1, 30, 0, 0.7f),
            Make("polygon-24-hex", ShapeKind.RegularPolygon, 24, 1, 24, 0, 6),
            Make("polygon-21-tri", ShapeKind.RegularPolygon, 21, 1, 21, 0, 3),

            Make("cylinder-25x10", ShapeKind.Cylinder, 25, 10, 25),
            Make("cylinder-25x10-hollow-2", ShapeKind.Cylinder, 25, 10, 25, 2),
            // Too thin for armor to round: columns one across, round slopes two across.
            Make("cylinder-1x4", ShapeKind.Cylinder, 1, 4, 1),
            Make("cylinder-2x4", ShapeKind.Cylinder, 2, 4, 2),
            Make("disk-2", ShapeKind.Disk, 2, 1, 2),
            Make("cylinder-2x3-sideways", ShapeKind.Cylinder, 2, 3, 2, face: Vector3I.Left),
            Make("cylinder-12x6", ShapeKind.Cylinder, 12, 6, 12),
            Make("cylinder-24x8", ShapeKind.Cylinder, 24, 8, 24),
            Make("tube-24x8-wall3", ShapeKind.Tube, 24, 8, 24, 0, 3),
            Make("supercylinder-24x8-exp4", ShapeKind.Supercylinder, 24, 8, 24, 0, 4),
            Make("supercylinder-24x8-exp0.7", ShapeKind.Supercylinder, 24, 8, 24, 0, 0.7f),

            Make("sphere-16", ShapeKind.Sphere, 16, 16, 16),
            Make("sphere-24", ShapeKind.Sphere, 24, 24, 24),
            Make("sphere-33-hollow-3", ShapeKind.Sphere, 33, 33, 33, 3),
            Make("ellipsoid-30x12x20", ShapeKind.Sphere, 30, 12, 20),
            Make("supersphere-24-exp4", ShapeKind.Supersphere, 24, 24, 24, 0, 4),
            Make("supersphere-24-exp2.5", ShapeKind.Supersphere, 24, 24, 24, 0, 2.5f),
            Make("supersphere-24-exp0.7", ShapeKind.Supersphere, 24, 24, 24, 0, 0.7f),
            Make("capsule-14x28", ShapeKind.Capsule, 14, 28, 14, 0, 1),
            Make("torus-26-ring7", ShapeKind.Torus, 26, 7, 26, 0, 7, 7),

            // Walls a single cell thick: the outer layer must stay whole.
            Make("sphere-20-hollow-1", ShapeKind.Sphere, 20, 20, 20, 1),
            Make("cylinder-20x6-hollow-1", ShapeKind.Cylinder, 20, 6, 20, 1),
            Make("disk-24-hollow-1", ShapeKind.Disk, 24, 1, 24, 1),
            Make("tube-20x6-wall1", ShapeKind.Tube, 20, 6, 20, 0, 1),
            Make("supersphere-20-exp4-hollow-1", ShapeKind.Supersphere, 20, 20, 20, 1, 4),

            Make("cone-16x12", ShapeKind.Cone, 16, 12, 16),
            Make("cone-16x12-round0.5", ShapeKind.Cone, 16, 12, 16, 0, 0.5f),

            Make("cuboid-10x6x8", ShapeKind.Cuboid, 10, 6, 8),
            Make("cuboid-12x8x12-hollow-2", ShapeKind.Cuboid, 12, 8, 12, 2),
            Make("pyramid-15x8", ShapeKind.Pyramid, 15, 8, 15),
            // Steep: its faces come out as a sawtooth.
            Make("pyramid-20x33", ShapeKind.Pyramid, 20, 33, 20),
            Make("octahedron-15", ShapeKind.Octahedron, 15, 15, 15),
            Make("dodecahedron-17", ShapeKind.Dodecahedron, 17, 17, 17),
            Make("icosahedron-17", ShapeKind.Icosahedron, 17, 17, 17),
        };

        /// <summary>One shape standing on two faces: they must come out the same, turned.</summary>
        public static readonly ShapeCase[] TurnedPairs =
        {
            Make("disk-21-up", ShapeKind.Disk, 21, 1, 21, 2), Make("disk-21-x", ShapeKind.Disk, 21, 1, 21, 2, face: Vector3I.Right),
            Make("cylinder-15-up", ShapeKind.Cylinder, 15, 6, 15), Make("cylinder-15-back", ShapeKind.Cylinder, 15, 6, 15, face: Vector3I.Backward),
            Make("sphere-14-up", ShapeKind.Sphere, 14, 14, 14), Make("sphere-14-down", ShapeKind.Sphere, 14, 14, 14, face: Vector3I.Down),
            Make("sphere-14-right", ShapeKind.Sphere, 14, 14, 14, face: Vector3I.Right), Make("sphere-14-left", ShapeKind.Sphere, 14, 14, 14, face: Vector3I.Left),
            Make("sphere-14-forward", ShapeKind.Sphere, 14, 14, 14, face: Vector3I.Forward), Make("sphere-14-backward", ShapeKind.Sphere, 14, 14, 14, face: Vector3I.Backward),
            Make("cone-12x10-up", ShapeKind.Cone, 12, 10, 12), Make("cone-12x10-left", ShapeKind.Cone, 12, 10, 12, face: Vector3I.Left),
        };

        public static ShapeCase Named(string name)
        {
            foreach (ShapeCase shape in All)
                if (shape.Name == name)
                    return shape;
            foreach (ShapeCase shape in TurnedPairs)
                if (shape.Name == name)
                    return shape;
            throw new KeyNotFoundException(name);
        }

        // By name, so that each shape is a test of its own (and a filter like DisplayName~disk picks it).
        public static IEnumerable<object[]> Battery()
        {
            foreach (ShapeCase shape in All)
                yield return new object[] { shape.Name };
        }

        public static IEnumerable<object[]> Turned()
        {
            for (int i = 0; i < TurnedPairs.Length; i += 2)
                yield return new object[] { TurnedPairs[i].Name, TurnedPairs[i + 1].Name };
        }
    }
}
