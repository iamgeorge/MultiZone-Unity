using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MultiZone.View
{
    /// <summary>
    /// A zone floating in the room, as in DuoZone: a translucent container with the cells of its template. The bar
    /// under it moves it with its windows, and it keeps facing the viewer while it moves (DuoZone's LookAtCamera).
    /// The knob at its lower right resizes it, and its cells and windows follow. MultiZone adds the title strip: the
    /// zone's name, who manages it, the faces of everyone who can see it, and for the manager a "..." button that
    /// opens the settings (who can see it, its template, and who manages it).
    /// </summary>
    public sealed class MZSpaceZone : MonoBehaviour
    {
        public const float TitleH = 64f, Pad = 14f, Gap = 10f, Radius = 26f;
        public const float MinW = 360f, MinH = 280f, MaxW = 2200f, MaxH = 1500f;
        public const float BarW = 220f, BarH = 14f, BarHit = 44f, Knob = 36f;
        /// <summary>How far in front of the zone's glass a snapped window sits, in millimeters (DuoZone: 10 mm).</summary>
        public const float WindowLift = 10f;

        /// <summary>Divider handles: the thickness of the hit area, the grip's size, and how far in front of the windows they sit (mm).</summary>
        public const float DividerHit = 44f, GripLong = 72f, GripThick = 8f, DividerLift = WindowLift + 4f;
        /// <summary>A divider handle stays this far from the ends of its stretch of line, clear of the windows' corners and close buttons (mm).</summary>
        public const float HandleClear = 42f;

        MZSpaceWorld world;
        public string ZoneId { get; private set; }
        public RectTransform Rect => (RectTransform)transform;
        public Vector2 Size { get; private set; }
        public RectTransform SettingsCard { get; private set; }
        public Button SettingsButton { get; private set; }
        public MZSpaceHandle MoveBar { get; private set; }
        public MZSpaceHandle ResizeKnob { get; private set; }
        public int HighlightedCell { get; private set; } = -1;

        /// <summary>Where the dividers between cells sit (see MZTemplates.CellRects(t, split)). It resets when the template changes.</summary>
        public Vector2 Split { get; private set; } = MZTemplates.DefaultSplit;

        /// <summary>The handles on the lines between cells, in the order of MZTemplates.Dividers.</summary>
        public IReadOnlyList<MZSpaceHandle> DividerHandles => dividerHandles;

        RectTransform frame, title, cellLayer, dividerLayer;
        Rect[] cells = new Rect[0];
        MZDivider[] dividers = new MZDivider[0];
        readonly List<Image> cellImages = new List<Image>();
        readonly List<Image> highlights = new List<Image>();
        readonly List<MZSpaceHandle> dividerHandles = new List<MZSpaceHandle>();
        string titleSig, layoutSig, structureSig;
        bool built;
        MZTemplate builtTemplate;

        enum Grab { None, Move, Resize, Divider }
        Grab grab;

        /// <summary>True while the zone is being moved, resized, or split.</summary>
        public bool IsGrabbed => grab != Grab.None;
        int grabDivider = -1;
        MZDragPlane dragPlane;
        Vector3 resizeTopLeft;

        /// <summary>A world-space canvas for the spatial system, centered at a point and facing the viewer.</summary>
        public static Canvas NewCanvas(MZSpaceWorld world, string name, Vector3 center, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = MZUI.UILayer;
            var rt = (RectTransform)go.transform;
            rt.SetParent(world.Root, false);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = world.Camera;
            go.AddComponent<GraphicRaycaster>();
            go.AddComponent<CanvasGroup>();
            rt.sizeDelta = size;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.position = center;
            rt.localScale = Vector3.one * MZWorld.CanvasScale;
            rt.rotation = world.Facing(center);
            return canvas;
        }

        /// <summary>The default size of a new zone, in millimeters, by template.</summary>
        public static Vector2 DefaultSize(MZTemplate t) =>
            t == MZTemplate.T1x1 ? new Vector2(560f, 440f) : new Vector2(900f, 680f);

        public static MZSpaceZone Create(MZSpaceWorld world, string zoneId, Vector3 center)
        {
            var zone = world.State.Zone(zoneId);
            var size = DefaultSize(zone != null ? zone.template : MZTemplate.T2x2);
            var c = NewCanvas(world, "Zone " + zoneId, center, size);
            var v = c.gameObject.AddComponent<MZSpaceZone>();
            v.world = world;
            v.ZoneId = zoneId;
            v.Size = size;
            v.BuildFrame();
            v.Refresh();
            if (Application.isPlaying)
            {
                c.transform.localScale = Vector3.one * MZWorld.CanvasScale * 0.92f;
                MZTween.Scale(c.transform, Vector3.one * MZWorld.CanvasScale, 0.1f);
            }
            return v;
        }

        // ------------------------------------------------------------------ geometry

        /// <summary>The cell rects inside the grid, in millimeters from the grid's top left, with a gap between cells.</summary>
        static Rect[] ComputeCells(MZTemplate t, Vector2 split, float gw, float gh)
        {
            var norm = t.CellRects(split);
            var rects = new Rect[norm.Length];
            for (int i = 0; i < norm.Length; i++)
            {
                var r = norm[i];
                float x0 = r.x * gw + (r.x > 0.001f ? Gap * 0.5f : 0f), y0 = r.y * gh + (r.y > 0.001f ? Gap * 0.5f : 0f);
                float x1 = r.xMax * gw - (r.xMax < 0.999f ? Gap * 0.5f : 0f), y1 = r.yMax * gh - (r.yMax < 0.999f ? Gap * 0.5f : 0f);
                rects[i] = new Rect(x0, y0, x1 - x0, y1 - y0);
            }
            return rects;
        }

        Vector2 GridOrigin => new Vector2(-Size.x * 0.5f + Pad, Size.y * 0.5f - TitleH - Pad);
        float GridW => Size.x - 2f * Pad;
        float GridH => Size.y - TitleH - 2f * Pad;
        public int CellCount => cells.Length;
        public Rect CellRect(int i) => i >= 0 && i < cells.Length ? cells[i] : new Rect(0f, 0f, 0f, 0f);

        /// <summary>The world point at a cell's center, WindowLift in front of the glass.</summary>
        public Vector3 CellCenterWorld(int i)
        {
            var r = CellRect(i);
            var o = GridOrigin;
            return transform.TransformPoint(new Vector3(o.x + r.center.x, o.y - r.center.y, -WindowLift));
        }

        /// <summary>The cell under a world point on the zone's plane, or -1.</summary>
        public int CellAtWorld(Vector3 p)
        {
            Vector3 local = transform.InverseTransformPoint(p);
            var o = GridOrigin;
            var g = new Vector2(local.x - o.x, o.y - local.y);
            for (int i = 0; i < cells.Length; i++) if (cells[i].Contains(g)) return i;
            return -1;
        }

        /// <summary>
        /// Where a ray from the eye meets the zone's plane, if it does inside the zone. Windows use it while they are
        /// dragged: the cell under the window's center is the target, as in DuoZone.
        /// </summary>
        public bool Hit(Ray ray, out Vector3 point, out float distance)
        {
            point = default;
            var plane = new Plane(transform.forward, transform.position);
            if (!plane.Raycast(ray, out distance) || distance <= 0f) return false;
            point = ray.GetPoint(distance);
            Vector3 local = transform.InverseTransformPoint(point);
            return Mathf.Abs(local.x) <= Size.x * 0.5f && Mathf.Abs(local.y) <= Size.y * 0.5f;
        }

        /// <summary>The free cell nearest a world point that the viewer may drop the window into, or -1.</summary>
        public int NearestFreeCell(Vector3 p, string appId)
        {
            var zone = world.State.Zone(ZoneId);
            if (zone == null) return -1;
            Vector3 local = transform.InverseTransformPoint(p);
            var o = GridOrigin;
            var g = new Vector2(local.x - o.x, o.y - local.y);
            int best = -1;
            float bestD = float.MaxValue;
            for (int i = 0; i < cells.Length; i++)
            {
                if (!zone.IsCellEmpty(i) || world.State.CheckMove(world.Viewer, appId, ZoneId, i) != MoveResult.Ok) continue;
                float d = (cells[i].center - g).sqrMagnitude;
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        public void SetHighlight(int i)
        {
            if (HighlightedCell == i) return;
            HighlightedCell = i;
            for (int k = 0; k < highlights.Count; k++) highlights[k].gameObject.SetActive(k == i);
        }

        // ------------------------------------------------------------------ building

        void BuildFrame()
        {
            frame = MZUI.Stretch(MZUI.Node("Frame", transform));
            title = MZUI.Node("Title", transform);
            cellLayer = MZUI.Node("Cells", transform);
            dividerLayer = MZUI.Node("Dividers", transform);

            // The bar under the zone: drag it to move the zone with its windows.
            var barHit = MZUI.Rounded(transform, "Move bar", new Color(1f, 1f, 1f, 0.01f), BarHit * 0.5f);
            barHit.raycastTarget = true;
            var bar = MZUI.Rounded(barHit.transform, "Bar", new Color(1f, 1f, 1f, 0.85f), BarH * 0.5f);
            bar.raycastTarget = false;
            MoveBar = barHit.gameObject.AddComponent<MZSpaceHandle>();
            MoveBar.down = e => { BeginGrab(e, Grab.Move, -1, transform); if (grab == Grab.Move) grabHandle = MoveBar; };
            MoveBar.drag = DragEvent;
            MoveBar.up = e => EndGrab(MoveBar);

            // The knob at the lower right: drag it to resize the zone.
            var knob = MZUI.Circle(transform, "Resize knob", new Color(1f, 1f, 1f, 0.9f));
            knob.raycastTarget = true;
            var dot = MZUI.Circle(knob.transform, "Dot", MZTheme.Current.slate);
            dot.raycastTarget = false;
            ResizeKnob = knob.gameObject.AddComponent<MZSpaceHandle>();
            ResizeKnob.down = e => BeginGrab(e, Grab.Resize, -1, ResizeKnob.transform);
            ResizeKnob.drag = DragEvent;
            ResizeKnob.up = e => EndGrab(ResizeKnob);
            Layout();
        }

        string LayoutSig(MZZone zone) => zone.template + "|" + Size.x + "|" + Size.y + "|" + zone.kind + "|" + Split.x + "|" + Split.y;

        /// <summary>
        /// Places the frame, cells, dividers, bar, and knob for the zone's size, template, and dividers. It only moves
        /// and sizes existing objects, unless the template or the zone's kind changed. On Vision Pro every object made
        /// or destroyed is sent to the headset, so rebuilding them on every frame of a resize made the zone flicker.
        /// </summary>
        void Layout()
        {
            var zone = world.State.Zone(ZoneId);
            if (zone == null) return;
            string structure = zone.template + "|" + zone.kind;
            if (structure != structureSig)
            {
                if (built && zone.template != builtTemplate) Split = MZTemplates.DefaultSplit;
                built = true;
                builtTemplate = zone.template;
                structureSig = structure;
                BuildStructure(zone);
            }

            Rect.sizeDelta = Size;
            float w = Size.x, h = Size.y, gw = GridW, gh = GridH;
            MZUI.Place(title, 0f, 0f, w, TitleH);
            cells = ComputeCells(zone.template, Split, gw, gh);
            MZUI.Place(cellLayer, Pad, TitleH + Pad, gw, gh);
            MZUI.Place(dividerLayer, Pad, TitleH + Pad, gw, gh);
            for (int i = 0; i < cells.Length && i < cellImages.Count; i++)
            {
                var r = cells[i];
                MZUI.Place(cellImages[i].rectTransform, r.x, r.y, r.width, r.height);
                MZUI.Place(highlights[i].rectTransform, r.x, r.y, r.width, r.height);
            }

            dividers = zone.template.Dividers(Split);
            for (int i = 0; i < dividers.Length && i < dividerHandles.Count; i++)
            {
                var d = dividers[i];
                float along = HandleAlong(i, out float span);
                var hit = (RectTransform)dividerHandles[i].transform;
                // Fit the handle into its free stretch of line, away from the windows' corners.
                float spanMM = span * (d.vertical ? gh : gw);
                float len = Mathf.Clamp(spanMM - 2f * HandleClear, 36f, GripLong + 24f);
                if (d.vertical) MZUI.PlaceCenter(hit, d.pos * gw, along * gh, DividerHit, len);
                else MZUI.PlaceCenter(hit, along * gw, d.pos * gh, len, DividerHit);
                hit.anchoredPosition3D = new Vector3(hit.anchoredPosition.x, hit.anchoredPosition.y, -DividerLift);
                var grip = (RectTransform)hit.GetChild(0);
                float gripLen = Mathf.Min(GripLong, len - 12f);
                if (d.vertical) MZUI.PlaceCenter(grip, DividerHit * 0.5f, len * 0.5f, GripThick, gripLen);
                else MZUI.PlaceCenter(grip, len * 0.5f, DividerHit * 0.5f, gripLen, GripThick);
            }

            var barHit = (RectTransform)MoveBar.transform;
            MZUI.Place(barHit, (w - BarW) * 0.5f - 20f, h + 8f, BarW + 40f, BarHit);
            MZUI.PlaceCenter((RectTransform)barHit.GetChild(0), (BarW + 40f) * 0.5f, BarHit * 0.5f, BarW, BarH);
            var knob = (RectTransform)ResizeKnob.transform;
            MZUI.PlaceCenter(knob, w - 6f, h - 6f, Knob, Knob);
            MZUI.PlaceCenter((RectTransform)knob.GetChild(0), Knob * 0.5f, Knob * 0.5f, Knob * 0.4f, Knob * 0.4f);
            layoutSig = LayoutSig(zone);
        }

        /// <summary>Makes the glass, the cells and their highlights, and the divider handles for the zone's template and kind.</summary>
        void BuildStructure(MZZone zone)
        {
            var theme = MZTheme.Current;
            Color zc = MZZoneView.SimpleZoneColor(zone, theme);
            MZUI.Clear(frame);
            var glass = MZUI.Rounded(frame, "Glass", new Color(1f, 1f, 1f, 0.42f), Radius);
            MZUI.Stretch(glass.rectTransform);
            glass.raycastTarget = false;
            var tint = MZUI.Rounded(frame, "Tint", MZTheme.WithAlpha(zc, 0.10f), Radius);
            MZUI.Stretch(tint.rectTransform);
            tint.raycastTarget = false;
            var edge = MZUI.Outline(frame, "Edge", MZTheme.WithAlpha(zc, 0.9f), Radius);
            MZUI.Stretch(edge.rectTransform);
            edge.raycastTarget = false;

            MZUI.Clear(cellLayer);
            cellImages.Clear();
            highlights.Clear();
            int n = zone.template.CellCount();
            for (int i = 0; i < n; i++)
            {
                var cell = MZUI.Rounded(cellLayer, "Cell " + (i + 1), new Color(1f, 1f, 1f, 0.38f), 14f);
                cell.raycastTarget = false;
                cellImages.Add(cell);
                var hl = MZUI.Rounded(cellLayer, "Highlight " + (i + 1), MZTheme.WithAlpha(zc, 0.30f), 14f);
                hl.raycastTarget = false;
                var hlEdge = MZUI.Outline(hl.transform, "Edge", zc, 14f);
                MZUI.Stretch(hlEdge.rectTransform);
                hlEdge.raycastTarget = false;
                hl.gameObject.SetActive(i == HighlightedCell);
                highlights.Add(hl);
            }

            // A handle on each line between cells: look at it and pinch, then drag to make the cells bigger or smaller.
            MZUI.Clear(dividerLayer);
            dividerHandles.Clear();
            var ds = zone.template.Dividers(Split);
            for (int i = 0; i < ds.Length; i++)
            {
                int index = i;
                var hit = MZUI.Rounded(dividerLayer, "Divider " + (i + 1), new Color(1f, 1f, 1f, 0.01f), DividerHit * 0.5f);
                hit.raycastTarget = true;
                var grip = MZUI.Rounded(hit.transform, "Grip", new Color(1f, 1f, 1f, 0.95f), GripThick * 0.5f);
                grip.raycastTarget = false;
                var handle = hit.gameObject.AddComponent<MZSpaceHandle>();
                handle.down = e => BeginGrab(e, Grab.Divider, index, handle.transform);
                handle.drag = DragEvent;
                handle.up = e => EndGrab(handle);
                dividerHandles.Add(handle);
            }
        }

        /// <summary>
        /// Where along its length a divider's handle sits (0 to 1): the middle of the longest stretch of the line that
        /// no other divider meets, so two handles never sit on the same spot (in a four-cell zone both lines cross at
        /// the middle).
        /// </summary>
        float HandleAlong(int i) => HandleAlong(i, out _);

        float HandleAlong(int i, out float span)
        {
            var d = dividers[i];
            var stops = new List<float> { d.from, d.to };
            for (int k = 0; k < dividers.Length; k++)
            {
                if (k == i || dividers[k].vertical == d.vertical) continue;
                var o = dividers[k];
                // The other line meets this one at o.pos along this one, if this one's position is within the other's length.
                if (d.pos >= o.from - 0.001f && d.pos <= o.to + 0.001f && o.pos > d.from && o.pos < d.to) stops.Add(o.pos);
            }
            stops.Sort();
            float best = 0f, mid = (d.from + d.to) * 0.5f;
            for (int k = 0; k + 1 < stops.Count; k++)
            {
                float len = stops[k + 1] - stops[k];
                if (len > best + 0.001f) { best = len; mid = (stops[k] + stops[k + 1]) * 0.5f; }
            }
            span = best > 0f ? best : d.to - d.from;
            return mid;
        }

        /// <summary>Draws the title strip again when who sees or manages the zone changed, and lays the zone out again when its template, size, or dividers changed.</summary>
        public void Refresh()
        {
            var s = world.State;
            var zone = s.Zone(ZoneId);
            if (zone == null) return;
            if (LayoutSig(zone) != layoutSig || zone.template + "|" + zone.kind != structureSig) { Layout(); world.PlaceWindowsOf(ZoneId); }
            string ts = zone.title + "|" + zone.kind + "|" + string.Join(",", s.AudienceOf(zone)) + "|" + s.ControllerOf(zone);
            if (ts == titleSig) return;
            titleSig = ts;
            BuildTitle(s, zone);
        }

        /// <summary>Places a rect across the top of its parent: inset from the left and right edges, at y from the top.</summary>
        static void TopStretch(RectTransform rt, float left, float right, float y, float h)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.offsetMin = new Vector2(left, -y - h);
            rt.offsetMax = new Vector2(-right, -y);
        }

        /// <summary>Places a rect by its top right corner, measured from the parent's top right corner.</summary>
        static void TopRight(RectTransform rt, float right, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(-right, -y);
            rt.sizeDelta = new Vector2(w, h);
        }

        /// <summary>
        /// The title strip. Its parts are anchored to the strip's left and right edges, so a resize only stretches it
        /// and never builds it again.
        /// </summary>
        void BuildTitle(MZTeamState s, MZZone zone)
        {
            var theme = MZTheme.Current;
            MZUI.Clear(title);
            Color zc = MZZoneView.SimpleZoneColor(zone, theme);
            var strip = MZUI.Rounded(title, "Strip", zc, Radius);
            TopStretch(strip.rectTransform, 0f, 0f, 0f, TitleH);
            strip.raycastTarget = false;

            var people = s.AudienceOf(zone);
            const float av = 34f, step = 28f;
            float rowW = av + (people.Count - 1) * step;
            // The faces sit at the right end: the first one rowW + 18 from the right edge, each next one step further right.
            for (int k = 0; k < people.Count; k++)
            {
                string id = people[k];
                var u = s.User(id);
                float right = 18f + rowW - k * step - av;
                var back = MZUI.Circle(title, "Ring", Color.white);
                TopRight(back.rectTransform, right - 2f, (TitleH - av) * 0.5f - 2f, av + 4f, av + 4f);
                back.raycastTarget = false;
                var a = MZUI.Avatar(title, "Member " + id, u != null ? u.Initial : "?", theme.UserColor(id), av);
                TopRight(a, right, (TitleH - av) * 0.5f, av, av);
            }

            string controller = s.ControllerOf(zone);
            bool manages = controller == world.Viewer;
            float textRight = 18f + rowW + 12f + (manages ? av + 10f : 0f);
            var name = MZUI.Label(title, "Name", zone.title, 22f, Color.white, FontStyles.Bold, TextAlignmentOptions.BottomLeft, false);
            name.overflowMode = TextOverflowModes.Ellipsis;
            TopStretch(name.rectTransform, 22f, textRight, 4f, TitleH * 0.55f);
            // The manager sees who can see the zone ("Private", "Shared with Bob"); anyone else sees who manages it.
            string sub = manages ? MZSpaceWorld.SharedText(s, world.Viewer, zone) : "Managed by " + s.UserName(controller);
            var subLabel = MZUI.Label(title, "Managed by", sub, 14f, MZTheme.WithAlpha(Color.white, 0.88f), FontStyles.Normal, TextAlignmentOptions.TopLeft, false);
            subLabel.overflowMode = TextOverflowModes.Ellipsis;
            TopStretch(subLabel.rectTransform, 22f, textRight, TitleH * 0.55f + 2f, TitleH * 0.4f);

            SettingsButton = null;
            if (manages)
            {
                var g = MZUI.Rounded(title, "Settings", new Color(1f, 1f, 1f, 0.25f), av * 0.5f);
                TopRight(g.rectTransform, 18f + rowW + 10f, (TitleH - av) * 0.5f, av, av);
                var dots = MZUI.Label(g.transform, "Dots", "...", 20f, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, false);
                MZUI.Stretch(dots.rectTransform);
                SettingsButton = MZUI.AddButton(g, ToggleSettings);
            }
            else
            {
                var hit = MZUI.Rounded(title, "Title target", new Color(1f, 1f, 1f, 0.01f), 8f);
                TopStretch(hit.rectTransform, 0f, textRight, 0f, TitleH);
                hit.transform.SetAsFirstSibling();
                MZUI.AddButton(hit, () => world.Toast("Only " + s.UserName(s.ControllerOf(s.Zone(ZoneId))) + " can change this zone."));
            }
            if (SettingsCard != null && !manages) CloseSettings();
        }

        // ------------------------------------------------------------------ move, resize, and dividers (DuoZone's move button and knob)

        MZSpaceHandle grabHandle;

        void BeginGrab(PointerEventData e, Grab kind, int divider, Transform dragged)
        {
            // One grab at a time: a second hand on another handle does not take over.
            if (grab != Grab.None && dragPlane != null) return;
            grabHandle = dragged != null ? dragged.GetComponent<MZSpaceHandle>() : null;
            CloseSettings();
            grab = kind;
            grabDivider = divider;
            if (kind == Grab.Resize) resizeTopLeft = transform.TransformPoint(new Vector3(-Size.x * 0.5f, Size.y * 0.5f, 0f));
            // Moving a zone may also change its distance; the knob and the dividers stay on the zone's plane.
            dragPlane = MZDragPlane.Begin(e, dragged, world.Eye, world.Camera, allowDepth: kind == Grab.Move);
            if (dragPlane == null) grab = Grab.None;
        }

        /// <summary>A mouse drag event. A Vision Pro pinch is read in Update instead (see MZDragPlane).</summary>
        void DragEvent(PointerEventData e)
        {
            if (dragPlane == null || dragPlane.IsSpatial) return;
            if (dragPlane.TryGetPosition(e, out Vector3 p)) ApplyGrab(p);
        }

        void Update()
        {
            if (dragPlane == null) return;
            if (!dragPlane.IsSpatial)
            {
                // The mouse wheel while moving the zone with the mouse pushes it away or pulls it closer.
                float f = MZDragPlane.MouseWheelFactor();
                if (grab == Grab.Move && f != 1f)
                {
                    f = dragPlane.ScaleDepth(f);
                    MoveTo(world.Eye + (transform.position - world.Eye) * f);
                }
                return;
            }
            if (!dragPlane.TryPoll(out Vector3 p))
            {
                // The pinch ended, even if no pointer up reached the handle: end the grab now.
                if (dragPlane.PinchEnded) EndGrab();
                return;
            }
            ApplyGrab(p);
        }

        void ApplyGrab(Vector3 p)
        {
            switch (grab)
            {
                case Grab.Move: MoveTo(p); break;
                case Grab.Resize: ResizeAt(p); break;
                case Grab.Divider: MoveDivider(grabDivider, p); break;
            }
        }

        /// <summary>Ends the grab, but only for the handle that started it.</summary>
        void EndGrab(MZSpaceHandle from)
        {
            if (from != null && grabHandle != null && from != grabHandle) return;
            EndGrab();
        }

        void EndGrab()
        {
            grabHandle = null;
            var was = grab;
            if (was == Grab.Move) world.NoteZoneMoved(ZoneId);
            grab = Grab.None;
            grabDivider = -1;
            dragPlane = null;
            if (was == Grab.Resize || was == Grab.Divider) world.PlaceWindowsOf(ZoneId);
        }

        /// <summary>Moves the zone, turns it toward the viewer, and brings its windows along.</summary>
        public void MoveTo(Vector3 center)
        {
            transform.position = center;
            transform.rotation = world.Facing(center);
            world.PlaceWindowsOf(ZoneId);
        }

        void ResizeAt(Vector3 knobPoint)
        {
            Vector3 local = transform.InverseTransformPoint(knobPoint);
            Vector3 tl = transform.InverseTransformPoint(resizeTopLeft);
            Resize(new Vector2(local.x - tl.x + 6f, tl.y - local.y + 6f));
        }

        /// <summary>Resizes the zone, keeping its top left corner where it is, and lays out its cells and windows again.</summary>
        public void Resize(Vector2 size)
        {
            var tlWorld = transform.TransformPoint(new Vector3(-Size.x * 0.5f, Size.y * 0.5f, 0f));
            var next = new Vector2(Mathf.Clamp(size.x, MinW, MaxW), Mathf.Clamp(size.y, MinH, MaxH));
            if (next == Size) return;
            Size = next;
            float s = transform.lossyScale.x;
            transform.position = tlWorld + transform.right * (Size.x * 0.5f * s) - transform.up * (Size.y * 0.5f * s);
            Layout();
            world.PlaceWindowsOf(ZoneId);
        }

        /// <summary>
        /// Moves divider i so it passes through a world point (the handle's center), and lays out the cells and their
        /// windows again. The divider stays between MinSplit and MaxSplit of the grid.
        /// </summary>
        public void MoveDivider(int i, Vector3 handlePoint)
        {
            if (i < 0 || i >= dividers.Length) return;
            Vector3 local = transform.InverseTransformPoint(handlePoint);
            var o = GridOrigin;
            var split = Split;
            if (dividers[i].vertical) split.x = Mathf.Clamp((local.x - o.x) / GridW, MZTemplates.MinSplit, MZTemplates.MaxSplit);
            else split.y = Mathf.Clamp((o.y - local.y) / GridH, MZTemplates.MinSplit, MZTemplates.MaxSplit);
            SetSplit(split);
        }

        /// <summary>Sets where the dividers sit and lays out the cells and their windows again. Tests call it.</summary>
        public void SetSplit(Vector2 split)
        {
            split = new Vector2(Mathf.Clamp(split.x, MZTemplates.MinSplit, MZTemplates.MaxSplit), Mathf.Clamp(split.y, MZTemplates.MinSplit, MZTemplates.MaxSplit));
            if (split == Split) return;
            Split = split;
            Layout();
            world.PlaceWindowsOf(ZoneId);
        }

        /// <summary>The world point at the center of divider i's handle. Tests use it.</summary>
        public Vector3 DividerHandleWorld(int i) =>
            i >= 0 && i < dividerHandles.Count ? dividerHandles[i].transform.position : transform.position;

        // ------------------------------------------------------------------ settings (MultiZone)

        public const float RowH = 64f, CardPad = 16f, Chip = 40f;

        void ToggleSettings()
        {
            if (SettingsCard != null) CloseSettings();
            else OpenSettings();
        }

        public void CloseSettings()
        {
            if (SettingsCard != null) MZUI.Kill(SettingsCard.gameObject);
            SettingsCard = null;
        }

        /// <summary>
        /// The settings card under the title strip, for the zone's manager. Each choice takes effect at once: a face
        /// in "Share with" adds or removes that person, a layout icon changes the template (DuoZone's six), and a face
        /// in "Manager" hands the zone to that person.
        /// </summary>
        public bool OpenSettings()
        {
            var s = world.State;
            var zone = s.Zone(ZoneId);
            if (zone == null || s.ControllerOf(zone) != world.Viewer) return false;
            CloseSettings();
            var theme = MZTheme.Current;
            float w = 400f, h = CardPad * 2f + 3f * (22f + RowH) + 44f;
            var card = MZUI.Rounded(transform, "Settings card", Color.white, 18f);
            card.raycastTarget = true;
            SettingsCard = MZUI.Place(card.rectTransform, Size.x - w - 12f, TitleH + 8f, w, h);
            MZUI.Overlay(card.gameObject, 40, true);
            float y = CardPad;

            Row(card.transform, "Share with", ref y);
            float x = CardPad;
            foreach (var u in s.Users)
            {
                if (u.id == world.Viewer) continue;
                string uid = u.id;
                Face(card.transform, u, s.CanSee(uid, zone), x, y, () =>
                {
                    var list = s.AudienceOf(s.Zone(ZoneId));
                    if (list.Contains(uid)) list.Remove(uid); else list.Add(uid);
                    Apply(s.SetZoneMembers(world.Viewer, ZoneId, list));
                });
                x += Chip + 14f;
            }
            y += RowH;

            Row(card.transform, "Layout", ref y);
            x = CardPad;
            foreach (var t in MZTemplates.DuoZoneTemplates)
            {
                var tt = t;
                LayoutChoice(card.transform, t, zone.template == t, x, y, () => Apply(s.SetZoneTemplate(world.Viewer, ZoneId, tt)));
                x += 58f;
            }
            y += RowH;

            Row(card.transform, "Manager", ref y);
            x = CardPad;
            foreach (var u in s.Users)
            {
                if (!s.CanSee(u.id, zone)) continue;
                string uid = u.id;
                Face(card.transform, u, s.ControllerOf(zone) == uid, x, y, () => Apply(s.SetZoneController(world.Viewer, ZoneId, uid)));
                x += Chip + 14f;
            }

            var done = MZUI.Rounded(card.transform, "Done", theme.team, 14f);
            MZUI.Place(done.rectTransform, w - CardPad - 96f, h - CardPad - 34f, 96f, 34f);
            var dl = MZUI.Label(done.transform, "Done label", "Done", 16f, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, false);
            MZUI.Stretch(dl.rectTransform);
            MZUI.AddButton(done, CloseSettings);
            return true;
        }

        void Apply(MZZoneEdit r)
        {
            var s = world.State;
            var zone = s.Zone(ZoneId);
            string msg = s.ZoneEditMessage(r, zone);
            if (msg != null) world.Toast(msg);
            Refresh();
            bool still = zone != null && s.ControllerOf(zone) == world.Viewer;
            CloseSettings();
            if (still) OpenSettings();
        }

        static void Row(Transform parent, string text, ref float y)
        {
            var l = MZUI.Label(parent, "Row title", text, 14f, MZTheme.Current.slate, FontStyles.Bold, TextAlignmentOptions.TopLeft, false);
            MZUI.Place(l.rectTransform, CardPad, y, 360f, 20f);
            y += 22f;
        }

        static void Face(Transform parent, MZUser u, bool on, float x, float y, System.Action press)
        {
            var theme = MZTheme.Current;
            var ring = MZUI.Circle(parent, "Choice " + u.id, on ? theme.ink : new Color(0f, 0f, 0f, 0.08f));
            MZUI.Place(ring.rectTransform, x - 3f, y + 1f, Chip + 6f, Chip + 6f);
            var a = MZUI.Avatar(parent, "Face " + u.id, u.Initial, on ? theme.UserColor(u.id) : MZTheme.WithAlpha(theme.UserColor(u.id), 0.35f), Chip);
            MZUI.Place(a, x, y + 4f, Chip, Chip);
            MZUI.AddButton(ring, press);
            var name = MZUI.Label(parent, "Name " + u.id, u.name, 11f, theme.slate, FontStyles.Normal, TextAlignmentOptions.Top, false);
            MZUI.Place(name.rectTransform, x - 8f, y + Chip + 6f, Chip + 16f, 14f);
        }

        /// <summary>A small picture of a template's cells, as a button.</summary>
        public static Image LayoutChoice(Transform parent, MZTemplate t, bool on, float x, float y, System.Action press, float bw = 46f, float bh = 40f)
        {
            var theme = MZTheme.Current;
            var box = MZUI.Rounded(parent, "Layout " + t, on ? MZTheme.WithAlpha(theme.team, 0.22f) : new Color(0f, 0f, 0f, 0.05f), 8f);
            MZUI.Place(box.rectTransform, x, y + 4f, bw, bh);
            if (press != null) MZUI.AddButton(box, press);
            float iw = bw - 12f, ih = bh - 12f;
            foreach (var r in t.CellRects())
            {
                var c = MZUI.Rounded(box.transform, "Cell", on ? theme.team : theme.slate, 2f);
                c.raycastTarget = false;
                MZUI.Place(c.rectTransform, 6f + r.x * iw + 1f, 6f + r.y * ih + 1f, r.width * iw - 2f, r.height * ih - 2f);
            }
            return box;
        }
    }
}
