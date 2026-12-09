using System.Collections.Generic;
using NUnit.Framework;

namespace MultiZone.Tests
{
    /// <summary>The group project story: full run, end state, privacy of every card, idempotent steps, and Back.</summary>
    public class MZStoryTests
    {
        [Test]
        public void Story_Has17StepsWithPlainText()
        {
            Assert.AreEqual(17, MZScenario.StepCount);
            var s = MZTeamState.CreateGroupProject();
            for (int i = 0; i < MZScenario.StepCount; i++)
            {
                var step = MZScenario.Steps[i];
                Assert.AreEqual(i, step.index);
                Assert.IsFalse(string.IsNullOrEmpty(step.title), "step " + i + " title");
                string narration = step.NarrationFor(s);
                Assert.IsFalse(string.IsNullOrEmpty(narration), "step " + i + " narration");
                foreach (var text in new[] { step.title, narration })
                {
                    StringAssert.DoesNotContain("\u2014", text, "no em dash");
                    StringAssert.DoesNotContain("\u2013", text, "no en dash");
                    StringAssert.DoesNotContain("\u00B7", text, "no middle dot");
                }
                Assert.IsNotNull(s.User(step.viewAs), "step " + i + " view as");
            }
            Assert.AreEqual("Bob shares the grading rubric", MZScenario.Steps[1].title);
            Assert.AreEqual("Bob says he is waiting on the TA's notes", MZScenario.Steps[9].title);
            Assert.AreEqual("Carol shares the TA's notes", MZScenario.Steps[10].title);
            Assert.AreEqual("What each person saw", MZScenario.Steps[16].title);
            Assert.AreEqual(20, MZScenario.Steps[14].minute, "step 14 marks 40%");
            for (int i = 1; i < MZScenario.StepCount; i++)
                Assert.GreaterOrEqual(MZScenario.Steps[i].minute, MZScenario.Steps[i - 1].minute, "story time never goes back");
        }

        [Test]
        public void Story_RunsToTheEndAndEndsInTheExpectedState()
        {
            var s = MZTeamState.CreateGroupProject();
            var m = new MZMediator(s);
            MZScenario.RunThrough(MZScenario.StepCount - 1, s, m);
            MZTestUtil.AssertEndState(s);
            Assert.AreEqual("10:50", s.StoryTime);
            Assert.AreEqual(2, s.Plan.decisions.Count);
            foreach (var d in s.Plan.decisions)
            {
                Assert.AreEqual(3, d.ConfirmedCount);
                foreach (var st in d.steps) Assert.IsTrue(st.done, d.id + " " + st.text);
            }
            Assert.AreEqual(MZIds.PrivBob, s.ZoneOf(MZIds.BobDemo).id);
            Assert.AreEqual(MZIds.PrivAlice, s.ZoneOf(MZIds.AliceEmail).id);
            Assert.AreEqual(MZIds.TeamProject, s.ZoneOf(MZIds.AliceSurvey).id);
            Assert.AreEqual("Talk: 10 minutes", s.App(MZIds.BobDemo).LineFor(MZIds.TalkMinutes).text);
            Assert.AreEqual("Talk: 10 minutes", s.App(MZIds.CarolOutline).LineFor(MZIds.TalkMinutes).text);
            Assert.AreEqual("We have 10 minutes, so about 3 minutes each.", s.App(MZIds.CarolScript).LineFor(MZIds.TalkMinutes).text);
            Assert.AreEqual("26 students answered our survey", s.App(MZIds.CarolOutline).LineFor(MZIds.SurveyResponses).text);
            StringAssert.StartsWith("Alice got 3 cards (slide count, talk length, survey answers), Bob got 2 cards (talk length, group size), and Carol got 2 cards (talk length, TA notes).",
                MZScenario.Steps[16].NarrationFor(s));
            StringAssert.Contains("Alice's card about slide count is still open", MZScenario.Steps[16].NarrationFor(s));
            m.Detach();
        }

