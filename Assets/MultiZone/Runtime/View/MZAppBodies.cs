using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;

namespace MultiZone.View
{
    /// <summary>What a body renderer needs besides the app: the state, the viewer, the zone, and callbacks.</summary>
    public sealed class MZBodyContext
    {
        public MZTeamState state;
        public string viewer;
        /// <summary>The zone whose cell shows this panel.</summary>
        public MZZone zone;
        /// <summary>True when the panel is a read-only view of another window.</summary>
        public bool isView;
        /// <summary>Fact keys under discussion for this window. Their lines get a coral underline.</summary>
        public HashSet<string> highlightKeys;
        /// <summary>Decisions window buttons: decision id, button label (MZButtons), step index or -1. Null leaves the buttons inert.</summary>
        public Action<string, string, int> onDecisionButton;
        /// <summary>Plan window buttons: plan item id (empty for "Confirm plan"), button label (MZButtons). Null leaves the buttons inert.</summary>
        public Action<string, string> onPlanButton;
        /// <summary>The fact key or field of the line that changed at the current story time, or null. It gets a teal mark.</summary>
        public string changedKey;

        public bool Highlight(string key) => !string.IsNullOrEmpty(key) && highlightKeys != null && highlightKeys.Contains(key);
        public bool Changed(string key) => !string.IsNullOrEmpty(key) && key == changedKey;
    }

    /// <summary>
    /// Body renderers for every app kind (text doc, checkout, email, spec, mockup, list, template, plan, decisions).
    /// The group project story uses every kind except checkout, which stays so that old JSON still loads.
    /// Sizes are in millimeters. The base body text is 19 mm, which reads well at 1.5 to 2 m. When the content
    /// does not fit the body rect, the renderer works out a smaller scale from the height it used and builds it once
    /// more (at most twice more), down to 70%, and the body's RectMask2D clips anything that still does not fit.
    /// A line under discussion gets a coral underline; a line that changed at the current story time gets a teal one.
    /// </summary>
    public static class MZAppBodies
    {
        public const float BodySize = 19f;
        public const float SmallSize = 15.5f;
        public const float MinScale = 0.7f;
        /// <summary>The name of a highlighted line's tint is this prefix plus the fact key (MZPanelView points cards at it).</summary>
        public const string HighlightPrefix = "Highlight ";
        /// <summary>The name of a changed line's teal tint is this prefix plus its fact key.</summary>
        public const string ChangedPrefix = "Changed ";

        // A label and an amount at the end, as a Checkout window shows them. No window in the group project story uses it,
        // but the Checkout kind stays so that old JSON still loads.
        static readonly Regex MoneyRow = new Regex(@"^(.+?)\s+(\$[\d.,]+)$");
        static readonly Regex KeyValue = new Regex(@"^([^:]{1,32}):\s+(.+)$");
        static readonly Regex Quoted = new Regex("\"([^\"]+)\"");

        // The colors of the course slide template: navy, white, and light gray.
        static readonly Color Navy = MZPalette.Hex("1F3A5F");
        static readonly Color White = MZPalette.Hex("FFFFFF");
        static readonly Color LightGray = MZPalette.Hex("D9DEE4");
        static readonly Color BannerFill = MZPalette.Hex("E6ECF3");
        static readonly Color BannerText = MZPalette.Hex("1F3A5F");
        static readonly Color Divider = MZPalette.Hex("E2E8EE");

        /// <summary>Builds the body of an app into the body rect (whose size must be set) and returns the height used.</summary>
        public static float Render(RectTransform body, MZApp app, MZBodyContext ctx)
        {
            if (body == null || app == null) return 0f;
            float w = body.rect.width, h = body.rect.height;
            float scale = 1f;
            float used = 0f;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                MZUI.Clear(body);
                var f = new Flow(body, w, scale, ctx);
                Build(f, app);
                used = f.Y;
                if (used <= h + 0.5f || scale <= MinScale + 0.001f) break;
                // Heights shrink at least as fast as the scale (smaller text wraps into fewer lines), so the scale
                // worked out from this pass nearly always fits on the next one. Every pass creates objects, so stop early.
                scale = Mathf.Max(MinScale, scale * (h / used) * 0.98f);
            }
            return used;
        }

