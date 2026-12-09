using System;
using System.Collections.Generic;
using UnityEngine;
using TMPro;
using UnityEngine.UI;

namespace MultiZone.View
{
    /// <summary>
    /// The layout slots. LowerRight holds the activity panel (event log, transcript, Say).
    /// The simple demo uses Left, Center, and Right for the zones, LowerLeft for the demo bar, LowerCenter for the
    /// agent's orb, and LowerRight for its bubble.
    /// </summary>
    public enum MZSlot { Left, Center, Right, UpperLeft, UpperRight, LowerLeft, LowerCenter, LowerRight }

    /// <summary>Full: the 17-step demo in MultiZoneFull.unity. Simple: the two-part demo in MultiZone.unity.</summary>
    public enum MZDemoMode { Full, Simple }

    /// <summary>
    /// The root behaviour of the demo. At Start it creates the story (which creates the MZTeamState and the
    /// MZMediator), builds one world-space canvas per layout slot, and renders the zones, panels, and HUD for the
    /// current viewer. It refreshes whenever MZTeamState.Changed fires (once per frame, in LateUpdate), and it
    /// rebuilds everything with a short fade when the viewer changes or the story replaces the state.
    /// Views hold no state of their own beyond what the model has.
    ///
    /// In Simple mode (MultiZone.unity) the world runs the simple demo's script (MZSimpleScenario): four zones for
    /// each viewer (their private zone, Everyone, and one pair zone for each teammate), the agent's orb and bubble
    /// instead of mediator cards, and the demo bar instead of the HUD. It always follows the step's viewer.
    /// </summary>
    public sealed class MZWorld : MonoBehaviour
    {
        /// <summary>The viewer's head position in the Editor. Canvases turn to face it (yaw only).</summary>
        public static readonly Vector3 ViewerPoint = new Vector3(0f, 1.35f, 0f);

        public const float CanvasScale = 0.001f;
        /// <summary>
        /// Canvases turn (yaw only) toward a point this far behind the viewer, not toward the viewer's eye. The zones
        /// then form a gentle arc: each still turns toward the viewer, by about half the angle, and a flat 16:9 view of
        /// the layout (the Editor, a screenshot, a video) is not stretched into trapezoids at its edges.
        /// </summary>
        public const float FacingDepth = 2.5f;
        const float FootprintTileW = 400f;
        const float FootprintTileGap = 20f;

        // Slot centers and sizes. With the facing rule above, a 60 degree vertical field of view, and a 16:9 frame,
        // these keep every slot inside the frame with at least 29 px between slots (checked by projecting the corners),
        // and the layout is symmetric left to right.
        static readonly Vector3[] SlotCenters =
        {
            new Vector3(-1.00f, 1.30f, 1.62f),  // Left: the viewer's private zone
            new Vector3(0f, 1.30f, 1.70f),      // Center: Project team zone
            new Vector3(1.00f, 1.30f, 1.62f),   // Right: Bob and Carol pair zone, or its footprint
            new Vector3(-0.60f, 1.98f, 1.80f),  // Upper left: plan area
            new Vector3(0.62f, 1.98f, 1.78f),   // Upper right: comparison zone when open
            new Vector3(-1.00f, 0.78f, 1.56f),  // Lower left: footprints of the two other private zones
            new Vector3(0f, 0.815f, 1.40f),     // Lower center: HUD (viewing as, story)
            new Vector3(1.00f, 0.78f, 1.56f),   // Lower right: activity (event log, transcript, Say)
        };

        static readonly Vector2[] SlotSizes =
        {
            new Vector2(860f, 640f),
            new Vector2(960f, 700f),
            new Vector2(860f, 640f),
            new Vector2(920f, 460f),
            new Vector2(1180f, 460f),
            new Vector2(820f, 230f),
            new Vector2(900f, 290f),
            new Vector2(820f, 230f),
        };

        // The simple demo's slots. All three zone columns are 740 mm tall and share their top
        // and bottom edges. The two pair zones share the Right slot. The demo bar keeps its left edge under the left
        // zone (x -0.925) and its top edge 2 degrees below the zones (y 0.955), and grows to the right and downward.
        // The bubble's left edge is at x 0.10, so its canvas is centered 280 mm to the right of that, 10 mm in front
        // of the orb. UpperLeft and UpperRight are not used.
        static readonly Vector3[] SimpleCenters =
        {
            new Vector3(-0.645f, 1.36f, 1.64f), // Left: zones only the viewer sees (their desk)
            new Vector3(0f, 1.36f, 1.70f),      // Center: zones everyone sees
            new Vector3(0.645f, 1.36f, 1.64f),  // Right: zones shared with part of the team
            Vector3.zero,
            Vector3.zero,
            new Vector3(-0.685f, 0.802f, 1.56f),  // Lower left: the demo bar (480 x 306 mm)
            new Vector3(0f, 0.84f, 1.50f),      // Lower center: the agent's orb
            new Vector3(0.38f, 0.84f, 1.49f),   // Lower right: the agent's bubble
        };

