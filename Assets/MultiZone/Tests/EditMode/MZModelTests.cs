using System.Collections.Generic;
using NUnit.Framework;

namespace MultiZone.Tests
{
    /// <summary>Seed state, visibility, footprints, moves, and share events.</summary>
    public class MZModelTests
    {
        MZTeamState s;
        List<MZEvent> events;

        [SetUp]
        public void SetUp()
        {
            s = MZTeamState.CreateGroupProject();
            events = new List<MZEvent>();
            s.EventRaised += events.Add;
        }

        // ------------------------------------------------------------------ seed

        [Test]
        public void Seed_HasThreeUsersWithRolesAndColors()
        {
            Assert.AreEqual(3, s.Users.Count);
            Assert.AreEqual("Alice", s.User(MZIds.Alice).name);
            Assert.AreEqual("Designer", s.User(MZIds.Alice).role);
            Assert.AreEqual("Developer", s.User(MZIds.Bob).role);
            Assert.AreEqual("Writer", s.User(MZIds.Carol).role);
            Assert.AreEqual(MZPalette.Hex("3F7CB8"), s.User(MZIds.Bob).color);
            Assert.AreEqual("C", s.User(MZIds.Carol).Initial);
        }

        [Test]
        public void Seed_HasZonesWithStartingCells()
        {
            Assert.AreEqual(6, s.Zones.Count);
            CollectionAssert.AreEqual(new[] { MZIds.AliceSlides, MZIds.AliceEmail, MZIds.AliceSurvey, MZIds.AliceStyle }, s.Zone(MZIds.PrivAlice).cells);
            CollectionAssert.AreEqual(new[] { MZIds.BobDemo, MZIds.BobForm, MZIds.BobScreens, MZIds.BobRubric }, s.Zone(MZIds.PrivBob).cells);
            CollectionAssert.AreEqual(new[] { MZIds.CarolOutline, MZIds.CarolScript, MZIds.CarolTa, MZIds.CarolReport }, s.Zone(MZIds.PrivCarol).cells);
            CollectionAssert.AreEqual(new[] { "", "", "", "" }, s.Zone(MZIds.TeamProject).cells);
            CollectionAssert.AreEqual(new[] { "", "" }, s.Zone(MZIds.PairBC).cells);
            CollectionAssert.AreEqual(new[] { MZIds.PlanWindow, MZIds.DecisionsWindow }, s.Zone(MZIds.PlanZone).cells);

            Assert.AreEqual(MZZoneKind.Private, s.Zone(MZIds.PrivBob).kind);
            Assert.AreEqual(MZIds.Bob, s.Zone(MZIds.PrivBob).owner);
            Assert.AreEqual(MZTemplate.T2x2, s.Zone(MZIds.TeamProject).template);
            Assert.AreEqual(MZTemplate.T1x2, s.Zone(MZIds.PairBC).template);
            CollectionAssert.AreEquivalent(new[] { MZIds.Bob, MZIds.Carol }, s.Zone(MZIds.PairBC).members);
            CollectionAssert.AreEquivalent(new[] { MZIds.Alice, MZIds.Bob, MZIds.Carol }, s.Zone(MZIds.TeamProject).members);
            foreach (var z in s.Zones) Assert.AreEqual(MZMediatorSetting.Read, z.mediatorSetting, z.id);
        }

