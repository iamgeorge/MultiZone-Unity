using System.Collections.Generic;
using NUnit.Framework;

namespace MultiZone.Tests
{
    /// <summary>
    /// The model side of MultiZone Part 2 on the spatial system (MZSimpleScenario.BuildSpaceStorySeed and the share
    /// steps that MZSpaceStory runs): what Alice sees before and after Bob and Carol share, and the agent's line.
    /// </summary>
    public class MZSpaceStoryModelTests
    {
        MZTeamState s;
        MZMediator mediator;
        readonly List<MZCard> sent = new List<MZCard>();

        [SetUp]
        public void SetUp()
        {
            s = new MZTeamState(MZSimpleScenario.BuildSpaceStorySeed());
            mediator = new MZMediator(s) { Style = MZMediatorStyle.Simple };
            sent.Clear();
            mediator.CardSent += c => sent.Add(c);
        }

        [TearDown]
        public void TearDown() => mediator.Detach();

        MZZone Share(string owner, string title, string[] members, params string[] apps)
        {
            var z = s.CreateZone(owner, title);
            for (int i = 0; i < apps.Length; i++) Assert.AreEqual(MoveResult.Ok, s.TryMove(owner, apps[i], z.id, i), apps[i]);
            Assert.AreEqual(MZZoneEdit.Ok, s.SetZoneMembers(owner, z.id, members));
            return z;
        }

        [Test]
        public void AliceStartsWithHerDeskOnly()
        {
            var desk = s.Zone(MZSimpleScenario.StoryDesk);
            Assert.IsNotNull(desk);
            Assert.AreEqual(MZIds.Alice, s.ControllerOf(desk));
            CollectionAssert.AreEqual(new[] { "app_mail", "app_slides", "app_calendar", "app_docs" }, desk.cells);
            Assert.AreEqual(1, CountVisibleZones(MZIds.Alice), "Alice sees only her desk at the start");
            foreach (var id in new[] { MZIds.BobCode, MZIds.BobGithub, MZIds.BobScreens, MZIds.CarolOutline, MZIds.CarolSheet, MZIds.CarolChat })
                Assert.IsFalse(s.CanView(MZIds.Alice, s.App(id)), id + " is not Alice's to see yet");
            Assert.IsNotNull(s.App("app_mail").Fact(MZIds.TalkMinutes), "Alice's email carries the talk length");
        }

        [Test]
        public void SharesReachAlice_AndTheAgentTellsHerAboutTheTalkLength()
        {
            var code = Share(MZIds.Bob, "Code review", new[] { MZIds.Bob, MZIds.Alice }, MZIds.BobCode, MZIds.BobGithub, MZIds.BobScreens);
            Assert.IsTrue(s.CanSee(MZIds.Alice, code));
            Assert.IsTrue(s.CanView(MZIds.Alice, s.App(MZIds.BobCode)));
            Assert.IsFalse(s.CanSee(MZIds.Carol, code), "Bob shared only with Alice");
            Assert.AreEqual(0, sent.Count, "Bob's windows give the agent nothing to say");

            var prep = Share(MZIds.Carol, "Talk prep", new[] { MZIds.Carol, MZIds.Alice, MZIds.Bob }, MZIds.CarolOutline, MZIds.CarolSheet, MZIds.CarolChat);
            Assert.IsTrue(s.CanSee(MZIds.Alice, prep));
            var mine = sent.FindAll(c => c.recipient == MZIds.Alice);
            Assert.AreEqual(1, mine.Count, "Alice gets one line about the talk length");
            StringAssert.Contains("15", mine[0].text);
            StringAssert.Contains("10", mine[0].text);
            StringAssert.DoesNotContain("Carol", mine[0].text, "a line names documents, never people");
            Assert.IsFalse(sent.Exists(c => c.recipient != MZIds.Alice), "nobody else has a private talk length here");

            // Her first button shares the email into the zone with the outline.
            var button = mine[0].buttons[0];
            Assert.IsTrue(mediator.Press(mine[0].id, button.Action, MZIds.Alice), "the share button works");
            Assert.AreEqual(prep.id, s.ZoneOf("app_mail")?.id, "the email went into Talk prep");
            Assert.IsTrue(s.CanView(MZIds.Bob, s.App("app_mail")), "Bob can see the email now");
        }

        [Test]
        public void AliceSharesHerSlidesIntoBobsZone()
        {
            var code = Share(MZIds.Bob, "Code review", new[] { MZIds.Bob, MZIds.Alice }, MZIds.BobCode, MZIds.BobGithub, MZIds.BobScreens);
            Assert.AreEqual(MoveResult.Ok, s.TryMove(MZIds.Alice, "app_slides", code.id, -1), "Alice may drop her own window into Bob's zone");
            Assert.AreEqual(code.id, s.ZoneOf("app_slides")?.id);
            Assert.IsTrue(s.CanView(MZIds.Bob, s.App("app_slides")));
            Assert.IsFalse(s.CanView(MZIds.Carol, s.App("app_slides")), "Carol is not in Bob's zone");
            Assert.AreEqual(MoveResult.NotOwner, s.TryMove(MZIds.Alice, MZIds.BobCode, MZSimpleScenario.StoryDesk, -1), "Alice cannot move Bob's window");
        }

        int CountVisibleZones(string user)
        {
            int n = 0;
            foreach (var z in s.Zones) if (s.CanSee(user, z)) n++;
            return n;
        }
    }
}
