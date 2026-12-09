using Unity.PolySpatial.InputDevices;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.UI;
using ETouch = UnityEngine.InputSystem.EnhancedTouch.Touch;

namespace MultiZone.View
{
    /// <summary>
    /// Maps the pointer to a world position while dragging world-space UI.
    ///
    /// Ported from DuoZone's PointerDragPlane (Assets/PointerDragPlane.cs, DuoZone project). The drag plane, the
    /// speed limit, and the constants are the same. Credit: the DuoZone authors. The way the pointer is read is new
    /// (see below).
    ///
    /// The drag plane is fixed once at pointer down and never changes during the drag. After Begin() this class
    /// never reads the position or rotation of the dragged Transform again, so the output of a drag can never feed
    /// back into its own input. (It only asks whether a raycast hit belongs to the dragged object.) DuoZone hit a bug
    /// where the drag projected the pointer onto the plane of the object being moved while another script turned
    /// that object every frame. The plane turned with the object, the hit point moved further, and small jitter grew
    /// into meters within a second.
    ///
    /// The plane is the tangent plane, at pointer down, of a sphere centered on the viewer's eye that passes through
    /// the object (its normal points from the eye to the object). This has three benefits:
    /// - At pointer down the pointer ray already runs from the eye through the object, so the ray is nearly
    ///   parallel to the normal and jitter is not amplified.
    /// - Sliding along the tangent plane changes the distance to the user only to second order (about 6% at 20 degrees).
    /// - It does not depend on how the object is turned, so the drag feels the same for every orientation.
    ///
    /// How the pointer is read. DuoZone turned the pointer's screen position into a ray with pressEventCamera. That
    /// breaks under the visionOS build target: PolySpatial replaces every GraphicRaycaster with a
    /// PolySpatialUIRaycaster, whose eventCamera is a hidden orthographic camera in front of its own canvas. With a
    /// mouse, the screen position still belongs to the Main Camera, so the two do not match, and the dragged window
    /// flew several meters away. Each pointer event is therefore read in this order:
    /// 1. The pointer's current raycast hit on the dragged object, when it is valid. The pointer is the ray from the
    ///    viewer's eye through the hit's world position. A world position means the same thing for every raycaster:
    ///    with a mouse it lies on the camera ray under the cursor, and on Vision Pro PolySpatialUIRaycaster sets it to
    ///    the interaction position that visionOS reports for the pinch.
    /// 2. Otherwise, the ray through the pointer's screen position from the screen camera. Begin() picks the screen
    ///    camera: of the world camera and pressEventCamera, the one that puts the press hit at the pointer's screen
    ///    position. With a mouse that is the world camera. With a visionOS spatial pointer it is the hidden camera of
    ///    the pressed canvas, because PolySpatial computes the pointer's screen position with that camera. Near one
    ///    point on a canvas both cameras put the hit at the same pixel, so Begin() tries pressEventCamera first for a
    ///    touch pointer (a pinch reaches uGUI as a touch) and the world camera first for any other pointer.
    ///    Step 1 also uses this camera to reject a hit that does not match the pointer's screen position. The window
    ///    can move to another canvas during the drag, and PolySpatial then computes the screen position with the
    ///    hidden camera of the new canvas. So when a hit on the window does not match the screen camera but matches
    ///    the camera of the raycaster that made the hit, the drag switches to that camera.
    ///    An orthographic camera fixes the pointer only along a line, not its depth. The drag then takes the point
    ///    on that line that has the same distance from the drag plane as the last hit, and follows the ray from the
    ///    eye through it, so the window does not jump when the pointer switches between steps 1 and 2.
    /// 3. Otherwise the object stays where it is for that event.
    ///
    /// A Vision Pro pinch is read differently, and never through a screen position. PolySpatial computes a pinch's
    /// screen position with the hidden camera of the pressed canvas, and that camera is a child of the canvas, so it
    /// moves with the object being dragged. Readings then disagree from frame to frame (the object shook), and uGUI
    /// sends no drag event while that screen position stays still, which happens when the object follows the hand
    /// (the object stuttered). So Begin() remembers the pinch's touch, and the dragged object calls TryPoll() every
    /// frame, which reads the pinch's 3D point (SpatialPointerState.interactionPosition, in world space) and uses
    /// the ray from the eye through it. Drag events are then ignored for that drag (IsSpatial).
    /// </summary>
    public sealed class MZDragPlane
    {
        bool spatial;
        int touchId;
        double touchStart;
        bool sampled;