        [Test]
        public void Seed_HasAppsAndPlantedFacts()
        {
            Assert.AreEqual(14, s.Apps.Count);
            foreach (var a in s.Apps) Assert.IsNotNull(s.ZoneOf(a.id), a.id + " has a zone");

            var outline = s.App(MZIds.CarolOutline);
            Assert.AreEqual("Talk outline", outline.title);
            Assert.AreEqual(MZIds.Carol, outline.owner);
            Assert.AreEqual(MZAppRole.Work, outline.role);
            Assert.AreEqual("assignment sheet, October 6", outline.sourceNote);
            Assert.AreEqual(15f, outline.Fact(MZIds.TalkMinutes).number);
            Assert.AreEqual("Talk: 15 minutes", outline.Fact(MZIds.TalkMinutes).text);
            Assert.AreEqual("10-06", outline.Fact(MZIds.TalkMinutes).date);
            Assert.AreEqual(40f, outline.Fact(MZIds.SurveyResponses).number);
            Assert.AreEqual("Study Room Finder", outline.lines[0].text);
            Assert.IsNotNull(outline.LineFor(MZIds.TalkMinutes));

            var demo = s.App(MZIds.BobDemo);
            Assert.AreEqual(MZAppKind.Spec, demo.kind);
            Assert.AreEqual(MZAppRole.Work, demo.role);
            Assert.AreEqual(20f, demo.Fact(MZIds.TalkMinutes).number);
            Assert.AreEqual("09-02", demo.Fact(MZIds.TalkMinutes).date);
            var email = s.App(MZIds.AliceEmail);
            Assert.AreEqual("Email from Professor Lee", email.title);
            Assert.AreEqual(MZAppRole.Source, email.role);
            Assert.AreEqual(10f, email.Fact(MZIds.TalkMinutes).number);
            Assert.AreEqual("11-03", email.Fact(MZIds.TalkMinutes).date);
            Assert.IsTrue(email.Fact(MZIds.TalkMinutes).isSource);
            Assert.AreEqual(26f, s.App(MZIds.AliceSurvey).Fact(MZIds.SurveyResponses).number);
            Assert.IsTrue(s.App(MZIds.AliceSurvey).Fact(MZIds.SurveyResponses).isSource);
            Assert.AreEqual(18f, s.App(MZIds.AliceSlides).Fact(MZIds.SlideCount).number);
            Assert.AreEqual(MZFactKind.Value, s.App(MZIds.AliceSlides).Fact(MZIds.SlideCount).kind);
            Assert.AreEqual(MZFactKind.Limit, s.App(MZIds.BobRubric).Fact(MZIds.SlideCount).kind);
            Assert.AreEqual(12f, s.App(MZIds.BobRubric).Fact(MZIds.SlideCount).number);
            Assert.AreEqual(1f, s.App(MZIds.CarolTa).Fact(MZIds.TaNotes).number);
            Assert.AreEqual(15f, s.App(MZIds.CarolScript).Fact(MZIds.TalkMinutes).number);
            Assert.AreEqual(MZAppRole.Work, s.App(MZIds.CarolReport).role);
            Assert.AreEqual(0, s.App(MZIds.CarolReport).facts.Count);
            Assert.AreEqual(0, s.App(MZIds.BobScreens).facts.Count);

            var template = s.App(MZIds.BobForm);
            CollectionAssert.AreEqual(new[] { MZIds.FieldRoom, MZIds.FieldDate, MZIds.FieldTime }, template.fields);
            Assert.IsFalse(template.HasField(MZIds.GroupSize));
            Assert.AreEqual(MZIds.Team, s.App(MZIds.PlanWindow).owner);
            Assert.AreEqual(MZIds.Team, s.App(MZIds.DecisionsWindow).owner);
        }

        [Test]
        public void Seed_HasPlanItems()
        {
            Assert.AreEqual(5, s.Plan.items.Count);
            Assert.AreEqual(4, s.Plan.AcceptedCount);
            Assert.AreEqual(1, s.Plan.GrayCount);
            Assert.IsFalse(s.Plan.planConfirmed);
            var groupSize = s.Plan.items.Find(i => i.requiredField == MZIds.GroupSize);
            Assert.AreEqual("Booking form asks for group size", groupSize.text);
            Assert.IsTrue(groupSize.accepted);
            Assert.AreEqual("Short video of the prototype (in the syllabus, not the proposal)", s.Plan.items[4].text);
            Assert.IsFalse(s.Plan.items[4].accepted);
            Assert.AreEqual("10:00", s.StoryTime);
        }

        [Test]
        public void Templates_CellRectsAreNormalizedInReadingOrder()
        {
            Assert.AreEqual(4, MZTemplates.CellCount(MZTemplate.T2x2));
            Assert.AreEqual(3, MZTemplate.T1x3.CellCount());
            var r = MZTemplates.CellRects(MZTemplate.T2x2);
            Assert.AreEqual(0f, r[0].x); Assert.AreEqual(0f, r[0].y);
            Assert.AreEqual(0.5f, r[1].x); Assert.AreEqual(0f, r[1].y);
            Assert.AreEqual(0f, r[2].x); Assert.AreEqual(0.5f, r[2].y);
            Assert.AreEqual(0.5f, r[3].width);
            var t = MZTemplates.CellRects(MZTemplate.T1x3);
            Assert.AreEqual(1f / 3f, t[1].x, 1e-5f);
            Assert.AreEqual(1f, t[2].height);
            var stacked = MZTemplates.CellRects(MZTemplate.T2x1);
            Assert.AreEqual(0.5f, stacked[1].y);
            Assert.AreEqual(1f, stacked[1].width);
            var side = MZTemplates.CellRects(MZTemplate.T1x2);
            Assert.AreEqual(0.5f, side[1].x);
            Assert.AreEqual("1x3", MZTemplate.T1x3.Label());
        }