        static readonly Vector2[] SimpleSizes =
        {
            new Vector2(560f, 740f),
            new Vector2(640f, 740f),
            new Vector2(560f, 740f),
            Vector2.zero,
            Vector2.zero,
            new Vector2(MZGuidePanel.W, MZGuidePanel.H),
            new Vector2(MZOrbView.CanvasSize, MZOrbView.CanvasSize),
            new Vector2(560f, 300f),
        };

        /// <summary>
        /// The simple demo tightens bold text by this much (in hundredths of an em). LiberationSans has no bold face, so
        /// TextMeshPro thickens the letters and adds 0.07 em after each one, which made bold words look spread out
        /// next to the mockups. The full demo keeps the default.
        /// </summary>
        public const float SimpleBoldSpacing = -3.5f;

        /// <summary>A pair zone in the simple demo's Right slot is this tall, and the second one starts this far down.</summary>
        public const float PairZoneH = 360f, PairZoneStep = 380f;

        [Tooltip("Colors, sprites, and font. The scene builder sets it.")]
        public MZTheme theme;
        [Tooltip("The camera used for facing, raycasts, and screenshots. Falls back to Camera.main.")]
        public Camera viewCamera;
        [Tooltip("The simple demo as a free system (MultiZone Part 1): no guide, no agent, and a New zone button. Off: Part 2, the guided agent demo.")]
        public bool freePlay = false;
        [Tooltip("Whose view is shown first.")]
        public string startViewer = MZIds.Alice;
        [Tooltip("When a story step names a viewer, switch to that viewer.")]
        public bool followStoryViewer = true;
        [Tooltip("Simple: the two-part demo (zones and the agent). Full: the 17-step demo. The scene builder sets it.")]
        public MZDemoMode mode = MZDemoMode.Full;

        /// <summary>True in the simple demo.</summary>
        public bool IsSimple => mode == MZDemoMode.Simple;
        /// <summary>The simple demo: the agent's orb, or null.</summary>
        public MZOrbView Orb { get; private set; }
        /// <summary>The simple demo: the agent's bubble, or null.</summary>
        public MZCaptionView Caption { get; private set; }
        /// <summary>The simple demo: the demo bar and step runner, or null.</summary>
        public MZGuidePanel Guide { get; private set; }
        /// <summary>MZTime.Now at the last drop of a window (a drag, a picker choice, or a share from the bubble).</summary>
        public float LastDropTime { get; private set; } = -100f;

        public MZStory Story { get; private set; }
        public MZTeamState State => Story != null ? Story.State : null;
        public MZMediator Mediator => Story != null ? Story.Mediator : null;
        public string Viewer { get; private set; }
        public bool IsBuilt { get; private set; }
        public Transform Root { get; private set; }
        public MZHud Hud { get; private set; }
        public Camera Camera => viewCamera != null ? viewCamera : Camera.main;

        /// <summary>Fires after every refresh or rebuild of the views.</summary>
        public event Action Refreshed;
        /// <summary>Fires when the viewer changes.</summary>
        public event Action ViewerChanged;

        readonly Dictionary<MZSlot, Canvas> canvases = new Dictionary<MZSlot, Canvas>();
        readonly Dictionary<MZSlot, List<MZZoneView>> slotViews = new Dictionary<MZSlot, List<MZZoneView>>();
        readonly Dictionary<string, MZPanelView> panels = new Dictionary<string, MZPanelView>();
        Transform holding;
        RectTransform banner;
        MZTeamState bound;
        bool dirty;
        bool needsRebuild;
        bool viewerBannerDue;

        /// <summary>How long the "Now viewing as" banner stays after a viewer change, fade in and out included.</summary>
        public const float BannerTime = 1.5f;
        public const int BannerSortingOrder = 45;

        public static Vector3 SlotCenter(MZSlot slot) => SlotCenters[(int)slot];
        public static Vector2 SlotSize(MZSlot slot) => SlotSizes[(int)slot];

