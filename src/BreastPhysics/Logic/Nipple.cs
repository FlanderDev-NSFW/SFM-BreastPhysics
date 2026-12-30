using System;
using System.Collections.Generic;
using System.Numerics;

namespace BreastPhysics.Logic
{
    /// <summary>A nipple measured on the mesh (mesh space, its units): its tip, the way it points, and its sizes.</summary>
    public sealed class NippleFrame
    {
        public Vector3 Tip, Axis, Across1, Across2;  // Across1/2: unit, square to the axis and each other
        public Vector3 Base;                          // on the axis where the nipple meets the areola (at rest)
        public float Unit;                            // metres per mesh unit
        public float NippleRadius, AreolaRadius;      // mesh units
        public float Rest;                            // how far the tip stands out of the areola at rest (mesh units)
        public int TipVertex = -1;

        public float Radial(Vector3 p) => (p - Tip - Axis * Vector3.Dot(p - Tip, Axis)).Length();
        /// <summary>Along the axis from the tip (0 at the tip, negative behind it).</summary>
        public float Along(Vector3 p) => Vector3.Dot(p - Tip, Axis);
        public float Angle(Vector3 p) => (float)Math.Atan2(Vector3.Dot(p - Tip, Across2), Vector3.Dot(p - Tip, Across1));

        /// <summary>How much of a pull at the nipple moves a point of the skin: 1 out to <see cref="NippleRadius"/> x 1.4, then a cone that ends at
        /// <paramref name="tent"/> x the areola's radius; nothing far behind the nipple (the breast's back and her chest).</summary>
        public float AreolaShare(Vector3 p, float tent)
        {
            float r = Radial(p), along = Along(p);
            float inner = NippleRadius * 1.4f, outer = Math.Max(inner * 1.5f, AreolaRadius * tent);
            float radial = 1f - Smooth((r - inner) / (outer - inner));
            float depth = AreolaRadius * tent * 0.9f;   // the breast's front falls back less than this within the cone
            return radial * (1f - Smooth((-along - depth * 0.6f) / (depth * 0.4f)));
        }

        /// <summary>How much of the skin goes with the nipple itself: 1 inside it, nothing beyond its base.</summary>
        public float NippleShare(Vector3 p)
        {
            float r = Radial(p), along = Along(p);
            float share = 1f - Smooth((r - NippleRadius * 0.85f) / (NippleRadius * 0.6f));
            return share * (1f - Smooth((-along - AreolaRadius) / AreolaRadius));
        }

        /// <summary>0 .. 1, eased at both ends; 0 below 0, 1 above 1.</summary>
        public static float Smooth(float x)
        {
            x = Math.Clamp(x, 0f, 1f);
            return x * x * (3f - 2f * x);
        }

