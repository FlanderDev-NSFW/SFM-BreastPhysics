using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using BreastPhysics.Logic;
using UnityEngine;
using UnityEngine.Rendering;
using NVector2 = System.Numerics.Vector2;
using NVector3 = System.Numerics.Vector3;
using NVector4 = System.Numerics.Vector4;
using NMatrix = System.Numerics.Matrix4x4;

namespace BreastPhysics
{
    /// <summary>
    /// Her body mesh rebuilt so the nipples can be drawn out on their own: the game's mesh cannot be read, so it is measured from drawn
    /// copies (BakeMesh): every bone moved once for its weights (<see cref="BoneWeights"/>), every blend shape on once for its shape,
    /// all taken back to the mesh's own space. Around each nipple the triangles are split finer (<see cref="Refine"/>), two new bones
    /// (areola, and the nipple below it) take a share of the breast bone's weight there, and a blend shape <c>BP_Areola</c> gives the
    /// areola a little rise. Built once a session, in memory only (nothing of the game's model is written anywhere), and put on the
    /// renderer with the new bones under each breast bone.
    /// </summary>
    internal sealed class NippleBody
    {
        public const string PuffShape = "BP_Areola";

        public Mesh Mesh;
        public string Key;                      // of the original mesh it was built from
        public MeshData Data;                   // mesh space, refined
        public List<NVector3> Shaped;           // Data's positions with her blend shapes as at the build (the nipple's own at 0)
        public int Bones;                       // the original mesh's bones; the new ones follow: areola L, nipple L, areola R, nipple R
        public int Shapes;                      // the original's blend shapes; BP_Areola follows
        public readonly NippleFrame[] Frames = new NippleFrame[2];
        public readonly int[] Breast = new int[2];
        public readonly Vector3[] RestPosition = new Vector3[2];       // areola bone in its breast bone's frame
        public readonly Quaternion[] RestRotation = new Quaternion[2];
        public readonly Vector3[] SphereCentre = new Vector3[2];       // the skin round the areola as a sphere, breast bone's frame
        public readonly float[] SphereRadius = new float[2];           // m at build
        public readonly int[][] Ring = new int[2][];                   // vertices round the nipple's base (its length is measured from them)
        public readonly AreolaPaint[] Paint = new AreolaPaint[2];
        public Matrix4x4[] BindPoses;           // the original bones'
        public Matrix4x4[] AllPoses;            // with the new bones'
        public string Report = "";
        public int Submesh = -1;                // the submesh (= material) the nipples are on

        public int Areola(int side) => Bones + 2 * side;
        public int Nipple(int side) => Bones + 2 * side + 1;

        // --- building ------------------------------------------------------------------------------------------------------------

        public sealed class Settings
        {
            public int Levels = 2;
            public float Tent = 2.2f;           // the cone of a pull reaches this x the areola's radius
            public float PuffMm = 0.8f;
            public Texture Texture;             // the skin's texture, to find the areola on (null: its size is guessed)
            public int TextureSize = 4096;
        }