        /// <summary>The center of a slot in a mode. SlotCenter gives the full demo's.</summary>
        public static Vector3 SlotCenterFor(MZDemoMode mode, MZSlot slot) => mode == MZDemoMode.Simple ? SimpleCenters[(int)slot] : SlotCenters[(int)slot];
        public static Vector2 SlotSizeFor(MZDemoMode mode, MZSlot slot) => mode == MZDemoMode.Simple ? SimpleSizes[(int)slot] : SlotSizes[(int)slot];
        /// <summary>True when a mode uses a slot. The simple demo does not use UpperLeft and UpperRight.</summary>
        public static bool HasSlot(MZDemoMode mode, MZSlot slot) => mode != MZDemoMode.Simple || (slot != MZSlot.UpperLeft && slot != MZSlot.UpperRight);
        /// <summary>The size of a slot in this world's mode.</summary>
        public Vector2 SlotSizeOf(MZSlot slot) => SlotSizeFor(mode, slot);

        // ------------------------------------------------------------------ lifecycle

        void Start()
        {
            if (!IsBuilt) BuildNow();
        }

        void LateUpdate()
        {
            FlushNow();
        }

        void OnDestroy()
        {
            Unbind();
            if (Story != null)
            {
                Story.Rebuilt -= OnStoryRebuilt;
                Story.StepChanged -= OnStepChanged;
            }
        }

        /// <summary>
        /// Creates the story, the state, and the mediator if needed, builds every canvas, and renders the current
        /// viewer. Works in edit mode too (no tweens, and the objects are not saved with the scene).
        /// </summary>
        public void BuildNow()
        {
            if (IsBuilt) Teardown();
            if (theme == null) theme = FindAnyObjectByType<MZTheme>();
            if (theme == null) throw new InvalidOperationException("MZWorld needs an MZTheme. Run MultiZone > Build Scenes.");
            MZTheme.Current = theme;
            MZUI.BoldSpacing = IsSimple ? SimpleBoldSpacing : 0f;
            MZUI.UseInkMaterial = IsSimple;

            if (Story == null)
            {
                IsFree = IsSimple && freePlay;
                Story = IsSimple ? new MZStory(IsFree ? MZSimpleScenario.FreeScript : MZSimpleScenario.Script) : new MZStory();
                Story.Rebuilt += OnStoryRebuilt;
                Story.StepChanged += OnStepChanged;
            }
            if (IsSimple) followStoryViewer = true;
            if (string.IsNullOrEmpty(Viewer))
            {
                var first = IsSimple && Story.CurrentStep != null ? Story.CurrentStep.viewAs : null;
                Viewer = !string.IsNullOrEmpty(first) ? first : (State.User(startViewer) != null ? startViewer : MZIds.Alice);
            }
            Bind(State);

            var rootGo = new GameObject("MZ Runtime");
            if (!Application.isPlaying) rootGo.hideFlags = HideFlags.DontSave;
            Root = rootGo.transform;
            Root.SetParent(transform, false);
            foreach (MZSlot slot in Enum.GetValues(typeof(MZSlot)))
                if (HasSlot(mode, slot)) canvases[slot] = CreateCanvas(slot);

            // Panels wait here while their zone view is rebuilt. It sits under a canvas, so the nested canvases of
            // panels and cards never become root canvases, even for a moment.
            holding = MZUI.Node("Holding", canvases[MZSlot.Center].transform);
            // Killed objects wait here, hidden, until the end of the frame (MZUI.Kill), for the same reason.
            var trash = MZUI.Node("Trash", canvases[MZSlot.Center].transform);
            trash.gameObject.SetActive(false);
            MZUI.Trash = trash;

            if (IsSimple)
            {
                var barRoot = (RectTransform)canvases[MZSlot.LowerLeft].transform;
                Guide = barRoot.gameObject.AddComponent<MZGuidePanel>();
                Guide.Bind(this, barRoot);
                if (!IsFree)
                {
                    Orb = MZOrbView.Create(this, (RectTransform)canvases[MZSlot.LowerCenter].transform);
                    Caption = MZCaptionView.Create(this, (RectTransform)canvases[MZSlot.LowerRight].transform);
                }
            }
            else
            {
                var hudRoot = (RectTransform)canvases[MZSlot.LowerCenter].transform;
                Hud = hudRoot.gameObject.AddComponent<MZHud>();
                Hud.Bind(this, hudRoot, (RectTransform)canvases[MZSlot.LowerRight].transform);
            }

            IsBuilt = true;
            needsRebuild = false;
            dirty = false;
            RebuildAll(false);
        }