        /// <summary>True once the pinch behind a spatial drag has ended or is gone. The dragged object then ends the drag.</summary>
        public bool PinchEnded { get; private set; }

        /// <summary>
        /// True when this drag is a Vision Pro pinch. The dragged object then moves from TryPoll() in Update and
        /// ignores drag events.
        /// </summary>
        public bool IsSpatial => spatial;

        /// <summary>The touch id of the pinch behind a spatial drag.</summary>
        public int TouchId => touchId;

        /// <summary>Where the dragged object was at pointer down.</summary>
        public Vector3 StartPosition { get; private set; }

        /// <summary>
        /// The 3D point of the Vision Pro pinch behind a pointer event, read from PolySpatial's spatial pointer, or
        /// false for a mouse, a pen, or an event made by code.
        /// </summary>
        public static bool TryGetSpatialPoint(PointerEventData eventData, out Vector3 point, out int touch, out double start)
        {
            point = default;
            touch = 0;
            start = 0;
            if (!(eventData is ExtendedPointerEventData x) || !(x.device is Touchscreen)) return false;
            touch = x.touchId;
            if (!FindTouch(touch, -1, out ETouch t)) return false;
            start = t.startTime;
            return TryGetPointerPoint(t, out point);
        }

        /// <summary>
        /// The active touch with this id. When start is not negative, the touch must also have begun at that time:
        /// every one-hand pinch reuses the same touch id, so the id alone does not name one pinch.
        /// </summary>
        static bool FindTouch(int touch, double start, out ETouch found)
        {
            found = default;
            if (!EnhancedTouchSupport.enabled) return false;
            var touches = ETouch.activeTouches;
            for (int i = 0; i < touches.Count; i++)
            {
                if (touches[i].touchId != touch) continue;
                if (start >= 0 && touches[i].startTime != start) continue;
                found = touches[i];
                return true;
            }
            return false;
        }

        static bool TryGetPointerPoint(ETouch t, out Vector3 point)
        {
            point = default;
            if (!EnhancedSpatialPointerSupport.TryGetPointerState(t, out SpatialPointerState s)) return false;
            point = s.interactionPosition;
            return true;
        }

        /// <summary>How a pinch drag turns the hand into the object's position.</summary>
        public enum PinchMapping
        {
            /// <summary>The hand's movement turns the object around the eye and pushes or pulls it (Part 1).</summary>
            Hand,
            /// <summary>The ray from the eye through the pinch point, onto the plane fixed at pointer down (Part 2).</summary>
            PinchPoint,
        }

        /// <summary>The nearest and farthest a drag may put an object from the eye, in meters. The far limit stays in front of the gesture layer (MZSpaceAir, 3.2 m), so everything stays grabbable.</summary>
        public const float MinDepth = 0.4f, MaxDepth = 3.0f;

        /// <summary>Changes in the arm's reach smaller than this (meters) do not change depth, so a sweep of the arm stays at one depth.</summary>
        public const float DepthDeadZone = 0.025f;

        /// <summary>When the hand tracking shows no pinching hand for this long, in seconds, a pinch drag ends even if visionOS never ended the touch.</summary>
        public const float LostPinchTime = 0.3f;

