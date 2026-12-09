using System.Collections.Generic;
using NUnit.Framework;

namespace MultiZone.Tests
{
    /// <summary>Each mediator rule, the hold while a comparison is open, duplicates, and the card buttons.</summary>
    public class MZMediatorTests
    {
        MZTeamState s;
        MZMediator m;
        List<MZCard> sent;

        [SetUp]
        public void SetUp()
        {
            s = MZTeamState.CreateGroupProject();
            m = new MZMediator(s);
            sent = new List<MZCard>();
            m.CardSent += c => sent.Add(c);
        }

        [TearDown]
        public void TearDown() => m.Detach();

        void ShareOutline() => Assert.AreEqual(MoveResult.Ok, s.TryMove(MZIds.Carol, MZIds.CarolOutline, MZIds.TeamProject, -1));

        // ------------------------------------------------------------------ rule 1

        [Test]
        public void Rule1_WorkAppGetsConflict_SourceAppGetsShare()
        {
            ShareOutline();

            var bob = s.CardsFor(MZIds.Bob);
            Assert.AreEqual(1, bob.Count);
            Assert.AreEqual(MZCardKind.Conflict, bob[0].kind);
            Assert.AreEqual(MZIds.BobDemo, bob[0].anchorAppId);
            Assert.AreEqual(MZIds.CarolOutline, bob[0].otherAppId);
            Assert.AreEqual(MZIds.TalkMinutes, bob[0].topicKey);
            Assert.AreEqual(1, bob[0].rule);
            Assert.AreEqual("Carol's Talk outline, shared in the Project team zone, says \"Talk: 15 minutes\". Your Demo plan says \"Talk: 20 minutes\". These do not match.", bob[0].text);
            CollectionAssert.AreEqual(new[] { MZButtons.CompareWithTeam, MZButtons.ChangeMine, MZButtons.NotNow, MZButtons.NotAConflict },
                bob[0].buttons.ConvertAll(b => b.label));
            Assert.AreEqual(MZButtons.CompareSubtitle, bob[0].buttons[0].subtitle);

            var alice = s.CardsFor(MZIds.Alice);
            Assert.AreEqual(2, alice.Count);
            Assert.AreEqual(2, MZTestUtil.CountKind(alice, MZCardKind.Share));
            Assert.IsNotNull(MZTestUtil.Find(s, MZIds.Alice, MZIds.AliceEmail, MZIds.TalkMinutes));
            Assert.IsNotNull(MZTestUtil.Find(s, MZIds.Alice, MZIds.AliceSurvey, MZIds.SurveyResponses));
            var emailCard = MZTestUtil.Find(s, MZIds.Alice, MZIds.AliceEmail, MZIds.TalkMinutes);
            Assert.AreEqual(MZIds.TeamProject, emailCard.targetZoneId);
            Assert.AreEqual(MZButtons.ShareNow, emailCard.buttons[0].label);
            Assert.AreEqual("Moves it to the Project team zone", emailCard.buttons[0].subtitle);
            Assert.AreEqual("Carol's Talk outline, shared in the Project team zone, says \"Talk: 15 minutes\". Your Email from Professor Lee says \"Each talk is now 10 minutes\". Sharing it could help the team settle this.", emailCard.text);
            Assert.AreEqual("Carol's Talk outline, shared in the Project team zone, says \"40 students answered our survey\". Your Survey summary says \"26 of 40 students answered\". Sharing it could help the team settle this.",
                MZTestUtil.Find(s, MZIds.Alice, MZIds.AliceSurvey, MZIds.SurveyResponses).text);
            Assert.AreEqual(MZButtons.Never, emailCard.buttons[2].label);
            Assert.AreEqual("Keep private", MZButtons.Never);

            Assert.AreEqual(0, s.CardsFor(MZIds.Carol).Count, "no card to Carol about her own public window");
        }

