using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem.EnhancedTouch;
using UnityEngine.XR.Hands;
using UnityEngine.XR.Hands.Gestures;
using ETouch = UnityEngine.InputSystem.EnhancedTouch.Touch;

namespace MultiZone.View
{
    /// <summary>
    /// The hand gesture that opens the menu on Vision Pro: open a hand, then close it into a fist. The menu appears
    /// right above that fist (see MZSpaceMenu.OpenAt), with every page above the hand. Either hand works. Then look
    /// at a choice and pinch as usual to pick it. A fist while the menu is open brings the menu to that fist.
    ///
    /// It reads hand joints from XR Hands, which Play to Device streams from the headset. A finger counts as curled
    /// when its tip is near the palm and as straight when its tip is far from it, measured against the hand's size,
    /// so it works for any hand. A pinch never counts as a fist (the thumb and index tips touch in a pinch and not in
    /// a fist), and nothing happens while a pinch holds something in the app. With no tracked hands (the Editor with a
    /// mouse) it does nothing, and a held mouse press on empty space opens the menu.
    /// </summary>
    public sealed class MZSpaceHands : MonoBehaviour
    {
        /// <summary>
        /// Finger curl from XR Hands (joint angles, 0 straight to 1 fully curled). A fist needs the middle, ring, and
        /// little fingers at least FistCurl and the index at least IndexFistCurl; an open hand needs three fingers at
        /// most OpenCurl. Vision Pro's tracking often reports a closed hand as only half curled, so these are loose.
        /// </summary>
        public const float FistCurl = 0.5f, IndexFistCurl = 0.35f, OpenCurl = 0.3f;
        /// <summary>The same test by fingertip distance, used when the curl cannot be computed: tip to palm relative to the hand's size.</summary>
        public const float CurledRatio = 0.8f, IndexCurledRatio = 1.0f, StraightRatio = 1.05f;
        /// <summary>In a fist the thumb and index tips are at least this far apart, in meters; in a pinch they touch.</summary>
        public const float NotPinch = 0.025f;
        /// <summary>The hand must have been open at most this long before the fist, in seconds.</summary>
        public const float OpenWindow = 0.8f;
        /// <summary>How long the fist is held before the menu opens, in seconds (a few frames, so one bad sample does not count).</summary>
        public const float FistHold = 0.06f;
        /// <summary>After the menu opens, no new fist counts for this long, so a fist of both hands opens it once.</summary>
        public const float Cooldown = 0.5f;
        /// <summary>The menu's size at the hand, relative to its size at arm's length.</summary>
        public const float MenuScale = 0.55f;
        /// <summary>
        /// The gesture only counts for a hand raised in front of the viewer: no more than this far below the eye
        /// (meters), at least this far in front of it, and within this angle of where the head points (degrees). A hand
        /// resting low or at the side, which the cameras see poorly and which can flicker between open and closed,
        /// never opens the menu.
        /// </summary>
        public const float RaisedBelowEye = 0.5f, InFront = 0.15f, ViewAngle = 50f;

        MZSpaceWorld world;
        static readonly List<XRHandSubsystem> subsystems = new List<XRHandSubsystem>();
        readonly HandState left = new HandState(), right = new HandState();
        float quietUntil;

        sealed class HandState
        {
            public float openAt = -10f;   // the last time the hand was open
            public float fistSince = -1f; // when the current fist began, or -1
            public bool armed;            // an open hand arms the gesture; a fist that opens the menu disarms it
        }

        /// <summary>True when a hand tracking subsystem is running (on the headset or through Play to Device).</summary>
        public bool Tracking { get; private set; }

        /// <summary>
        /// True once a tracked hand has been seen in this run, on the headset or through Play to Device. In the Editor
        /// without a headset PolySpatial's hand subsystem runs but never sees a hand, so this stays false and the mouse
        /// keeps the gesture layer (MZSpaceAir).
        /// </summary>
        public bool HandsSeen { get; private set; }

        public static MZSpaceHands Create(MZSpaceWorld world)
        {
            var h = world.gameObject.AddComponent<MZSpaceHands>();
            h.world = world;
            return h;
        }

        static XRHandSubsystem Running()
        {
            subsystems.Clear();
            SubsystemManager.GetSubsystems(subsystems);
            foreach (var s in subsystems) if (s != null && s.running) return s;
            return null;
        }

        static bool Joint(XRHand hand, XRHandJointID id, out Vector3 p)
        {
            p = default;
            if (!hand.GetJoint(id).TryGetPose(out Pose pose)) return false;
            p = pose.position;
            return true;
        }

        enum Shape { Unknown, Open, Fist, Other }