        /// <summary>Destroys everything BuildNow made and stops listening to the state. The story is kept.</summary>
        public void Teardown()
        {
            Unbind();
            foreach (var list in slotViews.Values) list.Clear();
            slotViews.Clear();
            panels.Clear();
            canvases.Clear();
            Hud = null;
            Guide = null;
            Orb = null;
            Caption = null;
            banner = null;
            MZUI.Trash = null;
            if (Root != null) MZUI.Kill(Root.gameObject);
            Root = null;
            holding = null;
            IsBuilt = false;
        }

        /// <summary>Applies a pending refresh or rebuild now. LateUpdate calls it every frame.</summary>
        public void FlushNow()
        {
            if (!IsBuilt) return;
            if (needsRebuild)
            {
                needsRebuild = false;
                dirty = false;
                RebuildAll(Application.isPlaying);
                if (viewerBannerDue) ShowViewerBanner();
                viewerBannerDue = false;
            }
            else if (dirty)
            {
                dirty = false;
                Refresh();
            }
        }

        /// <summary>Asks for a refresh at the end of this frame (or at the next FlushNow in edit mode).</summary>
        public void MarkDirty() => dirty = true;

        /// <summary>Shows the workspace as another teammate. The views rebuild with a short fade.</summary>
        public void SetViewer(string userId)
        {
            if (State == null || State.User(userId) == null || userId == Viewer) return;
            Viewer = userId;
            needsRebuild = true;
            viewerBannerDue = true;
            ViewerChanged?.Invoke();
            if (!Application.isPlaying) FlushNow();
        }

        // ------------------------------------------------------------------ state binding

        void Bind(MZTeamState s)
        {
            if (bound == s) return;
            Unbind();
            bound = s;
            if (bound != null) bound.Changed += OnStateChanged;
        }

        void Unbind()
        {
            if (bound != null) bound.Changed -= OnStateChanged;
            bound = null;
        }

        void OnStateChanged() => dirty = true;

        /// <summary>True when the simple demo runs as a free system (MultiZone Part 1).</summary>
        public bool IsFree { get; private set; }

        void OnStoryRebuilt()
        {
            Bind(State);
            needsRebuild = true;
        }

        void OnStepChanged()
        {
            dirty = true;
            var step = Story != null ? Story.CurrentStep : null;
            if (followStoryViewer && step != null && !string.IsNullOrEmpty(step.viewAs) && step.viewAs != Viewer && State.User(step.viewAs) != null)
            {
                Viewer = step.viewAs;
                needsRebuild = true;
                viewerBannerDue = true;
                ViewerChanged?.Invoke();
            }
        }

        // ------------------------------------------------------------------ canvases

        Canvas CreateCanvas(MZSlot slot)
        {
            var go = new GameObject("Canvas " + slot, typeof(RectTransform));
            go.layer = MZUI.UILayer;
            var rt = (RectTransform)go.transform;
            rt.SetParent(Root, false);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = Camera;
            go.AddComponent<GraphicRaycaster>();
            go.AddComponent<CanvasGroup>();

            rt.sizeDelta = SlotSizeFor(mode, slot);
            rt.pivot = new Vector2(0.5f, 0.5f);
            Vector3 pos = SlotCenterFor(mode, slot);
            rt.position = pos;
            rt.localScale = Vector3.one * CanvasScale;
            rt.rotation = FacingRotation(pos);
            return canvas;
        }

        /// <summary>Turns a canvas at a position toward the viewer, yaw only: it faces a point FacingDepth behind the viewer's eye.</summary>
        public Quaternion FacingRotation(Vector3 position)
        {
            Vector3 eye = Camera != null ? Camera.transform.position : ViewerPoint;
            Vector3 d = position - (eye + Vector3.back * FacingDepth);
            d.y = 0f;
            return d.sqrMagnitude < 1e-6f ? Quaternion.identity : Quaternion.LookRotation(d.normalized, Vector3.up);
        }

        public Canvas CanvasFor(MZSlot slot) => canvases.TryGetValue(slot, out var c) ? c : null;

        // ------------------------------------------------------------------ lookups for later stages

