using System;
using System.Collections.Generic;

namespace MultiZone
{
    /// <summary>
    /// One scripted story step. The action calls the public API exactly as a person would, and it skips any
    /// action whose result already holds, because a user may have done it by hand.
    /// </summary>
    public sealed class MZStoryStep
    {
        public int index;
        public string title;
        public string narration;
        /// <summary>The user whose view best shows the step, or empty.</summary>
        public string viewAs;
        /// <summary>Story minute after 10:00 at which the step happens.</summary>
        public int minute;
        public Action<MZTeamState, MZMediator> action;
        /// <summary>Optional narration computed from the state (used by the closing step).</summary>
        public Func<MZTeamState, string> narrationBuilder;
        /// <summary>
        /// The simple demo: the actions of a guided step, done one at a time with Next (MZSimpleScenario). Null for
        /// the steps of the full story, whose action runs as soon as the step starts.
        /// </summary>
        public List<MZGuideAction> actions;

        public string NarrationFor(MZTeamState state) =>
            narrationBuilder != null && state != null ? narrationBuilder(state) : narration;
    }

    /// <summary>
    /// What MZStory runs: a seed, a list of steps, and the mediator style. The full demo uses MZScenario.Script, and
    /// the simple demo uses MZSimpleScenario.Script.
    /// </summary>
    public sealed class MZStoryScript
    {
        public Func<MZTeamData> seed;
        public IReadOnlyList<MZStoryStep> steps;
        public MZMediatorStyle style;
    }

    /// <summary>The group project seed data and the 17 story steps.</summary>
    public static class MZScenario
    {
        static List<MZStoryStep> steps;
        static MZStoryScript script;

        public static IReadOnlyList<MZStoryStep> Steps => steps ?? (steps = BuildSteps());
        public static int StepCount => Steps.Count;

        /// <summary>The 17-step story with its seed and the full mediator.</summary>
        public static MZStoryScript Script => script ?? (script = new MZStoryScript { seed = BuildSeedData, steps = Steps, style = MZMediatorStyle.Full });

        /// <summary>Bob's line in step 9. The HUD offers the same line, so a step that runs after Bob said it by hand does not repeat it.</summary>
        public const string BobNeedLine = "I'm waiting on the TA's notes.";

        /// <summary>
        /// The preset line the HUD "Say" button offers each person. Bob's line carries the tag need:ta.notes,
        /// which the mediator's rule 2 reacts to. The other lines only go into the transcript.
        /// </summary>
        public static bool PresetLine(string userId, out string text, out string tag)
        {
            switch (userId)
            {
                case MZIds.Bob: text = BobNeedLine; tag = MZIds.NeedTag(MZIds.TaNotes); return true;
                case MZIds.Alice: text = "Can we practice the talk on Sunday?"; tag = ""; return true;
                case MZIds.Carol: text = "Can someone read my report draft tonight?"; tag = ""; return true;
            }
            text = "";
            tag = "";
            return false;
        }

        /// <summary>Advances story time to the step's minute, then runs its action.</summary>
        public static void RunStep(int index, MZTeamState s, MZMediator m)
        {
            if (s == null || index < 0 || index >= Steps.Count) return;
            var step = Steps[index];
            using (s.Batch())
            {
                s.AdvanceStoryTime(step.minute);
                step.action?.Invoke(s, m);
            }
        }

        /// <summary>Runs steps 0 through lastIndex in order.</summary>
        public static void RunThrough(int lastIndex, MZTeamState s, MZMediator m)
        {
            for (int i = 0; i <= lastIndex && i < Steps.Count; i++) RunStep(i, s, m);
        }

        // ------------------------------------------------------------------ seed data