        bool allowDepth;
        PinchMapping mapping;
        bool useDevice;               // chosen at pointer down: read the hand (inputDevicePosition) or the pinch point
        Vector3 handStart, raw, fwd, right, shoulder;
        float handTravel, noPinchSince = -1f;

        /// <summary>Where the pinching hand's shoulder is taken to be, from the eye: this far down and this far to the hand's side (meters).</summary>
        public const float ShoulderDown = 0.22f, ShoulderSide = 0.17f;

        /// <summary>True when a pinch drag may also change the object's distance (windows and zones).</summary>
        public bool AllowsDepth => allowDepth;

        /// <summary>How far the pinching hand has moved since pointer down, in meters. The lift thresholds use it.</summary>
        public float HandTravel => sampled ? handTravel : 0f;

        static bool TryGetSample(ETouch t, bool device, out Vector3 p)
        {
            p = default;
            if (!EnhancedSpatialPointerSupport.TryGetPointerState(t, out SpatialPointerState s)) return false;
            p = device ? s.inputDevicePosition : s.interactionPosition;
            return !device || p.sqrMagnitude > 1e-6f;
        }

        /// <summary>This drag's pinch sample, or false when the pinch has ended or is gone (PinchEnded is then true).</summary>
        bool TryGetOwn(bool device, out Vector3 p)
        {
            p = default;
            // The sample of the frame a pinch ends is often off, so it is never used.
            if (!FindTouch(touchId, touchStart, out ETouch t) || t.ended) { PinchEnded = true; return false; }
            return TryGetSample(t, device, out p);
        }

        /// <summary>
        /// RealityKit sometimes stops sending a pinch without ending it. When the hand tracking (MZSpaceHands) sees no
        /// pinching hand for LostPinchTime, the drag ends.
        /// </summary>
        bool PinchLost()
        {
            if (!MZSpaceHands.Watching || MZSpaceHands.SomeHandPinching) { noPinchSince = -1f; return false; }
            if (noPinchSince < 0f) noPinchSince = Time.unscaledTime;
            return Time.unscaledTime - noPinchSince > LostPinchTime;
        }

        /// <summary>
        /// For a Vision Pro pinch, where the object should be this frame. Call it every frame from Update while the
        /// pinch is held. Returns false for other drags, when the pinch has ended (PinchEnded is then true), or when
        /// the sample is unusable.
        ///
        /// With the Hand mapping the object follows the arm, measured from the shoulder of the pinching hand (estimated
        /// from the eye at pointer down, so turning the head moves nothing). Seen from the eye, the object turns by the
        /// same angle as the arm, so a 10 cm hand move moves a zone 1.4 m away by about 28 cm. Only stretching the arm
        /// out or bending it back changes the distance (when depth is allowed), by the square of the change in reach:
        /// a reach 20% longer puts the object 44% farther away. A sweep of the arm keeps the reach, so a window dragged
        /// to the far right moves right and does not come closer.
        /// </summary>
        public bool TryPoll(out Vector3 worldPosition)
        {
            worldPosition = sampled ? raw : StartPosition;
            if (!spatial) return false;
            if (PinchLost()) { PinchEnded = true; return false; }
            Vector3 target;
            if (mapping == PinchMapping.PinchPoint)
            {
                if (!TryGetOwn(false, out Vector3 sp)) return false;
                handTravel = Vector3.Distance(sp, handStart);
                if (!TryGetPosition(RayThrough(eye, sp), out target)) return false;
            }
            else
            {
                if (!TryGetOwn(useDevice, out Vector3 hand)) return false;
                handTravel = Vector3.Distance(hand, handStart);
                // The arm from the shoulder to the hand, at pointer down and now. The arm swings around the shoulder, so
                // its direction gives where the object goes and its length (the reach) gives how far away it is: a
                // sweep to the far right keeps the reach, and only stretching or bending the arm changes the depth.
                Vector3 a0 = handStart - shoulder, a1 = hand - shoulder, o0 = StartPosition - eye;
                if (a0.sqrMagnitude < 1e-4f || a1.sqrMagnitude < 1e-4f || o0.sqrMagnitude < 1e-4f) return false;
                Vector3 dir = Quaternion.FromToRotation(a0.normalized, a1.normalized) * o0.normalized;
                if (allowDepth)
                {
                    float dr = a1.magnitude - a0.magnitude;
                    dr = Mathf.Abs(dr) <= DepthDeadZone ? 0f : dr - Mathf.Sign(dr) * DepthDeadZone;
                    float ratio = Mathf.Max(0.2f, (a0.magnitude + dr) / a0.magnitude);
                    target = eye + dir * Mathf.Clamp(o0.magnitude * ratio * ratio, MinDepth, MaxDepth);
                }
                else if (!TryProject(plane, new Ray(eye, dir), out target)) return false;
            }
            // No smoothing: every frame of filtering adds delay, and speed comes first.
            raw = target;
            sampled = true;
            worldPosition = target;
            return true;
        }

