using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MultiZone.View
{
    /// <summary>
    /// The gesture layer: a large, nearly clear surface behind everything in the room. A pinch held on it (a held
    /// mouse press in the Editor) grows a ring at the hand; when the ring is full, the gesture menu opens there. A
    /// short pinch on it closes the menu. Zones and windows are nearer to the eye, so a pinch on them never reaches it.
    /// </summary>
    public sealed class MZSpaceAir : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler, IInitializePotentialDragHandler
    {
        /// <summary>How long the pinch is held before the menu opens, in seconds.</summary>
        public const float HoldTime = 0.45f;
        /// <summary>How far the hand may move during the hold, in meters, before the hold is dropped.</summary>
        public const float HoldSlop = 0.04f;
        /// <summary>The surface: 9 x 5 m, 3.2 m from the eye.</summary>
        public const float Width = 9000f, Height = 5000f, Distance = 3.2f;

        MZSpaceWorld world;
        RectTransform ring;
        bool pressed;
        float pressTime;
        Vector3 pressWorld;
        Ray pressRay;
        int pointerId;

        /// <summary>True while a pinch is held on empty space and the ring grows.</summary>
        public bool Holding => pressed;

        public static MZSpaceAir Create(MZSpaceWorld world)
        {
            var c = MZSpaceZone.NewCanvas(world, "Gesture layer", world.Eye + Vector3.forward * Distance, new Vector2(Width, Height));
            var img = c.gameObject.AddComponent<Image>();
            img.sprite = MZTheme.Current.roundedRect;
            img.color = new Color(1f, 1f, 1f, 0.01f);
            img.raycastTarget = true;
            var air = c.gameObject.AddComponent<MZSpaceAir>();
            air.world = world;
            return air;
        }

        public void OnInitializePotentialDrag(PointerEventData e)
        {
            if (e != null) e.useDragThreshold = false;
        }

        public void OnPointerDown(PointerEventData e)
        {
            if (e == null || e.button != PointerEventData.InputButton.Left) return;
            // Only the mouse uses the gesture layer. On the headset the hand gesture opens the menu, and a pinch that
            // just misses a menu button must not close the menu.
            if (MZDragPlane.IsTouch(e)) return;
            if (world.Menu != null && world.Menu.IsOpen) { world.Menu.Close(); return; }
            pressed = true;
            pointerId = e.pointerId;
            pressTime = Time.unscaledTime;
            pressWorld = e.pointerPressRaycast.worldPosition;
            pressRay = new Ray(world.Eye, (pressWorld - world.Eye).normalized);
            ShowRing();
        }

        public void OnDrag(PointerEventData e)
        {
            if (!pressed || e == null || e.pointerId != pointerId) return;
            var h = e.pointerCurrentRaycast;
            if (!h.isValid) return;
            // Compare where the two rays point at arm's length, so the slop is the same at any depth.
            Vector3 dir = (h.worldPosition - world.Eye).normalized;
            if (Vector3.Distance(pressRay.direction * 0.6f, dir * 0.6f) > HoldSlop) Cancel();
        }

        public void OnPointerUp(PointerEventData e)
        {
            if (e != null && e.pointerId != pointerId) return;
            Cancel();
        }

        void Cancel()
        {
            pressed = false;
            if (ring != null) MZUI.Kill(ring.gameObject);
            ring = null;
        }

        /// <summary>The point the menu opens at: on the pinch ray, at arm's length (0.75 m).</summary>
        public Vector3 MenuPoint(Ray r) => r.origin + r.direction * 0.75f;

        void ShowRing()
        {
            if (ring != null) MZUI.Kill(ring.gameObject);
            var c = MZSpaceZone.NewCanvas(world, "Hold ring", MenuPoint(pressRay), new Vector2(120f, 120f));
            var img = MZUI.Circle(c.transform, "Ring", MZTheme.WithAlpha(MZTheme.Current.team, 0.35f));
            MZUI.PlaceCenter(img.rectTransform, 60f, 60f, 120f, 120f);
            img.raycastTarget = false;
            img.rectTransform.localScale = Vector3.one * 0.2f;
            ring = (RectTransform)c.transform;
        }

        Image surface;

        void Update()
        {
            // Once hands have been seen (on the headset), the layer is not a target at all, so looking at empty space and
            // pinching reaches nothing. In the Editor without a headset no hand is ever seen, so the mouse keeps it.
            if (surface == null) surface = GetComponent<Image>();
            bool hands = world != null && world.Hands != null && world.Hands.HandsSeen;
            if (surface != null && surface.raycastTarget == hands) surface.raycastTarget = !hands;
            if (!pressed) return;
            float t = Mathf.Clamp01((Time.unscaledTime - pressTime) / HoldTime);
            if (ring != null && ring.childCount > 0) ring.GetChild(0).localScale = Vector3.one * Mathf.Lerp(0.2f, 1f, t);
            if (t >= 1f)
            {
                Cancel();
                world.Menu.OpenAt(MenuPoint(pressRay));
            }
        }

        /// <summary>For tests: a held pinch along a ray, as if the hand held it for HoldTime.</summary>
        public void HoldAt(Ray r)
        {
            pressRay = r;
            world.Menu.OpenAt(MenuPoint(r));
        }
    }
}
