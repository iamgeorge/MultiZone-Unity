using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace MultiZone.View
{
    /// <summary>
    /// MultiZone Part 1: the spatial system, built on DuoZone's way of working. The room starts empty. A pinch held
    /// on empty space (a held mouse press in the Editor) opens the gesture menu, which makes a zone from one of
    /// DuoZone's six templates or opens a work app as a window. Zones float in the room: the bar under a zone moves
    /// it with its windows, and the knob at its lower right resizes it. Windows float too: a window dropped over a
    /// zone snaps into the cell under its center and takes that cell's size, and a window dropped in empty space stays
    /// there. MultiZone adds the people: each zone shows who can see it and who manages it, and its "..." settings
    /// change who can see it, its template, and who manages it.
    ///
    /// The person using the system is Alice. Bob and Carol exist so that zones can be shared with them; there is no
    /// switch to their views. With story on (MultiZone Part 2), Bob and Carol share zones with Alice, each shared zone
    /// waits until Alice places it, and the AI agent suggests where it goes and points out conflicts (MZSpaceStory).
    /// </summary>
    public sealed class MZSpaceWorld : MonoBehaviour
    {
        [Tooltip("Colors, sprites, and font. The scene builder sets it.")]
        public MZTheme theme;
        [Tooltip("The camera used for facing and raycasts. Falls back to Camera.main.")]
        public Camera viewCamera;
        [Tooltip("MultiZone Part 2: run the story, in which Bob and Carol share with Alice and the AI agent helps. The scene builder sets it.")]
        public bool story;

        /// <summary>The person using the system.</summary>
        public string Viewer { get; private set; } = MZIds.Alice;
        public MZTeamState State { get; private set; }
        public Transform Root { get; private set; }
        public MZSpaceMenu Menu { get; private set; }
        /// <summary>The space around the viewer: the real room or a 360 degree place, chosen on the menu's Space page.</summary>
        public MZSpaceEnvironment Environment { get; private set; }
        public MZSpaceAir Air { get; private set; }
        /// <summary>The middle finger pinch that opens and closes the menu on the headset.</summary>
        public MZSpaceHands Hands { get; private set; }
        public bool IsBuilt => Root != null;

        /// <summary>Part 2 only: the agent's rules (the mediator), its bubble, and the story.</summary>
        public MZMediator Mediator { get; private set; }
        public MZSpaceAgent Agent { get; private set; }
        public MZSpaceStory Story { get; private set; }

        readonly List<string> pending = new List<string>();

        /// <summary>
        /// Zones someone else shared with the viewer that have no place in the room yet. A shared zone appears only
        /// where the viewer puts it (PlaceArrival); in Part 2 the agent asks where.
        /// </summary>
        public IReadOnlyList<string> Pending => pending;
        public bool IsPending(string zoneId) => pending.Contains(zoneId);

        /// <summary>Raised when a zone someone else shared becomes visible to the viewer.</summary>
        public event System.Action<string> ZoneArrived;

        /// <summary>Raised when the viewer finishes moving a zone with its bar.</summary>
        public event System.Action<string> ZoneMovedByViewer;

        readonly Dictionary<string, MZSpaceZone> zones = new Dictionary<string, MZSpaceZone>();
        readonly Dictionary<string, MZSpaceWindow> windows = new Dictionary<string, MZSpaceWindow>();
        bool dirty;

        /// <summary>Where a new zone or window appears when nothing else says: 1.3 m in front of the eye.</summary>
        public const float DefaultDistance = 1.3f;

        public Camera Camera => viewCamera != null ? viewCamera : Camera.main;
        public Vector3 Eye => Camera != null ? Camera.transform.position : MZWorld.ViewerPoint;
        public IEnumerable<MZSpaceZone> Zones => zones.Values;
        public IEnumerable<MZSpaceWindow> Windows => windows.Values;

        void Start()
        {
            if (!IsBuilt) Build();
        }

        void Update()
        {
            FollowHead();
            LogSpeed();
        }

        /// <summary>
        /// On the headset the Main Camera follows the head, so the eye (which way zones and windows face, where the
        /// menu and new windows appear, and how pinch drags turn) is where the person really is. PolySpatial streams
        /// the head pose over Play to Device as an XR HMD device. With no tracked head (the Editor with a mouse), the
        /// camera stays where the scene put it.
        /// </summary>
        void FollowHead()
        {
            var cam = Camera;
            if (cam == null) return;
            var hmd = UnityEngine.InputSystem.InputSystem.GetDevice<UnityEngine.InputSystem.XR.XRHMD>();
            if (hmd == null || !hmd.isTracked.isPressed) return;
            Vector3 p = hmd.centerEyePosition.ReadValue();
            if (p.sqrMagnitude < 1e-6f) return;
            cam.transform.SetPositionAndRotation(p, hmd.centerEyeRotation.ReadValue());
        }

        void OnDestroy()
        {
            if (State != null) State.Changed -= OnChanged;
        }

        /// <summary>Builds the empty room: the gesture layer and the (closed) gesture menu.</summary>
        public void Build()
        {
            if (theme == null) theme = FindAnyObjectByType<MZTheme>();
            MZTheme.Current = theme;
            MZUI.BoldSpacing = MZWorld.SimpleBoldSpacing;
            MZUI.UseInkMaterial = true;
            State = new MZTeamState(story ? MZSimpleScenario.BuildSpaceStorySeed() : MZSimpleScenario.BuildSpaceSeed());
            State.Changed += OnChanged;
            var go = new GameObject("MZ Space");
            Root = go.transform;
            Root.SetParent(transform, false);
            Air = MZSpaceAir.Create(this);
            // Before the menu, whose Space page shows the places.
            Environment = MZSpaceEnvironment.Create(this);
            Menu = MZSpaceMenu.Create(this);
            Hands = MZSpaceHands.Create(this);
            if (story)
            {
                Mediator = new MZMediator(State) { Style = MZMediatorStyle.Simple };
                Agent = MZSpaceAgent.Create(this);
                // Alice's desk is open from the start, straight ahead.
                if (State.Zone(MZSimpleScenario.StoryDesk) != null)
                    zones[MZSimpleScenario.StoryDesk] = MZSpaceZone.Create(this, MZSimpleScenario.StoryDesk, Ahead(MZSpaceMenu.ZoneDistance) + Vector3.down * 0.08f);
                SyncViews();
                Story = gameObject.AddComponent<MZSpaceStory>();
                Story.Begin(this);
            }
            if (Application.isPlaying) PreloadTextures();
        }

        // ------------------------------------------------------------------ views of what the viewer can see

        /// <summary>
        /// Keeps the views in step with what the viewer can see. A zone someone else shared becomes pending until the
        /// viewer places it. A window in a placed zone gets a view in its cell, and a view goes away when the viewer
        /// can no longer see its zone or window.
        /// </summary>
        void SyncViews()
        {
            foreach (var z in State.Zones)
            {
                if (z.isTray) continue;
                bool sees = State.CanSee(Viewer, z);
                if (sees && !zones.ContainsKey(z.id) && !pending.Contains(z.id))
                {
                    pending.Add(z.id);
                    ZoneArrived?.Invoke(z.id);
                }
                else if (!sees)
                {
                    pending.Remove(z.id);
                    if (zones.TryGetValue(z.id, out var gone)) { zones.Remove(z.id); if (gone != null) MZUI.Kill(gone.gameObject); }
                }
            }
            foreach (var kv in zones)
            {
                var z = State.Zone(kv.Key);
                if (z == null || kv.Value == null) continue;
                for (int i = 0; i < z.cells.Count; i++)
                {
                    string appId = z.CellAt(i);
                    if (string.IsNullOrEmpty(appId) || windows.ContainsKey(appId)) continue;
                    var app = State.App(appId);
                    if (app == null || !State.CanView(Viewer, app)) continue;
                    var w = MZSpaceWindow.Create(this, appId, kv.Value.CellCenterWorld(i));
                    windows[appId] = w;
                    w.SnapTo(kv.Value, i, false);
                }
            }
            var lost = new List<string>();
            foreach (var kv in windows)
            {
                var app = State.App(kv.Key);
                if (app == null || !State.CanView(Viewer, app)) lost.Add(kv.Key);
            }
            foreach (var id in lost)
            {
                if (windows.TryGetValue(id, out var w) && w != null) MZUI.Kill(w.gameObject);
                windows.Remove(id);
            }
        }

        /// <summary>Puts a pending shared zone into the room at a point, with its windows in their cells.</summary>
        public MZSpaceZone PlaceArrival(string zoneId, Vector3 center)
        {
            if (!pending.Remove(zoneId) || State.Zone(zoneId) == null) return ZoneFor(zoneId);
            var view = MZSpaceZone.Create(this, zoneId, center);
            zones[zoneId] = view;
            SyncViews();
            PlaceWindowsOf(zoneId);
            dirty = true;
            return view;
        }

        /// <summary>The zone view tells the world the viewer moved it with its bar.</summary>
        public void NoteZoneMoved(string zoneId) => ZoneMovedByViewer?.Invoke(zoneId);

        /// <summary>
        /// Moves each window view into the cell the model has for it, sliding it there when it changed (for example
        /// when the agent shares Alice's email into Carol's zone). A window being dragged is left alone.
        /// </summary>
        void FollowModel()
        {
            foreach (var kv in windows)
            {
                var w = kv.Value;
                if (w == null || w.IsDragging) continue;
                var zone = State.ZoneOf(kv.Key);
                if (zone == null) continue;
                var view = ZoneFor(zone.id);
                int cell = zone.IndexOf(kv.Key);
                if (view == null || cell < 0) continue;
                if (w.SnappedZone != zone.id || w.SnappedCell != cell) w.SnapTo(view, cell, true);
            }
        }

        /// <summary>
        /// Sends every app's thumbnail and full screenshot to the headset in the first frame, so the scene appears
        /// once they have arrived and later nothing is waiting on an image: the Open app page and a new window show at
        /// once. The screenshots are ASTC (about 1.7 MB each, 24 apps, about 43 MB in all), which the headset uses as
        /// they are. Sending them later, while someone works, made the headset fall behind, and Play to Device then
        /// slows the Editor down for seconds. Each image is shown as a nearly clear 1 mm square 5 m under the floor,
        /// and the canvas stays, so the headset keeps the textures for the whole session.
        /// </summary>
        void PreloadTextures()
        {
            preload = MZSpaceZone.NewCanvas(this, "Texture preload", Eye + Vector3.down * 5f, new Vector2(10f, 10f));
            foreach (var app in State.Apps)
            {
                PreloadSprite(MZPanelView.ThumbSprite(app.shot), "Thumb " + app.id);
                PreloadSprite(MZPanelView.ShotTexture(app.shot), "Shot " + app.id);
            }
        }

        Canvas preload;

        void PreloadSprite(Sprite sprite, string name)
        {
            if (sprite == null || preload == null) return;
            var img = MZUI.Node(name, preload.transform).gameObject.AddComponent<UnityEngine.UI.Image>();
            img.sprite = sprite;
            img.raycastTarget = false;
            img.color = new Color(1f, 1f, 1f, 0.004f);
            MZUI.Place(img.rectTransform, 0f, 0f, 1f, 1f);
        }

        // ------------------------------------------------------------------ speed log

        /// <summary>How often the frame rate is written to the Editor log while playing, in seconds.</summary>
        public const float SpeedLogInterval = 5f;
        float speedSince = -1f, slowest;
        int speedFrames;

        /// <summary>
        /// Writes the Editor's frame rate, its slowest frame, and Play to Device's frame limit to the log every few
        /// seconds while playing ("[MZ speed]"). On Vision Pro every Editor frame is one step of delay between the
        /// hand and what the headset shows, so this tells whether the Editor, the network, or the headset is slow.
        /// </summary>
        void LogSpeed()
        {
            if (!Application.isPlaying) return;
            float now = Time.realtimeSinceStartup;
            if (speedSince < 0f) { speedSince = now; speedFrames = 0; slowest = 0f; return; }
            speedFrames++;
            slowest = Mathf.Max(slowest, Time.unscaledDeltaTime);
            if (now - speedSince < SpeedLogInterval) return;
            float fps = speedFrames / (now - speedSince);
            Debug.Log("[MZ speed] " + fps.ToString("0") + " frames per second, slowest frame " + (slowest * 1000f).ToString("0")
                + " ms, frame limit " + Application.targetFrameRate);
            speedSince = now;
            speedFrames = 0;
            slowest = 0f;
        }

        // Pinch drags read touches through EnhancedTouch (see MZDragPlane). PolySpatial also turns it on, but only
        // as a side effect of its UI raycaster, so the world turns it on as well. The calls are counted.
        void OnEnable() => UnityEngine.InputSystem.EnhancedTouch.EnhancedTouchSupport.Enable();
        void OnDisable() => UnityEngine.InputSystem.EnhancedTouch.EnhancedTouchSupport.Disable();

        void OnChanged() => dirty = true;

        /// <summary>Brings the views up to date now instead of at the end of the frame. Tests call it in edit mode.</summary>
        public void FlushNow()
        {
            dirty = true;
            LateUpdate();
        }

        void LateUpdate()
        {
            if (!dirty) return;
            dirty = false;
            SyncViews();
            foreach (var z in zones.Values) if (z != null) z.Refresh();
            FollowModel();
            foreach (var w in windows.Values) if (w != null) w.Refresh();
        }

        /// <summary>Turns a canvas at a position toward the eye, yaw only, as DuoZone's LookAtCamera does.</summary>
        public Quaternion Facing(Vector3 position)
        {
            Vector3 d = position - Eye;
            d.y = 0f;
            return d.sqrMagnitude < 1e-6f ? Quaternion.identity : Quaternion.LookRotation(d.normalized, Vector3.up);
        }

        /// <summary>A point straight ahead of the eye at a distance.</summary>
        public Vector3 Ahead(float distance = DefaultDistance)
        {
            var cam = Camera;
            Vector3 f = cam != null ? cam.transform.forward : Vector3.forward;
            f.y = 0f;
            if (f.sqrMagnitude < 1e-6f) f = Vector3.forward;
            return Eye + f.normalized * distance;
        }

        /// <summary>Makes a zone with a template, managed by the viewer and seen only by them, centered at a point.</summary>
        public MZSpaceZone CreateZoneAt(MZTemplate template, Vector3 center)
        {
            var zone = State.CreateZone(Viewer);
            if (zone == null) return null;
            State.SetZoneTemplate(Viewer, zone.id, template);
            var view = MZSpaceZone.Create(this, zone.id, center);
            zones[zone.id] = view;
            dirty = true;
            return view;
        }

        /// <summary>Opens a work app as a floating window centered at a point, or brings an open one there.</summary>
        public MZSpaceWindow OpenAppAt(string appId, Vector3 center)
        {
            if (State.App(appId) == null) return null;
            if (windows.TryGetValue(appId, out var open) && open != null)
            {
                if (State.ZoneOf(appId) != null) State.Release(Viewer, appId);
                open.Float(center);
                return open;
            }
            var w = MZSpaceWindow.Create(this, appId, center);
            windows[appId] = w;
            dirty = true;
            return w;
        }

        /// <summary>Closes a window: it leaves its zone and disappears until the app is opened again.</summary>
        public void CloseWindow(string appId)
        {
            if (!windows.TryGetValue(appId, out var w)) return;
            if (State.ZoneOf(appId) != null) State.Release(Viewer, appId);
            windows.Remove(appId);
            if (w != null) MZUI.Kill(w.gameObject);
            dirty = true;
        }

        public MZSpaceZone ZoneFor(string zoneId) => zoneId != null && zones.TryGetValue(zoneId, out var z) ? z : null;
        public MZSpaceWindow WindowFor(string appId) => appId != null && windows.TryGetValue(appId, out var w) ? w : null;
        public bool IsOpen(string appId) => windows.ContainsKey(appId);

        /// <summary>Puts every window of a zone back into its cell, after the zone moved, resized, or changed template.</summary>
        public void PlaceWindowsOf(string zoneId)
        {
            var zone = State.Zone(zoneId);
            var view = ZoneFor(zoneId);
            if (zone == null || view == null) return;
            for (int i = 0; i < zone.cells.Count; i++)
            {
                var w = WindowFor(zone.CellAt(i));
                if (w != null && !w.IsDragging) w.SnapTo(view, i, false);
            }
        }

        /// <summary>
        /// Who can see a zone (or a window in it), from the viewer's side: "Private" when only the viewer can, and
        /// otherwise "Shared with Bob", "Shared with Bob and Carol", or "Shared with everyone". A window in no zone is
        /// private.
        /// </summary>
        public static string SharedText(MZTeamState s, string viewer, MZZone zone)
        {
            if (zone == null) return "Private";
            var others = new List<string>();
            foreach (var id in s.AudienceOf(zone)) if (id != viewer) others.Add(id);
            if (others.Count == 0) return "Private";
            if (others.Count >= s.Users.Count - 1) return "Shared with everyone";
            return "Shared with " + s.JoinNames(others);
        }

        /// <summary>A short message in front of the viewer.</summary>
        public void Toast(string text)
        {
            var c = MZSpaceZone.NewCanvas(this, "Toast", Ahead(1.1f) + Vector3.down * 0.25f, new Vector2(700f, 80f));
            MZToast.Show(c.transform, text, new Vector2(350f, 40f), 680f, 20f, 2.2f);
            Destroy(c.gameObject, 3f);
        }
    }
}
