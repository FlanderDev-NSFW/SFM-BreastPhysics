using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using BreastPhysics.Logic;
using ExposureUnnoticed2.Object3D.Player.Scripts;
using UnityEngine;
using NVector3 = System.Numerics.Vector3;
using NMatrix = System.Numerics.Matrix4x4;

namespace BreastPhysics
{
    /// <summary>
    /// The nipples: her body mesh rebuilt with an areola and a nipple bone on each breast (<see cref="NippleBody"/>), the skin texture
    /// with defined areolas (<see cref="SkinPaint"/>), a resting shape (the game's own <c>Chikubi</c> blend shape kept at a least
    /// value while they are bare, <c>BP_Areola</c> for the areola's rise), the nipple bones drawn out by a pull
    /// (<see cref="Pose"/>), the game's piercing points (<c>PiasPosition</c>) moved with them, and where the nipples are now for
    /// other mods (<see cref="BreastApi"/>). Driven by <see cref="BreastController"/>.
    /// </summary>
    internal sealed class Nipples
    {
        public static string Status = "starting";
        private static NippleBody _built;              // once a session (by the original mesh and the settings)
        private static string _builtSettings = "";
        private static Texture2D _painted, _normal;
        private static int _paintedFrom;               // the source texture's instance id
        private static string _paintedSettings = "";
        private static string _failed;                 // why the last build failed (not retried until the settings change)

        private sealed class Side
        {
            public Transform Breast, Anchor, Areola, Nipple;
            public Vector3 AnchorBase, AnchorWritten;
            public Quaternion AnchorBaseRotation, AnchorWritten2;
            public bool AnchorMoved;
            // Now, for the API (world).
            public Vector3 Tip, Axis = Vector3.forward, SphereCentre;
            public float Length, Radius, SphereRadius;
            public bool Known;
            // The nipple's base now in the areola bone's resting frame (0 = where it was when built; her body shape can move it), and
            // how far the bones draw it out now.
            public Vector3 Pivot;
            public float Own;
        }

        private readonly Side[] _sides = { new Side(), new Side() };
        private SkinnedMeshRenderer _body;
        private Mesh _original;
        private Transform[] _originalBones;
        private Transform[] _bones;               // with the new ones
        private bool _applied;
        private int _chikubi = -1, _puff = -1;
        private float _gameChikubi, _writtenChikubi = float.NaN, _bare = 1f;
        private readonly Dictionary<int, Texture> _swapped = new Dictionary<int, Texture>();  // material id -> its texture before
        private readonly List<Material> _materials = new List<Material>();
        private float _nextCheck;
        private float[] _weights;

        public bool Ready => _applied && _built != null;

        // --- finding, building, putting on -----------------------------------------------------------------------------------------

