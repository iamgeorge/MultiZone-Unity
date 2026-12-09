using System;
using System.Collections.Generic;

namespace MultiZone
{
    /// <summary>
    /// What the demo bar shows when Next does an action of a guided step by itself. Model actions also have a model
    /// part, which Back and Restart replay without any view.
    /// </summary>
    public enum MZGuideView
    {
        /// <summary>Only the model part runs.</summary>
        None,
        /// <summary>The window lifts, moves over the target cell, and drops there (MZPanelView.PlayScriptedDrag).</summary>
        ScriptedDrag,
        /// <summary>The "Share with" picker opens on the window. There is no model part.</summary>
        OpenSharePicker,
        /// <summary>The open picker takes the choice for the action's zone, or the model part runs.</summary>
        ChooseShare,
        /// <summary>The agent's bubble opens with the listener's line about the window.</summary>
        OpenBubble,
        /// <summary>The first button of the open bubble is pressed, or the model part runs.</summary>
        PressBubble,
        /// <summary>The "Change to" card opens on the window. There is no model part.</summary>
        OpenValuePicker,
        /// <summary>The open "Change to" card takes the value, or the model part runs.</summary>
        ChooseValue,
        /// <summary>The settings card opens on the zone. There is no model part.</summary>
        OpenZoneSettings,
        /// <summary>The settings card adds or removes a person (userId), or the model part runs.</summary>
        PressZoneMember,
        /// <summary>The settings card picks a template (template), or the model part runs.</summary>
        PressZoneTemplate,
        /// <summary>The settings card hands the zone to a person (userId), or the model part runs.</summary>
        PressZoneManager,
    }

    /// <summary>
    /// One action of a guided step in the simple demo. Its hint tells the viewer what to do. It is done when its
    /// result already holds (isDone), so an action that the person did by hand is skipped. When Next does it, the
    /// demo bar shows its view part, which ends in the same call a hand action makes (TryMove, Speak, Press, or
    /// SetFact). Back and Restart replay only the model part (act). When canRun says no, the person did something
    /// else by hand, and the hint asks for Restart.
    /// </summary>
    public sealed class MZGuideAction
    {
        public string hint;
        public Func<MZTeamState, bool> isDone;
        /// <summary>The model part, or null for an action that only opens a view.</summary>
        public Action<MZTeamState, MZMediator> act;
        public MZGuideView view;
        /// <summary>The window the action is about.</summary>
        public string appId;
        /// <summary>The zone a window moves into, for a scripted drag or a share choice.</summary>
        public string zoneId;
        /// <summary>The cell of a scripted drag, or -1 for the first free cell.</summary>
        public int cell = -1;
        /// <summary>Who does the action.</summary>
        public string actorId;
        /// <summary>The person a zone settings action adds, removes, or hands the zone to.</summary>
        public string userId;
        /// <summary>The template a zone settings action picks.</summary>
        public MZTemplate template;
        public Func<MZTeamState, bool> canRun;

        public bool IsDone(MZTeamState s) => s != null && isDone != null && isDone(s);
        public bool CanRun(MZTeamState s) => s != null && (canRun == null || canRun(s));
    }

    /// <summary>
    /// The simple demo: the seed with three
    /// users, six windows, and seven zones, and the five guided steps. The first two steps teach zones, and the last
    /// three teach the agent. A last step, free play, has no actions.
    /// </summary>
    public static class MZSimpleScenario
    {
        public const int GuidedStepCount = 5;
        public const string FreePlayLine = "Now you can try it. Drag one of your windows, or pinch the label at its bottom.";
        public const string CantRunHint = "This step can't run from here. Press Restart.";
        public const string DoneHint = "Press Next to go on.";
        /// <summary>The hint of the first bubble action. It says once that the orb is the agent.</summary>
        public const string OrbHint = "The glowing orb is the agent. Pinch it.";
        /// <summary>The hint of the second bubble action, when the viewer already knows the orb.</summary>
        public const string OrbAgainHint = "Pinch the glowing orb.";

        /// <summary>The hint while the viewer looks at another person's view than the step's: "Press Next to go back to Bob's view."</summary>
        public static string BackToViewHint(string name) => "Press Next to go back to " + name + "'s view.";

        static List<MZStoryStep> steps;
        static MZStoryScript script;