        // ------------------------------------------------------------------ visibility

        [Test]
        public void CanSee_FollowsZoneKindAndMembers()
        {
            Assert.IsTrue(s.CanSee(MZIds.Alice, s.Zone(MZIds.PrivAlice)));
            Assert.IsFalse(s.CanSee(MZIds.Bob, s.Zone(MZIds.PrivAlice)));
            Assert.IsTrue(s.CanSee(MZIds.Alice, s.Zone(MZIds.TeamProject)));
            Assert.IsTrue(s.CanSee(MZIds.Carol, s.Zone(MZIds.PlanZone)));
            Assert.IsTrue(s.CanSee(MZIds.Bob, s.Zone(MZIds.PairBC)));
            Assert.IsFalse(s.CanSee(MZIds.Alice, s.Zone(MZIds.PairBC)));
        }

        [Test]
        public void IsPublic_DependsOnZone()
        {
            var rubric = s.App(MZIds.BobRubric);
            Assert.IsFalse(s.IsPublic(rubric));
            Assert.IsFalse(s.IsPublicTo(MZIds.Bob, rubric));
            Assert.IsTrue(s.IsPublic(s.App(MZIds.PlanWindow)));
            s.TryMove(MZIds.Bob, MZIds.BobRubric, MZIds.TeamProject, -1);
            Assert.IsTrue(s.IsPublic(rubric));
            Assert.IsTrue(s.IsPublicTo(MZIds.Alice, rubric));

            var notes = s.App(MZIds.CarolTa);
            s.TryMove(MZIds.Carol, MZIds.CarolTa, MZIds.PairBC, -1);
            Assert.IsTrue(s.IsPublic(notes));
            Assert.IsTrue(s.IsPublicTo(MZIds.Bob, notes));
            Assert.IsFalse(s.IsPublicTo(MZIds.Alice, notes));
            Assert.IsFalse(s.IsVisibleToAll(notes));
        }

        [Test]
        public void IsReadableByMediator_FalseOnlyWhenSealed()
        {
            var slides = s.App(MZIds.AliceSlides);
            Assert.IsTrue(s.IsReadableByMediator(slides));
            Assert.IsTrue(s.SetMediatorSetting(MZIds.PrivAlice, MZMediatorSetting.Quiet, MZIds.Alice));
            Assert.IsTrue(s.IsReadableByMediator(slides));
            Assert.IsFalse(s.MaySendCardsAbout(s.Zone(MZIds.PrivAlice)));
            Assert.IsTrue(s.SetMediatorSetting(MZIds.PrivAlice, MZMediatorSetting.Sealed, MZIds.Alice));
            Assert.IsFalse(s.IsReadableByMediator(slides));
            Assert.IsFalse(s.SetMediatorSetting(MZIds.PrivAlice, MZMediatorSetting.Read, MZIds.Bob), "only the owner sets a private zone");
        }

        [Test]
        public void Footprints_ShowCountsButNoWindows()
        {
            Assert.AreEqual("Carol's private zone: 4 windows", s.Footprint(s.Zone(MZIds.PrivCarol)));
            Assert.AreEqual("Bob and Carol's zone: no windows", s.Footprint(s.Zone(MZIds.PairBC)));
            s.TryMove(MZIds.Carol, MZIds.CarolTa, MZIds.PairBC, -1);
            Assert.AreEqual("Bob and Carol's zone: 1 window", s.Footprint(s.Zone(MZIds.PairBC)));
            Assert.AreEqual("Carol's private zone: 3 windows", s.Footprint(s.Zone(MZIds.PrivCarol)));
            Assert.AreEqual("Bob and Carol's zone: 1 window", s.FootprintFor(MZIds.Alice, s.Zone(MZIds.PairBC)));
            Assert.IsNull(s.FootprintFor(MZIds.Bob, s.Zone(MZIds.PairBC)));
            s.TryMove(MZIds.Bob, MZIds.BobRubric, MZIds.TeamProject, -1);
            Assert.AreEqual("Bob's private zone: 3 windows", s.Footprint(s.Zone(MZIds.PrivBob)));
        }

        // ------------------------------------------------------------------ moves