        [Test]
        public void Rule1_ValueAboveLimit_SendsConflict_ValueUnderLimit_DoesNot()
        {
            s.TryMove(MZIds.Bob, MZIds.BobRubric, MZIds.TeamProject, -1);
            var card = MZTestUtil.Find(s, MZIds.Alice, MZIds.AliceSlides, MZIds.SlideCount);
            Assert.IsNotNull(card);
            Assert.AreEqual(MZCardKind.Conflict, card.kind);
            StringAssert.Contains("Slides: at most 12", card.text);
            Assert.AreEqual("Bob's Grading rubric, shared in the Project team zone, says \"Slides: at most 12\". Your Slide deck says \"18 slides\". These do not match.", card.text);
            Assert.AreEqual(1, sent.Count);

            var fresh = MZTeamState.CreateGroupProject();
            var m2 = new MZMediator(fresh);
            // 12 is not over the limit of 12, so no card.
            fresh.SetFact(MZIds.AliceSlides, MZIds.SlideCount, 12f, "12 slides", MZIds.Alice);
            fresh.TryMove(MZIds.Bob, MZIds.BobRubric, MZIds.TeamProject, -1);
            Assert.AreEqual(0, fresh.Cards.Count);
            m2.Detach();
        }

        [Test]
        public void Rule1_OlderSourceSendsNoCard()
        {
            s.App(MZIds.AliceEmail).Fact(MZIds.TalkMinutes).date = "02-01";
            ShareOutline();
            Assert.IsNull(MZTestUtil.Find(s, MZIds.Alice, MZIds.AliceEmail, MZIds.TalkMinutes));
            Assert.IsNotNull(MZTestUtil.Find(s, MZIds.Alice, MZIds.AliceSurvey, MZIds.SurveyResponses));
        }

        [Test]
        public void Rule1_QuietAndSealedZonesGetNoCards()
        {
            s.SetMediatorSetting(MZIds.PrivBob, MZMediatorSetting.Quiet, MZIds.Bob);
            s.SetMediatorSetting(MZIds.PrivAlice, MZMediatorSetting.Sealed, MZIds.Alice);
            ShareOutline();
            Assert.AreEqual(0, s.Cards.Count);
        }

        [Test]
        public void Rule1_QuietPublicZoneSendsNoCards()
        {
            s.SetMediatorSetting(MZIds.TeamProject, MZMediatorSetting.Quiet, MZIds.Carol);
            ShareOutline();
            Assert.AreEqual(0, s.Cards.Count);
        }

        [Test]
        public void Rule1_PublicAppInPairZone_OutsiderGetsNoCard()
        {
            Assert.AreEqual(MoveResult.Ok, s.TryMove(MZIds.Carol, MZIds.CarolOutline, MZIds.PairBC, -1));
            Assert.AreEqual(1, s.CardsFor(MZIds.Bob).Count);
            Assert.AreEqual(0, s.CardsFor(MZIds.Alice).Count, "Alice cannot see the pair zone, so nothing about it reaches her");
            // A comparison zone is public to everyone, so a card about a pair zone window offers no "Compare with team".
            var bob = s.CardsFor(MZIds.Bob)[0];
            Assert.IsFalse(bob.HasButton(MZButtons.CompareWithTeam));
            Assert.IsTrue(bob.HasButton(MZButtons.ChangeMine));
            Assert.IsFalse(m.Press(bob.id, MZButtons.CompareWithTeam, MZIds.Bob));
            Assert.IsNull(s.ComparisonFor(MZIds.TalkMinutes));
            // Moved into the Project zone, the window is visible to everyone, and the button comes back.
            Assert.AreEqual(MoveResult.Ok, s.TryMove(MZIds.Carol, MZIds.CarolOutline, MZIds.TeamProject, -1));
            Assert.IsTrue(bob.IsOpen);
            Assert.IsTrue(bob.HasButton(MZButtons.CompareWithTeam));
        }

        [Test]
        public void Rule1_NoDuplicate_UnlessSnoozedAndANewEventArrives()
        {
            ShareOutline();
            s.TryMove(MZIds.Carol, MZIds.CarolOutline, MZIds.PrivCarol, -1);
            ShareOutline();
            Assert.AreEqual(1, s.CardsFor(MZIds.Bob, false).Count, "no duplicate while the first card is open");

            var card = s.CardsFor(MZIds.Bob)[0];
            Assert.IsTrue(m.Press(card.id, MZButtons.NotNow, MZIds.Bob));
            Assert.AreEqual(MZCardState.Snoozed, card.state);
            Assert.AreEqual(0, s.CardsFor(MZIds.Bob).Count);

            s.TryMove(MZIds.Carol, MZIds.CarolOutline, MZIds.PrivCarol, -1);
            ShareOutline();
            Assert.AreEqual(1, s.CardsFor(MZIds.Bob, false).Count, "the snoozed card opens again instead of a new card");
            Assert.AreEqual(MZCardState.Open, card.state);

            Assert.IsTrue(m.Press(card.id, MZButtons.NotAConflict, MZIds.Bob));
            s.TryMove(MZIds.Carol, MZIds.CarolOutline, MZIds.PrivCarol, -1);
            ShareOutline();
            Assert.AreEqual(MZCardState.Dismissed, card.state, "a dismissed card stays dismissed");
        }

