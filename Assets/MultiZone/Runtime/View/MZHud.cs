using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;

namespace MultiZone.View
{
    /// <summary>
    /// The HUD, drawn on two canvases under the zones.
    /// The HUD canvas (lower center, 900 x 290 mm) has two columns:
    /// - "You are Alice, designer", the "Viewing as" chips (they switch the viewer; the current one is filled and the
    ///   others are outlined), the "Follow story" switch, the story time with a progress bar, and the legend;
    /// - "Step n of 17, viewing as Alice", the step title, the narration, and Back, Next (End on the last step),
    ///   Restart, and Auto.
    /// The activity canvas (lower right, 820 x 230 mm) has the newest public log lines the viewer may see (up to 4),
    /// and the last spoken lines with a "Say" button for the viewer's preset line (MZScenario.PresetLine).
    /// Each canvas is built again only when something it shows has changed, so a pinch held on a HUD button keeps its
    /// click while other parts of the state change. Every control calls the story, the world, or MZTeamState.Say. The
    /// HUD holds no state of its own except Auto.
    /// </summary>
    public sealed class MZHud : MonoBehaviour
    {
        public const float AutoInterval = 4f;
        public const float H = 290f;
        public const float ActivityH = 230f;
        public const float NarrationSize = 20f;
        public const float NarrationMin = 17f;
        public const float LineSize = 17f;
        public const int LogLines = 4;
        /// <summary>Disabled controls are drawn at this alpha, so they do not look like they can be pressed.</summary>
        public const float DisabledAlpha = 0.35f;

        // HUD columns (900 mm wide)
        const float ColA = 24f, ColAW = 290f;
        const float ColB = 346f, ColBW = 530f;
        /// <summary>The step title is this size, and a title too long for its column shrinks, down to TitleMin.</summary>
        const float TitleSize = 26f, TitleMin = 20f;
        const float ControlH = 40f;
        const float Pad = 18f;

        // Activity columns (820 mm wide)
        const float LogX = 24f, LogW = 452f;
        const float TalkX = 506f, TalkW = 290f;
        const float LogGap = 4f;

        MZWorld world;
        RectTransform root;
        RectTransform activityRoot;
        RectTransform content;
        RectTransform activity;
        string hudSignature;
        string activitySignature;
        float autoTimer;

        /// <summary>When true, the story advances every 4 seconds until the last step.</summary>
        public bool Auto { get; private set; }

        /// <summary>Binds the HUD to the world, its own canvas, and the activity canvas (when null, the activity column is not drawn).</summary>
        public void Bind(MZWorld w, RectTransform canvasRoot, RectTransform activityCanvas = null)
        {
            world = w;
            root = canvasRoot;
            activityRoot = activityCanvas;
            hudSignature = activitySignature = null;
        }

        public void SetAuto(bool on)
        {
            Auto = on;
            autoTimer = 0f;
            if (world != null) world.MarkDirty();
        }

        void Update()
        {
            if (!Auto || world == null || world.Story == null) return;
            autoTimer += MZTime.Delta;
            if (autoTimer < AutoInterval) return;
            autoTimer = 0f;
            if (!world.Story.Next()) SetAuto(false);
        }

        /// <summary>Builds the HUD and the activity panel again, each only when what it shows has changed.</summary>
        public void Refresh()
        {
            if (world == null || root == null) return;
            var s = world.State;
            if (s == null) return;
            var theme = MZTheme.Current;
            var story = world.Story;
            var step = story != null ? story.CurrentStep : null;
            string narration = step != null ? step.NarrationFor(s) : "";

            string sig = world.Viewer + "|" + world.followStoryViewer + "|" + Auto + "|" + (story != null ? story.Current + "/" + story.Count : "") + "|"
                + s.StoryTime + "|" + (step != null ? step.title : "") + "|" + narration + "|" + (content != null);
            if (sig != hudSignature || content == null)
            {
                hudSignature = sig;
                BuildHud(s, theme, story, step, narration);
            }
            RefreshActivity(s, theme);
        }

