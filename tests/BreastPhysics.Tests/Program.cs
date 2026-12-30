using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using BreastPhysics.Logic;

namespace BreastPhysics.Tests
{
    internal static class Program
    {
        private static int _passed, _failed;

        private static void Check(bool ok, string name)
        {
            if (ok) { _passed++; Console.WriteLine("  PASS  " + name); }
            else { _failed++; Console.WriteLine("  FAIL  " + name); }
        }

        private static string S(float f) => f.ToString("0.00", CultureInfo.InvariantCulture);

        private static readonly Vector3 Root = new Vector3(0, 1.2f, 0), Rest = new Vector3(0, 1.2f, 0.17f);
        private static readonly List<Tether> None = new List<Tether>();

        private static BreastSim Run(BreastSim sim, int frames, Func<int, Vector3> at, Func<int, List<Tether>> tethers = null, Vector3 gravity = default, BreastTuning t = null,
                                     Action<int, BreastSim> each = null, float dt = 1f / 60f)
        {
            t ??= new BreastTuning();
            for (int i = 0; i < frames; i++)
            {
                Vector3 o = at(i);
                sim.Update(dt, Root + o, Rest + o, gravity, t, tethers == null ? None : tethers(i));
                each?.Invoke(i, sim);
            }
            return sim;
        }

