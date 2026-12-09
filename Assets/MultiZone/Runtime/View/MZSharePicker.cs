using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MultiZone.View
{
    /// <summary>
    /// The "Share with" picker of the simple demo. A pinch on the audience label of one of your
    /// windows opens it: a white card, 400 x 190 mm, 20 mm in front of the window, with its bottom edge on the
    /// window's bottom edge. It has four round choices from narrow to wide: "Only you", the two teammates, and
    /// "Everyone" (MZTeamState.ShareChoices). The current choice has a ring in its zone color and a check. One pinch
    /// on a choice closes the card and moves the window to the first free cell of that zone with TryMove, the same
    /// call a drag makes. The card covers the label that opened it, so a pinch on the card outside the choices closes
    /// it, and so do a viewer change, a rebuild of the window, and 8 s with no choice. Pinching the current choice
    /// also closes it and moves nothing. The card is a nested canvas with sorting order 42. Every choice is a button
    /// with an MZDragSink, and the card itself takes pointer down and drag, so a pinch on the card never starts a
    /// window drag.
    /// </summary>
    public sealed class MZSharePicker : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerClickHandler
    {
        public const float Width = 400f;
        public const float Height = 190f;
        public const float Lift = 20f;
        /// <summary>76 mm, about 2.3 degrees at the left zone's 1.8 m, so a gaze and pinch finds each choice.</summary>
        public const float ChoiceSize = 76f;
        /// <summary>A pinch on the card closes it only after it has been open this long, so the click that opened it never closes it.</summary>
        public const float CloseGuard = 0.3f;
        public const float RingWidth = 5f;
        public const float TimeOut = 8f;
        public const int SortingOrder = 42;

        /// <summary>The window the picker is open on.</summary>
        public string AppId { get; private set; }
        public RectTransform Rect => (RectTransform)transform;
        /// <summary>The choice labels in order, such as "Only you", "Alice", "Bob", "Everyone".</summary>
        public List<string> Labels { get; } = new List<string>();
        /// <summary>The label of the current choice: the zone the window is in now.</summary>
        public string Current { get; private set; }

        MZWorld world;
        MZPanelView panel;
        readonly Dictionary<string, Button> buttons = new Dictionary<string, Button>();
        readonly Dictionary<string, string> zoneOf = new Dictionary<string, string>();
        float age;
        bool closing;

        public static MZSharePicker Open(MZWorld world, MZPanelView panel, RectTransform layer)
        {
            var s = world.State;
            var theme = MZTheme.Current;
            var rt = MZUI.Node("Share with", layer);
            MZUI.Overlay(rt.gameObject, SortingOrder, true);
            var picker = rt.gameObject.AddComponent<MZSharePicker>();
            picker.world = world;
            picker.panel = panel;
            picker.AppId = panel.AppId;
            // Centered on the window, with its bottom edge on the window's bottom edge, 20 mm in front.
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(Width, Height);
            rt.anchoredPosition3D = new Vector3((panel.Size.x - Width) * 0.5f, -(panel.Size.y - Height), -Lift);

            MZUI.Shadow(rt, Width * 0.5f, Height * 0.5f, Width, Height, 18f, 8f, 0.3f);
            var card = MZUI.Rounded(rt, "Card", Color.white, 20f);
            MZUI.Place(card.rectTransform, 0f, 0f, Width, Height);
            card.raycastTarget = true;   // a pinch on the card stops here (OnPointerDown) instead of reaching the window
            var title = MZUI.Label(card.transform, "Title", "Share with", 20f, theme.ink, FontStyles.Bold, TextAlignmentOptions.TopLeft, false);
            MZUI.Place(title.rectTransform, 20f, 16f, Width - 40f, 26f);

            var zone = s.ZoneOf(panel.AppId);
            var choices = s.ShareChoices(world.Viewer);
            float gap = (Width - choices.Count * ChoiceSize) / (choices.Count + 1);
            float x = gap, cy = 56f + ChoiceSize * 0.5f;
            foreach (var c in choices)
            {
                picker.Labels.Add(c.label);
                picker.zoneOf[c.label] = c.zoneId;
                bool current = zone != null && zone.id == c.zoneId;
                if (current) picker.Current = c.label;
                picker.BuildChoice(card.transform, s, c, x + ChoiceSize * 0.5f, cy, current);
                x += ChoiceSize + gap;
            }

            if (Application.isPlaying)
            {
                var g = rt.gameObject.AddComponent<CanvasGroup>();
                MZTween.Fade(g, 0f, 1f, 0.18f);
            }
            return picker;
        }

        void BuildChoice(Transform card, MZTeamState s, MZShareChoice c, float cx, float cy, bool current)
        {
            var theme = MZTheme.Current;
            Color zoneColor = c.kind == MZZoneKind.Private ? theme.slate : c.kind == MZZoneKind.Team ? theme.team : theme.UserColor(c.userId);
            if (current)
            {
                // A ring in the zone color, with a white gap, and a small check.
                Color ringColor = c.kind == MZZoneKind.Pair ? theme.pair : zoneColor;
                float outer = ChoiceSize + 2f * (RingWidth + 4f);
                var ring = MZUI.Circle(card, "Current ring", ringColor);
                MZUI.PlaceCenter(ring.rectTransform, cx, cy, outer, outer);
                var gapDisc = MZUI.Circle(card, "Current gap", Color.white);
                MZUI.PlaceCenter(gapDisc.rectTransform, cx, cy, outer - 2f * RingWidth, outer - 2f * RingWidth);
            }

            var circle = MZUI.Circle(card, "Choice " + c.label, zoneColor);
            MZUI.PlaceCenter(circle.rectTransform, cx, cy, ChoiceSize, ChoiceSize);
            if (c.kind == MZZoneKind.Private)
            {
                var lockIcon = MZUI.Icon(circle.transform, MZIcon.Lock, Color.white, 32f);
                MZUI.PlaceCenter(lockIcon, ChoiceSize * 0.5f, ChoiceSize * 0.5f, 32f, 32f);
            }
            else if (c.kind == MZZoneKind.Team)
            {
                // Three small avatars inside the teal circle.
                var people = s.AudienceOf(s.Zone(c.zoneId));
                float a = 22f, step = 17f;
                float x = (ChoiceSize - (a + (people.Count - 1) * step)) * 0.5f;
                foreach (var id in people)
                {
                    var u = s.User(id);
                    var back = MZUI.Circle(circle.transform, "Face ring", Color.white);
                    MZUI.Place(back.rectTransform, x - 1.5f, (ChoiceSize - a) * 0.5f - 1.5f, a + 3f, a + 3f);
                    var av = MZUI.Avatar(circle.transform, "Face", u != null ? u.Initial : "?", theme.UserColor(id), a);
                    MZUI.Place(av, x, (ChoiceSize - a) * 0.5f, a, a);
                    x += step;
                }
            }
            else
            {
                var u = s.User(c.userId);
                var initial = MZUI.Label(circle.transform, "Initial", u != null ? u.Initial : "?", 36f, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, false);
                MZUI.Stretch(initial.rectTransform);
            }
            string label = c.label;
            buttons[label] = MZUI.AddButton(circle, () => Choose(label));

            if (current)
            {
                float b = 24f;
                var badge = MZUI.Circle(card, "Check badge", theme.white);
                MZUI.PlaceCenter(badge.rectTransform, cx + ChoiceSize * 0.36f, cy - ChoiceSize * 0.36f, b + 4f, b + 4f);
                var fill = MZUI.Circle(badge.transform, "Fill", c.kind == MZZoneKind.Pair ? theme.pair : zoneColor);
                MZUI.Stretch(fill.rectTransform, 2f, 2f, 2f, 2f);
                var check = MZUI.CheckMark(fill.transform, Color.white, b * 0.7f);
                MZUI.PlaceCenter(check, b * 0.5f, b * 0.5f, b * 0.7f, b * 0.7f);
            }

            var name = MZUI.Label(card, "Name", c.label, 16f, theme.ink, current ? FontStyles.Bold : FontStyles.Normal, TextAlignmentOptions.Top, false);
            MZUI.PlaceCenter(name.rectTransform, cx, cy + ChoiceSize * 0.5f + 20f, ChoiceSize + 30f, 22f);
        }

        /// <summary>The button of a choice by its label ("Only you", "Alice", "Everyone"), or null.</summary>
        public Button FindChoice(string label) => label != null && buttons.TryGetValue(label, out var b) ? b : null;

        /// <summary>The zone a choice moves the window into, or null.</summary>
        public string ZoneFor(string label) => label != null && zoneOf.TryGetValue(label, out var z) ? z : null;

        /// <summary>The label of the choice that moves the window into a zone, or null.</summary>
        public string LabelForZone(string zoneId)
        {
            foreach (var kv in zoneOf) if (kv.Value == zoneId) return kv.Key;
            return null;
        }

        /// <summary>
        /// A pinch on a choice: the card closes and the window moves to the first free cell of the choice's zone, as
        /// a drag there would move it. A full zone shows "That zone is full. Move a window out first."
        /// </summary>
        public void Choose(string label)
        {
            if (closing || world == null || world.State == null) return;
            string zoneId = ZoneFor(label);
            var s = world.State;
            var p = panel;
            Close();
            if (zoneId == null) return;
            var r = s.TryMove(world.Viewer, AppId, zoneId, -1);
            world.NoteDrop();
            if (r == MoveResult.ZoneFull && p != null) p.Toast(MZPanelView.ZoneFullMessage);
        }

        /// <summary>Closes the card. It fades out over 0.15 s in play mode.</summary>
        public void Close()
        {
            if (closing) return;
            closing = true;
            if (panel != null) panel.OnPopupClosed(this);
            var g = GetComponent<CanvasGroup>();
            if (!Application.isPlaying || g == null) { MZUI.Kill(gameObject); return; }
            g.blocksRaycasts = false;
            MZTween.Alpha(g, 0f, 0.15f, () => { if (this != null) MZUI.Kill(gameObject); });
        }

        public bool IsClosing => closing;

        void Update()
        {
            if (closing) return;
            age += MZTime.Delta;
            if (age >= TimeOut) Close();
        }

        public void OnPointerDown(PointerEventData eventData) { }
        public void OnDrag(PointerEventData eventData) { }

        /// <summary>A pinch on the card outside the choices closes it. The choices have their own buttons, which take their pinches first.</summary>
        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData == null || eventData.button != PointerEventData.InputButton.Left || age < CloseGuard) return;
            Close();
        }
    }

    /// <summary>
    /// The "Change to" card of the simple demo. A pinch on the big value of your own talk length window opens it under
    /// the number. It lists each different value from windows you can see (MZTeamState.ValueOptions), as a 64 mm pill
    /// with the icon of the window it comes from and the value, such as the envelope and "10 min". It never lists a
    /// value from a window you cannot see. One pinch calls SetFact, the same call any change of a window makes, and
    /// closes the card. It closes like the "Share with" picker, a pinch on the card outside the pills closes it too,
    /// and it is a nested canvas with sorting order 42. It is at least as wide as the window's audience label, which
    /// it covers, so no part of the label sticks out beside it.
    /// </summary>
    public sealed class MZValuePicker : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerClickHandler
    {
        /// <summary>72 mm, about 2.3 degrees at 1.8 m.</summary>
        public const float PillH = 72f;
        public const float Pad = 16f;
        public const float Lift = 20f;
        public const float TimeOut = 8f;
        public const int SortingOrder = 42;

        public string AppId { get; private set; }
        public string Key { get; private set; }
        /// <summary>The values offered, in order.</summary>
        public List<MZSourceOption> Options { get; } = new List<MZSourceOption>();
        public RectTransform Rect => (RectTransform)transform;

        MZWorld world;
        MZPanelView panel;
        readonly List<Button> buttons = new List<Button>();
        float age;
        bool closing;

        /// <summary>
        /// Opens the card on a window, with its top edge this far below the window's top edge. coverWidth is the width
        /// of the audience label it covers (0 for none); the card is then at least that wide plus 4 mm on each side.
        /// </summary>
        public static MZValuePicker Open(MZWorld world, MZPanelView panel, RectTransform layer, string key, List<MZSourceOption> options, float top, float coverWidth = 0f)
        {
            var s = world.State;
            var theme = MZTheme.Current;
            var rt = MZUI.Node("Change to", layer);
            MZUI.Overlay(rt.gameObject, SortingOrder, true);
            var picker = rt.gameObject.AddComponent<MZValuePicker>();
            picker.world = world;
            picker.panel = panel;
            picker.AppId = panel.AppId;
            picker.Key = key;
            picker.Options.AddRange(options);

            // Measure the pills first, so the card fits them.
            var pills = new List<RectTransform>();
            var holder = MZUI.Node("Pills", rt);
            float x = Pad;
            for (int i = 0; i < options.Count; i++)
            {
                var o = options[i];
                var src = s.App(o.appId);
                var pill = MZUI.Pill(holder, "Value " + MZWording.Num(o.number), theme.lightColor, PillH);
                float tile = 40f;
                var tileImg = MZUI.Rounded(pill.transform, "Icon tile", theme.UserColor(src != null ? src.owner : ""), 9f);
                MZUI.Place(tileImg.rectTransform, 12f, (PillH - tile) * 0.5f, tile, tile);
                var icon = MZUI.Icon(tileImg.transform, MZUI.IconFromName(src != null ? src.icon : ""), Color.white, 26f);
                MZUI.PlaceCenter(icon, tile * 0.5f, tile * 0.5f, 26f, 26f);
                var app = s.App(panel.AppId);
                string text = MZWording.Phrase(app, key, o.number, o.text);
                var label = MZUI.Label(pill.transform, "Label", text, 24f, theme.ink, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, false);
                float tw = Mathf.Ceil(MZUI.MeasureWidth(label)) + 1f;
                MZUI.Place(label.rectTransform, 12f + tile + 12f, 0f, tw, PillH);
                float w = 12f + tile + 12f + tw + 22f;
                MZUI.Place(pill.rectTransform, x, Pad + 30f, w, PillH);
                int index = i;
                picker.buttons.Add(MZUI.AddButton(pill, () => picker.Choose(index)));
                pills.Add(pill.rectTransform);
                x += w + 10f;
            }
            // The card starts 4 mm left of the label, so 12 mm more than the label's width leaves 8 mm to its right.
            float width = Mathf.Max(Mathf.Max(200f, x - 10f + Pad), coverWidth > 0f ? coverWidth + 12f : 0f);
            float height = Pad + 30f + PillH + Pad;

            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(width, height);
            rt.anchoredPosition3D = new Vector3(MZPanelView.SimplePad - 4f, -top, -Lift);
            MZUI.Stretch(holder);

            var shadow = MZUI.Shadow(rt, width * 0.5f, height * 0.5f, width, height, 18f, 8f, 0.3f);
            var card = MZUI.Rounded(rt, "Card", Color.white, 18f);
            MZUI.Place(card.rectTransform, 0f, 0f, width, height);
            card.raycastTarget = true;
            shadow.transform.SetAsFirstSibling();
            card.transform.SetSiblingIndex(1);
            var title = MZUI.Label(rt, "Title", "Change to", 18f, theme.ink, FontStyles.Bold, TextAlignmentOptions.TopLeft, false);
            MZUI.Place(title.rectTransform, Pad + 4f, Pad, width - 2f * Pad, 24f);

            if (Application.isPlaying)
            {
                var g = rt.gameObject.AddComponent<CanvasGroup>();
                MZTween.Fade(g, 0f, 1f, 0.18f);
            }
            return picker;
        }

        /// <summary>The button of a value, such as "10 min", or null.</summary>
        public Button FindValue(float number)
        {
            for (int i = 0; i < Options.Count; i++) if (MZNumber.Same(Options[i].number, number)) return buttons[i];
            return null;
        }

        /// <summary>A pinch on a value: the owner's window takes it with SetFact, and the card closes.</summary>
        public void Choose(int index)
        {
            if (closing || world == null || world.State == null || index < 0 || index >= Options.Count) return;
            var s = world.State;
            var o = Options[index];
            var app = s.App(AppId);
            Close();
            if (app == null) return;
            s.SetFact(app.id, Key, o.number, MZWording.Phrase(app, Key, o.number, o.text), world.Viewer);
        }

        /// <summary>Takes the value with this number, if the card offers it.</summary>
        public bool ChooseNumber(float number)
        {
            for (int i = 0; i < Options.Count; i++)
                if (MZNumber.Same(Options[i].number, number)) { Choose(i); return true; }
            return false;
        }

        public void Close()
        {
            if (closing) return;
            closing = true;
            if (panel != null) panel.OnPopupClosed(this);
            var g = GetComponent<CanvasGroup>();
            if (!Application.isPlaying || g == null) { MZUI.Kill(gameObject); return; }
            g.blocksRaycasts = false;
            MZTween.Alpha(g, 0f, 0.15f, () => { if (this != null) MZUI.Kill(gameObject); });
        }

        public bool IsClosing => closing;

        void Update()
        {
            if (closing) return;
            age += MZTime.Delta;
            if (age >= TimeOut) Close();
        }

        public void OnPointerDown(PointerEventData eventData) { }
        public void OnDrag(PointerEventData eventData) { }

        /// <summary>A pinch on the card outside the pills closes it.</summary>
        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData == null || eventData.button != PointerEventData.InputButton.Left || age < MZSharePicker.CloseGuard) return;
            Close();
        }
    }
}