        public static MZTeamData BuildSeedData()
        {
            var d = new MZTeamData();
            d.users.Add(new MZUser(MZIds.Alice, "Alice", "Designer", MZPalette.Alice));
            d.users.Add(new MZUser(MZIds.Bob, "Bob", "Developer", MZPalette.Bob));
            d.users.Add(new MZUser(MZIds.Carol, "Carol", "Writer", MZPalette.Carol));

            const MZFactKind V = MZFactKind.Value;
            const MZFactKind L = MZFactKind.Limit;

            var a = NewApp(d, MZIds.CarolOutline, "Talk outline", MZAppKind.TextDoc, MZIds.Carol, MZAppRole.Work, "assignment sheet, October 6", "09:48");
            a.AddLine("Study Room Finder");
            a.AddFact(new MZFact(MZIds.TalkMinutes, V, 15f, "Talk: 15 minutes", false, "10-06"));
            // Carol took the 40 from the project proposal, which is the number of students the survey went to.
            a.AddFact(new MZFact(MZIds.SurveyResponses, V, 40f, "40 students answered our survey", false, "10-13"));
            a.AddLine("Then our design and a live demo");

            a = NewApp(d, MZIds.BobDemo, "Demo plan", MZAppKind.Spec, MZIds.Bob, MZAppRole.Work, "syllabus, September 2", "09:41");
            a.AddFact(new MZFact(MZIds.TalkMinutes, V, 20f, "Talk: 20 minutes", false, "09-02"));
            a.AddLine("Demo: find a free room and book it");
            a.AddLine("Device: Bob's phone");

            a = NewApp(d, MZIds.AliceEmail, "Email from Professor Lee", MZAppKind.Email, MZIds.Alice, MZAppRole.Source, "Professor Lee's email, November 3", "09:30");
            a.AddLine("From Professor Lee, in reply to Alice");
            a.AddFact(new MZFact(MZIds.TalkMinutes, V, 10f, "Each talk is now 10 minutes", true, "11-03"));
            a.AddLine("There are 14 groups this term. I will tell the class on Tuesday.");

            a = NewApp(d, MZIds.AliceSurvey, "Survey summary", MZAppKind.List, MZIds.Alice, MZAppRole.Source, "survey results, November 5", "09:35");
            a.AddFact(new MZFact(MZIds.SurveyResponses, V, 26f, "26 of 40 students answered", true, "11-05"));
            a.AddLine("Hard to find a free room: 21");
            a.AddLine("Would use the app: 19");

            a = NewApp(d, MZIds.AliceSlides, "Slide deck", MZAppKind.Mockup, MZIds.Alice, MZAppRole.Work, "slide draft, November 4", "09:50");
            a.AddLine("Study Room Finder");
            a.AddFact(new MZFact(MZIds.SlideCount, V, 18f, "18 slides", false, "11-04"));
            a.AddLine("Survey results: 6 slides");

            a = NewApp(d, MZIds.AliceStyle, "Slide template", MZAppKind.Spec, MZIds.Alice, MZAppRole.Source, "course slide template, September 2", "09:20");
            a.AddLine("Colors: navy, white, and gray");
            a.AddLine("Font: one sans serif font, 24 point or larger");
            a.AddLine("Size: 16 by 9");

            a = NewApp(d, MZIds.BobRubric, "Grading rubric", MZAppKind.Spec, MZIds.Bob, MZAppRole.Source, "course website, September 2", "09:38");
            a.AddFact(new MZFact(MZIds.SlideCount, L, 12f, "Slides: at most 12", true, "09-02"));
            a.AddLine("Speakers: every member");
            a.AddLine("Sources: cited on the last slide");

            a = NewApp(d, MZIds.BobForm, "Booking form", MZAppKind.Template, MZIds.Bob, MZAppRole.Work, "", "09:44");
            a.AddLine("Booking form fields");
            foreach (var field in new[] { MZIds.FieldRoom, MZIds.FieldDate, MZIds.FieldTime })
            {
                a.fields.Add(field);
                a.AddLine(MZWording.FieldLabel(field), field);
            }

            a = NewApp(d, MZIds.BobScreens, "Prototype screens", MZAppKind.List, MZIds.Bob, MZAppRole.Work, "prototype, November 6", "09:46");
            a.AddLine("Search screen: done");
            a.AddLine("Booking screen: done");
            a.AddLine("Map screen: in progress");

            a = NewApp(d, MZIds.CarolScript, "Talk script", MZAppKind.TextDoc, MZIds.Carol, MZAppRole.Work, "assignment sheet, October 6", "09:52");
            a.AddFact(new MZFact(MZIds.TalkMinutes, V, 15f, "We have 15 minutes, so 5 minutes each.", false, "10-06"));
            a.AddLine("Carol: why rooms are hard to find");
            a.AddLine("Alice: what the survey found");
            a.AddLine("Bob: the live demo");

            a = NewApp(d, MZIds.CarolTa, "Email from the TA", MZAppKind.Email, MZIds.Carol, MZAppRole.Source, "TA's email, November 6", "09:33");
            a.AddLine("From the TA, after office hours");
            // The number only marks that the window has the notes.
            a.AddFact(new MZFact(MZIds.TaNotes, V, 1f, "The TA's notes on our demo", true, "11-06"));
            a.AddLine("Show a free room in the first minute.");
            a.AddLine("Keep the sign-in step short.");

            // The TextDoc layout numbers lines only for Source windows, so the numbers are part of the text.
            a = NewApp(d, MZIds.CarolReport, "Report draft", MZAppKind.TextDoc, MZIds.Carol, MZAppRole.Work, "", "09:10");
            a.AddLine("1. The problem");
            a.AddLine("2. Our survey");
            a.AddLine("3. Our design");
            a.AddLine("4. What we learned");

            NewApp(d, MZIds.PlanWindow, "Plan", MZAppKind.Plan, MZIds.Team, MZAppRole.Work, "drafted from the project proposal", "09:55");
            NewApp(d, MZIds.DecisionsWindow, "Decisions", MZAppKind.Decisions, MZIds.Team, MZAppRole.Work, "", "09:55");

            var all = new[] { MZIds.Alice, MZIds.Bob, MZIds.Carol };
            d.zones.Add(Zone(MZIds.PrivAlice, "Alice's private zone", MZZoneKind.Private, MZTemplate.T2x2, MZIds.Alice, new[] { MZIds.Alice },
                MZIds.AliceSlides, MZIds.AliceEmail, MZIds.AliceSurvey, MZIds.AliceStyle));
            d.zones.Add(Zone(MZIds.PrivBob, "Bob's private zone", MZZoneKind.Private, MZTemplate.T2x2, MZIds.Bob, new[] { MZIds.Bob },
                MZIds.BobDemo, MZIds.BobForm, MZIds.BobScreens, MZIds.BobRubric));
            d.zones.Add(Zone(MZIds.PrivCarol, "Carol's private zone", MZZoneKind.Private, MZTemplate.T2x2, MZIds.Carol, new[] { MZIds.Carol },
                MZIds.CarolOutline, MZIds.CarolScript, MZIds.CarolTa, MZIds.CarolReport));
            d.zones.Add(Zone(MZIds.TeamProject, "Project", MZZoneKind.Team, MZTemplate.T2x2, "", all));
            d.zones.Add(Zone(MZIds.PairBC, "Bob and Carol", MZZoneKind.Pair, MZTemplate.T1x2, "", new[] { MZIds.Bob, MZIds.Carol }));
            d.zones.Add(Zone(MZIds.PlanZone, "Plan and decisions", MZZoneKind.Plan, MZTemplate.T1x2, "", all, MZIds.PlanWindow, MZIds.DecisionsWindow));

            AddItem(d, "Survey of students about study rooms", "Project proposal", true, "");
            AddItem(d, "Clickable prototype of the app", "Project proposal", true, "");
            AddItem(d, "Booking form asks for group size", "Project proposal", true, MZIds.GroupSize);
            AddItem(d, "Final talk and written report", "Project proposal", true, "");
            AddItem(d, "Short video of the prototype (in the syllabus, not the proposal)", "Syllabus", false, "");
            d.plan.planConfirmed = false;
            d.storyMinute = 0;
            return d;
        }