        void BuildHud(MZTeamState s, MZTheme theme, MZStory story, MZStoryStep step, string narrationText)
        {
            if (content != null) MZUI.Kill(content.gameObject);
            content = MZUI.Stretch(MZUI.Node("HUD", root));
            Background(content, theme);
            Color light = theme.lightColor;

            // ---------------------------------------------------------------- column A: who you are, viewing as, follow story, time, legend
            var me = s.User(world.Viewer);
            Color mine = MZTheme.Tint(theme.UserColor(world.Viewer), 0.3f);
            var you = MZUI.Label(content, "You are", me != null
                    ? "You are <color=#" + ColorUtility.ToHtmlStringRGB(mine) + ">" + MZUI.NoParse(me.name) + "</color>, " + MZUI.NoParse(me.role.ToLowerInvariant())
                    : "", 22f, Color.white, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, false, true);
            FitWidth(you, ColAW, 17f);
            MZUI.Place(you.rectTransform, ColA, Pad - 2f, ColAW, 30f);

            float x = ColA;
            foreach (var u in s.Users)
            {
                string id = u.id;
                bool active = id == world.Viewer;
                Color c = theme.UserColor(id);
                // The current viewer's chip is filled. The others are outlined in the person's color, so they read as choices.
                var b = MZUI.Button(content, "View as " + u.name, u.name, 40f, c, active ? Color.white : MZTheme.Tint(c, 0.4f), () => world.SetViewer(id), 17f, 88f);
                if (!active)
                {
                    var hole = MZUI.Pill(b.rect, "Inside", MZPalette.Hex("243042"), 36f);
                    MZUI.Stretch(hole.rectTransform, 2f, 2f, 2f, 2f);
                    hole.transform.SetAsFirstSibling();
                }
                MZUI.Place(b.rect, x, 54f, b.width, 40f);
                x += b.width + 10f;
            }

            bool follow = world.followStoryViewer;
            var fb = MZUI.Button(content, "Follow story", follow ? "Follow story: on" : "Follow story: off", 32f,
                follow ? MZTheme.WithAlpha(theme.team, 0.9f) : MZTheme.WithAlpha(theme.lightColor, 0.14f), Color.white,
                () => world.SetFollowStory(!world.followStoryViewer), 15f, 0f, 14f);
            MZUI.Place(fb.rect, ColA, 106f, fb.width, 32f);

            var time = MZUI.Label(content, "Story time", "Story time " + s.StoryTime, 17f, light, FontStyles.Bold, TextAlignmentOptions.TopLeft, false);
            MZUI.Place(time.rectTransform, ColA, 150f, ColAW, 24f);
            var track = MZUI.Pill(content, "Time track", MZTheme.WithAlpha(theme.lightColor, 0.15f), 8f);
            MZUI.Place(track.rectTransform, ColA, 177f, ColAW - 10f, 8f);
            float p = Mathf.Clamp01(s.StoryProgress);
            if (p > 0f)
            {
                var fill = MZUI.Pill(content, "Time fill", theme.team, 8f);
                MZUI.Place(fill.rectTransform, ColA, 177f, Mathf.Max(8f, (ColAW - 10f) * p), 8f);
            }

            var legend = new List<KeyValuePair<string, Color>>
            {
                new KeyValuePair<string, Color>("Team zone", theme.team),
                new KeyValuePair<string, Color>("Pair zone", theme.pair),
                new KeyValuePair<string, Color>("Your private zone", theme.UserColor(world.Viewer)),
                new KeyValuePair<string, Color>("AI mediator card", theme.mediator),
                new KeyValuePair<string, Color>("Hidden from you", Color.clear),
            };
            for (int i = 0; i < legend.Count; i++)
            {
                float lx = ColA + (i % 2) * 150f, ly = 198f + (i / 2) * 25f;
                if (legend[i].Value == Color.clear)
                {
                    // A dashed outline, as drawn around a zone you cannot see into.
                    var sw = MZUI.Place(MZUI.Node("Legend dashed", content), lx - 1f, ly + 3f, 17f, 15f);
                    MZUI.Dashed(sw, new Vector2(17f, 15f), MZTheme.WithAlpha(theme.lightColor, 0.85f), 1.25f, 3f, 2.5f);
                }
                else
                {
                    var dot = MZUI.Circle(content, "Legend dot", legend[i].Value);
                    MZUI.Place(dot.rectTransform, lx, ly + 3f, 15f, 15f);
                }
                var lt = MZUI.Label(content, "Legend", legend[i].Key, 15f, light, FontStyles.Normal, TextAlignmentOptions.TopLeft, false);
                lt.overflowMode = TextOverflowModes.Ellipsis;
                MZUI.Place(lt.rectTransform, lx + 22f, ly, 126f, 21f);
            }

            var divider = MZUI.Solid(content, "Divider", MZTheme.WithAlpha(theme.lightColor, 0.12f));
            MZUI.Place(divider.rectTransform, ColB - 17f, Pad, 1.5f, H - 2f * Pad);

            // ---------------------------------------------------------------- column B: step, title, narration, controls
            string heading = story != null ? "Step " + (story.Current + 1) + " of " + story.Count + (me != null ? ", viewing as " + me.name : "") : "";
            Heading(content, heading, ColB, Pad, ColBW);
            var title = MZUI.Label(content, "Title", step != null ? step.title : "", TitleSize, Color.white, FontStyles.Bold, TextAlignmentOptions.TopLeft, false);
            // A long title, such as "Bob says he is waiting on the TA's notes", shrinks to fit the column. The ellipsis is a last resort.
            float titleW = MZUI.MeasureWidth(title);
            if (titleW > ColBW) title.fontSize = Mathf.Max(TitleMin, Mathf.Floor(TitleSize * ColBW / titleW * 10f) / 10f);
            title.overflowMode = TextOverflowModes.Ellipsis;
            MZUI.Place(title.rectTransform, ColB, 42f, ColBW, 34f);
            float controlsY = H - 20f - ControlH;
            float narrTop = 84f;
            float narrH = controlsY - 10f - narrTop;
            var narration = MZUI.Label(content, "Narration", narrationText, NarrationSize, light);
            FitText(narration, ColBW, narrH, NarrationMin);
            MZUI.Place(narration.rectTransform, ColB, narrTop, ColBW, narrH);

            float bx = ColB;
            bool last = story != null && !story.CanNext;
            bx += Control("Back", "Back", story != null && story.CanBack, () => story.Back(), bx, controlsY);
            bx += Control("Next", last ? "End" : "Next", story != null && story.CanNext, () => story.Next(), bx, controlsY);
            bx += Control("Restart", "Restart", story != null, () => { SetAuto(false); story.Restart(); }, bx, controlsY);
            Control("Auto", Auto ? "Stop" : "Auto", story != null, () => SetAuto(!Auto), bx, controlsY);
        }

