using System;
using System.Collections.Generic;
using System.Numerics;

namespace BreastPhysics.Logic
{
    /// <summary>How a breast moves. Frequencies and damping for its size; <see cref="Support"/> 0 = bare .. 1 = held by clothes.</summary>
    public sealed class BreastTuning
    {
        /// <summary>Swings a second (up, down and sideways) of a breast whose nipple is <see cref="ReferenceLength"/> from its root; smaller
        /// breasts swing faster.</summary>
        public float Frequency = 2.3f;
        public const float ReferenceLength = 0.17f;
        /// <summary>How much stiffer in and out is than sideways.</summary>
        public float Outwards = 1.9f;
        /// <summary>Share of critical damping.</summary>
        public float Damping = 0.2f;
        /// <summary>Share of her movement that acts on the breasts, and of gravity (when she is not upright).</summary>
        public float Inertia = 0.8f, Gravity = 0.8f;
        /// <summary>The spring is twice as stiff at this share of the breast's length.</summary>
        public float Stiffening = 0.42f;
        /// <summary>The furthest it turns (degrees), and its shortest and longest (shares of its length).</summary>
        public float MaxAngle = 78f, Shortest = 0.72f, Longest = 1.5f;
        public float Support;
        /// <summary>How fast it gives to what pulls it (m/s).</summary>
        public float GiveSpeed = 1.6f;
    }

    /// <summary>Something that holds a nipple: it cannot be further than <see cref="Length"/> from <see cref="Point"/> (a taut chain).</summary>
    public struct Tether
    {
        public Vector3 Point;       // world
        public float Length;
        public Vector3 Offset;      // from the nipple to where the tether is fixed, world
        public float Most;          // it draws the nipple no further than this from rest (m); 0 = as far as the breast gives

        /// <summary>The length that counts, with the point at <paramref name="to"/> from the resting nipple.</summary>
        public float Limit(Vector3 to) => Most > 0f ? Math.Max(Length, to.Length() - Most) : Length;
    }

    /// <summary>
    /// One breast: its nipple as a mass on a spring at its resting place, in the frame of her chest's movement: the state is its
    /// displacement from rest (world axes), so it feels her chest's acceleration, gravity in as far as it differs from upright (the
    /// sculpted shape already hangs), and its tethers as hard limits. World space, metres, seconds.
    /// </summary>
    public sealed class BreastSim
    {
        public const float StepSeconds = 1f / 240f, MaxFrame = 0.05f;
        public const float MaxAcceleration = 22f;      // m/s2 of her chest: more is taken as less and less (the game turns and starts her at once)
        public const float SmoothSeconds = 0.02f;      // the chest's speed is measured from frame to frame

        private Vector3 _x, _v, _rest, _speed;
        private bool _known;
        private readonly List<Vector3> _pointsBefore = new List<Vector3>();

        /// <summary>The nipple's displacement from rest.</summary>
        public Vector3 Displacement => _x;
        public Vector3 Velocity => _v;
        /// <summary>How far a tether is still too short (the breast gives no more), m.</summary>
        public float Missing { get; private set; }

        public void Reset() { _known = false; _x = _v = Vector3.Zero; }

        /// <param name="dt">Seconds since the last update.</param>
        /// <param name="root">The breast's root (its bone), where it is now.</param>
        /// <param name="rest">The nipple's resting place now.</param>
        /// <param name="gravity">Gravity, less gravity as the resting shape already has it (both as her chest stands now), m/s2.</param>
        public void Update(float dt, Vector3 root, Vector3 rest, Vector3 gravity, BreastTuning t, IReadOnlyList<Tether> tethers)
        {
            if (!(dt > 0f)) return;
            if (!_known || !Finite(_x + _v) || Vector3.Distance(rest, _rest) > Math.Max(1f, 15f * dt))
            {
                _x = _v = _speed = Vector3.Zero;
                _rest = rest;
                _known = true;
                _pointsBefore.Clear();
                foreach (var te in tethers) _pointsBefore.Add(te.Point - te.Offset - rest);
            }
            Vector3 before = _rest;
            Vector3 measured = (rest - before) / dt;
            Vector3 speed = Vector3.Lerp(_speed, measured, 1f - (float)Math.Exp(-dt / SmoothSeconds));
            Vector3 acceleration = (speed - _speed) / dt;
            _speed = speed;
            _rest = rest;
            float a = acceleration.Length();
            acceleration *= MaxAcceleration / (MaxAcceleration + a);

            Vector3 out_ = rest - root;
            float length = out_.Length();
            if (length < 1e-4f) return;
            out_ /= length;
            float f = t.Frequency * (float)Math.Sqrt(Math.Clamp(BreastTuning.ReferenceLength / length, 0.4f, 3f)) * (1f + 0.8f * t.Support);
            float w = 2f * (float)Math.PI * f, across = w * w, along = across * t.Outwards * t.Outwards;
            float damping = 2f * w * (t.Damping + 0.25f * t.Support);
            Vector3 load = (gravity * t.Gravity * (1f - 0.6f * t.Support) - acceleration * t.Inertia);

            int steps = Math.Max(1, (int)Math.Ceiling(Math.Min(dt, MaxFrame) / StepSeconds));
            float h = Math.Min(dt, MaxFrame) / steps;
            bool moved = _pointsBefore.Count == tethers.Count;
            for (int s = 1; s <= steps; s++)
            {
                float hard = 1f + _x.LengthSquared() / (t.Stiffening * length * t.Stiffening * length);
                float xo = Vector3.Dot(_x, out_);
                Vector3 spring = out_ * (-along * xo) - (_x - out_ * xo) * across;
                _v += (load + spring * hard) * h;
                // Tissue drawn far gives way slowly, both ways.
                _v /= 1f + damping * (1f + 3f * (float)Math.Pow(hard - 1f, 1.5)) * h;
                _x += _v * h;
                Missing = 0f;
                for (int pass = 0; pass < 3; pass++)
                {
                    for (int i = 0; i < tethers.Count; i++)
                    {
                        Vector3 to = tethers[i].Point - tethers[i].Offset - rest;
                        if (moved) to = Vector3.Lerp(_pointsBefore[i], to, (float)s / steps);
                        Hold(to, tethers[i].Limit(to), t.GiveSpeed * h / 3f);
                    }
                    Limit(out_, length, t);
                }
                for (int i = 0; i < tethers.Count; i++)
                    Missing = Math.Max(Missing, Vector3.Distance(_x, tethers[i].Point - tethers[i].Offset - rest) - tethers[i].Length);
            }
            _pointsBefore.Clear();
            foreach (var te in tethers) _pointsBefore.Add(te.Point - te.Offset - rest);
        }