        private static int Main()
        {
            var tuning = new BreastTuning();

            // At rest it is at rest; carried along steadily too.
            var still = Run(new BreastSim(), 300, _ => Vector3.Zero);
            Check(still.Displacement.Length() < 1e-6f, "rest: nothing moves");
            var carried = Run(new BreastSim(), 400, i => new Vector3(0, 0, i / 60f * 5f));
            Check(carried.Displacement.Length() < 1e-3f, "carried steadily: at rest (" + S(carried.Displacement.Length() * 100) + " cm)");

            // A step: it swings on, a few times, and comes to rest.
            float most = 0f;
            int swings = 0;
            float last = 0f;
            var stopped = Run(new BreastSim(), 300, i => new Vector3(0, i < 30 ? i / 60f * 1.2f : 0.6f, 0), each: (i, s) =>
            {
                if (i < 30) return;
                float y = s.Displacement.Y;
                most = Math.Max(most, Math.Abs(y));
                if (y * last < 0 && Math.Abs(y) > 0.001f) swings++;
                if (Math.Abs(y) > 0.001f) last = y;
            });
            Check(most > 0.012f && most < 0.12f && swings >= 2 && swings <= 12, "stopped: swings on " + S(most * 100) + " cm, " + swings + " times through rest");
            Check(stopped.Displacement.Length() < 5e-4f && stopped.Velocity.Length() < 5e-3f, "stopped: and comes to rest");

            // Up and down as in walking: bounded, smooth.
            float walk = 0f, jump = 0f;
            Vector3 was = Vector3.Zero;
            Run(new BreastSim(), 600, i => new Vector3(0, 0.02f * (float)Math.Sin(i / 60f * 2 * Math.PI * 1.9), 0), each: (i, s) =>
            {
                if (i > 200) { walk = Math.Max(walk, s.Displacement.Length()); jump = Math.Max(jump, Vector3.Distance(was, s.Displacement)); }
                was = s.Displacement;
            });
            Check(walk > 0.005f && walk < 0.08f && jump < 0.02f, "walking: moves " + S(walk * 100) + " cm");

            // Independent of the frame rate.
            BreastSim At(float dt) => Run(new BreastSim(), (int)(0.9f / dt), i => new Vector3(0, i * dt < 0.4f ? i * dt * 1.2f : 0.48f, 0), dt: dt);
            float d60 = At(1f / 60f).Displacement.Y, d144 = At(1f / 144f).Displacement.Y, d30 = At(1f / 30f).Displacement.Y;
            Check(Math.Abs(d60 - d144) < 0.015f && Math.Abs(d60 - d30) < 0.025f, "frame rate: " + S(d30 * 100) + " / " + S(d60 * 100) + " / " + S(d144 * 100) + " cm at 30 / 60 / 144");

            // Gravity: hangs when she bends forward.
            var bent = Run(new BreastSim(), 400, _ => Vector3.Zero, gravity: new Vector3(0, 0, 9.81f));
            Check(bent.Displacement.Z > 0.005f && bent.Displacement.Z < 0.08f && bent.Velocity.Length() < 1e-3f, "bent: hangs " + S(bent.Displacement.Z * 100) + " cm");
            var side = Run(new BreastSim(), 400, _ => Vector3.Zero, gravity: new Vector3(9.81f, 0, 0));
            Check(side.Displacement.X > bent.Displacement.Z, "on her side: falls further (" + S(side.Displacement.X * 100) + " cm)");

            // A tether: draws the nipple there and holds it dead still.
            var clasp = new Vector3(0.2f, 1.5f, 0.05f);
            List<Tether> Tie(Vector3 p, float l) => new List<Tether> { new Tether { Point = p, Length = l } };
            float move = 0f;
            was = Vector3.Zero;
            var tied = Run(new BreastSim(), 400, _ => Vector3.Zero, i => Tie(Vector3.Lerp(new Vector3(0.2f, 1.1f, 0.1f), clasp, Math.Min(1f, i / 40f)), 0.31f), each: (i, s) =>
            {
                if (i > 250) move = Math.Max(move, Vector3.Distance(was, s.Displacement));
                was = s.Displacement;
            });
            float reach = Vector3.Distance(Rest + tied.Displacement, clasp);
            Check(reach < 0.3105f && tied.Missing < 1e-3f && tied.Displacement.Length() > 0.05f, "tied: drawn " + S(tied.Displacement.Length() * 100) + " cm, the chain just reaches (" + S(reach * 100) + " of 31)");
            Check(move < 1e-5f, "tied: holds dead still (" + (move * 1000).ToString("0.0000", CultureInfo.InvariantCulture) + " mm a frame)");
            // Let go: goes back, not at once.
            float quick = 0f;
            was = tied.Displacement;
            var freed = Run(tied, 400, _ => Vector3.Zero, each: (i, s) => { quick = Math.Max(quick, Vector3.Distance(was, s.Displacement)); was = s.Displacement; });
            Check(quick < 0.03f, "let go: " + S(quick * 100) + " cm a frame at most");
            // Pulled at once from far away: gives at its own speed.
            quick = 0f;
            was = Vector3.Zero;
            var yanked = Run(new BreastSim(), 120, _ => Vector3.Zero, i => Tie(clasp, 0.28f), each: (i, s) => { quick = Math.Max(quick, Vector3.Distance(was, s.Displacement)); was = s.Displacement; });
            Check(quick < 0.032f && yanked.Missing < 1e-3f, "yanked: " + S(quick * 100) + " cm a frame at most");
            Check(freed.Displacement.Length() < 1e-3f, "let go: back at rest");
            // Too far: no further than it gives.
            var far = Run(new BreastSim(), 300, _ => Vector3.Zero, i => Tie(new Vector3(1.2f, 1.2f, 0), 0.31f));
            float l2 = (Rest + far.Displacement - Root).Length();
            Check(far.Missing > 0.2f && l2 <= 0.17f * tuning.Longest + 1e-4f && far.Displacement.Length() < 0.35f, "too far: gives " + S(far.Displacement.Length() * 100) + " cm, " + S(far.Missing * 100) + " missing");
            var within = Run(new BreastSim(), 300, _ => Vector3.Zero, i => new List<Tether> { new Tether { Point = new Vector3(1.2f, 1.2f, 0), Length = 0.31f, Most = 0.05f } });
            Check(within.Displacement.Length() < 0.052f && within.Displacement.Length() > 0.035f, "within: drawn no further than allowed (" + S(within.Displacement.Length() * 100) + " of 5 cm)");
            // Give is what the simulation itself lets a tether do: lifted straight up, to the side, straight out, and back.
            foreach (var way in new[] { new Vector3(0, 1, 0), new Vector3(1, 0.2f, 0), new Vector3(0, 0, 1), new Vector3(0, 0, -1), new Vector3(0.3f, -0.8f, 0.5f) })
            {
                var sim = new BreastSim();
                Vector3 to = Vector3.Normalize(way) * 0.9f;
                var pulled = Run(sim, 300, _ => Vector3.Zero, i => new List<Tether> { new Tether { Point = Rest + to, Length = 0f } });
                float moved = to.Length() - Vector3.Distance(pulled.Displacement, to), said = BreastSim.Give(Rest - Root, to, new BreastTuning());
                Check(said <= moved + 0.002f && said > moved - 0.015f, "give towards " + way + ": " + S(said * 100) + " cm, drawn " + S(moved * 100));
            }
            // A shaking arm does not shake more than it does.
            float shake = 0f;
            was = Vector3.Zero;
            Run(new BreastSim(), 400, _ => Vector3.Zero, i => Tie(clasp + new Vector3(0, 0.002f * (float)Math.Sin(i * 1.3), 0), 0.31f), each: (i, s) =>
            {
                if (i > 200) shake = Math.Max(shake, Vector3.Distance(was, s.Displacement));
                was = s.Displacement;
            });
            Check(shake < 0.004f, "tied to a shaking arm (4 mm): moves " + S(shake * 1000) + " mm a frame");

            // Wild: stays finite and within its limits.
            var rng = new Random(3);
            float lo = 9f, hi = 0f;
            Run(new BreastSim(), 2000, i => new Vector3((float)Math.Sin(i * 0.7) * 0.2f, (float)Math.Sin(i * 1.1) * 0.2f, (float)Math.Sin(i * 0.4) * 0.2f),
                i => i % 100 < 50 ? Tie(new Vector3((float)rng.NextDouble(), 1.2f + (float)rng.NextDouble() * 0.5f, 0.2f), 0.3f) : None, gravity: new Vector3(0, 0, 15f), each: (i, s) =>
                {
                    float l = (Rest - Root + s.Displacement).Length() / 0.17f;
                    lo = Math.Min(lo, l);
                    hi = Math.Max(hi, l);
                });
            Check(lo >= tuning.Shortest - 1e-3f && hi <= tuning.Longest + 1e-3f, "wild: length stays " + S(lo) + " .. " + S(hi));
            var jumped = Run(new BreastSim(), 100, i => i < 50 ? Vector3.Zero : new Vector3(30, 0, 0));
            Check(jumped.Displacement.Length() < 0.01f, "teleport: not thrown");
            // Clothes hold it.
            float Bounce(float support)
            {
                float m = 0f;
                Run(new BreastSim(), 200, i => new Vector3(0, i < 30 ? i / 60f * 1.2f : 0.6f, 0), t: new BreastTuning { Support = support }, each: (i, s) => m = Math.Max(m, s.Displacement.Length()));
                return m;
            }
            Check(Bounce(1f) < 0.6f * Bounce(0f), "clothes: " + S(Bounce(0f) * 100) + " -> " + S(Bounce(1f) * 100) + " cm");

            // The two do not go through each other.
            BreastSim left = new BreastSim(), right = new BreastSim();
            Vector3 L = new Vector3(-0.09f, 0, 0), R = new Vector3(0.09f, 0, 0);
            for (int i = 0; i < 300; i++)
            {
                left.Update(1f / 60f, Root + L, Rest + L, new Vector3(9.81f, 0, 0), tuning, None);
                right.Update(1f / 60f, Root + R, Rest + R, new Vector3(-9.81f, 0, 0), tuning, None);
                BreastSim.Apart(left, right, Vector3.UnitX, 0.85f);
            }
            float gap = 0.18f + right.Displacement.X - left.Displacement.X;
            Check(gap > 0.18f * 0.849f, "apart: nipples " + S(gap * 100) + " cm (18 at rest)");

            // The shape: the nipple ends up where it was simulated, whatever the axis.
            var rng2 = new Random(5);
            float worst = 0f, thin = 0f;
            for (int i = 0; i < 500; i++)
            {
                Vector3 V(float k) => new Vector3((float)rng2.NextDouble() - 0.5f, (float)rng2.NextDouble() - 0.5f, (float)rng2.NextDouble() - 0.5f) * k;
                Vector3 nipple = Vector3.Normalize(V(1f) + Vector3.UnitZ * 2f) * 0.17f, axis = Vector3.Normalize(nipple + V(0.04f)), x = V(0.2f);
                var r = Deform.Solve(nipple, axis, x, 0.2f, 0.02f, 0.8f);
                float al = Vector3.Dot(nipple, axis);
                Vector3 drawn = r.Shift + Vector3.Transform(axis * (al * r.Along) + (nipple - axis * al) * r.Across, r.Turn);
                worst = Math.Max(worst, Vector3.Distance(drawn, nipple + x));
                thin = Math.Max(thin, Math.Abs(r.Along * r.Across * r.Across - 1f));
            }
            Check(worst < 1e-4f, "shape: the nipple is where it was simulated (" + (worst * 1000).ToString("0.000", CultureInfo.InvariantCulture) + " mm)");
            Check(thin < 0.25f, "shape: about its volume kept (" + S(thin * 100) + " %)");
            var same = Deform.Solve(new Vector3(0, 0.01f, 0.17f), Vector3.UnitZ, Vector3.Zero, 0.2f, 0.02f, 0.8f);
            Check(same.Shift == Vector3.Zero && Math.Abs(same.Along - 1f) < 1e-4f && Math.Abs(same.Turn.W) > 0.99999f, "shape: at rest as it was");
            Check(Vector3.Distance(Vector3.Transform(Vector3.UnitX, Deform.FromTo(Vector3.UnitX, -Vector3.UnitX)), -Vector3.UnitX) < 1e-4f, "shape: turned right round");

            NippleTests();

            Console.WriteLine(_passed + " passed, " + _failed + " failed");
            return _failed == 0 ? 0 : 1;
        }

