using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using BreastPhysics.Logic;
using ExposureUnnoticed2.Object3D.Player.Scripts;
using ExposureUnnoticed2.Object3D.Player.Scripts.Other;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Attributes;
using UnityEngine;
using NVector3 = System.Numerics.Vector3;

namespace BreastPhysics
{
    /// <summary>
    /// Moves her breasts (<c>Breast_L/R</c>, the bones the game's own DynamicBone moves; nearly all breast skin follows them, fading
    /// out into the chest) by <see cref="BreastSim"/> instead of the game's DynamicBone, which is switched off meanwhile. Written in
    /// LateUpdate, after the animator and before skinning. The game's own settings are followed: its DynamicBone's weight goes to 0 in
    /// actions with hands on her breasts, its stiffness goes up under clothes.
    /// Diagnostics: <c>game get BreastPhysics.BreastController::Status</c>.
    /// </summary>
    public sealed class BreastController : MonoBehaviour
    {
        public static string Status = "starting";
        public static bool Working;

        private sealed class Side
        {
            public string Name;
            public Transform Bone, Nipple;
            public DynamicBone Game;
            public bool Switched;                         // the game's DynamicBone was on and is off now
            public Vector3 BasePosition, BaseScale, WrittenPosition, WrittenScale;
            public Quaternion BaseRotation, WrittenRotation;
            public bool Written;
            public readonly BreastSim Sim = new BreastSim();
            public Deform.Result Shape;
            public float Blend;                           // 1 = physics, 0 = as animated (hands on them)
            public Vector3 Resting;                       // the resting nipple from the root (world, this frame)
            public readonly List<Tether> Tethers = new List<Tether>();
            // The nipple's own share of a pull (rebuilt body): drawn out along Way, the areola into a cone (m, smoothed).
            public float PullNipple, PullAreola, Engaged;
            public Vector3 Way = Vector3.forward;
        }

        private static readonly Side[] _sides = { new Side { Name = "L" }, new Side { Name = "R" } };
        private static Transform _chest;
        private static Animator _anim;
        private static PlayerClassAccessor _pca;
        internal static readonly Nipples Nipples = new Nipples();
        private static readonly BreastTuning _tuning = new BreastTuning();
        private float _nextSearch, _support;
        private Camera.CameraCallback _preCull;
        private int _frame = -1;
        private readonly HashSet<string> _failed = new HashSet<string>();

        public BreastController(IntPtr pointer) : base(pointer) { }

        private void Start()
        {
            _preCull = DelegateSupport.ConvertDelegate<Camera.CameraCallback>(new Action<Camera>(OnPreCull));
            Camera.onPreCull = Camera.onPreCull == null ? _preCull : Il2CppSystem.Delegate.Combine(Camera.onPreCull, _preCull).Cast<Camera.CameraCallback>();
        }

        private void OnDestroy()
        {
            if (_preCull != null && Camera.onPreCull != null)
                Camera.onPreCull = Il2CppSystem.Delegate.Remove(Camera.onPreCull, _preCull)?.Cast<Camera.CameraCallback>();
            foreach (var s in _sides) GiveBack(s);
            try { Nipples.TakeOff(); }
            catch (Exception e) { Fail("taking the rebuilt body off", e); }
        }

        private void Update()
        {
            try
            {
                if (_anim != null && _sides[0].Bone != null && _sides[1].Bone != null)
                {
                    try { Nipples.Keep(_pca, new[] { _sides[0].Bone, _sides[1].Bone }, new[] { _sides[0].Nipple, _sides[1].Nipple }); }
                    catch (Exception e) { Fail("rebuilding her nipples", e); }
                    return;
                }
                if (Time.time < _nextSearch) return;
                _nextSearch = Time.time + 1f;
                Find();
            }
            catch (Exception e) { Fail("finding her breasts", e); }
        }

        [HideFromIl2Cpp]
        private void Find()
        {
            Working = false;
            var player = PlayerController.Instance;
            var pca = player == null ? null : player.Pca;
            var anim = pca == null ? null : pca.Animator;
            var refs = pca == null ? null : pca.PlayerAvatarObjectReferencer;
            if (anim == null || refs == null || refs.BreastDBL == null || refs.BreastDBR == null) return;
            var chest = anim.GetBoneTransform(HumanBodyBones.Chest);
            if (chest == null) return;
            for (int i = 0; i < 2; i++)
            {
                var s = _sides[i];
                s.Game = i == 0 ? refs.BreastDBL : refs.BreastDBR;
                s.Bone = s.Game.transform;
                s.Nipple = null;
                foreach (var c in s.Bone.GetComponentsInChildren<ChikubiPiasController>(true)) s.Nipple = c.transform;
                if (s.Nipple == null || s.Nipple.parent != s.Bone) { s.Bone = null; return; }
                s.Written = s.Switched = false;
                s.Sim.Reset();
                s.Blend = 1f;
                s.Shape.Along = s.Shape.Across = 1f;
            }
            _anim = anim;
            _chest = chest;
            _pca = pca;
            Nipples.Forget();
            Plugin.Logger.LogInfo("[SFM-ACCEPT] breasts: found");
        }

