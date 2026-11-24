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

            Console.WriteLine(_passed + " passed, " + _failed + " failed");
            return _failed == 0 ? 0 : 1;
        }
    }
}