        static MZApp NewApp(MZTeamData d, string id, string title, MZAppKind kind, string owner, MZAppRole role, string note, string changed)
        {
            var a = new MZApp { id = id, title = title, kind = kind, owner = owner, role = role, sourceNote = note ?? "", lastChanged = changed ?? "" };
            d.apps.Add(a);
            return a;
        }

        static MZZone Zone(string id, string title, MZZoneKind kind, MZTemplate template, string owner, string[] members, params string[] cells)
        {
            var z = MZZone.Create(id, title, kind, template, owner, members);
            for (int i = 0; i < cells.Length && i < z.cells.Count; i++) z.cells[i] = cells[i];
            return z;
        }

        static void AddItem(MZTeamData d, string text, string source, bool accepted, string requiredField)
        {
            d.plan.items.Add(new MZPlanItem
            {
                id = "plan_" + (++d.nextPlanItem), text = text, source = source, accepted = accepted,
                owner = "", status = MZStepStatus.ToDo, requiredField = requiredField ?? ""
            });
        }

        // ------------------------------------------------------------------ story steps

        static readonly int[] Minutes = { 0, 3, 6, 7, 8, 10, 12, 14, 15, 16, 16, 17, 18, 19, 20, 32, 50 };

        static List<MZStoryStep> BuildSteps()
        {
            var list = new List<MZStoryStep>();
            void Add(string title, string viewAs, string narration, Action<MZTeamState, MZMediator> action, Func<MZTeamState, string> builder = null)
            {
                int i = list.Count;
                list.Add(new MZStoryStep { index = i, title = title, viewAs = viewAs, narration = narration, minute = Minutes[i], action = action, narrationBuilder = builder });
            }

            Add("Three students, three places", MZIds.Alice,
                "Alice, Bob, and Carol meet online to work on the final group project for their HCI course, and each has a private zone that only they can see. Everyone sees the Project zone and the plan, and an AI mediator sends coral cards that only the window's owner sees.",
                null);

            Add("Bob shares the grading rubric", MZIds.Bob,
                "Bob drags the grading rubric into the Project zone so the whole group can check the talk against it. The mediator tells only Alice that her slide deck has more slides than the rubric allows, so switch to Alice to see her card.",
                (s, m) =>
                {
                    if (!s.IsPublic(s.App(MZIds.BobRubric))) s.TryMove(MZIds.Bob, MZIds.BobRubric, MZIds.TeamProject, -1);
                });

            Add("Carol shares her talk outline", MZIds.Bob,
                "Carol drags her talk outline into the Project zone, and it says the talk is 15 minutes. The mediator tells Bob that his demo plan says 20, and tells Alice that two more of her windows disagree with the outline.",
                (s, m) =>
                {
                    if (!s.IsPublic(s.App(MZIds.CarolOutline))) s.TryMove(MZIds.Carol, MZIds.CarolOutline, MZIds.TeamProject, -1);
                    // Alice opens her card about talk length, the topic the next steps follow. Her other cards stay as tabs.
                    var talk = OpenCard(s, MZIds.Alice, MZCardKind.Share, MZIds.AliceEmail, MZIds.TalkMinutes);
                    if (talk != null && m != null) m.FocusCard(talk.id, MZIds.Alice);
                });

            Add("Carol gets no card", MZIds.Carol,
                "Carol has no card. The mediator does not tell her who disagrees with her outline, because that would reveal other people's private windows.",
                null);

            Add("Bob compares with the team", MZIds.Bob,
                "Bob taps Compare with team. The mediator opens a comparison zone with his demo plan, a view of Carol's outline, and an empty cell for the document that decides.",
                (s, m) =>
                {
                    if (s.ComparisonFor(MZIds.TalkMinutes) != null || s.Plan.DecisionFor(MZIds.TalkMinutes) != null) return;
                    var card = OpenCard(s, MZIds.Bob, MZCardKind.Conflict, MZIds.BobDemo, MZIds.TalkMinutes);
                    if (card != null && m != null && m.Press(card.id, MZButtons.CompareWithTeam, MZIds.Bob)) return;
                    var demo = s.App(MZIds.BobDemo);
                    var outline = s.App(MZIds.CarolOutline);
                    if (demo != null && outline != null && s.IsVisibleToAll(outline)) s.OpenComparison(MZIds.TalkMinutes, MZIds.Bob, demo, outline);
                });

            Add("Alice brings the professor's email", MZIds.Alice,
                "Alice taps Share now, and the email from Professor Lee fills the empty cell. The note under each window shows that each person followed a real course document, so no one is at fault.",
                (s, m) =>
                {
                    if (s.Plan.DecisionFor(MZIds.TalkMinutes) != null) return;
                    var cmp = s.ComparisonFor(MZIds.TalkMinutes);
                    // Done only when the email is in the comparison zone. Shared somewhere else by hand, it still moves in.
                    if (cmp != null && cmp.IndexOf(MZIds.AliceEmail) >= 0) return;
                    var card = OpenCard(s, MZIds.Alice, MZCardKind.Share, MZIds.AliceEmail, MZIds.TalkMinutes);
                    if (card != null && m != null && m.Press(card.id, MZButtons.ShareNow, MZIds.Alice) && (cmp == null || cmp.IndexOf(MZIds.AliceEmail) >= 0)) return;
                    if (cmp != null && cmp.FirstEmptyCell() >= 0) s.TryMove(MZIds.Alice, MZIds.AliceEmail, cmp.id, -1);
                    else if (!s.IsPublic(s.App(MZIds.AliceEmail))) s.TryMove(MZIds.Alice, MZIds.AliceEmail, MZIds.TeamProject, -1);
                });

            Add("The team settles", MZIds.Alice,
                "Alice taps Settle with this source, and a decision is drafted from the professor's email. Carol and Bob each claim their own step, and all three people confirm.",
                (s, m) =>
                {
                    var d = s.Plan.DecisionFor(MZIds.TalkMinutes);
                    if (d == null)
                    {
                        var cmp = s.ComparisonFor(MZIds.TalkMinutes);
                        if (cmp != null) d = s.SettleComparison(cmp.id, MZIds.Alice);
                    }
                    if (d == null) d = s.DraftDecision(MZIds.TalkMinutes, MZIds.AliceEmail, MZIds.Alice);
                    if (d == null) return;
                    ClaimAll(s, d);
                    ConfirmAll(s, d);
                });

            Add("Each person fixes their own window", MZIds.Carol,
                "Carol and Bob each tap Done, and the comparison zone closes. Carol now has a new card, because her private talk script still plans for 15 minutes.",
                (s, m) =>
                {
                    var d = s.Plan.DecisionFor(MZIds.TalkMinutes);
                    if (d != null) CompleteAll(s, d);
                    var cmp = s.ComparisonFor(MZIds.TalkMinutes);
                    if (cmp != null) s.CloseComparison(cmp.id, MZIds.Bob);
                });

            Add("Carol fixes her talk script", MZIds.Carol,
                "Carol taps Change mine on that card and picks the Decisions window. Her talk script now plans for 10 minutes.",
                (s, m) =>
                {
                    var d = s.Plan.DecisionFor(MZIds.TalkMinutes);
                    var script = s.App(MZIds.CarolScript);
                    if (d == null || script == null) return;
                    var f = script.Fact(MZIds.TalkMinutes);
                    if (f != null && !MZTeamState.DecisionDisagrees(d, f)) return;
                    var card = OpenCard(s, MZIds.Carol, MZCardKind.Conflict, MZIds.CarolScript, MZIds.TalkMinutes);
                    if (card != null && m != null)
                    {
                        m.Press(card.id, MZButtons.ChangeMine, MZIds.Carol);
                        if (m.Press(card.id, MZButtons.ChangeMine, MZIds.Carol, MZIds.DecisionsWindow)) return;
                    }
                    s.SetFact(script.id, MZIds.TalkMinutes, d.value, MZWording.Phrase(script, MZIds.TalkMinutes, d.value, d.text), MZIds.Carol);
                });

            Add("Bob says he is waiting on the TA's notes", MZIds.Carol,
                "Bob says that he is waiting on the TA's notes. The mediator tells only Carol, who got the TA's email last night, and Bob is not told who has it.",
                (s, m) =>
                {
                    string tag = MZIds.NeedTag(MZIds.TaNotes);
                    bool said = false;
                    foreach (var t in s.Log.transcript) if (t.userId == MZIds.Bob && t.tag == tag) said = true;
                    if (!said) s.Say(MZIds.Bob, BobNeedLine, tag);
                });

            Add("Carol shares the TA's notes", MZIds.Carol,
                "Carol taps Share now, and the TA's email goes into the Bob and Carol pair zone, where the two of them plan the live demo. Only Bob and Carol can see it.",
                (s, m) =>
                {
                    if (s.IsPublic(s.App(MZIds.CarolTa))) return;
                    var card = OpenCard(s, MZIds.Carol, MZCardKind.Share, MZIds.CarolTa, MZIds.TaNotes);
                    if (card != null && m != null && m.Press(card.id, MZButtons.ShareNow, MZIds.Carol)) return;
                    s.TryMove(MZIds.Carol, MZIds.CarolTa, MZIds.PairBC, -1);
                });

            Add("Alice sees only a count", MZIds.Alice,
                "Alice is not in the pair zone, so she sees only a dashed frame that says Bob and Carol's zone holds 1 window. She cannot see what the window is.",
                null);

            Add("The plan is confirmed", MZIds.Bob,
                "All three people confirm the plan. The plan says the booking form asks for group size, so the mediator tells only Bob that his booking form has no group size field.",
                (s, m) =>
                {
                    foreach (var u in s.Users) if (!s.Plan.confirmedBy.Contains(u.id)) s.ConfirmPlan(u.id);
                });

            Add("Bob fixes his booking form", MZIds.Bob,
                "Bob taps Add the field, and his booking form gets a group size field.",
                (s, m) =>
                {
                    var t = s.App(MZIds.BobForm);
                    if (t == null || t.HasField(MZIds.GroupSize)) return;
                    var card = OpenCard(s, MZIds.Bob, MZCardKind.PlanDrift, MZIds.BobForm, MZIds.GroupSize);
                    if (card != null && m != null && m.Press(card.id, MZButtons.AddTheField, MZIds.Bob)) return;
                    s.AddField(MZIds.BobForm, MZIds.GroupSize, MZIds.Bob);
                });

            Add("Progress check at 40%", MZIds.Alice,
                "It is 10:20, 20 minutes into the 50 minute meeting. The mediator posts a progress check in the plan window, counted only from shared windows, and it names no one.",
                null);

            Add("How many students answered", MZIds.Alice,
                "Alice taps Share now on her survey card, and the summary shows that 26 of the 40 students who got the survey answered it. The team settles on 26 from the summary, and Carol updates her outline.",
                (s, m) =>
                {
                    var survey = s.App(MZIds.AliceSurvey);
                    if (survey == null) return;
                    if (!s.IsPublic(survey))
                    {
                        var card = OpenCard(s, MZIds.Alice, MZCardKind.Share, MZIds.AliceSurvey, MZIds.SurveyResponses);
                        if (card == null || m == null || !m.Press(card.id, MZButtons.ShareNow, MZIds.Alice))
                            s.TryMove(MZIds.Alice, MZIds.AliceSurvey, MZIds.TeamProject, -1);
                    }
                    var d = s.Plan.DecisionFor(MZIds.SurveyResponses);
                    if (d == null) d = s.DraftDecision(MZIds.SurveyResponses, MZIds.AliceSurvey, MZIds.Alice);
                    if (d == null) return;
                    ClaimAll(s, d);
                    ConfirmAll(s, d);
                    CompleteAll(s, d);
                });

            Add("What each person saw", MZIds.Alice,
                "Each card went only to the owner of the window it was about. No one saw another person's private window.",
                null, ClosingNarration);

            return list;
        }

