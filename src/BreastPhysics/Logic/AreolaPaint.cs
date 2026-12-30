using System;
using System.Collections.Generic;
using System.Numerics;

namespace BreastPhysics.Logic
{
    /// <summary>
    /// Repaints the areola on the skin texture, from what is painted there already: its mean colour by distance from the nipple (the
    /// profile) gives the areola's and the skin's colours and where one ends; the new areola keeps the texture's own variations but has a
    /// defined, slightly uneven edge, a little deeper nipple with fine creases, small bumps (Montgomery glands) and a fine grain. Also the
    /// height of these details, for a normal map. Colours as stored in the texture (0 .. 1), distances in metres.
    /// </summary>
    public sealed class AreolaPaint
    {
        public float AreolaRadius, NippleRadius;
        public float Edge = 0.0012f;              // m: how wide the areola's edge is now (10 % to 90 %)
        public float Detail = 1f;                 // 0 = only the edge, 1 = all details
        public Vector3 Areola, Skin;              // colours inside the areola (beside the nipple) and outside
        public float[] Profile;                   // share of areola colour (0 skin .. 1 areola) in rings of ProfileBin from the centre, as painted now
        public float ProfileBin;
        private readonly List<(float x, float y, float size)> _bumps = new List<(float, float, float)>();
        private readonly int _seed;
        private readonly float _p1, _p2, _p3;

        public AreolaPaint(int seed)
        {
            _seed = seed;
            var rnd = new Random(seed);
            _p1 = (float)(rnd.NextDouble() * 6.283); _p2 = (float)(rnd.NextDouble() * 6.283); _p3 = (float)(rnd.NextDouble() * 6.283);
        }

        /// <summary>The share of areola colour from <paramref name="rings"/> (mean colours by radius): 1 at the centre ring, 0 in the last
        /// <paramref name="farRings"/>; sets <see cref="Areola"/> (beside the nipple), <see cref="Skin"/>, <see cref="Profile"/> and the
        /// areola's radius (half way). False when no areola stands out.</summary>
        public bool Measure(Vector3[] rings, float bin, int farRings, float nippleRadius)
        {
            NippleRadius = nippleRadius;
            ProfileBin = bin;
            Vector3 skin = Vector3.Zero, areola = Vector3.Zero;
            int ns = 0, na = 0;
            for (int k = 0; k < rings.Length; k++)
            {
                if (float.IsNaN(rings[k].X)) continue;
                float r = (k + 0.5f) * bin;
                if (k >= rings.Length - farRings) { skin += rings[k]; ns++; }
                else if (r > nippleRadius * 1.2f && r < nippleRadius * 2.2f) { areola += rings[k]; na++; }
            }
            if (ns == 0 || na == 0) return false;
            Skin = skin / ns;
            Areola = areola / na;
            Vector3 d = Areola - Skin;
            float dd = d.LengthSquared();
            if (dd < 1e-5f) return false;          // nothing painted there
            Profile = new float[rings.Length];
            var share = new float[rings.Length];
            for (int k = 0; k < rings.Length; k++)
                share[k] = Profile[k] = float.IsNaN(rings[k].X) ? float.NaN : Math.Clamp(Vector3.Dot(rings[k] - Skin, d) / dd, 0f, 1.2f);
            // From beside the nipple outwards (the nipple itself may be painted otherwise).
            int from = Math.Min(rings.Length - 1, (int)(nippleRadius * 1.2f / bin));
            for (int k = 0; k < from; k++) share[k] = float.NaN;
            share[from] = 1f;
            float r50 = NippleFrame.HalfWay(share, bin, farRings, out _, out _);
            if (float.IsNaN(r50) || r50 <= nippleRadius) return false;
            AreolaRadius = r50;
            return true;
        }

        /// <summary>The share of areola colour painted now at <paramref name="r"/> (from <see cref="Profile"/>, interpolated).</summary>
        public float Painted(float r)
        {
            if (Profile == null) return 0f;
            float x = r / ProfileBin - 0.5f;
            int k = (int)Math.Floor(x);
            float t = x - k;
            float a = At(k), b = At(k + 1);
            return a + (b - a) * t;
        }

        private float At(int k)
        {
            k = Math.Clamp(k, 0, Profile.Length - 1);
            for (int i = k; i < Profile.Length; i++) if (!float.IsNaN(Profile[i])) return Profile[i];
            for (int i = k; i >= 0; i--) if (!float.IsNaN(Profile[i])) return Profile[i];
            return 0f;
        }

        /// <summary>The areola's edge at an angle: a little uneven.</summary>
        public float EdgeAt(float angle) =>
            AreolaRadius * (1f + 0.03f * (float)Math.Sin(3 * angle + _p1) + 0.018f * (float)Math.Sin(7 * angle + _p2) + 0.01f * (float)Math.Sin(11 * angle + _p3));

        /// <summary>The new share of areola colour at a point of the skin (r, angle).</summary>
        public float Wanted(float r, float angle)
        {
            float edge = EdgeAt(angle), w = Math.Max(Edge, 1e-5f) / 1.6f;   // smoothstep 10 % - 90 % is 0.8 of its width
            return 1f - NippleFrame.Smooth((r - edge + w) / (2f * w));
        }

        /// <summary>How much of the new paint is used (it fades into the texture as it was beyond the areola).</summary>
        public float Reach(float r) => 1f - NippleFrame.Smooth((r - AreolaRadius * 1.25f) / (AreolaRadius * 0.35f));

