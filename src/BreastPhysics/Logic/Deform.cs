using System;
using System.Numerics;

namespace BreastPhysics.Logic
{
    /// <summary>
    /// A displaced nipple as what is done to the breast's bone: its root slides a little with it, the bone turns, and it is drawn out or
    /// pressed in along itself while keeping about its volume (thinner when longer). Exact: the nipple ends up where it was
    /// simulated.
    /// </summary>
    public static class Deform
    {
        public struct Result
        {
            public Vector3 Shift;        // of the root
            public Quaternion Turn;      // before the bone's own rotation
            public float Along, Across;  // scale along the bone's axis and across it
        }

        /// <param name="nipple">From the root to the nipple at rest.</param>
        /// <param name="axis">The bone's axis at rest (unit).</param>
        /// <param name="displacement">The nipple's displacement.</param>
        /// <param name="slide">The share of it the root slides, at most <paramref name="mostSlide"/>.</param>
        /// <param name="volume">1 = keeps its volume, 0 = only longer.</param>
        public static Result Solve(Vector3 nipple, Vector3 axis, Vector3 displacement, float slide, float mostSlide, float volume)
        {
            Vector3 shift = displacement * slide;
            float s = shift.Length();
            if (s > mostSlide) shift *= mostSlide / s;
            Vector3 target = nipple + displacement - shift;
            float want = target.Length(), along = 1f;
            float a = Vector3.Dot(nipple, axis), offAxis = (nipple - axis * a).Length();
            if (want < 1e-5f || Math.Abs(a) < 1e-4f) return new Result { Shift = shift, Turn = Quaternion.Identity, Along = 1f, Across = 1f };
            // |(a k, off c(k))| = want, c = k^(-volume / 2): a few steps of the secant method.
            float Length(float k)
            {
                float c = (float)Math.Pow(k, -0.5f * volume);
                return (float)Math.Sqrt(a * k * a * k + offAxis * c * offAxis * c);
            }
            float k0 = 1f, k1 = Math.Clamp(want / nipple.Length(), 0.4f, 2.5f);
            float e0 = Length(k0) - want, e1 = Length(k1) - want;
            for (int i = 0; i < 8 && Math.Abs(e1) > 1e-6f && Math.Abs(e1 - e0) > 1e-9f; i++)
            {
                float k2 = Math.Clamp(k1 - e1 * (k1 - k0) / (e1 - e0), 0.4f, 2.5f);
                k0 = k1; e0 = e1;
                k1 = k2; e1 = Length(k2) - want;
            }
            along = k1;
            float across = (float)Math.Pow(along, -0.5f * volume);
            Vector3 stretched = axis * (a * along) + (nipple - axis * a) * across;
            return new Result { Shift = shift, Turn = FromTo(stretched, target), Along = along, Across = across };
        }

        /// <summary>The shortest turn from one direction to another.</summary>
        public static Quaternion FromTo(Vector3 from, Vector3 to)
        {
            Vector3 a = Vector3.Normalize(from), b = Vector3.Normalize(to);
            float cos = Vector3.Dot(a, b);
            if (cos > 0.9999999f) return Quaternion.Identity;
            if (cos < -0.99999f)
            {
                Vector3 side = Vector3.Cross(a, Math.Abs(a.X) < 0.9f ? Vector3.UnitX : Vector3.UnitY);
                return Quaternion.CreateFromAxisAngle(Vector3.Normalize(side), (float)Math.PI);
            }
            Vector3 c = Vector3.Cross(a, b);
            return Quaternion.Normalize(new Quaternion(c, 1f + cos));
        }
    }
}