        /// <summary>From Update while she is found: builds once, puts the rebuilt mesh and new bones on her body.</summary>
        public void Keep(PlayerClassAccessor pca, Transform[] breasts, Transform[] anchors)
        {
            if (Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 0.5f;
            var adjuster = pca == null ? null : pca.PlayerBodyCustomizeAdjuster;
            var body = adjuster == null ? null : adjuster.bodyMesh;
            if (body == null || breasts[0] == null || breasts[1] == null || anchors[0] == null || anchors[1] == null) return;
            bool want = Plugin.NippleBones.Value;
            if (_body != null && _body.GetInstanceID() != body.GetInstanceID()) Forget();
            if (!want)
            {
                if (_applied) TakeOff();
                Paint(body, false);
                Status = "off (Nipple.Rebuild)";
                return;
            }
            var mesh = body.sharedMesh;
            if (mesh == null) return;
            if (_applied && mesh.GetInstanceID() == _built.Mesh.GetInstanceID()) { Paint(body, true); return; }
            if (_applied) TakeOff();                   // the game put another mesh on: rebuilt for that one
            string settings = Settings();
            if (_built == null || _built.Key != NippleBody.KeyOf(mesh) || _builtSettings != settings)
            {
                if (_failed == NippleBody.KeyOf(mesh) + settings) return;
                Texture texture = MainTexture(body);
                Texture2D readable = null;
                try
                {
                    _built?.Mesh?.Let(UnityEngine.Object.Destroy);
                    _built = null;
                    var built = NippleBody.Build(body, breasts, anchors, new NippleBody.Settings
                    {
                        Levels = Plugin.RefineLevels.Value, Tent = Plugin.Tent.Value, PuffMm = 0.8f, Texture = texture,
                        TextureSize = Math.Max(texture == null ? 0 : texture.width, Plugin.TextureSize.Value),
                    }, out readable);
                    _built = built;
                    _builtSettings = settings;
                    Plugin.Logger.LogInfo("[SFM-ACCEPT] nipples: body rebuilt: " + built.Report);
                    PaintNow(readable, texture);
                    readable = null;
                }
                catch (Exception e)
                {
                    _failed = NippleBody.KeyOf(mesh) + settings;
                    Status = "rebuilding her body failed: " + e.Message;
                    Plugin.Logger.LogError("nipples: rebuilding her body failed (the breasts move as before, without nipple bones): " + e);
                    return;
                }
                finally { if (readable != null) UnityEngine.Object.Destroy(readable); }
            }
            PutOn(body, mesh, breasts, anchors);
            Paint(body, true);
        }

        private static string Settings() => Plugin.RefineLevels.Value + "|" + Plugin.Tent.Value.ToString(CultureInfo.InvariantCulture) + "|" + Plugin.TextureSize.Value;

        private void PutOn(SkinnedMeshRenderer body, Mesh original, Transform[] breasts, Transform[] anchors)
        {
            var b = _built;
            var old = body.bones;
            _originalBones = new Transform[old.Length];
            for (int i = 0; i < old.Length; i++) _originalBones[i] = old[i];
            if (_originalBones.Length != b.Bones) throw new InvalidOperationException("the body has " + _originalBones.Length + " bones, built for " + b.Bones);
            _bones = new Transform[b.Bones + 4];
            Array.Copy(_originalBones, _bones, b.Bones);
            for (int s = 0; s < 2; s++)
            {
                var side = _sides[s];
                side.Breast = breasts[s];
                side.Anchor = anchors[s];
                side.AnchorMoved = false;
                string n = s == 0 ? "L" : "R";
                side.Areola = Child(breasts[s], "BreastPhysics.Areola_" + n);
                side.Areola.localPosition = b.RestPosition[s];
                side.Areola.localRotation = b.RestRotation[s];
                side.Areola.localScale = Vector3.one;
                side.Nipple = Child(side.Areola, "BreastPhysics.Nipple_" + n);
                side.Nipple.localPosition = Vector3.zero;
                side.Nipple.localRotation = Quaternion.identity;
                side.Nipple.localScale = Vector3.one;
                _bones[b.Areola(s)] = side.Areola;
                _bones[b.Nipple(s)] = side.Nipple;
            }
            int shapes = original.blendShapeCount;
            var weights = new float[shapes];
            for (int k = 0; k < shapes; k++) weights[k] = body.GetBlendShapeWeight(k);
            body.bones = _bones;
            body.sharedMesh = b.Mesh;
            for (int k = 0; k < shapes && k < b.Mesh.blendShapeCount; k++) body.SetBlendShapeWeight(k, weights[k]);
            _body = body;
            _original = original;
            _chikubi = b.Mesh.GetBlendShapeIndex("Chikubi");
            _puff = b.Mesh.GetBlendShapeIndex(NippleBody.PuffShape);
            _writtenChikubi = float.NaN;
            _applied = true;
            Plugin.Logger.LogInfo("[SFM-ACCEPT] nipples: rebuilt body on (" + b.Mesh.vertexCount + " vertices, " + _bones.Length + " bones)");
        }

        private static Transform Child(Transform parent, string name)
        {
            var t = parent.Find(name);
            if (t == null)
            {
                t = new GameObject(name).transform;
                t.SetParent(parent, false);
            }
            return t;
        }

        /// <summary>The game's mesh and bones back; the anchors where the game has them.</summary>
        public void TakeOff()
        {
            if (!_applied) return;
            try
            {
                if (_body != null)
                {
                    int shapes = _original.blendShapeCount;
                    var weights = new float[shapes];
                    for (int k = 0; k < shapes; k++) weights[k] = _body.GetBlendShapeWeight(k);
                    if (_chikubi >= 0 && _chikubi < shapes && !float.IsNaN(_writtenChikubi) && weights[_chikubi] == _writtenChikubi) weights[_chikubi] = _gameChikubi;
                    _body.sharedMesh = _original;
                    _body.bones = _originalBones;
                    for (int k = 0; k < shapes; k++) _body.SetBlendShapeWeight(k, weights[k]);
                }
                foreach (var s in _sides) RestoreAnchor(s);
            }
            finally
            {
                _applied = false;
                foreach (var s in _sides) s.Known = false;
            }
        }

        /// <summary>She is gone (a new scene): what was put on her goes with her.</summary>
        public void Forget()
        {
            _applied = false;
            _body = null;
            _swapped.Clear();
            _materials.Clear();
            foreach (var s in _sides) { s.Known = false; s.AnchorMoved = false; s.Areola = s.Nipple = null; s.Pivot = Vector3.zero; s.Own = 0f; }
        }

        // --- the texture -------------------------------------------------------------------------------------------------------------

        /// <summary>The skin's texture: on the material of the submesh the nipples are on (found by the nipples' tips; before a build,
        /// the material whose texture is largest).</summary>
        private static Texture MainTexture(SkinnedMeshRenderer body)
        {
            var mat = SkinMaterial(body);
            return mat != null ? mat.GetTexture("_MainTex") : null;
        }

        private static Material SkinMaterial(SkinnedMeshRenderer body)
        {
            var mats = body.sharedMaterials;
            if (_built != null && _built.Submesh >= 0 && _built.Submesh < mats.Length && mats[_built.Submesh] != null && mats[_built.Submesh].HasProperty("_MainTex"))
                return mats[_built.Submesh];
            Material best = null;
            int size = 0;
            foreach (var m in mats)
            {
                if (m == null || !m.HasProperty("_MainTex") || m.GetTexture("_MainTex") == null) continue;
                var t = m.GetTexture("_MainTex");
                if (t.width > size && m.renderQueue < 2450) { size = t.width; best = m; }
            }
            return best;
        }

        private static string PaintSettings() => Plugin.SkinDetail.Value.ToString(CultureInfo.InvariantCulture) + "|" + Plugin.EdgeMm.Value.ToString(CultureInfo.InvariantCulture) + "|" + Plugin.TextureSize.Value + "|" + Plugin.NormalMap.Value;

        /// <summary>Paints from a readable copy of <paramref name="source"/> (taken over: made unreadable, or destroyed).</summary>
        private void PaintNow(Texture2D readable, Texture source)
        {
            if (readable == null || source == null || _built == null) return;
            var clock = Stopwatch.StartNew();
            for (int s = 0; s < 2; s++)
                if (_built.Paint[s] != null)
                {
                    _built.Paint[s].Detail = Plugin.SkinDetail.Value;
                    _built.Paint[s].Edge = Plugin.EdgeMm.Value / 1000f * Math.Max(0.5f, _built.Paint[s].AreolaRadius / 0.013f);
                }
            var normal = SkinPaint.Paint(readable, _built.Data, _built.Shaped, _built.Frames, _built.Paint, Plugin.NormalMap.Value ? 2048 : 0, out string report);
            readable.filterMode = FilterMode.Trilinear;
            readable.anisoLevel = 8;
            readable.wrapMode = source.wrapMode;
            readable.Apply(true, true);
            if (_painted != null) UnityEngine.Object.Destroy(_painted);
            if (_normal != null) UnityEngine.Object.Destroy(_normal);
            _painted = readable;
            _normal = normal;
            if (_normal != null) { _normal.filterMode = FilterMode.Trilinear; _normal.anisoLevel = 8; _normal.wrapMode = source.wrapMode; }
            _paintedFrom = source.GetInstanceID();
            _paintedSettings = PaintSettings();
            Plugin.Logger.LogInfo("[SFM-ACCEPT] nipples: skin painted at " + readable.width + " (from " + source.width + "), " + report + clock.ElapsedMilliseconds + " ms");
        }

        /// <summary>The painted texture on her materials (or theirs back), repainted when its settings or the game's texture change.</summary>
        private void Paint(SkinnedMeshRenderer body, bool on)
        {
            on &= Plugin.SkinDetail.Value > 0f && _built != null;
            var mats = body.sharedMaterials;
            if (!on)
            {
                foreach (var m in mats) if (m != null) Restore(m);
                return;
            }
            Texture source = null;
            var skin = SkinMaterial(body);
            if (skin != null)
            {
                var t = skin.GetTexture("_MainTex");
                if (t != null) source = _swapped.TryGetValue(skin.GetInstanceID(), out var before) && _painted != null && t.GetInstanceID() == _painted.GetInstanceID() ? before : t;
            }
            if (source == null) return;
            if (_painted == null || _paintedFrom != source.GetInstanceID() || _paintedSettings != PaintSettings())
            {
                foreach (var m in mats) if (m != null) Restore(m);
                Texture2D readable = null;
                try
                {
                    readable = SkinPaint.ReadBack(source, Math.Max(source.width, Plugin.TextureSize.Value));
                    PaintNow(readable, source);
                    readable = null;
                }
                catch (Exception e)
                {
                    Plugin.Logger.LogError("nipples: painting the skin failed: " + e);
                    Plugin.SkinDetail.Value = 0f;
                    return;
                }
                finally { if (readable != null) UnityEngine.Object.Destroy(readable); }
            }
            foreach (var m in new[] { skin })
            {
                if (m == null || _swapped.ContainsKey(m.GetInstanceID()) || !m.HasProperty("_MainTex")) continue;
                var t = m.GetTexture("_MainTex");
                if (t == null || t.GetInstanceID() != source.GetInstanceID()) continue;
                _swapped[m.GetInstanceID()] = t;
                _materials.Add(m);
                m.SetTexture("_MainTex", _painted);
                foreach (var name in m.GetTexturePropertyNames())
                    if (name != "_MainTex" && m.GetTexture(name) != null && m.GetTexture(name).GetInstanceID() == source.GetInstanceID()) m.SetTexture(name, _painted);
                if (_normal != null && m.HasProperty("_NormalMap"))
                {
                    m.SetTexture("_NormalMap", _normal);
                    foreach (var flag in new[] { "_Is_NormalMapToBase", "_Is_NormalMapToHighColor", "_Is_NormalMapForMatCap" })
                        if (m.HasProperty(flag)) m.SetFloat(flag, 1f);
                }
            }
        }

        private void Restore(Material m)
        {
            if (!_swapped.TryGetValue(m.GetInstanceID(), out var before)) return;
            _swapped.Remove(m.GetInstanceID());
            _materials.Remove(m);
            foreach (var name in m.GetTexturePropertyNames())
                if (m.GetTexture(name) != null && _painted != null && m.GetTexture(name).GetInstanceID() == _painted.GetInstanceID()) m.SetTexture(name, before);
            if (m.HasProperty("_NormalMap") && _normal != null && m.GetTexture("_NormalMap") != null && m.GetTexture("_NormalMap").GetInstanceID() == _normal.GetInstanceID())
            {
                m.SetTexture("_NormalMap", null);
                foreach (var flag in new[] { "_Is_NormalMapToBase", "_Is_NormalMapToHighColor", "_Is_NormalMapForMatCap" })
                    if (m.HasProperty(flag)) m.SetFloat(flag, 0f);
            }
        }

        // --- every frame -----------------------------------------------------------------------------------------------------------

        /// <summary>The resting shape (LateUpdate, after the game set its blend shapes in Update): <c>Chikubi</c> at least the setting
        /// while her breasts are bare, the areola's rise.</summary>
        public void Shape(PlayerClassAccessor pca, float dt)
        {
            if (!_applied || _body == null) return;
            if (_chikubi >= 0)
            {
                float now = _body.GetBlendShapeWeight(_chikubi);
                if (float.IsNaN(_writtenChikubi) || now != _writtenChikubi) _gameChikubi = now;
                bool covered = false;
                try
                {
                    var tits = pca?.PlayerTitController;
                    var state = pca?.PlayerState;
                    covered = (tits != null && (tits.isEquipBra || tits.isFlattenTit))
                              || (state != null && (state.HiddenBodyPartsByCostume & PlayerStateModel.HiddenBodyPartsByCostumeType.Boobs) != 0);
                }
                catch (Exception) { }
                _bare = Mathf.MoveTowards(_bare, covered ? 0f : 1f, dt / 0.3f);
                float want = Math.Max(_gameChikubi, Plugin.RestingShape.Value * _bare);
                _body.SetBlendShapeWeight(_chikubi, want);
                _writtenChikubi = want;
            }
            if (_puff >= 0) _body.SetBlendShapeWeight(_puff, Plugin.AreolaRise.Value * _bare);
        }

        /// <summary>The nipple bones for a pull (after the breast bone is set): the areola drawn <paramref name="areola"/> and the nipple
        /// <paramref name="nipple"/> further along <paramref name="way"/> (world, unit), both turned towards it by <paramref name="turn"/>
        /// (0 .. 1), the nipple thinner by <paramref name="thin"/>; then the game's piercing point moved with them, so it ends at
        /// <paramref name="target"/> (world).</summary>
        public void Pose(int side, float areola, float nipple, Vector3 way, float turn, float thin, Vector3 target)
        {
            var s = _sides[side];
            if (!_applied || s.Areola == null || s.Nipple == null) return;
            var b = _built;
            Transform breast = s.Breast;
            Vector3 p0 = b.RestPosition[side], c = s.Pivot;
            Quaternion r0 = b.RestRotation[side];
            // The areola bone (its frame at rest: +z out of the nipple), turned and narrowed about the nipple's base c, moved along.
            Quaternion restWorld = breast.rotation * r0;
            Quaternion ra = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(Vector3.forward, Quaternion.Inverse(restWorld) * way), 0.35f * turn);
            float wide = 1f - 0.08f * Mathf.Clamp01(areola / 0.008f);
            Vector3 sa = new Vector3(wide, wide, 1f);
            Vector3 ma = Quaternion.Inverse(r0) * breast.InverseTransformVector(way * areola);
            s.Areola.localPosition = p0 + r0 * (c + ma - ra * Vector3.Scale(sa, c));
            s.Areola.localRotation = r0 * ra;
            s.Areola.localScale = sa;
            // The nipple bone in the areola's frame: turned further, thinner, drawn out.
            Quaternion rn = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(Vector3.forward, Quaternion.Inverse(s.Areola.rotation) * way), 0.6f * turn);
            Vector3 sn = new Vector3(thin, thin, 1f);
            Vector3 mn = s.Areola.InverseTransformVector(way * nipple);
            s.Nipple.localRotation = rn;
            s.Nipple.localScale = sn;
            s.Nipple.localPosition = c + mn - rn * Vector3.Scale(sn, c);
            s.Own = areola + nipple;
            // The piercing point with the nipple, then everything shifted so it is where the simulation has it.
            Take(s);
            if (s.Own > 1e-5f)
            {
                Vector3 anchorWorld = breast.TransformPoint(Carried(s, b, side).MultiplyPoint3x4(s.AnchorBase));
                s.Nipple.localPosition += s.Areola.InverseTransformVector(target - anchorWorld);
            }
            Matrix4x4 d = Carried(s, b, side);
            s.Anchor.localPosition = d.MultiplyPoint3x4(s.AnchorBase);
            s.Anchor.localRotation = Quaternion.LookRotation(d.MultiplyVector(s.AnchorBaseRotation * Vector3.forward), d.MultiplyVector(s.AnchorBaseRotation * Vector3.up));
            s.AnchorWritten = s.Anchor.localPosition;
            s.AnchorWritten2 = s.Anchor.localRotation;
            s.AnchorMoved = true;
        }