        /// <param name="breasts">Breast_L, Breast_R.</param>
        /// <param name="anchors">The game's piercing points on them (PiasPosition): near the nipple, +z out of it.</param>
        public static NippleBody Build(SkinnedMeshRenderer smr, Transform[] breasts, Transform[] anchors, Settings set, out Texture2D readable)
        {
            readable = null;
            var clock = Stopwatch.StartNew();
            var log = new StringBuilder();
            Mesh orig = smr.sharedMesh;
            Transform rt = smr.transform;
            var bonesIl = smr.bones;
            int nb = bonesIl.Length;
            var bones = new Transform[nb];
            for (int i = 0; i < nb; i++) bones[i] = bonesIl[i];
            var bpIl = orig.bindposes;
            if (bpIl.Length != nb) throw new InvalidOperationException("bind poses " + bpIl.Length + " for " + nb + " bones");
            var bp = new Matrix4x4[nb];
            for (int i = 0; i < nb; i++) bp[i] = bpIl[i];
            var body = new NippleBody { Key = KeyOf(orig), Bones = nb, Shapes = orig.blendShapeCount };
            for (int s = 0; s < 2; s++)
            {
                body.Breast[s] = Array.FindIndex(bones, b => b != null && b.GetInstanceID() == breasts[s].GetInstanceID());
                if (body.Breast[s] < 0) throw new InvalidOperationException("breast bone " + breasts[s].name + " is not a bone of " + smr.name);
            }
            int nv = orig.vertexCount, ns = orig.blendShapeCount;
            var kept = new float[ns];
            for (int k = 0; k < ns; k++) { kept[k] = smr.GetBlendShapeWeight(k); smr.SetBlendShapeWeight(k, 0f); }
            var bake = new Mesh { name = "BreastPhysics.Bake" };
            MeshData m;
            try
            {
                smr.BakeMesh(bake, true);
                NVector3[] p0 = Points(bake.vertices), n0 = Points(bake.normals);
                if (p0.Length != nv) throw new InvalidOperationException("baked " + p0.Length + " of " + nv + " vertices");
                // Drawn copy -> world (api-notes "Bake to world": with the renderer's lossy scale); checked by the skeleton's root below.
                NMatrix toWorld = M(Matrix4x4.TRS(rt.position, rt.rotation, rt.lossyScale));
                Transform top = Top(bones, rt);
                float calibrated = 1f;
                if (top != null)
                {
                    Vector3 step = rt.rotation * Vector3.up;
                    float[] share = Moved(smr, bake, top, p0, toWorld, step);
                    double sum = 0; foreach (float x in share) sum += x;
                    calibrated = (float)(sum / share.Length);
                    log.Append("root ").Append(top.name).Append(" moves ").Append(calibrated.ToString("0.0000", CultureInfo.InvariantCulture)).Append("; ");
                    if (Math.Abs(calibrated - 1f) > 0.02f && calibrated > 0.1f)
                        toWorld = M(Matrix4x4.TRS(rt.position, rt.rotation, rt.lossyScale / calibrated));
                }
                // Each bone's weights.
                var moved = new float[nb][];
                Vector3 unitStep = rt.rotation * Vector3.up;
                var above = new HashSet<int>();
                for (var t = rt; t != null; t = t.parent) above.Add(t.GetInstanceID());
                for (int b = 0; b < nb; b++)
                {
                    if (bones[b] == null) continue;
                    if (above.Contains(bones[b].GetInstanceID())) { log.Append(bones[b].name).Append(" is above the renderer, not measured; "); continue; }
                    var share = Moved(smr, bake, bones[b], p0, toWorld, unitStep);
                    float most = 0f; foreach (float x in share) most = Math.Max(most, x);
                    if (most > 1e-3f) moved[b] = share;
                }
                var parent = new int[nb];
                var index = new Dictionary<int, int>();
                for (int b = 0; b < nb; b++) if (bones[b] != null && !index.ContainsKey(bones[b].GetInstanceID())) index[bones[b].GetInstanceID()] = b;
                for (int b = 0; b < nb; b++)
                {
                    parent[b] = -1;
                    for (var t = bones[b] == null ? null : bones[b].parent; t != null; t = t.parent)
                        if (index.TryGetValue(t.GetInstanceID(), out int pi)) { parent[b] = pi; break; }
                }
                var skin = BoneWeights.FromMoves(moved, parent, nv, out float worstSum);
                // Back to the mesh's own space.
                var skinning = new NMatrix[nb];
                for (int b = 0; b < nb; b++) skinning[b] = bones[b] == null ? NMatrix.Identity : M(bp[b]) * M(bones[b].localToWorldMatrix);
                var inverse = new NMatrix[nv];
                m = new MeshData();
                float worst = 0f;
                for (int v = 0; v < nv; v++)
                {
                    NMatrix k = Blend(skinning, skin[v]);
                    NMatrix.Invert(k, out inverse[v]);
                    NVector3 world = NVector3.Transform(p0[v], toWorld);
                    NVector3 local = NVector3.Transform(world, inverse[v]);
                    m.Positions.Add(local);
                    m.Normals.Add(Unit(NVector3.TransformNormal(Unit(NVector3.TransformNormal(n0[v], toWorld)), inverse[v])));
                    m.Skin.Add(skin[v]);
                    worst = Math.Max(worst, NVector3.Distance(Skinned(skinning, skin[v], local), world));
                }
                log.Append("weights (sum off by ").Append(worstSum.ToString("0.000", CultureInfo.InvariantCulture)).Append(") give the drawn mesh back within ")
                   .Append((worst * 1000f).ToString("0.000", CultureInfo.InvariantCulture)).Append(" mm; ");
                {
                    NVector3 lo = new NVector3(float.MaxValue), hi = new NVector3(float.MinValue);
                    foreach (var q in m.Positions) { lo = NVector3.Min(lo, q); hi = NVector3.Max(hi, q); }
                    var ob = orig.bounds;
                    log.Append("bounds ").Append(V(lo)).Append(" - ").Append(V(hi)).Append(" (game's ").Append(V(N(ob.min))).Append(" - ").Append(V(N(ob.max))).Append("); ");
                }
                if (worst > 0.002f) throw new InvalidOperationException("the measured weights do not give her mesh back (" + (worst * 1000f).ToString("0.0", CultureInfo.InvariantCulture) + " mm off): " + log);
                foreach (var u in bake.uv) m.Uv.Add(new NVector2(u.x, u.y));
                var uv1 = bake.uv2;
                if (uv1.Length == nv) { m.Uv1 = new List<NVector2>(nv); foreach (var u in uv1) m.Uv1.Add(new NVector2(u.x, u.y)); }
                var colors = bake.colors;
                if (colors.Length == nv) { m.Colors = new List<NVector4>(nv); foreach (var c in colors) m.Colors.Add(new NVector4(c.r, c.g, c.b, c.a)); }
                for (int s = 0; s < bake.subMeshCount; s++) m.Submeshes.Add(new List<int>(bake.GetTriangles(s)));
                // Each blend shape's frames.
                for (int k = 0; k < ns; k++)
                {
                    var shape = new BlendShape { Name = orig.GetBlendShapeName(k) };
                    int frames = orig.GetBlendShapeFrameCount(k);
                    for (int f = 0; f < frames; f++)
                    {
                        float fw = orig.GetBlendShapeFrameWeight(k, f);
                        smr.SetBlendShapeWeight(k, fw);
                        smr.BakeMesh(bake, true);
                        smr.SetBlendShapeWeight(k, 0f);
                        NVector3[] pk = Points(bake.vertices), nk = Points(bake.normals);
                        var frame = new ShapeFrame { Weight = fw };
                        for (int v = 0; v < nv; v++)
                        {
                            NVector3 d = pk[v] - p0[v];
                            frame.Delta.Add(d.LengthSquared() < 1e-16f ? NVector3.Zero : NVector3.TransformNormal(NVector3.TransformNormal(d, toWorld), inverse[v]));
                            NVector3 dn = nk[v] - n0[v];
                            frame.NormalDelta.Add(dn.LengthSquared() < 1e-14f ? NVector3.Zero
                                : Unit(NVector3.TransformNormal(Unit(NVector3.TransformNormal(nk[v], toWorld)), inverse[v])) - m.Normals[v]);
                        }
                        shape.Frames.Add(frame);
                    }
                    m.Shapes.Add(shape);
                }
                body.BindPoses = bp;
                log.Append(nv).Append(" vertices, ").Append(nb).Append(" bones, ").Append(ns).Append(" shapes measured in ")
                   .Append(clock.ElapsedMilliseconds).Append(" ms; ");

                // The nipples, on her body as it is shaped now (her breast size moves them by centimetres), with the nipple's own shapes off.
                var weightsNow = (float[])kept.Clone();
                for (int k = 0; k < ns; k++) if (m.Shapes[k].Name == "Chikubi" || m.Shapes[k].Name == "Chikubi_up") weightsNow[k] = 0f;
                var shaped = ShapedPositions(m, weightsNow);
                int chikubi = m.Shapes.FindIndex(s => s.Name == "Chikubi");
                for (int s = 0; s < 2; s++)
                {
                    NMatrix kb = skinning[body.Breast[s]];
                    NMatrix.Invert(kb, out NMatrix kbInv);
                    NVector3 anchor = NVector3.Transform(N(anchors[s].position), kbInv), guess = NVector3.TransformNormal(N(anchors[s].forward), kbInv);
                    float unit = NVector3.TransformNormal(Unit(guess), kb).Length();
                    float search = Mathf.Clamp(0.012f * anchors[s].lossyScale.z, 0.012f, 0.06f);
                    var f = NippleFrame.Find(shaped, m.Normals, anchor, guess, unit, search);
                    if (f == null)
                    {
                        float near = float.MaxValue; int at = -1;
                        NVector3 aw = N(anchors[s].position);
                        for (int v = 0; v < nv; v++) { float d = NVector3.Distance(NVector3.Transform(p0[v], toWorld), aw); if (d < near) { near = d; at = v; } }
                        throw new InvalidOperationException("no nipple near the piercing point " + s + " (mesh " + V(anchor) + ", unit " + unit + ", search " + search +
                            "; nearest drawn vertex " + at + " " + (near * 100f).ToString("0.0", CultureInfo.InvariantCulture) + " cm from it, in mesh space " + (at >= 0 ? V(shaped[at]) : "-") + "): " + log);
                    }
                    float bin = 0.0005f / unit;
                    float rn = float.NaN;
                    if (chikubi >= 0)
                    {
                        var frame = m.Shapes[chikubi].Frames[m.Shapes[chikubi].Frames.Count - 1];
                        var rings = f.Rings(shaped, i => NVector3.Dot(frame.Delta[i], f.Axis), bin, 40, 0.02f / unit);
                        // Her Chikubi shape raises the nipple on a mound (the areola, ~1 cm out): the nipple's edge is half way down to that
                        // mound, so only the rings out to 12 mm count, the last 3 mm of them as the mound.
                        int innerRings = Math.Min(rings.Length, (int)(0.012f / unit / bin));
                        var inner = new float[innerRings];
                        Array.Copy(rings, inner, innerRings);
                        rn = NippleFrame.HalfWay(inner, bin, Math.Max(2, (int)(0.003f / unit / bin)), out _, out _);
                        if (s == 0)
                        {
                            log.Append("Chikubi out by radius (mm, every mm):");
                            for (int r = 0; r < rings.Length; r += 2) log.Append(' ').Append(float.IsNaN(rings[r]) ? "-" : (rings[r] * unit * 1000f).ToString("0.0", CultureInfo.InvariantCulture));
                            log.Append("; ");
                        }
                    }
                    f.NippleRadius = float.IsNaN(rn) ? 0.0045f / unit : Mathf.Clamp(rn, 0.0025f / unit, 0.008f / unit);
                    var heights = f.Rings(shaped, i => f.Along(shaped[i]), bin, 40, 0.02f / unit);
                    float around = 0f; int count = 0;
                    for (int r = 0; r < heights.Length; r++)
                    {
                        float at = (r + 0.5f) * bin;
                        if (at >= f.NippleRadius * 1.3f && at <= f.NippleRadius * 1.8f && !float.IsNaN(heights[r])) { around += heights[r]; count++; }
                    }
                    f.Rest = count > 0 ? Math.Max(0.0003f / unit, -around / count) : 0.001f / unit;
                    f.Base = f.Tip - f.Axis * f.Rest;
                    f.AreolaRadius = f.NippleRadius * 2.9f;          // replaced by the painted one below
                    body.Frames[s] = f;
                }
                // The areolas as painted (their size; also what the new paint keeps).
                if (set.Texture != null)
                {
                    readable = SkinPaint.ReadBack(set.Texture, set.TextureSize);
                    for (int s = 0; s < 2; s++)
                    {
                        var paint = SkinPaint.Measure(readable, m, shaped, body.Frames[s], s);
                        if (paint == null) { log.Append(Side(s)).Append(" areola not found on the texture; "); continue; }
                        body.Paint[s] = paint;
                        body.Frames[s].AreolaRadius = Mathf.Clamp(paint.AreolaRadius / body.Frames[s].Unit, body.Frames[s].NippleRadius * 1.6f, 0.03f / body.Frames[s].Unit);
                    }
                }
                for (int s = 0; s < 2; s++)
                {
                    var f = body.Frames[s];
                    log.Append(Side(s)).Append(" nipple r ").Append(Mm(f.NippleRadius * f.Unit)).Append(" mm, out ").Append(Mm(f.Rest * f.Unit)).Append(" mm, areola r ")
                       .Append(Mm(f.AreolaRadius * f.Unit)).Append(" mm; ");
                }
                // Finer round the nipples.
                int before = m.Count;
                for (int level = 0; level < set.Levels; level++)
                {
                    int lv = level;
                    var at = level == 0 ? shaped : ShapedPositions(m, weightsNow);
                    Refine.Split(m, (a, b, c) =>
                    {
                        NVector3 centre = (at[a] + at[b] + at[c]) / 3f;
                        foreach (var f in body.Frames)
                        {
                            float reach = lv == 0 ? f.AreolaRadius * set.Tent : f.NippleRadius * 1.7f;
                            if (f.Radial(centre) < reach && f.Along(centre) > -f.AreolaRadius * set.Tent) return true;
                        }
                        return false;
                    });
                }
                log.Append(m.Count - before).Append(" vertices added; ");
                shaped = ShapedPositions(m, weightsNow);
                body.Shaped = shaped;
                // The new bones' share of the breast bones' weight.
                for (int s = 0; s < 2; s++)
                {
                    var f = body.Frames[s];
                    int breast = body.Breast[s];
                    for (int v = 0; v < m.Count; v++)
                    {
                        var p = shaped[v];
                        float a = f.AreolaShare(p, set.Tent);
                        if (a <= 0f) continue;
                        float n = Math.Min(a, f.NippleShare(p));
                        m.Skin[v] = m.Skin[v].Split(breast, new[] { (body.Nipple(s), n), (body.Areola(s), a - n) });
                    }
                }
                // A little rise of the areola (a blend shape the mod sets).
                var puff = new BlendShape { Name = PuffShape };
                var pf = new ShapeFrame { Weight = 100f };
                for (int v = 0; v < m.Count; v++) { pf.Delta.Add(NVector3.Zero); pf.NormalDelta.Add(NVector3.Zero); }
                for (int s = 0; s < 2; s++)
                {
                    var f = body.Frames[s];
                    float height = set.PuffMm / 1000f / f.Unit * (f.AreolaRadius * f.Unit / 0.013f);
                    for (int v = 0; v < m.Count; v++)
                    {
                        var p = shaped[v];
                        float r = f.Radial(p), along = f.Along(p);
                        if (r > f.AreolaRadius * 1.2f || along < -f.AreolaRadius) continue;
                        float x = (r - 0.7f * f.AreolaRadius) / (0.45f * f.AreolaRadius);
                        float h = height * (1f - NippleFrame.Smooth(x));
                        if (h <= 0f) continue;
                        float slope = x > 0f && x < 1f ? -height * 6f * x * (1f - x) / (0.45f * f.AreolaRadius) : 0f;
                        NVector3 off = p - f.Tip - f.Axis * along;
                        NVector3 radial = off.LengthSquared() > 1e-16f ? NVector3.Normalize(off) : NVector3.Zero;
                        pf.Delta[v] += f.Axis * h;
                        NVector3 n = m.Normals[v];
                        pf.NormalDelta[v] += NVector3.Normalize(n - radial * slope) - n;
                    }
                }
                puff.Frames.Add(pf);
                m.Shapes.Add(puff);
                // The skin round each areola as a sphere (for what hangs there), and the ring at the nipple's base.
                for (int s = 0; s < 2; s++)
                {
                    var f = body.Frames[s];
                    var pts = new List<NVector3>();
                    var ring = new List<int>();
                    for (int v = 0; v < m.Count; v++)
                    {
                        var p = shaped[v];
                        float r = f.Radial(p), along = f.Along(p);
                        if (along < -f.AreolaRadius * 3f) continue;
                        if (r > f.AreolaRadius * 1.4f && r < f.AreolaRadius * 3f) pts.Add(p);
                        if (r > f.NippleRadius * 1.35f && r < f.NippleRadius * 1.75f && along > -f.AreolaRadius) ring.Add(v);
                    }
                    // At most 32, spread round it.
                    ring.Sort((a, b) => f.Angle(shaped[a]).CompareTo(f.Angle(shaped[b])));
                    var picked = new List<int>();
                    for (int i = 0; i < ring.Count; i += Math.Max(1, ring.Count / 32)) picked.Add(ring[i]);
                    body.Ring[s] = picked.ToArray();
                    Matrix4x4 local = bp[body.Breast[s]];
                    if (NippleFrame.FitSphere(pts, out NVector3 c, out float radius))
                    {
                        body.SphereCentre[s] = local.MultiplyPoint3x4(U(c));
                        body.SphereRadius[s] = radius * f.Unit;
                    }
                    // The areola bone: at the nipple's base, +z along it, in the breast bone's frame.
                    body.RestPosition[s] = local.MultiplyPoint3x4(U(f.Base));
                    Vector3 axis = local.MultiplyVector(U(f.Axis)).normalized, up = local.MultiplyVector(U(f.Across2)).normalized;
                    body.RestRotation[s] = Quaternion.LookRotation(axis, up);
                    log.Append(Side(s)).Append(" skin sphere r ").Append(Mm(body.SphereRadius[s])).Append(" mm; ");
                }
                for (int sub = 0; sub < m.Submeshes.Count && body.Submesh < 0; sub++)
                    if (m.Submeshes[sub].Contains(body.Frames[0].TipVertex)) body.Submesh = sub;
                body.Data = m;
                body.Mesh = Assemble(orig, body);
                log.Append("built in ").Append(clock.ElapsedMilliseconds).Append(" ms");
                body.Report = log.ToString();
                return body;
            }
            finally
            {
                for (int k = 0; k < ns; k++) smr.SetBlendShapeWeight(k, kept[k]);
                UnityEngine.Object.Destroy(bake);
            }
        }

