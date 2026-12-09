using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MultiZone.View
{
    /// <summary>
    /// The controls of a comparison zone. The strip at the bottom of the zone shows the
    /// question "These windows disagree about talk length. Which document decides?" (or what happened to it) and the
    /// buttons from MZMediator.ZoneButtons: "Settle with this source" (or "Settle without a source"), "Ask the mediator
    /// for options" (Limit topics only), "We'll handle it" (until settled), and "Close". Each button
    /// calls MZMediator.PressZone as the viewer. Options the mediator listed appear in a note to the right of the zone.
    /// The title strip mark ("opened by the mediator"), the view badge, the empty source cell, and the source notes
    /// are drawn by MZZoneView and MZPanelView.
    /// </summary>
    public sealed class MZComparisonView : MonoBehaviour
    {
        public const float ButtonH = 34f;
        public const float ButtonText = 15f;
        public const float NoteGap = 14f;
        /// <summary>The options note sits to the right of the zone, top-aligned with the cells, and is this wide. Nothing else is drawn there, so it covers no zone.</summary>
        public const float NoteWidth = 380f;
        public const int NoteSortingOrder = 5;

        public string ZoneId => view != null ? view.ZoneId : "";
        /// <summary>The note under the zone with the options the mediator listed, or null.</summary>
        public RectTransform OptionsNote { get; private set; }

        MZWorld world;
        MZZoneView view;
        string signature;
        readonly Dictionary<string, Button> buttons = new Dictionary<string, Button>();

        public void Bind(MZWorld w, MZZoneView v)
        {
            world = w;
            view = v;
        }

        /// <summary>A zone button by its label. Used by the preview checks.</summary>
        public Button FindButton(string label) => buttons.TryGetValue(label, out var b) && b != null ? b : null;

        public void Refresh(MZTeamState s, string viewer)
        {
            var z = s != null && view != null ? s.Zone(view.ZoneId) : null;
            if (z == null || view.ControlStrip == null) return;
            var m = world != null ? world.Mediator : null;
            var labels = m != null ? m.ZoneButtons(z.id) : new List<string>();
            var d = s.Plan.Decision(z.decisionId);

            var sb = new StringBuilder();
            sb.Append(string.Join("|", labels)).Append('#').Append(z.settled).Append('#').Append(z.handledByTeam)
              .Append('#').Append(string.Join("/", z.options)).Append('#').Append(d != null ? d.text : "").Append('#').Append(viewer);
            string sig = sb.ToString();
            if (sig == signature) return;
            signature = sig;
            Build(s, z, d, labels);
        }

        void Build(MZTeamState s, MZZone z, MZDecision d, List<string> labels)
        {
            var theme = MZTheme.Current;
            var strip = view.ControlStrip;
            MZUI.Clear(strip);
            buttons.Clear();
            float w = strip.rect.width, h = strip.rect.height;

            // Buttons, right-aligned.
            var made = new List<MZButtonHandle>();
            foreach (var label in labels)
            {
                string l = label;
                Color fill, ink;
                if (l == MZButtons.Settled || l == MZButtons.SettleWithoutSource) { fill = theme.team; ink = Color.white; }
                else if (l == MZButtons.AskForOptions) { fill = Color.white; ink = MZTheme.Shade(theme.mediator, 0.2f); }
                else { fill = MZTheme.WithAlpha(theme.lightColor, 0.16f); ink = theme.lightColor; }
                var b = MZUI.Button(strip, l, l, ButtonH, fill, ink, () => Press(l), ButtonText, 0f, 18f);
                buttons[l] = b.button;
                made.Add(b);
            }
            float x = w;
            for (int i = made.Count - 1; i >= 0; i--)
            {
                x -= made[i].width;
                MZUI.Place(made[i].rect, x, (h - ButtonH) * 0.5f, made[i].width, ButtonH);
                x -= 10f;
            }

            // The question, or what became of it.
            string text;
            if (z.settled) text = d != null ? "Settled: " + d.text + ". See the Decisions window." : "Settled. See the Decisions window.";
            else if (z.handledByTeam) text = MZWording.ComparisonQuestion(z.topicKey) + " The team is handling it.";
            else text = MZWording.ComparisonQuestion(z.topicKey);
            var q = MZUI.Label(strip, "Question", text, 19f, theme.lightColor, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, false);
            q.overflowMode = TextOverflowModes.Ellipsis;
            float qw = Mathf.Max(120f, x - 4f - 12f);
            float need = MZUI.MeasureWidth(q);
            if (need > qw) q.fontSize = Mathf.Max(15f, q.fontSize * qw / need);
            if (MZUI.MeasureWidth(q) > qw)
            {
                // Still too long next to many buttons: two lines at 15 mm.
                q.fontSize = 15f;
                q.textWrappingMode = TextWrappingModes.Normal;
                q.lineSpacing = -10f;
                q.maxVisibleLines = 2;
            }
            MZUI.Place(q.rectTransform, 4f, 0f, qw, h);

            BuildOptions(z, theme);
        }

        /// <summary>The options the mediator listed for a Limit topic, in a note just to the right of the zone. The team picks; the mediator does not.</summary>
        void BuildOptions(MZZone z, MZTheme theme)
        {
            if (OptionsNote != null) MZUI.Kill(OptionsNote.gameObject);
            OptionsNote = null;
            if (z.options == null || z.options.Count == 0) return;

            float w = NoteWidth, pad = 14f;
            var bg = MZUI.Rounded(view.transform, "Options from the mediator", Color.Lerp(Color.white, theme.mediator, 0.12f), 10f);
            MZUI.Overlay(bg.gameObject, NoteSortingOrder, false);
            var edge = MZUI.Outline(bg.transform, "Edge", theme.mediator, 8f);
            MZUI.Stretch(edge.rectTransform);
            float y = pad;
            var head = MZUI.Label(bg.transform, "Heading", "Options from the mediator. The team decides.", 15f, MZTheme.Shade(theme.mediator, 0.25f), FontStyles.Bold);
            y += MZUI.PlaceText(head, pad, y, w - 2f * pad) + 4f;
            for (int i = 0; i < z.options.Count; i++)
            {
                var line = MZUI.Label(bg.transform, "Option", (i + 1) + ". " + z.options[i], 16f, theme.ink);
                y += MZUI.PlaceText(line, pad, y, w - 2f * pad) + 2f;
            }
            y += pad - 2f;
            MZUI.Place(bg.rectTransform, view.Size.x + NoteGap, MZZoneView.TitleH, w, y);
            OptionsNote = bg.rectTransform;
        }

        void Press(string label)
        {
            if (world == null || world.Mediator == null) return;
            world.Mediator.PressZone(ZoneId, label, world.Viewer);
        }
    }
}
