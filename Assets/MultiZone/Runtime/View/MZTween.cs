using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace MultiZone.View
{
    /// <summary>
    /// A small tween runner for position, rotation, scale, alpha, and color, driven by Update.
    /// A new tween on the same target and channel replaces the running one. Outside play mode every tween
    /// jumps to its end value at once, so edit mode rendering shows the final layout.
    /// </summary>
    public sealed class MZTween : MonoBehaviour
    {
        public const float MoveTime = 0.35f;
        public const float FadeTime = 0.25f;
        public const float CardTime = 0.3f;

        enum Channel { Position, Rotation, Scale, Alpha, Color, Size }

        sealed class Tween
        {
            public UnityEngine.Object target;
            public Channel channel;
            public float start;
            public float duration;
            public Action<float> step;
            public Action done;
        }

        static MZTween runner;
        readonly List<Tween> tweens = new List<Tween>();
        readonly List<Tween> scratch = new List<Tween>();

        static MZTween Runner
        {
            get
            {
                if (runner != null) return runner;
                var go = new GameObject("MZTween");
                go.hideFlags = HideFlags.HideInHierarchy | HideFlags.DontSave;
                DontDestroyOnLoad(go);
                runner = go.AddComponent<MZTween>();
                return runner;
            }
        }

        /// <summary>Ease out cubic: fast start, gentle stop.</summary>
        public static float EaseOut(float t)
        {
            t = Mathf.Clamp01(t);
            float u = 1f - t;
            return 1f - u * u * u;
        }

        /// <summary>Tweens anchoredPosition3D of a RectTransform.</summary>
        public static void Anchored(RectTransform rt, Vector3 to, float duration = MoveTime, Action done = null)
        {
            if (rt == null) return;
            Vector3 from = rt.anchoredPosition3D;
            Run(rt, Channel.Position, duration, k => { if (rt != null) rt.anchoredPosition3D = Vector3.LerpUnclamped(from, to, k); }, done);
        }

        /// <summary>Tweens localPosition of a Transform.</summary>
        public static void LocalPosition(Transform t, Vector3 to, float duration = MoveTime, Action done = null)
        {
            if (t == null) return;
            Vector3 from = t.localPosition;
            Run(t, Channel.Position, duration, k => { if (t != null) t.localPosition = Vector3.LerpUnclamped(from, to, k); }, done);
        }

        /// <summary>Tweens localRotation of a Transform.</summary>
        public static void LocalRotation(Transform t, Quaternion to, float duration = MoveTime, Action done = null)
        {
            if (t == null) return;
            Quaternion from = t.localRotation;
            Run(t, Channel.Rotation, duration, k => { if (t != null) t.localRotation = Quaternion.SlerpUnclamped(from, to, k); }, done);
        }

        /// <summary>Tweens localScale of a Transform.</summary>
        public static void Scale(Transform t, Vector3 to, float duration = MoveTime, Action done = null)
        {
            if (t == null) return;
            Vector3 from = t.localScale;
            Run(t, Channel.Scale, duration, k => { if (t != null) t.localScale = Vector3.LerpUnclamped(from, to, k); }, done);
        }

        /// <summary>Tweens sizeDelta of a RectTransform.</summary>
        public static void Size(RectTransform rt, Vector2 to, float duration = MoveTime, Action done = null)
        {
            if (rt == null) return;
            Vector2 from = rt.sizeDelta;
            Run(rt, Channel.Size, duration, k => { if (rt != null) rt.sizeDelta = Vector2.LerpUnclamped(from, to, k); }, done);
        }

        /// <summary>Tweens the alpha of a CanvasGroup from its current value.</summary>
        public static void Alpha(CanvasGroup g, float to, float duration = FadeTime, Action done = null)
        {
            if (g == null) return;
            float from = g.alpha;
            Run(g, Channel.Alpha, duration, k => { if (g != null) g.alpha = Mathf.LerpUnclamped(from, to, k); }, done);
        }

        /// <summary>Sets the alpha of a CanvasGroup, then tweens it.</summary>
        public static void Fade(CanvasGroup g, float from, float to, float duration = FadeTime, Action done = null)
        {
            if (g == null) return;
            g.alpha = from;
            Alpha(g, to, duration, done);
        }

        /// <summary>Tweens the color of a Graphic (Image or TMP text).</summary>
        public static void Tint(Graphic g, Color to, float duration = FadeTime, Action done = null)
        {
            if (g == null) return;
            Color from = g.color;
            Run(g, Channel.Color, duration, k => { if (g != null) g.color = Color.LerpUnclamped(from, to, k); }, done);
        }

        /// <summary>Stops every tween on a target without applying its end value.</summary>
        public static void Kill(UnityEngine.Object target)
        {
            if (runner == null || target == null) return;
            runner.tweens.RemoveAll(t => t.target == target);
        }

        /// <summary>Stops every tween on a target and on all of its children.</summary>
        public static void KillTree(Transform root)
        {
            if (runner == null || root == null) return;
            runner.tweens.RemoveAll(t => t.target == null || IsInTree(t.target, root));
        }

        /// <summary>The number of tweens still running. The PlayMode tests wait for it to reach 0 before a screenshot.</summary>
        public static int ActiveCount
        {
            get
            {
                if (runner == null) return 0;
                runner.tweens.RemoveAll(t => t.target == null);
                return runner.tweens.Count;
            }
        }

        public static bool IsRunning(UnityEngine.Object target)
        {
            if (runner == null || target == null) return false;
            foreach (var t in runner.tweens) if (t.target == target) return true;
            return false;
        }

        static bool IsInTree(UnityEngine.Object target, Transform root)
        {
            Transform t = null;
            if (target is Component c) t = c.transform;
            else if (target is GameObject go) t = go.transform;
            return t != null && (t == root || t.IsChildOf(root));
        }

        static void Run(UnityEngine.Object target, Channel channel, float duration, Action<float> step, Action done)
        {
            if (!Application.isPlaying || duration <= 0f)
            {
                if (runner != null) runner.tweens.RemoveAll(t => t.target == target && t.channel == channel);
                step(1f);
                done?.Invoke();
                return;
            }
            var r = Runner;
            r.tweens.RemoveAll(t => t.target == target && t.channel == channel);
            r.tweens.Add(new Tween { target = target, channel = channel, start = MZTime.Now, duration = duration, step = step, done = done });
            step(0f);
        }

        void Update()
        {
            if (tweens.Count == 0) return;
            float now = MZTime.Now;
            scratch.Clear();
            scratch.AddRange(tweens);
            foreach (var t in scratch)
            {
                // A done callback earlier in this frame may have killed or replaced this tween. Then it must not run.
                if (!tweens.Contains(t)) continue;
                if (t.target == null) { tweens.Remove(t); continue; }
                float p = t.duration <= 0f ? 1f : (now - t.start) / t.duration;
                t.step(EaseOut(p));
                if (p >= 1f)
                {
                    tweens.Remove(t);
                    t.done?.Invoke();
                }
            }
        }

        void OnDestroy()
        {
            if (runner == this) runner = null;
        }
    }
}