        /// <summary>The full (not footprint) view of a zone, or null when the viewer does not see it.</summary>
        public MZZoneView ZoneViewFor(string zoneId)
        {
            foreach (var list in slotViews.Values)
                foreach (var v in list)
                    if (v != null && !v.IsFootprint && v.ZoneId == zoneId) return v;
            return null;
        }

        /// <summary>Every zone view currently shown, including footprints.</summary>
        public List<MZZoneView> ZoneViews()
        {
            var all = new List<MZZoneView>();
            foreach (var list in slotViews.Values) foreach (var v in list) if (v != null) all.Add(v);
            return all;
        }

        /// <summary>The panel for a cell content (an app id, or "view:" plus an app id), or null.</summary>
        public MZPanelView PanelFor(string key) => key != null && panels.TryGetValue(key, out var p) && p != null ? p : null;

        public IEnumerable<MZPanelView> Panels => panels.Values;

        // ------------------------------------------------------------------ rendering

        void RebuildAll(bool fade)
        {
            MZTheme.Current = theme;
            MZUI.BoldSpacing = IsSimple ? SimpleBoldSpacing : 0f;
            MZUI.UseInkMaterial = IsSimple;
            // A viewer change closes the bubble at once, and the orb takes the new viewer's state.
            if (Caption != null) Caption.CloseNow();
            foreach (var p in panels.Values) if (p != null) MZUI.Kill(p.gameObject);
            panels.Clear();
            foreach (var list in slotViews.Values) foreach (var v in list) if (v != null) MZUI.Kill(v.gameObject);
            slotViews.Clear();
            Refresh();
            if (Orb != null) Orb.Snap();
            if (fade)
                foreach (var c in canvases.Values)
                    if (c != null) MZTween.Fade(c.GetComponent<CanvasGroup>(), 0f, 1f, MZTween.FadeTime);
        }

        struct Want
        {
            public MZZone zone;
            public bool footprint;
            public float x, y;
            public Vector2 size;
        }

        /// <summary>Brings every view in line with the state for the current viewer.</summary>
        public void Refresh()
        {
            var s = State;
            if (!IsBuilt || s == null) return;
            MZTheme.Current = theme;
            if (s.User(Viewer) == null) Viewer = MZIds.Alice;

            // 1. Which zone each slot shows.
            var want = new Dictionary<MZSlot, List<Want>>();
            if (IsSimple) WantSimple(s, want);
            else WantFull(s, want);

            // 2. Keep views that still match, and park the panels of views that go away so they can animate.
            foreach (MZSlot slot in Enum.GetValues(typeof(MZSlot)))
            {
                if (slot == MZSlot.LowerCenter || slot == MZSlot.LowerRight) continue;
                if (IsSimple && slot == MZSlot.LowerLeft) continue;
                if (!canvases.ContainsKey(slot)) continue;
                if (!slotViews.TryGetValue(slot, out var have)) slotViews[slot] = have = new List<MZZoneView>();
                want.TryGetValue(slot, out var need);
                need = need ?? new List<Want>();
                for (int i = 0; i < Mathf.Max(have.Count, need.Count); i++)
                {
                    var view = i < have.Count ? have[i] : null;
                    bool keep = view != null && i < need.Count && view.Key == MZZoneView.BuildKey(need[i].zone, need[i].footprint, need[i].size);
                    if (keep) continue;
                    if (view != null)
                    {
                        ParkPanels(view);
                        MZUI.Kill(view.gameObject);
                    }
                    if (i < need.Count)
                    {
                        var n = need[i];
                        var created = MZZoneView.Create(this, canvases[slot].transform, n.zone, n.x, n.y, n.size, n.footprint);
                        if (i < have.Count) have[i] = created; else have.Add(created);
                    }
                }
                if (have.Count > need.Count) have.RemoveRange(need.Count, have.Count - need.Count);
                foreach (var v in have) v.Refresh(s, Viewer);
            }

            RefreshPanels(s);
        }