        [Test]
        public void Move_OnlyTheOwnerCanMoveAnApp()
        {
            Assert.AreEqual(MoveResult.NotOwner, s.TryMove(MZIds.Alice, MZIds.BobRubric, MZIds.TeamProject, -1));
            Assert.AreEqual(MZIds.PrivBob, s.ZoneOf(MZIds.BobRubric).id);
            Assert.AreEqual(MoveResult.NotOwner, s.TryMove(MZIds.Alice, MZIds.PlanWindow, MZIds.TeamProject, -1));
            Assert.AreEqual(0, events.Count);
        }

        [Test]
        public void Move_NeverIntoAnotherPersonsPrivateZone()
        {
            Assert.AreEqual(MoveResult.ForeignPrivateZone, s.TryMove(MZIds.Bob, MZIds.BobRubric, MZIds.PrivAlice, -1));
            s.TryMove(MZIds.Bob, MZIds.BobRubric, MZIds.TeamProject, -1);
            Assert.AreEqual(MoveResult.ForeignPrivateZone, s.TryMove(MZIds.Bob, MZIds.BobRubric, MZIds.PrivCarol, -1));
            Assert.AreEqual(MZIds.TeamProject, s.ZoneOf(MZIds.BobRubric).id);
        }

        [Test]
        public void Move_NotIntoAPairZoneYouAreNotIn_NorThePlanZone()
        {
            Assert.AreEqual(MoveResult.CannotSeeZone, s.TryMove(MZIds.Alice, MZIds.AliceSlides, MZIds.PairBC, -1));
            Assert.AreEqual(MoveResult.PlanZone, s.TryMove(MZIds.Alice, MZIds.AliceSlides, MZIds.PlanZone, -1));
            Assert.AreEqual(MoveResult.NoSuchZone, s.TryMove(MZIds.Alice, MZIds.AliceSlides, "nowhere", -1));
            Assert.AreEqual(MoveResult.NoSuchApp, s.TryMove(MZIds.Alice, "nothing", MZIds.TeamProject, -1));
        }

        [Test]
        public void Move_PicksNextFreeCell_AndReportsFullOrTakenCells()
        {
            Assert.AreEqual(MoveResult.Ok, s.TryMove(MZIds.Bob, MZIds.BobRubric, MZIds.TeamProject, -1));
            Assert.AreEqual(0, s.CellOf(MZIds.BobRubric));
            Assert.AreEqual(MoveResult.CellTaken, s.TryMove(MZIds.Carol, MZIds.CarolOutline, MZIds.TeamProject, 0));
            Assert.AreEqual(MoveResult.Ok, s.TryMove(MZIds.Carol, MZIds.CarolOutline, MZIds.TeamProject, 3));
            Assert.AreEqual(3, s.CellOf(MZIds.CarolOutline));
            Assert.AreEqual(MoveResult.Ok, s.TryMove(MZIds.Bob, MZIds.BobDemo, MZIds.TeamProject, -1));
            Assert.AreEqual(1, s.CellOf(MZIds.BobDemo));
            Assert.AreEqual(MoveResult.Ok, s.TryMove(MZIds.Bob, MZIds.BobForm, MZIds.TeamProject, -1));
            Assert.AreEqual(MoveResult.ZoneFull, s.TryMove(MZIds.Alice, MZIds.AliceSlides, MZIds.TeamProject, -1));
            Assert.AreEqual(MoveResult.BadCell, s.TryMove(MZIds.Alice, MZIds.AliceSlides, MZIds.TeamProject, 7));
            Assert.AreEqual(MoveResult.NoChange, s.TryMove(MZIds.Bob, MZIds.BobForm, MZIds.TeamProject, -1));
            Assert.AreEqual("Project, cell 4", s.PlaceLabel(MZIds.CarolOutline));
        }

        [Test]
        public void Move_DroppingOnYourOwnAppInTheSameZoneSwaps()
        {
            Assert.AreEqual(MoveResult.Ok, s.TryMove(MZIds.Bob, MZIds.BobDemo, MZIds.PrivBob, 3));
            Assert.AreEqual(3, s.CellOf(MZIds.BobDemo));
            Assert.AreEqual(0, s.CellOf(MZIds.BobRubric));
            Assert.AreEqual(MZEventKind.AppMoved, events[events.Count - 1].kind);
        }