        [Test]
        public void Story_StepByStepMatchesTheScript()
        {
            var s = MZTeamState.CreateGroupProject();
            var m = new MZMediator(s);

            MZScenario.RunThrough(1, s, m);
            Assert.AreEqual(MZIds.TeamProject, s.ZoneOf(MZIds.BobRubric).id);
            Assert.IsNotNull(MZTestUtil.Find(s, MZIds.Alice, MZIds.AliceSlides, MZIds.SlideCount), "step 1: slide count card to Alice");

            MZScenario.RunStep(2, s, m);
            Assert.AreEqual(MZCardKind.Conflict, MZTestUtil.Find(s, MZIds.Bob, MZIds.BobDemo, MZIds.TalkMinutes).kind);
            Assert.AreEqual(MZCardKind.Share, MZTestUtil.Find(s, MZIds.Alice, MZIds.AliceEmail, MZIds.TalkMinutes).kind);
            Assert.AreEqual(MZCardKind.Share, MZTestUtil.Find(s, MZIds.Alice, MZIds.AliceSurvey, MZIds.SurveyResponses).kind);
            Assert.AreEqual("10:06", s.StoryTime);
            Assert.AreEqual("10:06 Carol shared Talk outline into the Project team zone, cell 2", s.Log.entries[s.Log.entries.Count - 1].Display);
            var aliceOpen = s.CardsFor(MZIds.Alice);
            Assert.AreEqual(3, aliceOpen.Count);
            Assert.AreEqual(1, aliceOpen.FindAll(c => !c.collapsed).Count, "one full card, the others are tabs");
            Assert.IsFalse(MZTestUtil.Find(s, MZIds.Alice, MZIds.AliceEmail, MZIds.TalkMinutes).collapsed, "Alice opened her card about talk length");

            MZScenario.RunStep(3, s, m);
            Assert.AreEqual(0, s.CardsFor(MZIds.Carol, false).Count, "step 3: Carol has no card");

            MZScenario.RunStep(4, s, m);
            var cmp = s.ComparisonFor(MZIds.TalkMinutes);
            Assert.IsNotNull(cmp);
            Assert.AreEqual(MZIds.BobDemo, cmp.cells[0]);

            MZScenario.RunStep(5, s, m);
            Assert.AreEqual(MZIds.AliceEmail, cmp.cells[2]);

            MZScenario.RunStep(6, s, m);
            var d = s.Plan.DecisionFor(MZIds.TalkMinutes);
            Assert.AreEqual(3, d.ConfirmedCount);
            Assert.AreEqual(MZIds.Carol, d.steps[0].owner);
            Assert.AreEqual(MZIds.Bob, d.steps[1].owner);
            Assert.AreEqual(4, MZTestUtil.Find(s, MZIds.Carol, MZIds.CarolScript, MZIds.TalkMinutes).rule);

            MZScenario.RunStep(7, s, m);
            Assert.IsNull(s.ComparisonFor(MZIds.TalkMinutes));
            Assert.AreEqual(10f, s.App(MZIds.CarolOutline).Fact(MZIds.TalkMinutes).number);
            Assert.AreEqual(10f, s.App(MZIds.BobDemo).Fact(MZIds.TalkMinutes).number);

            MZScenario.RunStep(8, s, m);
            Assert.AreEqual(10f, s.App(MZIds.CarolScript).Fact(MZIds.TalkMinutes).number);

            MZScenario.RunStep(9, s, m);
            var notes = MZTestUtil.Find(s, MZIds.Carol, MZIds.CarolTa, MZIds.TaNotes);
            Assert.IsTrue(notes != null && notes.IsOpen, "step 9: Carol's card is on screen before she acts on it");
            Assert.AreEqual(MZIds.PrivCarol, s.ZoneOf(MZIds.CarolTa).id);
            Assert.AreEqual(0, s.CardsFor(MZIds.Bob, false).FindAll(c => c.topicKey == MZIds.TaNotes).Count);

            MZScenario.RunStep(10, s, m);
            Assert.AreEqual(MZIds.PairBC, s.ZoneOf(MZIds.CarolTa).id);
            Assert.AreEqual(MZCardState.Done, notes.state);

            MZScenario.RunStep(11, s, m);
            Assert.AreEqual("Bob and Carol's zone: 1 window", s.FootprintFor(MZIds.Alice, s.Zone(MZIds.PairBC)));

            MZScenario.RunStep(12, s, m);
            Assert.IsTrue(s.Plan.planConfirmed);
            Assert.AreEqual(MZCardKind.PlanDrift, MZTestUtil.Find(s, MZIds.Bob, MZIds.BobForm, MZIds.GroupSize).kind);
            Assert.AreEqual("10:18 Everyone confirmed the plan", s.Log.entries[s.Log.entries.Count - 1].Display);
            Assert.AreEqual(1, s.Log.entries.FindAll(e => e.key == "confirm:plan").Count, "one running line for the plan count");

            MZScenario.RunStep(13, s, m);
            Assert.IsTrue(s.App(MZIds.BobForm).HasField(MZIds.GroupSize));

            Assert.IsFalse(s.Plan.progressCheckShown);
            MZScenario.RunStep(14, s, m);
            Assert.IsTrue(s.Plan.progressCheckShown);
            Assert.AreEqual("10:20", s.StoryTime);
            string check = "Plan items done: 0 of 4\nPlan items with no owner: 4\nDecision steps with no owner: 0\nDecisions waiting for confirmation: 0\n"
                + "Open issues: 1 (a plan line no one has accepted)\nIs anything missing from this list?";
            Assert.AreEqual(check, s.ProgressCheckText());
            Assert.AreEqual(check, s.Plan.progressCheckText);
            Assert.AreEqual("10:20", s.Plan.progressCheckAt);

            MZScenario.RunStep(15, s, m);
            Assert.AreEqual(26f, s.App(MZIds.CarolOutline).Fact(MZIds.SurveyResponses).number);
            Assert.AreEqual(check, s.Plan.progressCheckText, "the posted note keeps the counts of 10:20");

            MZScenario.RunStep(16, s, m);
            MZTestUtil.AssertEndState(s);
            m.Detach();
        }