        /// <summary>The full demo's slots: the private zone, Project, the pair zone or its footprint, the plan area, a comparison zone, and the footprints of the other private zones.</summary>
        void WantFull(MZTeamState s, Dictionary<MZSlot, List<Want>> want)
        {
            AddFull(want, MZSlot.Left, s.PrivateZoneOf(Viewer));
            AddFull(want, MZSlot.Center, s.Zone(MZIds.TeamProject));
            var pair = s.Zone(MZIds.PairBC);
            if (pair != null)
            {
                // An outsider sees a footprint as large as the zone, so the room keeps its shape when the viewer changes.
                if (s.CanSee(Viewer, pair)) AddFull(want, MZSlot.Right, pair);
                else Add(want, MZSlot.Right, new Want { zone = pair, footprint = true, x = 0f, y = 0f, size = SlotSize(MZSlot.Right) });
            }
            AddFull(want, MZSlot.UpperLeft, s.Zone(MZIds.PlanZone));
            MZZone comparison = null;
            foreach (var z in s.Comparisons()) if (s.CanSee(Viewer, z)) comparison = z;
            AddFull(want, MZSlot.UpperRight, comparison);
            int tile = 0;
            foreach (var u in s.Users)
            {
                if (u.id == Viewer) continue;
                var z = s.PrivateZoneOf(u.id);
                if (z == null) continue;
                Add(want, MZSlot.LowerLeft, new Want { zone = z, footprint = true, x = tile * (FootprintTileW + FootprintTileGap), y = 0f, size = new Vector2(FootprintTileW, SlotSize(MZSlot.LowerLeft).y) });
                tile++;
            }
        }

        /// <summary>
        /// The simple demo's slots: the viewer's private zone on the left, Everyone in the middle, and on the right
        /// one pair zone for each teammate, in alphabetical order. A viewer never sees a zone they are not in, not even
        /// as an outline.
        /// </summary>
        void WantSimple(MZTeamState s, Dictionary<MZSlot, List<Want>> want)
        {
            // Every zone is the same kind of thing, so the columns follow from who can see each zone: zones only the
            // viewer can see on the left, zones everyone can see in the middle, and the rest on the right. Several
            // zones in one column share its height.
            var left = new List<MZZone>();
            var center = new List<MZZone>();
            var right = new List<MZZone>();
            if (IsFree)
            {
                // The free system: the tray on the left, and the zones the person made in the middle and on the
                // right, two per column, in the order they were made.
                int k = 0;
                foreach (var z in s.Zones)
                {
                    if (!s.CanSee(Viewer, z)) continue;
                    if (z.isTray) { left.Add(z); continue; }
                    if (k++ % 4 < 2) center.Add(z); else right.Add(z);
                }
                Stack(want, MZSlot.Left, left);
                Stack(want, MZSlot.Center, center);
                Stack(want, MZSlot.Right, right);
                return;
            }
            foreach (var z in s.Zones)
            {
                if (z.kind == MZZoneKind.Comparison || z.kind == MZZoneKind.Plan || !s.CanSee(Viewer, z)) continue;
                int n = s.AudienceOf(z).Count;
                if (n <= 1) left.Add(z);
                else if (n >= s.Users.Count) center.Add(z);
                else right.Add(z);
            }
            right.Sort((a, b) => string.CompareOrdinal(s.ZoneTitleFor(Viewer, a), s.ZoneTitleFor(Viewer, b)));
            Stack(want, MZSlot.Left, left);
            Stack(want, MZSlot.Center, center);
            Stack(want, MZSlot.Right, right);
        }

        /// <summary>The gap between zones stacked in one column of the simple demo, in millimeters.</summary>
        public const float StackGap = 20f;

        void Stack(Dictionary<MZSlot, List<Want>> want, MZSlot slot, List<MZZone> zones)
        {
            if (zones.Count == 0) return;
            var full = SlotSizeOf(slot);
            float h = (full.y - (zones.Count - 1) * StackGap) / zones.Count;
            float y = 0f;
            foreach (var z in zones)
            {
                Add(want, slot, new Want { zone = z, footprint = false, x = 0f, y = y, size = new Vector2(full.x, h) });
                y += h + StackGap;
            }
        }