        /// <summary>Where the hand puts the object this frame.</summary>
        public Vector3 RawPosition => spatial ? (sampled ? raw : StartPosition) : lastPosition;

        /// <summary>
        /// The mouse wheel during a mouse drag: the factor to scale the object's distance from the eye by this frame
        /// (1 when the wheel did not move). One notch is 15%. Scrolling up pushes the object away.
        /// </summary>
        public static float MouseWheelFactor()
        {
            var m = Mouse.current;
            if (m == null) return 1f;
            float y = m.scroll.ReadValue().y;
            if (Mathf.Abs(y) < 0.01f) return 1f;
            return Mathf.Clamp(Mathf.Pow(1.15f, y), 0.5f, 2f);
        }

        /// <summary>
        /// Scales a mouse drag's distance from the eye (the mouse wheel), keeping the object under the cursor, and
        /// returns the factor actually used after clamping to MinDepth and MaxDepth.
        /// </summary>
        public float ScaleDepth(float factor)
        {
            float d = Vector3.Distance(lastPosition, eye);
            if (d < 1e-4f) return 1f;
            factor = Mathf.Clamp(d * factor, MinDepth, MaxDepth) / d;
            float planeDepth = -plane.GetDistanceToPoint(eye);
            plane = new Plane(plane.normal, eye + plane.normal * (planeDepth * factor));
            grabOffset *= factor;
            lastPosition = eye + (lastPosition - eye) * factor;
            return factor;
        }

        // Rejects grazing angles. The tangent plane only reaches this after the pointer sweeps more than
        // about 80 degrees from where it was pressed, so this is a last safeguard.
        const float MinNormalDot = 0.17f;

        // Largest movement per second, in meters. A real hand cannot move this fast.
        const float MaxSpeed = 20f;

        // How many frames in a row of too-fast samples are dropped before the drag is treated as a real fast
        // drag. Bad samples when a pinch is released last only a few frames and are dropped; a sustained large
        // move is allowed through at the speed limit so a fast drag does not get stuck.
        const int MaxRejectedFrames = 3;

        /// <summary>A camera matches the pointer when it puts the hit's world position this close to the pointer's screen position, in pixels.</summary>
        public const float ScreenMatchPixels = 2f;

        readonly Vector3 eye;
        Plane plane;
        Vector3 grabOffset;            // at pointer down: object position minus the pointer hit on the plane
        Camera screenCamera;           // turns the pointer's screen position into a ray; null when no camera matched
        readonly Transform dragged;    // only to tell whether a raycast hit is on the dragged object
        Vector3 lastPosition;          // the last position this drag returned
        float lastHitDistance;         // signed distance from the drag plane to the last hit used in step 1
        int rejectedFrames;