        static void Build(Flow f, MZApp app)
        {
            switch (app.kind)
            {
                case MZAppKind.TextDoc: TextDoc(f, app); break;
                case MZAppKind.Checkout: Checkout(f, app); break;
                case MZAppKind.Email: Email(f, app); break;
                case MZAppKind.Spec: Spec(f, app); break;
                case MZAppKind.Mockup: Mockup(f, app); break;
                case MZAppKind.List: List(f, app); break;
                case MZAppKind.Template: Template(f, app); break;
                case MZAppKind.Plan: Plan(f); break;
                case MZAppKind.Decisions: Decisions(f); break;
                default: foreach (var l in app.lines) f.Text(l.text, BodySize, f.Ink, FontStyles.Normal, l.factKey); break;
            }
        }

        // ------------------------------------------------------------------ kinds

        static void TextDoc(Flow f, MZApp app)
        {
            // Carol's talk outline gets a headline and a banner for the talk length.
            bool outline = app.id == MZIds.CarolOutline;
            for (int i = 0; i < app.lines.Count; i++)
            {
                var l = app.lines[i];
                if (l == null) continue;
                if (outline && i == 0 && string.IsNullOrEmpty(l.factKey))
                {
                    f.Text(l.text, 26f, f.Ink, FontStyles.Bold, null, 0f, 6f);
                }
                else if (outline && l.factKey == MZIds.TalkMinutes)
                {
                    f.Banner(l.text, l.factKey);
                }
                else if (app.role == MZAppRole.Source)
                {
                    f.Numbered((i + 1) + ".", l.text, l.factKey);
                }
                else
                {
                    int q = l.text.IndexOf("? ", StringComparison.Ordinal);
                    if (q > 0)
                    {
                        f.Text(l.text.Substring(0, q + 1), BodySize, f.Ink, FontStyles.Bold, null, 0f, 2f);
                        f.Text(l.text.Substring(q + 2), BodySize, f.Slate, FontStyles.Normal, l.factKey, 0f);
                    }
                    else
                    {
                        f.Text(l.text, BodySize, string.IsNullOrEmpty(l.factKey) ? f.Slate : f.Ink, FontStyles.Normal, l.factKey);
                    }
                }
            }
        }

        static void Checkout(Flow f, MZApp app)
        {
            foreach (var l in app.lines)
            {
                if (l == null) continue;
                bool total = l.text.StartsWith("Total", StringComparison.Ordinal);
                if (total) f.Rule();
                var m = MoneyRow.Match(l.text);
                if (m.Success)
                    f.Row(m.Groups[1].Value, m.Groups[2].Value, BodySize, total ? FontStyles.Bold : FontStyles.Normal, f.Ink, f.Ink, l.factKey);
                else
                    f.Text(l.text, BodySize, f.Ink, total ? FontStyles.Bold : FontStyles.Normal, l.factKey);
            }
            f.Gap(4f);
            f.Pill("Pay now", f.Theme.ink, Color.white);
        }

        static void Email(Flow f, MZApp app)
        {
            for (int i = 0; i < app.lines.Count; i++)
            {
                var l = app.lines[i];
                if (l == null) continue;
                if (i == 0 && string.IsNullOrEmpty(l.factKey) && l.text.StartsWith("From", StringComparison.Ordinal))
                {
                    f.Text(l.text, SmallSize, f.Slate, FontStyles.Italic, null, 0f, 6f);
                    continue;
                }
                var m = MoneyRow.Match(l.text);
                if (m.Success && string.IsNullOrEmpty(l.factKey))
                    f.Row(m.Groups[1].Value, m.Groups[2].Value, BodySize * 0.94f, FontStyles.Normal, f.Slate, f.Ink, null, 2f);
                else
                    f.Text(l.text, BodySize, string.IsNullOrEmpty(l.factKey) ? f.Slate : f.Ink, string.IsNullOrEmpty(l.factKey) ? FontStyles.Normal : FontStyles.Bold, l.factKey);
            }
        }

