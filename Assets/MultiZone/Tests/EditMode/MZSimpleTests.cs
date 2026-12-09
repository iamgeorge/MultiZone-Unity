using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace MultiZone.Tests
{
    /// <summary>
    /// The simple demo's model: the seed, who sees which
    /// zone, the zone titles and share choices, the guided run, the two lines word for word, the privacy rule for
    /// every open line, values that may be copied, the two templates, "Not now", lines that close, replays, and JSON.
    /// </summary>
    public class MZSimpleTests
    {
        const string AliceLine = "The shared talk outline says 15 minutes. Your email says 10. Share your email?";
        const string BobFirstLine = "The shared talk outline says 15 minutes. Your demo plan says 20. Share your demo plan?";
        const string BobLine = "The shared talk outline now says 10 minutes. Your demo plan still says 20.";

        static MZStory NewStory() => new MZStory(MZSimpleScenario.Script);

        /// <summary>A story that has finished the first n guided steps and stands on the next one.</summary>
        static MZStory After(int doneSteps)
        {
            var story = NewStory();
            story.GoTo(doneSteps);
            return story;
        }

        static MZCard OpenLine(MZTeamState s, string recipient)
        {
            foreach (var c in s.CardsFor(recipient, true)) return c;
            return null;
        }

        static float Value(MZTeamState s, string appId) => s.App(appId).facts[0].number;

        /// <summary>Every state of the guided run: each step as it starts, and each step after its actions are done.</summary>
        static IEnumerable<(string label, MZTeamState state)> GuidedStates()
        {
            for (int i = 0; i < MZSimpleScenario.Steps.Count; i++)
            {
                var story = After(i);
                yield return ("start of step " + (i + 1), story.State);
                story.CompleteCurrent();
                yield return ("end of step " + (i + 1), story.State);
            }
        }

        // ------------------------------------------------------------------ 1. the seed

        [Test]
        public void Seed_HasThreeUsersSixAppsSevenZones_AndEveryWindowStartsPrivate()
        {
            var s = MZTeamState.CreateSimple();
            CollectionAssert.AreEqual(new[] { MZIds.Alice, MZIds.Bob, MZIds.Carol }, s.Users.Select(u => u.id).ToArray());
            CollectionAssert.AreEqual(new[] { MZIds.CarolOutline, MZIds.BobDemo, MZIds.AliceEmail, MZIds.AliceSlides, MZIds.BobScreens, MZIds.CarolReport },
                s.Apps.Take(6).Select(a => a.id).ToArray(), "the six windows with a value come first, in the order rule 1 loops over them");
            Assert.AreEqual(13, s.Apps.Count, "thirteen work apps");
            CollectionAssert.AreEquivalent(new[] { MZIds.PrivAlice, MZIds.PrivBob, MZIds.PrivCarol, MZIds.TeamProject, MZIds.PairAB, MZIds.PairAC, MZIds.PairBC },
                s.Zones.Select(z => z.id).ToArray());
            foreach (var app in s.Apps)
            {
                if (app.id == MZIds.CourseSite) continue;
                Assert.AreEqual(s.PrivateZoneOf(app.owner), s.ZoneOf(app.id), app.id + " starts in its owner's private zone");
                Assert.IsFalse(string.IsNullOrEmpty(app.shot), app.id + " shows a screenshot");
            }
            Assert.AreEqual(MZIds.TeamProject, s.ZoneOf(MZIds.CourseSite).id, "the course site starts in the team zone");

            Assert.AreEqual(new[] { MZIds.AliceEmail, MZIds.AliceSlides, MZIds.AliceFigma, MZIds.AliceCalendar }, s.Zone(MZIds.PrivAlice).cells.ToArray());
            Assert.AreEqual(new[] { MZIds.BobDemo, MZIds.BobScreens, MZIds.BobCode, MZIds.BobGithub }, s.Zone(MZIds.PrivBob).cells.ToArray());
            Assert.AreEqual(new[] { MZIds.CarolOutline, MZIds.CarolReport, MZIds.CarolChat, MZIds.CarolSheet }, s.Zone(MZIds.PrivCarol).cells.ToArray());
            Assert.AreEqual(MZTemplate.T2x2, s.Zone(MZIds.PrivAlice).template);
            Assert.AreEqual(MZTemplate.TTop1Bottom2, s.Zone(MZIds.TeamProject).template);
            Assert.AreEqual("Team 4", s.Zone(MZIds.TeamProject).title);
            Assert.AreEqual(MZIds.Carol, s.ControllerOf(s.Zone(MZIds.TeamProject)));
            Assert.AreEqual(MZIds.Alice, s.ControllerOf(s.Zone(MZIds.PrivAlice)));
            foreach (var id in new[] { MZIds.PairAB, MZIds.PairAC, MZIds.PairBC })
            {
                Assert.AreEqual(MZTemplate.T1x1, s.Zone(id).template, id);
                Assert.AreEqual(2, s.Zone(id).members.Count, id);
            }

            Assert.AreEqual(15f, Value(s, MZIds.CarolOutline));
            Assert.AreEqual(20f, Value(s, MZIds.BobDemo));
            Assert.AreEqual(10f, Value(s, MZIds.AliceEmail));
            Assert.AreEqual("15 min", s.App(MZIds.CarolOutline).facts[0].text);
            Assert.AreEqual("12 slides", s.App(MZIds.AliceSlides).facts[0].text);
            Assert.AreEqual("3 screens", s.App(MZIds.BobScreens).facts[0].text);
            Assert.AreEqual("4 pages", s.App(MZIds.CarolReport).facts[0].text);
            Assert.AreEqual(MZAppRole.Source, s.App(MZIds.AliceEmail).role);
            Assert.AreEqual("talk outline", s.App(MZIds.CarolOutline).ShortLabel);
            Assert.AreEqual("email", s.App(MZIds.AliceEmail).ShortLabel);
            Assert.AreEqual("Talk length", s.App(MZIds.BobDemo).valueLabel);
            Assert.AreEqual("", s.App(MZIds.CarolReport).valueLabel);

            Assert.AreEqual(0, s.Plan.items.Count, "no plan");
            Assert.AreEqual(0, s.Plan.decisions.Count, "no decisions");
            Assert.AreEqual(0, s.Log.transcript.Count, "no spoken lines");
            Assert.AreEqual(0, s.StoryMinute, "no story time");
            Assert.AreEqual(0, s.Cards.Count);
        }

        // ------------------------------------------------------------------ 2. and 3. zones from each viewer's side

        [Test]
        public void EachViewerSeesExactlyFourZones()
        {
            var s = MZTeamState.CreateSimple();
            foreach (var viewer in MZIds.UserIds)
            {
                var seen = s.Zones.Where(z => s.CanSee(viewer, z)).Select(z => z.id).ToList();
                Assert.AreEqual(4, seen.Count, viewer + " sees " + string.Join(", ", seen));
                Assert.Contains(MZIds.PrivateZoneOf(viewer), seen);
                Assert.Contains(MZIds.TeamProject, seen);
                foreach (var other in MZIds.UserIds.Where(u => u != viewer))
                {
                    Assert.IsFalse(seen.Contains(MZIds.PrivateZoneOf(other)), viewer + " sees " + other + "'s private zone");
                    Assert.Contains(s.PairZoneOf(viewer, other).id, seen);
                }
                var outside = MZIds.UserIds.Where(u => u != viewer).ToArray();
                Assert.IsFalse(seen.Contains(s.PairZoneOf(outside[0], outside[1]).id), viewer + " sees the pair zone of " + outside[0] + " and " + outside[1]);
            }
        }

        [Test]
        public void ZoneTitleFor_IsWrittenFromTheViewersSide()
        {
            var s = MZTeamState.CreateSimple();
            var expected = new Dictionary<string, string[]>
            {
                { MZIds.Alice, new[] { "You and Bob", "You and Carol" } },
                { MZIds.Bob, new[] { "You and Alice", "You and Carol" } },
                { MZIds.Carol, new[] { "You and Alice", "You and Bob" } },
            };
            foreach (var viewer in MZIds.UserIds)
            {
                Assert.AreEqual("Only you", s.ZoneTitleFor(viewer, s.PrivateZoneOf(viewer)));
                Assert.AreEqual("Everyone", s.ZoneTitleFor(viewer, s.Zone(MZIds.TeamProject)));
                var pairs = s.PairZonesFor(viewer);
                CollectionAssert.AreEqual(expected[viewer], pairs.Select(z => s.ZoneTitleFor(viewer, z)).ToArray(),
                    viewer + "'s pair zones, in alphabetical order of the teammate");
            }
        }

        // ------------------------------------------------------------------ 4. "Share with"

        [Test]
        public void ShareChoices_AreNarrowToWide_AndMoveLikeADrag()
        {
            var s = MZTeamState.CreateSimple();
            CollectionAssert.AreEqual(new[] { "Only you", "Design review", "Writing", "Team 4" }, s.ShareChoices(MZIds.Alice).Select(c => c.label).ToArray());
            CollectionAssert.AreEqual(new[] { "Only you", "Design review", "Demo prep", "Team 4" }, s.ShareChoices(MZIds.Bob).Select(c => c.label).ToArray());
            CollectionAssert.AreEqual(new[] { "Only you", "Writing", "Demo prep", "Team 4" }, s.ShareChoices(MZIds.Carol).Select(c => c.label).ToArray());
            CollectionAssert.AreEqual(new[] { MZIds.PrivCarol, MZIds.PairAC, MZIds.PairBC, MZIds.TeamProject }, s.ShareChoices(MZIds.Carol).Select(c => c.zoneId).ToArray());

            foreach (var choice in s.ShareChoices(MZIds.Carol))
            {
                if (choice.kind == MZZoneKind.Private) continue;
                // The picker: the first free cell of the choice's zone.
                var picked = MZTeamState.CreateSimple();
                Assert.AreEqual(MoveResult.Ok, picked.TryMove(MZIds.Carol, MZIds.CarolReport, choice.zoneId, -1), choice.label);
                // A drag: a drop on the first free cell of the same zone (or on its first cell when it is the report's own zone).
                var dragged = MZTeamState.CreateSimple();
                var target = dragged.Zone(choice.zoneId);
                int cell = target.IndexOf(MZIds.CarolReport) >= 0 ? 0 : target.FirstEmptyCell();
                Assert.AreEqual(MoveResult.Ok, dragged.TryMove(MZIds.Carol, MZIds.CarolReport, choice.zoneId, cell), choice.label);
                Assert.AreEqual(dragged.ZoneOf(MZIds.CarolReport).id, picked.ZoneOf(MZIds.CarolReport).id, choice.label);
                Assert.AreEqual(choice.zoneId, picked.ZoneOf(MZIds.CarolReport).id, choice.label);
                CollectionAssert.AreEqual(dragged.AudienceOf(dragged.ZoneOf(MZIds.CarolReport)), picked.AudienceOf(picked.ZoneOf(MZIds.CarolReport)));
            }
            Assert.AreEqual(MoveResult.Ok, s.TryMove(MZIds.Carol, MZIds.CarolReport, MZIds.PairAC, -1));
            Assert.AreEqual(MoveResult.Ok, s.TryMove(MZIds.Carol, MZIds.CarolReport, MZIds.PrivCarol, -1), "\"Only you\" takes the window back");
            Assert.AreEqual(MZIds.PrivCarol, s.ZoneOf(MZIds.CarolReport).id);

            Assert.AreEqual(MoveResult.NotOwner, s.TryMove(MZIds.Carol, MZIds.AliceEmail, MZIds.PairAC, -1), "a choice on a teammate's window is refused");
            Assert.AreEqual(MoveResult.NotOwner, s.TryMove(MZIds.Carol, MZIds.AliceEmail, MZIds.TeamProject, -1));
            Assert.AreEqual(MZIds.PrivAlice, s.ZoneOf(MZIds.AliceEmail).id);
        }

        // ------------------------------------------------------------------ 5. the guided run

        [Test]
        public void ZoneMembers_OnlyTheManagerChangesThem_AndLeaversTakeTheirWindows()
        {
            var s = MZTeamState.CreateSimple();
            var team = s.Zone(MZIds.TeamProject);
            Assert.AreEqual(MZZoneEdit.NotController, s.SetZoneMembers(MZIds.Alice, team.id, new[] { MZIds.Alice, MZIds.Carol }));
            Assert.AreEqual(MZZoneEdit.ControllerMustStay, s.SetZoneMembers(MZIds.Carol, team.id, new[] { MZIds.Alice, MZIds.Bob }));

            Assert.AreEqual(MoveResult.Ok, s.TryMove(MZIds.Bob, MZIds.BobCode, team.id, -1));
            Assert.AreEqual(MZZoneEdit.Ok, s.SetZoneMembers(MZIds.Carol, team.id, new[] { MZIds.Alice, MZIds.Carol }));
            Assert.AreEqual(MZZoneKind.Pair, team.kind, "two of three people make a group zone");
            Assert.IsFalse(s.CanSee(MZIds.Bob, team), "Bob no longer sees the zone");
            Assert.AreEqual(MZIds.PrivBob, s.ZoneOf(MZIds.BobCode).id, "Bob's window went back to his desk");
            Assert.AreEqual(MZIds.TeamProject, s.ZoneOf(MZIds.CourseSite).id, "Carol's window stays");

            Assert.AreEqual(MZZoneEdit.Ok, s.SetZoneMembers(MZIds.Carol, team.id, new[] { MZIds.Alice, MZIds.Bob, MZIds.Carol }));
            Assert.AreEqual(MZZoneKind.Team, team.kind);
            Assert.IsTrue(s.CanSee(MZIds.Bob, team));
            Assert.AreEqual(MZZoneEdit.Ok, s.SetZoneMembers(MZIds.Carol, team.id, new[] { MZIds.Carol }));
            Assert.AreEqual(MZZoneKind.Private, team.kind);
            Assert.AreEqual("Only you", s.ZoneTitleFor(MZIds.Carol, team));
        }

        [Test]
        public void ZoneManager_CanHandTheZoneToAMember()
        {
            var s = MZTeamState.CreateSimple();
            var pair = s.Zone(MZIds.PairAB);
            Assert.AreEqual(MZIds.Alice, s.ControllerOf(pair));
            Assert.AreEqual(MZZoneEdit.NotMember, s.SetZoneController(MZIds.Alice, pair.id, MZIds.Carol), "Carol cannot see the zone");
            Assert.AreEqual(MZZoneEdit.Ok, s.SetZoneController(MZIds.Alice, pair.id, MZIds.Bob));
            Assert.AreEqual(MZIds.Bob, s.ControllerOf(pair));
            Assert.AreEqual(MZZoneEdit.NotController, s.SetZoneMembers(MZIds.Alice, pair.id, new[] { MZIds.Alice, MZIds.Bob, MZIds.Carol }), "Alice gave control away");
            Assert.AreEqual(MZZoneEdit.Ok, s.SetZoneMembers(MZIds.Bob, pair.id, new[] { MZIds.Alice, MZIds.Bob, MZIds.Carol }));
            Assert.AreEqual(MoveResult.Ok, s.TryMove(MZIds.Alice, MZIds.AliceFigma, pair.id, -1), "Alice can still put her own window in the zone");
        }

        [Test]
        public void ZoneTemplate_UsesDuoZonesSixTemplates_AndKeepsTheWindows()
        {
            var s = MZTeamState.CreateSimple();
            var desk = s.Zone(MZIds.PrivAlice);
            Assert.AreEqual(6, MZTemplates.DuoZoneTemplates.Length);
            Assert.AreEqual(MZZoneEdit.TooManyWindows, s.SetZoneTemplate(MZIds.Alice, desk.id, MZTemplate.TLeft1Right2), "four windows do not fit in three cells");
            Assert.AreEqual(MoveResult.Ok, s.TryMove(MZIds.Alice, MZIds.AliceCalendar, MZIds.PairAB, -1));
            Assert.AreEqual(MZZoneEdit.Ok, s.SetZoneTemplate(MZIds.Alice, desk.id, MZTemplate.TLeft1Right2));
            Assert.AreEqual(3, desk.cells.Count);
            CollectionAssert.AreEqual(new[] { MZIds.AliceEmail, MZIds.AliceSlides, MZIds.AliceFigma }, desk.cells.ToArray());
            Assert.AreEqual(MZZoneEdit.NotController, s.SetZoneTemplate(MZIds.Bob, desk.id, MZTemplate.T1x1));
            foreach (var t in MZTemplates.DuoZoneTemplates)
            {
                var rects = t.CellRects();
                Assert.AreEqual(t.CellCount(), rects.Length, t.ToString());
                float area = 0f;
                foreach (var r in rects) area += r.width * r.height;
                Assert.AreEqual(1f, area, 1e-4f, t + " cells cover the zone exactly");
            }
        }

        [Test]
        public void FreeSeed_HasOnlyTheTray_AndAlicesWindows()
        {
            var s = new MZStory(MZSimpleScenario.FreeScript).State;
            Assert.AreEqual(3, s.Users.Count, "Bob and Carol exist to share with");
            Assert.AreEqual(1, s.Zones.Count, "no zones to start with, only the tray");
            var tray = s.Zone(MZIds.Tray);
            Assert.IsTrue(tray.isTray);
            Assert.AreEqual("", s.ControllerOf(tray), "nobody manages the tray");
            Assert.AreEqual(MZZoneEdit.NotController, s.SetZoneMembers(MZIds.Alice, tray.id, new[] { MZIds.Alice, MZIds.Bob }));
            Assert.IsTrue(s.Apps.All(a => a.owner == MZIds.Alice));
            var z = s.CreateZone(MZIds.Alice);
            Assert.AreEqual(MoveResult.Ok, s.TryMove(MZIds.Alice, MZIds.AliceEmail, z.id, -1));
            Assert.AreEqual(MZZoneEdit.Ok, s.SetZoneMembers(MZIds.Alice, z.id, new[] { MZIds.Alice, MZIds.Bob }));
            Assert.IsTrue(s.CanSee(MZIds.Bob, z));
        }

        [Test]
        public void CreateZone_MakesAPrivateZoneTheCreatorManages()
        {
            var s = MZTeamState.CreateSimple();
            var z = s.CreateZone(MZIds.Bob);
            Assert.IsNotNull(z);
            Assert.AreEqual("Zone 1", z.title);
            Assert.AreEqual(MZZoneKind.Private, z.kind);
            Assert.AreEqual(MZIds.Bob, s.ControllerOf(z));
            Assert.IsFalse(s.CanSee(MZIds.Alice, z));
            Assert.AreEqual(MoveResult.Ok, s.TryMove(MZIds.Bob, MZIds.BobCode, z.id, -1));
            Assert.AreEqual(MZZoneEdit.Ok, s.SetZoneMembers(MZIds.Bob, z.id, new[] { MZIds.Bob, MZIds.Alice }));
            Assert.IsTrue(s.CanSee(MZIds.Alice, z));
            Assert.AreEqual("zone_2", s.CreateZone(MZIds.Bob).id);
        }

        [Test]
        public void GuidedRun_StepByStep()
        {
            var story = NewStory();
            var s = story.State;
            Assert.AreEqual(6, story.Count, "5 guided steps and free play");
            Assert.AreEqual(0, story.Current);
            Assert.AreEqual(MZIds.Carol, story.CurrentStep.viewAs);
            Assert.AreEqual(MZIds.PrivCarol, s.ZoneOf(MZIds.CarolOutline).id, "nothing is done when step 1 starts");

            story.CompleteCurrent();
            Assert.AreEqual(MZIds.TeamProject, s.ZoneOf(MZIds.CarolOutline).id);
            Assert.AreEqual(1, s.CellOf(MZIds.CarolOutline), "the outline lands in the first free cell of the team zone (the course site holds cell 1)");
            var alice = s.CardsFor(MZIds.Alice);
            var bob = s.CardsFor(MZIds.Bob);
            Assert.AreEqual(1, alice.Count, "after step 1 Alice has one open line");
            Assert.AreEqual(MZCardKind.Share, alice[0].kind);
            Assert.AreEqual(MZIds.AliceEmail, alice[0].anchorAppId);
            Assert.AreEqual(1, bob.Count, "after step 1 Bob has one open line");
            Assert.AreEqual(MZCardKind.Conflict, bob[0].kind);
            Assert.AreEqual(MZIds.BobDemo, bob[0].anchorAppId);
            Assert.AreEqual(0, s.CardsFor(MZIds.Carol).Count, "Carol has no line");

            Assert.IsTrue(story.Next());
            Assert.AreEqual(MZIds.Carol, story.CurrentStep.viewAs);
            story.CompleteCurrent();
            Assert.AreEqual(MZIds.PairAC, s.ZoneOf(MZIds.CarolReport).id, "after step 2 the report is in You and Alice");

            Assert.IsTrue(story.Next());
            Assert.AreEqual(MZIds.Alice, story.CurrentStep.viewAs);
            story.CompleteCurrent();
            Assert.AreEqual(MZIds.TeamProject, s.ZoneOf(MZIds.AliceEmail).id, "after step 3 the email is in Everyone");
            Assert.AreEqual(MZCardState.Done, alice[0].state, "after step 3 Alice's line is done");

            Assert.IsTrue(story.Next());
            Assert.AreEqual(MZIds.Carol, story.CurrentStep.viewAs);
            story.CompleteCurrent();
            Assert.AreEqual(10f, Value(s, MZIds.CarolOutline), "after step 4 the outline says 10");
            Assert.AreEqual("10 min", s.App(MZIds.CarolOutline).facts[0].text);

            Assert.IsTrue(story.Next());
            Assert.AreEqual(MZIds.Bob, story.CurrentStep.viewAs);
            story.CompleteCurrent();
            Assert.AreEqual(10f, Value(s, MZIds.BobDemo), "after step 5 the demo plan says 10");
            Assert.AreEqual("10 min", s.App(MZIds.BobDemo).facts[0].text);
            foreach (var u in MZIds.UserIds) Assert.AreEqual(0, s.CardsFor(u).Count, "after step 5 no line is open for " + u);

            Assert.IsTrue(story.Next());
            Assert.AreEqual("Free play", story.CurrentStep.title);
            Assert.AreEqual(MZSimpleScenario.FreePlayLine, story.CurrentStep.narration);
            Assert.IsFalse(story.CanNext);
            Assert.AreEqual(0, s.CardsFor(MZIds.Carol, false).Count, "Carol never gets a line");
        }

        // ------------------------------------------------------------------ 6. the two lines

        [Test]
        public void Lines_MatchTheSpecWordForWord()
        {
            var story = After(2);
            var line = OpenLine(story.State, MZIds.Alice);
            Assert.AreEqual(AliceLine, line.text);
            CollectionAssert.AreEqual(new[] { "Share with everyone", MZButtons.NotNow }, line.buttons.Select(b => b.label).ToArray());
            CollectionAssert.AreEqual(new[] { MZButtons.ShareNow, MZButtons.NotNow }, line.buttons.Select(b => b.Action).ToArray());

            story = After(4);
            line = OpenLine(story.State, MZIds.Bob);
            Assert.AreEqual(BobLine, line.text);
            CollectionAssert.AreEqual(new[] { "Change to 10", MZButtons.NotNow }, line.buttons.Select(b => b.label).ToArray());
            CollectionAssert.AreEqual(new[] { MZButtons.ChangeMine, MZButtons.NotNow }, line.buttons.Select(b => b.Action).ToArray());
        }

        // ------------------------------------------------------------------ 7. and 8. privacy

        [Test]
        public void EveryOpenLine_PassesFindPrivacyLeak_AtEveryStep()
        {
            int lines = 0;
            foreach (var (label, s) in GuidedStates())
                foreach (var c in s.Cards.Where(c => c.IsOpen))
                {
                    lines++;
                    Assert.IsNull(MZMediator.FindPrivacyLeak(s, c), label + ": " + c.text);
                    Assert.IsNull(MZTestUtil.FindLeak(s, c), label + ": " + c.text);
                }
            Assert.Greater(lines, 0);
        }

        /// <summary>
        /// The guided states, and some free-play states where people share in other ways: Bob shares his demo plan
        /// with Carol only, Bob shares it with Alice only, and Alice shares her email with Carol only.
        /// </summary>
        static IEnumerable<(string label, MZTeamState state)> GuidedAndFreePlayStates()
        {
            foreach (var x in GuidedStates()) yield return x;
            foreach (var (zone, label) in new[] { (MZIds.PairBC, "Bob shares his demo plan with Carol only"), (MZIds.PairAB, "Bob shares his demo plan with Alice only") })
            {
                for (int done = 1; done <= 4; done++)
                {
                    var story = After(done);
                    Assert.AreEqual(MoveResult.Ok, story.State.TryMove(MZIds.Bob, MZIds.BobDemo, zone, -1), label);
                    yield return (label + " after step " + done, story.State);
                    // He takes it back, and Carol changes the shared outline: lines may come back.
                    Assert.AreEqual(MoveResult.Ok, story.State.TryMove(MZIds.Bob, MZIds.BobDemo, MZIds.PrivBob, -1));
                    story.State.SetFact(MZIds.CarolOutline, MZIds.TalkMinutes, 12f, "12 min", MZIds.Carol);
                    yield return (label + " and takes it back after step " + done, story.State);
                }
            }
            // After step 1, before Carol's report fills "You and Carol" (a pair zone holds one window).
            var a = After(1);
            Assert.AreEqual(MoveResult.Ok, a.State.TryMove(MZIds.Alice, MZIds.AliceEmail, MZIds.PairAC, -1));
            yield return ("Alice shares her email with Carol only", a.State);
        }

        /// <summary>
        /// FindPrivacyLeak skips strings shorter than 8 characters, so it never checks a value such as "20 min". This
        /// checks, in the guided run and in free play, that every number in an open line and in its buttons comes from
        /// a window its listener may quote, that lines to Alice and Carol never contain 20, that no line names a
        /// person, and that FindNumberLeak agrees.
        /// </summary>
        [Test]
        public void NumbersDoNotLeak_AndLinesNameNoPeople()
        {
            var number = new Regex(@"\d+(\.\d+)?");
            int lines = 0;
            foreach (var (label, s) in GuidedAndFreePlayStates())
                foreach (var c in s.Cards.Where(c => c.IsOpen))
                {
                    lines++;
                    var allowed = new HashSet<string>();
                    foreach (var app in s.Apps)
                        if (MZMediator.MayQuote(s, c.recipient, app))
                            foreach (var f in app.facts) allowed.Add(MZWording.Num(f.number));
                    var texts = new List<string> { c.text };
                    texts.AddRange(c.buttons.Select(b => b.label));
                    foreach (var t in texts)
                    {
                        foreach (Match m in number.Matches(t))
                            Assert.IsTrue(allowed.Contains(m.Value), label + ": the line to " + c.recipient + " shows " + m.Value + ", which no window it may quote shows: " + t);
                        if (c.recipient != MZIds.Bob) StringAssert.DoesNotContain("20", t, label);
                        foreach (var u in s.Users) StringAssert.DoesNotContain(u.name, t, label + ": a line names a person");
                    }
                    Assert.IsNull(MZMediator.FindNumberLeak(s, c), label + ": " + c.text);
                }
            Assert.Greater(lines, 0);
        }

        /// <summary>FindNumberLeak catches a private number that FindPrivacyLeak cannot see, in the line and in a button.</summary>
        [Test]
        public void FindNumberLeak_CatchesAShortPrivateNumber()
        {
            var s = After(1).State;
            var line = OpenLine(s, MZIds.Alice);
            Assert.IsNull(MZMediator.FindNumberLeak(s, line));
            var forged = new MZCard { recipient = MZIds.Alice, text = "The shared talk outline says 15 minutes. Another plan says 20.", buttons = new List<MZCardButton>() };
            Assert.IsNull(MZMediator.FindPrivacyLeak(s, forged), "FindPrivacyLeak skips short strings, which is why FindNumberLeak exists");
            Assert.AreEqual("20", MZMediator.FindNumberLeak(s, forged));
            Assert.AreEqual("20", MZMediator.FindSimpleLeak(s, forged));
            var button = new MZCard { recipient = MZIds.Alice, text = line.text, buttons = new List<MZCardButton> { new MZCardButton("Change to 20", "", MZButtons.ChangeMine) } };
            Assert.AreEqual("20", MZMediator.FindNumberLeak(s, button), "a button label is checked too");
            var toBob = new MZCard { recipient = MZIds.Bob, text = forged.text, buttons = new List<MZCardButton>() };
            Assert.IsNull(MZMediator.FindNumberLeak(s, toBob), "Bob may quote his own 20");
        }

        // ------------------------------------------------------------------ 9. values that may be copied

        [Test]
        public void ValueOptions_ListOnlyValuesFromVisibleWindows()
        {
            var atStep4 = After(3).State;
            var carol = atStep4.ValueOptions(MZIds.Carol, MZIds.CarolOutline, MZIds.TalkMinutes);
            Assert.AreEqual(1, carol.Count, "at step 4 Carol may copy only the email's value");
            Assert.AreEqual(MZIds.AliceEmail, carol[0].appId);
            Assert.AreEqual(10f, carol[0].number);

            var bob = atStep4.ValueOptions(MZIds.Bob, MZIds.BobDemo, MZIds.TalkMinutes);
            CollectionAssert.AreEquivalent(new[] { 15f, 10f }, bob.Select(o => o.number).ToArray(), "Bob sees the outline and the email");

            Assert.AreEqual(0, After(2).State.ValueOptions(MZIds.Carol, MZIds.CarolOutline, MZIds.TalkMinutes).Count,
                "before Alice shares her email, Carol sees no other value");
            foreach (var (label, s) in GuidedStates())
            {
                foreach (var o in s.ValueOptions(MZIds.Carol, MZIds.CarolOutline, MZIds.TalkMinutes))
                    Assert.IsTrue(s.CanView(MZIds.Carol, s.App(o.appId)), label);
                Assert.IsFalse(s.ValueOptions(MZIds.Carol, MZIds.CarolOutline, MZIds.TalkMinutes).Any(o => o.number == 20f), label + ": Carol may copy Bob's private 20");
                Assert.IsFalse(s.ValueOptions(MZIds.Alice, MZIds.AliceEmail, MZIds.TalkMinutes).Any(o => o.number == 20f), label + ": Alice may copy Bob's private 20");
            }
        }

        // ------------------------------------------------------------------ 10. the two templates

        [Test]
        public void BobsLine_UsesTheNowStillTemplate_OnlyAfterTheOutlineChanges()
        {
            var story = After(1);
            var s = story.State;
            var line = OpenLine(s, MZIds.Bob);
            Assert.AreEqual(BobFirstLine, line.text, "before the outline changes, Bob hears the first template");
            Assert.AreEqual("Share with everyone", line.buttons[0].label);
            Assert.AreEqual(15f, line.firstOtherNumber);

            // The line stays the first template through steps 2 and 3.
            story.CompleteCurrent();
            story.Next();
            story.CompleteCurrent();
            Assert.AreEqual(BobFirstLine, line.text);
            Assert.IsTrue(story.State.Cards.Contains(line));
            Assert.IsTrue(line.IsOpen);

            // Bob heard it, then Carol changes the outline: the line is written with the other template and is new again.
            Assert.IsTrue(story.Mediator.Speak(line.id, MZIds.Bob));
            Assert.IsTrue(line.spoken);
            story.Next();
            story.CompleteCurrent();
            Assert.AreEqual(BobLine, line.text);
            Assert.AreEqual("Change to 10", line.buttons[0].label);
            Assert.IsFalse(line.spoken, "a line written again with the other template glows again");
        }

        // ------------------------------------------------------------------ 11. "Not now" and bringing a line back

        [Test]
        public void NotNow_PutsALineAway_AndItComesBackOnlyWhenTheSharedWindowChanges()
        {
            var story = After(1);
            var s = story.State;
            var m = story.Mediator;
            var line = OpenLine(s, MZIds.Bob);
            m.Speak(line.id, MZIds.Bob);
            Assert.IsTrue(m.Press(line.id, MZButtons.NotNow, MZIds.Bob));
            Assert.AreEqual(MZCardState.Snoozed, line.state);

            // Other events do not bring it back.
            Assert.AreEqual(MoveResult.Ok, s.TryMove(MZIds.Alice, MZIds.AliceEmail, MZIds.PairAC, -1));
            Assert.AreEqual(MoveResult.Ok, s.TryMove(MZIds.Carol, MZIds.CarolReport, MZIds.PairBC, -1));
            Assert.AreEqual(MZCardState.Snoozed, line.state, "a share of another window does not bring the line back");

            // The shared window it quotes changes: the line comes back, not spoken yet.
            Assert.IsTrue(s.SetFact(MZIds.CarolOutline, MZIds.TalkMinutes, 12f, "12 min", MZIds.Carol));
            Assert.AreEqual(MZCardState.Open, line.state, "the line comes back when the shared window changes");
            Assert.IsFalse(line.spoken);
            Assert.AreEqual("The shared talk outline now says 12 minutes. Your demo plan still says 20.", line.text);

            // Reopen brings back a line that was put away, by hand, for its listener only.
            Assert.IsTrue(m.Press(line.id, MZButtons.NotNow, MZIds.Bob));
            Assert.IsFalse(m.Reopen(line.id, MZIds.Alice), "only the listener can bring back their line");
            Assert.IsTrue(m.Reopen(line.id, MZIds.Bob));
            Assert.AreEqual(MZCardState.Open, line.state);
            Assert.IsFalse(line.spoken);

            // A line that no longer holds does not come back.
            Assert.IsTrue(m.Press(line.id, MZButtons.NotNow, MZIds.Bob));
            Assert.IsTrue(s.SetFact(MZIds.BobDemo, MZIds.TalkMinutes, 12f, "12 min", MZIds.Bob));
            Assert.IsFalse(m.Reopen(line.id, MZIds.Bob), "the windows agree now");
            Assert.AreEqual(MZCardState.Snoozed, line.state);
        }

        // ------------------------------------------------------------------ 12. a line closes when its window is shared

        [Test]
        public void ALineAboutAPrivateWindow_ClosesWhenItsOwnerSharesIt()
        {
            var s = After(1).State;
            var bob = OpenLine(s, MZIds.Bob);
            var alice = OpenLine(s, MZIds.Alice);
            Assert.AreEqual(MZCardKind.Conflict, bob.kind);
            Assert.AreEqual(MoveResult.Ok, s.TryMove(MZIds.Bob, MZIds.BobDemo, MZIds.PairAB, -1), "Bob shares his demo plan with Alice by hand");
            Assert.IsFalse(bob.IsOpen, "a Conflict line closes when its window is shared");
            Assert.AreEqual(MZCardState.Withdrawn, bob.state, "a line closed by a share by hand is withdrawn, so it can come back");
            Assert.AreEqual(MoveResult.Ok, s.TryMove(MZIds.Alice, MZIds.AliceEmail, MZIds.PairAC, -1), "Alice shares her email with Carol by hand");
            Assert.IsFalse(alice.IsOpen, "a Share line closes when its window is shared");
        }

        /// <summary>
        /// A line that closed because its window was shared by hand comes back when the window is private again and the
        /// shared window it quotes changes. A window that is shared somewhere gets no line at all.
        /// </summary>
        [Test]
        public void ALineClosedByAShareByHand_ComesBackWhenTheWindowIsPrivateAgain()
        {
            var story = After(1);
            var s = story.State;
            var line = OpenLine(s, MZIds.Bob);
            Assert.AreEqual(MoveResult.Ok, s.TryMove(MZIds.Bob, MZIds.BobDemo, MZIds.PairAB, -1));
            Assert.IsFalse(line.IsOpen);

            // While the demo plan is shared, a change of the outline sends Bob nothing.
            Assert.IsTrue(s.SetFact(MZIds.CarolOutline, MZIds.TalkMinutes, 12f, "12 min", MZIds.Carol));
            Assert.AreEqual(0, s.CardsFor(MZIds.Bob).Count, "a line about a shared window would close at once");

            // Bob takes his plan back. Nothing changed in the outline, so the agent stays quiet. Then Carol changes the
            // outline to 10, and the line is back with the "now ... still" template.
            Assert.AreEqual(MoveResult.Ok, s.TryMove(MZIds.Bob, MZIds.BobDemo, MZIds.PrivBob, -1));
            Assert.AreEqual(0, s.CardsFor(MZIds.Bob).Count);
            Assert.IsTrue(s.SetFact(MZIds.CarolOutline, MZIds.TalkMinutes, 10f, "10 min", MZIds.Carol));
            Assert.AreEqual(MZCardState.Open, line.state, "Bob's outline line did not come back");
            Assert.IsFalse(line.spoken);
            Assert.AreEqual(BobLine, line.text);
            Assert.AreEqual("Change to 10", line.buttons[0].label);
        }

        /// <summary>A line put away with "Not now" comes back when the shared window is taken back and shared again.</summary>
        [Test]
        public void NotNow_LineComesBack_WhenTheSharedWindowIsSharedAgain()
        {
            var story = After(1);
            var s = story.State;
            var m = story.Mediator;
            var line = OpenLine(s, MZIds.Bob);
            m.Speak(line.id, MZIds.Bob);
            Assert.IsTrue(m.Press(line.id, MZButtons.NotNow, MZIds.Bob));
            Assert.AreEqual(MoveResult.Ok, s.TryMove(MZIds.Carol, MZIds.CarolOutline, MZIds.PrivCarol, -1), "Carol takes her outline back");
            Assert.AreEqual(MZCardState.Snoozed, line.state);
            Assert.IsFalse(MZMediator.CanReopen(s, line, MZIds.Bob), "the outline is not shared now, so the line does not hold");
            Assert.AreEqual(MoveResult.Ok, s.TryMove(MZIds.Carol, MZIds.CarolOutline, MZIds.TeamProject, -1), "Carol shares it again");
            Assert.AreEqual(MZCardState.Open, line.state, "the line comes back when the shared window is shared again");
            Assert.IsFalse(line.spoken);
        }

        /// <summary>
        /// A step whose line was put away with "Not now" can run while the line still holds, and asks for Restart
        /// when it no longer holds, because the orb could not bring it back.
        /// </summary>
        [Test]
        public void StepWithAPutAwayLine_CanRunOnlyWhileTheLineHolds()
        {
            var story = After(2);
            var s = story.State;
            var m = story.Mediator;
            var line = OpenLine(s, MZIds.Alice);
            var open = story.CurrentStep.actions[0];
            var press = story.CurrentStep.actions[1];
            Assert.IsTrue(open.CanRun(s));
            m.Speak(line.id, MZIds.Alice);
            Assert.IsTrue(m.Press(line.id, MZButtons.NotNow, MZIds.Alice));
            Assert.IsTrue(open.CanRun(s), "a put-away line that still holds can be brought back");
            Assert.IsTrue(press.CanRun(s));
            Assert.AreEqual(MoveResult.Ok, s.TryMove(MZIds.Carol, MZIds.CarolOutline, MZIds.PrivCarol, -1), "Carol takes her outline back");
            Assert.IsFalse(open.CanRun(s), "the line no longer holds, so the step cannot run");
            Assert.IsFalse(press.CanRun(s));
        }

        // ------------------------------------------------------------------ 13. Next, Back, and Restart

        [Test]
        public void Next_SkipsHandActions_AndBackAndRestart_ReplayToTheSameState()
        {
            var story = NewStory();
            var s = story.State;
            var drag = story.CurrentStep.actions[0];
            Assert.IsFalse(drag.IsDone(s));
            // Carol drags her outline by hand into cell 2 of Everyone.
            Assert.AreEqual(MoveResult.Ok, s.TryMove(MZIds.Carol, MZIds.CarolOutline, MZIds.TeamProject, 1));
            Assert.IsTrue(drag.IsDone(s), "an action done by hand counts as done");
            story.CompleteCurrent();
            Assert.AreEqual(1, s.CellOf(MZIds.CarolOutline), "the step did not move the outline again");

            // An action that cannot run: Alice shares her email with Bob only, so step 3 cannot share it with everyone.
            var odd = After(2);
            Assert.AreEqual(MoveResult.Ok, odd.State.TryMove(MZIds.Alice, MZIds.AliceEmail, MZIds.PairAB, -1));
            var share = odd.CurrentStep.actions.First(a => !a.IsDone(odd.State));
            Assert.IsFalse(share.CanRun(odd.State), "the step cannot run from here");

            // Back and Restart rebuild from the seed and replay.
            var walked = NewStory();
            for (int i = 0; i < 4; i++) { walked.CompleteCurrent(); walked.Next(); }
            Assert.AreEqual(4, walked.Current);
            walked.Back();
            Assert.AreEqual(3, walked.Current);
            Assert.AreEqual(After(3).State.ToJson(), walked.State.ToJson(), "Back replays to the same state");
            Assert.AreEqual(15f, Value(walked.State, MZIds.CarolOutline), "Back undoes the step it leaves");
            walked.Restart();
            Assert.AreEqual(0, walked.Current);
            Assert.AreEqual(NewStory().State.ToJson(), walked.State.ToJson(), "Restart starts from a fresh seed");
        }

        // ------------------------------------------------------------------ 14. JSON

        [Test]
        public void Json_RoundTrip_KeepsCardsSpokenAndFirstNumber()
        {
            var seed = MZTeamState.CreateSimple();
            string json = seed.ToJson();
            Assert.AreEqual(json, MZTeamState.FromJson(json).ToJson(), "the seed survives a round trip");
            var loadedSeed = MZTeamState.FromJson(json);
            Assert.AreEqual("talk outline", loadedSeed.App(MZIds.CarolOutline).shortName);
            Assert.AreEqual("min", loadedSeed.App(MZIds.CarolOutline).unit);

            // In the middle of the guided run: step 5 has started, and Bob heard his line.
            var story = After(4);
            var s = story.State;
            var line = OpenLine(s, MZIds.Bob);
            story.Mediator.Speak(line.id, MZIds.Bob);
            string mid = s.ToJson(true);
            var t = MZTeamState.FromJson(mid);
            Assert.AreEqual(s.ToJson(), t.ToJson());
            var copy = t.Card(line.id);
            Assert.IsTrue(copy.spoken);
            Assert.AreEqual(15f, copy.firstOtherNumber);
            Assert.AreEqual(BobLine, copy.text);
            CollectionAssert.AreEqual(line.buttons.Select(b => b.Action).ToArray(), copy.buttons.Select(b => b.Action).ToArray());

            // A loaded state behaves like the original: pressing "Change to 10" on both gives the same state.
            var mt = new MZMediator(t) { Style = MZMediatorStyle.Simple };
            Assert.IsTrue(MZSimpleScenario.PressFirst(t, mt, MZIds.Bob, MZIds.BobDemo));
            Assert.IsTrue(MZSimpleScenario.PressFirst(s, story.Mediator, MZIds.Bob, MZIds.BobDemo));
            Assert.AreEqual(s.ToJson(), t.ToJson());
            Assert.AreEqual(10f, Value(t, MZIds.BobDemo));
        }
    }
}