        [Test]
        public void Rule1_HeldWhileAComparisonZoneIsOpen()
        {
            ShareOutline();
            var card = s.CardsFor(MZIds.Bob)[0];
            Assert.IsTrue(m.Press(card.id, MZButtons.CompareWithTeam, MZIds.Bob));
            // The demo plan is now public and disagrees with Carol's private talk script, but the team is already comparing.
            Assert.AreEqual(0, s.CardsFor(MZIds.Carol).Count);
        }

        // ------------------------------------------------------------------ rule 2

        [Test]
        public void Rule2_SpokenNeed_TellsOnlyTheOwner()
        {
            s.Say(MZIds.Bob, "I'm waiting on the TA's notes.", MZIds.NeedTag(MZIds.TaNotes));
            var carol = s.CardsFor(MZIds.Carol);
            Assert.AreEqual(1, carol.Count);
            Assert.AreEqual(MZCardKind.Share, carol[0].kind);
            Assert.AreEqual(2, carol[0].rule);
            Assert.AreEqual(MZIds.CarolTa, carol[0].anchorAppId);
            Assert.AreEqual(MZIds.PairBC, carol[0].targetZoneId);
            Assert.AreEqual("Bob said \"I'm waiting on the TA's notes.\" Your Email from the TA has \"The TA's notes on our demo\". The mediator does not tell anyone who has it.", carol[0].text);
            Assert.AreEqual("Moves it to the Bob and Carol pair zone", carol[0].buttons[0].subtitle);
            Assert.AreEqual(0, s.CardsFor(MZIds.Bob).Count, "the speaker is never told who has it");
            Assert.AreEqual(0, s.CardsFor(MZIds.Alice).Count);
            Assert.AreEqual(1, s.Log.transcript.Count);

            Assert.IsTrue(m.Press(carol[0].id, MZButtons.ShareNow, MZIds.Carol));
            Assert.AreEqual(MZIds.PairBC, s.ZoneOf(MZIds.CarolTa).id);
            Assert.AreEqual(MZCardState.Done, carol[0].state);
        }

        [Test]
        public void Rule2_UntaggedLineSendsNothing()
        {
            s.Say(MZIds.Bob, "Good morning.", "");
            Assert.AreEqual(0, s.Cards.Count);
        }

        // ------------------------------------------------------------------ rule 3

        [Test]
        public void Rule3_PlanDrift_AfterThePlanIsConfirmed()
        {
            s.ConfirmPlan(MZIds.Alice);
            s.ConfirmPlan(MZIds.Bob);
            Assert.AreEqual(0, s.Cards.Count);
            s.ConfirmPlan(MZIds.Carol);
            var bob = s.CardsFor(MZIds.Bob);
            Assert.AreEqual(1, bob.Count);
            Assert.AreEqual(MZCardKind.PlanDrift, bob[0].kind);
            Assert.AreEqual(MZIds.BobForm, bob[0].anchorAppId);
            Assert.AreEqual(MZIds.GroupSize, bob[0].topicKey);
            Assert.AreEqual("The confirmed plan says \"Booking form asks for group size\". Your Booking form has no group size field.", bob[0].text);

            Assert.IsTrue(m.Press(bob[0].id, MZButtons.ChangeMine, MZIds.Bob));
            Assert.IsTrue(s.App(MZIds.BobForm).HasField(MZIds.GroupSize));
            Assert.AreEqual(MZCardState.Done, bob[0].state);
        }

        [Test]
        public void Rule3_PlanIsWrong_AddsAGrayLine()
        {
            foreach (var u in MZIds.UserIds) s.ConfirmPlan(u);
            var card = s.CardsFor(MZIds.Bob)[0];
            int gray = s.Plan.GrayCount;
            Assert.IsTrue(m.Press(card.id, MZButtons.PlanIsWrong, MZIds.Bob));
            Assert.AreEqual(gray + 1, s.Plan.GrayCount);
            Assert.IsFalse(s.App(MZIds.BobForm).HasField(MZIds.GroupSize));
        }