        [Test]
        public void Move_RaisesShareAndUnshareEvents()
        {
            int changed = 0;
            s.Changed += () => changed++;

            Assert.AreEqual(MoveResult.Ok, s.TryMove(MZIds.Carol, MZIds.CarolOutline, MZIds.TeamProject, 1));
            var e = events[events.Count - 1];
            Assert.AreEqual(MZEventKind.AppShared, e.kind);
            Assert.AreEqual(MZIds.Carol, e.actorId);
            Assert.AreEqual(MZIds.CarolOutline, e.appId);
            Assert.AreEqual(MZIds.TeamProject, e.zoneId);
            Assert.AreEqual(MZIds.PrivCarol, e.fromZoneId);
            Assert.AreEqual(1, e.cell);
            Assert.AreEqual(1, changed);
            Assert.AreEqual("Carol shared Talk outline into the Project team zone, cell 2", s.Log.entries[s.Log.entries.Count - 1].text);

            Assert.AreEqual(MoveResult.Ok, s.TryMove(MZIds.Carol, MZIds.CarolOutline, MZIds.PrivCarol, -1));
            e = events[events.Count - 1];
            Assert.AreEqual(MZEventKind.AppUnshared, e.kind);
            Assert.AreEqual(MZIds.PrivCarol, e.zoneId);
            Assert.AreEqual(MZIds.TeamProject, e.fromZoneId);
            Assert.IsFalse(s.IsPublic(s.App(MZIds.CarolOutline)));
            Assert.AreEqual(2, changed);

            // Moves inside a private zone are not public and are not logged.
            int logCount = s.Log.entries.Count;
            s.TryMove(MZIds.Carol, MZIds.CarolScript, MZIds.PrivCarol, 0);
            Assert.AreEqual(logCount, s.Log.entries.Count);
        }

        [Test]
        public void Log_PairZoneEntriesAreHiddenFromOutsiders()
        {
            s.TryMove(MZIds.Carol, MZIds.CarolTa, MZIds.PairBC, -1);
            var last = s.Log.entries[s.Log.entries.Count - 1];
            Assert.IsTrue(last.VisibleTo(MZIds.Bob));
            Assert.IsFalse(last.VisibleTo(MZIds.Alice));
            foreach (var entry in s.Log.VisibleTo(MZIds.Alice, 10)) StringAssert.DoesNotContain("Email from the TA", entry.text);
        }

        [Test]
        public void SetFact_IsOwnerOnlyAndUpdatesTheDisplayLine()
        {
            Assert.IsFalse(s.SetFact(MZIds.BobDemo, MZIds.TalkMinutes, 10f, "x", MZIds.Alice));
            Assert.IsTrue(s.SetFact(MZIds.BobDemo, MZIds.TalkMinutes, 10f, "Talk: 10 minutes", MZIds.Bob));
            var app = s.App(MZIds.BobDemo);
            Assert.AreEqual(10f, app.Fact(MZIds.TalkMinutes).number);
            Assert.AreEqual("Talk: 10 minutes", app.LineFor(MZIds.TalkMinutes).text);
            Assert.AreEqual(MZEventKind.AppChanged, events[events.Count - 1].kind);
            Assert.AreEqual(MZIds.TalkMinutes, events[events.Count - 1].topicKey);
        }

        [Test]
        public void Wording_PhrasesEachWindowsValue()
        {
            Assert.AreEqual("We have 15 minutes, so 5 minutes each.", MZWording.Phrase(s.App(MZIds.CarolScript), MZIds.TalkMinutes, 15f, ""));
            Assert.AreEqual(s.App(MZIds.CarolScript).Fact(MZIds.TalkMinutes).text, MZWording.Phrase(s.App(MZIds.CarolScript), MZIds.TalkMinutes, 15f, ""),
                "the phrase for 15 matches the seed line");
            Assert.AreEqual("We have 10 minutes, so about 3 minutes each.", MZWording.Phrase(s.App(MZIds.CarolScript), MZIds.TalkMinutes, 10f, ""));
            Assert.AreEqual("Talk: 10 minutes", MZWording.Phrase(s.App(MZIds.CarolOutline), MZIds.TalkMinutes, 10f, ""));
            Assert.AreEqual("Talk: 10 minutes", MZWording.Phrase(s.App(MZIds.BobDemo), MZIds.TalkMinutes, 10f, ""));
            Assert.AreEqual("No talk length yet", MZWording.Phrase(s.App(MZIds.BobDemo), MZIds.TalkMinutes, float.PositiveInfinity, ""));
            Assert.AreEqual("No talk length yet", MZWording.DefaultPhrase(MZIds.TalkMinutes, float.PositiveInfinity, ""));
            Assert.AreEqual("26 students answered our survey", MZWording.Phrase(s.App(MZIds.CarolOutline), MZIds.SurveyResponses, 26f, ""));
            Assert.AreEqual("12 slides", MZWording.Phrase(s.App(MZIds.AliceSlides), MZIds.SlideCount, 12f, ""));
            Assert.AreEqual("talk length", MZWording.TopicLabel(MZIds.TalkMinutes));
            Assert.AreEqual("survey answers", MZWording.TopicLabel(MZIds.SurveyResponses));
            Assert.AreEqual("slide count", MZWording.TopicLabel(MZIds.SlideCount));
            Assert.AreEqual("TA notes", MZWording.TopicLabel(MZIds.TaNotes));
            Assert.AreEqual("group size", MZWording.TopicLabel(MZIds.GroupSize));
            CollectionAssert.AreEqual(new[] { "Room", "Date", "Start time" }, s.App(MZIds.BobForm).lines.FindAll(l => s.App(MZIds.BobForm).HasField(l.factKey)).ConvertAll(l => l.text));
        }