        /// <summary>A Unity mesh from the data: the original's blend shapes in their order (the game sets them by index), then BP_Areola;
        /// the bind poses of the new bones make them, at rest, move the skin as the breast bone does.</summary>
        private static Mesh Assemble(Mesh orig, NippleBody body)
        {
            var m = body.Data;
            int n = m.Count;
            var mesh = new Mesh { name = orig.name + " (BreastPhysics)", hideFlags = HideFlags.DontUnloadUnusedAsset };
            mesh.indexFormat = n > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.vertices = Vectors(m.Positions);
            mesh.normals = Vectors(m.Normals);
            mesh.uv = Uvs(m.Uv);
            if (m.Uv1 != null) mesh.uv2 = Uvs(m.Uv1);
            if (m.Colors != null)
            {
                var col = new Color[n];
                for (int i = 0; i < n; i++) { col[i].r = m.Colors[i].X; col[i].g = m.Colors[i].Y; col[i].b = m.Colors[i].Z; col[i].a = m.Colors[i].W; }
                mesh.colors = col;
            }
            mesh.subMeshCount = m.Submeshes.Count;
            for (int s = 0; s < m.Submeshes.Count; s++) mesh.SetTriangles(m.Submeshes[s].ToArray(), s);
            var weights = new BoneWeight[n];
            for (int i = 0; i < n; i++)
            {
                var k = m.Skin[i];
                weights[i].m_BoneIndex0 = k.I0; weights[i].m_Weight0 = k.W0; weights[i].m_BoneIndex1 = k.I1; weights[i].m_Weight1 = k.W1;
                weights[i].m_BoneIndex2 = k.I2; weights[i].m_Weight2 = k.W2; weights[i].m_BoneIndex3 = k.I3; weights[i].m_Weight3 = k.W3;
            }
            mesh.boneWeights = weights;
            var poses = new Matrix4x4[body.Bones + 4];
            Array.Copy(body.BindPoses, poses, body.Bones);
            for (int s = 0; s < 2; s++)
            {
                Matrix4x4 rest = Matrix4x4.TRS(body.RestPosition[s], body.RestRotation[s], Vector3.one);
                poses[body.Areola(s)] = poses[body.Nipple(s)] = rest.inverse * body.BindPoses[body.Breast[s]];
            }
            mesh.bindposes = poses;
            body.AllPoses = poses;
            foreach (var shape in m.Shapes)
                foreach (var f in shape.Frames)
                    mesh.AddBlendShapeFrame(shape.Name, f.Weight, Vectors(f.Delta), Vectors(f.NormalDelta), null);
            mesh.RecalculateTangents();
            mesh.bounds = orig.bounds;
            return mesh;
        }