        // ------------------------------------------------------------------ rule 4 and the comparison flow

        MZDecision SettleTalkLength()
        {
            ShareOutline();
            m.Press(s.CardsFor(MZIds.Bob)[0].id, MZButtons.CompareWithTeam, MZIds.Bob);
            m.Press(MZTestUtil.Find(s, MZIds.Alice, MZIds.AliceEmail, MZIds.TalkMinutes).id, MZButtons.ShareNow, MZIds.Alice);
            var cmp = s.ComparisonFor(MZIds.TalkMinutes);
            Assert.IsTrue(m.PressZone(cmp.id, MZButtons.Settled, MZIds.Alice));
            return s.Plan.DecisionFor(MZIds.TalkMinutes);
        }

        [Test]
        public void Rule4_FollowThrough_AfterEveryoneConfirms()
        {
            var d = SettleTalkLength();
            Assert.IsTrue(m.PressDecision(d.id, MZButtons.Confirm, MZIds.Alice));
            Assert.IsTrue(m.PressDecision(d.id, MZButtons.Confirm, MZIds.Bob));
            Assert.IsFalse(m.PressDecision(d.id, MZButtons.Confirm, MZIds.Bob), "one confirmation per person");
            Assert.AreEqual("2 of 3 confirmed", d.ConfirmationText(3));
            Assert.AreEqual(0, s.CardsFor(MZIds.Carol).Count);
            Assert.IsTrue(m.PressDecision(d.id, MZButtons.Confirm, MZIds.Carol));

            var carol = s.CardsFor(MZIds.Carol);
            Assert.AreEqual(1, carol.Count);
            Assert.AreEqual(4, carol[0].rule);
            Assert.AreEqual(MZCardKind.Conflict, carol[0].kind);
            Assert.AreEqual(MZIds.CarolScript, carol[0].anchorAppId);
            Assert.AreEqual(MZIds.DecisionsWindow, carol[0].otherAppId);
            Assert.AreEqual("The Decisions window says \"Each talk is now 10 minutes\". Your Talk script says \"We have 15 minutes, so 5 minutes each.\"", carol[0].text);

            Assert.IsTrue(m.Press(carol[0].id, MZButtons.ChangeMine, MZIds.Carol));
            Assert.IsTrue(carol[0].pickerOpen);
            var options = m.SourceOptions(carol[0].id);
            Assert.IsTrue(options.Exists(o => o.appId == MZIds.DecisionsWindow));
            Assert.AreEqual("Decisions window: Each talk is now 10 minutes", options.Find(o => o.appId == MZIds.DecisionsWindow).label);
            Assert.IsTrue(m.Press(carol[0].id, MZButtons.ChangeMine, MZIds.Carol, MZIds.DecisionsWindow));
            Assert.AreEqual(10f, s.App(MZIds.CarolScript).Fact(MZIds.TalkMinutes).number);
            Assert.AreEqual("We have 10 minutes, so about 3 minutes each.", s.App(MZIds.CarolScript).LineFor(MZIds.TalkMinutes).text);
            Assert.AreEqual(MZCardState.Done, carol[0].state);
        }

        [Test]
        public void CompareWithTeam_OpensA1x3ComparisonZone()
        {
            ShareOutline();
            var card = s.CardsFor(MZIds.Bob)[0];
            Assert.IsFalse(m.Press(card.id, MZButtons.CompareWithTeam, MZIds.Alice), "only the recipient can press");
            Assert.IsTrue(m.Press(card.id, MZButtons.CompareWithTeam, MZIds.Bob));
            Assert.AreEqual(MZCardState.Done, card.state);

            var cmp = s.ComparisonFor(MZIds.TalkMinutes);
            Assert.IsNotNull(cmp);
            Assert.AreEqual("cmp_1", cmp.id);
            Assert.AreEqual(MZZoneKind.Comparison, cmp.kind);
            Assert.AreEqual(MZTemplate.T1x3, cmp.template);
            Assert.IsTrue(cmp.openedByMediator);
            CollectionAssert.AreEqual(new[] { MZIds.BobDemo, MZIds.ViewOf(MZIds.CarolOutline), "" }, cmp.cells);
            Assert.IsTrue(s.IsPublicTo(MZIds.Alice, s.App(MZIds.BobDemo)));
            Assert.AreEqual(MZIds.TeamProject, s.ZoneOf(MZIds.CarolOutline).id);
            CollectionAssert.AreEqual(new[] { MZButtons.SettleWithoutSource, MZButtons.WellHandleIt, MZButtons.Close }, m.ZoneButtons(cmp.id));
            Assert.IsFalse(m.PressZone(cmp.id, MZButtons.AskForOptions, MZIds.Bob), "options only for Limit topics");
        }