        public static IReadOnlyList<MZStoryStep> Steps => steps ?? (steps = BuildSteps());

        /// <summary>The seed, the five guided steps plus free play, and the simple agent.</summary>
        public static MZStoryScript Script => script ?? (script = new MZStoryScript { seed = BuildSeedData, steps = Steps, style = MZMediatorStyle.Simple });

        static MZStoryScript freeScript;

        /// <summary>
        /// The free system (MultiZone Part 1): the same seed with one step that has no actions, so the demo bar shows
        /// no guide, and every window and zone is free to use.
        /// </summary>
        public static MZStoryScript FreeScript => freeScript ?? (freeScript = new MZStoryScript
        {
            seed = BuildFreeSeed,
            steps = new List<MZStoryStep> { new MZStoryStep { index = 0, title = "Free play", viewAs = MZIds.Alice, narration = "", minute = 0, actions = new List<MZGuideAction>() } },
            style = MZMediatorStyle.Simple,
        });

        // ------------------------------------------------------------------ seed data

        /// <summary>
        /// Three users, thirteen windows (the six that carry a value come first, in the order rule 1 loops over
        /// them), and seven zones. Every window starts on its owner's desk, except the course site, which starts in
        /// the team zone. The dates stay in the data, because rule 1 uses them to check that the email is
        /// newer than the outline, but the windows do not show them. There is no plan, no decision, no spoken line,
        /// and no story time.
        /// </summary>
        public static MZTeamData BuildSeedData()
        {
            var d = new MZTeamData();
            d.users.Add(new MZUser(MZIds.Alice, "Alice", "Designer", MZPalette.Alice));
            d.users.Add(new MZUser(MZIds.Bob, "Bob", "Developer", MZPalette.Bob));
            d.users.Add(new MZUser(MZIds.Carol, "Carol", "Writer", MZPalette.Carol));

            NewApp(d, MZIds.CarolOutline, "Talk outline", MZAppKind.TextDoc, MZIds.Carol, MZAppRole.Work, "page", "talk outline", "Talk length", "min", MZIds.TalkMinutes, 15f, "10-06");
            NewApp(d, MZIds.BobDemo, "Demo plan", MZAppKind.Spec, MZIds.Bob, MZAppRole.Work, "play", "demo plan", "Talk length", "min", MZIds.TalkMinutes, 20f, "09-02");
            NewApp(d, MZIds.AliceEmail, "Email from Professor Lee", MZAppKind.Email, MZIds.Alice, MZAppRole.Source, "mail", "email", "Talk length", "min", MZIds.TalkMinutes, 10f, "11-03");
            NewApp(d, MZIds.AliceSlides, "Slides", MZAppKind.Mockup, MZIds.Alice, MZAppRole.Work, "slides", "slides", "", "slides", MZIds.SlideCount, 12f, "11-04");
            NewApp(d, MZIds.BobScreens, "Prototype", MZAppKind.List, MZIds.Bob, MZAppRole.Work, "phone", "prototype", "", "screens", MZIds.ScreenCount, 3f, "11-06");
            NewApp(d, MZIds.CarolReport, "Report", MZAppKind.TextDoc, MZIds.Carol, MZAppRole.Work, "pagefold", "report", "", "pages", MZIds.PageCount, 4f, "11-05");
            // Work apps with no value the agent reads.
            NewShot(d, MZIds.AliceFigma, "Design", MZIds.Alice, "slides");
            NewShot(d, MZIds.AliceCalendar, "Calendar", MZIds.Alice, "page");
            NewShot(d, MZIds.BobCode, "Code", MZIds.Bob, "page");
            NewShot(d, MZIds.BobGithub, "Issues", MZIds.Bob, "page");
            NewShot(d, MZIds.CarolChat, "Team chat", MZIds.Carol, "mail");
            NewShot(d, MZIds.CarolSheet, "Interview notes", MZIds.Carol, "page");
            NewShot(d, MZIds.CourseSite, "Course site", MZIds.Carol, "page");
            // Every window shows a screenshot of a work app (Resources/AppShots/<shot>.png).
            Shot(d, MZIds.CarolOutline, "carol_outline");
            Shot(d, MZIds.BobDemo, "bob_demo");
            Shot(d, MZIds.AliceEmail, "alice_email");
            Shot(d, MZIds.AliceSlides, "alice_slides");
            Shot(d, MZIds.BobScreens, "bob_prototype");
            Shot(d, MZIds.CarolReport, "carol_report");

            // Every zone works the same way: a template, the people who can see it, and the person who manages it.
            // The kind only follows from the members (one person, everyone, or a group in between).
            var all = new[] { MZIds.Alice, MZIds.Bob, MZIds.Carol };
            d.zones.Add(Zone(MZIds.PrivAlice, "Alice's desk", MZZoneKind.Private, MZTemplate.T2x2, MZIds.Alice, new[] { MZIds.Alice }, MZIds.AliceEmail, MZIds.AliceSlides, MZIds.AliceFigma, MZIds.AliceCalendar));
            d.zones.Add(Zone(MZIds.PrivBob, "Bob's desk", MZZoneKind.Private, MZTemplate.T2x2, MZIds.Bob, new[] { MZIds.Bob }, MZIds.BobDemo, MZIds.BobScreens, MZIds.BobCode, MZIds.BobGithub));
            d.zones.Add(Zone(MZIds.PrivCarol, "Carol's desk", MZZoneKind.Private, MZTemplate.T2x2, MZIds.Carol, new[] { MZIds.Carol }, MZIds.CarolOutline, MZIds.CarolReport, MZIds.CarolChat, MZIds.CarolSheet));
            d.zones.Add(Zone(MZIds.TeamProject, "Team 4", MZZoneKind.Team, MZTemplate.TTop1Bottom2, "", all, MZIds.CourseSite));
            d.zones.Add(Zone(MZIds.PairAB, "Design review", MZZoneKind.Pair, MZTemplate.T1x1, "", new[] { MZIds.Alice, MZIds.Bob }));
            d.zones.Add(Zone(MZIds.PairAC, "Writing", MZZoneKind.Pair, MZTemplate.T1x1, "", new[] { MZIds.Alice, MZIds.Carol }));
            d.zones.Add(Zone(MZIds.PairBC, "Demo prep", MZZoneKind.Pair, MZTemplate.T1x1, "", new[] { MZIds.Bob, MZIds.Carol }));
            Control(d, MZIds.PrivAlice, MZIds.Alice);
            Control(d, MZIds.PrivBob, MZIds.Bob);
            Control(d, MZIds.PrivCarol, MZIds.Carol);
            Control(d, MZIds.TeamProject, MZIds.Carol);
            Control(d, MZIds.PairAB, MZIds.Alice);
            Control(d, MZIds.PairAC, MZIds.Carol);
            Control(d, MZIds.PairBC, MZIds.Bob);
            d.storyMinute = 0;
            return d;
        }

