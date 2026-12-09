using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MultiZone.View
{
    /// <summary>
    /// The gesture menu. It is hidden until the hand gesture (open a hand, then make a fist; or, with a mouse, a press
    /// held on empty space), and then it opens above the hand: a small hub with three petals, "New zone", "Open app",
    /// and "Space". "New zone" fans DuoZone's six templates around the hub, and a template makes the zone there. "Open
    /// app" shows the work apps, and an app opens as a window there. "Space" shows the real room and the places
    /// (MZSpaceEnvironment) to switch between. The hub closes the menu, or goes back from a fan. A pinch on empty space
    /// also closes it.
    ///
    /// The three pages are built once, when the scene starts, and only shown or hidden after that. A closed menu is
    /// moved far out of sight instead of being turned off. On Vision Pro every object made, destroyed, turned on, or
    /// turned off is sent to the headset, and rebuilding the Open app page (about 100 objects) on every press made
    /// the menu slow to appear.
    /// </summary>
    public sealed class MZSpaceMenu : MonoBehaviour
    {
        public enum Page { Closed, Root, Templates, Apps, Spaces }

        /// <summary>The Space page's cards, in canvas millimeters.</summary>
        public const float SpaceCardW = 150f, SpaceCardH = 100f, SpaceCardGap = 22f;

        public const float W = 1000f, H = 900f, Hub = 64f, Petal = 132f, PetalOffset = 128f, Ring = 178f;
        public const float ThumbW = 112f, ThumbH = 62f, ThumbGap = 12f;
        /// <summary>A new zone appears this far from the eye, and a new window this far.</summary>
        public const float ZoneDistance = 1.45f, WindowDistance = 1.25f;
        /// <summary>How long the menu and its pages take to pop open, in seconds. Kept short: speed comes first.</summary>
        public const float PopTime = 0.08f;
        /// <summary>Where a closed menu waits, far under the floor.</summary>
        static readonly Vector3 HiddenPoint = new Vector3(0f, -200f, 0f);
        /// <summary>The lowest part of every page sits this far above the point the menu opens at (the top of the fist), in meters.</summary>
        public const float AboveHand = 0.05f;

        MZSpaceWorld world;
        Canvas canvas;
        RectTransform content;
        Vector3 point;
        float hubY;
        public Page Current { get; private set; } = Page.Closed;
        public bool IsOpen => Current != Page.Closed;

        readonly Dictionary<Page, RectTransform> pages = new Dictionary<Page, RectTransform>();
        readonly Dictionary<Page, Dictionary<string, Button>> pageButtons = new Dictionary<Page, Dictionary<string, Button>>();
        readonly Dictionary<string, TextMeshProUGUI> appNames = new Dictionary<string, TextMeshProUGUI>();
        // How far below the canvas center each page reaches, in canvas millimeters.
        readonly Dictionary<Page, float> pageBottom = new Dictionary<Page, float>();
        static readonly Dictionary<string, Button> NoButtons = new Dictionary<string, Button>();
        Dictionary<string, Button> building;

        /// <summary>The buttons of the page that is showing, by name, for tests: "New zone", "Open app", "Hub", "Layout T2x2", "App app_mail".</summary>
        public Dictionary<string, Button> Buttons =>
            Current != Page.Closed && pageButtons.TryGetValue(Current, out var b) ? b : NoButtons;

        public static MZSpaceMenu Create(MZSpaceWorld world)
        {
            var c = MZSpaceZone.NewCanvas(world, "Gesture menu", HiddenPoint, new Vector2(W, H));
            var m = c.gameObject.AddComponent<MZSpaceMenu>();
            m.world = world;
            m.canvas = c;
            c.overrideSorting = true;
            c.sortingOrder = 50;
            m.BuildPages();
            m.Hide();
            return m;
        }

        float menuScale = 1f;
        bool aboveHand, opening;

        /// <summary>
        /// Opens the menu at a point, facing the viewer, with its two petals. For the hand gesture (overHand) every
        /// page sits wholly above the point, the top of the fist: its lowest part is AboveHand over it. Otherwise (the
        /// mouse) the page is centered on the point. A scale below 1 makes it smaller, for a menu at the hand.
        /// </summary>
        public void OpenAt(Vector3 at, float scale = 1f, bool overHand = false)
        {
            point = at;
            menuScale = scale;
            aboveHand = overHand;
            MZTween.Kill(transform);
            transform.localScale = Vector3.one * MZWorld.CanvasScale * menuScale;
            opening = true;
            Current = Page.Root;
            Show(Page.Root);
            opening = false;
            if (Application.isPlaying)
            {
                transform.localScale = Vector3.one * MZWorld.CanvasScale * menuScale * 0.85f;
                MZTween.Scale(transform, Vector3.one * MZWorld.CanvasScale * menuScale, PopTime);
            }
        }

        public void Close()
        {
            Current = Page.Closed;
            Hide();
        }

        /// <summary>Where a page waits while another one shows, far below the canvas, in canvas millimeters.</summary>
        static readonly Vector3 PageAway = new Vector3(0f, -200000f, 0f);

        void Hide()
        {
            MZTween.Kill(transform);
            transform.position = HiddenPoint;
            foreach (var p in pages.Values) if (p != null) p.anchoredPosition3D = PageAway;
        }

        /// <summary>
        /// Where a new zone or window goes: straight ahead of the viewer, at a given distance, a little below eye level.
        /// </summary>
        Vector3 Along(float distance)
        {
            // Straight ahead of the head. The menu may sit low and to the side (at the hand), which is not where new
            // things should appear.
            Vector3 eye = world.Eye;
            var cam = world.Camera;
            Vector3 d = cam != null ? cam.transform.forward : point - eye;
            d.y = 0f;
            if (d.sqrMagnitude < 1e-6f) { d = point - eye; d.y = 0f; }
            if (d.sqrMagnitude < 1e-6f) d = Vector3.forward;
            return eye + d.normalized * distance + Vector3.down * 0.08f;
        }

        /// <summary>The menu's "New zone" choice: makes a zone with the template in front of the hand.</summary>
        public MZSpaceZone ChooseTemplate(MZTemplate t)
        {
            var z = world.CreateZoneAt(t, Along(ZoneDistance));
            Close();
            return z;
        }

        /// <summary>The menu's "Open app" choice: opens the app as a window in front of the hand.</summary>
        public MZSpaceWindow ChooseApp(string appId)
        {
            var w = world.OpenAppAt(appId, Along(WindowDistance));
            Close();
            return w;
        }

        /// <summary>Shows one page and hides the others. Nothing is built here.</summary>
        public void Show(Page page)
        {
            if (page == Page.Closed) { Close(); return; }
            // Asked for a page while closed (tests do this): open first, where it last opened.
            if (Current == Page.Closed && !opening) { OpenAt(point, menuScale, aboveHand); if (page == Page.Root) return; }
            Current = page;
            // Every page stays built and turned on; the ones not shown wait far below. Turning objects off and on would
            // make the headset drop and rebuild their meshes.
            foreach (var kv in pages) kv.Value.anchoredPosition3D = kv.Key == page ? Vector3.zero : PageAway;
            content = pages[page];
            Vector3 center = point;
            // For the hand gesture, put the page above the hand: the canvas center goes as far above the hand as the
            // page reaches below it.
            if (aboveHand)
            {
                float below = pageBottom.TryGetValue(page, out float b) ? b : 0f;
                center = point + Vector3.up * (AboveHand + below * MZWorld.CanvasScale * menuScale);
            }
            transform.SetPositionAndRotation(center, world.Facing(center));
            if (page == Page.Spaces) MarkSpace(world.Environment != null ? world.Environment.Current : null);
            if (page == Page.Apps)
            {
                // Open apps are named in bold.
                foreach (var kv in appNames)
                {
                    var style = world.IsOpen(kv.Key) ? FontStyles.Bold : FontStyles.Normal;
                    if (kv.Value.fontStyle != style) kv.Value.fontStyle = style;
                }
            }
            if (Application.isPlaying && page != Page.Root)
            {
                content.localScale = Vector3.one * 0.9f;
                MZTween.Scale(content, Vector3.one, PopTime);
            }
        }

        void BuildPages()
        {
            foreach (var page in new[] { Page.Root, Page.Templates, Page.Apps, Page.Spaces })
            {
                content = MZUI.Stretch(MZUI.Node("Menu " + page, transform));
                building = new Dictionary<string, Button>();
                float cx = W * 0.5f, cy = H * 0.5f;
                hubY = cy;
                switch (page)
                {
                    case Page.Root: BuildRoot(cx, cy); break;
                    case Page.Templates: BuildTemplates(cx, cy); break;
                    case Page.Apps: BuildApps(cx, cy); break;
                    case Page.Spaces: BuildSpaces(cx, cy); break;
                }
                // The hub: closes the menu on the first page, and goes back on the others.
                var hub = MZUI.Circle(content, "Hub", new Color(0.12f, 0.14f, 0.17f, 0.88f));
                MZUI.PlaceCenter(hub.rectTransform, cx, hubY, Hub, Hub);
                var t = MZUI.Label(hub.transform, "Hub label", page == Page.Root ? "x" : "<", 24f, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, false);
                MZUI.Stretch(t.rectTransform, 0f, -2f, 0f, 2f);
                building["Hub"] = MZUI.AddButton(hub, () => { if (Current == Page.Root) Close(); else Show(Page.Root); });
                pages[page] = content;
                pageButtons[page] = building;
                pageBottom[page] = Reach(content);
                content.anchoredPosition3D = PageAway;
            }
            content = null;
            building = null;
        }

        /// <summary>How far below the canvas center a page's lowest part reaches, in canvas millimeters.</summary>
        float Reach(RectTransform page)
        {
            float lowest = 0f;
            var corners = new Vector3[4];
            foreach (var rt in page.GetComponentsInChildren<RectTransform>(true))
            {
                if (rt == page) continue;
                rt.GetWorldCorners(corners);
                foreach (var c in corners) lowest = Mathf.Min(lowest, transform.InverseTransformPoint(c).y);
            }
            return -lowest;
        }

        void BuildRoot(float cx, float cy)
        {
            var theme = MZTheme.Current;
            Petal_("New zone", theme.team, cx - PetalOffset, cy, () => Show(Page.Templates), p =>
            {
                // A 2x2 grid as the zone icon.
                foreach (var r in MZTemplate.T2x2.CellRects())
                {
                    var c = MZUI.Rounded(p, "Cell", Color.white, 3f);
                    c.raycastTarget = false;
                    MZUI.Place(c.rectTransform, 38f + r.x * 56f + 2f, 34f + r.y * 46f + 2f, r.width * 56f - 4f, r.height * 46f - 4f);
                }
            });
            Petal_("Open app", theme.UserColor(MZIds.Alice), cx + PetalOffset, cy, () => Show(Page.Apps), p =>
            {
                // A 3x3 grid of dots as the app icon.
                for (int i = 0; i < 9; i++)
                {
                    var d = MZUI.Circle(p, "Dot", Color.white);
                    d.raycastTarget = false;
                    MZUI.PlaceCenter(d.rectTransform, 44f + (i % 3) * 22f, 44f + (i / 3) * 22f, 13f, 13f);
                }
            });
            // Above the hub: the space around the viewer (the real room or a place).
            Petal_("Space", SpaceColor, cx, cy - PetalOffset, () => Show(Page.Spaces), MountainIcon, labelAbove: true);
        }

        void Petal_(string name, Color color, float x, float y, System.Action press, System.Action<Transform> icon, bool labelAbove = false)
        {
            MZUI.Shadow(content, x, y, Petal, Petal, 16f, 6f, 0.25f);
            var c = MZUI.Circle(content, name, color);
            MZUI.PlaceCenter(c.rectTransform, x, y, Petal, Petal);
            icon(c.transform);
            building[name] = MZUI.AddButton(c, press);
            float ly = labelAbove ? y - Petal * 0.5f - 26f : y + Petal * 0.5f + 26f;
            var l = MZUI.Label(content, name + " label", name, 20f, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, false);
            var bg = MZUI.Rounded(content, name + " label back", new Color(0.12f, 0.14f, 0.17f, 0.7f), 14f);
            MZUI.PlaceCenter(bg.rectTransform, x, ly, 140f, 34f);
            bg.raycastTarget = false;
            l.transform.SetAsLastSibling();
            MZUI.PlaceCenter(l.rectTransform, x, ly, 140f, 34f);
        }

        /// <summary>The Space petal's color, a calm green.</summary>
        public static readonly Color SpaceColor = new Color(0.16f, 0.55f, 0.42f, 1f);

        /// <summary>Draws two white mountains and a sun inside the Space petal (132 mm across, measured from its top-left).</summary>
        static void MountainIcon(Transform p)
        {
            var sun = MZUI.Circle(p, "Sun", Color.white);
            sun.raycastTarget = false;
            MZUI.PlaceCenter(sun.rectTransform, 90f, 46f, 18f, 18f);
            foreach (var (x, size) in new[] { (58f, 40f), (84f, 30f) })
            {
                var m = MZUI.Solid(p, "Mountain", Color.white);
                m.raycastTarget = false;
                MZUI.PlaceCenter(m.rectTransform, x, 86f, size, size);
                m.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            }
            // The lower halves of the two squares hide behind a patch of the petal's color, which leaves two peaks.
            var ground = MZUI.Solid(p, "Ground", SpaceColor);
            ground.raycastTarget = false;
            MZUI.Place(ground.rectTransform, 28f, 86f, 78f, 30f);
            var line = MZUI.Solid(p, "Horizon", Color.white);
            line.raycastTarget = false;
            MZUI.Place(line.rectTransform, 30f, 86f, 74f, 3f);
        }

        readonly Dictionary<string, Image> spaceRings = new Dictionary<string, Image>();

        /// <summary>
        /// The Space page: the real room and the places, as cards in a row above the hub. A card switches the space and
        /// the page stays open, so the viewer can try the next one; the current space has a ring.
        /// </summary>
        void BuildSpaces(float cx, float cy)
        {
            var choices = new List<(string id, string name)> { (null, "Your room") };
            foreach (var p in MZSpaceEnvironment.Places)
                if (world.Environment != null && world.Environment.Has(p.id)) choices.Add((p.id, p.name));
            float y = cy - 165f;
            float total = choices.Count * SpaceCardW + (choices.Count - 1) * SpaceCardGap;
            spaceRings.Clear();
            for (int i = 0; i < choices.Count; i++)
            {
                var (id, name) = choices[i];
                float x = cx - total * 0.5f + SpaceCardW * 0.5f + i * (SpaceCardW + SpaceCardGap);
                MZUI.Shadow(content, x, y, SpaceCardW, SpaceCardH, 12f, 4f, 0.22f);
                var back = MZUI.Rounded(content, "Space back " + name, id == null ? new Color(0.2f, 0.23f, 0.27f, 0.95f) : Color.white, 14f);
                MZUI.PlaceCenter(back.rectTransform, x, y, SpaceCardW, SpaceCardH);
                if (id == null)
                {
                    var t = MZUI.Label(back.transform, "Passthrough", "Passthrough", 17f, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, false);
                    MZUI.Stretch(t.rectTransform);
                }
                else
                {
                    var img = MZUI.Node("Photo", back.transform).gameObject.AddComponent<Image>();
                    img.sprite = MZSpaceEnvironment.Thumb(id, (SpaceCardW - 12f) / (SpaceCardH - 12f));
                    img.raycastTarget = false;
                    MZUI.Place(img.rectTransform, 6f, 6f, SpaceCardW - 12f, SpaceCardH - 12f);
                }
                var ring = MZUI.OutlineThick(content, "Space ring " + name, SpaceColor, 18f);
                ring.raycastTarget = false;
                MZUI.PlaceCenter(ring.rectTransform, x, y, SpaceCardW + 16f, SpaceCardH + 16f);
                spaceRings[id ?? ""] = ring;
                string chosen = id;
                building["Space " + name] = MZUI.AddButton(back, () => ChooseSpace(chosen));
                var l = MZUI.Label(content, "Space name " + name, name, 17f, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, false);
                var bg = MZUI.Rounded(content, "Space name back " + name, new Color(0.12f, 0.14f, 0.17f, 0.7f), 13f);
                bg.raycastTarget = false;
                MZUI.PlaceCenter(bg.rectTransform, x, y + SpaceCardH * 0.5f + 26f, 132f, 30f);
                l.transform.SetAsLastSibling();
                MZUI.PlaceCenter(l.rectTransform, x, y + SpaceCardH * 0.5f + 26f, 132f, 30f);
            }
            Caption("Pick a space", y - SpaceCardH * 0.5f - 34f);
            MarkSpace(world.Environment != null ? world.Environment.Current : null);
        }

        /// <summary>The Space page's choice: switches to the place (null: the real room) and keeps the page open.</summary>
        public void ChooseSpace(string id)
        {
            if (world.Environment == null) return;
            world.Environment.Show(id);
            MarkSpace(id);
        }

        void MarkSpace(string id)
        {
            foreach (var kv in spaceRings)
            {
                var c = SpaceColor;
                c.a = kv.Key == (id ?? "") ? 1f : 0f;
                if (kv.Value.color != c) kv.Value.color = c;
            }
        }

        void BuildTemplates(float cx, float cy)
        {
            var ts = MZTemplates.DuoZoneTemplates;
            for (int i = 0; i < ts.Length; i++)
            {
                float a = Mathf.PI * 0.5f - i * 2f * Mathf.PI / ts.Length;
                float x = cx + Mathf.Cos(a) * Ring, y = cy - Mathf.Sin(a) * Ring;
                var t = ts[i];
                MZUI.Shadow(content, x, y, 104f, 84f, 12f, 4f, 0.22f);
                var back = MZUI.Rounded(content, "Layout back " + t, Color.white, 16f);
                MZUI.PlaceCenter(back.rectTransform, x, y, 104f, 84f);
                var box = MZSpaceZone.LayoutChoice(back.transform, t, true, 10f, 6f, null, 84f, 64f);
                box.raycastTarget = false;
                building["Layout " + t] = MZUI.AddButton(back, () => ChooseTemplate(t));
            }
            Caption("Pick a layout", cy + Ring + 42f + 30f);
        }

        void BuildApps(float cx, float cy)
        {
            // Only the viewer's own apps: other people's windows reach the viewer only when they share them.
            var apps = new List<MZApp>();
            foreach (var a in world.State.Apps) if (a.owner == world.Viewer) apps.Add(a);
            const int cols = 6;
            int rows = (apps.Count + cols - 1) / cols;
            float cellW = ThumbW + ThumbGap, cellH = ThumbH + 26f + ThumbGap;
            float pw = cols * cellW + ThumbGap, ph = rows * cellH + ThumbGap + 40f;
            // The panel sits at the hand, and the hub (back) goes under it.
            float px = cx - pw * 0.5f, py = Mathf.Max(6f, cy - ph * 0.5f - 30f);
            hubY = py + ph + Hub * 0.5f + 12f;
            MZUI.Shadow(content, cx, py + ph * 0.5f, pw, ph, 16f, 6f, 0.25f);
            var panel = MZUI.Rounded(content, "Apps", new Color(1f, 1f, 1f, 0.96f), 20f);
            MZUI.Place(panel.rectTransform, px, py, pw, ph);
            panel.raycastTarget = true;
            var title = MZUI.Label(panel.transform, "Title", "Open an app", 18f, MZTheme.Current.ink, FontStyles.Bold, TextAlignmentOptions.TopLeft, false);
            MZUI.Place(title.rectTransform, 16f, 10f, pw - 32f, 26f);
            appNames.Clear();
            for (int i = 0; i < apps.Count; i++)
            {
                var app = apps[i];
                float x = ThumbGap + (i % cols) * cellW, y = 40f + (i / cols) * cellH;
                var frame = MZUI.Rounded(panel.transform, "App " + app.id, new Color(0f, 0f, 0f, 0.06f), 8f);
                MZUI.Place(frame.rectTransform, x, y, ThumbW, ThumbH);
                var img = MZUI.Node("Thumb", frame.transform).gameObject.AddComponent<Image>();
                img.sprite = MZPanelView.ThumbSprite(app.shot);
                img.preserveAspect = true;
                img.raycastTarget = false;
                MZUI.Place(img.rectTransform, 3f, 3f, ThumbW - 6f, ThumbH - 6f);
                string id = app.id;
                building["App " + id] = MZUI.AddButton(frame, () => ChooseApp(id));
                var l = MZUI.Label(panel.transform, "Name", app.title, 12f, MZTheme.Current.slate, FontStyles.Normal, TextAlignmentOptions.Top, false);
                l.overflowMode = TextOverflowModes.Ellipsis;
                MZUI.Place(l.rectTransform, x, y + ThumbH + 3f, ThumbW, 18f);
                appNames[id] = l;
            }
        }

        void Caption(string text, float y)
        {
            var bg = MZUI.Rounded(content, "Caption back", new Color(0.12f, 0.14f, 0.17f, 0.7f), 14f);
            MZUI.PlaceCenter(bg.rectTransform, W * 0.5f, y, 200f, 32f);
            bg.raycastTarget = false;
            var l = MZUI.Label(content, "Caption", text, 16f, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, false);
            MZUI.PlaceCenter(l.rectTransform, W * 0.5f, y, 200f, 32f);
        }
    }
}