        [Test]
        public void ShareNow_FillsTheComparisonSourceCell()
        {
            ShareOutline();
            m.Press(s.CardsFor(MZIds.Bob)[0].id, MZButtons.CompareWithTeam, MZIds.Bob);
            var email = MZTestUtil.Find(s, MZIds.Alice, MZIds.AliceEmail, MZIds.TalkMinutes);
            Assert.IsTrue(m.Press(email.id, MZButtons.ShareNow, MZIds.Alice));
            var cmp = s.ComparisonFor(MZIds.TalkMinutes);
            Assert.AreEqual(MZIds.AliceEmail, cmp.cells[2]);
            Assert.AreEqual(0, s.CardsFor(MZIds.Carol).Count, "held while the comparison is open");
            CollectionAssert.AreEqual(new[] { MZButtons.Settled, MZButtons.WellHandleIt, MZButtons.Close }, m.ZoneButtons(cmp.id));
            Assert.IsNotNull(m.PressZone(cmp.id, MZButtons.Settled, MZIds.Alice) ? s.Plan.DecisionFor(MZIds.TalkMinutes) : null);
            CollectionAssert.AreEqual(new[] { MZButtons.Close }, m.ZoneButtons(cmp.id), "nothing left to settle or hand over once settled");
        }

        [Test]
        public void Settled_DraftsADecisionWithUnownedSteps_AndDoneAppliesTheValue()
        {
            var d = SettleTalkLength();
            Assert.IsNotNull(d);
            Assert.AreEqual("Each talk is now 10 minutes", d.text);
            Assert.AreEqual("Email from Professor Lee", d.source);
            Assert.AreEqual(10f, d.value);
            Assert.AreEqual("Update Talk outline", d.steps[0].text);
            Assert.AreEqual("Update Demo plan", d.steps[1].text);
            Assert.AreEqual("These windows disagree about talk length. Which document decides?", MZWording.ComparisonQuestion(MZIds.TalkMinutes));
            Assert.AreEqual(2, d.steps.Count);
            Assert.AreEqual(MZIds.CarolOutline, d.steps[0].appId);
            Assert.AreEqual(MZIds.BobDemo, d.steps[1].appId);
            foreach (var st in d.steps) Assert.AreEqual("", st.owner);
            Assert.IsTrue(s.ComparisonFor(MZIds.TalkMinutes).settled);

            Assert.IsFalse(m.PressDecision(d.id, MZButtons.Mine, MZIds.Alice, 0), "Mine only for the window's owner");
            Assert.IsFalse(m.PressDecision(d.id, MZButtons.Done, MZIds.Carol, 0), "Done only after Mine");
            Assert.IsTrue(m.PressDecision(d.id, MZButtons.Mine, MZIds.Carol, 0));
            Assert.IsTrue(m.PressDecision(d.id, MZButtons.Done, MZIds.Carol, 0));
            Assert.AreEqual(10f, s.App(MZIds.CarolOutline).Fact(MZIds.TalkMinutes).number);
            Assert.AreEqual("Talk: 10 minutes", s.App(MZIds.CarolOutline).LineFor(MZIds.TalkMinutes).text);
            Assert.IsTrue(d.steps[0].done);
        }

        [Test]
        public void Close_ReturnsSharedWindowsToTheirOwners()
        {
            SettleTalkLength();
            var cmp = s.ComparisonFor(MZIds.TalkMinutes);
            Assert.IsTrue(m.PressZone(cmp.id, MZButtons.Close, MZIds.Bob));
            Assert.IsNull(s.ComparisonFor(MZIds.TalkMinutes));
            Assert.AreEqual(MZIds.PrivBob, s.ZoneOf(MZIds.BobDemo).id);
            Assert.AreEqual(MZIds.PrivAlice, s.ZoneOf(MZIds.AliceEmail).id);
            Assert.AreEqual(MZIds.TeamProject, s.ZoneOf(MZIds.CarolOutline).id);
        }