        /// <summary>How the nipple bones move what is on the nipple, in the breast bone's frame (identity at rest).</summary>
        private static Matrix4x4 Carried(Side s, NippleBody b, int side)
        {
            Matrix4x4 rest = Matrix4x4.TRS(b.RestPosition[side], b.RestRotation[side], Vector3.one);
            Matrix4x4 now = Matrix4x4.TRS(s.Areola.localPosition, s.Areola.localRotation, s.Areola.localScale) * Matrix4x4.TRS(s.Nipple.localPosition, s.Nipple.localRotation, s.Nipple.localScale);
            return now * rest.inverse;
        }

        /// <summary>Where the game has the piercing point: what is not as written last was written by the game.</summary>
        private static void Take(Side s)
        {
            if (!s.AnchorMoved || s.Anchor.localPosition != s.AnchorWritten) s.AnchorBase = s.Anchor.localPosition;
            if (!s.AnchorMoved || s.Anchor.localRotation != s.AnchorWritten2) s.AnchorBaseRotation = s.Anchor.localRotation;
        }

        /// <summary>The anchor's resting place (the breast's frame) as the game has it.</summary>
        public Vector3 AnchorRest(int side, Transform anchor)
        {
            var s = _sides[side];
            if (!_applied || !s.AnchorMoved || s.Anchor == null) return anchor.localPosition;
            return s.Anchor.localPosition == s.AnchorWritten ? s.AnchorBase : s.Anchor.localPosition;
        }