        private void LateUpdate()
        {
            try { Tick(); }
            catch (Exception e) { Fail("moving her breasts", e); }
        }

        [HideFromIl2Cpp]
        private void Tick()
        {
            bool found = _anim != null && _chest != null && _sides[0].Bone != null && _sides[1].Bone != null && _sides[0].Bone.gameObject.activeInHierarchy;
            bool on = Plugin.Enabled.Value && found;
            Working = on;
            float dt = Time.deltaTime;
            if (found) Nipples.Shape(_pca, dt);
            if (!on)
            {
                foreach (var s in _sides) GiveBack(s);
                Status = "off";
                if (found)
                {
                    for (int i = 0; i < 2; i++) Nipples.Rest(i);
                    Nipples.Measure(new[] { 1f, 1f });
                }
                return;
            }
            Quaternion chest = _chest.rotation;
            // Gravity less what the resting shape has (she is modelled upright: down is towards the hips along the chest).
            Vector3 gravity = (Vector3.down - (chest * Vector3.down)) * 9.81f;
            _tuning.Frequency = Plugin.Frequency.Value;
            _tuning.Damping = Plugin.Damping.Value;
            _tuning.Inertia = Plugin.Inertia.Value;
            _tuning.Gravity = Plugin.Gravity.Value;
            _tuning.Longest = Plugin.Longest.Value;
            _tuning.MaxAngle = Plugin.MaxAngle.Value;
            float stiff = Mathf.Max(_sides[0].Game.m_Stiffness, _sides[1].Game.m_Stiffness);
            float support = Mathf.Clamp01((stiff - 0.45f) / 0.42f) * Plugin.Support.Value;
            _support += (support - _support) * (1f - Mathf.Exp(-dt / 0.2f));
            _tuning.Support = _support;
            var rest = new Vector3[2];
            var root = new Vector3[2];
            for (int i = 0; i < 2; i++)
            {
                var s = _sides[i];
                Take(s);
                Transform parent = s.Bone.parent;
                root[i] = parent.TransformPoint(s.BasePosition);
                rest[i] = root[i] + parent.rotation * s.BaseRotation * Vector3.Scale(Vector3.Scale(parent.lossyScale, s.BaseScale), Nipples.AnchorRest(i, s.Nipple));
                s.Resting = rest[i] - root[i];
                Tethers(i, chest);
                s.Sim.Update(dt, N(root[i]), N(rest[i]), N(gravity), _tuning, s.Tethers);
            }
            NVector3 across = NVector3.Normalize(N(rest[1] - rest[0]));
            BreastSim.Apart(_sides[0].Sim, _sides[1].Sim, across, Plugin.Apart.Value);
            for (int i = 0; i < 2; i++)
            {
                LocalPull(_sides[i], i, rest[i], dt);
                Write(_sides[i], i, root[i], rest[i], dt);
            }
            Nipples.Measure(new[] { _sides[0].Shape.Across, _sides[1].Shape.Across });
        }