        [Test]
        public void LimitTopic_OffersOptions_AndNotAConflictLogsAFalseAlarm()
        {
            s.TryMove(MZIds.Bob, MZIds.BobRubric, MZIds.TeamProject, -1);
            var card = MZTestUtil.Find(s, MZIds.Alice, MZIds.AliceSlides, MZIds.SlideCount);
            Assert.IsTrue(m.Press(card.id, MZButtons.CompareWithTeam, MZIds.Alice));
            var cmp = s.ComparisonFor(MZIds.SlideCount);
            Assert.IsTrue(s.IsLimitTopic(cmp));
            CollectionAssert.Contains(m.ZoneButtons(cmp.id), MZButtons.AskForOptions);
            Assert.IsTrue(m.PressZone(cmp.id, MZButtons.AskForOptions, MZIds.Bob));
            Assert.AreEqual(3, cmp.options.Count);
            CollectionAssert.AreEqual(new[] { "Cut the deck to 12 slides", "Move the extra slides to a backup section after the end", "Ask the professor whether backup slides count" }, cmp.options);
            Assert.IsTrue(m.PressZone(cmp.id, MZButtons.WellHandleIt, MZIds.Carol));
            Assert.IsTrue(cmp.handledByTeam);
            var d = s.SettleComparison(cmp.id, MZIds.Alice);
            Assert.IsTrue(d.isLimit);
            Assert.AreEqual(12f, d.value);
            Assert.AreEqual(MZIds.AliceSlides, d.steps[0].appId);

            ShareOutline();
            var bob = s.CardsFor(MZIds.Bob)[0];
            int notes = s.Log.mediatorNotes.Count;
            Assert.IsTrue(m.Press(bob.id, MZButtons.NotAConflict, MZIds.Bob));
            Assert.AreEqual(MZCardState.Dismissed, bob.state);
            Assert.IsTrue(s.Log.mediatorNotes.Exists(n => n.kind == "false-alarm"));
            Assert.Greater(s.Log.mediatorNotes.Count, notes);
        }

        [Test]
        public void ChangeMine_OffersTheComparedWindowAndAppliesItsValue()
        {
            ShareOutline();
            var card = s.CardsFor(MZIds.Bob)[0];
            var options = m.SourceOptions(card.id);
            Assert.AreEqual(1, options.Count, "Alice's private email is not offered to Bob");
            Assert.AreEqual(MZIds.CarolOutline, options[0].appId);
            Assert.IsFalse(m.Press(card.id, MZButtons.ChangeMine, MZIds.Bob, MZIds.AliceEmail));
            Assert.IsTrue(m.Press(card.id, MZButtons.ChangeMine, MZIds.Bob));
            Assert.IsTrue(m.Press(card.id, MZButtons.Cancel, MZIds.Bob));
            Assert.IsFalse(card.pickerOpen);
            Assert.IsTrue(m.Press(card.id, MZButtons.ChangeMine, MZIds.Bob, MZIds.CarolOutline));
            Assert.AreEqual(15f, s.App(MZIds.BobDemo).Fact(MZIds.TalkMinutes).number);
            Assert.AreEqual("Talk: 15 minutes", s.App(MZIds.BobDemo).LineFor(MZIds.TalkMinutes).text);
            Assert.AreEqual(MZCardState.Done, card.state);
            Assert.IsFalse(m.Press(card.id, MZButtons.NotNow, MZIds.Bob), "a finished card takes no more presses");
        }

        [Test]
        public void ProgressCheck_IsPostedAt40Percent()
        {
            s.AdvanceStoryTime(19);
            Assert.IsFalse(s.Plan.progressCheckShown);
            s.AdvanceStoryTime(20);
            Assert.IsTrue(s.Plan.progressCheckShown);
            Assert.AreEqual("10:20", s.StoryTime);
            Assert.AreEqual(0.4f, s.StoryProgress, 1e-5f);
        }