        /// <summary>The activity panel: event log on the left; transcript and Say on the right. Built again only when its lines changed.</summary>
        void RefreshActivity(MZTeamState s, MZTheme theme)
        {
            if (activityRoot == null) return;
            var entries = s.Log.VisibleTo(world.Viewer, LogLines);
            var spoken = s.Log.LastSpoken(3);
            string viewer = world.Viewer;
            bool hasLine = MZScenario.PresetLine(viewer, out string line, out string tag);
            bool said = false;
            if (hasLine) foreach (var t in s.Log.transcript) if (t.userId == viewer && t.text == line) said = true;

            var sb = new StringBuilder();
            sb.Append(viewer).Append('#').Append(said).Append('#').Append(activity != null);
            foreach (var e in entries) sb.Append('|').Append(e.Display);
            sb.Append('#');
            foreach (var l in spoken) sb.Append('|').Append(l.time).Append(l.userId).Append(l.text);
            string sig = sb.ToString();
            if (sig == activitySignature && activity != null) return;
            activitySignature = sig;

            if (activity != null) MZUI.Kill(activity.gameObject);
            activity = MZUI.Stretch(MZUI.Node("Activity", activityRoot));
            Background(activity, theme);
            Color light = theme.lightColor;
            Color dim = MZTheme.WithAlpha(theme.lightColor, 0.7f);

            // The newest log lines that fit, oldest at the top. A long line wraps instead of being cut short.
            Heading(activity, "Event log", LogX, Pad, LogW);
            float top = 44f;
            if (entries.Count == 0) StackLines(activity, new List<string> { "Nothing yet." }, LogX, top, LogW, ActivityH - Pad, dim, FontStyles.Italic);
            else
            {
                var texts = new List<string>();
                foreach (var e in entries) texts.Add(e.Display);
                StackLines(activity, texts, LogX, top, LogW, ActivityH - Pad, light, FontStyles.Normal);
            }

            var divider = MZUI.Solid(activity, "Divider", MZTheme.WithAlpha(theme.lightColor, 0.12f));
            MZUI.Place(divider.rectTransform, TalkX - 15f, Pad, 1.5f, ActivityH - 2f * Pad);

            Heading(activity, "Transcript", TalkX, Pad, TalkW);
            const float sayH = 36f;
            float sayY = ActivityH - Pad - sayH;
            if (spoken.Count == 0) StackLines(activity, new List<string> { "No one has spoken yet." }, TalkX, top, TalkW, sayY - 8f, dim, FontStyles.Italic);
            else
            {
                var texts = new List<string>();
                foreach (var l in spoken) texts.Add(l.time + " " + s.UserName(l.userId) + ": " + l.text);
                StackLines(activity, texts, TalkX, top, TalkW, sayY - 8f, light, FontStyles.Normal);
            }

            if (hasLine) SayButton(s, theme, viewer, line, tag, said, sayY, sayH);
        }