        static readonly XRHandJointID[] Tips = { XRHandJointID.IndexTip, XRHandJointID.MiddleTip, XRHandJointID.RingTip, XRHandJointID.LittleTip };
        static readonly XRHandFingerID[] Fingers = { XRHandFingerID.Index, XRHandFingerID.Middle, XRHandFingerID.Ring, XRHandFingerID.Little };
        static readonly XRHandJointID[] Knuckles = { XRHandJointID.IndexProximal, XRHandJointID.MiddleProximal, XRHandJointID.RingProximal, XRHandJointID.LittleProximal };

        /// <summary>
        /// Each finger's curl (index, middle, ring, little), from 0 straight to 1 fully curled: XR Hands' full curl
        /// from joint angles, or, when that cannot be computed, an estimate from the fingertip's distance to the palm.
        /// </summary>
        static bool Curls(XRHand hand, float[] curl)
        {
            // Vision Pro reports no palm joint, so the palm's center is taken a little under halfway from the wrist
            // to the middle knuckle (for the distance estimate).
            bool haveRatio = Joint(hand, XRHandJointID.Wrist, out Vector3 wrist) & Joint(hand, XRHandJointID.MiddleProximal, out Vector3 knuckle);
            Vector3 palm = Vector3.Lerp(wrist, knuckle, 0.45f);
            float size = Vector3.Distance(wrist, knuckle);
            for (int i = 0; i < 4; i++)
            {
                if (hand.CalculateFingerShape(Fingers[i], XRFingerShapeTypes.FullCurl).TryGetFullCurl(out float c)) { curl[i] = c; continue; }
                if (!haveRatio || size < 0.03f || !Joint(hand, Tips[i], out Vector3 tip)) return false;
                // Map the distance ratio onto the curl scale: straight (ratio above StraightRatio) is 0, curled is 1.
                float r = Vector3.Distance(tip, palm) / size;
                float curledAt = i == 0 ? IndexCurledRatio : CurledRatio;
                curl[i] = Mathf.Clamp01((StraightRatio - r) / Mathf.Max(0.05f, StraightRatio - curledAt) * (i == 0 ? IndexFistCurl : FistCurl));
            }
            return true;
        }

        readonly float[] curlBuffer = new float[4];

        /// <summary>
        /// Whether a hand is open (at least three nearly straight fingers), a fist (middle, ring, and little fingers
        /// curled, the index somewhat curled, and the thumb not pinching), or something else. For a fist, top is the
        /// point just above it where the menu goes: over the middle of the knuckles, at the height of its highest joint.
        /// </summary>
        Shape Read(XRHand hand, out Vector3 top)
        {
            top = default;
            if (!hand.isTracked || !Curls(hand, curlBuffer)) return Shape.Unknown;
            int straight = 0;
            for (int i = 0; i < 4; i++) if (curlBuffer[i] <= OpenCurl) straight++;
            if (straight >= 3) return Shape.Open;
            if (curlBuffer[0] < IndexFistCurl || curlBuffer[1] < FistCurl || curlBuffer[2] < FistCurl || curlBuffer[3] < FistCurl) return Shape.Other;
            if (!Joint(hand, XRHandJointID.ThumbTip, out Vector3 thumb) || !Joint(hand, XRHandJointID.IndexTip, out Vector3 index)) return Shape.Unknown;
            if (Vector3.Distance(thumb, index) < NotPinch) return Shape.Other;

            Vector3 center = Vector3.zero;
            float topY = float.MinValue;
            int n = 0;
            foreach (var id in Knuckles)
                if (Joint(hand, id, out Vector3 k)) { center += k; n++; topY = Mathf.Max(topY, k.y); }
            if (n == 0) return Shape.Unknown;
            center /= n;
            topY = Mathf.Max(topY, thumb.y);
            foreach (var id in Tips) if (Joint(hand, id, out Vector3 t)) topY = Mathf.Max(topY, t.y);
            top = new Vector3(center.x, topY, center.z);
            return Shape.Fist;
        }

        /// <summary>True while this component reads tracked hands. MZDragPlane only trusts SomeHandPinching then.</summary>
        public static bool Watching { get; private set; }

        /// <summary>True when a tracked hand has its thumb and index tips together (a pinch is held).</summary>
        public static bool SomeHandPinching { get; private set; }

        float nextLog;