        static void Spec(Flow f, MZApp app)
        {
            foreach (var l in app.lines)
            {
                if (l == null) continue;
                var m = KeyValue.Match(l.text);
                if (m.Success)
                {
                    f.Rich("<b>" + MZUI.NoParse(m.Groups[1].Value + ":") + "</b> " + MZUI.NoParse(m.Groups[2].Value), BodySize, f.Slate, l.factKey);
                    if (app.id == MZIds.AliceStyle && m.Groups[1].Value == "Colors") f.Swatches(new[] { Navy, White, LightGray });
                }
                else
                {
                    f.Text(l.text, BodySize, f.Ink, string.IsNullOrEmpty(l.factKey) ? FontStyles.Normal : FontStyles.Bold, l.factKey);
                }
            }
        }

        static void Mockup(Flow f, MZApp app)
        {
            // The first line, when it carries no fact, is the caption of the title slide.
            int start = 0;
            string caption = "Slides";
            if (app.lines.Count > 0 && app.lines[0] != null && string.IsNullOrEmpty(app.lines[0].factKey))
            {
                caption = app.lines[0].text;
                start = 1;
            }
            f.Hero(caption, false);
            for (int i = start; i < app.lines.Count; i++)
            {
                var l = app.lines[i];
                if (l == null) continue;
                var q = Quoted.Match(l.text);
                if (q.Success && l.text.StartsWith("Button", StringComparison.Ordinal))
                {
                    f.Pill(q.Groups[1].Value, Navy, Color.white);
                    f.Text(l.text, SmallSize, f.Slate, FontStyles.Normal, l.factKey);
                }
                else
                {
                    f.Text(l.text, BodySize, f.Ink, string.IsNullOrEmpty(l.factKey) ? FontStyles.Normal : FontStyles.Bold, l.factKey);
                }
            }
        }

        static void List(Flow f, MZApp app)
        {
            foreach (var l in app.lines)
            {
                if (l == null) continue;
                var m = KeyValue.Match(l.text);
                if (m.Success && string.IsNullOrEmpty(l.factKey))
                {
                    string v = m.Groups[2].Value;
                    Color vc = v == "done" ? f.Theme.team : (v.StartsWith("no ", StringComparison.Ordinal) ? f.Slate : f.Ink);
                    f.Row(m.Groups[1].Value, v, BodySize * 0.94f, FontStyles.Normal, f.Slate, vc, null, 2f);
                }
                else
                {
                    f.Text(l.text, BodySize, f.Ink, FontStyles.Bold, l.factKey, 0f, 6f);
                }
            }
        }

        static void Template(Flow f, MZApp app)
        {
            var fieldLines = new List<MZLine>();
            foreach (var l in app.lines)
            {
                if (l == null) continue;
                if (!string.IsNullOrEmpty(l.factKey) && app.fields.Contains(l.factKey)) fieldLines.Add(l);
                else f.Text(l.text, SmallSize, f.Slate, FontStyles.Bold, l.factKey, 0f, 6f);
            }
            f.Fields(fieldLines);
        }

        static void Plan(Flow f)
        {
            var s = f.Ctx.state;
            if (s == null) return;
            var plan = s.Plan;
            string viewer = f.Ctx.viewer;
            // The note is the snapshot the mediator posted, so its heading says when.
            if (plan.progressCheckShown)
                f.Note("Progress check at " + (string.IsNullOrEmpty(plan.progressCheckAt) ? s.StoryTime : plan.progressCheckAt) + ", from the mediator",
                    string.IsNullOrEmpty(plan.progressCheckText) ? s.ProgressCheckText() : plan.progressCheckText);

            // The count never names who has not confirmed.
            int team = s.Users.Count;
            bool canConfirm = !plan.planConfirmed && s.IsUser(viewer) && !plan.confirmedBy.Contains(viewer);
            if (plan.planConfirmed) f.Text("Plan confirmed by all " + team, SmallSize, f.Theme.team, FontStyles.Bold, null, 0f, 6f);
            else f.Status("Confirmed by " + plan.confirmedBy.Count + " of " + team + " so far", f.Slate,
                canConfirm ? MZButtons.ConfirmPlan : null, () => f.Ctx.onPlanButton?.Invoke("", MZButtons.ConfirmPlan));

            foreach (var item in plan.items)
            {
                MZIcon icon = item.status == MZStepStatus.Done ? MZIcon.Check : (item.status == MZStepStatus.Doing ? MZIcon.RingDot : MZIcon.Ring);
                Color ic = item.accepted ? f.Theme.team : f.Slate;
                string ownerName = null; Color ownerColor = Color.clear;
                if (!string.IsNullOrEmpty(item.owner))
                {
                    ownerName = s.UserName(item.owner);
                    ownerColor = f.Theme.UserColor(item.owner);
                }
                // Accept on a gray line. Once the plan is confirmed: Mine on a line with no owner, then Start and Done for the person who took it.
                string button = null;
                if (s.IsUser(viewer))
                {
                    if (!item.accepted) button = MZButtons.Accept;
                    else if (string.IsNullOrEmpty(item.owner)) button = plan.planConfirmed ? MZButtons.Mine : null;
                    else if (item.owner == viewer && item.status == MZStepStatus.ToDo) button = MZButtons.Start;
                    else if (item.owner == viewer && item.status == MZStepStatus.Doing) button = MZButtons.Done;
                }
                string itemId = item.id;
                f.Item(icon, ic, item.text, item.accepted ? f.Ink : f.Slate, item.accepted ? FontStyles.Normal : FontStyles.Italic,
                    item.requiredField, ownerName, ownerColor,
                    button, button == null ? null : (Action)(() => f.Ctx.onPlanButton?.Invoke(itemId, button)));
            }
        }