        /// <summary>
        /// The closing narration lists the cards each person received and their topics, and explains any card that is
        /// still open: "Alice got 3 cards (slide count, talk length, survey answers), Bob got 2 cards (...), and ...".
        /// </summary>
        static string ClosingNarration(MZTeamState s)
        {
            var parts = new List<string>();
            var open = new List<string>();
            foreach (var u in s.Users)
            {
                var cards = s.CardsFor(u.id, false);
                var topics = new List<string>();
                foreach (var c in cards)
                {
                    string t = MZWording.TopicLabel(c.topicKey);
                    if (!topics.Contains(t)) topics.Add(t);
                    if (c.IsOpen) open.Add(u.name + "'s card about " + t);
                }
                string part = u.name + " got " + (cards.Count == 1 ? "1 card" : cards.Count + " cards");
                if (topics.Count > 0) part += " (" + string.Join(", ", topics) + ")";
                parts.Add(part);
            }
            string list = parts.Count <= 2 ? string.Join(" and ", parts)
                : string.Join(", ", parts.GetRange(0, parts.Count - 1)) + ", and " + parts[parts.Count - 1];
            string text = list + ". Each card went only to the owner of the window it was about.";
            if (open.Count == 1) text += " " + open[0] + " is still open, because the mediator never decides for anyone.";
            else if (open.Count > 1) text += " " + open.Count + " cards are still open, because the mediator never decides for anyone.";
            return text;
        }