        [Test]
        public void EveryCardKeepsThePrivacyRule()
        {
            ShareOutline();
            s.TryMove(MZIds.Bob, MZIds.BobRubric, MZIds.TeamProject, -1);
            s.Say(MZIds.Bob, "I'm waiting on the TA's notes.", MZIds.NeedTag(MZIds.TaNotes));
            foreach (var u in MZIds.UserIds) s.ConfirmPlan(u);
            Assert.Greater(s.Cards.Count, 4);
            foreach (var c in s.Cards)
            {
                Assert.IsNull(MZTestUtil.FindLeak(s, c), c.id + ": " + c.text);
                Assert.IsNull(MZMediator.FindPrivacyLeak(s, c), c.id + ": " + c.text);
                Assert.AreEqual(c.recipient, s.App(c.anchorAppId).owner, "a card is about the recipient's own window");
            }
        }
    
        // ------------------------------------------------------------------ open cards stay true (code review fixes)

        [Test]
        public void Unshare_WithdrawsCardsThatQuoteTheWindow_AndSharingAgainReopensThem()
        {
            ShareOutline();
            var bob = MZTestUtil.Find(s, MZIds.Bob, MZIds.BobDemo, MZIds.TalkMinutes);
            var email = MZTestUtil.Find(s, MZIds.Alice, MZIds.AliceEmail, MZIds.TalkMinutes);
            Assert.IsTrue(bob.IsOpen && email.IsOpen);

            Assert.AreEqual(MoveResult.Ok, s.TryMove(MZIds.Carol, MZIds.CarolOutline, MZIds.PrivCarol, -1));
            Assert.AreEqual(MZCardState.Withdrawn, bob.state);
            Assert.AreEqual(MZCardState.Withdrawn, email.state);
            foreach (var c in s.Cards)
                if (c.IsOpen) Assert.IsNull(MZMediator.FindPrivacyLeak(s, c), c.id + ": " + c.text);

            ShareOutline();
            Assert.AreEqual(MZCardState.Open, bob.state, "a withdrawn card opens again on a new public event");
            Assert.AreEqual(MZCardState.Open, email.state);
            Assert.AreEqual(1, s.CardsFor(MZIds.Bob, false).Count);
        }

        [Test]
        public void ChangeToThePublicWindow_RewritesTheOpenCard_OrWithdrawsItWhenTheyAgree()
        {
            ShareOutline();
            var bob = MZTestUtil.Find(s, MZIds.Bob, MZIds.BobDemo, MZIds.TalkMinutes);
            Assert.IsTrue(s.SetFact(MZIds.CarolOutline, MZIds.TalkMinutes, 30f, "Talk: 30 minutes", MZIds.Carol));
            Assert.IsTrue(bob.IsOpen);
            StringAssert.Contains("Talk: 30 minutes", bob.text);
            StringAssert.DoesNotContain("15 minutes\". Your", bob.text);

            // The outline now agrees with Bob's 20 minutes, so his card is withdrawn.
            Assert.IsTrue(s.SetFact(MZIds.CarolOutline, MZIds.TalkMinutes, 20f, "Talk: 20 minutes", MZIds.Carol));
            Assert.AreEqual(MZCardState.Withdrawn, bob.state, "the windows agree now");
        }

        [Test]
        public void PublicWindowMovingIntoThePairZone_WithdrawsTheOutsidersCard()
        {
            ShareOutline();
            var survey = MZTestUtil.Find(s, MZIds.Alice, MZIds.AliceSurvey, MZIds.SurveyResponses);
            Assert.IsTrue(survey.IsOpen);
            Assert.AreEqual(MoveResult.Ok, s.TryMove(MZIds.Carol, MZIds.CarolOutline, MZIds.PairBC, -1));
            Assert.AreEqual(MZCardState.Withdrawn, survey.state, "Alice cannot see the pair zone");
            Assert.IsTrue(MZTestUtil.Find(s, MZIds.Bob, MZIds.BobDemo, MZIds.TalkMinutes).IsOpen, "Bob is in the pair zone");
        }

        [Test]
        public void ShareCard_ClosesWhenTheOwnerSharesTheWindowByHand()
        {
            ShareOutline();
            var email = MZTestUtil.Find(s, MZIds.Alice, MZIds.AliceEmail, MZIds.TalkMinutes);
            Assert.AreEqual(MoveResult.Ok, s.TryMove(MZIds.Alice, MZIds.AliceEmail, MZIds.TeamProject, -1));
            Assert.AreEqual(MZCardState.Done, email.state);
        }

