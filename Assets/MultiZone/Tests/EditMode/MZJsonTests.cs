using NUnit.Framework;

namespace MultiZone.Tests
{
    /// <summary>The team state survives a JSON round trip, so a sync server can take its place later.</summary>
    public class MZJsonTests
    {
        [Test]
        public void Json_RoundTripOfTheSeedState()
        {
            var s = MZTeamState.CreateGroupProject();
            // The seed has no infinity, so set one to keep the "inf" encoding covered.
            Assert.IsTrue(s.SetFact(MZIds.BobDemo, MZIds.TalkMinutes, float.PositiveInfinity, "No talk length yet", MZIds.Bob));
            string json = s.ToJson();
            StringAssert.Contains("\"inf\"", json);
            var t = MZTeamState.FromJson(json);
            Assert.AreEqual(json, t.ToJson());
            Assert.AreEqual(s.Users.Count, t.Users.Count);
            Assert.AreEqual(s.Apps.Count, t.Apps.Count);
            Assert.AreEqual(s.Zones.Count, t.Zones.Count);
            Assert.IsTrue(float.IsPositiveInfinity(t.App(MZIds.BobDemo).Fact(MZIds.TalkMinutes).number), "infinity survives");
            Assert.AreEqual("No talk length yet", t.App(MZIds.BobDemo).LineFor(MZIds.TalkMinutes).text);
            Assert.AreEqual(12f, t.App(MZIds.BobRubric).Fact(MZIds.SlideCount).number);
            Assert.AreEqual(MZFactKind.Limit, t.App(MZIds.BobRubric).Fact(MZIds.SlideCount).kind);
            Assert.AreEqual(s.User(MZIds.Alice).color, t.User(MZIds.Alice).color);
            Assert.AreEqual("", t.Zone(MZIds.TeamProject).cells[0]);
            Assert.AreEqual(MZTemplate.T1x2, t.Zone(MZIds.PairBC).template);
            Assert.AreEqual(s.Plan.items.Count, t.Plan.items.Count);
        }

        [Test]
        public void Json_RoundTripMidStoryKeepsViewsCardsAndDecisions()
        {
            var s = MZTeamState.CreateGroupProject();
            var m = new MZMediator(s);
            MZScenario.RunThrough(6, s, m);
            string json = s.ToJson(true);
            var t = MZTeamState.FromJson(json);
            Assert.AreEqual(s.ToJson(), t.ToJson());

            var cmp = t.ComparisonFor(MZIds.TalkMinutes);
            Assert.IsNotNull(cmp);
            Assert.AreEqual(MZIds.ViewOf(MZIds.CarolOutline), cmp.cells[1]);
            Assert.IsTrue(cmp.settled);
            Assert.AreEqual(s.Cards.Count, t.Cards.Count);
            Assert.AreEqual(s.Cards[0].text, t.Cards[0].text);
            Assert.AreEqual(s.Cards[0].buttons.Count, t.Cards[0].buttons.Count);
            var d = t.Plan.DecisionFor(MZIds.TalkMinutes);
            Assert.AreEqual(10f, d.value);
            Assert.AreEqual("Each talk is now 10 minutes", d.text);
            Assert.AreEqual(3, d.confirmedBy.Count);
            Assert.AreEqual(s.Log.entries.Count, t.Log.entries.Count);
            m.Detach();
        }

        [Test]
        public void Json_LoadedStateContinuesTheStory()
        {
            var s = MZTeamState.CreateGroupProject();
            var m = new MZMediator(s);
            MZScenario.RunThrough(4, s, m);
            m.Detach();

            var t = MZTeamState.FromJson(s.ToJson());
            var mt = new MZMediator(t);
            for (int i = 5; i < MZScenario.StepCount; i++) MZScenario.RunStep(i, t, mt);
            MZTestUtil.AssertEndState(t);

            var full = MZTeamState.CreateGroupProject();
            var mf = new MZMediator(full);
            MZScenario.RunThrough(MZScenario.StepCount - 1, full, mf);
            Assert.AreEqual(full.ToJson(), t.ToJson(), "a loaded state behaves like the original");
            mt.Detach();
            mf.Detach();
        }
    }
}