        /// <summary>
        /// The free system's seed: three people, and only Alice's windows (she is the person using it), in her "Your
        /// windows" tray. There are no zones yet; Alice makes them with New zone and shares them with Bob and Carol.
        /// </summary>
        public static MZTeamData BuildFreeSeed()
        {
            var full = BuildSeedData();
            var d = new MZTeamData();
            d.users.AddRange(full.users);
            foreach (var a in full.apps) if (a.owner == MZIds.Alice) d.apps.Add(a);
            var tray = Zone(MZIds.Tray, "Your windows", MZZoneKind.Private, MZTemplate.T2x2, MZIds.Alice, new[] { MZIds.Alice },
                MZIds.AliceEmail, MZIds.AliceSlides, MZIds.AliceFigma, MZIds.AliceCalendar);
            tray.isTray = true;
            d.zones.Add(tray);
            d.storyMinute = 0;
            return d;
        }

        /// <summary>
        /// The apps of the spatial system (MultiZone Part 1), in the order the gesture menu lists them: an id, the
        /// app's name, and its screenshot in Resources/AppShots. Each one is an app, such as Mail or Docs; the
        /// screenshot shows what is open in it, such as the professor's email in Mail or the talk outline in Docs.
        /// </summary>
        public static readonly string[][] SpaceApps =
        {
            new[] { "app_mail", "Mail", "space_mail" },
            new[] { "app_calendar", "Calendar", "alice_calendar" },
            new[] { "app_docs", "Docs", "space_docs" },
            new[] { "app_sheets", "Sheets", "carol_sheet" },
            new[] { "app_slides", "Slides", "alice_slides" },
            new[] { "app_notes", "Notes", "notes" },
            new[] { "app_tasks", "Tasks", "tasks" },
            new[] { "app_files", "Files", "files" },
            new[] { "app_chat", "Chat", "carol_chat" },
            new[] { "app_messages", "Messages", "messages" },
            new[] { "app_videocall", "Video call", "videocall" },
            new[] { "app_browser", "Browser", "browser" },
            new[] { "app_courses", "Courses", "course_site" },
            new[] { "app_design", "Design", "alice_figma" },
            new[] { "app_whiteboard", "Whiteboard", "whiteboard" },
            new[] { "app_code", "Code", "bob_code" },
            new[] { "app_terminal", "Terminal", "terminal" },
            new[] { "app_issues", "Issues", "bob_github" },
            new[] { "app_simulator", "Simulator", "bob_prototype" },
            new[] { "app_reader", "Reader", "pdf" },
            new[] { "app_photos", "Photos", "photos" },
            new[] { "app_music", "Music", "music" },
            new[] { "app_maps", "Maps", "maps" },
            new[] { "app_weather", "Weather", "weather" },
        };