        [Test]
        public void Story_EveryCardKeepsThePrivacyRule()
        {
            var s = MZTeamState.CreateGroupProject();
            var m = new MZMediator(s);
            var problems = new List<string>();
            int count = 0;
            m.CardSent += c =>
            {
                count++;
                // Checked at the moment the card is sent, against what is public at that moment.
                var leak = MZTestUtil.FindLeak(s, c);
                if (leak != null) problems.Add(c.id + " to " + c.recipient + " quotes \"" + leak + "\": " + c.text);
                if (s.App(c.anchorAppId).owner != c.recipient) problems.Add(c.id + " is not about the recipient's own window");
                var other = s.App(c.otherAppId);
                if (other != null && other.owner == c.recipient) problems.Add(c.id + " is about the recipient's own public window");
                if (string.IsNullOrEmpty(c.text)) problems.Add(c.id + " has no text");
            };
            MZScenario.RunThrough(MZScenario.StepCount - 1, s, m);
            Assert.AreEqual(7, count, "cards sent during the story");
            Assert.IsEmpty(problems, string.Join("\n", problems));
            foreach (var entry in s.Log.mediatorNotes) Assert.AreNotEqual("privacy", entry.kind, "the mediator's own privacy guard never had to stop a card");
            m.Detach();
        }

        [Test]
        public void Story_CardsGoToTheRightPeople()
        {
            var s = MZTeamState.CreateGroupProject();
            var m = new MZMediator(s);
            MZScenario.RunThrough(MZScenario.StepCount - 1, s, m);

            var alice = s.CardsFor(MZIds.Alice, false);
            var bob = s.CardsFor(MZIds.Bob, false);
            var carol = s.CardsFor(MZIds.Carol, false);
            Assert.AreEqual(3, alice.Count);
            Assert.AreEqual(2, bob.Count);
            Assert.AreEqual(2, carol.Count);
            Assert.AreEqual(1, MZTestUtil.CountKind(alice, MZCardKind.Conflict));
            Assert.AreEqual(2, MZTestUtil.CountKind(alice, MZCardKind.Share));
            Assert.AreEqual(1, MZTestUtil.CountKind(bob, MZCardKind.Conflict));
            Assert.AreEqual(1, MZTestUtil.CountKind(bob, MZCardKind.PlanDrift));
            Assert.AreEqual(1, MZTestUtil.CountKind(carol, MZCardKind.Conflict));
            Assert.AreEqual(1, MZTestUtil.CountKind(carol, MZCardKind.Share));
            // The slide count card is the one card nobody acted on in the story.
            Assert.AreEqual(1, s.CardsFor(MZIds.Alice).Count);
            Assert.AreEqual(0, s.CardsFor(MZIds.Bob).Count);
            Assert.AreEqual(0, s.CardsFor(MZIds.Carol).Count);
            m.Detach();
        }

        [Test]
        public void Story_StepsAreIdempotent()
        {
            var s = MZTeamState.CreateGroupProject();
            var m = new MZMediator(s);
            for (int i = 0; i < MZScenario.StepCount; i++)
            {
                MZScenario.RunStep(i, s, m);
                string before = s.ToJson();
                MZScenario.RunStep(i, s, m);
                Assert.AreEqual(before, s.ToJson(), "running step " + i + " twice changed the state");
            }
            MZTestUtil.AssertEndState(s);
            m.Detach();
        }

        [Test]
        public void Story_SkipsActionsThatWereDoneByHand()
        {
            var s = MZTeamState.CreateGroupProject();
            var m = new MZMediator(s);
            MZScenario.RunStep(0, s, m);
            // Carol shares her talk outline before Bob shares the grading rubric.
            Assert.AreEqual(MoveResult.Ok, s.TryMove(MZIds.Carol, MZIds.CarolOutline, MZIds.TeamProject, -1));
            MZScenario.RunThrough(4, s, m);
            // Alice shares her email by hand instead of pressing Share now.
            var cmp = s.ComparisonFor(MZIds.TalkMinutes);
            Assert.AreEqual(MoveResult.Ok, s.TryMove(MZIds.Alice, MZIds.AliceEmail, cmp.id, -1));
            MZScenario.RunStep(5, s, m);
            MZScenario.RunStep(6, s, m);
            // Bob confirms the plan and adds the group size field himself.
            s.ConfirmPlan(MZIds.Bob);
            s.AddField(MZIds.BobForm, MZIds.GroupSize, MZIds.Bob);
            for (int i = 7; i < MZScenario.StepCount; i++) MZScenario.RunStep(i, s, m);
            MZTestUtil.AssertEndState(s);
            m.Detach();
        }