        // --- helpers ---------------------------------------------------------------------------------------------------------------

        /// <summary>The positions with blend shapes at these weights.</summary>
        internal static List<NVector3> ShapedPositions(MeshData m, float[] weights)
        {
            var r = new List<NVector3>(m.Positions);
            for (int k = 0; k < weights.Length && k < m.Shapes.Count; k++)
            {
                if (weights[k] == 0f || m.Shapes[k].Frames.Count == 0) continue;
                for (int v = 0; v < r.Count; v++) r[v] += ShapeAt(m.Shapes[k].Frames, v, weights[k]);
            }
            return r;
        }

        /// <summary>A blend shape's offset at weight w: frames interpolated (before the first: from nothing; past the last: on).</summary>
        internal static NVector3 ShapeAt(List<ShapeFrame> frames, int v, float w)
        {
            if (frames.Count == 1 || w <= frames[0].Weight) return frames[0].Delta[v] * (w / frames[0].Weight);
            for (int i = 1; i < frames.Count; i++)
                if (w <= frames[i].Weight || i == frames.Count - 1)
                {
                    float t = (w - frames[i - 1].Weight) / (frames[i].Weight - frames[i - 1].Weight);
                    return frames[i - 1].Delta[v] + (frames[i].Delta[v] - frames[i - 1].Delta[v]) * t;
                }
            return NVector3.Zero;
        }