        /// <summary>
        /// The spatial system's seed (MultiZone Part 1): three people, and the apps of SpaceApps, all Alice's (she is
        /// the person using it). Nothing is open and there are no zones: Alice opens apps and makes zones with the
        /// gesture menu, and shares zones with Bob and Carol.
        /// </summary>
        public static MZTeamData BuildSpaceSeed()
        {
            var full = BuildSeedData();
            var d = new MZTeamData();
            d.users.AddRange(full.users);
            foreach (var a in SpaceApps)
                d.apps.Add(new MZApp
                {
                    id = a[0], title = a[1], kind = MZAppKind.TextDoc, owner = MZIds.Alice, role = MZAppRole.Work, sourceNote = "",
                    lastChanged = "", lastChangedKey = "", icon = "page", shortName = a[1].ToLowerInvariant(), valueLabel = "", unit = "", shot = a[2],
                });
            d.storyMinute = 0;
            return d;
        }

        /// <summary>Alice's desk in MultiZone Part 2: her private zone that is open when the story starts.</summary>
        public const string StoryDesk = "desk_alice";

        /// <summary>
        /// MultiZone Part 2 on the spatial system. Alice (the person using it) has the apps of Part 1, and her desk is
        /// open: a private 2x2 zone with Mail, Slides, Calendar, and Docs. Her Mail holds the professor's email, which
        /// says the talk is 10 minutes (the agent compares it with Carol's outline). Bob has Code, Issues, and
        /// Simulator, and Carol has her talk outline (15 minutes) in Docs, her interview notes in Sheets, and Chat.
        /// They share them with Alice during the story (MZSpaceStory); at the start Alice sees none of them.
        /// </summary>
        public static MZTeamData BuildSpaceStorySeed()
        {
            var d = BuildSpaceSeed();
            var mail = d.apps.Find(a => a.id == "app_mail");
            mail.kind = MZAppKind.Email;
            mail.role = MZAppRole.Source;
            mail.icon = "mail";
            mail.shortName = "email";
            mail.valueLabel = "Talk length";
            mail.unit = "min";
            mail.AddFact(new MZFact(MZIds.TalkMinutes, MZFactKind.Value, 10f, "10 min", true, "11-03"));

            var full = BuildSeedData();
            void Take(string id, string title)
            {
                var a = full.apps.Find(x => x.id == id);
                if (a == null) return;
                a.title = title;
                d.apps.Add(a);
            }
            Take(MZIds.BobCode, "Code");
            Take(MZIds.BobGithub, "Issues");
            Take(MZIds.BobScreens, "Simulator");
            Take(MZIds.CarolOutline, "Docs");
            Take(MZIds.CarolSheet, "Sheets");
            Take(MZIds.CarolChat, "Chat");

            var desk = Zone(StoryDesk, "My desk", MZZoneKind.Private, MZTemplate.T2x2, MZIds.Alice, new[] { MZIds.Alice },
                "app_mail", "app_slides", "app_calendar", "app_docs");
            desk.controller = MZIds.Alice;
            d.zones.Add(desk);
            d.storyMinute = 0;
            return d;
        }