        [Test]
        public void AddField_AddsAFieldLineToATemplate()
        {
            Assert.IsFalse(s.AddField(MZIds.BobForm, MZIds.GroupSize, MZIds.Carol));
            Assert.IsTrue(s.AddField(MZIds.BobForm, MZIds.GroupSize, MZIds.Bob));
            Assert.IsTrue(s.App(MZIds.BobForm).HasField(MZIds.GroupSize));
            Assert.AreEqual("Group size", s.App(MZIds.BobForm).LineFor(MZIds.GroupSize).text);
            Assert.IsFalse(s.AddField(MZIds.BobDemo, MZIds.GroupSize, MZIds.Bob), "only templates have fields");
        }

        [Test]
        public void Comparison_ViewIsRemovedWhenTheViewedAppBecomesPrivate()
        {
            s.TryMove(MZIds.Carol, MZIds.CarolOutline, MZIds.TeamProject, -1);
            var zone = s.OpenComparison(MZIds.TalkMinutes, MZIds.Bob, s.App(MZIds.BobDemo), s.App(MZIds.CarolOutline));
            Assert.AreEqual(MZIds.ViewOf(MZIds.CarolOutline), zone.cells[1]);
            Assert.AreEqual(MZIds.TeamProject, s.ZoneOf(MZIds.CarolOutline).id, "the original stays where it is");
            s.TryMove(MZIds.Carol, MZIds.CarolOutline, MZIds.PrivCarol, -1);
            Assert.AreEqual("", zone.cells[1]);
        }

        [Test]
        public void Plan_ConfirmationsAndProgressCheckCountPublicContent()
        {
            Assert.IsTrue(s.ConfirmPlan(MZIds.Alice));
            Assert.IsFalse(s.ConfirmPlan(MZIds.Alice));
            Assert.IsFalse(s.Plan.planConfirmed);
            s.ConfirmPlan(MZIds.Bob);
            s.ConfirmPlan(MZIds.Carol);
            Assert.IsTrue(s.Plan.planConfirmed);
            Assert.IsTrue(events[events.Count - 1].complete);

            s.SetPlanItemStatus(s.Plan.items[1].id, MZStepStatus.Done, MZIds.Bob);
            Assert.AreEqual(
                "Plan items done: 1 of 4\nPlan items with no owner: 3\nDecision steps with no owner: 0\nDecisions waiting for confirmation: 0\n"
                + "Open issues: 1 (a plan line no one has accepted)\nIs anything missing from this list?",
                s.ProgressCheckText());
            s.AcceptPlanItem(s.Plan.items[4].id, MZIds.Carol);
            StringAssert.Contains("\nOpen issues: 0\n", s.ProgressCheckText());
            StringAssert.StartsWith("Plan items done: 1 of 5\n", s.ProgressCheckText());
        }

        [Test]
        public void StoryTime_MovesForwardOnly()
        {
            s.AdvanceStoryTime(6);
            Assert.AreEqual("10:06", s.StoryTime);
            s.AdvanceStoryTime(3);
            Assert.AreEqual("10:06", s.StoryTime);
            s.AdvanceStoryTime(50);
            Assert.AreEqual("10:50", s.StoryTime);
            Assert.AreEqual(1f, s.StoryProgress);
        }
    }
}
