using System;
using System.Collections.Generic;

namespace BreastPhysics.Logic
{
    /// <summary>A vertex's bone weights: at most four, largest first, summing to 1 (as Unity's <c>BoneWeight</c>).</summary>
    public struct Skin4
    {
        public int I0, I1, I2, I3;
        public float W0, W1, W2, W3;

        public int Bone(int k) => k switch { 0 => I0, 1 => I1, 2 => I2, _ => I3 };
        public float Weight(int k) => k switch { 0 => W0, 1 => W1, 2 => W2, _ => W3 };

        public float Of(int bone)
        {
            float w = 0f;
            for (int k = 0; k < 4; k++) if (Bone(k) == bone) w += Weight(k);
            return w;
        }

        /// <summary>The four largest of the weights given (a bone given twice is added up), normalised; none = all on bone 0.</summary>
        public static Skin4 From(IEnumerable<(int bone, float weight)> weights)
        {
            var sum = new Dictionary<int, float>();
            foreach (var (b, w) in weights)
                if (w > 0f && float.IsFinite(w)) sum[b] = (sum.TryGetValue(b, out float s) ? s : 0f) + w;
            var list = new List<KeyValuePair<int, float>>(sum);
            list.Sort((a, b) => b.Value != a.Value ? b.Value.CompareTo(a.Value) : a.Key.CompareTo(b.Key));
            var r = new Skin4();
            float total = 0f;
            for (int k = 0; k < 4 && k < list.Count; k++) total += list[k].Value;
            if (!(total > 0f)) { r.W0 = 1f; return r; }
            for (int k = 0; k < 4 && k < list.Count; k++) r.Set(k, list[k].Key, list[k].Value / total);
            return r;
        }

        private void Set(int k, int bone, float w)
        {
            switch (k)
            {
                case 0: I0 = bone; W0 = w; break;
                case 1: I1 = bone; W1 = w; break;
                case 2: I2 = bone; W2 = w; break;
                default: I3 = bone; W3 = w; break;
            }
        }

        public IEnumerable<(int bone, float weight)> Pairs()
        {
            for (int k = 0; k < 4; k++) if (Weight(k) > 0f) yield return (Bone(k), Weight(k));
        }

        /// <summary>a and b mixed: (1 - t) a + t b.</summary>
        public static Skin4 Mix(Skin4 a, Skin4 b, float t)
        {
            var all = new List<(int, float)>(8);
            foreach (var (i, w) in a.Pairs()) all.Add((i, w * (1f - t)));
            foreach (var (i, w) in b.Pairs()) all.Add((i, w * t));
            return From(all);
        }

        /// <summary>The weight of <paramref name="bone"/> shared out: <paramref name="shares"/> of it go to other bones, the rest stays.</summary>
        public Skin4 Split(int bone, IReadOnlyList<(int bone, float share)> shares)
        {
            float w = Of(bone);
            if (w <= 0f) return this;
            var all = new List<(int, float)>(8);
            float given = 0f;
            foreach (var (b, s) in shares)
            {
                float part = Math.Clamp(s, 0f, 1f - given);
                given += part;
                all.Add((b, w * part));
            }
            foreach (var (i, x) in Pairs()) all.Add((i, i == bone ? x * (1f - given) : x));
            return From(all);
        }
    }

    /// <summary>
    /// Bone weights measured on a mesh that cannot be read: each bone moved by the same step, the drawn mesh compared. A vertex moves
    /// by the step times the summed weight of the bone and of every bone below it (they move along), so a bone's own weight is its share
    /// less its skinned children's.
    /// </summary>
    public static class BoneWeights
    {
        /// <param name="moved">For each bone, each vertex's share of the step (0 .. 1).</param>
        /// <param name="parent">For each bone, the nearest bone above it that is also a bone of the mesh, or -1.</param>
        /// <param name="worstSum">The largest |sum - 1| of a vertex's weights before they were normalised (a check).</param>
        public static Skin4[] FromMoves(float[][] moved, int[] parent, int vertices, out float worstSum, float floor = 1e-3f)
        {
            int bones = moved.Length;
            var children = new List<int>[bones];
            for (int b = 0; b < bones; b++) children[b] = new List<int>();
            for (int b = 0; b < bones; b++) if (parent[b] >= 0) children[parent[b]].Add(b);
            var result = new Skin4[vertices];
            var pairs = new List<(int, float)>(8);
            worstSum = 0f;
            for (int v = 0; v < vertices; v++)
            {
                pairs.Clear();
                float sum = 0f;
                for (int b = 0; b < bones; b++)
                {
                    if (moved[b] == null) continue;
                    float w = moved[b][v];
                    if (w < floor) continue;
                    foreach (int c in children[b]) if (moved[c] != null) w -= moved[c][v];
                    if (w < floor) continue;
                    pairs.Add((b, w));
                    sum += w;
                }
                worstSum = Math.Max(worstSum, Math.Abs(sum - 1f));
                result[v] = Skin4.From(pairs);
            }
            return result;
        }
    }
}