        /// <summary>A window with no fact, shown as a screenshot of a work app with the same name as its id.</summary>
        static void NewShot(MZTeamData d, string id, string title, string owner, string icon)
        {
            d.apps.Add(new MZApp
            {
                id = id, title = title, kind = MZAppKind.TextDoc, owner = owner, role = MZAppRole.Work, sourceNote = "", lastChanged = "", lastChangedKey = "",
                icon = icon, shortName = title.ToLowerInvariant(), valueLabel = "", unit = "", shot = id,
            });
        }

        static void Shot(MZTeamData d, string id, string shot)
        {
            foreach (var a in d.apps) if (a.id == id) a.shot = shot;
        }

        static void Control(MZTeamData d, string zoneId, string userId)
        {
            foreach (var z in d.zones) if (z.id == zoneId) z.controller = userId;
        }

        /// <summary>A window with one fact. The fact's text is the text on the face, such as "15 min".</summary>
        static void NewApp(MZTeamData d, string id, string title, MZAppKind kind, string owner, MZAppRole role,
            string icon, string shortName, string valueLabel, string unit, string key, float number, string date)
        {
            var a = new MZApp
            {
                id = id, title = title, kind = kind, owner = owner, role = role, sourceNote = "", lastChanged = "", lastChangedKey = "",
                icon = icon, shortName = shortName, valueLabel = valueLabel, unit = unit,
            };
            a.AddFact(new MZFact(key, MZFactKind.Value, number, MZWording.Num(number) + " " + unit, role == MZAppRole.Source, date));
            d.apps.Add(a);
        }

        static MZZone Zone(string id, string title, MZZoneKind kind, MZTemplate template, string owner, string[] members, params string[] cells)
        {
            var z = MZZone.Create(id, title, kind, template, owner, members);
            for (int i = 0; i < cells.Length && i < z.cells.Count; i++) z.cells[i] = cells[i];
            return z;
        }

        // ------------------------------------------------------------------ the five steps

