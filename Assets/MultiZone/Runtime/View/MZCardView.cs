using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MultiZone.View
{
    /// <summary>
    /// A mediator card. It is a coral rounded rect attached to the right edge of its anchor
    /// panel, 15 mm in front of it, with a small pointer on the edge that touches the panel. The panel places the
    /// pointer level with the line the card is about. The card holds a header that names the recipient ("AI mediator.
    /// Only Alice sees this."), the card text, and the buttons as white pills. "Change mine" on a Conflict card
    /// replaces the buttons with a source picker.
    ///
    /// Each person sees at most one full card at a time. Their other open cards show as small tabs ("Mediator: page
    /// size"), so a card never covers the evidence of another card. Tapping a tab opens that card and folds the other
    /// one (MZMediator.FocusCard). The model keeps which card is folded (MZCard.collapsed).
    ///
    /// Only the recipient's view ever shows a card, and every button calls MZMediator.Press as the viewer. A press
    /// that does nothing shows a short toast that says why. MZPanelView creates, places, and removes card views;
    /// this class only draws one card.
    /// </summary>
    public sealed class MZCardView : MonoBehaviour, IPointerDownHandler, IDragHandler
    {
        public const float Width = 380f;
        public const float Pad = 16f;
        /// <summary>
        /// How far the card reaches back over the edge of its panel. It is negative: the card starts 4 mm outside the
        /// panel, at the coral ring, and only its pointer reaches in (about 7 mm, less than the body's 14 mm padding),
        /// so it never hides right-aligned values such as the values in a list.
        /// </summary>
        public const float Overlap = -4f;
        /// <summary>The first card's top edge sits this far below the panel's top edge.</summary>
        public const float TopInset = 12f;
        /// <summary>Distance in front of the panel, toward the viewer.</summary>
        public const float Lift = 15f;
        public const float StackGap = 10f;
        /// <summary>The slide-in starts this far from the final position, at the panel edge.</summary>
        public const float SlideFrom = 46f;
        public const int SortingOrder = 30;

        public const float TextSize = 20f;
        public const float HeaderSize = 16f;
        public const float ButtonH = 36f;
        public const float ButtonText = 17f;
        public const float SubtitleSize = 15f;
        /// <summary>A folded card: a tab this tall, at least TabMinWidth wide, with the topic in TabText bold.</summary>
        public const float TabH = 36f;
        public const float TabMinWidth = 150f;
        public const float TabText = 15f;
        /// <summary>The pointer is a square turned 45 degrees, this wide, half hidden behind the card's edge.</summary>
        public const float PointerSize = 16f;
        /// <summary>Where the pointer sits below the card's top edge when there is no line to point at (level with the header).</summary>
        public const float PointerDefault = 24f;
        /// <summary>The pointer stays at least this far from the card's top and bottom edges.</summary>
        public const float PointerMargin = 18f;

        public string CardId { get; private set; }
        public Vector2 Size { get; private set; }
        public RectTransform Rect => (RectTransform)transform;
        public CanvasGroup Group { get; private set; }
        /// <summary>True while the card fades out after it closed.</summary>
        public bool Closing { get; set; }
        /// <summary>True once the card has been placed (and has slid in).</summary>
        public bool Placed { get; set; }
        /// <summary>True when the card shows as a small tab.</summary>
        public bool Compact { get; private set; }

        MZWorld world;
        string signature;
        RectTransform content;
        Image background;
        Image shadow;
        Image pointer;
        float pointerY = PointerDefault;
        bool pointerRight;
        readonly Dictionary<string, Button> buttons = new Dictionary<string, Button>();

        /// <summary>Creates an empty card view under a layer that already sits under a canvas.</summary>
        public static MZCardView Create(MZWorld world, RectTransform layer, string cardId)
        {
            var rt = MZUI.Node("Mediator card " + cardId, layer);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            var v = rt.gameObject.AddComponent<MZCardView>();
            v.world = world;
            v.CardId = cardId;
            MZUI.Overlay(rt.gameObject, SortingOrder, true);
            v.Group = rt.gameObject.AddComponent<CanvasGroup>();
            return v;
        }

        /// <summary>
        /// A button by its label, "option:" plus an app id for a source picker entry, or "tab" for the tab of a folded
        /// card. Used by the preview checks.
        /// </summary>
        public Button FindButton(string label) => buttons.TryGetValue(label, out var b) && b != null ? b : null;

        /// <summary>Builds the card again when its text, buttons, picker, or folding changed. Returns true when it was rebuilt.</summary>
        public bool Render(MZTeamState s, MZMediator m)
        {
            var card = s != null ? s.Card(CardId) : null;
            if (card == null) return false;
            var options = card.pickerOpen && !card.collapsed && m != null ? m.SourceOptions(CardId) : null;
            string recipient = s.UserName(card.recipient);
            string sig = Signature(card, options, recipient);
            if (sig == signature) return false;
            signature = sig;
            if (card.collapsed) BuildTab(card);
            else Build(card, options, recipient);
            return true;
        }

        static string Signature(MZCard card, List<MZSourceOption> options, string recipient)
        {
            var sb = new StringBuilder();
            sb.Append(card.text).Append('|').Append(card.state).Append('|').Append(card.pickerOpen).Append('|').Append(card.collapsed).Append('|').Append(recipient);
            foreach (var b in card.buttons) sb.Append('|').Append(b.label).Append('/').Append(b.subtitle);
            if (options != null) foreach (var o in options) sb.Append('|').Append(o.appId).Append('/').Append(o.label);
            return sb.ToString();
        }

        void Build(MZCard card, List<MZSourceOption> options, string recipientName)
        {
            MZUI.Clear(transform);
            buttons.Clear();
            Compact = false;
            var theme = MZTheme.Current;
            float w = Width, inner = w - 2f * Pad;

            shadow = MZUI.Shadow(transform, w * 0.5f, 60f, w, 120f, 12f, 6f, 0.5f);
            pointer = MZUI.Solid(transform, "Pointer", theme.mediatorFill);
            background = MZUI.Rounded(transform, "Background", theme.mediatorFill, 12f);
            background.raycastTarget = true;   // keeps the pointer from reaching the panels behind the card
            content = MZUI.Stretch(MZUI.Node("Content", transform));

            float y = Pad;
            var mark = MZUI.Circle(content, "Mark", Color.white);
            MZUI.Place(mark.rectTransform, Pad, y + 4f, 11f, 11f);
            var header = MZUI.Label(content, "Header", MZCard.HeaderFor(recipientName), HeaderSize, MZTheme.WithAlpha(Color.white, 0.92f), FontStyles.Bold, TextAlignmentOptions.TopLeft, false);
            header.overflowMode = TextOverflowModes.Ellipsis;
            MZUI.Place(header.rectTransform, Pad + 19f, y, inner - 19f, HeaderSize * 1.3f);
            y += HeaderSize * 1.3f + 8f;

            var text = MZUI.Label(content, "Text", card.text, TextSize, Color.white);
            y += MZUI.PlaceText(text, Pad, y, inner) + 12f;

            y = card.pickerOpen ? BuildPicker(card, options, y, inner, theme) : BuildButtons(card, y, inner, theme);
            float h = Mathf.Ceil(y + Pad);

            Size = new Vector2(w, h);
            Rect.sizeDelta = Size;
            MZUI.PlaceCenter(shadow.rectTransform, w * 0.5f, h * 0.5f + 6f, w + 24f, h + 24f);
            MZUI.Place(background.rectTransform, 0f, 0f, w, h);
            PlacePointer();
        }

        /// <summary>A folded card: a coral tab with the topic. Tapping it opens the card in full and folds the other one.</summary>
        void BuildTab(MZCard card)
        {
            MZUI.Clear(transform);
            buttons.Clear();
            Compact = true;
            var theme = MZTheme.Current;

            shadow = MZUI.Shadow(transform, 75f, TabH * 0.5f, 150f, TabH, 8f, 4f, 0.45f);
            pointer = MZUI.Solid(transform, "Pointer", theme.mediatorFill);
            background = MZUI.Pill(transform, "Tab", theme.mediatorFill, TabH);
            content = MZUI.Stretch(MZUI.Node("Content", transform));
            var mark = MZUI.Circle(content, "Mark", Color.white);
            var label = MZUI.Label(content, "Label", "Mediator: " + MZWording.TopicLabel(card.topicKey), TabText, Color.white, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, false);
            float w = Mathf.Max(TabMinWidth, Mathf.Ceil(MZUI.MeasureWidth(label)) + 14f + 10f + 8f + 16f);
            MZUI.Place(mark.rectTransform, 14f, (TabH - 10f) * 0.5f, 10f, 10f);
            MZUI.Place(label.rectTransform, 14f + 10f + 8f, 0f, w - 14f - 10f - 8f - 12f, TabH);
            buttons["tab"] = MZUI.AddButton(background, Expand);

            Size = new Vector2(w, TabH);
            Rect.sizeDelta = Size;
            MZUI.PlaceCenter(shadow.rectTransform, w * 0.5f, TabH * 0.5f + 4f, w + 16f, TabH + 16f);
            MZUI.Place(background.rectTransform, 0f, 0f, w, TabH);
            PlacePointer();
        }

        /// <summary>
        /// Puts the pointer on the card's left edge (or its right edge when the card sits on the panel's left side),
        /// at a height measured from the card's top edge. It is kept clear of the rounded corners.
        /// </summary>
        public void SetPointer(float y, bool onRightEdge)
        {
            pointerY = y;
            pointerRight = onRightEdge;
            PlacePointer();
        }

        void PlacePointer()
        {
            if (pointer == null) return;
            float size = Compact ? 12f : PointerSize;
            float y = Compact ? Size.y * 0.5f
                : (Size.y > 2f * PointerMargin ? Mathf.Clamp(pointerY, PointerMargin, Size.y - PointerMargin) : Size.y * 0.5f);
            MZUI.PlaceCenter(pointer.rectTransform, pointerRight ? Size.x : 0f, y, size, size);
            pointer.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
        }

        float BuildButtons(MZCard card, float y, float inner, MZTheme theme)
        {
            Color ink = MZTheme.Shade(theme.mediatorFill, 0.2f);
            float x = 0f;
            const float gap = 8f;
            foreach (var cb in card.buttons)
            {
                string label = cb.label;
                var b = MZUI.Button(content, label, label, ButtonH, Color.white, ink, () => Press(label, null), ButtonText, 0f, 15f);
                buttons[label] = b.button;
                if (!string.IsNullOrEmpty(cb.subtitle))
                {
                    // A button with a subtitle gets its own row, with the subtitle beside it (or under it when there is no room).
                    if (x > 0f) { y += ButtonH + gap; x = 0f; }
                    MZUI.Place(b.rect, Pad, y, b.width, ButtonH);
                    var sub = MZUI.Label(content, "Subtitle", cb.subtitle, SubtitleSize, MZTheme.WithAlpha(Color.white, 0.95f), FontStyles.Italic);
                    float sx = b.width + 10f;
                    if (inner - sx >= 120f)
                    {
                        float sh = Mathf.Ceil(MZUI.Measure(sub, inner - sx).y);
                        float rowH = Mathf.Max(ButtonH, sh);
                        MZUI.Place(sub.rectTransform, Pad + sx, y + (rowH - sh) * 0.5f, inner - sx, sh);
                        if (rowH > ButtonH) b.rect.anchoredPosition = new Vector2(Pad, -(y + (rowH - ButtonH) * 0.5f));
                        y += rowH + gap;
                    }
                    else
                    {
                        y += ButtonH + 4f;
                        y += MZUI.PlaceText(sub, Pad + 4f, y, inner - 4f) + gap;
                    }
                    continue;
                }
                if (x > 0f && x + b.width > inner) { x = 0f; y += ButtonH + gap; }
                MZUI.Place(b.rect, Pad + x, y, b.width, ButtonH);
                x += b.width + gap;
            }
            if (x > 0f) y += ButtonH;
            else y -= gap;
            return y;
        }

        float BuildPicker(MZCard card, List<MZSourceOption> options, float y, float inner, MZTheme theme)
        {
            var head = MZUI.Label(content, "Picker heading", "Copy the value from a source you can see:", 17f, Color.white, FontStyles.Bold);
            y += MZUI.PlaceText(head, Pad, y, inner) + 6f;
            if (options == null || options.Count == 0)
            {
                var none = MZUI.Label(content, "No sources", "No source you can see states this.", 17f, MZTheme.WithAlpha(Color.white, 0.92f), FontStyles.Italic);
                y += MZUI.PlaceText(none, Pad, y, inner) + 8f;
            }
            else
            {
                foreach (var o in options)
                {
                    string appId = o.appId;
                    var row = MZUI.Rounded(content, "Option " + appId, Color.white, 8f);
                    var label = MZUI.Label(row.transform, "Label", o.label, 16.5f, theme.ink, FontStyles.Normal);
                    float th = Mathf.Ceil(MZUI.Measure(label, inner - 24f).y);
                    float rh = th + 14f;
                    MZUI.Place(row.rectTransform, Pad, y, inner, rh);
                    MZUI.Place(label.rectTransform, 12f, 7f, inner - 24f, th);
                    buttons["option:" + appId] = MZUI.AddButton(row, () => Press(MZButtons.ChangeMine, appId));
                    y += rh + 6f;
                }
                y += 2f;
            }
            var cancel = MZUI.Button(content, MZButtons.Cancel, MZButtons.Cancel, ButtonH, Color.white, MZTheme.Shade(theme.mediatorFill, 0.2f),
                () => Press(MZButtons.Cancel, null), ButtonText, 0f, 15f);
            buttons[MZButtons.Cancel] = cancel.button;
            MZUI.Place(cancel.rect, Pad, y, cancel.width, ButtonH);
            return y + ButtonH;
        }

        /// <summary>
        /// Presses a card button as the current viewer, who is the recipient. When the press does nothing, a short
        /// toast on the card says why, for example that another comparison zone is open.
        /// </summary>
        public void Press(string button, string sourceAppId)
        {
            if (world == null || world.Mediator == null || Closing) return;
            if (world.Mediator.Press(CardId, button, world.Viewer, sourceAppId)) return;
            string why = world.Mediator.WhyNot(CardId, button);
            if (why != null) MZToast.Show(transform, why, new Vector2(Size.x * 0.5f, Size.y * 0.5f), Mathf.Max(200f, Size.x - 24f));
        }

        /// <summary>Opens this card in full (a tap on its tab). The recipient's other open card folds into a tab.</summary>
        public void Expand()
        {
            if (world == null || world.Mediator == null || Closing) return;
            world.Mediator.FocusCard(CardId, world.Viewer);
        }

        /// <summary>A press or drag on the card body does nothing. It must not start dragging the panel behind the card.</summary>
        public void OnPointerDown(PointerEventData eventData) { }

        public void OnDrag(PointerEventData eventData) { }
    }
}
