using System.Collections.Generic;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MultiZone.View
{
    /// <summary>
    /// The agent's bubble in the simple demo. It shows one short line to its listener, to the
    /// right of the orb: dark glass with a magenta outline, the "Only you" label on top, the line in white with the
    /// numbers in bold, and at most two buttons. A small turned square on its left edge points at the orb.
    ///
    /// The orb glows first, and the bubble opens by itself 2 s later, unless the viewer is dragging a window or has
    /// a picker open, or dropped a window less than 1.5 s ago. A pinch on the orb opens it at once. Opening calls
    /// MZMediator.Speak, which marks the line spoken. The words appear in 4 steps over 0.6 s through
    /// maxVisibleWords, so the text is built only 4 times. After 20 s with no answer the bubble folds back into the
    /// orb. Each button calls MZMediator.Press with the button's action. The bubble checks the line with
    /// FindPrivacyLeak again before it shows it, and it closes when the line is no longer open.
    ///
    /// It is a nested canvas with sorting order 36, 10 mm in front of the orb. It makes no sound.
    /// </summary>
    public sealed class MZCaptionView : MonoBehaviour
    {
        public const int SortingOrder = 36;
        public const float Width = 560f;
        public const float Pad = 24f;
        public const float Radius = 28f;
        public const float LabelH = 36f;
        /// <summary>The buttons are 64 mm tall, about 2.3 degrees at the bubble's 1.6 m, so a gaze and pinch finds them.</summary>
        public const float ButtonH = 64f;
        public const float ButtonGap = 20f;
        /// <summary>Extra space between the two lines of text, in hundredths of an em.</summary>
        public const float LineSpacing = 6f;
        public const float TextSize = 24f;
        public const float PointerSize = 24f;
        /// <summary>The magenta edge of the pointer: a slightly larger turned square behind it, as the outline is behind the glass.</summary>
        public const float PointerEdgeSize = 27f;
        public const float OpenTime = 0.25f;
        public const float RevealTime = 0.6f;
        public const int RevealSteps = 4;
        public const float AutoOpenDelay = 2f;
        public const float AfterDropDelay = 1.5f;
        public const float FoldAfter = 20f;
        public const float NothingNewTime = 2f;
        public const float SlideFrom = 16f;
        public const string NothingNew = "Nothing new for you right now.";
        /// <summary>
        /// The glass is opaque. The spec asks for alpha 0.92, but the scene blends colors in linear space, so 8 percent
        /// of the magenta outline shape behind the glass, and of a light room, turned the dark navy plum and gray.
        /// </summary>
        public const float GlassAlpha = 1f;
        /// <summary>The canvas holds the bubble at its left edge, centered on the orb's height.</summary>
        public static readonly Vector2 CanvasSize = new Vector2(Width, 300f);

        /// <summary>
        /// When true, the bubble opens by itself 2 s after the orb starts to glow. If testers find that pushy, set it
        /// to false, and the bubble opens only on a pinch on the orb.
        /// </summary>
        public static bool AutoOpen = true;

        /// <summary>The guide's Play sets this, so the bubble opens on the recording's own schedule.</summary>
        public bool SuppressAutoOpen { get; set; }
        /// <summary>True while the bubble is shown and not closing.</summary>
        public bool IsOpen => bubble != null && !closing;
        /// <summary>True while the bubble shows a line (not "Nothing new for you right now.").</summary>
        public bool HasLine => IsOpen && !string.IsNullOrEmpty(CardId);
        /// <summary>The line shown, or null.</summary>
        public string CardId { get; private set; }
        /// <summary>The text shown, as plain text.</summary>
        public string Text { get; private set; }
        public float OpenedAt { get; private set; }
        public RectTransform Bubble => bubble;
        public CanvasGroup Group => group;
        /// <summary>The words shown so far. The reveal ends with every word.</summary>
        public int VisibleWords => line != null ? line.maxVisibleWords : 0;
        public bool Revealed => line == null || line.maxVisibleWords >= totalWords;

        MZWorld world;
        RectTransform canvasRoot;
        RectTransform bubble;
        CanvasGroup group;
        TextMeshProUGUI line;
        CanvasGroup revealClock;
        float revealStart = -1f;
        int totalWords;
        bool closing;
        string shown;
        readonly List<Button> buttons = new List<Button>();
        readonly List<MZCardButton> buttonData = new List<MZCardButton>();

        static readonly Regex Number = new Regex(@"\d+(\.\d+)?");

        public static MZCaptionView Create(MZWorld world, RectTransform canvasRoot)
        {
            var v = canvasRoot.gameObject.AddComponent<MZCaptionView>();
            v.world = world;
            v.canvasRoot = canvasRoot;
            return v;
        }

        // ------------------------------------------------------------------ opening and closing

        /// <summary>
        /// Opens the bubble with one of the viewer's open lines and marks it spoken. Returns false when the line is
        /// not the viewer's, is not open, or fails the privacy check.
        /// </summary>
        public bool Open(string cardId)
        {
            var s = world != null ? world.State : null;
            var card = s != null ? s.Card(cardId) : null;
            if (card == null || card.recipient != world.Viewer || !card.IsOpen) return false;
            // A second guard behind the mediator's own check: a line that fails the privacy rule right now is never
            // shown. It checks the long strings and every number in the line and its buttons.
            if (MZMediator.FindSimpleLeak(s, card) != null) return false;
            CloseNow();
            CardId = card.id;
            Build(card.text, card.buttons);
            OpenedAt = MZTime.Now;
            AnimateIn();
            world.Mediator.Speak(card.id, world.Viewer);
            AfterChange();
            return true;
        }

        /// <summary>The orb was pinched at rest with nothing to say. The bubble says so for 2 s, with no buttons.</summary>
        public void ShowNothingNew()
        {
            CloseNow();
            CardId = null;
            Build(NothingNew, null);
            OpenedAt = MZTime.Now;
            AnimateIn();
            AfterChange();
        }

        /// <summary>Closes the bubble: it shrinks toward the orb and fades out in 0.25 s.</summary>
        public void Close()
        {
            if (bubble == null || closing) return;
            if (!Application.isPlaying) { CloseNow(); AfterChange(); return; }
            closing = true;
            CardId = null;
            var b = bubble;
            group.blocksRaycasts = false;
            MZTween.Scale(b, Vector3.one * 0.6f, OpenTime);
            MZTween.Anchored(b, new Vector3(-SlideFrom, 0f, 0f), OpenTime);
            MZTween.Alpha(group, 0f, OpenTime, () =>
            {
                if (b != null) MZUI.Kill(b.gameObject);
                if (bubble == b) { bubble = null; closing = false; }
            });
            AfterChange();
        }

        /// <summary>Removes the bubble at once, with no animation. A viewer change does this.</summary>
        public void CloseNow()
        {
            if (bubble != null) MZUI.Kill(bubble.gameObject);
            bubble = null;
            group = null;
            line = null;
            revealClock = null;
            closing = false;
            CardId = null;
            Text = null;
            shown = null;
            buttons.Clear();
            buttonData.Clear();
        }

        void AfterChange()
        {
            if (world == null) return;
            if (world.Orb != null) world.Orb.Refresh();
            world.MarkDirty();
        }

        void AnimateIn()
        {
            if (!Application.isPlaying)
            {
                group.alpha = 1f;
                if (line != null) line.maxVisibleWords = 99999;
                return;
            }
            // Fades in, grows from 0.92 to 1, and slides 16 mm out from the orb's side.
            bubble.localScale = Vector3.one * 0.92f;
            bubble.anchoredPosition3D = new Vector3(-SlideFrom, 0f, 0f);
            MZTween.Scale(bubble, Vector3.one, OpenTime);
            MZTween.Anchored(bubble, Vector3.zero, OpenTime);
            MZTween.Fade(group, 0f, 1f, OpenTime);
            // The words appear in 4 steps. A clock tween keeps MZTween busy until the last step, so a test that waits
            // for every tween to end sees the whole line.
            if (line != null)
            {
                revealStart = MZTime.Now;
                line.maxVisibleWords = Mathf.Max(1, Mathf.CeilToInt(totalWords / (float)RevealSteps));
                MZTween.Fade(revealClock, 0f, 1f, RevealTime, () =>
                {
                    revealStart = -1f;
                    if (line != null) line.maxVisibleWords = 99999;
                });
            }
        }

        // ------------------------------------------------------------------ building

        void Build(string text, List<MZCardButton> data)
        {
            var theme = MZTheme.Current;
            Text = text;
            shown = Signature(text, data);
            bubble = MZUI.Node("Bubble", canvasRoot);
            bubble.anchorMin = bubble.anchorMax = new Vector2(0f, 0.5f);
            bubble.pivot = new Vector2(0f, 0.5f);
            MZUI.Overlay(bubble.gameObject, SortingOrder, true);
            group = bubble.gameObject.AddComponent<CanvasGroup>();
            var clock = MZUI.Node("Reveal clock", bubble);
            revealClock = clock.gameObject.AddComponent<CanvasGroup>();
            BuildContent(text, data, theme);
        }

        void BuildContent(string text, List<MZCardButton> data, MZTheme theme)
        {
            buttons.Clear();
            buttonData.Clear();
            float inner = Width - 2f * Pad;

            line = MZUI.Label(bubble, "Line", RichLine(text), TextSize, Color.white, FontStyles.Normal, TextAlignmentOptions.TopLeft, true, true);
            line.lineSpacing = LineSpacing;
            float lineH = Mathf.Ceil(MZUI.Measure(line, inner).y + 0.5f);
            totalWords = CountWords(text);

            bool hasButtons = data != null && data.Count > 0;
            float h = Pad + LabelH + 14f + lineH + (hasButtons ? 18f + ButtonH : 0f) + Pad;
            bubble.sizeDelta = new Vector2(Width, h);
            bubble.anchoredPosition3D = Vector3.zero;

            // The pointer: a square turned 45 degrees on the left edge, pointing at the orb. Its magenta edge is a
            // slightly larger square behind everything. The dark square itself is drawn after the glass, in the same
            // color, so it covers the magenta outline where it meets the bubble and the two read as one shape.
            var pointerEdge = MZUI.Img(bubble, "Pointer edge", null, MZTheme.WithAlpha(theme.agentMagenta, 0.5f), false);
            MZUI.PlaceCenter(pointerEdge.rectTransform, 1f, h * 0.5f, PointerEdgeSize, PointerEdgeSize);
            pointerEdge.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            // The outline is a slightly larger magenta shape behind the glass, because a 9-sliced outline's stroke
            // grows with its corner radius and would be 7 mm thick at a 28 mm radius.
            var edge = MZUI.Rounded(bubble, "Outline", MZTheme.WithAlpha(theme.agentMagenta, 0.5f), Radius + 2f);
            MZUI.Stretch(edge.rectTransform);
            var glass = MZUI.Rounded(bubble, "Glass", MZTheme.WithAlpha(theme.bubble, GlassAlpha), Radius);
            MZUI.Stretch(glass.rectTransform, 2f, 2f, 2f, 2f);
            glass.raycastTarget = true;   // a pinch on the glass stops at the bubble
            glass.gameObject.AddComponent<MZBubbleSink>();
            var pointer = MZUI.Img(bubble, "Pointer", null, MZTheme.WithAlpha(theme.bubble, GlassAlpha), false);
            MZUI.PlaceCenter(pointer.rectTransform, 1f, h * 0.5f, PointerSize, PointerSize);
            pointer.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);

            var only = MZPanelView.AudiencePill(bubble, "Only you", "Only you", theme.slate, null, null, LabelH, 16f, false, null);
            MZUI.Place(only, Pad, Pad, only.sizeDelta.x, LabelH);
            line.transform.SetAsLastSibling();
            MZUI.Place(line.rectTransform, Pad, Pad + LabelH + 14f, inner, lineH);

            if (hasButtons)
            {
                float x = Pad, y = h - Pad - ButtonH;
                for (int i = 0; i < data.Count && i < 2; i++)
                {
                    var d = data[i];
                    int index = i;
                    bool first = i == 0;
                    var b = MZUI.Button(bubble, "Button " + d.label, d.label, ButtonH, Color.white, first ? theme.ink : Color.white,
                        () => Press(index), 20f, 0f, 24f);
                    if (!first)
                    {
                        // A clear button with a 2 mm white outline: the white pill shows only at the edge of a dark pill.
                        var hole = MZUI.Pill(b.rect, "Inside", theme.bubble, ButtonH - 4f);
                        MZUI.Stretch(hole.rectTransform, 2f, 2f, 2f, 2f);
                        hole.transform.SetAsFirstSibling();
                    }
                    MZUI.Place(b.rect, x, y, b.width, ButtonH);
                    x += b.width + ButtonGap;
                    buttons.Add(b.button);
                    buttonData.Add(d);
                }
            }
        }

        /// <summary>The line with every number in bold.</summary>
        static string RichLine(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            return Number.Replace(text.Replace("<", "‹"), m => "<b>" + m.Value + "</b>");
        }

        static int CountWords(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            return text.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries).Length;
        }

        static string Signature(string text, List<MZCardButton> data)
        {
            var sb = new System.Text.StringBuilder(text ?? "");
            if (data != null) foreach (var b in data) sb.Append('|').Append(b.label).Append('>').Append(b.Action);
            return sb.ToString();
        }

        // ------------------------------------------------------------------ buttons

        /// <summary>The button with this label, such as "Share with everyone" or "Not now", or null.</summary>
        public Button FindButton(string label)
        {
            for (int i = 0; i < buttonData.Count; i++) if (buttonData[i].label == label) return buttons[i];
            return null;
        }

        /// <summary>The button labels shown, in order.</summary>
        public List<string> ButtonLabels()
        {
            var list = new List<string>();
            foreach (var d in buttonData) list.Add(d.label);
            return list;
        }

        /// <summary>
        /// Presses a button: MZMediator.Press with the button's action, as the viewer. On success the button flashes,
        /// the orb nods and settles, and the bubble closes. Otherwise a toast says why.
        /// </summary>
        public bool Press(int index)
        {
            var s = world != null ? world.State : null;
            var card = s != null ? s.Card(CardId) : null;
            if (card == null || closing || index < 0 || index >= buttonData.Count) return false;
            var d = buttonData[index];
            var dest = d.Action == MZButtons.ShareNow ? world.Mediator.ShareDestination(card) : null;
            bool ok = MZSimpleScenario.Press(world.Mediator, card, d, world.Viewer);
            if (!ok)
            {
                string why = dest != null && dest.FirstEmptyCell() < 0 ? MZPanelView.ZoneFullMessage : world.Mediator.WhyNot(card.id, d.Action);
                if (!string.IsNullOrEmpty(why) && bubble != null) MZToast.Show(bubble, why, new Vector2(Width * 0.5f, 0f), Width, MZPanelView.SimpleToastSize, MZPanelView.SimpleToastHold);
                return false;
            }
            if (d.Action == MZButtons.ShareNow) world.NoteDrop();
            if (world.Orb != null) world.Orb.PlayDone();
            var b = index < buttons.Count ? buttons[index] : null;
            if (b != null && Application.isPlaying)
            {
                // The flash: the pressed button grows a little and the bubble closes right after.
                var rt = (RectTransform)b.transform;
                var flashing = bubble;
                closing = true;
                CardId = null;
                group.blocksRaycasts = false;
                MZTween.Scale(rt, Vector3.one * 1.08f, 0.1f, () =>
                {
                    if (bubble != flashing) return;
                    closing = false;
                    Close();
                });
                AfterChange();
            }
            else Close();
            return true;
        }

        // ------------------------------------------------------------------ keeping in step with the model

        /// <summary>
        /// Called by MZWorld after every refresh. The bubble closes when its line is no longer open, belongs to
        /// someone else, or fails the privacy check, and it is built again without animation when the line changed.
        /// </summary>
        public void Refresh()
        {
            if (!IsOpen || string.IsNullOrEmpty(CardId)) return;
            var s = world.State;
            var card = s != null ? s.Card(CardId) : null;
            if (card == null || !card.IsOpen || card.recipient != world.Viewer || MZMediator.FindSimpleLeak(s, card) != null)
            {
                Close();
                return;
            }
            string sig = Signature(card.text, card.buttons);
            if (sig == shown) return;
            shown = sig;
            Text = card.text;
            for (int i = bubble.childCount - 1; i >= 0; i--)
            {
                var child = bubble.GetChild(i);
                if (revealClock != null && child == revealClock.transform) continue;
                MZUI.Kill(child.gameObject);
            }
            BuildContent(card.text, card.buttons, MZTheme.Current);
            line.maxVisibleWords = 99999;
            revealStart = -1f;
        }

        void Update()
        {
            if (world == null) return;
            float now = MZTime.Now;

            if (line != null && revealStart >= 0f)
            {
                int step = Mathf.Clamp(Mathf.CeilToInt((now - revealStart) / RevealTime * RevealSteps), 1, RevealSteps);
                int words = Mathf.CeilToInt(totalWords * step / (float)RevealSteps);
                if (line.maxVisibleWords != words) line.maxVisibleWords = words;
            }

            if (IsOpen)
            {
                if (string.IsNullOrEmpty(CardId) && now - OpenedAt >= NothingNewTime) Close();
                else if (HasLine && now - OpenedAt >= FoldAfter) Close();
                return;
            }

            // It glows first and speaks second: 2 s after the orb starts to glow, unless the viewer is busy.
            var orb = world.Orb;
            if (!AutoOpen || SuppressAutoOpen || closing || bubble != null || orb == null || orb.State != MZOrbState.HasLine) return;
            if (now - orb.StateSince < AutoOpenDelay) return;
            if (world.AnyDragging || world.AnyPopupOpen || now - world.LastDropTime < AfterDropDelay) return;
            if (!string.IsNullOrEmpty(orb.CardId)) Open(orb.CardId);
        }
    }

    /// <summary>Keeps a pinch or a drag that starts on the bubble's glass at the bubble.</summary>
    public sealed class MZBubbleSink : MonoBehaviour, IPointerDownHandler, IDragHandler
    {
        public void OnPointerDown(PointerEventData eventData) { }
        public void OnDrag(PointerEventData eventData) { }
    }
}
