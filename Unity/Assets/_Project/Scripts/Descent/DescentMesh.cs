using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Horse.Gameplay.Descent
{
    /// <summary>
    /// Builds one vertex-coloured mesh from many small primitives, so a whole wall segment with its props
    /// is a single draw call. Colour alpha is the glow mask read by Gambit/Descent Unlit.
    /// </summary>
    internal sealed class DescentMesh
    {
        static Mesh cube, sphere, cylinder, capsule;
        readonly List<Vector3> positions = new();
        readonly List<Vector3> normals = new();
        readonly List<Color> colors = new();
        readonly List<int> indices = new();

        public static Mesh Cube => cube ? cube : cube = Primitive(PrimitiveType.Cube);
        public static Mesh Sphere => sphere ? sphere : sphere = Primitive(PrimitiveType.Sphere);
        public static Mesh Cylinder => cylinder ? cylinder : cylinder = Primitive(PrimitiveType.Cylinder);
        public static Mesh Capsule => capsule ? capsule : capsule = Primitive(PrimitiveType.Capsule);

        static Mesh Primitive(PrimitiveType type)
        {
            var go = GameObject.CreatePrimitive(type);
            Mesh mesh = go.GetComponent<MeshFilter>().sharedMesh;
            if (Application.isPlaying) Object.Destroy(go);
            else Object.DestroyImmediate(go);
            return mesh;
        }

        public int VertexCount => positions.Count;

        public void Add(Mesh source, Vector3 position, Quaternion rotation, Vector3 scale, Color color)
        {
            Matrix4x4 m = Matrix4x4.TRS(position, rotation, scale);
            Matrix4x4 n = m.inverse.transpose;
            int start = positions.Count;
            Vector3[] v = source.vertices;
            Vector3[] nn = source.normals;
            for (int i = 0; i < v.Length; i++)
            {
                positions.Add(m.MultiplyPoint3x4(v[i]));
                normals.Add(n.MultiplyVector(nn[i]).normalized);
                colors.Add(color);
            }
            int[] t = source.triangles;
            for (int i = 0; i < t.Length; i++) indices.Add(start + t[i]);
        }

        public void Box(Vector3 position, Vector3 size, Color color, Quaternion? rotation = null) =>
            Add(Cube, position, rotation ?? Quaternion.identity, size, color);

        public void Ball(Vector3 position, Vector3 size, Color color, Quaternion? rotation = null) =>
            Add(Sphere, position, rotation ?? Quaternion.identity, size, color);

        /// <summary>Cylinder between two points.</summary>
        public void Rod(Vector3 from, Vector3 to, float radius, Color color)
        {
            Vector3 axis = to - from;
            float length = axis.magnitude;
            if (length < 1e-4f) return;
            Quaternion rotation = Quaternion.FromToRotation(Vector3.up, axis / length);
            Add(Cylinder, (from + to) * .5f, rotation, new Vector3(radius * 2, length * .5f, radius * 2), color);
        }

        /// <summary>Flat ring in the plane given by rotation (local XY), built from boxes.</summary>
        public void Ring(Vector3 center, Quaternion rotation, float radius, float thickness, int pieces, Color color,
            float arc = 360f, float start = 0f)
        {
            float step = arc / pieces;
            float chord = 2 * radius * Mathf.Sin(step * .5f * Mathf.Deg2Rad) * 1.04f;
            for (int i = 0; i < pieces; i++)
            {
                float a = (start + step * (i + .5f)) * Mathf.Deg2Rad;
                Vector3 local = new(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, 0);
                Quaternion piece = rotation * Quaternion.Euler(0, 0, (start + step * (i + .5f)));
                Box(center + rotation * local, new Vector3(thickness, chord, thickness), color, piece);
            }
        }

        public Mesh Build(string name)
        {
            var mesh = new Mesh { name = name, indexFormat = positions.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(positions);
            mesh.SetNormals(normals);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        public void Clear()
        {
            positions.Clear();
            normals.Clear();
            colors.Clear();
            indices.Clear();
        }

        public static Color Glow(Color c, float glow = 1f) => new(c.r, c.g, c.b, glow);
        public static Color Shade(Color c, float k) => new(c.r * k, c.g * k, c.b * k, 0);
    }
}
