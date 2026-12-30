using System;
using System.Collections.Generic;
using System.Numerics;

namespace BreastPhysics.Logic
{
    /// <summary>A skinned mesh as plain lists, in its own (bind) space: what <see cref="Refine"/> and the nipple rig work on.</summary>
    public sealed class MeshData
    {
        public List<Vector3> Positions = new List<Vector3>(), Normals = new List<Vector3>();
        public List<Vector2> Uv = new List<Vector2>();
        public List<Vector2> Uv1;            // null: the mesh has none
        public List<Vector4> Colors;         // null: none
        public List<Skin4> Skin = new List<Skin4>();
        public List<List<int>> Submeshes = new List<List<int>>();
        public List<BlendShape> Shapes = new List<BlendShape>();
        public int Count => Positions.Count;

        /// <summary>A blend shape's frame as a whole (its deltas at frame weight).</summary>
        public Vector3 Shaped(int v, ShapeFrame f) => Positions[v] + f.Delta[v];
    }

    public sealed class BlendShape
    {
        public string Name;
        public List<ShapeFrame> Frames = new List<ShapeFrame>();
    }

    public sealed class ShapeFrame
    {
        public float Weight;
        public List<Vector3> Delta = new List<Vector3>(), NormalDelta = new List<Vector3>();
    }