        static void Decisions(Flow f)
        {
            var s = f.Ctx.state;
            if (s == null) return;
            var plan = s.Plan;
            if (plan.decisions.Count == 0)
            {
                f.Text("No decisions yet. When a comparison is settled, the decision appears here for everyone to confirm.", BodySize * 0.9f, f.Slate, FontStyles.Italic, null);
                return;
            }
            int team = s.Users.Count;
            string viewer = f.Ctx.viewer;
            for (int di = 0; di < plan.decisions.Count; di++)
            {
                var d = plan.decisions[di];
                if (di > 0) f.Rule();
                f.Text(d.text, BodySize, f.Ink, FontStyles.Bold, d.topicKey, 0f, 3f);
                // "Source: Email from Professor Lee. Confirmed by all 3." The count never names who is missing.
                string from = string.IsNullOrEmpty(d.source) ? "" : "Source: " + d.source + ". ";
                f.Text(from + d.ConfirmationText(team) + ".", SmallSize * 0.95f, f.Slate, FontStyles.Normal, null, 0f, 5f);
                if (!d.IsConfirmedBy(viewer))
                    f.Buttons(new[] { MZButtons.Confirm }, b => f.Ctx.onDecisionButton?.Invoke(d.id, b, -1));

                for (int si = 0; si < d.steps.Count; si++)
                {
                    var step = d.steps[si];
                    var app = s.App(step.appId);
                    int stepIndex = si;
                    string button = null;
                    if (!step.done && string.IsNullOrEmpty(step.owner) && app != null && app.owner == viewer) button = MZButtons.Mine;
                    else if (!step.done && step.owner == viewer) button = MZButtons.Done;
                    string ownerName = null; Color ownerColor = Color.clear;
                    if (!string.IsNullOrEmpty(step.owner))
                    {
                        ownerName = s.UserName(step.owner);
                        ownerColor = f.Theme.UserColor(step.owner);
                    }
                    string text = step.text + (step.done ? ", done" : (string.IsNullOrEmpty(step.owner) ? ", no owner yet" : ""));
                    f.Step(step.done ? MZIcon.Check : MZIcon.Ring, step.done ? f.Theme.team : f.Muted, text, ownerName, ownerColor,
                        button, button == null ? null : (Action)(() => f.Ctx.onDecisionButton?.Invoke(d.id, button, stepIndex)));
                }
                f.Gap(4f);
            }
        }

        // ------------------------------------------------------------------ flow layout

        /// <summary>Stacks blocks from the top of the body. Every size passed in is multiplied by the scale.</summary>
        sealed class Flow
        {
            public readonly RectTransform Root;
            public readonly float W;
            public readonly float S;
            public readonly MZBodyContext Ctx;
            public readonly MZTheme Theme;
            public float Y;

            public Flow(RectTransform root, float width, float scale, MZBodyContext ctx)
            {
                Root = root; W = width; S = scale; Ctx = ctx ?? new MZBodyContext(); Theme = MZTheme.Current;
            }

            public Color Ink => Theme.ink;
            public Color Slate => Theme.slate;
            public Color Muted => Theme.muted;

            float Space(float size) => size * S * 0.4f;