        MZDragPlane(Vector3 eye, Plane plane, Vector3 grabOffset, Vector3 startPosition, Camera screenCamera, Transform dragged, float hitDistance)
        {
            this.eye = eye;
            this.plane = plane;
            this.grabOffset = grabOffset;
            this.screenCamera = screenCamera;
            this.dragged = dragged;
            lastPosition = startPosition;
            StartPosition = startPosition;
            lastHitDistance = hitDistance;
        }

        /// <summary>The plane fixed at pointer down.</summary>
        public Plane Plane => plane;

        /// <summary>The viewer's eye at pointer down. Pointer rays from raycast hits start here.</summary>
        public Vector3 Eye => eye;

        /// <summary>
        /// The camera that turns the pointer's screen position into a ray, or null when no camera matched at pointer
        /// down. It changes during the drag when the window moves to another canvas (see step 2 above).
        /// </summary>
        public Camera ScreenCamera => screenCamera;

        /// <summary>How many pointer events used the raycast hit (step 1 above). The tests read it.</summary>
        public int HitSamples { get; private set; }

        /// <summary>How many pointer events used the screen position (step 2 above). The tests read it.</summary>
        public int ScreenSamples { get; private set; }

        /// <summary>How many times the drag switched to the camera of another raycaster (step 2 above). The tests read it.</summary>
        public int CameraSwitches { get; private set; }

        /// <summary>
        /// Starts a drag from a pointer down event. The eye is the viewer's eye, and the world camera is the camera
        /// that shows the scene in the Editor (the Main Camera). Returns null when the pointer cannot be resolved; the
        /// caller should then ignore the drag.
        /// </summary>
        public static MZDragPlane Begin(PointerEventData eventData, Transform dragged, Vector3 eye, Camera worldCamera,
            bool allowDepth = false, PinchMapping mapping = PinchMapping.Hand)
        {
            if (eventData == null || dragged == null) return null;

            // A Vision Pro pinch: start from its 3D point and its hand, with no screen camera at all.
            if (TryGetSpatialPoint(eventData, out Vector3 sp, out int touch, out double start))
            {
                var pinch = Begin(eye, RayThrough(eye, sp), dragged, null);
                if (pinch != null)
                {
                    pinch.spatial = true;
                    pinch.touchId = touch;
                    pinch.touchStart = start;
                    pinch.allowDepth = allowDepth && mapping == PinchMapping.Hand;
                    pinch.mapping = mapping;
                    pinch.lastHitDistance = pinch.plane.GetDistanceToPoint(sp);
                    // Read the hand when visionOS reports it, else the pinch point, and keep that choice for the whole drag.
                    pinch.useDevice = mapping == PinchMapping.Hand && FindTouch(touch, start, out ETouch t) && TryGetSample(t, true, out pinch.handStart);
                    if (!pinch.useDevice) pinch.handStart = sp;
                    Vector3 flat = Vector3.ProjectOnPlane(dragged.position - eye, Vector3.up);
                    pinch.fwd = flat.sqrMagnitude > 1e-6f ? flat.normalized : Vector3.forward;
                    pinch.right = Vector3.Cross(Vector3.up, pinch.fwd);
                    // The shoulder on the pinching hand's side, estimated from the eye, fixed for the whole drag.
                    float side = Vector3.Dot(pinch.handStart - eye, pinch.right) >= 0f ? 1f : -1f;
                    pinch.shoulder = eye + Vector3.down * ShoulderDown + pinch.right * (ShoulderSide * side);
                }
                return pinch;
            }

            RaycastResult hit = eventData.pointerPressRaycast;
            if (!IsHitOn(hit, dragged)) hit = eventData.pointerCurrentRaycast;

            if (IsHitOn(hit, dragged))
            {
                Camera press = eventData.pressEventCamera;
                Camera screen = IsTouch(eventData)
                    ? MatchingCamera(hit.worldPosition, eventData.position, press, worldCamera)
                    : MatchingCamera(hit.worldPosition, eventData.position, worldCamera, press);
                var started = Begin(eye, RayThrough(eye, hit.worldPosition), dragged, screen);
                if (started != null) started.lastHitDistance = started.plane.GetDistanceToPoint(hit.worldPosition);
                return started;
            }

            // No hit on the object, as with an event made by code (the Editor checks). The screen position then
            // belongs to the world camera.
            if (worldCamera == null)
            {
                Debug.LogError("[MZDragPlane] The pointer has no raycast hit and there is no world camera, so the drag is ignored.");
                return null;
            }
            return Begin(eye, worldCamera.ScreenPointToRay(eventData.position), dragged, worldCamera);
        }