    /// <summary>
    /// Splits the triangles in a region into four, with curved new points (PN triangles' edge midpoints: a smooth surface through the
    /// corners and their normals), and the triangles next to it into two (one split edge) so no edge has a point in it that one side
    /// does not have (no cracks). A triangle with two split edges is split into four as well, repeated until none is left (red-green
    /// refinement). Blend shapes get their own curved midpoints. Corners at the same place (a UV seam) decide together; each side of a
    /// seam keeps its own new points.
    /// </summary>
    public static class Refine
    {
        /// <summary>Splits the triangles <paramref name="inside"/> picks (by their three corners' indices). Returns how many points were added.</summary>
        public static int Split(MeshData m, Func<int, int, int, bool> inside)
        {
            int n0 = m.Count;
            // Corners at the same place.
            var place = new Dictionary<(int, int, int), int>();
            var weld = new int[n0];
            var group = new List<List<int>>();
            for (int v = 0; v < n0; v++)
            {
                var p = m.Positions[v];
                var key = (BitConverter.SingleToInt32Bits(p.X), BitConverter.SingleToInt32Bits(p.Y), BitConverter.SingleToInt32Bits(p.Z));
                if (!place.TryGetValue(key, out int g)) { g = group.Count; place[key] = g; group.Add(new List<int>()); }
                weld[v] = g;
                group[g].Add(v);
            }
            static long Edge(int a, int b) => a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;

            var tris = new List<(int sub, int a, int b, int c)>();
            for (int s = 0; s < m.Submeshes.Count; s++)
            {
                var t = m.Submeshes[s];
                for (int i = 0; i + 2 < t.Count; i += 3) tris.Add((s, t[i], t[i + 1], t[i + 2]));
            }
            var marked = new bool[tris.Count];
            var split = new HashSet<long>();
            for (int i = 0; i < tris.Count; i++)
            {
                var (_, a, b, c) = tris[i];
                if (!inside(a, b, c)) continue;
                marked[i] = true;
                split.Add(Edge(weld[a], weld[b])); split.Add(Edge(weld[b], weld[c])); split.Add(Edge(weld[c], weld[a]));
            }
            for (bool changed = true; changed;)
            {
                changed = false;
                for (int i = 0; i < tris.Count; i++)
                {
                    if (marked[i]) continue;
                    var (_, a, b, c) = tris[i];
                    int count = (split.Contains(Edge(weld[a], weld[b])) ? 1 : 0) + (split.Contains(Edge(weld[b], weld[c])) ? 1 : 0) + (split.Contains(Edge(weld[c], weld[a])) ? 1 : 0);
                    if (count < 2) continue;
                    marked[i] = true;
                    changed = true;
                    split.Add(Edge(weld[a], weld[b])); split.Add(Edge(weld[b], weld[c])); split.Add(Edge(weld[c], weld[a]));
                }
            }
            if (split.Count == 0) return 0;

            // Normals averaged over corners at one place (a hard edge still gets one curve, so both sides agree).
            var weldNormal = new Vector3[group.Count];
            for (int g = 0; g < group.Count; g++)
            {
                Vector3 s = Vector3.Zero;
                foreach (int v in group[g]) s += m.Normals[v];
                weldNormal[g] = Unit(s, m.Normals[group[g][0]]);
            }

            var mids = new Dictionary<long, int>();
            int Mid(int a, int b)
            {
                long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                if (mids.TryGetValue(key, out int at)) return at;
                at = m.Count;
                mids[key] = at;
                Vector3 pa = m.Positions[a], pb = m.Positions[b];
                Vector3 mid = Curved(pa, pb, weldNormal[weld[a]], weldNormal[weld[b]]);
                Vector3 nrm = Unit(m.Normals[a] + m.Normals[b], m.Normals[a]);
                m.Positions.Add(mid);
                m.Normals.Add(nrm);
                m.Uv.Add((m.Uv[a] + m.Uv[b]) * 0.5f);
                m.Uv1?.Add((m.Uv1[a] + m.Uv1[b]) * 0.5f);
                m.Colors?.Add((m.Colors[a] + m.Colors[b]) * 0.5f);
                m.Skin.Add(Skin4.Mix(m.Skin[a], m.Skin[b], 0.5f));
                foreach (var shape in m.Shapes)
                    foreach (var f in shape.Frames)
                    {
                        Vector3 da = f.Delta[a], db = f.Delta[b], na = f.NormalDelta[a], nb = f.NormalDelta[b];
                        if (da == Vector3.Zero && db == Vector3.Zero && na == Vector3.Zero && nb == Vector3.Zero)
                        {
                            f.Delta.Add(Vector3.Zero);
                            f.NormalDelta.Add(Vector3.Zero);
                            continue;
                        }
                        Vector3 sa = Unit(WeldShaped(group[weld[a]], m, f), weldNormal[weld[a]]);
                        Vector3 sb = Unit(WeldShaped(group[weld[b]], m, f), weldNormal[weld[b]]);
                        Vector3 shapedMid = Curved(pa + da, pb + db, sa, sb);
                        f.Delta.Add(shapedMid - mid);
                        Vector3 shapedNormal = Unit(m.Normals[a] + na + m.Normals[b] + nb, nrm);
                        f.NormalDelta.Add(shapedNormal - nrm);
                    }
                return at;
            }

            var outTris = new List<int>[m.Submeshes.Count];
            for (int s = 0; s < outTris.Length; s++) outTris[s] = new List<int>(m.Submeshes[s].Count + 64);
            for (int i = 0; i < tris.Count; i++)
            {
                var (s, a, b, c) = tris[i];
                var o = outTris[s];
                bool sab = split.Contains(Edge(weld[a], weld[b])), sbc = split.Contains(Edge(weld[b], weld[c])), sca = split.Contains(Edge(weld[c], weld[a]));
                int count = (sab ? 1 : 0) + (sbc ? 1 : 0) + (sca ? 1 : 0);
                if (count == 0) { o.Add(a); o.Add(b); o.Add(c); continue; }
                if (count == 3 || marked[i])
                {
                    int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    o.AddRange(new[] { a, ab, ca, ab, b, bc, ca, bc, c, ab, bc, ca });
                    continue;
                }
                // One split edge (two cannot be left after the closure): the triangle in two, keeping its winding.
                if (sab) { int x = Mid(a, b); o.AddRange(new[] { a, x, c, x, b, c }); }
                else if (sbc) { int x = Mid(b, c); o.AddRange(new[] { a, b, x, a, x, c }); }
                else { int x = Mid(c, a); o.AddRange(new[] { a, b, x, x, b, c }); }
            }
            for (int s = 0; s < outTris.Length; s++) m.Submeshes[s] = outTris[s];
            return m.Count - n0;
        }

        private static Vector3 WeldShaped(List<int> corners, MeshData m, ShapeFrame f)
        {
            Vector3 s = Vector3.Zero;
            foreach (int v in corners) s += m.Normals[v] + f.NormalDelta[v];
            return s;
        }

        /// <summary>The middle of the edge a - b on a smooth surface through both with these normals (the cubic of PN triangles at t = 1/2).</summary>
        public static Vector3 Curved(Vector3 a, Vector3 b, Vector3 na, Vector3 nb)
        {
            Vector3 d = b - a;
            return (a + b) * 0.5f + (nb * Vector3.Dot(d, nb) - na * Vector3.Dot(d, na)) * 0.125f;
        }

        private static Vector3 Unit(Vector3 v, Vector3 fallback)
        {
            float l = v.Length();
            return l > 1e-12f ? v / l : fallback;
        }
    }
}