            public void Gap(float mm) { Y += mm * S; }

            public TextMeshProUGUI Text(string text, float size, Color color, FontStyles style, string factKey, float indent = 0f, float after = -1f)
            {
                var t = MZUI.Label(Root, "Text", text, size * S, color, style);
                float h = MZUI.PlaceText(t, indent, Y, W - indent);
                Mark(t, factKey, indent, Y, h, W - indent);
                Y += h + (after >= 0f ? after * S : Space(size));
                return t;
            }

            public void Rich(string text, float size, Color color, string factKey)
            {
                var t = MZUI.Label(Root, "Text", text, size * S, color, FontStyles.Normal, TextAlignmentOptions.TopLeft, true, true);
                float h = MZUI.PlaceText(t, 0f, Y, W);
                Mark(t, factKey, 0f, Y, h, W);
                Y += h + Space(size);
            }

            public void Numbered(string number, string text, string factKey)
            {
                float nw = 26f * S;
                var n = MZUI.Label(Root, "Number", number, BodySize * S, Muted, FontStyles.Bold);
                MZUI.Place(n.rectTransform, 0f, Y, nw, BodySize * S * 1.3f);
                var t = MZUI.Label(Root, "Text", text, BodySize * S, Ink, FontStyles.Normal);
                float h = MZUI.PlaceText(t, nw, Y, W - nw);
                Mark(t, factKey, nw, Y, h, W - nw);
                Y += h + Space(BodySize);
            }

            /// <summary>A label on the left (wraps) and a value on the right (one line).</summary>
            public void Row(string left, string right, float size, FontStyles style, Color leftColor, Color rightColor, string factKey, float after = -1f)
            {
                var r = MZUI.Label(Root, "Value", right, size * S, rightColor, style, TextAlignmentOptions.TopRight, false);
                float rw = Mathf.Ceil(MZUI.MeasureWidth(r)) + 1f;
                float lw = Mathf.Max(20f, W - rw - 10f * S);
                var l = MZUI.Label(Root, "Label", left, size * S, leftColor, style);
                float lh = MZUI.PlaceText(l, 0f, Y, lw);
                float rh = Mathf.Ceil(MZUI.Measure(r, 0f).y + 0.5f);
                MZUI.Place(r.rectTransform, W - rw, Y, rw, rh);
                float h = Mathf.Max(lh, rh);
                var under = MarkLine(factKey, 0f, Y, h, W, true);
                if (under != null) under.SetSiblingIndex(r.transform.GetSiblingIndex());
                Y += h + (after >= 0f ? after * S : Space(size));
            }

            /// <summary>A thin divider line.</summary>
            public void Rule()
            {
                Y += 3f * S;
                MZUI.Place(MZUI.Solid(Root, "Rule", Divider).rectTransform, 0f, Y, W, Mathf.Max(1f, 1.5f * S));
                Y += 7f * S;
            }

            /// <summary>The talk outline's banner: a light navy strip with centered bold text.</summary>
            public void Banner(string text, string factKey)
            {
                float pad = 8f * S;
                var bg = MZUI.Rounded(Root, "Banner", BannerFill, 6f * S);
                var t = MZUI.Label(bg.transform, "Text", text, BodySize * S, BannerText, FontStyles.Bold, TextAlignmentOptions.Center);
                float th = Mathf.Ceil(MZUI.Measure(t, W - 2f * pad).y + 0.5f);
                MZUI.Place(bg.rectTransform, 0f, Y, W, th + 2f * pad);
                MZUI.Place(t.rectTransform, pad, pad, W - 2f * pad, th);
                MarkLine(factKey, 0f, Y, th + 2f * pad, W, false);
                Y += th + 2f * pad + Space(BodySize);
            }