        [Test]
        public void Story_SurvivesAUserWhoDismissedEveryCard()
        {
            var s = MZTeamState.CreateGroupProject();
            var m = new MZMediator(s);
            m.CardSent += c => m.Press(c.id, c.kind == MZCardKind.Conflict ? MZButtons.NotAConflict : MZButtons.Never, c.recipient);
            MZScenario.RunThrough(MZScenario.StepCount - 1, s, m);
            MZTestUtil.AssertEndState(s);
            m.Detach();
        }

        [Test]
        public void Story_BackReplaysToThePreviousStep()
        {
            var story = new MZStory();
            Assert.AreEqual(0, story.Current);
            int rebuilt = 0;
            story.Rebuilt += () => rebuilt++;
            for (int i = 0; i < 6; i++) Assert.IsTrue(story.Next());
            Assert.AreEqual(6, story.Current);
            Assert.AreEqual("The team settles", story.CurrentStep.title);
            var oldState = story.State;

            Assert.IsTrue(story.Back());
            Assert.AreEqual(5, story.Current);
            Assert.AreEqual(1, rebuilt);
            Assert.AreNotSame(oldState, story.State);

            var replay = MZTeamState.CreateGroupProject();
            var m = new MZMediator(replay);
            MZScenario.RunThrough(5, replay, m);
            Assert.AreEqual(replay.ToJson(), story.State.ToJson());
            m.Detach();

            story.Restart();
            Assert.AreEqual(0, story.Current);
            Assert.IsFalse(story.CanBack);
            while (story.Next()) { }
            Assert.AreEqual(16, story.Current);
            Assert.IsFalse(story.CanNext);
            MZTestUtil.AssertEndState(story.State);
        }
    
        [Test]
        public void Story_UnsharingAfterStep2_LeavesNoOpenCardThatLeaks()
        {
            var s = MZTeamState.CreateGroupProject();
            var m = new MZMediator(s);
            MZScenario.RunThrough(2, s, m);
            Assert.AreEqual(MoveResult.Ok, s.TryMove(MZIds.Carol, MZIds.CarolOutline, MZIds.PrivCarol, -1));
            foreach (var c in s.Cards)
            {
                if (!c.IsOpen) continue;
                Assert.IsNull(MZMediator.FindPrivacyLeak(s, c), c.id + ": " + c.text);
                Assert.IsNull(MZTestUtil.FindLeak(s, c), c.id + ": " + c.text);
                StringAssert.DoesNotContain("Talk: 15 minutes", c.text, c.id);
            }
            Assert.AreEqual(1, s.CardsFor(MZIds.Alice).Count, "only the slide count card, which quotes Bob's public grading rubric, stays open");
            m.Detach();
        }

        [Test]
        public void Story_EveryOpenCardKeepsThePrivacyRuleAfterEveryStep()
        {
            var s = MZTeamState.CreateGroupProject();
            var m = new MZMediator(s);
            for (int i = 0; i < MZScenario.StepCount; i++)
            {
                MZScenario.RunStep(i, s, m);
                foreach (var c in s.Cards)
                    if (c.IsOpen) Assert.IsNull(MZTestUtil.FindLeak(s, c), "step " + i + ", " + c.id + ": " + c.text);
                foreach (var u in MZIds.UserIds)
                {
                    var open = s.CardsFor(u);
                    if (open.Count > 0) Assert.AreEqual(1, open.FindAll(c => !c.collapsed).Count, "step " + i + ": one full card for " + u);
                }
            }
            m.Detach();
        }

        [Test]
        public void Story_Step5_MovesAnEmailSharedElsewhereIntoTheComparisonZone()
        {
            var s = MZTeamState.CreateGroupProject();
            var m = new MZMediator(s);
            MZScenario.RunThrough(4, s, m);
            // Alice shares her email into the Project zone by hand instead of pressing Share now.
            Assert.AreEqual(MoveResult.Ok, s.TryMove(MZIds.Alice, MZIds.AliceEmail, MZIds.TeamProject, -1));
            MZScenario.RunStep(5, s, m);
            Assert.AreEqual(MZIds.AliceEmail, s.ComparisonFor(MZIds.TalkMinutes).cells[2]);
            for (int i = 6; i < MZScenario.StepCount; i++) MZScenario.RunStep(i, s, m);
            MZTestUtil.AssertEndState(s);
            Assert.AreEqual("Each talk is now 10 minutes", s.Plan.DecisionFor(MZIds.TalkMinutes).text);
            m.Detach();
        }
}
}