        public void Rest(int side) { if (_applied) Pose(side, 0f, 0f, Vector3.forward, 0f, 1f, PoseTarget(side)); }

        /// <summary>Where the piercing point is with the nipple bones at rest (the breast as it is now).</summary>
        private Vector3 PoseTarget(int side)
        {
            var s = _sides[side];
            Take(s);
            return s.Breast.TransformPoint(s.AnchorBase);
        }

        private static void RestoreAnchor(Side s)
        {
            if (s.Anchor == null || !s.AnchorMoved) return;
            if (s.Anchor.localPosition == s.AnchorWritten) s.Anchor.localPosition = s.AnchorBase;
            if (s.Anchor.localRotation == s.AnchorWritten2) s.Anchor.localRotation = s.AnchorBaseRotation;
            s.AnchorMoved = false;
        }

        // --- where they are now (for other mods) ---------------------------------------------------------------------------------------

        /// <summary>The tip, the way it points, how far it stands out of the areola and how thick it is, as drawn this frame: the tip
        /// and the ring round its base skinned exactly (bones and blend shapes as now).</summary>
        public void Measure(float[] across)
        {
            if (!_applied || _body == null) return;
            var b = _built;
            var m = b.Data;
            for (int side = 0; side < 2; side++)
            {
                var s = _sides[side];
                var f = b.Frames[side];
                var ring = b.Ring[side];
                if (s.Areola == null || ring == null || ring.Length < 3) continue;
                var cache = new Dictionary<int, NMatrix>();
                if (_weights == null || _weights.Length != b.Mesh.blendShapeCount) _weights = new float[b.Mesh.blendShapeCount];
                for (int k = 0; k < _weights.Length; k++) _weights[k] = _body.GetBlendShapeWeight(k);
                NVector3 tip = Drawn(f.TipVertex, cache);
                NVector3 sum = NVector3.Zero;
                var pts = new NVector3[ring.Length];
                for (int i = 0; i < ring.Length; i++) { pts[i] = Drawn(ring[i], cache); sum += pts[i]; }
                NVector3 mean = sum / ring.Length;
                NVector3 axis = NippleBody.Unit(NVector3.TransformNormal(f.Axis, Skinning(b.Nipple(side), cache)));
                float radius = 0f;
                foreach (var p in pts) radius += (p - tip - axis * NVector3.Dot(p - tip, axis)).Length();
                s.Tip = NippleBody.U(tip);
                s.Axis = NippleBody.U(axis);
                s.Length = Math.Max(0f, NVector3.Dot(tip - mean, axis));
                s.Radius = radius / ring.Length / 1.55f;
                if (s.Own < 0.0005f)
                {
                    // The base at rest (the ring's height on the axis), followed slowly in the areola's resting frame.
                    Vector3 baseWorld = s.Tip - s.Axis * s.Length;
                    Vector3 local = Quaternion.Inverse(b.RestRotation[side]) * (s.Breast.InverseTransformPoint(baseWorld) - b.RestPosition[side]);
                    if (local.magnitude < 0.05f / Math.Max(1e-4f, s.Breast.lossyScale.x)) s.Pivot += (local - s.Pivot) * Mathf.Clamp01(Time.deltaTime / 0.5f);
                }
                s.SphereCentre = s.Breast.TransformPoint(b.SphereCentre[side]);
                s.SphereRadius = b.SphereRadius[side] * across[side];
                s.Known = true;
            }
            if (Time.frameCount % 15 == 0)
            {
                var sb = new StringBuilder();
                for (int i = 0; i < 2; i++)
                {
                    var s = _sides[i];
                    sb.Append(i == 0 ? "L" : "R").Append(": out ").Append(Mm(s.Length)).Append(" mm, r ").Append(Mm(s.Radius)).Append(" mm, areola ")
                      .Append(Mm(s.Areola == null ? 0f : (s.Areola.localPosition - b.RestPosition[i]).magnitude * s.Breast.lossyScale.x)).Append(" mm drawn, nipple ")
                      .Append(Mm(s.Nipple == null ? 0f : s.Nipple.localPosition.magnitude * s.Areola.lossyScale.x)).Append(" mm; ");
                }
                Status = sb.Append("Chikubi game ").Append(_gameChikubi.ToString("0", CultureInfo.InvariantCulture)).Append(" drawn ")
                    .Append(_writtenChikubi.ToString("0", CultureInfo.InvariantCulture)).Append(", bare ").Append(_bare.ToString("0.00", CultureInfo.InvariantCulture))
                    .Append(_painted != null && _materials.Count > 0 ? ", skin painted" : "").ToString();
            }
        }

