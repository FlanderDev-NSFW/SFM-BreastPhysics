using System.Collections.Generic;
using UnityEngine;

namespace BreastPhysics
{
    /// <summary>
    /// For other mods (by reference or by reflection; only Unity types). A mod that ties something to a nipple tells every frame, when it
    /// has placed it (Camera.onPreCull): the nipple cannot get further from a point than a length. The breast then gives in its
    /// own way - drawn out, turned, swinging on the taut chain - without the mod turning any bone itself.
    /// </summary>
    public static class BreastApi
    {
        public const int Version = 1;

        internal sealed class Pull
        {
            public Vector3 Point, Offset, PointBefore;   // in the chest's frame (world metres, turned)
            public float Length, Most;
            public int Frame;
            public bool Moving;
        }

        internal static readonly Dictionary<string, Pull>[] Pulls = { new Dictionary<string, Pull>(), new Dictionary<string, Pull>() };

        /// <summary>The mod is at work on her now (it is switched on and has found her).</summary>
        public static bool Active => BreastController.Working;

        /// <summary>Hold a nipple for the next frame.</summary>
        /// <param name="owner">Your mod's name (one pull per side each).</param>
        /// <param name="side">0 = her left, 1 = her right.</param>
        /// <param name="point">What it is tied to, or the first place the tie bends round something (world).</param>
        /// <param name="length">How much tie there is from <paramref name="fixedAt"/> to that point.</param>
        /// <param name="fixedAt">Where the tie is fixed on the breast, as drawn in this frame (world): at the nipple, a ring's end ...</param>
        public static void Hold(string owner, int side, Vector3 point, float length, Vector3 fixedAt) => BreastController.Hold(owner, side, point, length, fixedAt, 0f);

        /// <summary>As <see cref="Hold"/>, but drawing the nipple no further than <paramref name="most"/> (m) from where it rests.</summary>
        public static void HoldWithin(string owner, int side, Vector3 point, float length, Vector3 fixedAt, float most) => BreastController.Hold(owner, side, point, length, fixedAt, most);

        /// <summary>No longer (a pull that is not renewed ends by itself).</summary>
        public static void Release(string owner, int side)
        {
            if (side is 0 or 1) Pulls[side].Remove(owner);
        }

        /// <summary><see cref="Active"/> as a method (for delegates).</summary>
        public static bool IsActive() => BreastController.Working;

        /// <summary>How a nipple is drawn from its resting place now (world, m).</summary>
        public static Vector3 Offset(int side) => BreastController.OffsetOf(side);

        /// <summary>How much nearer to a point the breast can bring its nipple than at rest (m; its turn and length, not its clothes).</summary>
        /// <param name="to">The point from the resting place of the nipple, or of what is fixed there (world, m).</param>
        public static float Give(int side, Vector3 to) => BreastController.GiveOf(side, to);

        /// <summary>How far a nipple is from its resting place now (m).</summary>
        public static float Displacement(int side) => BreastController.DisplacementOf(side);

        /// <summary>How much longer than at rest a breast is drawn now (1 = not): the bone and what hangs on it are scaled by it.</summary>
        public static float Stretch(int side) => BreastController.StretchOf(side);
    }
}
