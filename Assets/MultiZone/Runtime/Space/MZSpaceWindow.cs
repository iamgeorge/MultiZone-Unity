using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MultiZone.View
{
    /// <summary>
    /// A work app's window in the room, as in DuoZone. It floats where it is put, with a bar under it (pinch the bar
    /// or the window to move it, as on visionOS) and a knob at its lower right (drag it to resize). While it is
    /// dragged, the cell under its center lights up when the zone under it accepts it. Dropped there, it snaps into
    /// the cell, takes the cell's size, and follows the zone when the zone moves. Dropped in empty space, it leaves its
    /// zone, stays where it is, and gets back its floating size. The label at its bottom says who can see it.
    /// </summary>
    public sealed class MZSpaceWindow : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler, IInitializePotentialDragHandler
    {
        /// <summary>The size of a floating window, in millimeters.</summary>
        public static readonly Vector2 FloatSize = new Vector2(420f, 270f);
        /// <summary>The smallest and largest size a floating window can be resized to, in millimeters.</summary>
        public static readonly Vector2 MinFloat = new Vector2(240f, 150f), MaxFloat = new Vector2(1400f, 900f);
        public const float Border = 6f, LabelH = 30f, CloseSize = 30f, DragScale = 1.03f;
        /// <summary>The bar under a floating window (move) and the knob at its lower right (resize), in millimeters.</summary>
        public const float BarW = 140f, BarH = 12f, BarHit = 40f, BarGap = 10f, Knob = 34f;
        /// <summary>
        /// Draw order. On the headset PolySpatial orders uGUI by canvas sortingOrder, not by distance, so windows
        /// always draw over zones (order 0). The order never changes during a drag, because a change makes PolySpatial
        /// sort every canvas again.
        /// </summary>
        public const int SortOrder = 10;
        /// <summary>How long a dropped window takes to slide into its cell, in seconds.</summary>
        public const float SnapTime = 0.1f;

        MZSpaceWorld world;
        public string AppId { get; private set; }
        public RectTransform Rect => (RectTransform)transform;
        public Vector2 Size { get; private set; }
        public bool IsDragging { get; private set; }
        public MZSpaceZone HoverZone { get; private set; }
        public int HoverCell { get; private set; } = -1;
        public Button CloseButton { get; private set; }

        /// <summary>The size the window has while it floats; it comes back when the window leaves a zone.</summary>
        public Vector2 FloatingSize { get; private set; } = FloatSize;
        public MZSpaceHandle MoveBar { get; private set; }
        public MZSpaceHandle ResizeKnob { get; private set; }
        public bool InZone => world != null && world.State.ZoneOf(AppId) != null;

        /// <summary>The zone and cell the window was last put into, or null and -1 while it floats.</summary>
        public string SnappedZone { get; private set; }
        public int SnappedCell { get; private set; } = -1;

        /// <summary>True when the viewer owns the window. Only the owner can move it, take it out, or close it.</summary>
        public bool Owned
        {
            get
            {
                var app = world != null ? world.State.App(AppId) : null;
                return app == null || app.owner == world.Viewer;
            }
        }

        Image shot;
        RectTransform label;
        MZDragPlane resizePlane;
        Vector3 resizeTopLeft;
        string labelText;
        MZDragPlane dragPlane;
        int pointerId = int.MinValue;
        float dragDepth;

        public static MZSpaceWindow Create(MZSpaceWorld world, string appId, Vector3 center)
        {
            var c = MZSpaceZone.NewCanvas(world, "Window " + appId, center, FloatSize);
            c.sortingOrder = SortOrder;
            var w = c.gameObject.AddComponent<MZSpaceWindow>();
            w.world = world;
            w.AppId = appId;
            w.Size = FloatSize;
            w.Build();
            w.Refresh();
            if (Application.isPlaying)
            {
                c.transform.localScale = Vector3.one * MZWorld.CanvasScale * 0.9f;
                MZTween.Scale(c.transform, Vector3.one * MZWorld.CanvasScale, 0.1f);
            }
            return w;
        }

        Image card, shadow;
        RectTransform close, barRect, knobRect;

        /// <summary>
        /// Builds the window once. A size change only moves and resizes these objects (Layout). On Vision Pro the
        /// pinch belongs to the graphic it started on, so the card must never be destroyed while it is held, or the
        /// hand loses the window. (Part 2's windows follow the same rule.)
        /// </summary>
        void Build()
        {
            var app = world.State.App(AppId);
            MZUI.Clear(transform);
            shadow = null;
            card = MZUI.Rounded(transform, "Card", Color.white, 14f);
            card.raycastTarget = true;   // the drag target
            var img = MZUI.Node("Screenshot", card.transform).gameObject.AddComponent<Image>();
            img.sprite = app != null ? MZPanelView.ShotTexture(app.shot) : null;
            img.preserveAspect = true;
            img.raycastTarget = false;
            shot = img;
            var c = MZUI.Circle(transform, "Close", new Color(0.12f, 0.14f, 0.17f, 0.75f));
            var x = MZUI.Label(c.transform, "X", "x", 18f, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, false);
            MZUI.Stretch(x.rectTransform, 0f, -2f, 0f, 2f);
            CloseButton = MZUI.AddButton(c, () => world.CloseWindow(AppId));
            close = c.rectTransform;
            // Someone else's window cannot be closed here; it goes away when they stop sharing it.
            if (!Owned) c.gameObject.SetActive(false);

            // The bar under the window: a pinch on it reaches this window's own drag handlers.
            var barHit = MZUI.Rounded(transform, "Move bar", new Color(1f, 1f, 1f, 0.01f), BarHit * 0.5f);
            barHit.raycastTarget = true;
            var barPill = MZUI.Rounded(barHit.transform, "Bar", new Color(1f, 1f, 1f, 0.9f), BarH * 0.5f);
            barPill.raycastTarget = false;
            barRect = barHit.rectTransform;

            // The knob at the lower right: drag it to resize the window.
            var knob = MZUI.Circle(transform, "Resize knob", new Color(1f, 1f, 1f, 0.95f));
            knob.raycastTarget = true;
            var dot = MZUI.Circle(knob.transform, "Dot", MZTheme.Current.slate);
            dot.raycastTarget = false;
            ResizeKnob = knob.gameObject.AddComponent<MZSpaceHandle>();
            ResizeKnob.down = BeginResize;
            ResizeKnob.drag = e => { if (resizePlane != null && !resizePlane.IsSpatial && resizePlane.TryGetPosition(e, out Vector3 p)) ResizeAt(p); };
            ResizeKnob.up = e => resizePlane = null;
            knobRect = knob.rectTransform;
            Layout();
            labelText = null;
            Refresh();
        }

        const float ShadowBlur = 14f, ShadowDrop = 6f;

        /// <summary>
        /// Sizes the existing objects for Size and makes nothing new, because on Vision Pro every object made or
        /// destroyed is sent to the headset, and a divider drag resizes windows on every frame.
        /// </summary>
        void Layout()
        {
            float w = Size.x, h = Size.y;
            Rect.sizeDelta = Size;
            if (shadow == null)
            {
                shadow = MZUI.Shadow(transform, w * 0.5f, h * 0.5f, w, h, ShadowBlur, ShadowDrop, 0.24f);
                shadow.raycastTarget = false;
                shadow.transform.SetAsFirstSibling();
            }
            MZUI.PlaceCenter(shadow.rectTransform, w * 0.5f, h * 0.5f + ShadowDrop, w + 2f * ShadowBlur, h + 2f * ShadowBlur);
            MZUI.Place(card.rectTransform, 0f, 0f, w, h);
            MZUI.Place(shot.rectTransform, Border, Border, w - 2f * Border, h - 2f * Border);
            MZUI.PlaceCenter(close, w - 4f, 4f, CloseSize, CloseSize);
            PlaceLabel();
            if (barRect != null)
            {
                MZUI.PlaceCenter(barRect, w * 0.5f, h + BarGap + BarHit * 0.5f, BarW + 40f, BarHit);
                MZUI.PlaceCenter((RectTransform)barRect.GetChild(0), (BarW + 40f) * 0.5f, BarHit * 0.5f, BarW, BarH);
                MZUI.PlaceCenter(knobRect, w - 4f, h - 4f, Knob, Knob);
                MZUI.PlaceCenter((RectTransform)knobRect.GetChild(0), Knob * 0.5f, Knob * 0.5f, Knob * 0.4f, Knob * 0.4f);
                // In a zone the cell sets the size and the zone has its own bar, so the window shows neither.
                bool floating = !InZone;
                if (barRect.gameObject.activeSelf != floating) barRect.gameObject.SetActive(floating);
                if (knobRect.gameObject.activeSelf != floating) knobRect.gameObject.SetActive(floating);
            }
        }

        /// <summary>The audience label sits inside the window's lower left corner.</summary>
        void PlaceLabel()
        {
            if (label == null) return;
            label.anchorMin = label.anchorMax = label.pivot = new Vector2(0f, 1f);
            label.anchoredPosition3D = new Vector3(14f, -(Size.y - LabelH - 10f), 0f);
        }

        /// <summary>
        /// The label at the bottom says who can see the window: "Private" while only Alice can, and otherwise
        /// "Shared with Bob", "Shared with Bob and Carol", or "Shared with everyone".
        /// </summary>
        public void Refresh()
        {
            var s = world.State;
            var zone = s.ZoneOf(AppId);
            var app = s.App(AppId);
            bool owned = Owned;
            // The viewer's own window says who can see it; someone else's says whose it is.
            string text = owned ? MZSpaceWorld.SharedText(s, world.Viewer, zone) : "From " + s.UserName(app.owner);
            if (text == labelText && label != null) return;
            labelText = text;
            if (label != null) MZUI.Kill(label.gameObject);
            var theme = MZTheme.Current;
            Color fill = !owned ? theme.UserColor(app.owner) : zone == null ? theme.slate : MZZoneView.SimpleZoneColor(zone, theme);
            label = MZUI.Chip(transform, "Audience", text, LabelH, fill, Color.white, 14f);
            PlaceLabel();
            Layout();
        }

        /// <summary>The audience label's text. Tests read it.</summary>
        public string Audience => labelText;

        void Resize(Vector2 size)
        {
            if (size == Size) return;
            Size = size;
            Layout();
        }

        // ------------------------------------------------------------------ placing

        /// <summary>Puts the window in a zone's cell: the cell's size, 10 mm in front of the glass, turned like the zone.</summary>
        public void SnapTo(MZSpaceZone zone, int cell, bool animate)
        {
            if (zone == null) return;
            SnappedZone = zone.ZoneId;
            SnappedCell = cell;
            var r = zone.CellRect(cell);
            Resize(new Vector2(Mathf.Max(60f, r.width - 8f), Mathf.Max(45f, r.height - 8f)));
            Vector3 p = zone.CellCenterWorld(cell);
            if (animate && Application.isPlaying)
            {
                var root = transform.parent;
                MZTween.LocalPosition(transform, root != null ? root.InverseTransformPoint(p) : p, SnapTime);
                MZTween.LocalRotation(transform, root != null ? Quaternion.Inverse(root.rotation) * zone.transform.rotation : zone.transform.rotation, SnapTime);
                MZTween.Scale(transform, Vector3.one * MZWorld.CanvasScale, SnapTime);
            }
            else
            {
                MZTween.Kill(transform);
                transform.SetPositionAndRotation(p, zone.transform.rotation);
                transform.localScale = Vector3.one * MZWorld.CanvasScale;
            }
        }

        /// <summary>Puts the window at a point in the room at its floating size, facing the viewer.</summary>
        public void Float(Vector3 center)
        {
            SnappedZone = null;
            SnappedCell = -1;
            Resize(FloatingSize);
            MZTween.Kill(transform);
            transform.SetPositionAndRotation(center, world.Facing(center));
            transform.localScale = Vector3.one * MZWorld.CanvasScale;
        }

        // ------------------------------------------------------------------ dragging (DuoZone's PanelDraggable)

        public void OnInitializePotentialDrag(PointerEventData e)
        {
            if (e != null && MZDragPlane.IsTouch(e)) e.useDragThreshold = false;
        }

        public void OnPointerDown(PointerEventData e)
        {
            if (e == null || e.button != PointerEventData.InputButton.Left) return;
            // A second hand never takes over a drag that is running.
            if (dragPlane != null && pointerId != int.MinValue && e.pointerId != pointerId) return;
            if (!Owned)
            {
                var app = world.State.App(AppId);
                world.Toast("Only " + world.State.UserName(app.owner) + " can move this window.");
                return;
            }
            if (world.Menu != null && world.Menu.IsOpen) world.Menu.Close();
            pointerId = e.pointerId;
            dragPlane = MZDragPlane.Begin(e, transform, world.Eye, world.Camera, allowDepth: true);
        }

        public void OnDrag(PointerEventData e)
        {
            if (e == null || e.pointerId != pointerId || dragPlane == null) return;
            // A Vision Pro pinch moves the window from Update instead (see MZDragPlane).
            if (dragPlane.IsSpatial) return;
            if (!IsDragging) Lift();
            if (dragPlane.TryGetPosition(e, out Vector3 p)) MoveTo(p);
        }

        public void OnPointerUp(PointerEventData e)
        {
            if (e != null && e.pointerId != pointerId) return;
            EndPress();
        }

        void EndPress()
        {
            pointerId = int.MinValue;
            dragPlane = null;
            if (IsDragging) Drop();
        }

        /// <summary>How far a pinch must move, in meters, before the window lifts, so a plain pinch does not lift it.</summary>
        public const float PinchLiftDistance = 0.005f;

        void Update()
        {
            if (resizePlane != null && resizePlane.IsSpatial)
            {
                if (resizePlane.TryPoll(out Vector3 k)) ResizeAt(k);
                else if (resizePlane.PinchEnded) resizePlane = null;
            }
            if (dragPlane == null) return;
            if (!dragPlane.IsSpatial)
            {
                // The mouse wheel during a mouse drag pushes the window away or pulls it closer.
                float f = MZDragPlane.MouseWheelFactor();
                if (IsDragging && f != 1f)
                {
                    dragDepth = Mathf.Clamp(dragDepth * f, MZDragPlane.MinDepth, MZDragPlane.MaxDepth);
                    MoveTo(transform.position);
                }
                return;
            }
            if (!dragPlane.TryPoll(out Vector3 p))
            {
                // The pinch ended, even if no pointer up reached the window: drop it now.
                if (dragPlane.PinchEnded) EndPress();
                return;
            }
            if (!IsDragging)
            {
                if (dragPlane.HandTravel < PinchLiftDistance) return;
                Lift();
            }
            MoveTo3D(p);
        }

        /// <summary>
        /// Moves the window to a point in the room for a pinch drag, which also sets its distance, and lights the cell
        /// under its center. Dropped in a cell, it still goes to the zone's depth.
        /// </summary>
        public void MoveTo3D(Vector3 point)
        {
            Vector3 eye = world.Eye;
            transform.position = point;
            transform.rotation = world.Facing(point);
            dragDepth = Vector3.Distance(eye, point);
            UpdateHover(MZDragPlane.RayThrough(eye, point));
        }

        void Lift()
        {
            IsDragging = true;
            dragDepth = Mathf.Max(0.3f, Vector3.Distance(world.Eye, transform.position) - 0.03f);
            transform.localScale = Vector3.one * MZWorld.CanvasScale * DragScale;
        }

        /// <summary>
        /// Moves the dragged window under the hand at one distance from the eye, so it neither grows nor shrinks
        /// while it moves, and lights the cell under its center.
        /// </summary>
        public void MoveTo(Vector3 planePoint)
        {
            Vector3 eye = world.Eye;
            Vector3 dir = (planePoint - eye).normalized;
            Vector3 p = eye + dir * dragDepth;
            transform.position = p;
            transform.rotation = world.Facing(p);
            UpdateHover(new Ray(eye, dir));
        }

        /// <summary>
        /// The target is the cell under the window's center in the nearest zone the ray meets. When that cell is
        /// taken, the free cell nearest to it lights up instead. A zone that refuses the window lights nothing.
        /// </summary>
        void UpdateHover(Ray ray)
        {
            MZSpaceZone near = null;
            Vector3 nearPoint = default;
            float nearD = float.MaxValue;
            foreach (var z in world.Zones)
                if (z != null && z.Hit(ray, out Vector3 point, out float d) && d < nearD) { near = z; nearPoint = point; nearD = d; }
            int cell = -1;
            if (near != null)
            {
                cell = near.CellAtWorld(nearPoint);
                if (cell >= 0)
                {
                    var r = world.State.CheckMove(world.Viewer, AppId, near.ZoneId, cell);
                    if (r == MoveResult.CellTaken) cell = near.NearestFreeCell(nearPoint, AppId);
                    else if (r != MoveResult.Ok && r != MoveResult.NoChange) cell = -1;
                }
            }
            var best = cell >= 0 ? near : null;
            if (HoverZone != null && HoverZone != best) HoverZone.SetHighlight(-1);
            HoverZone = best;
            HoverCell = cell;
            if (best != null) best.SetHighlight(cell);
        }

        void Drop()
        {
            IsDragging = false;
            var zone = HoverZone;
            int cell = HoverCell;
            if (zone != null) zone.SetHighlight(-1);
            HoverZone = null;
            HoverCell = -1;
            var s = world.State;
            if (zone != null && cell >= 0)
            {
                var r = s.TryMove(world.Viewer, AppId, zone.ZoneId, cell);
                if (r == MoveResult.Ok || r == MoveResult.NoChange)
                {
                    SnapTo(zone, cell, true);
                    Refresh();
                    return;
                }
            }
            // Dropped in empty space: the window leaves its zone, stays where it is, and takes its floating size.
            if (s.ZoneOf(AppId) != null) s.Release(world.Viewer, AppId);
            SnappedZone = null;
            SnappedCell = -1;
            transform.localScale = Vector3.one * MZWorld.CanvasScale;
            Resize(FloatingSize);
            Refresh();
            Layout();
        }

        // ------------------------------------------------------------------ resizing a floating window

        void BeginResize(PointerEventData e)
        {
            if (InZone) return;
            if (world.Menu != null && world.Menu.IsOpen) world.Menu.Close();
            resizeTopLeft = transform.TransformPoint(new Vector3(-Size.x * 0.5f, Size.y * 0.5f, 0f));
            resizePlane = MZDragPlane.Begin(e, knobRect, world.Eye, world.Camera, allowDepth: false);
        }

        /// <summary>Resizes the window so its lower right corner is at a world point, keeping its top left corner where it is.</summary>
        public void ResizeAt(Vector3 knobPoint)
        {
            Vector3 local = transform.InverseTransformPoint(knobPoint);
            Vector3 tl = transform.InverseTransformPoint(resizeTopLeft);
            var size = new Vector2(Mathf.Clamp(local.x - tl.x + 4f, MinFloat.x, MaxFloat.x), Mathf.Clamp(tl.y - local.y + 4f, MinFloat.y, MaxFloat.y));
            if (size == Size) return;
            Vector3 tlWorld = resizeTopLeft;
            Resize(size);
            FloatingSize = size;
            float sc = transform.lossyScale.x;
            transform.position = tlWorld + transform.right * (size.x * 0.5f * sc) - transform.up * (size.y * 0.5f * sc);
        }

        /// <summary>A window that goes away in the middle of a drag turns off the cell it lit.</summary>
        void OnDisable()
        {
            if (HoverZone != null) HoverZone.SetHighlight(-1);
            HoverZone = null;
            HoverCell = -1;
            IsDragging = false;
            dragPlane = null;
            resizePlane = null;
            pointerId = int.MinValue;
        }

        /// <summary>For tests: drags the window to a world point and drops it there.</summary>
        public void DragTo(Vector3 point)
        {
            Lift();
            dragDepth = Vector3.Distance(world.Eye, point);
            MoveTo(point);
            Drop();
        }
    }
}