        public static string KeyOf(Mesh mesh) => mesh.name + "|" + mesh.vertexCount + "|" + mesh.blendShapeCount + "|" + mesh.subMeshCount;

        /// <summary>Each vertex's share of a step that <paramref name="bone"/> is moved by (bone back where it was after).</summary>
        private static float[] Moved(SkinnedMeshRenderer smr, Mesh bake, Transform bone, NVector3[] p0, NMatrix toWorld, Vector3 step)
        {
            Vector3 lp = bone.localPosition;
            bone.position += step;
            try { smr.BakeMesh(bake, true); }
            finally { bone.localPosition = lp; }
            var p = Points(bake.vertices);
            NMatrix.Invert(toWorld, out NMatrix fromWorld);
            NVector3 e = NVector3.TransformNormal(N(step), fromWorld);
            float e2 = e.LengthSquared();
            var share = new float[p0.Length];
            for (int v = 0; v < p0.Length; v++) share[v] = NVector3.Dot(p[v] - p0[v], e) / e2;
            return share;
        }

        /// <summary>The highest transform above all the bones that is not above the renderer (moving it moves every bone and not the
        /// drawn copy's frame), or null.</summary>
        private static Transform Top(Transform[] bones, Transform renderer)
        {
            var rendererAbove = new HashSet<int>();
            for (var t = renderer; t != null; t = t.parent) rendererAbove.Add(t.GetInstanceID());
            Transform top = null;
            foreach (var b in bones)
            {
                if (b == null) continue;
                Transform last = null;
                for (var t = b; t != null && !rendererAbove.Contains(t.GetInstanceID()); t = t.parent) last = t;
                if (last == null) return null;
                if (top == null) top = last;
                else if (top.GetInstanceID() != last.GetInstanceID()) return null;
            }
            return top;
        }