            /// <summary>
            /// The dark block at the top of a Mockup window, such as the title slide of a slide deck, with a caption.
            /// With play true it also shows a "Play" circle above the caption; with play false the caption sits in the middle.
            /// </summary>
            public void Hero(string caption, bool play = true)
            {
                float h = Mathf.Round(62f * S);
                var bg = MZUI.Rounded(Root, "Hero", Theme.slate, 6f * S);
                MZUI.Place(bg.rectTransform, 0f, Y, W, h);
                if (play)
                {
                    var dot = MZUI.Circle(bg.transform, "Play", new Color(1f, 1f, 1f, 0.85f));
                    float d = 26f * S;
                    MZUI.PlaceCenter(dot.rectTransform, W * 0.5f, h * 0.42f, d, d);
                    var inner = MZUI.Circle(dot.transform, "Center", Theme.slate);
                    MZUI.Stretch(inner.rectTransform, d * 0.36f, d * 0.36f, d * 0.36f, d * 0.36f);
                    var t = MZUI.Label(bg.transform, "Caption", caption, SmallSize * S * 0.9f, new Color(1f, 1f, 1f, 0.9f), FontStyles.Bold, TextAlignmentOptions.Center, false);
                    MZUI.Place(t.rectTransform, 0f, h * 0.42f + d * 0.5f + 2f * S, W, SmallSize * S * 1.3f);
                }
                else
                {
                    float size = BodySize * S;
                    float th = size * 1.3f;
                    var t = MZUI.Label(bg.transform, "Caption", caption, size, new Color(1f, 1f, 1f, 0.95f), FontStyles.Bold, TextAlignmentOptions.Center, false);
                    t.overflowMode = TextOverflowModes.Ellipsis;
                    float pad = 8f * S;
                    MZUI.Place(t.rectTransform, pad, h * 0.5f - th * 0.5f, W - 2f * pad, th);
                }
                Y += h + 8f * S;
            }

            /// <summary>A pill such as a button in a Mockup window or the checkout's "Pay now".</summary>
            public void Pill(string text, Color fill, Color textColor)
            {
                float h = 30f * S;
                var c = MZUI.Chip(Root, "Pill", text, h, fill, textColor, SmallSize * S);
                c.anchorMin = c.anchorMax = new Vector2(0f, 1f);
                c.pivot = new Vector2(0f, 1f);
                c.anchoredPosition = new Vector2(0f, -Y);
                c.sizeDelta = new Vector2(Mathf.Max(c.sizeDelta.x, 120f * S), h);
                Y += h + 6f * S;
            }

            /// <summary>A row of color swatches.</summary>
            public void Swatches(Color[] colors)
            {
                float d = 24f * S, g = 8f * S;
                for (int i = 0; i < colors.Length; i++)
                {
                    var sw = MZUI.Rounded(Root, "Swatch", colors[i], 5f * S);
                    MZUI.Place(sw.rectTransform, i * (d + g), Y, d, d);
                    var edge = MZUI.Outline(sw.transform, "Edge", Divider, 5f * S);
                    MZUI.Stretch(edge.rectTransform);
                }
                Y += d + Space(BodySize);
            }

            /// <summary>Template fields as labeled input boxes in two columns.</summary>
            public void Fields(List<MZLine> fields)
            {
                if (fields.Count == 0) return;
                int cols = W > 260f ? 2 : 1;
                float g = 10f * S;
                float cw = (W - (cols - 1) * g) / cols;
                float lh = SmallSize * S * 1.3f;
                float bh = 26f * S;
                float rowH = lh + 3f * S + bh + 8f * S;
                for (int i = 0; i < fields.Count; i++)
                {
                    int c = i % cols, r = i / cols;
                    float x = c * (cw + g), y = Y + r * rowH;
                    var label = MZUI.Label(Root, "Field", fields[i].text, SmallSize * S, Ink, FontStyles.Normal, TextAlignmentOptions.TopLeft, false);
                    MZUI.Place(label.rectTransform, x, y, cw, lh);
                    var box = MZUI.Rounded(Root, "Box", Theme.lightColor, 5f * S);
                    MZUI.Place(box.rectTransform, x, y + lh + 3f * S, cw, bh);
                    var edge = MZUI.Outline(box.transform, "Edge", Divider, 5f * S);
                    MZUI.Stretch(edge.rectTransform);
                    var under = MarkLine(fields[i].factKey, x, y, lh + 3f * S + bh, cw, true);
                    if (under != null) under.SetSiblingIndex(label.transform.GetSiblingIndex());
                }
                Y += ((fields.Count + cols - 1) / cols) * rowH;
            }

            /// <summary>A tinted note box with a bold heading, used for the progress check.</summary>
            /// <summary>A small pill with the owner's name in the owner's color, for plan lines and decision steps.</summary>
            RectTransform OwnerChip(string name, Color color, float height) =>
                MZUI.Chip(Root, "Owner", name, height, color, Color.white, 12.5f * S);

