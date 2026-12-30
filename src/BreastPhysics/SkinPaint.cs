using System;
using System.Collections.Generic;
using BreastPhysics.Logic;
using UnityEngine;
using NVector2 = System.Numerics.Vector2;
using NVector3 = System.Numerics.Vector3;
using NVector4 = System.Numerics.Vector4;

namespace BreastPhysics
{
    /// <summary>
    /// The skin texture with defined areolas (<see cref="AreolaPaint"/>): a readable copy drawn by the GPU (the game's texture cannot be
    /// read), at a larger size, repainted round each nipple through the body mesh (each texel's place on her skin), and a normal map
    /// for the small bumps. In memory only.
    /// </summary>
    internal static class SkinPaint
    {
        public const float Bin = 0.0005f;          // m, rings of the profile
        public const float MeasureReach = 0.04f;   // m

        /// <summary>A readable copy of <paramref name="src"/> at size x size (values as stored: sRGB stays sRGB).</summary>
        public static Texture2D ReadBack(Texture src, int size)
        {
            var rt = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var before = RenderTexture.active;
            try
            {
                Graphics.Blit(src, rt);
                RenderTexture.active = rt;
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, true, false) { name = src.name + " (BreastPhysics)", hideFlags = HideFlags.DontUnloadUnusedAsset };
                tex.ReadPixels(new Rect(0, 0, size, size), 0, 0, false);
                return tex;
            }
            finally
            {
                RenderTexture.active = before;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        /// <summary>The areola as painted round this nipple: mean colours in rings out to 4 cm.</summary>
        public static AreolaPaint Measure(Texture2D tex, MeshData m, IReadOnlyList<NVector3> pos, NippleFrame f, int side)
        {
            float reach = MeasureReach / f.Unit;
            var tris = Near(m, pos, f, reach);
            if (tris.Count == 0) return null;
            int size = tex.width;
            var box = Box(m, tris, size, 2);
            var block = tex.GetPixels(box.x, box.y, box.w, box.h);
            int bins = (int)(MeasureReach / Bin);
            var sum = new NVector3[bins];
            var count = new int[bins];
            foreach (var (a, b, c) in tris)
                Raster.Triangle(Uv(m, a, size), Uv(m, b, size), Uv(m, c, size), size, size, (x, y, wa, wb, wc) =>
                {
                    if (x < box.x || y < box.y || x >= box.x + box.w || y >= box.y + box.h) return;
                    NVector3 p = pos[a] * wa + pos[b] * wb + pos[c] * wc;
                    int k = (int)(f.Radial(p) * f.Unit / Bin);
                    if (k >= bins) return;
                    Color col = block[(y - box.y) * box.w + (x - box.x)];
                    sum[k] += new NVector3(col.r, col.g, col.b);
                    count[k]++;
                });
            var rings = new NVector3[bins];
            for (int k = 0; k < bins; k++) rings[k] = count[k] > 0 ? sum[k] / count[k] : new NVector3(float.NaN);
            var paint = new AreolaPaint(1013 * (side + 1));
            return paint.Measure(rings, Bin, 8, f.NippleRadius * f.Unit) ? paint : null;
        }

        /// <summary>Repaints both areolas on <paramref name="tex"/> (still readable) and returns a normal map of their bumps (null:
        /// <paramref name="normalSize"/> 0).</summary>
        public static Texture2D Paint(Texture2D tex, MeshData m, IReadOnlyList<NVector3> pos, NippleFrame[] frames, AreolaPaint[] paints, int normalSize, out string report)
        {
            report = "";
            int size = tex.width;
            Texture2D normal = null;
            if (normalSize > 0)
            {
                normal = new Texture2D(normalSize, normalSize, TextureFormat.RGBA32, true, true) { name = "BreastPhysics.SkinNormal", hideFlags = HideFlags.DontUnloadUnusedAsset };
                var flat = new Color32[normalSize * normalSize];
                Color32 up = default;
                up.r = 128; up.g = 128; up.b = 255; up.a = 255;
                for (int i = 0; i < flat.Length; i++) flat[i] = up;
                normal.SetPixels32(flat);
            }
            for (int s = 0; s < 2; s++)
            {
                var f = frames[s];
                var paint = paints[s];
                if (f == null || paint == null) continue;
                paint.PlaceBumps(11);
                float reach = paint.AreolaRadius * 1.7f / f.Unit;
                var tris = Near(m, pos, f, reach);
                int blur = Math.Max(1, (int)Math.Round(1.3f * size / 2048f));
                var box = Box(m, tris, size, blur * 2 + 2);
                var block = tex.GetPixels(box.x, box.y, box.w, box.h);
                var painted = new NVector4[block.Length];
                for (int i = 0; i < painted.Length; i++) { var c0 = block[i]; painted[i] = new NVector4(c0.r, c0.g, c0.b, c0.a); }
                var smooth = BoxBlur(BoxBlur(painted, box.w, box.h, blur), box.w, box.h, blur);
                var output = new Color[block.Length];
                for (int i = 0; i < output.Length; i++) { output[i].r = painted[i].X; output[i].g = painted[i].Y; output[i].b = painted[i].Z; output[i].a = painted[i].W; }
                var done = new bool[painted.Length];
                int texels = 0;
                foreach (var (a, b, c) in tris)
                    Raster.Triangle(Uv(m, a, size), Uv(m, b, size), Uv(m, c, size), size, size, (x, y, wa, wb, wc) =>
                    {
                        if (x < box.x || y < box.y || x >= box.x + box.w || y >= box.y + box.h) return;
                        int i = (y - box.y) * box.w + (x - box.x);
                        if (done[i]) return;
                        done[i] = true;
                        NVector3 p = pos[a] * wa + pos[b] * wb + pos[c] * wc;
                        float r = f.Radial(p) * f.Unit;
                        NVector4 o = painted[i], sm = smooth[i];
                        NVector3 col = paint.Color(r, f.Angle(p), new NVector3(o.X, o.Y, o.Z), new NVector3(sm.X, sm.Y, sm.Z));
                        output[i].r = col.X; output[i].g = col.Y; output[i].b = col.Z;
                        texels++;
                    });
                tex.SetPixels(box.x, box.y, box.w, box.h, output);
                report += (s == 0 ? "L" : "R") + " " + texels + " texels repainted; ";
                if (normal != null) Bumps(normal, m, pos, f, paint, tris, ref report);
            }
            if (normal != null) normal.Apply(true, true);
            return normal;
        }

        /// <summary>The details' heights on the normal map's grid, then their slopes as tangent-space normals (x along u, y along v).</summary>
        private static void Bumps(Texture2D normal, MeshData m, IReadOnlyList<NVector3> pos, NippleFrame f, AreolaPaint paint, List<(int, int, int)> tris, ref string report)
        {
            int size = normal.width;
            var box = Box(m, tris, size, 2);
            int n = box.w * box.h;
            var height = new float[n];
            var perU = new float[n];      // metres per texel along u, along v
            var perV = new float[n];
            foreach (var (a, b, c) in tris)
            {
                NVector3 e1 = pos[b] - pos[a], e2 = pos[c] - pos[a];
                NVector2 d1 = m.Uv[b] - m.Uv[a], d2 = m.Uv[c] - m.Uv[a];
                float det = d1.X * d2.Y - d2.X * d1.Y;
                if (Math.Abs(det) < 1e-12f) continue;
                float mu = ((e1 * d2.Y - e2 * d1.Y) / det).Length() * f.Unit / size, mv = ((e2 * d1.X - e1 * d2.X) / det).Length() * f.Unit / size;
                Raster.Triangle(Uv(m, a, size), Uv(m, b, size), Uv(m, c, size), size, size, (x, y, wa, wb, wc) =>
                {
                    if (x < box.x || y < box.y || x >= box.x + box.w || y >= box.y + box.h) return;
                    int i = (y - box.y) * box.w + (x - box.x);
                    if (perU[i] > 0f) return;
                    NVector3 p = pos[a] * wa + pos[b] * wb + pos[c] * wc;
                    height[i] = paint.Height(f.Radial(p) * f.Unit, f.Angle(p));
                    perU[i] = mu;
                    perV[i] = mv;
                });
            }
            var block = new Color32[n];
            int bumped = 0;
            for (int y = 0; y < box.h; y++)
                for (int x = 0; x < box.w; x++)
                {
                    int i = y * box.w + x;
                    float su = 0f, sv = 0f;
                    if (perU[i] > 0f && x > 0 && x + 1 < box.w && perU[i - 1] > 0f && perU[i + 1] > 0f) su = (height[i + 1] - height[i - 1]) / (2f * perU[i]);
                    if (perV[i] > 0f && y > 0 && y + 1 < box.h && perV[i - box.w] > 0f && perV[i + box.w] > 0f) sv = (height[i + box.w] - height[i - box.w]) / (2f * perV[i]);
                    var nn = NVector3.Normalize(new NVector3(-su, -sv, 1f));
                    if (su != 0f || sv != 0f) bumped++;
                    block[i].r = (byte)Math.Round((nn.X * 0.5f + 0.5f) * 255f); block[i].g = (byte)Math.Round((nn.Y * 0.5f + 0.5f) * 255f);
                    block[i].b = (byte)Math.Round((nn.Z * 0.5f + 0.5f) * 255f); block[i].a = 255;
                }
            normal.SetPixels32(box.x, box.y, box.w, box.h, block);
            report += bumped + " normal texels; ";
        }

        /// <summary>Triangles with a corner within <paramref name="reach"/> (mesh units) of the nipple's axis, in front.</summary>
        private static List<(int, int, int)> Near(MeshData m, IReadOnlyList<NVector3> pos, NippleFrame f, float reach)
        {
            var list = new List<(int, int, int)>();
            var near = new bool[m.Count];
            for (int v = 0; v < m.Count; v++) near[v] = f.Radial(pos[v]) < reach && f.Along(pos[v]) > -reach;
            foreach (var t in m.Submeshes)
                for (int i = 0; i + 2 < t.Count; i += 3)
                    if (near[t[i]] || near[t[i + 1]] || near[t[i + 2]]) list.Add((t[i], t[i + 1], t[i + 2]));
            return list;
        }

        private static (int x, int y, int w, int h) Box(MeshData m, List<(int, int, int)> tris, int size, int margin)
        {
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            foreach (var (a, b, c) in tris)
                foreach (int v in new[] { a, b, c })
                {
                    var uv = m.Uv[v] * size;
                    x0 = Math.Min(x0, uv.X); y0 = Math.Min(y0, uv.Y); x1 = Math.Max(x1, uv.X); y1 = Math.Max(y1, uv.Y);
                }
            int bx = Math.Clamp((int)Math.Floor(x0) - margin, 0, size - 1), by = Math.Clamp((int)Math.Floor(y0) - margin, 0, size - 1);
            int ex = Math.Clamp((int)Math.Ceiling(x1) + margin, bx + 1, size), ey = Math.Clamp((int)Math.Ceiling(y1) + margin, by + 1, size);
            return (bx, by, ex - bx, ey - by);
        }

        private static NVector2 Uv(MeshData m, int v, int size) => m.Uv[v] * size;

        private static NVector4[] BoxBlur(NVector4[] src, int w, int h, int r)
        {
            var tmp = new NVector4[src.Length];
            var dst = new NVector4[src.Length];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    NVector4 s = default; int n = 0;
                    for (int k = Math.Max(0, x - r); k <= Math.Min(w - 1, x + r); k++) { s += src[y * w + k]; n++; }
                    tmp[y * w + x] = s / n;
                }
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    NVector4 s = default; int n = 0;
                    for (int k = Math.Max(0, y - r); k <= Math.Min(h - 1, y + r); k++) { s += tmp[k * w + x]; n++; }
                    dst[y * w + x] = s / n;
                }
            return dst;
        }
    }
}
