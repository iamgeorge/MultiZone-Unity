using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MultiZone.View
{
    /// <summary>
    /// One zone: a rounded frame in the zone color, a title strip, numbered cells, and the layers that hold panels and
    /// drop highlights. In footprint mode (a zone the viewer cannot see) it shows only a dashed outline, the owner or
    /// members, a line such as "Carol's private zone: 4 windows", and a caption such as "Only Carol can see inside",
    /// and never any windows. A footprint as large as a zone (the pair zone seen by an outsider) centers its content.
    /// Coordinates inside the zone use a top-left origin in millimeters.
    ///
    /// In the simple demo (MZWorld.mode Simple) a zone is light glass with a frame and a title strip in its color: a
    /// lock, the title written from the viewer's side ("Only you", "Everyone", "You and Bob"), and the avatars of the
    /// people who can see it. It has no cell numbers and no mediator setting. An empty zone says "Drag a window here",
    /// and while it is the drop target its frame grows thicker and its fill stronger. Windows have one fixed size.
    /// </summary>
    public sealed class MZZoneView : MonoBehaviour
    {
        public const float TitleH = 54f;
        public const float Pad = 12f;
        public const float Gap = 10f;
        public const float Radius = 12f;          // 3 mm outline (the outline sprite's stroke is a quarter of the radius)
        public const float PanelInset = 8f;
        public const float NoteH = 30f;           // source note strip under each window in comparison zones
        public const float ControlH = 50f;        // control strip at the bottom of comparison zones
        /// <summary>What the empty source cell of a comparison zone says.</summary>
        public const string SourceHint = "Drop the document that decides, such as an email from the professor.";
        /// <summary>A footprint at least this tall is drawn with its avatars and text centered, like the zone it stands for.</summary>
        public const float LargeFootprint = 300f;

        // The simple demo
        public const float SimpleTitleH = 56f;
        public const float SimpleTitleSize = 24f;
        public const float SimpleAvatar = 30f;
        /// <summary>What an empty zone says in its first cell.</summary>
        public const string EmptyHint = "Drag a window here";
        /// <summary>Every window of the simple demo has this size, so a window never changes size when it moves.</summary>
        public static readonly Vector2 SimplePanelSize = new Vector2(380f, 260f);
        /// <summary>
        /// The zone fill is the zone color at this alpha, and at TargetFillAlpha while the zone is the drop target. The
        /// spec asks for 8 and 18 percent, but the scene blends colors in linear space, where those looked neutral gray.
        /// </summary>
        public const float FillAlpha = 0.15f, TargetFillAlpha = 0.35f;
        /// <summary>The lit cell under a dragged window is the zone color at this alpha.</summary>
        public const float SimpleHighlightAlpha = 0.65f;
        /// <summary>
        /// The simple demo's zones have soft 30 mm corners. Their frame is 3 mm (a thin outline sprite whose stroke is
        /// a tenth of its radius) and one solid 6 mm band while the zone is the drop target (a thick outline sprite whose
        /// stroke is a fifth of its radius).
        /// </summary>
        public const float SimpleRadius = 30f;

        public string ZoneId { get; private set; }
        public MZZoneKind Kind { get; private set; }
        public bool IsFootprint { get; private set; }
        public Vector2 Size { get; private set; }
        public Color ZoneColor { get; private set; }
        public RectTransform Rect => (RectTransform)transform;
        public RectTransform TitleStrip { get; private set; }
        /// <summary>The cell area. Cell and panel rects are relative to its top-left corner.</summary>
        public RectTransform Grid { get; private set; }
        public RectTransform CellLayer { get; private set; }
        public RectTransform PanelLayer { get; private set; }
        public RectTransform HighlightLayer { get; private set; }
        /// <summary>Comparison zones only: the strip under the cells for "Which source decides this?" and the zone buttons.</summary>
        public RectTransform ControlStrip { get; private set; }
        public int CellCount => cells != null ? cells.Length : 0;
        /// <summary>The cell lit up while dragging, or -1.</summary>
        public int HighlightedCell => highlighted;
        /// <summary>The comparison zone controls, or null for other zones.</summary>
        public MZComparisonView Comparison { get; private set; }

        MZWorld world;
        Rect[] cells;
        Image[] highlights;
        TextMeshProUGUI footprintText;
        TextMeshProUGUI footprintCaption;
        float footprintTextX;
        bool largeFootprint;
        string emptySignature;
        string titleSignature;
        int highlighted = -1;
        bool simple;
        Image targetFill;
        Image targetEdge;

        /// <summary>True in the simple demo.</summary>
        public bool IsSimple => simple;
        /// <summary>The simple demo: true while the zone is the drop target, so its frame is thicker and its fill stronger.</summary>
        public bool IsDropTarget => targetEdge != null && targetEdge.gameObject.activeSelf;

        /// <summary>A key that changes when the view must be built again instead of refreshed.</summary>
        public static string BuildKey(MZZone zone, bool footprint, Vector2 size) =>
            zone == null ? "" : zone.id + "|" + zone.kind + "|" + footprint + "|" + (footprint ? 0 : LayoutCells(zone)) + "|" + zone.template + "|" + size;

        public string Key { get; private set; }

        /// <summary>Cells shown: the template's cells, or more rows when the zone holds more cells than its template.</summary>
        static int LayoutCells(MZZone zone) => Mathf.Max(zone.template.CellCount(), zone.cells.Count);

        public static MZZoneView Create(MZWorld world, Transform parent, MZZone zone, float x, float y, Vector2 size, bool footprint)
        {
            var rt = MZUI.Place(MZUI.Node((footprint ? "Footprint " : "Zone ") + zone.id, parent), x, y, size.x, size.y);
            var v = rt.gameObject.AddComponent<MZZoneView>();
            v.Build(world, zone, size, footprint);
            return v;
        }

        void Build(MZWorld w, MZZone zone, Vector2 size, bool footprint)
        {
            world = w;
            ZoneId = zone.id;
            Kind = zone.kind;
            IsFootprint = footprint;
            Size = size;
            Key = BuildKey(zone, footprint, size);
            var theme = MZTheme.Current;
            simple = w != null && w.IsSimple && !footprint;
            ZoneColor = simple ? SimpleZoneColor(zone, theme) : theme.ZoneColor(zone);

            if (footprint)
            {
                BuildFootprint(zone, theme);
                return;
            }

            float top = TitleH;
            if (simple)
            {
                BuildSimpleFrame(size, theme);
                top = SimpleTitleH + Pad;
                TitleStrip = MZUI.Place(MZUI.Node("Title", transform), 0f, 0f, size.x, SimpleTitleH);
            }
            else
            {
                var fill = MZUI.Rounded(transform, "Fill", MZTheme.WithAlpha(ZoneColor, 0.08f), Radius);
                MZUI.Stretch(fill.rectTransform);
                fill.raycastTarget = false;   // drops are found by geometry (MZPanelView), so the fill never catches the pointer
                var outline = MZUI.Outline(transform, "Outline", ZoneColor, Radius);
                MZUI.Stretch(outline.rectTransform);
                TitleStrip = MZUI.Place(MZUI.Node("Title", transform), Pad, 0f, size.x - 2f * Pad, TitleH);
            }

            float bottom = Pad + (zone.kind == MZZoneKind.Comparison ? ControlH : 0f);
            float gw = size.x - 2f * Pad, gh = size.y - top - bottom;
            Grid = MZUI.Place(MZUI.Node("Grid", transform), Pad, top, gw, gh);
            CellLayer = MZUI.Stretch(MZUI.Node("Cells", Grid));
            PanelLayer = MZUI.Stretch(MZUI.Node("Panels", Grid));
            HighlightLayer = MZUI.Stretch(MZUI.Node("Highlights", Grid));

            cells = ComputeCells(zone, gw, gh);
            highlights = new Image[cells.Length];
            for (int i = 0; i < cells.Length; i++)
            {
                var r = cells[i];
                var hl = MZUI.Rounded(HighlightLayer, "Highlight " + (i + 1), MZTheme.WithAlpha(ZoneColor, simple ? SimpleHighlightAlpha : 0.18f), simple ? 12f : 10f);
                MZUI.Place(hl.rectTransform, r.x, r.y, r.width, r.height);
                var edge = MZUI.Outline(hl.transform, "Edge", ZoneColor, simple ? 12f : 10f);
                MZUI.Stretch(edge.rectTransform);
                hl.gameObject.SetActive(false);
                highlights[i] = hl;
            }

            if (zone.kind == MZZoneKind.Comparison)
            {
                // The question strip and the zone buttons are drawn by MZComparisonView.
                ControlStrip = MZUI.Place(MZUI.Node("Controls", transform), Pad, size.y - Pad - ControlH + 6f, size.x - 2f * Pad, ControlH - 6f);
                Comparison = gameObject.AddComponent<MZComparisonView>();
                Comparison.Bind(world, this);
            }
        }

        /// <summary>
        /// Each color means one thing in the simple demo: slate gray for "only you" (every private zone, in every view,
        /// so "only you" looks the same for everyone), teal for everyone, and leaf green for you and one teammate.
        /// </summary>
        public static Color SimpleZoneColor(MZZone zone, MZTheme theme)
        {
            if (zone == null) return theme.muted;
            switch (zone.kind)
            {
                case MZZoneKind.Private: return theme.slate;
                case MZZoneKind.Pair: return theme.pair;
                default: return theme.team;
            }
        }

        /// <summary>
        /// Light glass with a fill in the zone color, soft 30 mm corners, a 3 mm frame, and a title strip in the zone
        /// color with rounded top corners (a RectMask2D cuts off the bottom corners of a taller rounded rect). While the
        /// zone is the drop target, a 6 mm frame of the thick outline sprite covers the thin one, and a second fill
        /// makes the tint stronger.
        /// </summary>
        void BuildSimpleFrame(Vector2 size, MZTheme theme)
        {
            const float r = SimpleRadius;
            var glass = MZUI.Rounded(transform, "Glass", new Color(1f, 1f, 1f, 0.42f), r);
            MZUI.Stretch(glass.rectTransform);
            var fill = MZUI.Rounded(transform, "Fill", MZTheme.WithAlpha(ZoneColor, FillAlpha), r);
            MZUI.Stretch(fill.rectTransform);
            targetFill = MZUI.Rounded(transform, "Target fill", MZTheme.WithAlpha(ZoneColor, (TargetFillAlpha - FillAlpha) / (1f - FillAlpha)), r);
            MZUI.Stretch(targetFill.rectTransform);
            targetFill.gameObject.SetActive(false);

            var band = MZUI.Place(MZUI.Node("Title band", transform), 0f, 0f, size.x, SimpleTitleH);
            band.gameObject.AddComponent<RectMask2D>();
            var strip = MZUI.Rounded(band, "Strip", ZoneColor, r);
            MZUI.Place(strip.rectTransform, 0f, 0f, size.x, SimpleTitleH + 2f * r);

            var outline = MZUI.OutlineThin(transform, "Outline", ZoneColor, r);
            MZUI.Stretch(outline.rectTransform);
            targetEdge = MZUI.OutlineThick(transform, "Target edge", ZoneColor, r);
            MZUI.Stretch(targetEdge.rectTransform);
            targetEdge.gameObject.SetActive(false);
        }

        void BuildFootprint(MZZone zone, MZTheme theme)
        {
            var fill = MZUI.Rounded(transform, "Fill", MZTheme.WithAlpha(ZoneColor, 0.05f), Radius);
            MZUI.Stretch(fill.rectTransform);
            MZUI.Dashed(transform, Size, ZoneColor, 3f, 18f, 11f, "Outline");

            // Avatars of the owner (private) or members (pair), then the footprint line and who can see inside.
            var ids = new List<string>();
            if (zone.kind == MZZoneKind.Private) ids.Add(zone.owner); else ids.AddRange(zone.members);
            var names = new List<string>();
            largeFootprint = Size.y >= LargeFootprint;
            float av = largeFootprint ? 64f : Mathf.Min(40f, Size.y * 0.3f);
            float step = av - (largeFootprint ? 12f : 8f);
            float rowW = av + (ids.Count - 1) * step;
            float x = largeFootprint ? (Size.x - rowW) * 0.5f : 22f;
            float y = largeFootprint ? Size.y * 0.5f - av - 26f : (Size.y - av) * 0.5f;
            foreach (var id in ids)
            {
                var u = world != null && world.State != null ? world.State.User(id) : null;
                names.Add(u != null ? u.name : id);
                var a = MZUI.Avatar(transform, "Avatar", u != null ? u.Initial : "?", theme.UserColor(id), av);
                MZUI.Place(a, x, y, av, av);
                x += step;
            }
            footprintTextX = largeFootprint ? 40f : x - step + av + 16f;
            footprintText = MZUI.Label(transform, "Footprint", "", largeFootprint ? 28f : 22f, theme.lightColor, FontStyles.Bold,
                largeFootprint ? TextAlignmentOptions.Top : TextAlignmentOptions.TopLeft);
            footprintText.overflowMode = TextOverflowModes.Ellipsis;
            string who = names.Count == 2 ? names[0] + " and " + names[1] : string.Join(", ", names);
            footprintCaption = MZUI.Label(transform, "Caption", "Only " + who + " can see inside", largeFootprint ? 20f : 18f, MZTheme.WithAlpha(theme.lightColor, 0.7f), FontStyles.Italic,
                largeFootprint ? TextAlignmentOptions.Top : TextAlignmentOptions.TopLeft);
            footprintCaption.overflowMode = TextOverflowModes.Ellipsis;
        }

        /// <summary>Places the footprint line and its caption as one block, centered on the avatars.</summary>
        void LayoutFootprint()
        {
            if (footprintText == null || footprintCaption == null) return;
            float w = largeFootprint ? Size.x - 2f * footprintTextX : Mathf.Max(60f, Size.x - footprintTextX - 18f);
            float h1 = Mathf.Min(Mathf.Ceil(MZUI.Measure(footprintText, w).y + 0.5f), 2f * footprintText.fontSize * 1.25f);
            float h2 = Mathf.Ceil(MZUI.Measure(footprintCaption, w).y + 0.5f);
            float top = largeFootprint ? Size.y * 0.5f : Mathf.Max(6f, (Size.y - (h1 + 4f + h2)) * 0.5f);
            MZUI.Place(footprintText.rectTransform, footprintTextX, top, w, h1);
            MZUI.Place(footprintCaption.rectTransform, footprintTextX, top + h1 + 4f, w, h2);
        }

        /// <summary>Cell rects inside the grid, with a 10 mm gap between cells and none at the outer edge.</summary>
        static Rect[] ComputeCells(MZZone zone, float gw, float gh)
        {
            int n = LayoutCells(zone);
            if (zone.template.IsOneAndTwo() && n == 3)
            {
                // DuoZone's one-large, two-small templates: scale the normalized rects and leave the gap between cells.
                var norm = zone.template.CellRects();
                var one = new Rect[3];
                for (int i = 0; i < 3; i++)
                {
                    var r = norm[i];
                    float x0 = r.x * gw + (r.x > 0f ? Gap * 0.5f : 0f), y0 = r.y * gh + (r.y > 0f ? Gap * 0.5f : 0f);
                    float x1 = r.xMax * gw - (r.xMax < 1f ? Gap * 0.5f : 0f), y1 = r.yMax * gh - (r.yMax < 1f ? Gap * 0.5f : 0f);
                    one[i] = new Rect(x0, y0, x1 - x0, y1 - y0);
                }
                return one;
            }
            int cols = zone.template.Columns();
            int rows = Mathf.Max(zone.template.Rows(), (n + cols - 1) / cols);
            var rects = new Rect[n];
            float cw = (gw + Gap) / cols - Gap;
            float ch = (gh + Gap) / rows - Gap;
            for (int i = 0; i < n; i++)
            {
                int c = i % cols, r = i / cols;
                rects[i] = new Rect(c * (cw + Gap), r * (ch + Gap), cw, ch);
            }
            return rects;
        }

        /// <summary>The cell rect in grid coordinates (top-left origin, millimeters).</summary>
        public Rect CellRect(int index) => cells != null && index >= 0 && index < cells.Length ? cells[index] : new Rect(0f, 0f, 0f, 0f);

        /// <summary>
        /// The rect a panel fills: the cell inset by 8 mm, leaving room for the source note in comparison zones. In the
        /// simple demo every window is 380 x 260 mm and sits in the middle of its cell.
        /// </summary>
        public Rect PanelRect(int index)
        {
            var r = CellRect(index);
            if (simple)
                return new Rect(r.center.x - SimplePanelSize.x * 0.5f, r.center.y - SimplePanelSize.y * 0.5f, SimplePanelSize.x, SimplePanelSize.y);
            float bottom = Kind == MZZoneKind.Comparison ? NoteH : 0f;
            return new Rect(r.x + PanelInset, r.y + PanelInset, r.width - 2f * PanelInset, r.height - 2f * PanelInset - bottom);
        }

        /// <summary>
        /// The scale of a window in a cell. In the simple demo a window is drawn at 380 x 260 mm and scaled to fill its
        /// cell, with 8 mm to spare on each side, so it resizes to the cell like a window snapped into a DuoZone zone.
        /// The full demo returns 1.
        /// </summary>
        public float PanelScale(int index)
        {
            if (!simple) return 1f;
            var r = CellRect(index);
            if (r.width <= 0f || r.height <= 0f) return 1f;
            // As in DuoZone, a window that lands in a cell takes the cell's size: it grows in a large cell and
            // shrinks in a small one, keeping its proportions so the app's screen is not stretched.
            return Mathf.Clamp(Mathf.Min((r.width - 16f) / SimplePanelSize.x, (r.height - 16f) / SimplePanelSize.y), 0.3f, 2.5f);
        }

        /// <summary>The cell under a world point, or -1. Used by dragging.</summary>
        public int CellAtWorld(Vector3 worldPoint)
        {
            if (Grid == null || cells == null) return -1;
            Vector3 local = Grid.InverseTransformPoint(worldPoint);
            var p = new Vector2(local.x, -local.y);
            for (int i = 0; i < cells.Length; i++) if (cells[i].Contains(p)) return i;
            return -1;
        }

        /// <summary>
        /// Of the cells that pass the filter, the one whose center is nearest a world point, or -1. Dragging uses it
        /// so that, when the cell under the window is taken, the free cell next to the window lights up instead of a
        /// cell far away.
        /// </summary>
        public int NearestCell(Vector3 worldPoint, System.Func<int, bool> accept)
        {
            if (Grid == null || cells == null) return -1;
            Vector3 local = Grid.InverseTransformPoint(worldPoint);
            var p = new Vector2(local.x, -local.y);
            int best = -1;
            float bestDist = float.MaxValue;
            for (int i = 0; i < cells.Length; i++)
            {
                if (accept != null && !accept(i)) continue;
                float d = (cells[i].center - p).sqrMagnitude;
                if (d < bestDist) { bestDist = d; best = i; }
            }
            return best;
        }

        /// <summary>True when a world point is inside the zone's rect.</summary>
        public bool ContainsWorld(Vector3 worldPoint)
        {
            Vector3 local = Rect.InverseTransformPoint(worldPoint);
            return local.x >= 0f && local.x <= Size.x && -local.y >= 0f && -local.y <= Size.y;
        }

        /// <summary>Highlights one cell in the zone color while dragging. -1 clears it.</summary>
        public void SetHighlight(int index)
        {
            // The simple demo: the whole zone shows that it is the drop target while one of its cells is lit.
            if (targetEdge != null && targetEdge.gameObject.activeSelf != (index >= 0))
            {
                targetEdge.gameObject.SetActive(index >= 0);
                targetFill.gameObject.SetActive(index >= 0);
            }
            if (highlights == null || index == highlighted) return;
            if (highlighted >= 0 && highlighted < highlights.Length && highlights[highlighted] != null) highlights[highlighted].gameObject.SetActive(false);
            highlighted = index;
            if (index >= 0 && index < highlights.Length && highlights[index] != null) highlights[index].gameObject.SetActive(true);
        }

        /// <summary>Updates the title strip, the empty cell markers, and the footprint text from the state.</summary>
        public void Refresh(MZTeamState s, string viewer)
        {
            var zone = s != null ? s.Zone(ZoneId) : null;
            if (zone == null) return;
            var theme = MZTheme.Current;

            if (IsFootprint)
            {
                string text = MZUI.KeepLastWordsTogether(s.Footprint(zone));
                if (footprintText != null && footprintText.text != text)
                {
                    footprintText.text = text;
                    LayoutFootprint();
                }
                return;
            }

            string ts = TitleSignature(s, zone) + "|" + viewer;
            if (ts != titleSignature)
            {
                titleSignature = ts;
                if (simple) BuildSimpleTitle(s, zone, theme, viewer);
                else BuildTitle(s, zone, theme);
            }

            if (Comparison != null) Comparison.Refresh(s, viewer);

            var sb = new StringBuilder();
            for (int i = 0; i < cells.Length; i++) sb.Append(zone.IsCellEmpty(i) ? '0' : '1');
            string es = sb.ToString();
            if (es != emptySignature)
            {
                emptySignature = es;
                if (simple) BuildSimpleEmptyCells(zone, theme);
                else BuildEmptyCells(zone, theme);
            }
        }

        /// <summary>
        /// The simple demo's title strip: a lock on a private zone, the title from the viewer's side, and on the right
        /// the avatars of everyone who can see the zone, each with a thin white ring.
        /// </summary>
        void BuildSimpleTitle(MZTeamState s, MZZone zone, MZTheme theme, string viewer)
        {
            MZUI.Clear(TitleStrip);
            float x = 18f;
            if (zone.kind == MZZoneKind.Private)
            {
                var lockIcon = MZUI.Icon(TitleStrip, MZIcon.Lock, Color.white, 24f);
                MZUI.Place(lockIcon, x, (SimpleTitleH - 24f) * 0.5f - 1f, 24f, 24f);
                x += 24f + 10f;
            }

            var people = s.AudienceOf(zone);
            float step = SimpleAvatar - 6f;
            float rowW = people.Count > 0 ? SimpleAvatar + (people.Count - 1) * step : 0f;
            float ax = Size.x - 16f - rowW;
            for (int i = 0; i < people.Count; i++)
            {
                var u = s.User(people[i]);
                var ringBack = MZUI.Circle(TitleStrip, "Member ring", Color.white);
                MZUI.Place(ringBack.rectTransform, ax - 2f, (SimpleTitleH - SimpleAvatar) * 0.5f - 2f, SimpleAvatar + 4f, SimpleAvatar + 4f);
                var a = MZUI.Avatar(TitleStrip, "Member", u != null ? u.Initial : "?", theme.UserColor(people[i]), SimpleAvatar);
                MZUI.Place(a, ax, (SimpleTitleH - SimpleAvatar) * 0.5f, SimpleAvatar, SimpleAvatar);
                ax += step;
            }

            // The zone's name on the first line, and who manages it on the second. The manager gets a settings
            // button; anyone else who pinches the title is told who manages the zone.
            string controller = s.ControllerOf(zone);
            bool manages = !string.IsNullOrEmpty(controller) && controller == viewer;
            float gear = manages ? SimpleAvatar + 10f : 0f;
            float titleMax = Mathf.Max(60f, Size.x - 16f - rowW - 12f - x - gear);
            string name = string.IsNullOrEmpty(zone.title) ? s.ZoneTitleFor(viewer, zone) : zone.title;
            var title = MZUI.Label(TitleStrip, "Title", name, SimpleTitleSize - 4f, Color.white, FontStyles.Bold, TextAlignmentOptions.BottomLeft, false);
            title.overflowMode = TextOverflowModes.Ellipsis;
            MZUI.Place(title.rectTransform, x, 2f, titleMax, SimpleTitleH * 0.55f);
            string sub = string.IsNullOrEmpty(controller) ? s.ZoneTitleFor(viewer, zone)
                : (manages ? "You manage this zone" : "Managed by " + s.UserName(controller));
            var subLabel = MZUI.Label(TitleStrip, "Managed by", sub, 14f, MZTheme.WithAlpha(Color.white, 0.85f), FontStyles.Normal, TextAlignmentOptions.TopLeft, false);
            subLabel.overflowMode = TextOverflowModes.Ellipsis;
            MZUI.Place(subLabel.rectTransform, x, SimpleTitleH * 0.55f + 2f, titleMax, SimpleTitleH * 0.4f);

            var hit = MZUI.Rounded(TitleStrip, "Title target", new Color(1f, 1f, 1f, 0.01f), 8f);
            MZUI.Place(hit.rectTransform, x - 4f, 2f, titleMax + 8f, SimpleTitleH - 4f);
            hit.transform.SetAsFirstSibling();
            string zoneId = zone.id;
            MZUI.AddButton(hit, () => OnTitlePinch(zoneId));

            if (manages)
            {
                var g = MZUI.Rounded(TitleStrip, "Zone settings", new Color(1f, 1f, 1f, 0.22f), SimpleAvatar * 0.5f);
                float gx = Size.x - 16f - rowW - 10f - SimpleAvatar;
                MZUI.Place(g.rectTransform, gx, (SimpleTitleH - SimpleAvatar) * 0.5f, SimpleAvatar, SimpleAvatar);
                var dots = MZUI.Label(g.transform, "Dots", "...", 20f, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, false);
                MZUI.Stretch(dots.rectTransform);
                SettingsButton = MZUI.AddButton(g, () => ToggleSettings(zoneId));
            }
            else SettingsButton = null;
        }

        /// <summary>The settings button on the zone's title, shown only to the person who manages the zone. Tests press it.</summary>
        public Button SettingsButton { get; private set; }

        /// <summary>The open settings card, or null.</summary>
        public RectTransform SettingsCard { get; private set; }

        void OnTitlePinch(string zoneId)
        {
            var s = world != null ? world.State : null;
            var zone = s != null ? s.Zone(zoneId) : null;
            if (zone == null) return;
            string c = s.ControllerOf(zone);
            if (c == world.Viewer) ToggleSettings(zoneId);
            else if (!string.IsNullOrEmpty(c)) ZoneToast("Only " + s.UserName(c) + " can change this zone.");
        }

        void ZoneToast(string text) =>
            MZToast.Show(transform, text, new Vector2(Size.x * 0.5f, SimpleTitleH + 40f), Mathf.Max(200f, Size.x - 32f), 18f, 2.5f);

        public void CloseSettings()
        {
            if (SettingsCard != null) MZUI.Kill(SettingsCard.gameObject);
            SettingsCard = null;
        }

        /// <summary>Opens the settings card when the viewer manages the zone. Returns true when it is open.</summary>
        public bool OpenSettings()
        {
            var s = world != null ? world.State : null;
            var zone = s != null ? s.Zone(ZoneId) : null;
            if (zone == null || s.ControllerOf(zone) != world.Viewer) return false;
            if (SettingsCard == null) BuildSettings(ZoneId);
            return SettingsCard != null;
        }

        /// <summary>The card's avatar for a person in "Who can see this zone": adds or removes them.</summary>
        public void PressMember(string userId)
        {
            var s = world.State;
            var list = s.AudienceOf(s.Zone(ZoneId));
            if (list.Contains(userId)) list.Remove(userId); else list.Add(userId);
            Apply(s.SetZoneMembers(world.Viewer, ZoneId, list), ZoneId);
        }

        /// <summary>The card's layout icon for a template.</summary>
        public void PressTemplate(MZTemplate t) => Apply(world.State.SetZoneTemplate(world.Viewer, ZoneId, t), ZoneId);

        /// <summary>The card's avatar for a person in "Who manages this zone".</summary>
        public void PressManager(string userId) => Apply(world.State.SetZoneController(world.Viewer, ZoneId, userId), ZoneId);

        void ToggleSettings(string zoneId)
        {
            if (SettingsCard != null) { CloseSettings(); return; }
            BuildSettings(zoneId);
        }

        /// <summary>The settings card's rows: who can see the zone, its layout (DuoZone's six templates), and who manages it.</summary>
        public const float SettingsRowH = 64f, SettingsPad = 16f, SettingsChip = 40f;

        /// <summary>
        /// The zone's settings card, under the title strip, for the person who manages the zone. Each choice takes
        /// effect at once: a person's avatar adds or removes them from who can see the zone, a layout icon changes
        /// the template, and an avatar in the last row hands the zone to that person. A change that cannot happen
        /// shows the reason.
        /// </summary>
        void BuildSettings(string zoneId)
        {
            var s = world.State;
            var zone = s.Zone(zoneId);
            if (zone == null) return;
            var theme = MZTheme.Current;
            float w = Mathf.Min(Size.x - 24f, 400f);
            float h = SettingsPad * 2f + 3f * (22f + SettingsRowH) + 44f;
            var card = MZUI.Rounded(transform, "Zone settings card", Color.white, 18f);
            card.raycastTarget = true;
            SettingsCard = MZUI.Place(card.rectTransform, (Size.x - w) * 0.5f, SimpleTitleH + 8f, w, h);
            var cv = MZUI.Overlay(card.gameObject, null, true);
            if (cv != null) { cv.overrideSorting = true; cv.sortingOrder = 40; }
            float y = SettingsPad;

            // Row 1: who can see.
            Header(card.transform, "Who can see this zone", SettingsPad, y, w);
            y += 22f;
            float x = SettingsPad;
            foreach (var u in s.Users)
            {
                string uid = u.id;
                bool on = s.CanSee(uid, zone);
                AvatarChoice(card.transform, u, on, x, y + 4f, () => PressMember(uid));
                x += SettingsChip + 14f;
            }
            y += SettingsRowH;

            // Row 2: layout.
            Header(card.transform, "Layout", SettingsPad, y, w);
            y += 22f;
            x = SettingsPad;
            foreach (var t in MZTemplates.DuoZoneTemplates)
            {
                var tt = t;
                TemplateChoice(card.transform, t, zone.template == t, x, y + 4f, () => PressTemplate(tt));
                x += 56f;
            }
            y += SettingsRowH;

            // Row 3: who manages it.
            Header(card.transform, "Who manages this zone", SettingsPad, y, w);
            y += 22f;
            x = SettingsPad;
            foreach (var u in s.Users)
            {
                if (!s.CanSee(u.id, zone)) continue;
                string uid = u.id;
                AvatarChoice(card.transform, u, s.ControllerOf(zone) == uid, x, y + 4f, () => PressManager(uid));
                x += SettingsChip + 14f;
            }
            y += SettingsRowH;

            var done = MZUI.Rounded(card.transform, "Done", theme.team, 14f);
            MZUI.Place(done.rectTransform, w - SettingsPad - 96f, h - SettingsPad - 34f, 96f, 34f);
            var dl = MZUI.Label(done.transform, "Done label", "Done", 16f, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, false);
            MZUI.Stretch(dl.rectTransform);
            MZUI.AddButton(done, CloseSettings);
        }

        void Apply(MZZoneEdit r, string zoneId)
        {
            var s = world.State;
            var zone = s.Zone(zoneId);
            string msg = s.ZoneEditMessage(r, zone);
            if (msg != null) ZoneToast(msg);
            // The card shows the new state, or closes when the viewer no longer manages the zone.
            CloseSettings();
            if (zone != null && s.ControllerOf(zone) == world.Viewer && isActiveAndEnabled) BuildSettings(zoneId);
        }

        static void Header(Transform parent, string text, float x, float y, float w)
        {
            var l = MZUI.Label(parent, "Row title", text, 14f, MZTheme.Current.slate, FontStyles.Bold, TextAlignmentOptions.TopLeft, false);
            MZUI.Place(l.rectTransform, x, y, w - 2f * x, 20f);
        }

        void AvatarChoice(Transform parent, MZUser u, bool on, float x, float y, System.Action press)
        {
            var theme = MZTheme.Current;
            var ring = MZUI.Circle(parent, "Choice " + u.id, on ? theme.ink : new Color(0f, 0f, 0f, 0.08f));
            MZUI.Place(ring.rectTransform, x - 3f, y - 3f, SettingsChip + 6f, SettingsChip + 6f);
            var a = MZUI.Avatar(parent, "Avatar " + u.id, u.Initial, on ? theme.UserColor(u.id) : MZTheme.WithAlpha(theme.UserColor(u.id), 0.35f), SettingsChip);
            MZUI.Place(a, x, y, SettingsChip, SettingsChip);
            MZUI.AddButton(ring, press);
            var name = MZUI.Label(parent, "Name " + u.id, u.name, 11f, theme.slate, FontStyles.Normal, TextAlignmentOptions.Top, false);
            MZUI.Place(name.rectTransform, x - 8f, y + SettingsChip + 2f, SettingsChip + 16f, 14f);
        }

        void TemplateChoice(Transform parent, MZTemplate t, bool on, float x, float y, System.Action press)
        {
            var theme = MZTheme.Current;
            var box = MZUI.Rounded(parent, "Layout " + t, on ? MZTheme.WithAlpha(theme.team, 0.22f) : new Color(0f, 0f, 0f, 0.05f), 8f);
            MZUI.Place(box.rectTransform, x, y, 46f, 40f);
            MZUI.AddButton(box, press);
            foreach (var r in t.CellRects())
            {
                var c = MZUI.Rounded(box.transform, "Cell", on ? theme.team : theme.slate, 2f);
                c.raycastTarget = false;
                MZUI.Place(c.rectTransform, 6f + r.x * 34f + 1f, 6f + r.y * 28f + 1f, r.width * 34f - 2f, r.height * 28f - 2f);
            }
        }

        /// <summary>The simple demo's empty cells: a light fill, and "Drag a window here" in the first cell of an empty zone.</summary>
        void BuildSimpleEmptyCells(MZZone zone, MZTheme theme)
        {
            MZUI.Clear(CellLayer);
            Color fill = new Color(1f, 1f, 1f, 0.38f);
            for (int i = 0; i < cells.Length; i++)
            {
                if (!zone.IsCellEmpty(i)) continue;
                var r = cells[i];
                var cell = MZUI.Place(MZUI.Node("Empty cell " + (i + 1), CellLayer), r.x, r.y, r.width, r.height);
                MZUI.Stretch(MZUI.Rounded(cell, "Fill", fill, 12f).rectTransform);
                if (i == 0 && zone.AppCount == 0)
                {
                    var hint = MZUI.Label(cell, "Hint", EmptyHint, 20f, theme.muted, FontStyles.Normal, TextAlignmentOptions.Center);
                    MZUI.Stretch(hint.rectTransform, 16f, 0f, 16f, 0f);
                }
            }
        }

        string TitleSignature(MZTeamState s, MZZone zone) =>
            zone.title + "|" + string.Join(",", zone.members) + "|" + zone.controller + "|" + zone.template + "|" + zone.mediatorSetting + "|" + zone.openedByMediator + "|" + zone.settled + "|" + zone.handledByTeam;

        void BuildTitle(MZTeamState s, MZZone zone, MZTheme theme)
        {
            MZUI.Clear(TitleStrip);
            float w = TitleStrip.rect.width;

            // Right side first, so the title knows how much room is left.
            float right = w;
            RectTransform mark;
            if (zone.kind == MZZoneKind.Comparison)
            {
                string text = zone.settled ? "settled" : (zone.handledByTeam ? "the team is handling it" : "opened by the mediator");
                mark = MZUI.Chip(TitleStrip, "Mark", text, 30f, zone.settled ? theme.team : theme.mediator, Color.white, 16f);
            }
            else if (zone.kind == MZZoneKind.Private || zone.kind == MZZoneKind.Pair || zone.mediatorSetting != MZMediatorSetting.Read)
            {
                // Said where it matters: the mediator reads private and pair zones, which teammates cannot, and any zone not set to Read says so.
                mark = MZUI.Chip(TitleStrip, "Mediator", SettingText(zone.mediatorSetting), 28f, MZTheme.WithAlpha(theme.lightColor, 0.12f), theme.lightColor, 15f, FontStyles.Normal);
            }
            else mark = null;
            if (mark != null)
            {
                right -= mark.sizeDelta.x;
                MZUI.Place(mark, right, (TitleH - mark.sizeDelta.y) * 0.5f + 1f, mark.sizeDelta.x, mark.sizeDelta.y);
                right -= 16f;
            }

            // Member chips
            float av = 28f;
            int count = zone.members.Count;
            float chipsW = count > 0 ? av + (count - 1) * (av - 6f) : 0f;
            float titleMax = Mathf.Max(80f, right - chipsW - 14f);
            var title = MZUI.Label(TitleStrip, "Title", zone.title, 26f, Color.white, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, false);
            title.overflowMode = TextOverflowModes.Ellipsis;
            float tw = Mathf.Min(titleMax, Mathf.Ceil(MZUI.MeasureWidth(title)) + 2f);
            MZUI.Place(title.rectTransform, 2f, 0f, tw, TitleH);

            float x = 2f + tw + 14f;
            for (int i = 0; i < count; i++)
            {
                var u = s.User(zone.members[i]);
                var a = MZUI.Avatar(TitleStrip, "Member", u != null ? u.Initial : "?", theme.UserColor(zone.members[i]), av);
                MZUI.Place(a, x, (TitleH - av) * 0.5f + 1f, av, av);
                x += av - 6f;
            }
        }

        static string SettingText(MZMediatorSetting s)
        {
            switch (s)
            {
                case MZMediatorSetting.Quiet: return "mediator is quiet";
                case MZMediatorSetting.Sealed: return "sealed from the mediator";
                default: return "mediator can read";
            }
        }

        void BuildEmptyCells(MZZone zone, MZTheme theme)
        {
            MZUI.Clear(CellLayer);
            // A faint fill and the number. Dashes are kept for the cell a dragged window came from, so two empty cells
            // side by side no longer show two dashed lines 10 mm apart.
            Color fill = MZTheme.WithAlpha(theme.lightColor, 0.05f);
            for (int i = 0; i < cells.Length; i++)
            {
                if (!zone.IsCellEmpty(i)) continue;
                var r = cells[i];
                var cell = MZUI.Place(MZUI.Node("Empty cell " + (i + 1), CellLayer), r.x, r.y, r.width, r.height);
                MZUI.Stretch(MZUI.Rounded(cell, "Fill", fill, 10f).rectTransform);
                var num = MZUI.Label(cell, "Number", (i + 1).ToString(), 26f, MZTheme.WithAlpha(theme.lightColor, 0.55f), FontStyles.Bold, TextAlignmentOptions.TopLeft, false);
                MZUI.Place(num.rectTransform, 14f, 10f, 60f, 32f);
                if (zone.kind == MZZoneKind.Comparison && i == 2)
                {
                    var hint = MZUI.Label(cell, "Hint", SourceHint, 18f, MZTheme.WithAlpha(theme.lightColor, 0.75f), FontStyles.Italic, TextAlignmentOptions.Center);
                    float hh = Mathf.Ceil(MZUI.Measure(hint, r.width - 48f).y + 0.5f);
                    MZUI.Place(hint.rectTransform, 24f, (r.height - hh) * 0.5f, r.width - 48f, hh);
                }
            }
        }
    }
}