        private NVector3 Drawn(int v, Dictionary<int, NMatrix> cache)
        {
            var m = _built.Data;
            NVector3 p = m.Positions[v];
            for (int k = 0; k < m.Shapes.Count; k++)
            {
                var shape = m.Shapes[k];
                var frames = shape.Frames;
                if (frames.Count == 0) continue;
                NVector3 last = frames[frames.Count - 1].Delta[v];
                if (last == NVector3.Zero && frames.Count == 1) continue;
                float w = k < _weights.Length ? _weights[k] : 0f;
                if (w == 0f) continue;
                p += NippleBody.ShapeAt(frames, v, w);
            }
            var skin = m.Skin[v];
            NVector3 r = NVector3.Zero;
            for (int k = 0; k < 4; k++)
                if (skin.Weight(k) > 0f) r += NVector3.Transform(p, Skinning(skin.Bone(k), cache)) * skin.Weight(k);
            return r;
        }

        private NMatrix Skinning(int bone, Dictionary<int, NMatrix> cache)
        {
            if (cache.TryGetValue(bone, out var m)) return m;
            var t = _bones[bone];
            m = t == null ? NMatrix.Identity : NippleBody.M(_built.AllPoses[bone]) * NippleBody.M(t.localToWorldMatrix);
            cache[bone] = m;
            return m;
        }

