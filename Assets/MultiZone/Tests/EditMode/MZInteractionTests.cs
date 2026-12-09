using NUnit.Framework;

namespace MultiZone.Tests
{
    /// <summary>The model calls behind the interactive views: CheckMove for drag highlights, plan buttons, and the HUD's Say lines.</summary>
    public class MZInteractionTests
    {
        MZTeamState s;
        MZMediator m;

        [SetUp]
        public void SetUp()
        {
            s = MZTeamState.CreateGroupProject();
            m = new MZMediator(s);
        }

        [TearDown]
        public void TearDown() => m.Detach();

        [Test]
        public void CheckMove_AgreesWithTryMove_AndChangesNothing()
        {
            var cases = new (string actor, string app, string zone, int cell)[]
            {
                (MZIds.Bob, MZIds.BobRubric, MZIds.TeamProject, 0),          // share into an empty cell
                (MZIds.Alice, MZIds.BobRubric, MZIds.TeamProject, 1),        // not the owner
                (MZIds.Bob, MZIds.BobRubric, MZIds.PrivAlice, 1),         // another person's private zone
                (MZIds.Bob, MZIds.BobRubric, MZIds.PlanZone, 0),          // the plan area
                (MZIds.Alice, MZIds.AliceEmail, MZIds.PairBC, 0),       // a pair zone Alice is not in
                (MZIds.Bob, MZIds.BobDemo, MZIds.PrivBob, 0),       // its own cell
                (MZIds.Bob, MZIds.BobDemo, MZIds.PrivBob, 3),       // swap with Bob's own window
                (MZIds.Bob, MZIds.BobDemo, MZIds.PrivBob, 9),       // no such cell
                (MZIds.Bob, MZIds.BobDemo, MZIds.TeamProject, -1),     // next free cell
            };
            foreach (var c in cases)
            {
                var fresh = MZTeamState.CreateGroupProject();
                string before = fresh.ToJson();
                var checkedResult = fresh.CheckMove(c.actor, c.app, c.zone, c.cell);
                Assert.AreEqual(before, fresh.ToJson(), "CheckMove changed the state for " + c);
                Assert.AreEqual(fresh.TryMove(c.actor, c.app, c.zone, c.cell), checkedResult, "CheckMove and TryMove disagree for " + c);
            }
        }

        [Test]
        public void CheckMove_ReportsTakenCellInAnotherZone()
        {
            Assert.AreEqual(MoveResult.Ok, s.TryMove(MZIds.Bob, MZIds.BobRubric, MZIds.TeamProject, 0));
            Assert.AreEqual(MoveResult.CellTaken, s.CheckMove(MZIds.Carol, MZIds.CarolOutline, MZIds.TeamProject, 0));
            Assert.AreEqual(MoveResult.Ok, s.CheckMove(MZIds.Carol, MZIds.CarolOutline, MZIds.TeamProject, 1));
        }

        [Test]
        public void PressPlan_ConfirmAcceptMineStartDone()
        {
            Assert.IsFalse(m.PressPlan(s.Plan.items[1].id, MZButtons.Mine, MZIds.Bob), "no one takes a plan line before the plan is confirmed");
            Assert.AreEqual("", s.Plan.items[1].owner);
            Assert.IsTrue(m.PressPlan("", MZButtons.ConfirmPlan, MZIds.Bob));
            Assert.IsFalse(m.PressPlan("", MZButtons.ConfirmPlan, MZIds.Bob), "a second confirmation by the same person does nothing");
            Assert.IsFalse(s.Plan.planConfirmed);
            Assert.IsTrue(m.PressPlan("", MZButtons.ConfirmPlan, MZIds.Alice));
            Assert.IsTrue(m.PressPlan("", MZButtons.ConfirmPlan, MZIds.Carol));
            Assert.IsTrue(s.Plan.planConfirmed);

            var gray = s.Plan.items.Find(i => !i.accepted);
            Assert.IsFalse(m.PressPlan(gray.id, MZButtons.Mine, MZIds.Bob), "a gray line must be accepted before anyone takes it");
            Assert.IsTrue(m.PressPlan(gray.id, MZButtons.Accept, MZIds.Bob));
            Assert.IsTrue(gray.accepted);

            var item = s.Plan.items[0];
            Assert.IsTrue(m.PressPlan(item.id, MZButtons.Mine, MZIds.Carol));
            Assert.AreEqual(MZIds.Carol, item.owner);
            Assert.IsFalse(m.PressPlan(item.id, MZButtons.Mine, MZIds.Bob), "a line has one owner");
            Assert.IsFalse(m.PressPlan(item.id, MZButtons.Start, MZIds.Bob), "only the owner moves a line along");
            Assert.IsTrue(m.PressPlan(item.id, MZButtons.Start, MZIds.Carol));
            Assert.AreEqual(MZStepStatus.Doing, item.status);
            Assert.IsTrue(m.PressPlan(item.id, MZButtons.Done, MZIds.Carol));
            Assert.AreEqual(MZStepStatus.Done, item.status);
            Assert.IsFalse(m.PressPlan(item.id, MZButtons.Done, MZIds.Carol));
            StringAssert.StartsWith("Plan items done: 1 of 5\nPlan items with no owner: 4\n", s.ProgressCheckText());
        }

        [Test]
        public void PresetLines_BobsLineReachesOnlyCarol_AndStep9DoesNotRepeatIt()
        {
            foreach (var id in MZIds.UserIds)
            {
                Assert.IsTrue(MZScenario.PresetLine(id, out string text, out _), id);
                Assert.IsFalse(string.IsNullOrEmpty(text), id);
            }
            Assert.IsTrue(MZScenario.PresetLine(MZIds.Bob, out string line, out string tag));
            Assert.AreEqual(MZScenario.BobNeedLine, line);
            Assert.AreEqual(MZIds.NeedTag(MZIds.TaNotes), tag);

            s.Say(MZIds.Bob, line, tag);
            var card = MZTestUtil.Find(s, MZIds.Carol, MZIds.CarolTa, MZIds.TaNotes);
            Assert.IsNotNull(card);
            Assert.AreEqual(MZCardKind.Share, card.kind);
            Assert.AreEqual(0, s.CardsFor(MZIds.Bob).Count);
            Assert.AreEqual(0, s.CardsFor(MZIds.Alice).Count);
            Assert.IsNull(MZTestUtil.FindLeak(s, card));

            MZScenario.RunThrough(10, s, m);
            int bobLines = 0;
            foreach (var t in s.Log.transcript) if (t.userId == MZIds.Bob && t.text == line) bobLines++;
            Assert.AreEqual(1, bobLines, "step 9 skips the line Bob already said");
            Assert.AreEqual(MZIds.PairBC, s.ZoneOf(MZIds.CarolTa).id);
        }
    }
}
