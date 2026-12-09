using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MultiZone.View
{
    /// <summary>
    /// One app window: a white rounded panel with a soft shadow, a header row (cell number, owner, title, and a chip
    /// that says who can see the window: "only you", "everyone", "you and Carol", or "view"), and a body from
    /// MZAppBodies. A window that changed at the current story time shows a teal "updated 10:15" badge on its top edge. A read-only view shows a "view of Project, cell 2"
    /// badge. In comparison zones the source note appears under the window.
    /// The panel is keyed by its cell content (an app id or "view:" plus an app id), so a window that moves keeps
    /// its panel and animates to the new cell.
    ///
    /// Dragging: only the window's owner can drag it. The drag plane is fixed at pointer down
    /// (MZDragPlane, ported from DuoZone). The pointer is read from the world position of its raycast hit, so the drag
    /// does not depend on which camera a raycaster uses (see MZDragPlane). While dragging, the panel comes 20 mm
    /// toward the viewer, grows 4%, turns to face the viewer, and draws above the other canvases, and the cell under
    /// the panel's center lights up. The lifted panel still receives raycasts, so the pointer's hit stays on it. A label
    /// on the lifted window says what the drop will do ("Share with everyone", "Share with Carol", "Move back to
    /// private", "Add to comparison"), and its chip shows who will see it there.
    /// On release the panel calls MZTeamState.TryMove and then animates into the new cell, or back to its old cell
    /// when the move was refused. Anyone else who tries to drag it sees a short toast such as "Only Carol can move
    /// this window".
    ///
    /// uGUI starts a drag only after the pointer moves EventSystem.pixelDragThreshold pixels. For a Vision Pro pinch,
    /// which reaches uGUI as a touch, those pixels belong to PolySpatial's hidden orthographic camera, which shows
    /// 10 m over the height of the Game view, so 10 pixels would mean about 9 cm of hand movement. The panel turns
    /// the threshold off for a touch pointer (OnInitializePotentialDrag), so the window lifts on the first movement.
    /// A mouse keeps the threshold. A press on a button inside the window goes to that button's MZDragSink, which
    /// keeps the threshold, so a small hand movement during a pinch on a button still counts as a click.
    ///
    /// The panel also hosts the viewer's mediator cards about its window (MZCardView) and its toasts.
    ///
    /// In the simple demo (MZWorld.mode Simple) a window is 380 x 260 mm with an icon tile in the owner's color, the
    /// title, and one big value. Its footer has the audience label ("Only you", "Everyone", "You and Carol"), which on
    /// the viewer's own windows opens the "Share with" picker. A pinch on the big value of the viewer's own talk length
    /// window opens the "Change to" card. While the agent's bubble speaks about a window, the window glows. A pill on a
    /// lifted window says who will see it after the drop ("Everyone will see this"), and PlayScriptedDrag shows the same
    /// drag for the guided run.
    /// </summary>
    public sealed class MZPanelView : MonoBehaviour, IPointerDownHandler, IInitializePotentialDragHandler, IDragHandler, IPointerUpHandler
    {
        public const float HeaderH = 46f;
        public const float Radius = 10f;
        public const float BodyPadX = 14f;
        public const float BodyPadTop = 10f;
        public const float BodyPadBottom = 12f;
        public const float BadgeH = 26f;
        public const float ChipH = 26f;
        public const float ChipText = 16f;
        /// <summary>The "updated 10:15" badge sits centered on the window's top edge, this tall.</summary>
        public const float UpdatedH = 24f;
        /// <summary>The coral ring around a window with a card sits this far outside the window's edge. Its stroke is a quarter of its radius.</summary>
        public const float RingGap = 4f;
        /// <summary>How far a card may reach below its window. Panels in a grid are 26 mm apart and the first card on a window starts 12 mm down, so cards on stacked windows never overlap.</summary>
        public const float CardOverhang = 30f;

        // The simple demo
        public const float SimplePad = 16f;
        public const float SimpleRadius = 16f;
        public const float TileSize = 48f;
        public const float TileIconSize = 30f;
        public const float SimpleTitleSize = 24f;
        public const float SimpleTitleMin = 20f;
        /// <summary>A long title shrinks on one line down to this size, and below it takes two lines at SimpleTitleMin.</summary>
        public const float SimpleTitleOneLineMin = 22f;
        public const float OwnerAvatarSize = 36f;
        public const float AudienceH = 52f;
        /// <summary>
        /// The audience label's pinch target reaches this far past the 52 mm label on each side, so it is 72 mm tall,
        /// about 2.3 degrees at the zones' 1.7 to 1.8 m. The label itself keeps its size.
        /// </summary>
        public const float AudienceTargetPad = 10f;
        public const float AudienceTextSize = 18f;
        public const float ValueLabelSize = 18f;
        public const float BigNumberSize = 88f;
        public const float BigUnitSize = 34f;
        /// <summary>The glow on a window the agent speaks about reaches this far past each edge.</summary>
        public const float GlowGrow = 20f;
        /// <summary>
        /// The soft glow's alpha. The spec asks for 0.6, but the scene blends colors in linear space, where a light
        /// magenta haze at 0.6 was too faint to see. A crisp 3 mm magenta edge at GlowEdgeAlpha sits right at the window.
        /// </summary>
        public const float GlowAlpha = 0.9f;
        public const float GlowEdge = 3f;
        public const float GlowEdgeAlpha = 0.95f;
        /// <summary>Toasts in the simple demo are larger and stay longer than in the full demo.</summary>
        public const float SimpleToastSize = 20f, SimpleToastHold = 2.5f;
        /// <summary>A changed value: the old number slides this far up and fades, and the new one comes up from below.</summary>
        public const float RollDistance = 30f;
        public const float RollTime = 0.3f;
        /// <summary>A scripted drag moves the window over the target cell in this time.</summary>
        public const float ScriptedDragTime = 1.2f;
        public const string ZoneFullMessage = "That zone is full. Move a window out first.";
        public const string NoOtherValueMessage = "There is no other value you can see.";

        /// <summary>How far a dragged panel comes toward the viewer, in meters.</summary>
        public const float DragLift = 0.02f;
        /// <summary>
        /// The simple demo: a pinch on a window lifts it only after the hand moves the pinch point this far, in meters.
        /// uGUI's own threshold is counted in pixels of PolySpatial's hidden camera, about 9 cm for a pinch, so it is
        /// off for a touch pointer; without any threshold the first tremor of the hand would lift the window.
        /// </summary>
        public const float TouchLiftDistance = 0.004f;
        public const float DragScale = 1.04f;
        public const int DragSortingOrder = 20;

        /// <summary>The cell content this panel shows: an app id or "view:" plus an app id.</summary>
        public string Key { get; private set; }
        /// <summary>The app shown (the target app for a view).</summary>
        public string AppId { get; private set; }
        public bool IsView => MZIds.IsView(Key);
        public MZZoneView ZoneView { get; private set; }
        public string ZoneId => ZoneView != null ? ZoneView.ZoneId : "";
        public int Cell { get; private set; } = -1;
        public Vector2 Size { get; private set; }
        public RectTransform Rect => (RectTransform)transform;
        public RectTransform Body { get; private set; }
        /// <summary>The white rounded rect of the window. It is also the drag handle.</summary>
        public RectTransform Card { get; private set; }
        public CanvasGroup Group { get; private set; }
        /// <summary>True while the window follows the pointer.</summary>
        public bool IsDragging => dragging;
        /// <summary>The mediator card views on this panel, by card id.</summary>
        public IReadOnlyDictionary<string, MZCardView> CardViews => cardViews;

        MZWorld world;
        string signature;
        RectTransform contentLayer;
        RectTransform cardLayer;
        Image cardRing;
        Canvas ownCanvas;
        RectTransform chip;
        string chipText;
        Color chipFill, chipInk;
        readonly Dictionary<string, MZCardView> cardViews = new Dictionary<string, MZCardView>();

        // Drag state
        Image liftShadow;
        RectTransform placeholder;
        RectTransform dropLabel;
        string dropLabelText;
        int pointerId;
        MZDragPlane dragPlane;
        bool pressed;
        bool dragging;
        string refusal;
        bool refusalShown;
        Vector3 dragPoint;
        MZZoneView hoverZone;
        int hoverCell = -1;
        MoveResult hoverResult = MoveResult.NoChange;

        // The simple demo
        RectTransform glowLayer;
        RectTransform popupLayer;
        Image glow;
        Image glowEdge;
        bool glowOn;
        RectTransform audienceLabel;
        float audiencePillWidth;
        Vector3 pressWorld;
        bool pressTouch;
        string audienceZoneId;
        string bigValueText;
        MZSharePicker sharePicker;
        MZValuePicker valuePicker;
        bool scripted;
        bool scriptedHold;
        float scriptedStart;
        MZZoneView scriptedZone;
        int scriptedCell = -1;
        System.Action<MoveResult> scriptedDone;

        bool Simple => world != null && world.IsSimple;
        /// <summary>The simple demo: the pinch target of the audience label in the window's footer (the label sits inside it), or null.</summary>
        public RectTransform AudienceLabel => audienceLabel;
        /// <summary>The simple demo: the width of the audience label itself, without its larger pinch target.</summary>
        public float AudiencePillWidth => audiencePillWidth;
        /// <summary>The simple demo: the button over the big value of a talk length window, or null.</summary>
        public Button ValueButton { get; private set; }
        /// <summary>The simple demo: the "Share with" picker open on this window, or null.</summary>
        public MZSharePicker SharePicker => sharePicker;
        /// <summary>The simple demo: the "Change to" card open on this window, or null.</summary>
        public MZValuePicker ValuePicker => valuePicker;
        /// <summary>The simple demo: true while the window glows because the agent's bubble speaks about it.</summary>
        public bool IsGlowing => glowOn;
        /// <summary>The text of the pill on a lifted window that says what the drop will do, or null.</summary>
        public string DropLabelText => dropLabelText;
        /// <summary>The audience the footer label shows now (the hovered zone during a drag), as written on the label.</summary>
        public string AudienceShown { get; private set; }
        /// <summary>How far a scripted drag has gone (0 to 1), or -1 when none runs.</summary>
        public float ScriptedDragProgress => scripted ? Mathf.Clamp01((MZTime.Now - scriptedStart) / ScriptedDragTime) : -1f;
        public bool IsScriptedDrag => scripted;

        public static MZPanelView Create(MZWorld world, string key)
        {
            var rt = MZUI.Node("Panel " + key, null);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            var p = rt.gameObject.AddComponent<MZPanelView>();
            p.world = world;
            p.Key = key;
            p.AppId = MZIds.AppInCell(key);
            p.Group = rt.gameObject.AddComponent<CanvasGroup>();
            p.glowLayer = MZUI.Stretch(MZUI.Node("Glow", rt));
            p.contentLayer = MZUI.Stretch(MZUI.Node("Content", rt));
            p.cardLayer = MZUI.Stretch(MZUI.Node("Cards", rt));
            p.popupLayer = MZUI.Stretch(MZUI.Node("Popups", rt));
            return p;
        }

        /// <summary>The panel's center in its zone's panel layer, for a cell.</summary>
        public Vector3 TargetFor(MZZoneView zoneView, int cell)
        {
            var r = zoneView.PanelRect(cell);
            return new Vector3(r.x + r.width * 0.5f, -(r.y + r.height * 0.5f), 0f);
        }

        /// <summary>
        /// Puts the panel in a cell of a zone view. When animate is true and the cell changed, the panel moves there
        /// over 0.35 s with ease-out from where it is now (also across canvases). While the panel is being dragged it
        /// only takes the new parent and cell; the pointer keeps control of where it is.
        /// </summary>
        public void Place(MZZoneView zoneView, int cell, bool animate)
        {
            if (zoneView == null) return;
            bool moved = ZoneView != zoneView || Cell != cell;
            bool first = ZoneView == null && transform.parent == null;
            var r = zoneView.PanelRect(cell);
            var target = TargetFor(zoneView, cell);

            if (moved && !first) ClosePopups();
            if (transform.parent != zoneView.PanelLayer) Rect.SetParent(zoneView.PanelLayer, !first);
            EnsureCanvas();
            gameObject.layer = zoneView.gameObject.layer;
            ZoneView = zoneView;
            Cell = cell;
            Size = r.size;
            Rect.sizeDelta = r.size;
            name = "Panel " + Key + " (cell " + (cell + 1) + ")";
            if (dragging) return;

            if (animate && moved && !first && Application.isPlaying)
            {
                MZTween.Anchored(Rect, target);
                MZTween.LocalRotation(Rect, Quaternion.identity);
                MZTween.Scale(Rect, Vector3.one * zoneView.PanelScale(cell));
            }
            else
            {
                MZTween.Kill(Rect);
                Rect.anchoredPosition3D = target;
                Rect.localRotation = Quaternion.identity;
                Rect.localScale = Vector3.one * zoneView.PanelScale(cell);
            }
        }

        /// <summary>
        /// Every panel has its own nested canvas. It normally draws in place; while dragging it draws above the other
        /// canvases. Its raycaster lets the window and its buttons receive the pointer.
        /// </summary>
        void EnsureCanvas()
        {
            if (ownCanvas != null) return;
            ownCanvas = MZUI.Overlay(gameObject, null, true);
        }

        /// <summary>Builds the panel's content again when anything it shows has changed.</summary>
        public void Render(MZTeamState s, MZBodyContext ctx)
        {
            var app = s != null ? s.App(AppId) : null;
            if (app == null || ZoneView == null) return;
            string sig = Signature(s, app, ctx);
            if (sig == signature) return;
            signature = sig;
            Build(s, app, ctx);
        }

        /// <summary>Forces the next Render to build the content again.</summary>
        public void Invalidate() => signature = null;

        string Signature(MZTeamState s, MZApp app, MZBodyContext ctx)
        {
            var sb = new StringBuilder();
            // The simple face shows only the window itself and where it is, so nothing else builds it again.
            if (Simple) return sb.Append(JsonUtility.ToJson(app)).Append('|').Append(ctx.viewer).Append('|').Append(ZoneId).Append('|').Append(Cell).Append('|').Append(Size).ToString();
            sb.Append(JsonUtility.ToJson(app)).Append('|').Append(ctx.viewer).Append('|').Append(ZoneId).Append('|').Append(Cell)
              .Append('|').Append(Size).Append('|').Append(s.IsPublic(app)).Append('|').Append(UpdatedNow(s, app));
            if (ctx.highlightKeys != null) foreach (var k in ctx.highlightKeys) sb.Append('|').Append(k);
            if (IsView) sb.Append('|').Append(s.PlaceLabel(app.id));
            if (app.kind == MZAppKind.Plan || app.kind == MZAppKind.Decisions)
                sb.Append('|').Append(JsonUtility.ToJson(s.Plan));
            return sb.ToString();
        }

        /// <summary>True when the window changed at the current story time. It then shows the "updated" badge and a teal mark on the changed line.</summary>
        public static bool UpdatedNow(MZTeamState s, MZApp app) =>
            s != null && app != null && !app.IsTeamOwned && !string.IsNullOrEmpty(app.lastChanged) && app.lastChanged == s.StoryTime;

        /// <summary>
        /// Who can see a window in a zone, from the viewer's side: "only you" for the viewer's private zone,
        /// "you and Carol" for a pair zone, "everyone" for team, plan, and comparison zones, and "view" for a view.
        /// </summary>
        public static string AudienceText(MZTeamState s, string viewer, MZZone zone, bool isView)
        {
            if (isView) return "view";
            if (zone == null) return "";
            switch (zone.kind)
            {
                case MZZoneKind.Private: return zone.owner == viewer ? "only you" : "only " + s.UserName(zone.owner);
                case MZZoneKind.Pair:
                    var others = new List<string>();
                    foreach (var mbr in zone.members) if (mbr != viewer) others.Add(mbr);
                    return zone.HasMember(viewer) ? "you and " + s.JoinNames(others) : s.JoinNames(zone.members);
                default: return "everyone";
            }
        }

        /// <summary>The chip colors for an audience: gray for private and views, teal for everyone, leaf green for a pair zone.</summary>
        static void AudienceColors(MZZone zone, bool isView, out Color fill, out Color ink)
        {
            var theme = MZTheme.Current;
            Color c = isView || zone == null || zone.kind == MZZoneKind.Private ? Color.clear : (zone.kind == MZZoneKind.Pair ? theme.pair : theme.team);
            if (c == Color.clear) { fill = theme.lightColor; ink = theme.slate; return; }
            fill = MZTheme.WithAlpha(c, 0.16f);
            ink = MZTheme.Shade(c, 0.35f);
        }

        void Build(MZTeamState s, MZApp app, MZBodyContext ctx)
        {
            MZUI.Clear(contentLayer);
            chip = null;
            dropLabel = null;
            dropLabelText = null;
            if (Simple)
            {
                BuildSimple(s, app, ctx);
                return;
            }
            var theme = MZTheme.Current;
            float w = Size.x, h = Size.y;

            MZUI.Shadow(contentLayer, w * 0.5f, h * 0.5f, w, h, 10f, 5f, 0.4f);
            var card = MZUI.Rounded(contentLayer, "Card", Color.white, Radius);
            MZUI.Place(card.rectTransform, 0f, 0f, w, h);
            card.raycastTarget = true;   // the drag handle
            Card = card.rectTransform;

            // Header: cell number, owner, title, chip.
            float x = 12f;
            var num = MZUI.Rounded(card.transform, "Cell number", ZoneView.ZoneColor, 6f);
            MZUI.Place(num.rectTransform, x, (HeaderH - 26f) * 0.5f, 26f, 26f);
            var numText = MZUI.Label(num.transform, "Number", (Cell + 1).ToString(), 16f, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, false);
            MZUI.Stretch(numText.rectTransform);
            x += 26f + 8f;

            // The owner's initial in the owner's color. The plan and Decisions windows belong to the team and show none,
            // and neither do windows in a private zone, where every window is the owner's and the zone title says whose.
            var owner = s.User(app.owner);
            if (owner != null && ZoneView.Kind != MZZoneKind.Private)
            {
                var av = MZUI.Avatar(card.transform, "Owner", owner.Initial, theme.UserColor(app.owner), 24f);
                MZUI.Place(av, x, (HeaderH - 24f) * 0.5f, 24f, 24f);
                x += 24f + 10f;
            }
            else x += 2f;

            var zone = s.Zone(ZoneId);
            chipText = AudienceText(s, ctx.viewer, zone, IsView);
            AudienceColors(zone, IsView, out chipFill, out chipInk);
            SetChip(chipText, chipFill, chipInk);
            float cw = chip.sizeDelta.x;

            var title = MZUI.Label(card.transform, "Title", MZUI.KeepLastWordsTogether(app.title), 20f, theme.ink, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, false);
            title.overflowMode = TextOverflowModes.Ellipsis;
            float titleW = Mathf.Max(40f, w - 12f - cw - 8f - x);
            // Shrink a long title a little; if it still does not fit, give it two lines before cutting it with an ellipsis.
            float need = MZUI.MeasureWidth(title);
            if (need > titleW) title.fontSize = Mathf.Max(16f, title.fontSize * titleW / need);
            if (MZUI.MeasureWidth(title) > titleW)
            {
                title.fontSize = 15f;
                title.textWrappingMode = TextWrappingModes.Normal;
                title.lineSpacing = -12f;
                title.maxVisibleLines = 2;
            }
            MZUI.Place(title.rectTransform, x, 0f, titleW, HeaderH);

            var rule = MZUI.Solid(card.transform, "Header rule", MZPalette.Hex("E2E8EE"));
            MZUI.Place(rule.rectTransform, 10f, HeaderH, w - 20f, 1.5f);

            // Body
            float badge = IsView ? BadgeH + 8f : 0f;
            float bodyTop = HeaderH + BodyPadTop;
            float bodyH = Mathf.Max(10f, h - bodyTop - BodyPadBottom - badge);
            Body = MZUI.Place(MZUI.Node("Body", card.transform), BodyPadX, bodyTop, w - 2f * BodyPadX, bodyH);
            Body.gameObject.AddComponent<RectMask2D>();
            MZAppBodies.Render(Body, app, ctx);

            if (IsView)
            {
                var b = MZUI.Chip(card.transform, "View badge", "view of " + s.PlaceLabel(app.id), BadgeH, theme.lightColor, theme.slate, 14f, FontStyles.Italic);
                MZUI.Place(b, 12f, h - BodyPadBottom - BadgeH + 2f, Mathf.Min(b.sizeDelta.x, w - 24f), BadgeH);
            }

            if (UpdatedNow(s, app))
            {
                // A teal badge on the window's top edge: this window changed at the current story time.
                var updated = MZUI.Chip(contentLayer, "Updated", "updated " + app.lastChanged, UpdatedH, theme.team, Color.white, 14.5f);
                float uw = updated.sizeDelta.x;
                MZUI.Place(updated, (w - uw) * 0.5f, -UpdatedH * 0.5f, uw, UpdatedH);
            }

            if (ZoneView.Kind == MZZoneKind.Comparison && !string.IsNullOrEmpty(app.sourceNote))
            {
                var note = MZUI.Label(contentLayer, "Source note", "Source: " + app.sourceNote, 15f, MZTheme.WithAlpha(theme.lightColor, 0.85f), FontStyles.Italic, TextAlignmentOptions.TopLeft, false);
                note.overflowMode = TextOverflowModes.Ellipsis;
                MZUI.Place(note.rectTransform, 4f, h + 6f, w - 8f, MZZoneView.NoteH - 6f);
            }
        }

        /// <summary>Builds (or rebuilds) the header chip, right-aligned in the header. Dragging uses it to show the audience of the target zone.</summary>
        void SetChip(string text, Color fill, Color ink)
        {
            if (Card == null || MZTheme.Current == null) return;
            if (chip != null) MZUI.Kill(chip.gameObject);
            chip = MZUI.Chip(Card, "Chip", text, ChipH, fill, ink, ChipText);
            float cw = chip.sizeDelta.x;
            MZUI.Place(chip, Size.x - 12f - cw, (HeaderH - ChipH) * 0.5f, cw, ChipH);
        }

        /// <summary>
        /// Fact keys under discussion for an app, seen by a viewer. In a comparison zone, only the zone's topic, so every
        /// teammate sees the same marks in the shared zone. Elsewhere, the topics of the viewer's open cards about the window.
        /// </summary>
        public static HashSet<string> HighlightKeys(MZTeamState s, string viewer, MZApp app, MZZone zone)
        {
            var set = new HashSet<string>();
            if (s == null || app == null) return set;
            if (zone != null && zone.kind == MZZoneKind.Comparison)
            {
                if (!string.IsNullOrEmpty(zone.topicKey)) set.Add(zone.topicKey);
                return set;
            }
            foreach (var c in s.CardsFor(viewer, true))
                if ((c.anchorAppId == app.id || c.otherAppId == app.id) && !string.IsNullOrEmpty(c.topicKey)) set.Add(c.topicKey);
            return set;
        }

        // ------------------------------------------------------------------ mediator cards

        /// <summary>
        /// Shows the viewer's open cards about this window, stacked down its right edge, 15 mm in front. A new card
        /// slides in from the panel edge and fades in over 0.3 s; a closed card fades out. When the cards would
        /// leave the right edge of the camera view, they sit on the panel's left edge instead.
        /// A coral ring goes around the window while it has a card, and each card's pointer is level with the line
        /// the card is about (its highlighted line), so a card that hangs over a neighbor still clearly belongs here.
        /// </summary>
        public void RenderCards(MZTeamState s, MZMediator m, List<MZCard> cards)
        {
            UpdateRing(cards != null && cards.Count > 0);
            var keep = new HashSet<string>();
            if (cards != null) foreach (var c in cards) keep.Add(c.id);

            var gone = new List<string>();
            foreach (var kv in cardViews) if (!keep.Contains(kv.Key)) gone.Add(kv.Key);
            foreach (var id in gone)
            {
                var v = cardViews[id];
                cardViews.Remove(id);
                CloseCard(v);
            }
            if (cards == null || cards.Count == 0) return;

            bool flip = CardsWouldLeaveView();
            float y = MZCardView.TopInset;
            foreach (var c in cards)
            {
                bool fresh = !cardViews.TryGetValue(c.id, out var v) || v == null;
                if (fresh)
                {
                    v = MZCardView.Create(world, cardLayer, c.id);
                    cardViews[c.id] = v;
                }
                v.Render(s, m);
                float x = flip ? MZCardView.Overlap - MZCardView.Width : Size.x - MZCardView.Overlap;
                // Line the pointer up with the highlighted line when there is one, without breaking the stack order.
                // When the card fits, it ends no more than CardOverhang below the window, so it never runs over the
                // cards of the window below (they start at least 38 mm below this window's bottom edge).
                float lineY = HighlightY(c.topicKey);
                float top = y;
                float aim = v.Compact ? v.Size.y * 0.5f : MZCardView.PointerDefault;
                if (lineY >= 0f) top = Mathf.Clamp(lineY - aim, y, Mathf.Max(y, Size.y + CardOverhang - v.Size.y));
                v.SetPointer(lineY >= 0f ? lineY - top : aim, flip);
                y = top;
                var target = new Vector3(x, -y, -MZCardView.Lift);
                if (!v.Placed && Application.isPlaying)
                {
                    // Slide out from the panel edge while fading in.
                    v.Rect.anchoredPosition3D = target + new Vector3(flip ? MZCardView.SlideFrom : -MZCardView.SlideFrom, 0f, 0f);
                    MZTween.Anchored(v.Rect, target, MZTween.CardTime);
                    MZTween.Fade(v.Group, 0f, 1f, MZTween.CardTime);
                }
                else if (!v.Placed || (v.Rect.anchoredPosition3D - target).sqrMagnitude > 0.01f)
                {
                    if (Application.isPlaying && v.Placed) MZTween.Anchored(v.Rect, target, MZTween.CardTime);
                    else v.Rect.anchoredPosition3D = target;
                }
                v.Placed = true;
                y += v.Size.y + MZCardView.StackGap;
            }
        }

        /// <summary>
        /// The height of the line a card is about, from the panel's top edge, or -1. The line is the highlight that
        /// MZAppBodies draws for the card's fact key; a line clipped off the bottom of the body does not count.
        /// </summary>
        float HighlightY(string topicKey)
        {
            if (Body == null || string.IsNullOrEmpty(topicKey)) return -1f;
            var hl = FindDeep(Body, MZAppBodies.HighlightPrefix + topicKey);
            if (hl == null) return -1f;
            var r = hl.rect;
            Vector3 world = hl.TransformPoint(new Vector3(r.center.x, r.center.y, 0f));
            Vector3 local = Rect.InverseTransformPoint(world);
            float y = Size.y * 0.5f - local.y;
            return y > HeaderH && y < Size.y - BodyPadBottom ? y : -1f;
        }

        static RectTransform FindDeep(Transform root, string name)
        {
            for (int i = 0; i < root.childCount; i++)
            {
                var c = root.GetChild(i);
                if (c.name == name) return c as RectTransform;
                var d = FindDeep(c, name);
                if (d != null) return d;
            }
            return null;
        }

        /// <summary>A coral ring just outside the window while it has a card for the viewer. It fades out with the last card.</summary>
        void UpdateRing(bool on)
        {
            var theme = MZTheme.Current;
            if (on)
            {
                if (cardRing == null)
                {
                    cardRing = MZUI.Outline(cardLayer, "Card ring", theme.mediator, Radius + RingGap);
                    cardRing.transform.SetAsFirstSibling();
                    if (Application.isPlaying)
                    {
                        cardRing.color = MZTheme.WithAlpha(theme.mediator, 0f);
                        MZTween.Tint(cardRing, theme.mediator, MZTween.CardTime);
                    }
                }
                MZUI.Place(cardRing.rectTransform, -RingGap, -RingGap, Size.x + 2f * RingGap, Size.y + 2f * RingGap);
                return;
            }
            if (cardRing == null) return;
            var ring = cardRing;
            cardRing = null;
            if (!Application.isPlaying) { MZUI.Kill(ring.gameObject); return; }
            MZTween.Tint(ring, MZTheme.WithAlpha(theme.mediator, 0f), 0.18f, () => { if (ring != null) MZUI.Kill(ring.gameObject); });
        }

        void CloseCard(MZCardView v)
        {
            if (v == null) return;
            if (!Application.isPlaying) { MZUI.Kill(v.gameObject); return; }
            v.Closing = true;
            if (v.Group != null)
            {
                v.Group.blocksRaycasts = false;
                MZTween.Alpha(v.Group, 0f, 0.18f, () => { if (v != null) MZUI.Kill(v.gameObject); });
            }
            else MZUI.Kill(v.gameObject);
        }

        /// <summary>True when a card on the right edge would reach past the right edge of the camera view.</summary>
        bool CardsWouldLeaveView()
        {
            var cam = world != null ? world.Camera : null;
            if (cam == null || ZoneView == null || ZoneView.Grid == null) return false;
            var r = ZoneView.PanelRect(Cell);
            float right = r.xMax - MZCardView.Overlap + MZCardView.Width;
            Vector3 corner = ZoneView.Grid.TransformPoint(new Vector3(right, -(r.y + MZCardView.TopInset), 0f));
            return cam.WorldToViewportPoint(corner).x > 0.985f;
        }

        // ------------------------------------------------------------------ toasts

        /// <summary>Shows a short message centered on the panel's header, where it covers no body text.</summary>
        public MZToast Toast(string text) => Simple
            ? MZToast.Show(transform, text, new Vector2(Size.x * 0.5f, HeaderH * 0.5f), Mathf.Max(200f, Size.x - 16f), SimpleToastSize, SimpleToastHold)
            : MZToast.Show(transform, text, new Vector2(Size.x * 0.5f, HeaderH * 0.5f), Mathf.Max(200f, Size.x - 16f));

        // ------------------------------------------------------------------ dragging

        /// <summary>Why the viewer may not move this window, or null when they may.</summary>
        public string RefusalFor(MZTeamState s, string viewer)
        {
            var app = s != null ? s.App(AppId) : null;
            if (app == null) return "This window is gone";
            if (IsView) return "This is a view. The window itself is in " + s.PlaceLabel(app.id);
            if (app.owner == MZIds.Team) return "The plan and Decisions windows stay in the plan area";
            if (app.owner != viewer) return "Only " + s.UserName(app.owner) + " can move this window";
            return null;
        }

        static string DropMessage(MoveResult r)
        {
            switch (r)
            {
                case MoveResult.PlanZone: return "The plan area holds only the plan and Decisions windows";
                case MoveResult.CellTaken: return "That cell is taken";
                case MoveResult.ZoneFull: return "That zone is full";
                case MoveResult.ForeignPrivateZone: return "A window cannot go into another person's private zone";
                case MoveResult.CannotSeeZone: return "You are not a member of that zone";
                default: return null;
            }
        }

        /// <summary>Pointer down fixes the drag plane (as in DuoZone). The panel starts to move at the first drag event.</summary>
        public void OnPointerDown(PointerEventData eventData)
        {
            if (world == null || world.State == null || eventData == null) return;
            // Only the main button (a mouse's left button, or a pinch) drags. A second pinch never takes over a drag.
            if (eventData.button != PointerEventData.InputButton.Left) return;
            if (pressed && eventData.pointerId != pointerId) return;
            CancelDrag();
            pressed = true;
            pointerId = eventData.pointerId;
            pressTouch = MZDragPlane.IsTouch(eventData);
            pressWorld = eventData.pointerPressRaycast.worldPosition;
            refusalShown = false;
            refusal = RefusalFor(world.State, world.Viewer);
            if (refusal != null) return;
            dragPlane = MZDragPlane.Begin(eventData, transform, Eye, world.Camera, false, MZDragPlane.PinchMapping.PinchPoint);
            if (dragPlane == null) pressed = false;
        }

        /// <summary>
        /// uGUI calls this right after pointer down on the panel, before any drag. For a touch pointer, which is how
        /// PolySpatial delivers a pinch, it turns the drag threshold off, because the threshold is counted in pixels
        /// of PolySpatial's hidden orthographic camera (10 m over the Game view height), and the hand would have to
        /// move several centimeters before the window lifts. A mouse keeps the threshold, so a click on a window
        /// never lifts it. A press on a button inside the window does not reach this method: uGUI sends it to the
        /// nearest drag handler, which is the button's MZDragSink, so the button keeps the threshold and its click.
        /// </summary>
        public void OnInitializePotentialDrag(PointerEventData eventData)
        {
            if (eventData != null && MZDragPlane.IsTouch(eventData)) eventData.useDragThreshold = false;
        }

        /// <summary>The drag plane of the drag in progress, or null. The tests read it.</summary>
        public MZDragPlane DragPlane => dragPlane;

        public void OnDrag(PointerEventData eventData)
        {
            if (!pressed || eventData == null || eventData.pointerId != pointerId) return;
            // A Vision Pro pinch moves the window from Update instead (see MZDragPlane and SpatialDrag).
            if (dragPlane != null && dragPlane.IsSpatial) return;
            // The simple demo: a plain pinch never lifts the window or shows a refusal. The window waits until the
            // pinch point has moved TouchLiftDistance from where it was pressed.
            if (Simple && !dragging && pressTouch && !refusalShown)
            {
                var h = eventData.pointerCurrentRaycast;
                if (h.isValid && (h.worldPosition - pressWorld).sqrMagnitude < TouchLiftDistance * TouchLiftDistance) return;
            }
            if (refusal != null)
            {
                if (!refusalShown) { Toast(refusal); refusalShown = true; }
                return;
            }
            if (dragPlane == null) return;
            if (!dragging) StartLift();
            if (dragPlane.TryGetPosition(eventData, out Vector3 p)) MoveTo(p);
            UpdateHover();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (!pressed || (eventData != null && eventData.pointerId != pointerId)) return;
            pressed = false;
            dragPlane = null;
            if (!dragging) return;
            Drop();
        }

        /// <summary>
        /// A rebuild, a lost pinch, a scene unload, or stopping Play can end a drag without a pointer up. While a scene
        /// unloads, Unity disables objects in no fixed order, so MZTheme.Current and the other views may already be
        /// gone. This only resets the drag state, removes the objects the drag made (with Destroy, which waits until
        /// the end of the frame), and turns off the lit cell of a zone that stays. It builds no UI and moves no object
        /// to another parent.
        /// </summary>
        void OnDisable()
        {
            if (dragging)
            {
                dragging = false;
                if (ownCanvas != null) ownCanvas.overrideSorting = false;
                DestroyLater(liftShadow);
                DestroyLater(placeholder);
                DestroyLater(dropLabel);
                liftShadow = null;
                placeholder = null;
                dropLabel = null;
                dropLabelText = null;
                // The chip may show the audience of the hovered zone. The next Render builds the content again.
                if (hoverChip != null) { hoverChip = null; Invalidate(); }
                if (audienceZoneId != null && audienceZoneId != ZoneId) Invalidate();
            }
            scripted = false;
            scriptedHold = false;
            scriptedDone = null;
            // Turn off the highlight of a zone that stays. Skip a zone that is itself being disabled or destroyed.
            if (hoverZone != null && hoverZone.isActiveAndEnabled && !transform.IsChildOf(hoverZone.transform)) hoverZone.SetHighlight(-1);
            hoverZone = null;
            hoverCell = -1;
            hoverResult = MoveResult.NoChange;
            pressed = false;
            dragPlane = null;
        }

        static void DestroyLater(Component c)
        {
            if (c == null) return;
            if (Application.isPlaying) Object.Destroy(c.gameObject);
            else Object.DestroyImmediate(c.gameObject);
        }

        /// <summary>
        /// The distance from the eye at which a lifted window travels in the simple demo: DragLift in front of the
        /// nearest of the window and every zone, fixed when the window lifts. -1 when not set.
        /// </summary>
        float liftDepth = -1f;

        float ComputeLiftDepth()
        {
            if (world == null) return -1f;
            Vector3 eye = Eye;
            float nearest = (transform.position - eye).magnitude;
            foreach (var v in world.ZoneViews())
            {
                if (v == null || v.IsFootprint || v.Grid == null) continue;
                // The nearest point of the zone's plane to the eye bounds how close the zone's glass can come.
                var zp = new Plane(v.Rect.forward, v.Rect.position);
                float toPlane = Mathf.Abs(zp.GetDistanceToPoint(eye));
                if (toPlane > 0.1f) nearest = Mathf.Min(nearest, toPlane);
            }
            return Mathf.Max(0.1f, nearest - DragLift);
        }

        void StartLift()
        {
            dragging = true;
            dragPoint = transform.position;
            liftDepth = Simple ? ComputeLiftDepth() : -1f;
            MZTween.Kill(Rect);
            if (ownCanvas != null)
            {
                ownCanvas.overrideSorting = true;
                ownCanvas.sortingOrder = DragSortingOrder;
            }
            // The panel keeps receiving raycasts while it is lifted. MZDragPlane reads the pointer from the raycast hit
            // on the panel. On Vision Pro, PolySpatialUIRaycaster reports a hit only on a graphic of the pinched window,
            // and with blocksRaycasts off it would find none.
            MZTween.Scale(Rect, Vector3.one * DragScale, 0.12f);

            // A deeper shadow shows that the window is lifted, and a dashed outline marks the cell it came from.
            hoverChip = null;
            liftShadow = MZUI.Shadow(contentLayer, Size.x * 0.5f, Size.y * 0.5f, Size.x, Size.y, 28f, 18f, 0.5f);
            liftShadow.name = "Lift shadow";
            liftShadow.transform.SetAsFirstSibling();
            if (ZoneView != null && ZoneView.CellLayer != null)
            {
                var r = ZoneView.CellRect(Cell);
                if (Simple)
                {
                    // A gray dashed outline on the light glass, a little inside the cell.
                    placeholder = MZUI.Place(MZUI.Node("Drag placeholder", ZoneView.CellLayer), r.x + 12f, r.y + 12f, r.width - 24f, r.height - 24f);
                    MZUI.Dashed(placeholder, r.size - new Vector2(24f, 24f), MZTheme.WithAlpha(MZTheme.Current.slate, 0.55f), 2.5f, 12f, 8f);
                }
                else
                {
                    placeholder = MZUI.Place(MZUI.Node("Drag placeholder", ZoneView.CellLayer), r.x, r.y, r.width, r.height);
                    MZUI.Dashed(placeholder, r.size, MZTheme.WithAlpha(MZTheme.Current.lightColor, 0.6f), 2.5f, 14f, 9f);
                }
            }
        }

        void EndLift()
        {
            dragging = false;
            liftDepth = -1f;
            if (ownCanvas != null) ownCanvas.overrideSorting = false;
            if (liftShadow != null) MZUI.Kill(liftShadow.gameObject);
            if (placeholder != null) MZUI.Kill(placeholder.gameObject);
            liftShadow = null;
            placeholder = null;
            ShowDropLabel(null, Color.clear);
            if (chipText != null) SetChip(chipText, chipFill, chipInk);
            if (Simple && world != null && world.State != null) SetAudience(world.State, world.State.Zone(ZoneId));
        }

        void CancelDrag()
        {
            scripted = false;
            scriptedHold = false;
            scriptedDone = null;
            if (dragging)
            {
                EndLift();
                SnapBack();
            }
            ClearHover();
            pressed = false;
            dragPlane = null;
        }

        Vector3 Eye => world != null && world.Camera != null ? world.Camera.transform.position : MZWorld.ViewerPoint;

        /// <summary>
        /// Puts the panel on the drag plane point, lifted toward the viewer and turned to face them. In the simple
        /// demo the window takes the nearer of two points on the same ray from the eye: the drag plane, or the zone
        /// under the ray, 20 mm in front of it. Over Everyone the drag plane runs about 13 cm behind the zone, where
        /// the headset could draw the window behind the zone's glass. The window keeps its direction from the eye, so
        /// it stays under the hand, and dragPoint stays on the plane for the drop test.
        /// </summary>
        void MoveTo(Vector3 planePoint)
        {
            dragPoint = planePoint;
            if (Simple && world != null)
            {
                // The window keeps one distance from the eye for the whole drag (liftDepth, fixed when it lifts), in
                // front of every zone. It used to jump between the drag plane and the surface of the zone under it,
                // so it grew and shrank each time it crossed a zone edge. DuoZone keeps one depth for the whole drag.
                Vector3 eye = Eye;
                Vector3 to = planePoint - eye;
                float depth = to.magnitude;
                if (depth > 0.1f)
                {
                    Vector3 dir = to / depth;
                    float d = liftDepth > 0f ? liftDepth : Mathf.Max(0.1f, depth - DragLift);
                    transform.position = eye + dir * d;
                    transform.rotation = world.FacingRotation(planePoint);
                    return;
                }
            }
            Vector3 toEye = Eye - planePoint;
            Vector3 lift = toEye.sqrMagnitude > 1e-6f ? toEye.normalized * DragLift : Vector3.zero;
            transform.position = planePoint + lift;
            if (world != null) transform.rotation = world.FacingRotation(planePoint);
        }

        /// <summary>
        /// Finds the cell under the panel's center: a ray from the viewer through the center is tested against every
        /// zone the viewer can see. A cell that the move rules accept lights up. When the cell under the pointer is
        /// taken but the zone has a free cell, the free cell lights up instead, because that is where the window goes.
        /// </summary>
        void UpdateHover()
        {
            MZZoneView best = null;
            int bestCell = -1;
            float bestDist = float.MaxValue;
            var s = world != null ? world.State : null;
            if (s != null)
            {
                var ray = new Ray(Eye, (dragPoint - Eye).normalized);
                foreach (var v in world.ZoneViews())
                {
                    if (v == null || v.IsFootprint || v.Grid == null) continue;
                    var plane = new Plane(v.Rect.forward, v.Rect.position);
                    if (!plane.Raycast(ray, out float d) || d <= 0f || d >= bestDist) continue;
                    Vector3 hit = ray.GetPoint(d);
                    if (!v.ContainsWorld(hit)) continue;
                    best = v;
                    bestCell = v.CellAtWorld(hit);
                    bestDist = d;
                }
            }

            MoveResult result = MoveResult.NoChange;
            int target = bestCell;
            if (best != null && bestCell >= 0)
            {
                result = s.CheckMove(world.Viewer, AppId, best.ZoneId, bestCell);
                if (result == MoveResult.CellTaken && best != ZoneView)
                {
                    // Light the free cell nearest the window, not the first free cell, so the lit cell stays next to
                    // the hand (as in DuoZone, where the cell under the window is the target).
                    var zone = s.Zone(best.ZoneId);
                    var hitPoint = new Ray(Eye, (dragPoint - Eye).normalized);
                    var zonePlane = new Plane(best.Rect.forward, best.Rect.position);
                    Vector3 onZone = zonePlane.Raycast(hitPoint, out float hd) ? hitPoint.GetPoint(hd) : dragPoint;
                    string zoneId = best.ZoneId;
                    int free = zone != null
                        ? best.NearestCell(onZone, i => string.IsNullOrEmpty(zone.CellAt(i)) && s.CheckMove(world.Viewer, AppId, zoneId, i) == MoveResult.Ok)
                        : -1;
                    if (free >= 0)
                    {
                        target = free;
                        result = MoveResult.Ok;
                    }
                }
            }

            if (hoverZone != null && hoverZone != best) hoverZone.SetHighlight(-1);
            hoverZone = best;
            hoverCell = best != null ? target : -1;
            hoverResult = result;
            bool lit = best != null && (result == MoveResult.Ok || result == MoveResult.NoChange);
            if (best != null) best.SetHighlight(lit ? target : -1);

            // Say what the drop will do, and show in the chip who will see the window there.
            var toZone = lit ? s.Zone(best.ZoneId) : null;
            if (Simple)
            {
                // The pill says who will see the window after the drop, and the label already shows that audience.
                if (toZone != null && result == MoveResult.Ok)
                {
                    ShowDropLabel(SimpleDropLabel(s, world.Viewer, s.Zone(ZoneId), toZone), MZZoneView.SimpleZoneColor(toZone, MZTheme.Current));
                    SetAudience(s, toZone);
                }
                else
                {
                    ShowDropLabel(null, Color.clear);
                    SetAudience(s, s.Zone(ZoneId));
                }
                return;
            }
            if (toZone != null && result == MoveResult.Ok)
            {
                ShowDropLabel(DropLabel(s, world.Viewer, s.Zone(ZoneId), toZone), MZTheme.Current.ZoneColor(toZone));
                AudienceColors(toZone, false, out var f, out var k);
                string t = AudienceText(s, world.Viewer, toZone, false);
                if (chip == null || t != hoverChip) { hoverChip = t; SetChip(t, f, k); }
            }
            else
            {
                ShowDropLabel(null, Color.clear);
                if (hoverChip != null) { hoverChip = null; if (chipText != null) SetChip(chipText, chipFill, chipInk); }
            }
        }

        /// <summary>
        /// The simple demo's drop pill: "Everyone will see this", "Only you and Carol will see this", or "Only you
        /// will see this". Inside the same zone it says "Move here".
        /// </summary>
        public static string SimpleDropLabel(MZTeamState s, string viewer, MZZone from, MZZone to)
        {
            if (to == null) return null;
            if (from == to) return "Move here";
            switch (to.kind)
            {
                case MZZoneKind.Private: return "Only you will see this";
                case MZZoneKind.Team: return "Everyone will see this";
                case MZZoneKind.Pair:
                    var others = new List<string>();
                    foreach (var m in to.members) if (m != viewer) others.Add(m);
                    return "Only you and " + s.JoinNames(others) + " will see this";
                default: return null;
            }
        }

        string hoverChip;

        /// <summary>What dropping into a zone does, for the label on the lifted window.</summary>
        public static string DropLabel(MZTeamState s, string viewer, MZZone from, MZZone to)
        {
            if (to == null) return null;
            if (from == to) return "Move here";
            switch (to.kind)
            {
                case MZZoneKind.Private: return from != null && from.kind != MZZoneKind.Private ? "Move back to private" : "Move here";
                case MZZoneKind.Team: return from != null && from.kind != MZZoneKind.Private && from.kind != MZZoneKind.Pair ? "Move here" : "Share with everyone";
                case MZZoneKind.Pair:
                    var others = new List<string>();
                    foreach (var m in to.members) if (m != viewer) others.Add(m);
                    return "Share with " + s.JoinNames(others);
                case MZZoneKind.Comparison: return "Add to comparison";
                default: return null;
            }
        }

        /// <summary>A pill on the lifted window's top edge that says what the drop will do. Null hides it.</summary>
        void ShowDropLabel(string text, Color color)
        {
            if (text == dropLabelText && (text == null || dropLabel != null)) return;
            dropLabelText = text;
            if (dropLabel != null) MZUI.Kill(dropLabel.gameObject);
            dropLabel = null;
            if (string.IsNullOrEmpty(text)) return;
            // Above the window's top edge, so it covers neither the title nor the cell number.
            dropLabel = MZUI.Chip(contentLayer, "Drop label", text, Simple ? 44f : 36f, color, Color.white, 20f);
            float w = dropLabel.sizeDelta.x, h = dropLabel.sizeDelta.y;
            MZUI.Place(dropLabel, (Size.x - w) * 0.5f, Simple ? -h * 0.6f : -h - 8f, w, h);
        }

        void ClearHover()
        {
            if (hoverZone != null) hoverZone.SetHighlight(-1);
            hoverZone = null;
            hoverCell = -1;
            hoverResult = MoveResult.NoChange;
        }

        void Drop()
        {
            var zone = hoverZone;
            int cell = hoverCell;
            var expected = hoverResult;
            ClearHover();
            EndLift();

            var s = world != null ? world.State : null;
            MoveResult r = MoveResult.NoChange;
            if (s != null && zone != null && cell >= 0) r = s.TryMove(world.Viewer, AppId, zone.ZoneId, cell);
            if (world != null) world.NoteDrop();
            if (Simple && r != MoveResult.Ok)
            {
                SnapBack();
                var target = zone != null && s != null ? s.Zone(zone.ZoneId) : null;
                var why = r != MoveResult.NoChange ? r : expected;
                // A drop on a taken cell of a zone with no free cell means the zone is full.
                if (why == MoveResult.ZoneFull || (why == MoveResult.CellTaken && target != null && target.FirstEmptyCell() < 0)) Toast(ZoneFullMessage);
                else if (zone != null && DropMessage(why) != null && why != MoveResult.CellTaken) Toast(DropMessage(why));
                return;
            }
            if (r == MoveResult.Ok)
            {
                // The state raised Changed; the world refreshes at the end of the frame and animates the panel into its new cell.
                if (!Application.isPlaying && world != null) world.FlushNow();
                return;
            }
            SnapBack();
            string msg = DropMessage(r != MoveResult.NoChange ? r : expected);
            if (msg != null && zone != null) Toast(msg);
        }

        /// <summary>Animates the panel back into its own cell.</summary>
        void SnapBack()
        {
            if (ZoneView == null) return;
            var target = TargetFor(ZoneView, Cell);
            if (Application.isPlaying)
            {
                MZTween.Anchored(Rect, target);
                MZTween.LocalRotation(Rect, Quaternion.identity);
                MZTween.Scale(Rect, Vector3.one * ZoneView.PanelScale(Cell));
            }
            else
            {
                MZTween.Kill(Rect);
                Rect.anchoredPosition3D = target;
                Rect.localRotation = Quaternion.identity;
                Rect.localScale = Vector3.one * ZoneView.PanelScale(Cell);
            }
        }

        // ------------------------------------------------------------------ the simple demo: the window's face

        /// <summary>
        /// The simple face: a white rounded window with a soft shadow. The header has the icon tile in the owner's
        /// color and the title, and on a teammate's window the owner's avatar at the top right. The middle shows the
        /// value label (talk length windows only) and the big value, and the footer shows the audience label.
        /// </summary>
        void BuildSimple(MZTeamState s, MZApp app, MZBodyContext ctx)
        {
            ClosePopups();
            audienceLabel = null;
            audienceZoneId = null;
            ValueButton = null;
            Body = null;
            var theme = MZTheme.Current;
            float w = Size.x, h = Size.y;
            bool own = app.owner == ctx.viewer;
            Color ownerColor = theme.UserColor(app.owner);

            MZUI.Shadow(contentLayer, w * 0.5f, h * 0.5f, w, h, 14f, 6f, 0.24f);
            var card = MZUI.Rounded(contentLayer, "Card", Color.white, SimpleRadius);
            MZUI.Place(card.rectTransform, 0f, 0f, w, h);
            card.raycastTarget = true;   // the drag handle
            Card = card.rectTransform;

            if (!string.IsNullOrEmpty(app.shot) && ShotTexture(app.shot) != null)
            {
                BuildShot(s, app, card.transform, own, ownerColor);
                SetAudience(s, s.Zone(ZoneId));
                return;
            }

            var tile = MZUI.Rounded(card.transform, "Icon tile", ownerColor, 11f);
            MZUI.Place(tile.rectTransform, SimplePad, SimplePad, TileSize, TileSize);
            var icon = MZUI.Icon(tile.transform, MZUI.IconFromName(app.icon), Color.white, TileIconSize);
            MZUI.PlaceCenter(icon, TileSize * 0.5f, TileSize * 0.5f, TileIconSize, TileIconSize);

            float tx = SimplePad + TileSize + 12f;
            float titleW = w - tx - SimplePad - (own ? 0f : OwnerAvatarSize + 10f);
            var title = MZUI.Label(card.transform, "Title", MZUI.KeepLastWordsTogether(app.title), SimpleTitleSize, theme.ink, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, false);
            title.overflowMode = TextOverflowModes.Ellipsis;
            // A title that does not fit at 24 mm shrinks to fit on one line, down to 22 mm. Below that it takes two
            // lines at 20 mm, broken at the space nearest its middle. This matches the mockups: on Alice's own email
            // the title fits on one line a little smaller, and on a teammate's view, where the owner's avatar takes
            // room, it reads "Email from / Professor Lee". If a line is still too wide, it wraps within two lines.
            float need = MZUI.MeasureWidth(title);
            float fit = need > titleW ? SimpleTitleSize * titleW / need : SimpleTitleSize;
            if (fit < SimpleTitleSize && fit >= SimpleTitleOneLineMin) title.fontSize = Mathf.Floor(fit * 10f) / 10f;
            else if (fit < SimpleTitleOneLineMin)
            {
                title.fontSize = SimpleTitleMin;
                title.text = TwoLines(MZUI.KeepLastWordsTogether(app.title));
                title.lineSpacing = -10f;
                title.maxVisibleLines = 2;
                if (MZUI.MeasureWidth(title) > titleW) title.textWrappingMode = TextWrappingModes.Normal;
            }
            MZUI.Place(title.rectTransform, tx, SimplePad - 6f, titleW, TileSize + 12f);

            if (!own)
            {
                var owner = s.User(app.owner);
                var av = MZUI.Avatar(card.transform, "Owner", owner != null ? owner.Initial : "?", ownerColor, OwnerAvatarSize);
                MZUI.Place(av, w - SimplePad - OwnerAvatarSize, SimplePad + (TileSize - OwnerAvatarSize) * 0.5f, OwnerAvatarSize, OwnerAvatarSize);
            }

            BuildValue(s, app, card.transform, ctx.viewer);
            SetAudience(s, s.Zone(ZoneId));
        }

        static readonly Dictionary<string, Sprite> shotCache = new Dictionary<string, Sprite>();

        /// <summary>
        /// The screenshot for a window, loaded once from Resources/AppShots as a sprite, or null. It is drawn with a
        /// plain uGUI Image, because PolySpatial does not show a RawImage.
        /// </summary>
        public static Sprite ShotTexture(string shot)
        {
            if (string.IsNullOrEmpty(shot)) return null;
            if (shotCache.TryGetValue(shot, out var t) && t != null) return t;
            t = CompressedSprite("AppShotsASTC/" + shot) ?? Resources.Load<Sprite>("AppShots/" + shot);
            shotCache[shot] = t;
            return t;
        }

        /// <summary>
        /// A sprite over an ASTC copy of an image (made by MultiZone > Bake Compressed Screenshots), or null when
        /// there is none. The headset takes ASTC as it is, so a full screenshot costs about 1.7 MB to send instead
        /// of 5 to 7 MB, which made opening an app slow on Vision Pro.
        /// </summary>
        static Sprite CompressedSprite(string path)
        {
            var tex = Resources.Load<Texture2D>(path);
            if (tex == null) return null;
            var sprite = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            sprite.name = tex.name;
            return sprite;
        }

        static readonly Dictionary<string, Sprite> thumbCache = new Dictionary<string, Sprite>();

        /// <summary>
        /// A small copy of a screenshot (360 x 197 pixels) for the Open app page. On Vision Pro every texture on screen
        /// is streamed to the headset uncompressed, and 24 full screenshots (about 5 MB each) in one frame froze the
        /// headset for a long time. So a missing small copy is an error, and the full screenshot is never used here.
        /// </summary>
        public static Sprite ThumbSprite(string shot)
        {
            if (string.IsNullOrEmpty(shot)) return null;
            if (thumbCache.TryGetValue(shot, out var t) && t != null) return t;
            t = CompressedSprite("AppThumbsASTC/" + shot) ?? Resources.Load<Sprite>("AppThumbs/" + shot);
            if (t == null) Debug.LogError("[MZ] No thumbnail sprite at Resources/AppThumbs/" + shot + ". Import it as a Sprite.");
            thumbCache[shot] = t;
            return t;
        }

        /// <summary>Screenshots are 1520 x 832 pixels. The bottom 96 pixels of a window with a value are left blank for the value line.</summary>
        public const float ShotAspect = 1520f / 832f, ShotValueStrip = 96f / 832f;

        /// <summary>
        /// The simple demo's window face: a screenshot of the work app, the owner's avatar on a teammate's window, and,
        /// for the three windows with a talk length, a value line in the blank strip at the bottom of the screenshot.
        /// A pinch on that value opens "Change to" for the owner, as before.
        /// </summary>
        void BuildShot(MZTeamState s, MZApp app, Transform card, bool own, Color ownerColor)
        {
            var theme = MZTheme.Current;
            float w = Size.x;
            float iw = w - 12f, ih = iw / ShotAspect;
            var shotRect = MZUI.Node("Screenshot", card);
            var img = shotRect.gameObject.AddComponent<Image>();
            img.sprite = ShotTexture(app.shot);
            img.type = Image.Type.Simple;
            img.preserveAspect = false;
            img.raycastTarget = false;
            MZUI.Place(shotRect, 6f, 6f, iw, ih);

            if (!own)
            {
                var owner = s.User(app.owner);
                var av = MZUI.Avatar(card, "Owner", owner != null ? owner.Initial : "?", ownerColor, OwnerAvatarSize);
                MZUI.Place(av, w - 6f - OwnerAvatarSize - 6f, 12f, OwnerAvatarSize, OwnerAvatarSize);
            }

            ValueButton = null;
            var f = app.facts.Count > 0 ? app.facts[0] : null;
            if (f == null || f.key != MZIds.TalkMinutes) return;
            float stripH = ih * ShotValueStrip, top = 6f + ih - stripH;
            string number = MZWording.Num(f.number);
            string text = number + "|" + app.unit;
            string old = bigValueText;
            bigValueText = text;
            // The value line sits on the right half of the blank strip, clear of the audience label at the lower left.
            var node = MZUI.Place(MZUI.Node("Value", card), 0f, 0f, w, Size.y);
            float px = w * 0.5f, pw = iw - (px - 6f) - 8f;
            var pill = MZUI.Rounded(node, "Value line", MZTheme.WithAlpha(ownerColor, 0.16f), 8f);
            MZUI.Place(pill.rectTransform, px, top + 2f, pw, stripH - 4f);
            var label = MZUI.Label(node, "Value label", string.IsNullOrEmpty(app.valueLabel) ? "Talk length" : app.valueLabel, 13f, theme.slate, FontStyles.Normal, TextAlignmentOptions.MidlineLeft, false);
            MZUI.Place(label.rectTransform, px + 10f, top, 120f, stripH);
            float lx = px + 10f + Mathf.Ceil(MZUI.MeasureWidth(label)) + 10f;
            var n = MZUI.Label(node, "Number", number + " " + app.unit, 18f, theme.ink, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, false);
            MZUI.Place(n.rectTransform, lx, top, 120f, stripH);
            var numberRect = new Rect(lx - 6f, top + 2f, Mathf.Ceil(MZUI.MeasureWidth(n)) + 12f, stripH - 4f);
            if (old != null && old != text && Application.isPlaying)
            {
                var group = node.gameObject.AddComponent<CanvasGroup>();
                MZTween.Fade(group, 0f, 1f, RollTime);
            }
            var hit = MZUI.Rounded(node, "Value target", theme.lightColor, 8f);
            hit.transform.SetSiblingIndex(n.transform.GetSiblingIndex());
            MZUI.Place(hit.rectTransform, numberRect.x, numberRect.y, numberRect.width, numberRect.height);
            ValueButton = MZUI.AddButton(hit, OnValuePinch);
            var colors = ValueButton.colors;
            colors.normalColor = new Color(1f, 1f, 1f, 0.01f);
            colors.selectedColor = colors.normalColor;
            colors.highlightedColor = Color.white;
            colors.pressedColor = new Color(0.9f, 0.9f, 0.9f, 1f);
            ValueButton.colors = colors;
        }

        /// <summary>
        /// The big value: the number at 88 mm bold in ink and the unit at 34 mm bold in slate on the same baseline.
        /// A talk length window shows "Talk length" above it, left aligned; the other windows center the value.
        /// A pinch on the value of a talk length window opens the "Change to" card for its owner. When the value
        /// changed since the face was last built, the old number slides up and fades while the new one comes up.
        /// </summary>
        void BuildValue(MZTeamState s, MZApp app, Transform card, string viewer)
        {
            var theme = MZTheme.Current;
            var f = app.facts.Count > 0 ? app.facts[0] : null;
            if (f == null) return;
            float w = Size.x, h = Size.y;
            // The window shows realistic app content (RealContent), with the key value on its own highlighted line.
            string number = MZWording.Num(f.number);
            string text = number + "|" + app.unit;
            string old = bigValueText;
            bigValueText = text;
            var node = RealContent(card, app, number, w, h, out Rect numberRect);
            if (old != null && old != text && Application.isPlaying)
            {
                // The changed value fades in, so the change is easy to see.
                var group = node.gameObject.AddComponent<CanvasGroup>();
                MZTween.Fade(group, 0f, 1f, RollTime);
            }

            if (f.key != MZIds.TalkMinutes) return;
            // A target around the number, so a pinch on it reaches the button. It also keeps a drag that starts on the
            // number from moving the window, which is why only talk length windows have it. It sits behind the digits
            // and is nearly clear until the system's gaze highlight lights it, so a person can see that the number
            // takes a pinch.
            var hit = MZUI.Rounded(card, "Value target", theme.lightColor, 14f);
            hit.transform.SetSiblingIndex(node.GetSiblingIndex());
            MZUI.Place(hit.rectTransform, numberRect.x - 8f, numberRect.y - 6f, numberRect.width + 16f, numberRect.height + 12f);
            ValueButton = MZUI.AddButton(hit, OnValuePinch);
            var colors = ValueButton.colors;
            colors.normalColor = new Color(1f, 1f, 1f, 0.01f);
            colors.selectedColor = colors.normalColor;
            colors.highlightedColor = Color.white;
            colors.pressedColor = new Color(0.9f, 0.9f, 0.9f, 1f);
            ValueButton.colors = colors;
        }

        /// <summary>Puts a line break at the space nearest the middle of a title, so it reads as two balanced lines.</summary>
        static string TwoLines(string text)
        {
            if (string.IsNullOrEmpty(text)) return text ?? "";
            int best = -1;
            float mid = text.Length * 0.5f;
            for (int i = 0; i < text.Length; i++)
                if (text[i] == ' ' && (best < 0 || Mathf.Abs(i - mid) < Mathf.Abs(best - mid))) best = i;
            return best < 0 ? text : text.Substring(0, best) + "\n" + text.Substring(best + 1);
        }

        /// <summary>
        /// The big value: the number at 88 mm bold in ink and the unit at 34 mm bold in slate, on the same baseline.
        /// TextMeshPro's baseline alignment puts the baseline at the middle of each label's rect, so both rects are
        /// centered on the baseline. Left aligned at the padding, or centered in the window. Returns the node that holds
        /// both labels, and the number's rect in the window's top-left coordinates.
        /// </summary>
        RectTransform BigValue(Transform card, string number, string unit, bool leftAligned, float w, float baseline, out Rect numberRect)
        {
            var theme = MZTheme.Current;
            var node = MZUI.Place(MZUI.Node("Value", card), 0f, 0f, w, Size.y);
            var n = MZUI.Label(node, "Number", number, BigNumberSize, theme.ink, FontStyles.Bold, TextAlignmentOptions.BaselineLeft, false);
            float nw = Mathf.Ceil(MZUI.MeasureWidth(n)) + 2f;
            TMPro.TextMeshProUGUI u = null;
            float uw = 0f, gap = 0f;
            if (!string.IsNullOrEmpty(unit))
            {
                u = MZUI.Label(node, "Unit", unit, BigUnitSize, theme.slate, FontStyles.Bold, TextAlignmentOptions.BaselineLeft, false);
                uw = Mathf.Ceil(MZUI.MeasureWidth(u)) + 2f;
                gap = 9f;
            }
            float x = leftAligned ? SimplePad - 3f : Mathf.Max(SimplePad, (w - (nw + gap + uw)) * 0.5f);
            MZUI.Place(n.rectTransform, x, baseline - BigNumberSize, nw, 2f * BigNumberSize);
            if (u != null) MZUI.Place(u.rectTransform, x + nw + gap, baseline - BigUnitSize, uw, 2f * BigUnitSize);
            // The digits stand about 0.72 of the size above the baseline.
            numberRect = new Rect(x, baseline - BigNumberSize * 0.74f, nw, BigNumberSize * 0.74f);
            return node;
        }

        public const float RealTextSize = 13f;
        public const float RealSmallSize = 11.5f;
        public const float RealLine = 18f;
        public const float RealPillH = 36f;
        public const float RealPillText = 22f;

        /// <summary>
        /// The text of each simple demo window, written to look like the real app: an email with sender and subject,
        /// a talk outline with sections, a demo script, a slide deck, a prototype file, and a report draft. Each list
        /// is the lines above the value, then "|" and the label of the value line, then the lines below it. A line
        /// that starts with "!" is bold, and one that starts with "~" is small gray.
        /// </summary>
        static string[] RealLines(string appId)
        {
            switch (appId)
            {
                case MZIds.AliceEmail: return new[] {
                    "~From: Prof. Lee    To: Team 4",
                    "!Final presentations moved to Dec 12",
                    "Hi all, each team now has a shorter slot:",
                    "|Talk length",
                    "~Plus 3 min for questions. Prof. Lee" };
                case MZIds.CarolOutline: return new[] {
                    "!StudyBuddy final talk",
                    "1 Problem  2 Interviews  3 Design  4 Demo",
                    "|Talk length",
                    "~Edited Oct 6 by Carol" };
                case MZIds.BobDemo: return new[] {
                    "!Demo script",
                    "1 Join with class code   2 Add a task",
                    "3 Assign it   4 Share the board",
                    "|Demo slot",
                    "~From the course syllabus, Sep 2" };
                case MZIds.AliceSlides: return new[] {
                    "!StudyBuddy_final_v3",
                    "Problem, Interviews, Design, Demo,",
                    "Results, Next steps",
                    "|Deck",
                    "~Draft 3, edited Nov 4" };
                case MZIds.BobScreens: return new[] {
                    "!Figma: StudyBuddy app",
                    "Home, Task board, Share sheet",
                    "|Ready",
                    "~Clickable, updated Nov 6" };
                case MZIds.CarolReport: return new[] {
                    "!Final report draft",
                    "Intro, Related work, Design, Evaluation",
                    "|Length",
                    "~Due Dec 14" };
                default: return new[] { "|" };
            }
        }

        /// <summary>
        /// Draws the window's content: text lines in the style of the app, and the key value on a highlighted line
        /// ("Talk length  10 min"). numberRect is the highlighted line, which takes the pinch on talk length windows.
        /// </summary>
        RectTransform RealContent(Transform card, MZApp app, string number, float w, float h, out Rect numberRect)
        {
            var theme = MZTheme.Current;
            var node = MZUI.Place(MZUI.Node("Value", card), 0f, 0f, w, h);
            float x = SimplePad + 2f, width = w - 2f * SimplePad - 4f;
            float y = SimplePad + TileSize + 10f;
            numberRect = new Rect(x, y, width, RealPillH);
            foreach (var raw in RealLines(app.id))
            {
                if (raw.StartsWith("|"))
                {
                    string label = raw.Substring(1);
                    var pill = MZUI.Rounded(node, "Value line", MZTheme.WithAlpha(theme.UserColor(app.owner), 0.14f), 10f);
                    MZUI.Place(pill.rectTransform, x - 4f, y + 2f, width + 8f, RealPillH);
                    float lx = x + 8f;
                    if (!string.IsNullOrEmpty(label))
                    {
                        var l = MZUI.Label(node, "Value label", label, RealTextSize, theme.slate, FontStyles.Normal, TextAlignmentOptions.MidlineLeft, false);
                        MZUI.Place(l.rectTransform, lx, y + 2f, width * 0.5f, RealPillH);
                        lx += Mathf.Ceil(MZUI.MeasureWidth(l)) + 12f;
                    }
                    var n = MZUI.Label(node, "Number", number + " " + app.unit, RealPillText, theme.ink, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, false);
                    MZUI.Place(n.rectTransform, lx, y + 2f, width, RealPillH);
                    numberRect = new Rect(lx, y + 4f, Mathf.Ceil(MZUI.MeasureWidth(n)) + 4f, RealPillH - 4f);
                    y += RealPillH + 6f;
                    continue;
                }
                bool bold = raw.StartsWith("!"), small = raw.StartsWith("~");
                string line = bold || small ? raw.Substring(1) : raw;
                var t = MZUI.Label(node, "Line", line, small ? RealSmallSize : RealTextSize, small ? theme.slate : theme.ink,
                    bold ? FontStyles.Bold : FontStyles.Normal, TextAlignmentOptions.TopLeft, false);
                t.overflowMode = TextOverflowModes.Ellipsis;
                MZUI.Place(t.rectTransform, x, y, width, RealLine);
                y += RealLine;
            }
            return node;
        }

        /// <summary>A pinch on the big value: the owner opens or closes the "Change to" card, and anyone else gets a toast.</summary>
        void OnValuePinch()
        {
            var s = world != null ? world.State : null;
            var app = s != null ? s.App(AppId) : null;
            if (app == null) return;
            if (app.owner != world.Viewer)
            {
                Toast("Only " + s.UserName(app.owner) + " can change this window.");
                return;
            }
            if (valuePicker != null) CloseValuePicker();
            else OpenValuePicker();
        }

        /// <summary>
        /// The audience label in the footer, written from the viewer's side. During a drag it shows the audience of
        /// the zone under the window. On the viewer's own windows it has a chevron and opens the "Share with" picker;
        /// on a teammate's window a pinch shows "Only Carol can share this window."
        /// </summary>
        void SetAudience(MZTeamState s, MZZone zone)
        {
            if (Card == null || zone == null || s == null || MZTheme.Current == null) return;
            if (audienceLabel != null && audienceZoneId == zone.id) return;
            if (audienceLabel != null) MZUI.Kill(audienceLabel.gameObject);
            audienceZoneId = zone.id;
            var app = s.App(AppId);
            string viewer = world != null ? world.Viewer : "";
            bool own = app != null && app.owner == viewer;
            AudienceShown = s.ZoneTitleFor(viewer, zone);
            System.Action onClick = own
                ? (System.Action)ToggleSharePicker
                : () => Toast("Only " + s.UserName(app != null ? app.owner : "") + " can share this window.");
            // The label keeps its 52 mm look. Its pinch target is a nearly clear rect 10 mm larger on each side, with
            // the label inside it. The button tints the label, so the system's gaze highlight shows on the label, and
            // a pinch on the label reaches the button through its parent.
            float pad = AudienceTargetPad;
            var hit = MZUI.Img(Card, "Audience target", null, new Color(1f, 1f, 1f, 0.01f), false);
            var pill = AudiencePill(hit.transform, "Audience", s, viewer, zone, AudienceH, AudienceTextSize, own, null);
            audiencePillWidth = pill.sizeDelta.x;
            MZUI.Place(hit.rectTransform, SimplePad - pad, Size.y - SimplePad - AudienceH - pad, audiencePillWidth + 2f * pad, AudienceH + 2f * pad);
            MZUI.Place(pill, pad, pad, audiencePillWidth, AudienceH);
            var button = MZUI.AddButton(hit, onClick);
            var pillImage = pill.GetComponent<Image>();
            if (pillImage != null)
            {
                pillImage.raycastTarget = true;
                button.targetGraphic = pillImage;
            }
            audienceLabel = hit.rectTransform;
        }

        /// <summary>
        /// A fully rounded label that says who can see a zone, from the viewer's side: slate with a lock for "Only
        /// you", teal with the three avatars for "Everyone", and green with two avatars for "You and Carol". The
        /// chevron marks a label that opens the "Share with" picker. A null onClick leaves it inert. Its width is in sizeDelta.x.
        /// </summary>
        public static RectTransform AudiencePill(Transform parent, string name, MZTeamState s, string viewer, MZZone zone, float height, float textSize, bool chevron, System.Action onClick)
        {
            var theme = MZTheme.Current;
            Color fill = MZZoneView.SimpleZoneColor(zone, theme);
            string text = s.ZoneTitleFor(viewer, zone);
            List<string> faces = zone.kind == MZZoneKind.Private ? null : s.AudienceOf(zone);
            return AudiencePill(parent, name, text, fill, faces, s, height, textSize, chevron, onClick);
        }

        /// <summary>The audience label with its parts given: text, fill, and the avatars to show (null shows a lock).</summary>
        public static RectTransform AudiencePill(Transform parent, string name, string text, Color fill, IList<string> faces, MZTeamState s,
            float height, float textSize, bool chevron, System.Action onClick)
        {
            var theme = MZTheme.Current;
            var bg = MZUI.Pill(parent, name, fill, height);
            float padL = height * 0.32f, padR = height * (chevron ? 0.28f : 0.36f), gap = height * 0.17f;
            float x = padL;
            if (faces == null || faces.Count == 0)
            {
                float ls = height * 0.44f;
                var lockIcon = MZUI.Icon(bg.transform, MZIcon.Lock, Color.white, ls);
                MZUI.Place(lockIcon, x, (height - ls) * 0.5f - height * 0.02f, ls, ls);
                x += ls + gap;
            }
            else
            {
                float a = height * 0.5f, step = a * 0.84f;
                for (int i = 0; i < faces.Count; i++)
                {
                    var u = s != null ? s.User(faces[i]) : null;
                    var ring = MZUI.Circle(bg.transform, "Face ring", Color.white);
                    MZUI.Place(ring.rectTransform, x - 1.5f, (height - a) * 0.5f - 1.5f, a + 3f, a + 3f);
                    var av = MZUI.Avatar(bg.transform, "Face", u != null ? u.Initial : "?", theme.UserColor(faces[i]), a);
                    MZUI.Place(av, x, (height - a) * 0.5f, a, a);
                    x += step;
                }
                x += a - step + gap;
            }
            var label = MZUI.Label(bg.transform, "Label", text, textSize, Color.white, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, false);
            float tw = Mathf.Ceil(MZUI.MeasureWidth(label)) + 1f;
            MZUI.Place(label.rectTransform, x, 0f, tw, height);
            x += tw;
            if (chevron)
            {
                float cs = height * 0.32f;
                x += gap * 0.8f;
                var chev = MZUI.Icon(bg.transform, MZIcon.Chevron, Color.white, cs);
                MZUI.Place(chev, x, (height - cs) * 0.5f + height * 0.03f, cs, cs);
                x += cs;
            }
            bg.rectTransform.sizeDelta = new Vector2(Mathf.Ceil(x + padR), height);
            if (onClick != null) MZUI.AddButton(bg, onClick);
            return bg.rectTransform;
        }

        // ------------------------------------------------------------------ the simple demo: glow and popups

        /// <summary>
        /// A steady magenta glow behind the window while the agent's bubble speaks about it. It reaches 20 mm past each
        /// edge. It fades in and out once; it never pulses, because each color change sends the mesh to the headset again.
        /// </summary>
        public void SetGlow(bool on)
        {
            if (on == glowOn) return;
            glowOn = on;
            var theme = MZTheme.Current;
            if (on)
            {
                if (glow != null) MZUI.Kill(glow.gameObject);
                // The soft shape reaches 8 mm past the window and fades out over 14 mm more, so the glow is strong at the
                // window's edge and gone 20 mm out.
                glow = MZUI.Shadow(glowLayer, Size.x * 0.5f, Size.y * 0.5f, Size.x + 16f, Size.y + 16f, GlowGrow - 6f, 0f, 1f);
                glow.name = "Agent glow";
                Color magenta = theme != null ? theme.agentMagenta : MZTheme.AgentMagenta;
                Color c = MZTheme.WithAlpha(magenta, GlowAlpha);
                // The crisp edge: a magenta rounded rect 3 mm larger than the window, behind the opaque white card,
                // so only a 3 mm band shows at the window's edge.
                if (glowEdge != null) MZUI.Kill(glowEdge.gameObject);
                glowEdge = MZUI.Rounded(glowLayer, "Agent edge", magenta, SimpleRadius + GlowEdge);
                MZUI.Place(glowEdge.rectTransform, -GlowEdge, -GlowEdge, Size.x + 2f * GlowEdge, Size.y + 2f * GlowEdge);
                Color e = MZTheme.WithAlpha(magenta, GlowEdgeAlpha);
                if (Application.isPlaying)
                {
                    glow.color = MZTheme.WithAlpha(c, 0f);
                    MZTween.Tint(glow, c, MZTween.FadeTime);
                    glowEdge.color = MZTheme.WithAlpha(e, 0f);
                    MZTween.Tint(glowEdge, e, MZTween.FadeTime);
                }
                else
                {
                    glow.color = c;
                    glowEdge.color = e;
                }
                return;
            }
            if (glow == null) return;
            var g = glow;
            var ge = glowEdge;
            glow = null;
            glowEdge = null;
            if (!Application.isPlaying)
            {
                MZUI.Kill(g.gameObject);
                if (ge != null) MZUI.Kill(ge.gameObject);
                return;
            }
            MZTween.Tint(g, MZTheme.WithAlpha(g.color, 0f), 0.2f, () => { if (g != null) MZUI.Kill(g.gameObject); });
            if (ge != null) MZTween.Tint(ge, MZTheme.WithAlpha(ge.color, 0f), 0.2f, () => { if (ge != null) MZUI.Kill(ge.gameObject); });
        }

        /// <summary>Opens the "Share with" picker on the viewer's own window, or returns the one already open.</summary>
        public MZSharePicker OpenSharePicker()
        {
            if (sharePicker != null) return sharePicker;
            var app = world != null && world.State != null ? world.State.App(AppId) : null;
            if (app == null || app.owner != world.Viewer || popupLayer == null) return null;
            CloseValuePicker();
            world.CloseOtherPopups(this);
            sharePicker = MZSharePicker.Open(world, this, popupLayer);
            world.MarkDirty();
            return sharePicker;
        }

        public void CloseSharePicker()
        {
            if (sharePicker == null) return;
            var p = sharePicker;
            sharePicker = null;
            p.Close();
        }

        void ToggleSharePicker()
        {
            if (sharePicker != null) CloseSharePicker();
            else OpenSharePicker();
        }

        /// <summary>
        /// Opens the "Change to" card on the viewer's own talk length window. It lists each different value from
        /// windows the viewer can see. With no other value it shows a toast instead and returns null.
        /// </summary>
        public MZValuePicker OpenValuePicker()
        {
            if (valuePicker != null) return valuePicker;
            var s = world != null ? world.State : null;
            var app = s != null ? s.App(AppId) : null;
            if (app == null || app.owner != world.Viewer || app.facts.Count == 0 || popupLayer == null) return null;
            var options = s.ValueOptions(world.Viewer, AppId, app.facts[0].key);
            if (options.Count == 0)
            {
                Toast(NoOtherValueMessage);
                return null;
            }
            CloseSharePicker();
            world.CloseOtherPopups(this);
            float top = Size.y - SimplePad - AudienceH - 2f;
            valuePicker = MZValuePicker.Open(world, this, popupLayer, app.facts[0].key, options, top, audienceLabel != null ? audiencePillWidth : 0f);
            world.MarkDirty();
            return valuePicker;
        }

        public void CloseValuePicker()
        {
            if (valuePicker == null) return;
            var p = valuePicker;
            valuePicker = null;
            p.Close();
        }

        /// <summary>Closes the "Share with" picker and the "Change to" card.</summary>
        public void ClosePopups()
        {
            CloseSharePicker();
            CloseValuePicker();
        }

        /// <summary>A popup closed itself (a choice, or 8 s with no choice).</summary>
        internal void OnPopupClosed(MonoBehaviour popup)
        {
            if (popup == sharePicker) sharePicker = null;
            if (popup == valuePicker) valuePicker = null;
            if (world != null) world.MarkDirty();
        }

        // ------------------------------------------------------------------ the simple demo: the scripted drag

        /// <summary>
        /// The guided run's drag (Next on step 1). It shows the same lift, pill, label, and highlight as a hand drag,
        /// moves the window over the target cell, 20 mm in front of the zone, over 1.2 s, and then drops it with
        /// TryMove, as a hand drag does. With hold, the window stays lifted over the cell until ReleaseScriptedDrag,
        /// for a screenshot. A cell below 0, or a taken cell, means the zone's first free cell. Returns false when the
        /// drag cannot start.
        /// </summary>
        public bool PlayScriptedDrag(string zoneId, int cell, System.Action<MoveResult> done = null, bool hold = false)
        {
            var s = world != null ? world.State : null;
            var zv = world != null ? world.ZoneViewFor(zoneId) : null;
            var zone = s != null ? s.Zone(zoneId) : null;
            if (s == null || zv == null || zone == null || dragging || ZoneView == null) return false;
            if (cell < 0 || !zone.IsCellEmpty(cell)) cell = zone.FirstEmptyCell();
            if (cell < 0 || s.CheckMove(world.Viewer, AppId, zoneId, cell) != MoveResult.Ok) return false;
            CancelDrag();
            ClosePopups();
            scripted = true;
            scriptedHold = hold;
            scriptedDone = done;
            scriptedZone = zv;
            scriptedCell = cell;
            scriptedStart = MZTime.Now;
            StartLift();

            var r = zv.PanelRect(cell);
            Vector3 cellCenter = zv.Grid.TransformPoint(new Vector3(r.center.x, -r.center.y, 0f));
            Vector3 toEye = Eye - cellCenter;
            Vector3 target = cellCenter + (toEye.sqrMagnitude > 1e-6f ? toEye.normalized * DragLift : Vector3.zero);
            var parent = transform.parent;
            Vector3 localTarget = parent != null ? parent.InverseTransformPoint(target) : target;
            Quaternion facing = world.FacingRotation(cellCenter);
            Quaternion localFacing = parent != null ? Quaternion.Inverse(parent.rotation) * facing : facing;
            MZTween.LocalRotation(transform, localFacing, ScriptedDragTime);
            MZTween.LocalPosition(transform, localTarget, ScriptedDragTime, OnScriptedArrive);
            return true;
        }

        void OnScriptedArrive()
        {
            if (!scripted) return;
            dragPoint = transform.position;
            UpdateHover();
            if (scriptedHold) return;
            FinishScriptedDrag();
        }

        /// <summary>Drops a scripted drag that was started with hold.</summary>
        public void ReleaseScriptedDrag()
        {
            if (!scripted) return;
            scriptedHold = false;
            if (!MZTween.IsRunning(transform)) FinishScriptedDrag();
        }

        void FinishScriptedDrag()
        {
            if (!scripted) return;
            var s = world != null ? world.State : null;
            scripted = false;
            var done = scriptedDone;
            scriptedDone = null;
            // Drop where the script aimed, as the hand would have.
            if (scriptedZone != null && s != null)
            {
                if (hoverZone != null && hoverZone != scriptedZone) hoverZone.SetHighlight(-1);
                hoverZone = scriptedZone;
                hoverCell = scriptedCell;
                hoverResult = s.CheckMove(world.Viewer, AppId, scriptedZone.ZoneId, scriptedCell);
            }
            var zone = scriptedZone;
            scriptedZone = null;
            Drop();
            var placed = s != null ? s.ZoneOf(AppId) : null;
            done?.Invoke(placed != null && zone != null && placed.id == zone.ZoneId ? MoveResult.Ok : MoveResult.NoChange);
        }

        /// <summary>
        /// A Vision Pro pinch drag, read every frame from the pinch's 3D point (see MZDragPlane). It follows OnDrag:
        /// a plain pinch never lifts the window in the simple demo, and a refusal shows once.
        /// </summary>
        void SpatialDrag()
        {
            if (!dragPlane.TryPoll(out Vector3 p))
            {
                // The pinch ended, even if no pointer up reached the window: drop it now.
                if (dragPlane.PinchEnded) OnPointerUp(null);
                return;
            }
            if (Simple && !dragging && !refusalShown && dragPlane.HandTravel < TouchLiftDistance) return;
            if (refusal != null)
            {
                if (!refusalShown) { Toast(refusal); refusalShown = true; }
                return;
            }
            if (!dragging) StartLift();
            MoveTo(p);
            UpdateHover();
        }

        void Update()
        {
            if (pressed && dragPlane != null && dragPlane.IsSpatial && !scripted) SpatialDrag();
            // While a scripted drag moves the window, the zone under it lights up and the pill and label follow, as in a hand drag.
            if (!scripted || !dragging) return;
            dragPoint = transform.position;
            UpdateHover();
        }
    }
}