        // --- the nipple: weights, refining, measuring, pulling, painting ---------------------------------------------------------------

        /// <summary>A dome (half a sphere of radius 4 cm) with a nipple bump, as a grid of triangles in the xy plane, z up; UVs from x, y.</summary>
        private static MeshData Dome(int n, float bump)
        {
            var m = new MeshData();
            var tris = new List<int>();
            for (int j = 0; j <= n; j++)
                for (int i = 0; i <= n; i++)
                {
                    float x = (i / (float)n - 0.5f) * 0.06f, y = (j / (float)n - 0.5f) * 0.06f;
                    float r2 = x * x + y * y, z = (float)Math.Sqrt(Math.Max(0, 0.04f * 0.04f - r2)) + bump * (float)Math.Exp(-r2 / (0.004f * 0.004f));
                    m.Positions.Add(new Vector3(x, y, z));
                    m.Normals.Add(Vector3.Normalize(new Vector3(x, y, Math.Max(0.01f, z))));
                    m.Uv.Add(new Vector2(i / (float)n, j / (float)n));
                    m.Skin.Add(Skin4.From(new[] { (0, 0.9f), (1, 0.1f) }));
                }
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    int a = j * (n + 1) + i, b = a + 1, c = a + n + 1, d = c + 1;
                    tris.AddRange(new[] { a, b, d, a, d, c });
                }
            m.Submeshes.Add(tris);
            var shape = new BlendShape { Name = "up" };
            var f = new ShapeFrame { Weight = 100f };
            for (int v = 0; v < m.Count; v++) { f.Delta.Add(new Vector3(0, 0, 0.001f)); f.NormalDelta.Add(Vector3.Zero); }
            shape.Frames.Add(f);
            m.Shapes.Add(shape);
            return m;
        }