        /// <summary>
        /// Stacks the newest lines that fit between top and bottom, oldest at the top. Lines wrap. The newest line
        /// is always shown, cut off at the bottom if it must be.
        /// </summary>
        static void StackLines(RectTransform parent, List<string> lines, float x, float top, float w, float bottom, Color color, FontStyles style)
        {
            float room = bottom - top;
            var shown = new List<KeyValuePair<TextMeshProUGUI, float>>();
            for (int i = lines.Count - 1; i >= 0; i--)
            {
                var t = MZUI.Label(parent, "Line", lines[i], LineSize, color, style);
                float h = Mathf.Ceil(MZUI.Measure(t, w).y + 0.5f);
                if (h > room && shown.Count > 0) { MZUI.Kill(t.gameObject); break; }
                room -= h + LogGap;
                shown.Add(new KeyValuePair<TextMeshProUGUI, float>(t, h));
            }
            float y = top;
            for (int i = shown.Count - 1; i >= 0; i--)
            {
                var t = shown[i].Key;
                float h = Mathf.Min(shown[i].Value, bottom - y);
                if (h < shown[i].Value) t.overflowMode = TextOverflowModes.Ellipsis;
                MZUI.Place(t.rectTransform, x, y, w, Mathf.Max(h, LineSize * 1.2f));
                y += shown[i].Value + LogGap;
            }
        }

        static void Background(RectTransform parent, MZTheme theme)
        {
            var bg = MZUI.Rounded(parent, "Background", MZPalette.Hex("243042"), 16f);
            MZUI.Stretch(bg.rectTransform);
            var edge = MZUI.Outline(bg.transform, "Edge", MZTheme.WithAlpha(theme.lightColor, 0.16f), 8f);
            MZUI.Stretch(edge.rectTransform);
        }

        static void Heading(RectTransform parent, string text, float x, float y, float w)
        {
            var t = MZUI.Label(parent, "Heading", text, 16f, MZTheme.WithAlpha(MZTheme.Current.lightColor, 0.72f), FontStyles.Bold, TextAlignmentOptions.TopLeft, false);
            t.overflowMode = TextOverflowModes.Ellipsis;
            MZUI.Place(t.rectTransform, x, y, w, 22f);
        }

        /// <summary>
        /// "Say" speaks the viewer's preset line into the transcript, where the mediator hears it. Bob's line,
        /// "I'm waiting on the TA's notes.", makes the mediator tell only the person who has the TA's notes.
        /// </summary>
        void SayButton(MZTeamState s, MZTheme theme, string viewer, string line, string tag, bool said, float y, float h)
        {
            string label = (said ? "Said: \"" : "Say: \"") + line + "\"";
            var b = MZUI.Button(activity, "Say", label, h, said ? MZTheme.WithAlpha(theme.lightColor, 0.1f) : theme.UserColor(viewer), Color.white,
                said ? null : (System.Action)(() => world.State.Say(viewer, line, tag)), 16f, 0f, 16f);
            b.button.interactable = !said;
            if (b.width > TalkW)
            {
                b.label.enableAutoSizing = true;
                b.label.fontSizeMin = 11f;
                b.label.fontSizeMax = 16f;
                b.label.margin = new Vector4(12f, 0f, 12f, 0f);
            }
            if (said) b.rect.gameObject.AddComponent<CanvasGroup>().alpha = 0.6f;
            MZUI.Place(b.rect, TalkX, y, Mathf.Min(TalkW, b.width), h);
        }

        float Control(string name, string label, bool enabled, System.Action onClick, float x, float y)
        {
            var theme = MZTheme.Current;
            bool next = name == "Next";
            var b = MZUI.Button(content, name, label, ControlH, next ? theme.team : MZTheme.WithAlpha(theme.lightColor, 0.14f), Color.white,
                enabled ? onClick : null, 17f, 96f);
            b.button.interactable = enabled;
            // A disabled control fades as a whole, label included, so it does not look like it can be pressed.
            if (!enabled) b.rect.gameObject.AddComponent<CanvasGroup>().alpha = DisabledAlpha;
            MZUI.Place(b.rect, x, y, b.width, ControlH);
            return b.width + 10f;
        }

        /// <summary>Shrinks a label's font until its text fits the box, down to a minimum size.</summary>
        static void FitText(TMP_Text t, float width, float height, float minSize)
        {
            for (int i = 0; i < 12 && t.fontSize > minSize; i++)
            {
                if (MZUI.Measure(t, width).y <= height) return;
                t.fontSize = Mathf.Max(minSize, t.fontSize - 0.5f);
            }
        }

        /// <summary>Shrinks a one-line label until it fits a width, down to a minimum size.</summary>
        static void FitWidth(TMP_Text t, float width, float minSize)
        {
            float need = MZUI.MeasureWidth(t);
            if (need > width) t.fontSize = Mathf.Max(minSize, t.fontSize * width / need);
        }
    }
}