        void RefreshPanels(MZTeamState s)
        {
            // 3. Panels for every cell of every zone the viewer can see.
            var seen = new HashSet<string>();
            foreach (var list in slotViews.Values)
            {
                foreach (var view in list)
                {
                    if (view == null || view.IsFootprint) continue;
                    var zone = s.Zone(view.ZoneId);
                    if (zone == null || !s.CanSee(Viewer, zone)) continue;
                    for (int i = 0; i < zone.cells.Count && i < view.CellCount; i++)
                    {
                        string key = zone.CellAt(i);
                        if (MZIds.IsEmpty(key)) continue;
                        var app = s.App(MZIds.AppInCell(key));
                        if (app == null) continue;
                        // A view shows another person's window, so it is shown only while every teammate can see that window.
                        if (MZIds.IsView(key) && !s.IsVisibleToAll(app)) continue;
                        seen.Add(key);
                        bool fresh = !panels.TryGetValue(key, out var panel) || panel == null;
                        if (fresh)
                        {
                            panel = MZPanelView.Create(this, key);
                            panels[key] = panel;
                        }
                        panel.Place(view, i, !fresh);
                        var ctx = new MZBodyContext
                        {
                            state = s,
                            viewer = Viewer,
                            zone = zone,
                            isView = MZIds.IsView(key),
                            highlightKeys = IsSimple ? new HashSet<string>() : MZPanelView.HighlightKeys(s, Viewer, app, zone),
                            onDecisionButton = OnDecisionButton,
                            onPlanButton = OnPlanButton,
                            changedKey = MZPanelView.UpdatedNow(s, app) ? app.lastChangedKey : null,
                        };
                        panel.Render(s, ctx);
                        if (fresh && Application.isPlaying) MZTween.Fade(panel.Group, 0f, 1f, MZTween.FadeTime);
                    }
                }
            }

            var gone = new List<string>();
            foreach (var kv in panels) if (!seen.Contains(kv.Key)) gone.Add(kv.Key);
            foreach (var key in gone)
            {
                if (panels[key] != null) MZUI.Kill(panels[key].gameObject);
                panels.Remove(key);
            }
            MZUI.Clear(holding);

            if (IsSimple)
            {
                // 4. The agent: the bubble keeps in step with the line, the orb reads the viewer's state, and the two
                // windows the open line is about glow.
                if (Caption != null) Caption.Refresh();
                if (Orb != null) Orb.Refresh();
                ApplyGlows(s);
                if (Guide != null) Guide.Refresh();
                Refreshed?.Invoke();
                return;
            }

            // 4. Mediator cards: only the viewer's own open cards, each on the panel of the window it is about.
            var cardsByApp = new Dictionary<string, List<MZCard>>();
            foreach (var c in s.CardsFor(Viewer, true))
            {
                if (string.IsNullOrEmpty(c.anchorAppId)) continue;
                // A second guard behind the mediator's own check: a card whose text fails the privacy rule right now is never shown.
                if (MZMediator.FindPrivacyLeak(s, c) != null) continue;
                if (!cardsByApp.TryGetValue(c.anchorAppId, out var list)) cardsByApp[c.anchorAppId] = list = new List<MZCard>();
                list.Add(c);
            }
            foreach (var kv in panels)
            {
                if (kv.Value == null) continue;
                List<MZCard> forPanel = null;
                if (!kv.Value.IsView) cardsByApp.TryGetValue(kv.Key, out forPanel);
                kv.Value.RenderCards(s, Mediator, forPanel);
            }

            if (Hud != null) Hud.Refresh();
            Refreshed?.Invoke();
        }

        /// <summary>
        /// A banner in front of the Project zone for 1.5 s after the viewer changes: "Now viewing as Carol", with the
        /// name in her color. It runs on tweens, so the PlayMode tests wait for it to end before a screenshot.
        /// </summary>
        void ShowViewerBanner()
        {
            if (!Application.isPlaying || State == null) return;
            var canvas = CanvasFor(MZSlot.Center);
            var user = State.User(Viewer);
            if (canvas == null || user == null) return;
            if (banner != null) MZUI.Kill(banner.gameObject);
            var th = theme;
            var rt = MZUI.Node("Viewer banner", canvas.transform);
            MZUI.Overlay(rt.gameObject, BannerSortingOrder, false);
            var g = rt.gameObject.AddComponent<CanvasGroup>();
            g.blocksRaycasts = false;
            g.interactable = false;
            Color name = MZTheme.Tint(th.UserColor(Viewer), 0.25f);
            var bg = MZUI.Rounded(rt, "Background", MZPalette.Hex("243042"), 18f);
            var edge = MZUI.Outline(bg.transform, "Edge", th.UserColor(Viewer), 12f);
            MZUI.Stretch(edge.rectTransform);
            var label = MZUI.Label(bg.transform, "Text", "Now viewing as <color=#" + ColorUtility.ToHtmlStringRGB(name) + ">" + MZUI.NoParse(user.name) + "</color>",
                24f, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, false, true);
            float w = Mathf.Ceil(MZUI.MeasureWidth(label)) + 64f, h = 64f;
            MZUI.Stretch(bg.rectTransform);
            MZUI.Stretch(label.rectTransform);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition3D = new Vector3(0f, 0f, -40f);
            banner = rt;
            const float fadeIn = 0.15f, fadeOut = 0.3f;
            MZTween.Fade(g, 0f, 1f, fadeIn, () =>
                MZTween.Alpha(g, 1f, BannerTime - fadeIn - fadeOut, () =>
                    MZTween.Alpha(g, 0f, fadeOut, () => { if (rt != null) MZUI.Kill(rt.gameObject); })));
        }