        /// <summary>Starts a drag from a pointer ray. Used by Begin(PointerEventData, ...) and by tests.</summary>
        public static MZDragPlane Begin(Vector3 eye, Ray pointerRay, Transform dragged, Camera screenCamera)
        {
            if (dragged == null) return null;

            // The plane fixed at pointer down: tangent to a sphere around the eye, through the object.
            Vector3 radial = dragged.position - eye;
            Vector3 normal = radial.sqrMagnitude > 1e-6f ? radial.normalized : -pointerRay.direction.normalized;
            var plane = new Plane(normal, dragged.position);

            // Give up if the ray misses, but say so: on device "cannot drag" and "broken" look the same.
            if (!TryProject(plane, pointerRay, out Vector3 grab))
            {
                Debug.LogWarning("[MZDragPlane] The pointer ray at pointer down (" + pointerRay + ") does not hit the drag plane, so the drag is ignored.");
                return null;
            }

            return new MZDragPlane(eye, plane, dragged.position - grab, dragged.position, screenCamera, dragged, 0f);
        }

        /// <summary>Where the object should be for this pointer event. Returns false when the sample is unusable; keep the object still.</summary>
        public bool TryGetPosition(PointerEventData eventData, out Vector3 worldPosition)
        {
            worldPosition = lastPosition;
            if (eventData == null || !TryGetPointerRay(eventData, out Ray ray)) return false;
            return TryGetPosition(ray, out worldPosition);
        }

        /// <summary>Where the object should be for a pointer ray. Returns false when the sample is unusable.</summary>
        public bool TryGetPosition(Ray pointerRay, out Vector3 worldPosition)
        {
            worldPosition = lastPosition;
            if (!TryProject(plane, pointerRay, out Vector3 hit)) return false;

            Vector3 candidate = hit + grabOffset;
            Vector3 step = candidate - lastPosition;
            float maxStep = MaxSpeed * Mathf.Max(Time.deltaTime, 1f / 90f);

            if (step.magnitude > maxStep)
            {
                // Short bursts of bad samples (the frames when a pinch is released) are dropped, and the object stays.
                if (++rejectedFrames <= MaxRejectedFrames) return false;

                // Still this large, so it is a real fast drag: follow at the speed limit.
                candidate = lastPosition + step.normalized * maxStep;
            }
            else
            {
                rejectedFrames = 0;
            }

            lastPosition = candidate;
            worldPosition = candidate;
            return true;
        }

        /// <summary>
        /// The pointer ray for an event: from the eye through the current raycast hit on the dragged object, or from
        /// the screen camera through the screen position. Returns false when neither can be used.
        /// </summary>
        public bool TryGetPointerRay(PointerEventData eventData, out Ray ray)
        {
            ray = default;
            if (eventData == null) return false;
            // A pinch drag never uses screen positions (see the class summary).
            if (spatial)
            {
                if (!TryGetOwn(false, out Vector3 sp)) return false;
                ray = RayThrough(eye, sp);
                return true;
            }
            RaycastResult hit = eventData.pointerCurrentRaycast;
            if (IsHitOn(hit, dragged) && HitMatchesScreen(hit, eventData.position))
            {
                HitSamples++;
                lastHitDistance = plane.GetDistanceToPoint(hit.worldPosition);
                ray = RayThrough(eye, hit.worldPosition);
                return true;
            }
            if (screenCamera != null)
            {
                ScreenSamples++;
                ray = screenCamera.ScreenPointToRay(eventData.position);
                if (screenCamera.orthographic && TryPointAtDistance(ray, lastHitDistance, out Vector3 p)) ray = RayThrough(eye, p);
                return true;
            }
            return false;
        }

