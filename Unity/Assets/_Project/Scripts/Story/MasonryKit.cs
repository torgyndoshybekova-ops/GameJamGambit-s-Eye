using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Horse.Gameplay.Story
{
    [Flags]
    internal enum Faces
    {
        None = 0, Left = 1, Right = 2, Bottom = 4, Top = 8, Back = 16, Front = 32,
        Sides = Left | Right | Bottom | Top, All = Sides | Back | Front
    }

    /// <summary>
    /// Builds the board's stonework from flat-shaded quads with projected UVs for the basalt surface.
    /// </summary>
    internal sealed class MeshKit
    {
        readonly List<Vector3> verts = new();
        readonly List<Vector3> normals = new();
        readonly List<Color> colors = new();
        readonly List<Vector2> uv = new();
        readonly List<int>[] subs;

        /// <summary>Brightness of the next pieces (per block tone).</summary>
        public float Tone = 1f;
        /// <summary>Extra AO by position, such as darker stone near the floor.</summary>
        public Func<Vector3, float> Ambient;
        /// <summary>Where the next pieces go.</summary>
        public Matrix4x4 Xf = Matrix4x4.identity;
        public Vector2 TextureOffset;

        public MeshKit(int submeshes)
        {
            subs = new List<int>[submeshes];
            for (int i = 0; i < submeshes; i++) subs[i] = new List<int>();
        }

        int Vert(Vector3 p, Vector3 n, float ao)
        {
            float a = Mathf.Clamp01(Tone * ao * (Ambient != null ? Ambient(p) : 1f));
            verts.Add(p);
            normals.Add(n);
            Vector3 axis = new(Mathf.Abs(n.x), Mathf.Abs(n.y), Mathf.Abs(n.z));
            Vector2 projected = axis.y >= axis.x && axis.y >= axis.z ? new(p.x, p.z)
                : axis.z >= axis.x ? new(p.x, p.y) : new(p.z, p.y);
            uv.Add(projected + TextureOffset);
            colors.Add(new Color(a, a, a, 1f));
            return verts.Count - 1;
        }

        /// <summary>A flat quad; the winding follows the outward direction, so the corners may go either way.</summary>
        public void Quad(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward,
            float aoA = 1f, float aoB = 1f, float aoC = 1f, float aoD = 1f)
        {
            a = Xf.MultiplyPoint3x4(a);
            b = Xf.MultiplyPoint3x4(b);
            c = Xf.MultiplyPoint3x4(c);
            d = Xf.MultiplyPoint3x4(d);
            outward = Xf.MultiplyVector(outward);
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-14f) n = Vector3.Cross(c - a, d - a);
            if (n.sqrMagnitude < 1e-14f) return;
            bool flip = Vector3.Dot(n, outward) < 0f;
            n = (flip ? -n : n).normalized;
            int i = Vert(a, n, aoA), j = Vert(b, n, aoB), k = Vert(c, n, aoC), l = Vert(d, n, aoD);
            List<int> t = subs[sub];
            if (!flip) { t.Add(i); t.Add(j); t.Add(k); t.Add(i); t.Add(k); t.Add(l); }
            else { t.Add(i); t.Add(k); t.Add(j); t.Add(i); t.Add(l); t.Add(k); }
        }

        /// <summary>An axis-aligned box; bottom corners take aoLow (dirt and shadow collect at the foot).</summary>
        public void Box(int sub, Vector3 min, Vector3 max, Faces faces, float aoLow = .82f)
        {
            float L = aoLow;
            if ((faces & Faces.Front) != 0)
                Quad(sub, new(min.x, min.y, max.z), new(max.x, min.y, max.z), new(max.x, max.y, max.z), new(min.x, max.y, max.z), Vector3.forward, L, L, 1, 1);
            if ((faces & Faces.Back) != 0)
                Quad(sub, new(min.x, min.y, min.z), new(max.x, min.y, min.z), new(max.x, max.y, min.z), new(min.x, max.y, min.z), Vector3.back, L, L, 1, 1);
            if ((faces & Faces.Top) != 0)
                Quad(sub, new(min.x, max.y, min.z), new(max.x, max.y, min.z), new(max.x, max.y, max.z), new(min.x, max.y, max.z), Vector3.up);
            if ((faces & Faces.Bottom) != 0)
                Quad(sub, new(min.x, min.y, min.z), new(max.x, min.y, min.z), new(max.x, min.y, max.z), new(min.x, min.y, max.z), Vector3.down, L, L, L, L);
            if ((faces & Faces.Left) != 0)
                Quad(sub, new(min.x, min.y, min.z), new(min.x, min.y, max.z), new(min.x, max.y, max.z), new(min.x, max.y, min.z), Vector3.left, L, L, 1, 1);
            if ((faces & Faces.Right) != 0)
                Quad(sub, new(max.x, min.y, min.z), new(max.x, min.y, max.z), new(max.x, max.y, max.z), new(max.x, max.y, min.z), Vector3.right, L, L, 1, 1);
        }

        /// <summary>
        /// A dressed stone: a box whose front (+Z) edges are chamfered by bx (left/right) and by (top/bottom).
        /// The front always draws; the other faces are picked with sides.
        /// </summary>
        public void Block(int sub, Vector3 min, Vector3 max, float bx, float by, Faces sides, float aoLow = .8f)
        {
            float L = aoLow, M = Mathf.Lerp(aoLow, 1f, .5f);
            float fx0 = min.x + bx, fx1 = max.x - bx, fy0 = min.y + by, fy1 = max.y - by, z = max.z;
            Quad(sub, new(fx0, fy0, z), new(fx1, fy0, z), new(fx1, fy1, z), new(fx0, fy1, z), Vector3.forward, M, M, 1, 1);
            if (by > 0f)
            {
                Quad(sub, new(fx0, fy1, z), new(fx1, fy1, z), new(max.x, max.y, z - by), new(min.x, max.y, z - by), new Vector3(0, 1, 1));
                Quad(sub, new(fx0, fy0, z), new(fx1, fy0, z), new(max.x, min.y, z - by), new(min.x, min.y, z - by), new Vector3(0, -1, 1), M, M, L, L);
            }
            if (bx > 0f)
            {
                Quad(sub, new(fx0, fy0, z), new(fx0, fy1, z), new(min.x, max.y, z - bx), new(min.x, min.y, z - bx), new Vector3(-1, 0, 1), M, 1, 1, L);
                Quad(sub, new(fx1, fy0, z), new(fx1, fy1, z), new(max.x, max.y, z - bx), new(max.x, min.y, z - bx), new Vector3(1, 0, 1), M, 1, 1, L);
            }
            if ((sides & Faces.Top) != 0)
                Quad(sub, new(min.x, max.y, min.z), new(max.x, max.y, min.z), new(max.x, max.y, z - by), new(min.x, max.y, z - by), Vector3.up);
            if ((sides & Faces.Bottom) != 0)
                Quad(sub, new(min.x, min.y, min.z), new(max.x, min.y, min.z), new(max.x, min.y, z - by), new(min.x, min.y, z - by), Vector3.down, L, L, L, L);
            if ((sides & Faces.Left) != 0)
                Quad(sub, new(min.x, min.y, min.z), new(min.x, min.y, z - bx), new(min.x, max.y, z - bx), new(min.x, max.y, min.z), Vector3.left, L, L, 1, 1);
            if ((sides & Faces.Right) != 0)
                Quad(sub, new(max.x, min.y, min.z), new(max.x, min.y, z - bx), new(max.x, max.y, z - bx), new(max.x, max.y, min.z), Vector3.right, L, L, 1, 1);
            if ((sides & Faces.Back) != 0)
                Quad(sub, new(min.x, min.y, min.z), new(max.x, min.y, min.z), new(max.x, max.y, min.z), new(min.x, max.y, min.z), Vector3.back, L, L, 1, 1);
        }

        /// <summary>A floor slab: the same dressed stone lying down, chamfered on its top edges.</summary>
        public void Slab(int sub, Vector3 min, Vector3 max, float bevel, Faces sides = Faces.None)
        {
            Matrix4x4 keep = Xf;
            // Local z becomes world up: (x, y, z) -> (x, z, -y).
            Xf = keep * Matrix4x4.Rotate(Quaternion.Euler(-90f, 0f, 0f));
            Block(sub, new Vector3(min.x, -max.z, min.y), new Vector3(max.x, -min.z, max.y), bevel, bevel, sides, .9f);
            Xf = keep;
        }

        /// <summary>A turned piece (urn, baluster): a profile of (radius, height) revolved around the Y axis.</summary>
        public void Lathe(int sub, Vector3 center, Vector2[] profile, int segments, float aoLow = .7f)
        {
            int rings = profile.Length;
            int start = verts.Count;
            float yMin = profile[0].y, yMax = profile[rings - 1].y;
            for (int i = 0; i < rings; i++)
            {
                Vector2 prev = profile[Mathf.Max(0, i - 1)], next = profile[Mathf.Min(rings - 1, i + 1)];
                Vector2 tangent = next - prev;
                Vector2 n2 = new Vector2(tangent.y, -tangent.x).normalized; // (radial, up)
                float h = Mathf.InverseLerp(yMin, yMax, profile[i].y);
                for (int s = 0; s <= segments; s++)
                {
                    float a = s * Mathf.PI * 2f / segments;
                    float cx = Mathf.Cos(a), cz = Mathf.Sin(a);
                    Vector3 p = center + new Vector3(cx * profile[i].x, profile[i].y, cz * profile[i].x);
                    Vector3 n = new Vector3(cx * n2.x, n2.y, cz * n2.x);
                    Vert(Xf.MultiplyPoint3x4(p), Xf.MultiplyVector(n).normalized, Mathf.Lerp(aoLow, 1f, h));
                }
            }
            List<int> t = subs[sub];
            int row = segments + 1;
            for (int i = 0; i < rings - 1; i++)
            for (int s = 0; s < segments; s++)
            {
                int a = start + i * row + s, b = a + 1, c = a + row, d = c + 1;
                // Outward faces: the ring winds counter-clockwise seen from above.
                t.Add(a); t.Add(c); t.Add(b);
                t.Add(b); t.Add(c); t.Add(d);
            }
        }

        public Mesh ToMesh(string name)
        {
            var mesh = new Mesh { name = name };
            if (verts.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetColors(colors);
            mesh.SetUVs(0, uv);
            mesh.subMeshCount = subs.Length;
            for (int i = 0; i < subs.Length; i++) mesh.SetTriangles(subs[i], i, false);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