        internal static NMatrix Blend(NMatrix[] m, Skin4 w)
        {
            var r = new NMatrix();
            for (int k = 0; k < 4; k++)
            {
                float x = w.Weight(k);
                if (x > 0f) r += m[w.Bone(k)] * x;
            }
            return r;
        }

        internal static NVector3 Skinned(NMatrix[] m, Skin4 w, NVector3 p)
        {
            NVector3 r = NVector3.Zero;
            for (int k = 0; k < 4; k++) if (w.Weight(k) > 0f) r += NVector3.Transform(p, m[w.Bone(k)]) * w.Weight(k);
            return r;
        }

        internal static NVector3[] Points(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3> a)
        {
            var r = new NVector3[a.Length];
            for (int i = 0; i < r.Length; i++) { var v = a[i]; r[i] = new NVector3(v.x, v.y, v.z); }
            return r;
        }

        /// <summary>A Unity matrix (column vectors) as a System.Numerics one (row vectors): transposed.</summary>
        internal static NMatrix M(Matrix4x4 u) => new NMatrix(u.m00, u.m10, u.m20, u.m30, u.m01, u.m11, u.m21, u.m31, u.m02, u.m12, u.m22, u.m32, u.m03, u.m13, u.m23, u.m33);

        internal static NVector3 Unit(NVector3 v)
        {
            float l = v.Length();
            return l > 1e-20f ? v / l : v;
        }

        // Fields set one by one: a Unity struct's constructor is a call into the game.
        private static Vector3[] Vectors(List<NVector3> list)
        {
            var r = new Vector3[list.Count];
            for (int i = 0; i < r.Length; i++) { r[i].x = list[i].X; r[i].y = list[i].Y; r[i].z = list[i].Z; }
            return r;
        }

        private static Vector2[] Uvs(List<NVector2> list)
        {
            var r = new Vector2[list.Count];
            for (int i = 0; i < r.Length; i++) { r[i].x = list[i].X; r[i].y = list[i].Y; }
            return r;
        }

        internal static NVector3 N(Vector3 v) => new NVector3(v.x, v.y, v.z);
        internal static Vector3 U(NVector3 v) => new Vector3(v.X, v.Y, v.Z);
        private static string V(NVector3 v) => "(" + v.X.ToString("0.###", CultureInfo.InvariantCulture) + ", " + v.Y.ToString("0.###", CultureInfo.InvariantCulture) + ", " + v.Z.ToString("0.###", CultureInfo.InvariantCulture) + ")";
        private static string Side(int s) => s == 0 ? "L" : "R";
        private static string Mm(float m) => (m * 1000f).ToString("0.0", CultureInfo.InvariantCulture);
    }
}