            public void Note(string heading, string text)
            {
                float pad = 8f * S;
                var bg = MZUI.Rounded(Root, "Note", TintedMediator(0.1f), 6f * S);
                var h1 = MZUI.Label(bg.transform, "Heading", heading, SmallSize * S * 0.92f, MZTheme.Shade(Theme.mediator, 0.25f), FontStyles.Bold);
                var t = MZUI.Label(bg.transform, "Text", text, SmallSize * S, Ink, FontStyles.Normal);
                float a = MZUI.PlaceText(h1, pad, pad, W - 2f * pad);
                float b = MZUI.PlaceText(t, pad, pad + a + 2f * S, W - 2f * pad);
                float total = pad + a + 2f * S + b + pad;
                MZUI.Place(bg.rectTransform, 0f, Y, W, total);
                Y += total + 8f * S;
            }

            Color TintedMediator(float a) => Color.Lerp(Color.white, Theme.mediator, a);

            /// <summary>A plan line: status icon, text, the owner's initial when someone claimed it, and an optional button on the right.</summary>
            public void Item(MZIcon icon, Color iconColor, string text, Color textColor, FontStyles style, string factKey, string ownerName, Color ownerColor,
                string button = null, Action onClick = null)
            {
                float size = BodySize * 0.94f;
                float iconSize = 14f * S;
                float indent = iconSize + 9f * S;
                float bh = 24f * S;
                float right = 0f;
                MZButtonHandle b = null;
                if (button != null)
                {
                    b = MZUI.Button(Root, "Button", button, bh, button == MZButtons.Accept ? Theme.slate : Theme.team, Color.white, onClick, 12f * S, 0f, 10f * S);
                    right += b.width + 6f * S;
                }
                RectTransform chip = ownerName != null ? OwnerChip(ownerName, ownerColor, 22f * S) : null;
                float ownerW = chip != null ? chip.sizeDelta.x : 0f;
                if (ownerW > 0f) right += ownerW + 6f * S;
                var t = MZUI.Label(Root, "Item", text, size * S, textColor, style);
                float h = MZUI.PlaceText(t, indent, Y, W - indent - right);
                var ic = MZUI.Icon(Root, icon, iconColor, iconSize);
                MZUI.Place(ic, 0f, Y + (size * S * 1.2f - iconSize) * 0.5f, iconSize, iconSize);
                float x = W;
                if (b != null)
                {
                    x -= b.width;
                    MZUI.Place(b.rect, x, Y - 1f * S, b.width, bh);
                    x -= 6f * S;
                }
                if (chip != null)
                {
                    x -= ownerW;
                    MZUI.Place(chip, x, Y, ownerW, chip.sizeDelta.y);
                }
                Mark(t, factKey, indent, Y, h, W - indent - right);
                Y += Mathf.Max(h, Mathf.Max(chip != null ? chip.sizeDelta.y : 0f, b != null ? bh - 1f * S : 0f)) + Space(size) * 0.8f;
            }

            /// <summary>A short bold status line with an optional button on the right, such as the plan confirmation count and "Confirm plan".</summary>
            public void Status(string text, Color color, string button, Action onClick)
            {
                float size = SmallSize;
                float bh = 26f * S;
                MZButtonHandle b = null;
                float right = 0f;
                if (button != null)
                {
                    b = MZUI.Button(Root, "Button", button, bh, Theme.team, Color.white, onClick, 12.5f * S, 0f, 12f * S);
                    right = b.width + 8f * S;
                }
                var t = MZUI.Label(Root, "Status", text, size * S, color, FontStyles.Bold);
                float h = MZUI.PlaceText(t, 0f, Y + (b != null ? Mathf.Max(0f, (bh - size * S * 1.25f) * 0.5f) : 0f), W - right);
                if (b != null) MZUI.Place(b.rect, W - b.width, Y, b.width, bh);
                Y += Mathf.Max(h, b != null ? bh : 0f) + 6f * S;
            }