        [Test]
        public void OnlyOneComparisonZone_AndTheCardSaysWhy()
        {
            ShareOutline();
            m.Press(s.CardsFor(MZIds.Bob)[0].id, MZButtons.CompareWithTeam, MZIds.Bob);
            Assert.IsNotNull(s.ComparisonFor(MZIds.TalkMinutes));

            s.TryMove(MZIds.Bob, MZIds.BobRubric, MZIds.TeamProject, -1);
            var slides = MZTestUtil.Find(s, MZIds.Alice, MZIds.AliceSlides, MZIds.SlideCount);
            Assert.IsFalse(m.Press(slides.id, MZButtons.CompareWithTeam, MZIds.Alice));
            Assert.IsTrue(slides.IsOpen);
            Assert.AreEqual(1, s.Comparisons().Count);
            Assert.AreEqual("Close the comparison zone for talk length first. One comparison zone can be open at a time.", m.WhyNot(slides.id, MZButtons.CompareWithTeam));

            m.PressZone(s.ComparisonFor(MZIds.TalkMinutes).id, MZButtons.Close, MZIds.Bob);
            Assert.IsTrue(m.Press(slides.id, MZButtons.CompareWithTeam, MZIds.Alice));
            Assert.IsNotNull(s.ComparisonFor(MZIds.SlideCount));
        }

        [Test]
        public void Settle_IgnoresAWorkWindowInCell3()
        {
            ShareOutline();
            m.Press(s.CardsFor(MZIds.Bob)[0].id, MZButtons.CompareWithTeam, MZIds.Bob);
            var cmp = s.ComparisonFor(MZIds.TalkMinutes);
            Assert.AreEqual(MoveResult.Ok, s.TryMove(MZIds.Carol, MZIds.CarolScript, cmp.id, 2));
            Assert.IsNull(s.SettleSource(cmp), "a Work window never decides");
            Assert.AreEqual(MZButtons.SettleWithoutSource, m.ZoneButtons(cmp.id)[0]);
            var d = s.SettleComparison(cmp.id, MZIds.Alice);
            Assert.AreEqual("Agreed in the comparison zone", d.source);
        }

        [Test]
        public void OneFullCardPerPerson_TheOthersAreTabs()
        {
            s.TryMove(MZIds.Bob, MZIds.BobRubric, MZIds.TeamProject, -1);
            ShareOutline();
            var alice = s.CardsFor(MZIds.Alice);
            Assert.AreEqual(3, alice.Count);
            Assert.AreEqual(1, alice.FindAll(c => !c.collapsed).Count);
            Assert.IsFalse(alice[alice.Count - 1].collapsed, "the newest card opens in full");

            var slides = MZTestUtil.Find(s, MZIds.Alice, MZIds.AliceSlides, MZIds.SlideCount);
            Assert.IsFalse(m.FocusCard(slides.id, MZIds.Bob), "only the recipient opens a card");
            Assert.IsTrue(m.FocusCard(slides.id, MZIds.Alice));
            Assert.IsFalse(slides.collapsed);
            Assert.AreEqual(1, s.CardsFor(MZIds.Alice).FindAll(c => !c.collapsed).Count);

            Assert.IsTrue(m.Press(slides.id, MZButtons.NotNow, MZIds.Alice));
            var left = s.CardsFor(MZIds.Alice);
            Assert.AreEqual(2, left.Count);
            Assert.AreEqual(1, left.FindAll(c => !c.collapsed).Count, "another card opens in full when the full one closes");
        }

        [Test]
        public void PlanDrift_AddTheField()
        {
            foreach (var u in MZIds.UserIds) s.ConfirmPlan(u);
            var card = MZTestUtil.Find(s, MZIds.Bob, MZIds.BobForm, MZIds.GroupSize);
            CollectionAssert.AreEqual(new[] { MZButtons.AddTheField, MZButtons.PlanIsWrong, MZButtons.NotNow }, card.buttons.ConvertAll(b => b.label));
            Assert.IsTrue(m.Press(card.id, MZButtons.AddTheField, MZIds.Bob));
            Assert.IsTrue(s.App(MZIds.BobForm).HasField(MZIds.GroupSize));
            Assert.AreEqual(MZIds.GroupSize, s.App(MZIds.BobForm).lastChangedKey);
        }
}
}