        static MZCard OpenCard(MZTeamState s, string recipient, MZCardKind kind, string anchorId, string topicKey)
        {
            foreach (var c in s.Cards)
                if (c.recipient == recipient && c.kind == kind && c.anchorAppId == anchorId && c.topicKey == topicKey && c.state == MZCardState.Open)
                    return c;
            return null;
        }

        /// <summary>Each step owner claims their own step with "Mine".</summary>
        static void ClaimAll(MZTeamState s, MZDecision d)
        {
            for (int i = 0; i < d.steps.Count; i++)
            {
                var step = d.steps[i];
                var app = s.App(step.appId);
                if (string.IsNullOrEmpty(step.owner) && app != null) s.ClaimStep(d.id, i, app.owner);
            }
        }

        static void ConfirmAll(MZTeamState s, MZDecision d)
        {
            foreach (var u in s.Users) if (!d.IsConfirmedBy(u.id)) s.ConfirmDecision(d.id, u.id);
        }

        /// <summary>Each step owner presses "Done". Unclaimed steps are first claimed by the window's owner.</summary>
        static void CompleteAll(MZTeamState s, MZDecision d)
        {
            for (int i = 0; i < d.steps.Count; i++)
            {
                var step = d.steps[i];
                if (step.done) continue;
                var app = s.App(step.appId);
                if (app == null) continue;
                if (string.IsNullOrEmpty(step.owner)) s.ClaimStep(d.id, i, app.owner);
                s.CompleteStep(d.id, i, step.owner);
            }
        }
    }