        public bool Known(int side) => side is 0 or 1 && _sides[side].Known && _applied;
        public Vector3 Tip(int side) => _sides[side].Tip;
        public Vector3 Axis(int side) => _sides[side].Axis;
        public float Length(int side) => _sides[side].Length;
        public float Radius(int side) => _sides[side].Radius;
        public Vector3 SphereCentre(int side) => _sides[side].SphereCentre;
        public float SphereRadius(int side) => _sides[side].SphereRadius;
        /// <summary>How far the nipple can be drawn out and the areola into a cone (m), for her size.</summary>
        public float NippleMost(int side) => _built == null ? 0f : Plugin.NippleStretch.Value * 0.006f * (_built.Frames[side].NippleRadius * _built.Frames[side].Unit / 0.0045f);
        public float AreolaMost(int side) => _built == null ? 0f : Plugin.NippleStretch.Value * 0.009f * (_built.Frames[side].AreolaRadius * _built.Frames[side].Unit / 0.013f);
        public float NippleLength(int side) => _built == null ? 0.005f : Math.Max(0.003f, _sides[side].Length);

        private static string Mm(float m) => (m * 1000f).ToString("0.0", CultureInfo.InvariantCulture);
    }

    internal static class Extensions
    {
        public static void Let<T>(this T x, Action<T> f) where T : class { if (x != null) f(x); }
    }
}