        /// <summary>Not further than <paramref name="length"/> from a point; what speed it has away from it is lost (no bounce). It gives at most
        /// <paramref name="most"/> at once.</summary>
        private void Hold(Vector3 point, float length, float most)
        {
            Vector3 d = _x - point;
            float dist = d.Length();
            if (dist <= length || dist < 1e-6f) return;
            Vector3 n = d / dist;
            _x -= n * Math.Min(dist - Math.Max(length, 0f), most);
            float away = Vector3.Dot(_v, n);
            if (away > 0f) _v -= n * away;
        }

        private void Limit(Vector3 out_, float length, BreastTuning t)
        {
            Vector3 r = out_ * length + _x;
            float l = r.Length();
            if (l < 1e-5f) { r = out_ * length; l = length; }
            Vector3 d = r / l;
            float kept = Math.Clamp(l, t.Shortest * length, t.Longest * length);
            if (kept != l)
            {
                float along = Vector3.Dot(_v, d);
                if ((l > kept) == (along > 0f)) _v -= d * along;
            }
            float cos = Vector3.Dot(d, out_), most = (float)Math.Cos(t.MaxAngle * Math.PI / 180);
            if (cos < most)
            {
                Vector3 side = d - out_ * cos;
                side = side.LengthSquared() > 1e-10f ? Vector3.Normalize(side) : Vector3.Zero;
                if (side != Vector3.Zero)
                {
                    d = out_ * most + side * (float)Math.Sqrt(1 - most * most);
                    Vector3 further = side * most - out_ * (float)Math.Sqrt(1 - most * most);   // the way of a larger angle
                    float v = Vector3.Dot(_v, further);
                    if (v > 0f) _v -= further * v;
                }
            }
            _x = d * kept - out_ * length;
        }

        /// <summary>How much nearer to a point a breast can bring its nipple than it is at rest (m): what <see cref="Limit"/> allows,
        /// less what its own spring keeps back when it is drawn right to it (a tether pulls along itself only: turned far, the breast slides
        /// back along its arc; 21.7 of 23.9 cm).</summary>
        /// <param name="nipple">The resting nipple from the root.</param>
        /// <param name="to">The point from the resting nipple.</param>
        public static float Give(Vector3 nipple, Vector3 to, BreastTuning t)
        {
            float length = nipple.Length(), far = to.Length();
            if (length < 1e-4f || far < 1e-6f) return 0f;
            Vector3 out_ = nipple / length, r = nipple + to;
            float l = r.Length();
            Vector3 d = l < 1e-5f ? out_ : r / l;
            float cos = Vector3.Dot(d, out_), most = (float)Math.Cos(t.MaxAngle * Math.PI / 180);
            if (cos < most)
            {
                Vector3 side = d - out_ * cos;
                d = side.LengthSquared() > 1e-10f ? out_ * most + Vector3.Normalize(side) * (float)Math.Sqrt(1 - most * most) : out_;
            }
            // The nearest place along that way (turned all the way: the point lies beside it).
            float along = Math.Clamp(Vector3.Dot(r, d), t.Shortest * length, t.Longest * length);
            return Math.Max(0f, far - Vector3.Distance(r, d * along)) * (1f - 0.1f * Math.Clamp((float)Math.Acos(Math.Clamp(cos, -1f, 1f)) / (t.MaxAngle * (float)Math.PI / 180f), 0f, 1f));
        }

        /// <summary>The two breasts do not go through each other: their nipples no nearer, across her, than a share of their resting
        /// distance; pushed apart equally.</summary>
        public static void Apart(BreastSim left, BreastSim right, Vector3 toRight, float share)
        {
            float rest = Vector3.Dot(right._rest - left._rest, toRight);
            float now = rest + Vector3.Dot(right._x - left._x, toRight);
            float least = rest * share;
            if (!(rest > 0f) || now >= least) return;
            Vector3 push = toRight * ((least - now) / 2f);
            left._x -= push;
            right._x += push;
            float closing = Vector3.Dot(left._v - right._v, toRight);
            if (closing <= 0f) return;
            left._v -= toRight * (closing / 2f);
            right._v += toRight * (closing / 2f);
        }

        private static bool Finite(Vector3 v) => float.IsFinite(v.X + v.Y + v.Z);
    }
}