    /// <summary>
    /// Runs a story script on a team state and its mediator. Back rebuilds from a fresh seed and replays to the
    /// previous step, so the state object is replaced; listen to Rebuilt to rebind views.
    ///
    /// A step of the full story runs its action when it starts. A guided step of the simple demo starts with
    /// nothing done, and the demo bar does its actions one at a time (MZGuideAction). Leaving a step, by Next or
    /// by a replay, first does the model part of every action of that step that is not done yet. So GoTo(i)
    /// rebuilds the seed, replays steps 0 to i - 1 in full, and starts step i, for both kinds of story.
    /// </summary>
    public sealed class MZStory
    {
        readonly MZStoryScript script;

        public MZTeamState State { get; private set; }
        public MZMediator Mediator { get; private set; }
        /// <summary>Index of the step that runs now (for the full story, the last step that ran). The HUD shows "Step (Current + 1) of Count".</summary>
        public int Current { get; private set; } = -1;
        public int Count => script.steps.Count;
        public IReadOnlyList<MZStoryStep> Steps => script.steps;
        public MZStoryStep CurrentStep => Current >= 0 && Current < Count ? script.steps[Current] : null;
        public bool CanNext => Current < Count - 1;
        public bool CanBack => Current > 0;
        public MZMediatorStyle Style => script.style;

