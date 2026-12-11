using System.Collections.Generic;
using UnityEngine;

namespace Machina.Game.Arena
{
    /// <summary>
    /// Procedural meshes for the round coliseum. UVs are in world metres, so a material's
    /// tiling (<see cref="ArenaArt.Surface"/>) sets how big one texture repeat is everywhere.
    /// Angles are in degrees, measured from +X towards +Z.
    /// </summary>
    public static class ArenaMeshes
    {
        /// <summary>Flat ring (or disc when <paramref name="rIn"/> is 0) facing up at height <paramref name="y"/>.</summary>
        public static Mesh Annulus(float rIn, float rOut, float y, float fromDeg = 0f, float toDeg = 360f, float degPerSeg = 3f)
        {
            var b = new Builder();
            int segs = Mathf.Max(1, Mathf.CeilToInt((toDeg - fromDeg) / degPerSeg));
            for (int i = 0; i <= segs; i++)
            {
                float a = Mathf.Deg2Rad * Mathf.Lerp(fromDeg, toDeg, i / (float)segs);
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 pi = dir * rIn + Vector3.up * y, po = dir * rOut + Vector3.up * y;
                // Planar UVs (x,z) so a disc tiles evenly.
                b.V(pi, Vector3.up, new Vector2(pi.x, pi.z));
                b.V(po, Vector3.up, new Vector2(po.x, po.z));
                if (i > 0)
                {
                    int k = b.Count - 4;
                    b.Quad(k, k + 2, k + 3, k + 1);
                }
            }
            return b.Build("Annulus");
        }

        /// <summary>
        /// A curved wall band between two radii. <paramref name="faceInward"/> shows the face that
        /// looks at the arena centre; otherwise the outside face.
        /// </summary>
        public static Mesh CurvedFace(float r, float yBottom, float yTop, float fromDeg, float toDeg, bool faceInward, float degPerSeg = 3f)
        {
            var b = new Builder();
            int segs = Mathf.Max(1, Mathf.CeilToInt((toDeg - fromDeg) / degPerSeg));
            for (int i = 0; i <= segs; i++)
            {
                float deg = Mathf.Lerp(fromDeg, toDeg, i / (float)segs);
                float a = Mathf.Deg2Rad * deg;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float u = r * a;
                Vector3 n = faceInward ? -dir : dir;
                b.V(dir * r + Vector3.up * yBottom, n, new Vector2(u, yBottom));
                b.V(dir * r + Vector3.up * yTop, n, new Vector2(u, yTop));
                if (i > 0)
                {
                    int k = b.Count - 4;
                    if (faceInward) b.Quad(k, k + 2, k + 3, k + 1);
                    else b.Quad(k, k + 1, k + 3, k + 2);
                }
            }
            return b.Build("CurvedFace");
        }

        /// <summary>A solid curved wall segment: inner face, outer face, top cap and both ends.</summary>
        public static Mesh WallSegment(float rIn, float rOut, float yBottom, float yTop, float fromDeg, float toDeg)
        {
            var parts = new List<Mesh>
            {
                CurvedFace(rIn, yBottom, yTop, fromDeg, toDeg, true),
                CurvedFace(rOut, yBottom, yTop, fromDeg, toDeg, false),
                Annulus(rIn, rOut, yTop, fromDeg, toDeg),
                EndCap(rIn, rOut, yBottom, yTop, fromDeg, false),
                EndCap(rIn, rOut, yBottom, yTop, toDeg, true),
            };
            return Combine(parts, "WallSegment");
        }

        static Mesh EndCap(float rIn, float rOut, float yBottom, float yTop, float deg, bool facePositive)
        {
            float a = Mathf.Deg2Rad * deg;
            var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            var tangent = new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a));
            Vector3 n = facePositive ? tangent : -tangent;
            var b = new Builder();
            b.V(dir * rIn + Vector3.up * yBottom, n, new Vector2(rIn, yBottom));
            b.V(dir * rOut + Vector3.up * yBottom, n, new Vector2(rOut, yBottom));
            b.V(dir * rOut + Vector3.up * yTop, n, new Vector2(rOut, yTop));
            b.V(dir * rIn + Vector3.up * yTop, n, new Vector2(rIn, yTop));
            if (facePositive) b.Quad(0, 1, 2, 3); else b.Quad(0, 3, 2, 1);
            return b.Build("EndCap");
        }

        static readonly Dictionary<Vector3, Mesh> boxes = new Dictionary<Vector3, Mesh>();

        /// <summary>Centred box of <paramref name="size"/> metres whose UVs are in metres on every face (shared per size).</summary>
        public static Mesh Box(Vector3 size)
        {
            Mesh cached;
            if (boxes.TryGetValue(size, out cached) && cached != null) return cached;
            var b = new Builder();
            Vector3 h = size * 0.5f;
            // For each face: normal, and the two in-plane axes (u, v) with their half extents.
            Face(b, Vector3.right, Vector3.forward, Vector3.up, h.x, h.z, h.y);
            Face(b, Vector3.left, Vector3.back, Vector3.up, h.x, h.z, h.y);
            Face(b, Vector3.forward, Vector3.left, Vector3.up, h.z, h.x, h.y);
            Face(b, Vector3.back, Vector3.right, Vector3.up, h.z, h.x, h.y);
            Face(b, Vector3.up, Vector3.right, Vector3.forward, h.y, h.x, h.z);
            Face(b, Vector3.down, Vector3.right, Vector3.back, h.y, h.x, h.z);
            var m = b.Build("Box");
            boxes[size] = m;
            return m;
        }

        static void Face(Builder b, Vector3 n, Vector3 u, Vector3 v, float hn, float hu, float hv)
        {
            int k = b.Count;
            Vector3 c = n * hn;
            b.V(c - u * hu - v * hv, n, new Vector2(-hu, -hv));
            b.V(c + u * hu - v * hv, n, new Vector2(hu, -hv));
            b.V(c + u * hu + v * hv, n, new Vector2(hu, hv));
            b.V(c - u * hu + v * hv, n, new Vector2(-hu, hv));
            // Front face along n (see Builder.Quad).
            if (Vector3.Dot(Vector3.Cross(u, v), n) > 0f) b.Quad(k, k + 1, k + 2, k + 3);
            else b.Quad(k, k + 3, k + 2, k + 1);
        }

        public static Mesh Combine(List<Mesh> parts, string name)
        {
            var ci = new CombineInstance[parts.Count];
            for (int i = 0; i < parts.Count; i++) ci[i] = new CombineInstance { mesh = parts[i], transform = Matrix4x4.identity };
            var m = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.CombineMeshes(ci, true, true);
            m.RecalculateBounds();
            m.RecalculateTangents();
            foreach (var p in parts) Object.Destroy(p);
            return m;
        }

        sealed class Builder
        {
            readonly List<Vector3> v = new List<Vector3>();
            readonly List<Vector3> n = new List<Vector3>();
            readonly List<Vector2> uv = new List<Vector2>();
            readonly List<int> t = new List<int>();
            public int Count { get { return v.Count; } }

            public void V(Vector3 p, Vector3 normal, Vector2 u) { v.Add(p); n.Add(normal); uv.Add(u); }

            /// <summary>Quad a-b-c-d; the front face is along cross(b - a, c - a), as Unity's RecalculateNormals sees it.</summary>
            public void Quad(int a, int b2, int c, int d) { t.Add(a); t.Add(b2); t.Add(c); t.Add(a); t.Add(c); t.Add(d); }

            public Mesh Build(string name)
            {
                var m = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0);
                m.RecalculateBounds();
                m.RecalculateTangents();
                return m;
            }
        }
    }
}