        static List<MZStoryStep> BuildSteps()
        {
            var list = new List<MZStoryStep>();
            void Add(string title, string viewAs, string line, params MZGuideAction[] actions)
            {
                list.Add(new MZStoryStep
                {
                    index = list.Count, title = title, viewAs = viewAs, narration = line, minute = 0,
                    actions = new List<MZGuideAction>(actions),
                });
            }

            // 1. Zones: Carol drags her talk outline into Everyone.
            Add("Carol shares her talk outline", MZIds.Carol,
                "Each zone shows who can see it. Carol drags her talk outline into Everyone.",
                new MZGuideAction
                {
                    hint = "Drag Talk outline into Team 4.",
                    view = MZGuideView.ScriptedDrag, appId = MZIds.CarolOutline, zoneId = MZIds.TeamProject, cell = 0, actorId = MZIds.Carol,
                    isDone = s => InZone(s, MZIds.CarolOutline, MZIds.TeamProject),
                    canRun = s => s.CheckMove(MZIds.Carol, MZIds.CarolOutline, MZIds.TeamProject, -1) == MoveResult.Ok,
                    act = (s, m) => s.TryMove(MZIds.Carol, MZIds.CarolOutline, MZIds.TeamProject, FirstCellOr(s, MZIds.TeamProject, 0)),
                });

            // 2. Zones: Carol shares her report with Alice only, with the "Share with" picker.
            Add("Carol shares her report with Alice", MZIds.Carol,
                "Carol shares her report with Alice only.",
                new MZGuideAction
                {
                    hint = "Pinch \"Only you\" on Report.",
                    view = MZGuideView.OpenSharePicker, appId = MZIds.CarolReport, zoneId = MZIds.PairAC, actorId = MZIds.Carol,
                    isDone = s => InZone(s, MZIds.CarolReport, MZIds.PairAC),
                    canRun = s => s.CheckMove(MZIds.Carol, MZIds.CarolReport, MZIds.PairAC, -1) == MoveResult.Ok,
                },
                new MZGuideAction
                {
                    hint = "Pick Writing, the zone Carol shares with Alice.",
                    view = MZGuideView.ChooseShare, appId = MZIds.CarolReport, zoneId = MZIds.PairAC, actorId = MZIds.Carol,
                    isDone = s => InZone(s, MZIds.CarolReport, MZIds.PairAC),
                    canRun = s => s.CheckMove(MZIds.Carol, MZIds.CarolReport, MZIds.PairAC, -1) == MoveResult.Ok,
                    act = (s, m) => s.TryMove(MZIds.Carol, MZIds.CarolReport, MZIds.PairAC, -1),
                });

            // 3. The agent, interpersonal: it tells only Alice that the shared outline and her email differ.
            Add("The agent tells Alice", MZIds.Alice,
                "The agent tells only Alice, and it names documents, not people.",
                new MZGuideAction
                {
                    hint = OrbHint,
                    view = MZGuideView.OpenBubble, appId = MZIds.AliceEmail, actorId = MZIds.Alice,
                    isDone = s => Spoken(s, MZIds.Alice, MZIds.AliceEmail) || InZone(s, MZIds.AliceEmail, MZIds.TeamProject),
                    canRun = s => CanHear(s, MZIds.Alice, MZIds.AliceEmail),
                    act = (s, m) => SpeakLine(s, m, MZIds.Alice, MZIds.AliceEmail),
                },
                new MZGuideAction
                {
                    hint = "Press \"Share with everyone\".",
                    view = MZGuideView.PressBubble, appId = MZIds.AliceEmail, actorId = MZIds.Alice,
                    isDone = s => InZone(s, MZIds.AliceEmail, MZIds.TeamProject),
                    canRun = s => CanPressFirst(s, MZIds.Alice, MZIds.AliceEmail),
                    act = (s, m) => PressFirst(s, m, MZIds.Alice, MZIds.AliceEmail),
                });

            // 4. Carol sees the email next to her outline and changes her outline herself.
            Add("Carol changes her outline", MZIds.Carol,
                "Carol sees the email and changes her outline herself.",
                new MZGuideAction
                {
                    hint = "Pinch 15 on Talk outline.",
                    view = MZGuideView.OpenValuePicker, appId = MZIds.CarolOutline, actorId = MZIds.Carol,
                    isDone = s => SameValue(s, MZIds.CarolOutline, MZIds.AliceEmail),
                    canRun = s => EmailOption(s) != null,
                },
                new MZGuideAction
                {
                    hint = "Pick 10 min.",
                    view = MZGuideView.ChooseValue, appId = MZIds.CarolOutline, actorId = MZIds.Carol,
                    isDone = s => SameValue(s, MZIds.CarolOutline, MZIds.AliceEmail),
                    canRun = s => EmailOption(s) != null,
                    act = (s, m) =>
                    {
                        var o = EmailOption(s);
                        var outline = s.App(MZIds.CarolOutline);
                        if (o != null && outline != null)
                            s.SetFact(outline.id, MZIds.TalkMinutes, o.number, MZWording.Phrase(outline, MZIds.TalkMinutes, o.number, o.text), MZIds.Carol);
                    },
                });

            // 5. The agent, self-management: it tells only Bob that his demo plan still says 20.
            Add("The agent tells Bob", MZIds.Bob,
                "The agent tells only Bob, and nobody else learns that his plan said 20.",
                new MZGuideAction
                {
                    hint = OrbAgainHint,
                    view = MZGuideView.OpenBubble, appId = MZIds.BobDemo, actorId = MZIds.Bob,
                    isDone = s => Spoken(s, MZIds.Bob, MZIds.BobDemo) || SameValue(s, MZIds.BobDemo, MZIds.CarolOutline),
                    canRun = s => CanHear(s, MZIds.Bob, MZIds.BobDemo),
                    act = (s, m) => SpeakLine(s, m, MZIds.Bob, MZIds.BobDemo),
                },
                new MZGuideAction
                {
                    hint = "Press \"Change to 10\".",
                    view = MZGuideView.PressBubble, appId = MZIds.BobDemo, actorId = MZIds.Bob,
                    isDone = s => SameValue(s, MZIds.BobDemo, MZIds.CarolOutline),
                    canRun = s => CanPressFirst(s, MZIds.Bob, MZIds.BobDemo),
                    act = (s, m) => PressFirst(s, m, MZIds.Bob, MZIds.BobDemo),
                });

            // After the five steps, everything stays live.
            list.Add(new MZStoryStep { index = list.Count, title = "Free play", viewAs = "", narration = FreePlayLine, minute = 0, actions = new List<MZGuideAction>() });
            return list;
        }

        // ------------------------------------------------------------------ helpers the steps and the views share

        static bool InZone(MZTeamState s, string appId, string zoneId)
        {
            var z = s.ZoneOf(appId);
            return z != null && z.id == zoneId;
        }