        void Update()
        {
            var hs = Running();
            Tracking = hs != null;
            Watching = hs != null && (hs.leftHand.isTracked || hs.rightHand.isTracked);
            if (Watching) HandsSeen = true;
            if (hs == null || world == null || world.Menu == null) return;
            SomeHandPinching = Pinching(hs.leftHand) || Pinching(hs.rightHand);
            Step(hs.leftHand, left);
            Step(hs.rightHand, right);
            // Once a second: each hand's shape now, its curls now (index, middle, ring, little; 0 straight, 1 curled),
            // and the most curled reading of each finger during that second, so the Editor log shows why a fist does
            // or does not count.
            Track(hs.leftHand, leftMax);
            Track(hs.rightHand, rightMax);
            if (Time.unscaledTime >= nextLog && Watching)
            {
                nextLog = Time.unscaledTime + 1f;
                Debug.Log("[MZ hands] left " + Describe(hs.leftHand, leftMax) + " | right " + Describe(hs.rightHand, rightMax));
                System.Array.Clear(leftMax, 0, 4);
                System.Array.Clear(rightMax, 0, 4);
            }
        }

        readonly float[] leftMax = new float[4], rightMax = new float[4], diag = new float[4];

        void Track(XRHand hand, float[] max)
        {
            if (!hand.isTracked || !Curls(hand, diag)) return;
            for (int i = 0; i < 4; i++) max[i] = Mathf.Max(max[i], diag[i]);
        }

        string Describe(XRHand hand, float[] max)
        {
            var shape = Read(hand, out _);
            if (shape == Shape.Unknown) return "not tracked";
            Curls(hand, diag);
            return shape + " now " + diag[0].ToString("0.00") + " " + diag[1].ToString("0.00") + " " + diag[2].ToString("0.00") + " " + diag[3].ToString("0.00")
                + ", most " + max[0].ToString("0.00") + " " + max[1].ToString("0.00") + " " + max[2].ToString("0.00") + " " + max[3].ToString("0.00");
        }

        void OnDisable() => Watching = false;

        static bool Pinching(XRHand hand)
        {
            if (!hand.isTracked || !Joint(hand, XRHandJointID.ThumbTip, out Vector3 t) || !Joint(hand, XRHandJointID.IndexTip, out Vector3 i)) return false;
            return Vector3.Distance(t, i) < 0.03f;
        }

        /// <summary>
        /// True while a pinch holds something in the app: visionOS has sent the app a pinch, and a hand really is
        /// pinching (a pinch that visionOS forgot to end does not count).
        /// </summary>
        static bool PinchingApp() => SomeHandPinching && EnhancedTouchSupport.enabled && ETouch.activeTouches.Count > 0;

        /// <summary>True when a point on the hand is raised in front of the viewer and within their view.</summary>
        bool Raised(Vector3 p)
        {
            var cam = world.Camera;
            if (cam == null) return true;
            Vector3 eye = world.Eye, toHand = p - eye;
            Vector3 flat = cam.transform.forward;
            flat.y = 0f;
            if (flat.sqrMagnitude < 1e-6f) return true;
            return p.y > eye.y - RaisedBelowEye
                && Vector3.Dot(toHand, flat.normalized) > InFront
                && Vector3.Angle(cam.transform.forward, toHand) < ViewAngle;
        }

        /// <summary>The middle of the hand's knuckles, or false when they are not tracked.</summary>
        static bool KnuckleCenter(XRHand hand, out Vector3 center)
        {
            center = Vector3.zero;
            int n = 0;
            foreach (var id in Knuckles) if (Joint(hand, id, out Vector3 k)) { center += k; n++; }
            if (n == 0) return false;
            center /= n;
            return true;
        }

        void Step(XRHand hand, HandState st)
        {
            float now = Time.unscaledTime;
            // A hand that is not raised in front of the viewer neither arms the gesture nor finishes it.
            if (!KnuckleCenter(hand, out Vector3 knuckles) || !Raised(knuckles))
            {
                st.armed = false;
                st.fistSince = -1f;
                return;
            }
            var shape = Read(hand, out Vector3 top);
            if (shape == Shape.Open)
            {
                st.openAt = now;
                st.armed = true;
                st.fistSince = -1f;
                return;
            }
            if (shape != Shape.Fist) { st.fistSince = -1f; return; }
            if (st.fistSince < 0f)
            {
                // A fist counts only right after an open hand, so a hand that rests closed never opens the menu.
                if (!st.armed || now - st.openAt > OpenWindow) return;
                st.fistSince = now;
            }
            if (now - st.fistSince < FistHold || now < quietUntil || PinchingApp()) return;
            // Disarm both hands, so a fist of both hands at once opens the menu once, above the first fist.
            left.armed = right.armed = false;
            left.fistSince = right.fistSince = -1f;
            quietUntil = now + Cooldown;
            world.Menu.OpenAt(top, MenuScale, overHand: true);
            Debug.Log("[MZ menu] opened above the " + (st == left ? "left" : "right") + " fist at " + top.ToString("F2") + ", eye at " + world.Eye.ToString("F2"));
        }
    }
}
