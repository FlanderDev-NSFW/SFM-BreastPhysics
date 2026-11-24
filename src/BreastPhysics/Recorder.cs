using System;
using System.Globalization;
using System.IO;
using System.Text;
using ExposureUnnoticed2.Object3D.Player.Scripts;
using ExposureUnnoticed2.Object3D.Player.Scripts.Other;
using UnityEngine;

namespace BreastPhysics
{
    /// <summary>
    /// Diagnostics: both nipples in her chest's frame, every rendered frame, into a CSV file. Bridge:
    /// <c>game call BreastPhysics.Recorder Begin "name" 300</c>, then read <c>BreastPhysics.Recorder::Result</c>.
    /// </summary>
    public static class Recorder
    {
        public static string Result = "";
        private static StringBuilder _sb;
        private static string _file;
        private static int _left;
        private static Transform _chest;
        private static readonly Transform[] _anchor = new Transform[2];
        private static readonly Vector3[] _min = new Vector3[2], _max = new Vector3[2], _last = new Vector3[2];
        private static readonly double[] _path = new double[2], _worst = new double[2], _jerk = new double[2];
        private static readonly Vector3[] _v = new Vector3[2];
        private static int _n;

        public static void Begin(string name, int frames)
        {
            _file = Path.Combine(BepInEx.Paths.BepInExRootPath, "breasts-" + name + ".csv");
            _sb = new StringBuilder("frame;dt;Lx;Ly;Lz;Rx;Ry;Rz;rotL;rotR;scaleL;scaleR;boneL;boneR\n");
            _left = frames;
            _n = 0;
            _chest = null;
            Result = "recording";
        }

        /// <summary>From onPreCull, once a frame.</summary>
        internal static void Frame()
        {
            if (_sb == null) return;
            var player = PlayerController.Instance;
            var anim = player == null || player.Pca == null ? null : player.Pca.Animator;
            if (anim == null) return;
            if (_chest == null)
            {
                _chest = anim.GetBoneTransform(HumanBodyBones.Chest);
                foreach (var c in anim.GetComponentsInChildren<ChikubiPiasController>(true))
                {
                    string p = c.transform.parent == null ? "" : c.transform.parent.name;
                    if (p.EndsWith("_L", StringComparison.Ordinal)) _anchor[0] = c.transform;
                    else if (p.EndsWith("_R", StringComparison.Ordinal)) _anchor[1] = c.transform;
                }
            }
            string F(float f) => f.ToString("0.#####", CultureInfo.InvariantCulture);
            var p2 = new Vector3[2];
            for (int i = 0; i < 2; i++)
            {
                // In the chest's frame, in metres.
                p2[i] = Quaternion.Inverse(_chest.rotation) * (_anchor[i].position - _chest.position);
                if (_n == 0) { _min[i] = _max[i] = _last[i] = p2[i]; _path[i] = _worst[i] = _jerk[i] = 0; _v[i] = Vector3.zero; }
                _min[i] = Vector3.Min(_min[i], p2[i]);
                _max[i] = Vector3.Max(_max[i], p2[i]);
                Vector3 v = p2[i] - _last[i];
                _path[i] += v.magnitude;
                _worst[i] = Math.Max(_worst[i], v.magnitude);
                if (_n > 1) _jerk[i] = Math.Max(_jerk[i], (v - _v[i]).magnitude);
                _v[i] = v;
                _last[i] = p2[i];
            }
            Transform bl = _anchor[0].parent, br = _anchor[1].parent;
            _sb.Append(Time.frameCount).Append(';').Append(F(Time.deltaTime));
            foreach (var p in p2) _sb.Append(';').Append(F(p.x * 100)).Append(';').Append(F(p.y * 100)).Append(';').Append(F(p.z * 100));
            _sb.Append(';').Append(F(Quaternion.Angle(Quaternion.identity, bl.parent.localRotation))).Append(';').Append(F(Quaternion.Angle(Quaternion.identity, br.parent.localRotation)))
               .Append(';').Append(F(bl.parent.localScale.z)).Append(';').Append(F(br.parent.localScale.z))
               .Append(';').Append(bl.localRotation.eulerAngles.ToString()).Append(';').Append(br.localRotation.eulerAngles.ToString()).Append('\n');
            _n++;
            if (--_left > 0) return;
            File.WriteAllText(_file, _sb.ToString());
            _sb = null;
            var r = new StringBuilder(_n + " frames: ");
            for (int i = 0; i < 2; i++)
            {
                Vector3 d = (_max[i] - _min[i]) * 100f;
                r.Append(i == 0 ? "L " : "; R ").Append("range ").Append(F((float)Math.Round(d.magnitude, 2))).Append(" cm, path ").Append(F((float)Math.Round(_path[i] * 100 / _n, 3)))
                 .Append(" cm a frame, most ").Append(F((float)Math.Round(_worst[i] * 100, 2))).Append(", sharpest change ").Append(F((float)Math.Round(_jerk[i] * 100, 2)));
            }
            Result = r.ToString();
            Plugin.Logger.LogInfo("[SFM-ACCEPT] recorder: " + Path.GetFileName(_file) + " " + Result);
        }
    }
}