        static int FirstCellOr(MZTeamState s, string zoneId, int cell)
        {
            var z = s.Zone(zoneId);
            return z != null && z.IsCellEmpty(cell) ? cell : -1;
        }

        static bool SameValue(MZTeamState s, string appA, string appB)
        {
            var a = s.App(appA);
            var b = s.App(appB);
            var fa = a != null ? a.Fact(MZIds.TalkMinutes) : null;
            var fb = b != null ? b.Fact(MZIds.TalkMinutes) : null;
            return fa != null && fb != null && MZNumber.Same(fa.number, fb.number);
        }

        /// <summary>The value from the email that Carol may copy into her outline, or null when she cannot see the email.</summary>
        static MZSourceOption EmailOption(MZTeamState s)
        {
            foreach (var o in s.ValueOptions(MZIds.Carol, MZIds.CarolOutline, MZIds.TalkMinutes))
                if (o.appId == MZIds.AliceEmail) return o;
            return null;
        }

        /// <summary>
        /// The listener's line about one of their windows: the open card if there is one, or else the newest card
        /// they put away with "Not now". Null when there is none.
        /// </summary>
        public static MZCard Line(MZTeamState s, string recipient, string anchorAppId)
        {
            if (s == null) return null;
            MZCard snoozed = null;
            foreach (var c in s.Cards)
            {
                if (c.recipient != recipient || c.anchorAppId != anchorAppId || c.rule != 1) continue;
                if (c.state == MZCardState.Open) return c;
                if (c.state == MZCardState.Snoozed) snoozed = c;
            }
            return snoozed;
        }

        static bool Spoken(MZTeamState s, string recipient, string anchorAppId)
        {
            var c = Line(s, recipient, anchorAppId);
            return c != null && c.IsOpen && c.spoken;
        }

        /// <summary>Opens the line again when it was put away, then speaks it. This is what opening the bubble does.</summary>
        public static bool SpeakLine(MZTeamState s, MZMediator m, string recipient, string anchorAppId)
        {
            var c = Line(s, recipient, anchorAppId);
            if (c == null || m == null) return false;
            if (c.state == MZCardState.Snoozed && !m.Reopen(c.id, recipient)) return false;
            return m.Speak(c.id, recipient);
        }

        /// <summary>
        /// True when the listener's line about the window can be heard now: it is open, or it was put away with
        /// "Not now" and still holds, so the orb can bring it back (MZMediator.CanReopen).
        /// </summary>
        static bool CanHear(MZTeamState s, string recipient, string anchorAppId)
        {
            var c = Line(s, recipient, anchorAppId);
            if (c == null) return false;
            return c.state == MZCardState.Open || MZMediator.CanReopen(s, c, recipient);
        }

        static bool CanPressFirst(MZTeamState s, string recipient, string anchorAppId)
        {
            if (!CanHear(s, recipient, anchorAppId)) return false;
            var c = Line(s, recipient, anchorAppId);
            if (c == null || c.buttons.Count == 0) return false;
            if (c.buttons[0].Action != MZButtons.ShareNow) return true;
            var z = s.Zone(c.targetZoneId);
            return z == null || z.FirstEmptyCell() >= 0;
        }

        /// <summary>
        /// Presses the first button of the listener's line, as the bubble does: "Share with everyone" presses
        /// "Share now", and "Change to 10" presses "Change mine" with the shared window as the source.
        /// </summary>
        public static bool PressFirst(MZTeamState s, MZMediator m, string recipient, string anchorAppId)
        {
            var c = Line(s, recipient, anchorAppId);
            if (c == null || m == null) return false;
            if (c.state == MZCardState.Snoozed && !m.Reopen(c.id, recipient)) return false;
            if (c.buttons.Count == 0) return false;
            return Press(m, c, c.buttons[0], recipient);
        }

        /// <summary>Presses one button of a line, with the shared window as the source of "Change mine".</summary>
        public static bool Press(MZMediator m, MZCard card, MZCardButton button, string actorId)
        {
            if (m == null || card == null || button == null) return false;
            string action = button.Action;
            return action == MZButtons.ChangeMine
                ? m.Press(card.id, action, actorId, card.otherAppId)
                : m.Press(card.id, action, actorId);
        }
    }
}