        /// <summary>While the bubble speaks a line, the viewer's window and the shared window it is about glow.</summary>
        void ApplyGlows(MZTeamState s)
        {
            string a = null, b = null;
            if (Caption != null && Caption.HasLine)
            {
                var c = s.Card(Caption.CardId);
                if (c != null) { a = c.anchorAppId; b = c.otherAppId; }
            }
            foreach (var p in panels.Values)
                if (p != null) p.SetGlow(!p.IsView && (p.AppId == a || p.AppId == b));
        }

        /// <summary>
        /// The line the viewer hears now: their open card that shows in full (each person has one at a time), when it
        /// passes both privacy checks (long strings and numbers). Null when there is none.
        /// </summary>
        public MZCard LineFor(string viewer)
        {
            var s = State;
            if (s == null) return null;
            MZCard any = null;
            foreach (var c in s.CardsFor(viewer, true))
            {
                if (MZMediator.FindSimpleLeak(s, c) != null) continue;
                if (!c.collapsed) return c;
                if (any == null) any = c;
            }
            return any;
        }

        /// <summary>A window was dropped (by a drag, a picker choice, or a share). The bubble waits 1.5 s after it.</summary>
        public void NoteDrop() => LastDropTime = MZTime.Now;

        /// <summary>True while the viewer drags a window, by hand or in a scripted drag.</summary>
        public bool AnyDragging
        {
            get
            {
                foreach (var p in panels.Values) if (p != null && p.IsDragging) return true;
                return false;
            }
        }

        /// <summary>True while a "Share with" picker or a "Change to" card is open.</summary>
        public bool AnyPopupOpen
        {
            get
            {
                foreach (var p in panels.Values) if (p != null && (p.SharePicker != null || p.ValuePicker != null)) return true;
                return false;
            }
        }

        /// <summary>Closes the pickers on every window but one, so only one picker is open at a time.</summary>
        public void CloseOtherPopups(MZPanelView keep)
        {
            foreach (var p in panels.Values) if (p != null && p != keep) p.ClosePopups();
        }

        static void Add(Dictionary<MZSlot, List<Want>> want, MZSlot slot, Want w)
        {
            if (!want.TryGetValue(slot, out var list)) want[slot] = list = new List<Want>();
            list.Add(w);
        }

        /// <summary>A zone that fills its slot, at the slot size of this world's mode.</summary>
        void AddFull(Dictionary<MZSlot, List<Want>> want, MZSlot slot, MZZone zone)
        {
            if (zone == null) return;
            Add(want, slot, new Want { zone = zone, footprint = false, x = 0f, y = 0f, size = SlotSizeOf(slot) });
        }

        void ParkPanels(MZZoneView view)
        {
            if (view == null || view.PanelLayer == null) return;
            for (int i = view.PanelLayer.childCount - 1; i >= 0; i--)
            {
                var child = view.PanelLayer.GetChild(i);
                var p = child.GetComponent<MZPanelView>();
                if (p == null) continue;
                child.SetParent(holding, true);
            }
        }

        void OnDecisionButton(string decisionId, string button, int stepIndex)
        {
            if (Mediator == null) return;
            Mediator.PressDecision(decisionId, button, Viewer, stepIndex);
        }

        void OnPlanButton(string itemId, string button)
        {
            if (Mediator == null) return;
            Mediator.PressPlan(itemId, button, Viewer);
        }

        /// <summary>The zone view that shows a zone in full, with its comparison controls when it is a comparison zone.</summary>
        public MZComparisonView ComparisonViewFor(string zoneId)
        {
            var v = ZoneViewFor(zoneId);
            return v != null ? v.Comparison : null;
        }

        /// <summary>Turns "Follow story" on or off. Turning it on switches to the current step's viewer.</summary>
        public void SetFollowStory(bool on)
        {
            followStoryViewer = on;
            var step = Story != null ? Story.CurrentStep : null;
            if (on && step != null && !string.IsNullOrEmpty(step.viewAs)) SetViewer(step.viewAs);
            MarkDirty();
            if (!Application.isPlaying) FlushNow();
        }
    }
}