            /// <summary>A decision step: status icon, text, owner initial, and an optional button on the right.</summary>
            public void Step(MZIcon icon, Color iconColor, string text, string ownerName, Color ownerColor, string button, Action onClick)
            {
                float size = SmallSize;
                float iconSize = 12f * S;
                float indent = iconSize + 8f * S;
                float right = 0f;
                float bh = 24f * S;
                MZButtonHandle b = null;
                if (button != null)
                {
                    b = MZUI.Button(Root, "Button", button, bh, Theme.team, Color.white, onClick, 12f * S);
                    right += b.width + 6f * S;
                }
                RectTransform chip = ownerName != null ? OwnerChip(ownerName, ownerColor, 21f * S) : null;
                float ow = chip != null ? chip.sizeDelta.x : 0f;
                if (ow > 0f) right += ow + 6f * S;
                var t = MZUI.Label(Root, "Step", text, size * S, Slate, FontStyles.Normal);
                float h = MZUI.PlaceText(t, indent, Y, W - indent - right);
                var ic = MZUI.Icon(Root, icon, iconColor, iconSize);
                MZUI.Place(ic, 0f, Y + (size * S * 1.2f - iconSize) * 0.5f, iconSize, iconSize);
                float x = W;
                if (b != null)
                {
                    x -= b.width;
                    MZUI.Place(b.rect, x, Y - 2f * S, b.width, bh);
                    x -= 6f * S;
                }
                if (chip != null)
                {
                    x -= ow;
                    MZUI.Place(chip, x, Y, ow, chip.sizeDelta.y);
                }
                Y += Mathf.Max(h, Mathf.Max(chip != null ? chip.sizeDelta.y : 0f, b != null ? bh - 2f * S : 0f)) + Space(size);
            }

            /// <summary>A row of small buttons.</summary>
            public void Buttons(IList<string> labels, Action<string> onClick)
            {
                float bh = 26f * S, x = 0f;
                foreach (var label in labels)
                {
                    string l = label;
                    var b = MZUI.Button(Root, "Button", l, bh, Theme.team, Color.white, () => onClick?.Invoke(l), 12.5f * S);
                    MZUI.Place(b.rect, x, Y, b.width, bh);
                    x += b.width + 8f * S;
                }
                Y += bh + 8f * S;
            }

            /// <summary>Adds the coral underline and tint when the fact key is under discussion, or a teal one when its line just changed.</summary>
            void Mark(TMP_Text t, string factKey, float x, float y, float h, float maxW)
            {
                if (!Ctx.Highlight(factKey) && !Ctx.Changed(factKey)) return;
                float w = Mathf.Min(maxW, Mathf.Ceil(MZUI.Measure(t, maxW).x) + 2f);
                var tint = MarkLine(factKey, x, y, h, w, true);
                // Keep the tint behind the text.
                if (tint != null) tint.SetSiblingIndex(t.transform.GetSiblingIndex());
            }

            /// <summary>The coral mark for a line under discussion (it wins), the teal mark for a line that just changed, or null.</summary>
            RectTransform MarkLine(string factKey, float x, float y, float h, float w, bool tinted)
            {
                if (Ctx.Highlight(factKey)) return Underline(factKey, x, y, h, w, tinted, Theme.mediator, HighlightPrefix);
                if (Ctx.Changed(factKey)) return Underline(factKey, x, y, h, w, tinted, Theme.team, ChangedPrefix);
                return null;
            }

            /// <summary>
            /// The tint and underline behind a marked line. A coral mark's name is HighlightPrefix plus the fact key, so a
            /// mediator card can point at it; a teal mark's name is ChangedPrefix plus the key.
            /// </summary>
            RectTransform Underline(string factKey, float x, float y, float h, float w, bool tinted, Color color, string prefix)
            {
                var tint = MZUI.Rounded(Root, prefix + factKey, MZTheme.WithAlpha(color, tinted ? 0.12f : 0f), 3f);
                MZUI.Place(tint.rectTransform, x - 3f * S, y - 1f * S, w + 6f * S, h + 2f * S);
                var line = MZUI.Solid(tint.transform, "Underline", color);
                var lr = line.rectTransform;
                lr.anchorMin = new Vector2(0f, 0f);
                lr.anchorMax = new Vector2(1f, 0f);
                lr.pivot = new Vector2(0.5f, 0f);
                lr.offsetMin = new Vector2(3f * S, 0f);
                lr.offsetMax = new Vector2(-3f * S, Mathf.Max(2f, 3f * S));
                return tint.rectTransform;
            }
        }
    }
}