        /// <summary>The State and Mediator objects were replaced.</summary>
        public event Action Rebuilt;
        /// <summary>The current step changed.</summary>
        public event Action StepChanged;

        /// <summary>Creates a fresh group project state and runs step 0 of the 17-step story.</summary>
        public MZStory() : this(MZScenario.Script) { }

        /// <summary>Creates a fresh state from the script's seed and starts its first step.</summary>
        public MZStory(MZStoryScript script)
        {
            this.script = script ?? throw new ArgumentNullException(nameof(script));
            Rebuild();
            Next();
        }

        public bool Next()
        {
            if (!CanNext) return false;
            if (Current >= 0) CompleteStep(Current);
            Current++;
            StartStep(Current);
            StepChanged?.Invoke();
            return true;
        }

        public bool Back()
        {
            if (!CanBack) return false;
            GoTo(Current - 1);
            return true;
        }

        public void Restart() => GoTo(0);

        /// <summary>Rebuilds from a fresh seed, replays the steps before index in full, and starts step index.</summary>
        public void GoTo(int index)
        {
            index = Math.Max(0, Math.Min(Count - 1, index));
            Rebuild();
            for (int i = 0; i < index; i++)
            {
                StartStep(i);
                CompleteStep(i);
            }
            StartStep(index);
            Current = index;
            StepChanged?.Invoke();
        }

        /// <summary>Does the model part of every action of the current step that is not done yet. The full story has none.</summary>
        public void CompleteCurrent()
        {
            if (Current >= 0) CompleteStep(Current);
        }

        /// <summary>Advances story time to the step's minute, then runs the action a step runs when it starts.</summary>
        void StartStep(int index)
        {
            if (State == null || index < 0 || index >= Count) return;
            var step = script.steps[index];
            using (State.Batch())
            {
                State.AdvanceStoryTime(step.minute);
                step.action?.Invoke(State, Mediator);
            }
        }

        /// <summary>The model part of each action of a guided step that is not done yet, in order.</summary>
        void CompleteStep(int index)
        {
            if (State == null || index < 0 || index >= Count) return;
            var step = script.steps[index];
            if (step.actions == null) return;
            using (State.Batch())
                foreach (var a in step.actions)
                    if (a.act != null && !a.IsDone(State)) a.act(State, Mediator);
        }

        void Rebuild()
        {
            Mediator?.Detach();
            State = new MZTeamState(script.seed());
            Mediator = new MZMediator(State) { Style = script.style };
            Rebuilt?.Invoke();
        }
    }

    /// <summary>The group project wording: topic and field labels, per-window phrasing of a fact value, and options for limits.</summary>
    public static class MZWording
    {
        public static string Num(float n) => MZNumber.Format(n);