        /// <summary>The share of a taut tether's pull that the nipple and areola take themselves (with the rebuilt body): along the
        /// tightest tether, by how far the nipple is drawn that way, eased in as it gets taut, smoothed.</summary>
        [HideFromIl2Cpp]
        private static void LocalPull(Side s, int side, Vector3 rest, float dt)
        {
            float nipple = 0f, areola = 0f, engaged = 0f;
            Vector3 way = s.Way;
            if (Nipples.Ready && Plugin.LocalPull.Value && s.Tethers.Count > 0)
            {
                Vector3 drawn = U(s.Sim.Displacement), tip = rest + drawn;
                float tightest = float.MinValue;
                foreach (var t in s.Tethers)
                {
                    Vector3 d = U(t.Point - t.Offset) - tip;
                    float dist = d.magnitude;
                    if (dist < 1e-4f) continue;
                    float slack = dist - t.Length;
                    if (slack > tightest) { tightest = slack; way = d / dist; }
                }
                engaged = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.006f, -0.0005f, tightest));
                float pulled = Mathf.Max(0f, Vector3.Dot(drawn, way)) * engaged;
                (nipple, areola) = NipplePull.Split(pulled, Nipples.NippleMost(side), Nipples.AreolaMost(side), Plugin.NippleGive.Value);
            }
            float k = 1f - Mathf.Exp(-dt / 0.06f);
            s.PullNipple += (nipple - s.PullNipple) * k;
            s.PullAreola += (areola - s.PullAreola) * k;
            s.Engaged += (engaged - s.Engaged) * k;
            s.Way = Vector3.Slerp(s.Way, way, k).normalized;
        }

        /// <summary>The game's DynamicBone off, and the bone as the game (its animation) has it now: what is not as written last was
        /// written by the game.</summary>
        [HideFromIl2Cpp]
        private static void Take(Side s)
        {
            if (s.Game.enabled)
            {
                s.Game.enabled = false;         // it puts its bones back to rest
                s.Switched = true;
                s.Written = false;
            }
            if (!s.Written || s.Bone.localRotation != s.WrittenRotation) s.BaseRotation = s.Bone.localRotation;
            if (!s.Written || s.Bone.localPosition != s.WrittenPosition) s.BasePosition = s.Bone.localPosition;
            if (!s.Written || s.Bone.localScale != s.WrittenScale) s.BaseScale = s.Bone.localScale;
        }

        [HideFromIl2Cpp]
        private static void GiveBack(Side s)
        {
            if (s.Bone == null) return;
            if (s.Written)
            {
                if (s.Bone.localRotation == s.WrittenRotation) s.Bone.localRotation = s.BaseRotation;
                if (s.Bone.localPosition == s.WrittenPosition) s.Bone.localPosition = s.BasePosition;
                if (s.Bone.localScale == s.WrittenScale) s.Bone.localScale = s.BaseScale;
                s.Written = false;
            }
            if (s.Switched && s.Game != null) s.Game.enabled = true;
            s.Switched = false;
            s.Shape.Along = s.Shape.Across = 1f;
            s.Sim.Reset();
        }

        [HideFromIl2Cpp]
        private void Tethers(int side, Quaternion chest)
        {
            var s = _sides[side];
            s.Tethers.Clear();
            if ((Plugin.DebugDisable.Value & 1) != 0) return;
            foreach (var p in BreastApi.Pulls[side].Values)
            {
                if (Time.frameCount - p.Frame > 2) continue;
                // Where it will be now: it was told with the last frame's pose, and moves on with her arm.
                Vector3 ahead = p.Moving ? Vector3.ClampMagnitude(p.Point - p.PointBefore, 0.06f) : Vector3.zero;
                s.Tethers.Add(new Tether
                {
                    Point = N(_chest.position + chest * (p.Point + ahead)), Length = p.Length, Most = p.Most, Offset = N(chest * p.Offset),
                });
            }
        }

        [HideFromIl2Cpp]
        private static void Write(Side s, int side, Vector3 root, Vector3 rest, float dt)
        {
            // Hands on them (the game's own weight goes to 0): as animated, faded.
            float want = Mathf.Clamp01(s.Game.m_Weight);
            s.Blend = Mathf.MoveTowards(s.Blend, want, dt / 0.25f);
            Transform parent = s.Bone.parent;
            Quaternion baseWorld = parent.rotation * s.BaseRotation;
            Vector3 nipple = rest - root;
            float length = nipple.magnitude;
            float blend = Mathf.SmoothStep(0f, 1f, s.Blend);
            Vector3 x = U(s.Sim.Displacement) * blend;
            // What the nipple and the areola take themselves, the breast does not.
            float own = (s.PullNipple + s.PullAreola) * blend;
            Vector3 breastX = x - s.Way * own;
            s.Shape = Deform.Solve(N(nipple), N(baseWorld * Vector3.up), N(breastX), Plugin.Slide.Value, 0.14f * length, Plugin.Volume.Value);
            s.Bone.rotation = U(s.Shape.Turn) * baseWorld;
            s.Bone.position = root + U(s.Shape.Shift);
            s.Bone.localScale = Vector3.Scale(s.BaseScale, new Vector3(s.Shape.Across, s.Shape.Along, s.Shape.Across));
            s.WrittenRotation = s.Bone.localRotation;
            s.WrittenPosition = s.Bone.localPosition;
            s.WrittenScale = s.Bone.localScale;
            s.Written = true;
            float most = Nipples.NippleMost(side) + Nipples.AreolaMost(side);
            float turn = s.Engaged * Mathf.Clamp01(most > 0f ? 2f * own / most : 0f);
            Nipples.Pose(side, s.PullAreola * blend, s.PullNipple * blend, s.Way, turn,
                         NipplePull.Thinner(s.PullNipple * blend, Nipples.NippleLength(side)), rest + x);
        }

        // --- for other mods --------------------------------------------------------------------------------------------------------

        internal static void Hold(string owner, int side, Vector3 point, float length, Vector3 fixedAt, float most)
        {
            if (!Working || side < 0 || side > 1 || owner == null || _chest == null || _sides[side].Nipple == null) return;
            if (float.IsNaN(point.x + point.y + point.z + length + fixedAt.x + fixedAt.y + fixedAt.z)) return;
            var pulls = BreastApi.Pulls[side];
            if (!pulls.TryGetValue(owner, out var p)) pulls[owner] = p = new BreastApi.Pull { Frame = -10 };
            Quaternion inverse = Quaternion.Inverse(_chest.rotation);
            Vector3 local = inverse * (point - _chest.position), offset = inverse * (fixedAt - _sides[side].Nipple.position);
            bool renewed = Time.frameCount - p.Frame <= 2;
            p.PointBefore = p.Point;
            p.Moving = renewed && (local - p.Point).magnitude < 0.2f;
            p.Point = local;
            // What is fixed there swings (a ring): followed gently.
            p.Offset = renewed ? Vector3.Lerp(p.Offset, offset, 1f - Mathf.Exp(-Time.deltaTime / 0.08f)) : offset;
            p.Length = Mathf.Max(0f, length);
            p.Most = Mathf.Max(0f, most);
            p.Frame = Time.frameCount;
        }

        internal static float DisplacementOf(int side) => side is 0 or 1 && Working ? _sides[side].Sim.Displacement.Length() : 0f;
        internal static Vector3 OffsetOf(int side) => side is 0 or 1 && Working ? U(_sides[side].Sim.Displacement) * Mathf.SmoothStep(0f, 1f, _sides[side].Blend) : Vector3.zero;
        internal static float GiveOf(int side, Vector3 to) => !Working || side < 0 || side > 1 || _sides[side].Bone == null ? 0f
            : BreastSim.Give(N(_sides[side].Resting), N(to), _tuning) * Mathf.SmoothStep(0f, 1f, _sides[side].Blend);
        internal static float StretchOf(int side) => side is 0 or 1 && Working ? _sides[side].Shape.Along : 1f;

        // --- diagnostics -----------------------------------------------------------------------------------------------------------

        [HideFromIl2Cpp]
        private void OnPreCull(Camera cam)
        {
            if (_frame == Time.frameCount) return;
            _frame = Time.frameCount;
            try
            {
                Recorder.Frame();
                if (!Working || Time.frameCount % 15 != 0) return;
                var sb = new StringBuilder();
                foreach (var s in _sides)
                {
                    sb.Append(s.Name).Append(": ").Append(Cm(s.Sim.Displacement.Length())).Append(" cm off, speed ").Append(Cm(s.Sim.Velocity.Length())).Append(" cm/s, drawn x")
                      .Append(s.Shape.Along.ToString("0.00", CultureInfo.InvariantCulture)).Append(", blend ").Append(s.Blend.ToString("0.00", CultureInfo.InvariantCulture))
                      .Append(", tied ").Append(s.Tethers.Count).Append(s.Tethers.Count > 0 ? " missing " + Cm(Math.Max(0f, s.Sim.Missing)) + " cm" : "")
                      .Append(", own ").Append(Cm(s.PullNipple)).Append(" + ").Append(Cm(s.PullAreola)).Append(" cm")
                      .Append(", from the nipple's place ").Append(Cm(Vector3.Distance(s.Nipple.position, s.Bone.parent.TransformPoint(s.BasePosition)))).Append(" cm; ");
                }
                Status = sb.Append("support ").Append(_support.ToString("0.00", CultureInfo.InvariantCulture)).ToString();
            }
            catch (Exception e) { Fail("diagnostics", e); }
        }

        private static string Cm(float m) => (m * 100f).ToString("0.0", CultureInfo.InvariantCulture);
        private static NVector3 N(Vector3 v) => new NVector3(v.x, v.y, v.z);
        private static Vector3 U(NVector3 v) => new Vector3(v.X, v.Y, v.Z);
        private static Quaternion U(System.Numerics.Quaternion q) => new Quaternion(q.X, q.Y, q.Z, q.W);

        [HideFromIl2Cpp]
        private void Fail(string what, Exception e)
        {
            if (_failed.Add(what + e.GetType().Name)) Plugin.Logger.LogError(what + " failed: " + e);
        }
    }
}