        /// <summary>The bumps of the glands: <paramref name="count"/> spread round the outer areola.</summary>
        public void PlaceBumps(int count)
        {
            _bumps.Clear();
            var rnd = new Random(_seed * 31 + 7);
            for (int i = 0; i < count; i++)
            {
                float a = (float)((i + rnd.NextDouble() * 0.7) / count * Math.PI * 2);
                float r = AreolaRadius * (0.55f + 0.33f * (float)rnd.NextDouble());
                float size = AreolaRadius * (0.045f + 0.03f * (float)rnd.NextDouble());
                _bumps.Add((r * (float)Math.Cos(a), r * (float)Math.Sin(a), size));
            }
        }

        private float Bumps(float x, float y)
        {
            float b = 0f;
            foreach (var (bx, by, s) in _bumps)
            {
                float d2 = ((x - bx) * (x - bx) + (y - by) * (y - by)) / (s * s);
                if (d2 < 9f) b = Math.Max(b, (float)Math.Exp(-d2));
            }
            return b;
        }

        /// <summary>The colour at (r, angle): <paramref name="painted"/> is the texture there, <paramref name="smooth"/> the same blurred (its
        /// compression blocks gone).</summary>
        public Vector3 Color(float r, float angle, Vector3 painted, Vector3 smooth)
        {
            float reach = Reach(r);
            if (reach <= 0f) return painted;
            Vector3 d = Areola - Skin;
            // Only the areola's share changes: the texture's own shading and variations stay.
            Vector3 c = smooth + d * (Wanted(r, angle) - Painted(r));
            float x = r * (float)Math.Cos(angle), y = r * (float)Math.Sin(angle);
            float inArea = Wanted(r, angle);
            if (Detail > 0f)
            {
                // The nipple a little deeper in colour, with a fine irregular grain (no regular pattern: it looked like a cut fruit).
                float nipple = 1f - NippleFrame.Smooth((r - NippleRadius * 0.8f) / (NippleRadius * 0.4f));
                c += d * (0.12f * nipple * Detail);
                c *= 1f + Detail * nipple * 0.05f * (Noise(x * 2500f, y * 2500f) - 0.5f);
                // The glands: small, a shade paler.
                float bump = Bumps(x, y) * Detail;
                c = Vector3.Lerp(c, Vector3.Lerp(c, Skin, 0.5f), bump * 0.18f);
                // A fine grain on the areola.
                c *= 1f + Detail * inArea * 0.03f * (Noise(x * 4000f, y * 4000f) - 0.5f);
            }
            c = Vector3.Clamp(c, Vector3.Zero, Vector3.One);
            return Vector3.Lerp(painted, c, reach);
        }

        /// <summary>How far the skin stands out by these details at (r, angle), metres.</summary>
        public float Height(float r, float angle)
        {
            if (Reach(r) <= 0f || Detail <= 0f) return 0f;
            float x = r * (float)Math.Cos(angle), y = r * (float)Math.Sin(angle);
            float nipple = 1f - NippleFrame.Smooth((r - NippleRadius * 0.8f) / (NippleRadius * 0.4f));
            float h = 0.0002f * Bumps(x, y);
            h += 0.00004f * nipple * (Noise(x * 2500f, y * 2500f) - 0.5f);
            h += 0.00002f * Wanted(r, angle) * (Noise(x * 4000f, y * 4000f) - 0.5f);
            return h * Detail;
        }

        /// <summary>Smooth value noise 0 .. 1 (period: none; deterministic).</summary>
        public float Noise(float x, float y)
        {
            int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
            float tx = x - xi, ty = y - yi;
            tx = tx * tx * (3 - 2 * tx); ty = ty * ty * (3 - 2 * ty);
            float a = Hash(xi, yi), b = Hash(xi + 1, yi), c = Hash(xi, yi + 1), d = Hash(xi + 1, yi + 1);
            return (a + (b - a) * tx) * (1 - ty) + (c + (d - c) * tx) * ty;
        }

        private float Hash(int x, int y)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + _seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xffffff) / 16777215f;
            }
        }
    }

    /// <summary>Texels a triangle covers (texel centres, a little generous so neighbouring triangles leave no gap), with their weights of the corners.</summary>
    public static class Raster
    {
        public delegate void Texel(int x, int y, float wa, float wb, float wc);

        /// <param name="a">Corner in texels (u x width, v x height).</param>
        public static void Triangle(Vector2 a, Vector2 b, Vector2 c, int width, int height, Texel each, float slack = 0.02f)
        {
            float area = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
            if (Math.Abs(area) < 1e-12f) return;
            int x0 = Math.Max(0, (int)Math.Floor(Math.Min(a.X, Math.Min(b.X, c.X)))), x1 = Math.Min(width - 1, (int)Math.Ceiling(Math.Max(a.X, Math.Max(b.X, c.X))));
            int y0 = Math.Max(0, (int)Math.Floor(Math.Min(a.Y, Math.Min(b.Y, c.Y)))), y1 = Math.Min(height - 1, (int)Math.Ceiling(Math.Max(a.Y, Math.Max(b.Y, c.Y))));
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float px = x + 0.5f, py = y + 0.5f;
                    float wa = ((b.X - px) * (c.Y - py) - (b.Y - py) * (c.X - px)) / area;
                    float wb = ((c.X - px) * (a.Y - py) - (c.Y - py) * (a.X - px)) / area;
                    float wc = 1f - wa - wb;
                    if (wa < -slack || wb < -slack || wc < -slack) continue;
                    each(x, y, wa, wb, wc);
                }
        }
    }
}