        /// <summary>
        /// True when a hit on the dragged object agrees with the pointer's screen position. When it does not agree with
        /// the screen camera but agrees with the camera of the raycaster that made the hit, the window has moved to
        /// another canvas, and that camera becomes the screen camera. A hit that agrees with neither is rejected.
        /// </summary>
        bool HitMatchesScreen(RaycastResult hit, Vector2 screenPoint)
        {
            if (screenCamera == null || Matches(screenCamera, hit.worldPosition, screenPoint)) return true;
            Camera own = hit.module != null ? hit.module.eventCamera : null;
            if (own == null || own == screenCamera || !Matches(own, hit.worldPosition, screenPoint)) return false;
            screenCamera = own;
            CameraSwitches++;
            return true;
        }

        /// <summary>True for a touch pointer. PolySpatial delivers a Vision Pro pinch to uGUI as a touch.</summary>
        public static bool IsTouch(PointerEventData eventData) =>
            eventData is ExtendedPointerEventData x && x.pointerType == UIPointerType.Touch;

        /// <summary>The point on a ray (taken as a full line) whose signed distance from the drag plane is the given one.</summary>
        bool TryPointAtDistance(Ray line, float distance, out Vector3 point)
        {
            point = Vector3.zero;
            float along = Vector3.Dot(plane.normal, line.direction.normalized);
            if (Mathf.Abs(along) < 1e-4f) return false;
            point = line.origin + line.direction.normalized * ((distance - plane.GetDistanceToPoint(line.origin)) / along);
            return true;
        }

        /// <summary>The pointer hit on the drag plane for a pointer ray, without the grab offset.</summary>
        public bool TryGetPointer(Ray pointerRay, out Vector3 point) => TryProject(plane, pointerRay, out point);

        /// <summary>The ray from the eye through a world point.</summary>
        public static Ray RayThrough(Vector3 eye, Vector3 worldPoint)
        {
            Vector3 d = worldPoint - eye;
            return new Ray(eye, d.sqrMagnitude > 1e-12f ? d.normalized : Vector3.forward);
        }

        /// <summary>True when a raycast result is a hit on the object or one of its children.</summary>
        public static bool IsHitOn(RaycastResult hit, Transform target) =>
            target != null && hit.isValid && hit.gameObject.transform.IsChildOf(target);

        /// <summary>The first camera that puts a world point at a screen position (within ScreenMatchPixels), or null.</summary>
        public static Camera MatchingCamera(Vector3 worldPoint, Vector2 screenPoint, params Camera[] cameras)
        {
            if (cameras == null) return null;
            foreach (var c in cameras)
                if (c != null && Matches(c, worldPoint, screenPoint)) return c;
            return null;
        }

        static bool Matches(Camera cam, Vector3 worldPoint, Vector2 screenPoint)
        {
            Vector3 p = cam.WorldToScreenPoint(worldPoint);
            if (p.z <= 0f) return false;
            return ((Vector2)p - screenPoint).sqrMagnitude <= ScreenMatchPixels * ScreenMatchPixels;
        }

        static bool TryProject(Plane plane, Ray ray, out Vector3 point)
        {
            point = Vector3.zero;
            Vector3 dir = ray.direction.normalized;

            if (Mathf.Abs(Vector3.Dot(dir, plane.normal)) < MinNormalDot) return false;
            if (!plane.Raycast(ray, out float enter) || enter <= 0f) return false;

            point = ray.GetPoint(enter);
            return true;
        }
    }
}
