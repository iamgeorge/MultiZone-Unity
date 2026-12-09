using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MultiZone.View
{
    /// <summary>
    /// The demo bar of the simple demo, a white panel at the lower left, and the step runner
    /// behind its buttons. It has three rows:
    /// 1. "Viewing as" and the avatars of Alice, Bob, and Carol. The current person is filled, and a pinch on an
    ///    avatar switches the view (MZWorld.SetViewer).
    /// 2. The counter ("1 of 5", or "Free play"), the step line, and the hint for the first action that is not done.
    /// 3. Back, Next, Play (or Stop), and Restart.
    ///
    /// Next first switches the view to the step's person, if the viewer changed it by hand. It then does the first
    /// action of the step that is not done yet, with its view part (a scripted drag, a picker, or the bubble). When
    /// every action of the step is done, Next moves to the next step. An action that the person already did by hand
    /// counts as done. When an action cannot run because the person did something else by hand, the hint says
    /// "This step can't run from here. Press Restart." and Next does nothing. Back and Restart rebuild the state from
    /// the seed and replay the model parts of the earlier steps (MZStory.GoTo). Play runs the whole sequence on a fixed
    /// schedule for a recording.
    ///
    /// The bar is built again only when something it shows has changed, so a pinch held on a button keeps its click.
    /// </summary>
    public sealed class MZGuidePanel : MonoBehaviour
    {
        // The pinch targets are sized for gaze and pinch: about 2.3 degrees, or 40 mm for each meter of distance. The
        // bar sits 1.8 to 1.9 m from the eye, so the buttons are 72 mm tall and the avatars 68 mm across.
        public const float W = 480f;
        public const float H = 306f;
        public const float Pad = 18f;
        public const float AvatarSize = 68f;
        public const float AvatarColumn = 92f;
        public const float ButtonH = 72f;
        /// <summary>The gap between Back and Next and between Play and Restart. Next and Play are further apart, because Play restarts the run.</summary>
        public const float ButtonGap = 12f;
        public const float WideButtonGap = 28f;
        public const float HintSize = 20f;
        /// <summary>Disabled buttons are drawn at this alpha.</summary>
        public const float DisabledAlpha = 0.35f;

        /// <summary>One moment of the Play schedule: at a time in seconds, start a step or do one of its actions.</summary>
        public struct Cue
        {
            public float time;
            /// <summary>The step (from 0).</summary>
            public int step;
            /// <summary>The action of the step, or -1 to start the step.</summary>
            public int action;
            public Cue(float time, int step, int action) { this.time = time; this.step = step; this.action = action; }
        }

        /// <summary>
        /// The Play schedule, in seconds from the start: step 1 as Carol and the drag at 2.0; step 2 at 5.0, the picker
        /// at 6.0, and Alice at 7.5; step 3 as Alice at 10.0, the bubble at 12.5, and "Share with everyone" at 15.5;
        /// step 4 as Carol at 18.0, the "Change to" card at 19.5, and 10 at 21.0; step 5 as Bob at 23.0, the bubble at
        /// 25.5, and "Change to 10" at 28.5; free play at 30.5. The orb glows about 0.5 s after each view change.
        /// </summary>
        public static readonly Cue[] PlaySchedule =
        {
            new Cue(2.0f, 0, 0),
            new Cue(5.0f, 1, -1), new Cue(6.0f, 1, 0), new Cue(7.5f, 1, 1),
            new Cue(10.0f, 2, -1), new Cue(12.5f, 2, 0), new Cue(15.5f, 2, 1),
            new Cue(18.0f, 3, -1), new Cue(19.5f, 3, 0), new Cue(21.0f, 3, 1),
            new Cue(23.0f, 4, -1), new Cue(25.5f, 4, 0), new Cue(28.5f, 4, 1),
            new Cue(30.5f, 5, -1),
        };

        /// <summary>True while Play runs. The Play button then reads "Stop".</summary>
        public bool Playing { get; private set; }
        /// <summary>The hint shown now.</summary>
        public string Hint { get; private set; }
        /// <summary>The counter shown now: "1 of 5" to "5 of 5", or "Free play".</summary>
        public string Counter { get; private set; }

        MZWorld world;
        RectTransform root;
        RectTransform content;
        string signature;
        float playStart;
        int nextCue;
        readonly Dictionary<string, Button> controls = new Dictionary<string, Button>();

        /// <summary>Binds the bar to the world and to its canvas (the LowerLeft slot of the simple demo).</summary>
        public void Bind(MZWorld w, RectTransform canvasRoot)
        {
            world = w;
            root = canvasRoot;
            signature = null;
        }

        MZStory Story => world != null ? world.Story : null;

        // ------------------------------------------------------------------ the step runner

        /// <summary>The first action of the current step that is not done, or null when all are done (or in free play).</summary>
        public MZGuideAction PendingAction()
        {
            var step = Story != null ? Story.CurrentStep : null;
            if (step == null || step.actions == null) return null;
            foreach (var a in step.actions) if (!IsDone(a)) return a;
            return null;
        }

        /// <summary>
        /// An action is done when its result holds in the model, or, for an action that only opens a view, while that
        /// view is open on its window.
        /// </summary>
        public bool IsDone(MZGuideAction a)
        {
            var s = world != null ? world.State : null;
            if (a == null || s == null) return true;
            // Opening the bubble counts as done only while the bubble shows the line, or once the action after it is
            // done. The model counts a line as heard once it was spoken, even after the bubble folded or was put away,
            // and the hint would then ask for a button that is not on screen.
            if (a.view == MZGuideView.OpenBubble) return BubbleShows(a) || NextActionDone(a);
            if (a.IsDone(s)) return true;
            var panel = world.PanelFor(a.appId);
            switch (a.view)
            {
                case MZGuideView.OpenSharePicker: return panel != null && panel.SharePicker != null && !panel.SharePicker.IsClosing;
                case MZGuideView.OpenValuePicker: return panel != null && panel.ValuePicker != null && !panel.ValuePicker.IsClosing;
                case MZGuideView.OpenZoneSettings:
                    var zv = world.ZoneViewFor(a.zoneId);
                    return zv != null && zv.SettingsCard != null;
            }
            return false;
        }

        /// <summary>True while the bubble shows the listener's line about the action's window.</summary>
        bool BubbleShows(MZGuideAction a)
        {
            var caption = world.Caption;
            if (caption == null || !caption.HasLine) return false;
            var card = world.State.Card(caption.CardId);
            return card != null && card.anchorAppId == a.appId && card.recipient == a.actorId;
        }

        /// <summary>True when the action that follows this one in its step is done in the model.</summary>
        bool NextActionDone(MZGuideAction a)
        {
            var step = Story != null ? Story.CurrentStep : null;
            if (step == null || step.actions == null) return false;
            int i = step.actions.IndexOf(a);
            if (i < 0 || i + 1 >= step.actions.Count) return a.IsDone(world.State);
            return step.actions[i + 1].IsDone(world.State);
        }

        /// <summary>True while a scripted drag or a bubble animation runs, so Next waits for it.</summary>
        public bool Busy
        {
            get
            {
                if (world == null) return true;
                foreach (var p in world.Panels) if (p != null && p.IsScriptedDrag) return true;
                return false;
            }
        }

        /// <summary>Next, as a pinch on the button does it. It stops Play.</summary>
        public void PressNext()
        {
            StopPlay();
            Next();
        }

        /// <summary>
        /// Does one step of the guided run: switches to the step's person if needed, then does the first action that is
        /// not done, or moves to the next step when every action is done. Returns true when something happened.
        /// </summary>
        public bool Next()
        {
            var story = Story;
            var s = world != null ? world.State : null;
            if (story == null || s == null || Busy) return false;
            var step = story.CurrentStep;
            if (step == null) return false;
            EnsureStepViewer(step);

            var a = PendingAction();
            if (a != null)
            {
                if (!a.CanRun(s)) { world.MarkDirty(); return false; }
                Run(a);
                world.MarkDirty();
                return true;
            }
            if (!story.CanNext) return false;
            story.Next();
            return true;
        }

        void EnsureStepViewer(MZStoryStep step)
        {
            if (step == null || string.IsNullOrEmpty(step.viewAs) || world.Viewer == step.viewAs) return;
            world.SetViewer(step.viewAs);
            // Rebuild now, so the action below finds the panels of the new view.
            world.FlushNow();
        }

        /// <summary>Runs one action with its view part, which ends in the same call a hand action makes.</summary>
        void Run(MZGuideAction a)
        {
            var s = world.State;
            var m = world.Mediator;
            var panel = world.PanelFor(a.appId);
            switch (a.view)
            {
                case MZGuideView.ScriptedDrag:
                    if (panel != null && panel.PlayScriptedDrag(a.zoneId, a.cell)) return;
                    break;
                case MZGuideView.OpenSharePicker:
                    if (panel != null) panel.OpenSharePicker();
                    return;
                case MZGuideView.ChooseShare:
                    if (panel != null && panel.SharePicker != null && !panel.SharePicker.IsClosing)
                    {
                        string label = panel.SharePicker.LabelForZone(a.zoneId);
                        if (label != null) { panel.SharePicker.Choose(label); return; }
                    }
                    break;
                case MZGuideView.OpenBubble:
                    if (world.Caption != null)
                    {
                        var line = MZSimpleScenario.Line(s, a.actorId, a.appId);
                        if (line != null && line.state == MZCardState.Snoozed) m.Reopen(line.id, a.actorId);
                        if (line != null && world.Caption.Open(line.id)) return;
                    }
                    break;
                case MZGuideView.PressBubble:
                    if (world.Caption != null)
                    {
                        var line = MZSimpleScenario.Line(s, a.actorId, a.appId);
                        if (line != null && line.state == MZCardState.Snoozed) m.Reopen(line.id, a.actorId);
                        if (line != null && line.IsOpen && world.Caption.CardId != line.id) world.Caption.Open(line.id);
                        if (line != null && world.Caption.CardId == line.id && world.Caption.Press(0)) return;
                    }
                    break;
                case MZGuideView.OpenValuePicker:
                    if (panel != null) panel.OpenValuePicker();
                    return;
                case MZGuideView.ChooseValue:
                    if (panel != null && panel.ValuePicker != null && !panel.ValuePicker.IsClosing)
                    {
                        var email = s.App(MZIds.AliceEmail);
                        var f = email != null ? email.Fact(MZIds.TalkMinutes) : null;
                        if (f != null && panel.ValuePicker.ChooseNumber(f.number)) return;
                    }
                    break;
                case MZGuideView.OpenZoneSettings:
                    {
                        var zv = world.ZoneViewFor(a.zoneId);
                        if (zv != null) zv.OpenSettings();
                        return;
                    }
                case MZGuideView.PressZoneMember:
                case MZGuideView.PressZoneTemplate:
                case MZGuideView.PressZoneManager:
                    {
                        var zv = world.ZoneViewFor(a.zoneId);
                        if (zv != null && world.Viewer == a.actorId)
                        {
                            if (a.view == MZGuideView.PressZoneMember) zv.PressMember(a.userId);
                            else if (a.view == MZGuideView.PressZoneTemplate) zv.PressTemplate(a.template);
                            else zv.PressManager(a.userId);
                            return;
                        }
                        break;
                    }
            }
            a.act?.Invoke(s, m);
        }

        /// <summary>Back: rebuilds from the seed and replays the earlier steps. Pickers and bubbles start closed.</summary>
        public void PressBack()
        {
            StopPlay();
            if (Story != null) Story.Back();
        }

        /// <summary>Restart: step 1 with a fresh seed.</summary>
        public void PressRestart()
        {
            StopPlay();
            if (Story != null) Story.Restart();
        }

        /// <summary>Play starts the fixed schedule from step 1, and Stop ends it where it is.</summary>
        public void PressPlay()
        {
            if (Playing) StopPlay();
            else StartPlay();
        }

        public void StartPlay()
        {
            if (Story == null) return;
            Story.Restart();
            Playing = true;
            playStart = MZTime.Now;
            nextCue = 0;
            if (world.Caption != null) world.Caption.SuppressAutoOpen = true;
            world.MarkDirty();
        }

        public void StopPlay()
        {
            if (!Playing) return;
            Playing = false;
            if (world != null && world.Caption != null) world.Caption.SuppressAutoOpen = false;
            if (world != null) world.MarkDirty();
        }

        void Update()
        {
            if (!Playing || world == null || Story == null) return;
            float t = MZTime.Now - playStart;
            while (nextCue < PlaySchedule.Length && t >= PlaySchedule[nextCue].time)
            {
                if (Busy) return;
                RunCue(PlaySchedule[nextCue]);
                nextCue++;
            }
            if (nextCue >= PlaySchedule.Length) StopPlay();
        }

        void RunCue(Cue c)
        {
            var story = Story;
            if (c.action < 0)
            {
                // Start the step, after doing whatever is left of the step before it.
                if (story.Current == c.step - 1) story.Next();
                return;
            }
            if (story.Current != c.step) return;
            var actions = story.CurrentStep.actions;
            if (actions == null || c.action >= actions.Count) return;
            var a = actions[c.action];
            if (IsDone(a)) return;
            EnsureStepViewer(story.CurrentStep);
            if (a.CanRun(world.State)) Run(a);
        }

        // ------------------------------------------------------------------ drawing

        /// <summary>Builds the bar again when what it shows has changed.</summary>
        public void Refresh()
        {
            if (world == null || root == null || world.State == null || Story == null) return;
            var story = Story;
            var step = story.CurrentStep;
            bool freePlay = step == null || ((step.actions == null || step.actions.Count == 0) && !story.CanNext);
            var pending = PendingAction();
            string hint;
            if (freePlay) hint = "";
            else if (pending == null) hint = MZSimpleScenario.DoneHint;
            else if (!pending.CanRun(world.State)) hint = MZSimpleScenario.CantRunHint;
            else if (!string.IsNullOrEmpty(step.viewAs) && world.Viewer != step.viewAs && world.State.User(step.viewAs) != null)
                hint = MZSimpleScenario.BackToViewHint(world.State.User(step.viewAs).name);
            else hint = pending.hint;
            Hint = hint;
            Counter = freePlay ? "Free play" : (story.Current + 1) + " of " + Mathf.Min(MZSimpleScenario.GuidedStepCount, story.Count);

            string sig = world.IsFree + "|" + world.Viewer + "|" + story.Current + "|" + hint + "|" + Playing + "|" + story.CanBack + "|" + story.CanNext + "|" + (content != null);
            if (sig == signature && content != null) return;
            signature = sig;
            Build(step, hint, freePlay);
        }

        void Build(MZStoryStep step, string hint, bool freePlay)
        {
            var theme = MZTheme.Current;
            var s = world.State;
            if (content != null) MZUI.Kill(content.gameObject);
            controls.Clear();
            content = MZUI.Stretch(MZUI.Node("Demo bar", root));
            MZUI.Shadow(content, W * 0.5f, H * 0.5f, W, H, 16f, 8f, 0.22f);
            var bg = MZUI.Rounded(content, "Background", Color.white, 22f);
            MZUI.Place(bg.rectTransform, 0f, 0f, W, H);
            bg.raycastTarget = true;   // a pinch between the buttons stops at the bar

            // The free system has only the New zone button.
            if (world.IsFree)
            {
                Control("New zone", "New zone", true, () => { world.State.CreateZone(world.Viewer); world.MarkDirty(); }, Pad, H - Pad - ButtonH, W - 2f * Pad, true);
                return;
            }

            // Row 1: who you are viewing as.
            const float top = 14f;
            var viewing = MZUI.Label(content, "Viewing as", "Viewing as", 18f, theme.slate, FontStyles.Normal, TextAlignmentOptions.MidlineLeft, false);
            MZUI.Place(viewing.rectTransform, Pad, top, 110f, AvatarSize);
            float x = Pad + 112f;
            const float column = AvatarColumn;
            foreach (var u in s.Users)
            {
                string id = u.id;
                bool active = id == world.Viewer;
                Color c = theme.UserColor(id);
                float cx = x + column * 0.5f;
                var disc = MZUI.Circle(content, "View as " + u.name, c);
                MZUI.PlaceCenter(disc.rectTransform, cx, top + AvatarSize * 0.5f, AvatarSize, AvatarSize);
                if (!active)
                {
                    // The others are outlined in their color, so they read as choices.
                    var hole = MZUI.Circle(disc.transform, "Inside", Color.white);
                    MZUI.Stretch(hole.rectTransform, 3f, 3f, 3f, 3f);
                }
                var initial = MZUI.Label(disc.transform, "Initial", u.Initial, 36f, active ? Color.white : c, FontStyles.Bold, TextAlignmentOptions.Center, false);
                MZUI.Stretch(initial.rectTransform);
                controls["View as " + u.name] = MZUI.AddButton(disc, () => world.SetViewer(id));
                var name = MZUI.Label(content, "Name", u.name, 16f, active ? theme.ink : theme.slate, active ? FontStyles.Bold : FontStyles.Normal, TextAlignmentOptions.Top, false);
                MZUI.PlaceCenter(name.rectTransform, cx, top + AvatarSize + 13f, column, 22f);
                x += column;
            }

            // Row 2: the counter, the step line (up to two lines), and right under it the hint.
            float y = top + AvatarSize + 28f;
            var counter = MZUI.Label(content, "Counter", Counter, 18f, theme.team, FontStyles.Bold, TextAlignmentOptions.TopLeft, false);
            MZUI.Place(counter.rectTransform, Pad, y, W - 2f * Pad, 22f);
            y += 23f;
            var lineText = MZUI.Label(content, "Step line", step != null ? step.narration : "", 22f, theme.ink, FontStyles.Normal, TextAlignmentOptions.TopLeft, true);
            lineText.lineSpacing = -4f;
            FitText(lineText, W - 2f * Pad, 52f, 18f);
            float lineH = Mathf.Min(52f, Mathf.Ceil(MZUI.Measure(lineText, W - 2f * Pad).y + 0.5f));
            MZUI.Place(lineText.rectTransform, Pad, y, W - 2f * Pad, lineH);
            y += lineH + 3f;
            if (!string.IsNullOrEmpty(hint))
            {
                var hintText = MZUI.Label(content, "Hint", hint, HintSize, hint == MZSimpleScenario.CantRunHint ? MZPalette.Hex("B23A2A") : theme.slate,
                    FontStyles.Normal, TextAlignmentOptions.TopLeft, false);
                hintText.overflowMode = TextOverflowModes.Ellipsis;
                MZUI.Place(hintText.rectTransform, Pad, y, W - 2f * Pad, 26f);
            }

            // Row 3: Back, Next, Play (or Stop), and Restart. Next and Play are further apart than the other pairs, so
            // a pinch that misses Next does not land on Play, which restarts the run.
            var story = Story;
            float bw = (W - 2f * Pad - 2f * ButtonGap - WideButtonGap) / 4f;
            float by = H - Pad - ButtonH;
            float x1 = Pad + bw + ButtonGap, x2 = x1 + bw + WideButtonGap, x3 = x2 + bw + ButtonGap;
            Control("Back", "Back", story.CanBack, PressBack, Pad, by, bw, false);
            Control("Next", "Next", !freePlay || story.CanNext, PressNext, x1, by, bw, true);
            Control("Play", Playing ? "Stop" : "Play", true, PressPlay, x2, by, bw, false);
            Control("Restart", "Restart", true, PressRestart, x3, by, bw, false);
        }

        /// <summary>
        /// The last time each demo bar control was pressed. The bar is built again after every press, so the guard of
        /// MZButton, which belongs to one button object, does not cover the new button. In the Editor under the
        /// visionOS build target one mouse click can arrive twice, and the second click would reach the new Next and
        /// move two steps.
        /// </summary>
        static readonly Dictionary<string, float> lastPress = new Dictionary<string, float>();

        static Action Guarded(string name, Action onClick)
        {
            if (onClick == null) return null;
            return () =>
            {
                float now = MZTime.Now;
                if (lastPress.TryGetValue(name, out float last) && now >= last && now - last < MZButton.MinInterval) return;
                lastPress[name] = now;
                onClick();
            };
        }

        void Control(string name, string label, bool enabled, Action onClick, float x, float y, float w, bool primary)
        {
            var theme = MZTheme.Current;
            var b = MZUI.Button(content, name, label, ButtonH, primary ? theme.team : theme.lightColor, primary ? Color.white : theme.ink,
                enabled ? Guarded(name, onClick) : null, 22f, w, 10f);
            b.button.interactable = enabled;
            if (!enabled) b.rect.gameObject.AddComponent<CanvasGroup>().alpha = DisabledAlpha;
            MZUI.Place(b.rect, x, y, w, ButtonH);
            controls[name] = b.button;
        }

        /// <summary>A control by name: "Back", "Next", "Play", "Restart", or "View as Alice". Null when missing.</summary>
        public Button FindControl(string name) => name != null && controls.TryGetValue(name, out var b) ? b : null;

        static void FitText(TMP_Text t, float width, float height, float minSize)
        {
            for (int i = 0; i < 12 && t.fontSize > minSize; i++)
            {
                if (MZUI.Measure(t, width).y <= height) return;
                t.fontSize = Mathf.Max(minSize, t.fontSize - 0.5f);
            }
        }
    }
}