        private static void NippleTests()
        {
            // Bone weights from moves: a chain root - a - b; a vertex 0.2 root, 0.5 a, 0.3 b moves 1 with root, 0.8 with a, 0.3 with b.
            var moved = new[] { new[] { 1f, 1f }, new[] { 0.8f, 0f }, new[] { 0.3f, 0f } };
            var w = BoneWeights.FromMoves(moved, new[] { -1, 0, 1 }, 2, out float worst);
            Check(Math.Abs(w[0].Of(0) - 0.2f) < 1e-5f && Math.Abs(w[0].Of(1) - 0.5f) < 1e-5f && Math.Abs(w[0].Of(2) - 0.3f) < 1e-5f && Math.Abs(w[1].Of(0) - 1f) < 1e-6f && worst < 1e-5f,
                  "weights: a bone's own share is its move less its children's");
            var five = Skin4.From(new[] { (1, 0.1f), (2, 0.3f), (3, 0.05f), (4, 0.25f), (5, 0.3f) });
            Check(five.Of(3) == 0f && Math.Abs(five.W0 + five.W1 + five.W2 + five.W3 - 1f) < 1e-6f && five.W0 >= five.W1, "weights: four largest kept, sum 1");
            var split = Skin4.From(new[] { (0, 0.9f), (1, 0.1f) }).Split(0, new[] { (7, 0.5f), (8, 0.25f) });
            Check(Math.Abs(split.Of(0) - 0.225f) < 1e-5f && Math.Abs(split.Of(7) - 0.45f) < 1e-5f && Math.Abs(split.Of(8) - 0.225f) < 1e-5f && Math.Abs(split.Of(1) - 0.1f) < 1e-5f,
                  "weights: a bone's weight shared out to new bones");

            // Refining: no edge with a point in its middle that only one side has; curved points lie on the sphere.
            var dome = Dome(12, 0f);
            int before = dome.Submeshes[0].Count / 3, added = Refine.Split(dome, (ia, ib, ic) =>
            {
                Vector3 a = dome.Positions[ia], b = dome.Positions[ib], c = dome.Positions[ic];
                return (a + b + c).Length() / 3f < 0.05f && Math.Abs((a.X + b.X + c.X) / 3f) < 0.01f && Math.Abs((a.Y + b.Y + c.Y) / 3f) < 0.01f;
            });
            var edges = new Dictionary<(int, int), int>();
            var t = dome.Submeshes[0];
            for (int i = 0; i < t.Count; i += 3)
                for (int k = 0; k < 3; k++)
                {
                    int a = t[i + k], b = t[i + (k + 1) % 3];
                    var key = a < b ? (a, b) : (b, a);
                    edges[key] = edges.TryGetValue(key, out int c0) ? c0 + 1 : 1;
                }
            int open = 0;
            foreach (var kv in edges) if (kv.Value == 1) open++;
            Check(added > 0 && t.Count / 3 > before && open == 4 * 12, "refine: " + added + " points, " + (t.Count / 3 - before) + " more triangles, no cracks (" + open + " open edges = the border)");
            float off = 0f;
            for (int v = 13 * 13; v < dome.Count; v++) off = Math.Max(off, Math.Abs(dome.Positions[v].Length() - 0.04f));
            Check(off < 0.0002f, "refine: new points on the curved surface (" + (off * 1000).ToString("0.000", CultureInfo.InvariantCulture) + " mm off)");
            bool shapeOk = true;
            for (int v = 13 * 13; v < dome.Count; v++) shapeOk &= Vector3.Distance(dome.Shapes[0].Frames[0].Delta[v], new Vector3(0, 0, 0.001f)) < 0.0002f && dome.Skin[v].Of(0) > 0.89f;
            Check(shapeOk && dome.Uv.Count == dome.Count && dome.Skin.Count == dome.Count, "refine: blend shapes, UVs and weights for the new points");

            // Measuring the nipple: tip, axis, rings.
            var bumpy = Dome(40, 0.004f);
            var frame = NippleFrame.Find(bumpy.Positions, bumpy.Normals, new Vector3(0.001f, 0, 0.042f), new Vector3(0.1f, 0, 1f), 1f, 0.02f);
            Check(frame != null && frame.Tip.Z > 0.043f && Vector3.Dot(frame.Axis, Vector3.UnitZ) > 0.99f, "nipple: tip and axis found");
            frame.NippleRadius = 0.004f; frame.AreolaRadius = 0.012f;
            float atTip = frame.AreolaShare(frame.Tip, 2.2f), far = frame.AreolaShare(new Vector3(0.035f, 0, 0.02f), 2.2f), back = frame.AreolaShare(new Vector3(0, 0, -0.04f), 2.2f);
            Check(atTip == 1f && far == 0f && back == 0f && frame.NippleShare(frame.Tip) == 1f && frame.NippleShare(new Vector3(0.012f, 0, 0.038f)) == 0f,
                  "nipple: the pull moves the nipple fully, nothing far off or behind");
            var heights = frame.Rings(bumpy.Positions, i => frame.Along(bumpy.Positions[i]), 0.001f, 20, 0.03f);
            float r50 = NippleFrame.HalfWay(heights, 0.001f, 3, out float centre, out float farH);
            Check(r50 > 0.002f && r50 < 0.008f && centre > farH, "nipple: the bump's radius from the rings (" + S(r50 * 1000) + " mm)");
            var pts = new List<Vector3>();
            var rnd = new Random(3);
            for (int i = 0; i < 200; i++) pts.Add(Vector3.Normalize(new Vector3((float)rnd.NextDouble() - 0.5f, (float)rnd.NextDouble() - 0.5f, (float)rnd.NextDouble())) * 0.05f + new Vector3(0.1f, 1.2f, 0.3f));
            Check(NippleFrame.FitSphere(pts, out Vector3 sc, out float sr) && Vector3.Distance(sc, new Vector3(0.1f, 1.2f, 0.3f)) < 1e-4f && Math.Abs(sr - 0.05f) < 1e-4f, "nipple: sphere fitted to the skin");

            // Pulling: the nipple and areola take a share, never more than their most; the rest is the breast's.
            var small = NipplePull.Split(0.005f, 0.006f, 0.009f, 0.5f);
            var big = NipplePull.Split(0.2f, 0.006f, 0.009f, 0.5f);
            Check(small.nipple > 0f && small.areola > 0f && small.nipple + small.areola < 0.005f * 0.55f, "pull: a small pull partly taken by nipple and areola (" + S((small.nipple + small.areola) * 1000) + " of 5 mm)");
            Check(big.nipple <= 0.006f && big.areola <= 0.009f && big.nipple + big.areola > 0.012f, "pull: a hard pull draws them to about their most (" + S(big.nipple * 1000) + " + " + S(big.areola * 1000) + " mm)");
            Check(NipplePull.Split(0f, 0.006f, 0.009f, 0.5f) == (0f, 0f) && NipplePull.Split(-0.01f, 0.006f, 0.009f, 0.5f) == (0f, 0f), "pull: no pull, nothing drawn");
            Check(NipplePull.Thinner(0f, 0.005f) == 1f && NipplePull.Thinner(0.005f, 0.005f) < 0.75f, "pull: a drawn-out nipple thinner");

            // Painting: the areola measured from rings of colour; the new one has a sharp edge; far off the texture stays.
            var rings = new Vector3[60];
            Vector3 skin = new Vector3(0.9f, 0.75f, 0.68f), pink = new Vector3(0.85f, 0.55f, 0.55f);
            for (int k = 0; k < rings.Length; k++)
            {
                float r = (k + 0.5f) * 0.0005f;
                float share = 1f - NippleFrame.Smooth((r - 0.009f) / 0.008f);   // blurry: from 9 to 17 mm
                rings[k] = Vector3.Lerp(skin, pink, share);
            }
            var paint = new AreolaPaint(5) { Edge = 0.0012f };
            Check(paint.Measure(rings, 0.0005f, 6, 0.004f) && Math.Abs(paint.AreolaRadius - 0.013f) < 0.001f, "paint: areola radius from the colours (" + S(paint.AreolaRadius * 1000) + " mm)");
            float inner = paint.Wanted(paint.AreolaRadius * 0.9f, 0f), outer = paint.Wanted(paint.AreolaRadius * 1.1f, 0f);
            Check(inner > 0.95f && outer < 0.05f, "paint: a defined edge (" + S(inner) + " inside, " + S(outer) + " outside)");
            Vector3 farColor = new Vector3(0.3f, 0.2f, 0.1f);
            Check(paint.Color(paint.AreolaRadius * 2f, 0f, farColor, farColor) == farColor, "paint: the texture unchanged beyond the areola");
            Vector3 mid = paint.Color(0.011f, 1f, Vector3.Lerp(skin, pink, paint.Painted(0.011f)), Vector3.Lerp(skin, pink, paint.Painted(0.011f)));
            Check(Vector3.Distance(mid, pink) < 0.08f, "paint: inside the edge areola colour (" + S(Vector3.Distance(mid, pink)) + ")");
            paint.PlaceBumps(10);
            float hMax = 0f;
            for (int i = 0; i < 2000; i++) hMax = Math.Max(hMax, paint.Height(paint.AreolaRadius * (0.5f + 0.4f * i / 2000f), i * 0.0314f));
            Check(hMax > 0.0001f && hMax < 0.0004f && paint.Height(0.05f, 0f) == 0f, "paint: bumps of the glands, nothing far off");
            int covered = 0;
            var seen = new HashSet<(int, int)>();
            Raster.Triangle(new Vector2(0, 0), new Vector2(10, 0), new Vector2(0, 10), 16, 16, (x, y, a, b, c) => { covered++; seen.Add((x, y)); });
            Raster.Triangle(new Vector2(10, 0), new Vector2(10, 10), new Vector2(0, 10), 16, 16, (x, y, a, b, c) => seen.Add((x, y)));
            Check(covered >= 50 && covered <= 60 && seen.Count == 100, "raster: two triangles cover the square without a gap (" + seen.Count + " texels)");
        }
    }
}