        public static string TopicLabel(string key)
        {
            switch (key)
            {
                case MZIds.TalkMinutes: return "talk length";
                case MZIds.SurveyResponses: return "survey answers";
                case MZIds.SlideCount: return "slide count";
                case MZIds.TaNotes: return "TA notes";
                case MZIds.GroupSize: return "group size";
                case MZIds.ScreenCount: return "screen count";
                case MZIds.PageCount: return "page count";
                default: return string.IsNullOrEmpty(key) ? "this topic" : key;
            }
        }

        /// <summary>The question in a comparison zone's strip: "These windows disagree about talk length. Which document decides?"</summary>
        public static string ComparisonQuestion(string topicKey) =>
            "These windows disagree about " + TopicLabel(topicKey) + ". Which document decides?";

        public static string FieldLabel(string key)
        {
            switch (key)
            {
                case MZIds.FieldRoom: return "Room";
                case MZIds.FieldDate: return "Date";
                case MZIds.FieldTime: return "Start time";
                case MZIds.GroupSize: return "Group size";
                default: return string.IsNullOrEmpty(key) ? "" : key;
            }
        }

        /// <summary>
        /// The unit the agent says after a shared value in the simple demo: "minutes" for talk length, so a line reads
        /// "The shared talk outline says 15 minutes." Empty when there is none.
        /// </summary>
        public static string LongUnit(string key)
        {
            switch (key)
            {
                case MZIds.TalkMinutes: return "minutes";
                case MZIds.SlideCount: return "slides";
                case MZIds.ScreenCount: return "screens";
                case MZIds.PageCount: return "pages";
                default: return "";
            }
        }

        /// <summary>How a specific window states a value, for example the talk script line or the demo plan line.</summary>
        public static string Phrase(MZApp app, string key, float n, string fallback)
        {
            // A window of the simple demo shows a number and a short unit, such as "10 min".
            if (app != null && !string.IsNullOrEmpty(app.unit) && !float.IsInfinity(n) && !float.IsNaN(n)) return Num(n) + " " + app.unit;
            string id = app != null ? app.id : "";
            switch (key)
            {
                case MZIds.TalkMinutes:
                    // MZNumber.Format gives "none" for infinity, so infinity is handled before Num.
                    if (float.IsPositiveInfinity(n)) return "No talk length yet";
                    switch (id)
                    {
                        case MZIds.CarolOutline:
                        case MZIds.BobDemo:
                            return "Talk: " + Num(n) + " minutes";
                        case MZIds.CarolScript:
                            // Three speakers share the talk.
                            float each = n / 3f;
                            float rounded = (float)Math.Round(each);
                            return MZNumber.Same(each, rounded)
                                ? "We have " + Num(n) + " minutes, so " + Num(each) + " minutes each."
                                : "We have " + Num(n) + " minutes, so about " + Num(rounded) + " minutes each.";
                    }
                    break;
                case MZIds.SurveyResponses:
                    if (id == MZIds.CarolOutline) return Num(n) + " students answered our survey";
                    break;
                case MZIds.SlideCount:
                    if (id == MZIds.AliceSlides) return Num(n) + " slides";
                    break;
            }
            return DefaultPhrase(key, n, fallback);
        }

        /// <summary>A neutral phrasing of a value, used when no window-specific phrasing exists.</summary>
        public static string DefaultPhrase(string key, float n, string fallback)
        {
            switch (key)
            {
                case MZIds.TalkMinutes:
                    return float.IsPositiveInfinity(n) ? "No talk length yet" : "Talk: " + Num(n) + " minutes";
                case MZIds.SurveyResponses:
                    return Num(n) + " students answered";
                case MZIds.SlideCount:
                    return Num(n) + " slides";
            }
            return string.IsNullOrEmpty(fallback) ? TopicLabel(key) + ": " + Num(n) : fallback;
        }

        /// <summary>Options the mediator lists for a Limit topic. It lists them and leaves the choice to the team.</summary>
        public static List<string> OptionsFor(string key)
        {
            switch (key)
            {
                case MZIds.SlideCount:
                    return new List<string>
                    {
                        "Cut the deck to 12 slides",
                        "Move the extra slides to a backup section after the end",
                        "Ask the professor whether backup slides count"
                    };
                default:
                    return new List<string> { "List what each option costs, then decide as a team" };
            }
        }
    }
}