        /// <summary>
        /// Finds the nipple near <paramref name="anchor"/> (the game's piercing point, mesh space) looking out along <paramref name="guess"/>: the
        /// point furthest out near the line through it, then the axis as the mean normal around that point, then the point again.
        /// </summary>
        /// <param name="unit">Metres per mesh unit.</param>
        public static NippleFrame Find(IReadOnlyList<Vector3> positions, IReadOnlyList<Vector3> normals, Vector3 anchor, Vector3 guess, float unit, float searchMetres)
        {
            float radius = searchMetres / unit;
            int tip = Apex(positions, anchor, Vector3.Normalize(guess), radius);
            if (tip < 0) return null;
            Vector3 axis = Vector3.Zero;
            float near = 0.012f / unit;
            for (int i = 0; i < positions.Count; i++)
            {
                float d = Vector3.Distance(positions[i], positions[tip]);
                if (d < near && Vector3.Dot(normals[i], guess) > 0f) axis += normals[i] * (1f - d / near);
            }
            axis = axis.LengthSquared() > 1e-12f ? Vector3.Normalize(axis) : Vector3.Normalize(guess);
            int again = Apex(positions, anchor, axis, radius);
            if (again >= 0) tip = again;
            var f = new NippleFrame { Tip = positions[tip], Axis = axis, Unit = unit, TipVertex = tip };
            f.Across1 = Vector3.Normalize(Vector3.Cross(axis, Math.Abs(axis.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX));
            f.Across2 = Vector3.Cross(axis, f.Across1);
            return f;
        }

        /// <summary>Within <paramref name="radius"/> of the point and 0.75 x that of the line through it, the vertex furthest along <paramref name="outward"/>.</summary>
        public static int Apex(IReadOnlyList<Vector3> points, Vector3 anchor, Vector3 outward, float radius)
        {
            int best = -1;
            float bestOut = float.MinValue, r2 = radius * radius, a2 = radius * 0.75f * radius * 0.75f;
            for (int i = 0; i < points.Count; i++)
            {
                Vector3 d = points[i] - anchor;
                if (d.LengthSquared() > r2) continue;
                float o = Vector3.Dot(d, outward);
                if ((d - outward * o).LengthSquared() > a2) continue;
                if (o > bestOut) { bestOut = o; best = i; }
            }
            return best;
        }

        /// <summary>Mean of <paramref name="value"/> over the points in rings around the axis, <paramref name="bin"/> wide (mesh units), out to
        /// <paramref name="bins"/> rings; only points in front (at most <paramref name="behind"/> behind the tip). NaN where a ring is empty.</summary>
        public float[] Rings(IReadOnlyList<Vector3> positions, Func<int, float> value, float bin, int bins, float behind)
        {
            var sum = new double[bins];
            var count = new int[bins];
            for (int i = 0; i < positions.Count; i++)
            {
                Vector3 p = positions[i];
                if (Along(p) < -behind) continue;
                int k = (int)(Radial(p) / bin);
                if (k >= bins) continue;
                sum[k] += value(i);
                count[k]++;
            }
            var mean = new float[bins];
            for (int k = 0; k < bins; k++) mean[k] = count[k] > 0 ? (float)(sum[k] / count[k]) : float.NaN;
            return mean;
        }

        /// <summary>Where a profile that is largest at the centre falls to half way to its far value: the first ring below the middle, interpolated.
        /// <paramref name="far"/> = the mean of the last rings. NaN rings are skipped. Returns the radius (in the rings' unit, ring centres).</summary>
        public static float HalfWay(float[] rings, float bin, int farRings, out float centre, out float far)
        {
            centre = float.NaN;
            for (int k = 0; k < rings.Length && float.IsNaN(centre); k++) centre = rings[k];
            double s = 0; int n = 0;
            for (int k = Math.Max(0, rings.Length - farRings); k < rings.Length; k++) if (!float.IsNaN(rings[k])) { s += rings[k]; n++; }
            far = n > 0 ? (float)(s / n) : 0f;
            float half = (centre + far) / 2f;
            float prevR = 0f, prevV = centre;
            for (int k = 0; k < rings.Length; k++)
            {
                if (float.IsNaN(rings[k])) continue;
                float r = (k + 0.5f) * bin;
                if ((centre >= far && rings[k] <= half) || (centre < far && rings[k] >= half))
                {
                    float t = Math.Abs(rings[k] - prevV) > 1e-9f ? (half - prevV) / (rings[k] - prevV) : 0f;
                    return prevR + (r - prevR) * Math.Clamp(t, 0f, 1f);
                }
                prevR = r; prevV = rings[k];
            }
            return float.NaN;
        }

        /// <summary>The sphere nearest to the points (least squares of |p - c|^2 - r^2).</summary>
        public static bool FitSphere(IReadOnlyList<Vector3> points, out Vector3 centre, out float radius)
        {
            centre = Vector3.Zero; radius = 0f;
            if (points.Count < 4) return false;
            Vector3 mean = Vector3.Zero;
            foreach (var p in points) mean += p;
            mean /= points.Count;
            // |q|^2 = 2 q.c + d, q = p - mean: normal equations of [2qx 2qy 2qz 1] x = |q|^2.
            var a = new double[4, 5];
            foreach (var p0 in points)
            {
                Vector3 q = p0 - mean;
                double[] row = { 2 * q.X, 2 * q.Y, 2 * q.Z, 1 };
                double rhs = q.LengthSquared();
                for (int i = 0; i < 4; i++)
                {
                    for (int j = 0; j < 4; j++) a[i, j] += row[i] * row[j];
                    a[i, 4] += row[i] * rhs;
                }
            }
            for (int c = 0; c < 4; c++)
            {
                int pivot = c;
                for (int r = c + 1; r < 4; r++) if (Math.Abs(a[r, c]) > Math.Abs(a[pivot, c])) pivot = r;
                if (Math.Abs(a[pivot, c]) < 1e-18) return false;
                for (int k = 0; k < 5; k++) (a[c, k], a[pivot, k]) = (a[pivot, k], a[c, k]);
                for (int r = 0; r < 4; r++)
                {
                    if (r == c) continue;
                    double f = a[r, c] / a[c, c];
                    for (int k = c; k < 5; k++) a[r, k] -= f * a[c, k];
                }
            }
            double cx = a[0, 4] / a[0, 0], cy = a[1, 4] / a[1, 1], cz = a[2, 4] / a[2, 2], d = a[3, 4] / a[3, 3];
            double r2 = d + cx * cx + cy * cy + cz * cz;
            if (!(r2 > 0)) return false;
            centre = mean + new Vector3((float)cx, (float)cy, (float)cz);
            radius = (float)Math.Sqrt(r2);
            return true;
        }
    }

    /// <summary>How a pull at the nipple is shared out: the nipple gives first (it is the softest), the areola is drawn into a cone, the
    /// breast takes the rest. Springs in a row, each stiffening towards its most.</summary>
    public static class NipplePull
    {
        /// <summary>The part of <paramref name="pulled"/> (m, along the pull) that the nipple and the areola take.</summary>
        /// <param name="nippleMost">How far the nipple can be drawn out (m).</param>
        /// <param name="areolaMost">How far the areola can be drawn into a cone (m).</param>
        /// <param name="give">Share of a small pull they take (0 .. 1; the breast takes the rest).</param>
        public static (float nipple, float areola) Split(float pulled, float nippleMost, float areolaMost, float give)
        {
            if (!(pulled > 0f) || !(give > 0f)) return (0f, 0f);
            float most = nippleMost + areolaMost;
            if (!(most > 0f)) return (0f, 0f);
            float local = most * (1f - (float)Math.Exp(-pulled * give / most));
            float nipple = nippleMost > 0f ? nippleMost * (1f - (float)Math.Exp(-local * 0.7f / nippleMost)) : 0f;
            float areola = Math.Min(areolaMost, local - nipple);
            return (nipple, Math.Max(0f, areola));
        }

        /// <summary>How much thinner the nipple gets when drawn out by <paramref name="drawn"/> beyond its <paramref name="length"/> (it keeps about its volume).</summary>
        public static float Thinner(float drawn, float length) => length > 0f ? Math.Clamp(1f / (float)Math.Sqrt(1f + Math.Max(0f, drawn) / length), 0.62f, 1f) : 1f;
    }
}
