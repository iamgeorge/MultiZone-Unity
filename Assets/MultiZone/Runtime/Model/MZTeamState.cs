using System;
using System.Collections.Generic;
using UnityEngine;

namespace MultiZone
{
    public enum MoveResult
    {
        Ok,
        /// <summary>The app is already where it was asked to go. Nothing changed.</summary>
        NoChange,
        NoSuchApp,
        NoSuchZone,
        /// <summary>Only an app's owner can move it.</summary>
        NotOwner,
        /// <summary>An app can never move into another person's private zone.</summary>
        ForeignPrivateZone,
        /// <summary>The actor cannot see the target zone (for example a pair zone they are not in).</summary>
        CannotSeeZone,
        /// <summary>The plan zone holds only the plan and Decisions windows.</summary>
        PlanZone,
        ZoneFull,
        CellTaken,
        BadCell
    }

    public enum MZEventKind
    {
        AppShared, AppUnshared, AppMoved, AppChanged, Said,
        PlanConfirmed, PlanItemChanged,
        DecisionDrafted, DecisionConfirmed, StepClaimed, StepDone,
        ComparisonOpened, ComparisonSettled, ComparisonHandled, ComparisonClosed, OptionsPosted,
        TimeChanged, ProgressCheckDue, ProgressCheckPosted, ZoneSettingChanged
    }

    /// <summary>The result of changing a zone's members, manager, or template in the simple demo.</summary>
    public enum MZZoneEdit { Ok, NoChange, NoSuchZone, NotController, ControllerMustStay, NoRoomForWindows, TooManyWindows, NotMember }

    /// <summary>A typed team event. The mediator and the log listen to these.</summary>
    public sealed class MZEvent
    {
        public MZEventKind kind;
        public string actorId;
        public string appId;
        public string zoneId;
        public string fromZoneId;
        public int cell = -1;
        public string topicKey;
        public string text;
        public string tag;
        public string decisionId;
        public string itemId;
        /// <summary>For PlanConfirmed and DecisionConfirmed: true when everyone has now confirmed.</summary>
        public bool complete;
        public string time;

        public override string ToString() => time + " " + kind + " actor=" + actorId + " app=" + appId + " zone=" + zoneId;
    }

    /// <summary>One choice of the "Share with" picker in the simple demo: who will see the window, and the zone that means.</summary>
    public sealed class MZShareChoice
    {
        /// <summary>"Only you", a teammate's name, or "Everyone".</summary>
        public string label;
        public string zoneId;
        public MZZoneKind kind;
        /// <summary>The teammate whose avatar the choice shows, or empty for "Only you" and "Everyone".</summary>
        public string userId;
    }

    /// <summary>Everything that JsonUtility serializes. Lists only, no dictionaries.</summary>
    [Serializable]
    public class MZTeamData
    {
        public int version = 1;
        public int storyMinute;
        public List<MZUser> users = new List<MZUser>();
        public List<MZApp> apps = new List<MZApp>();
        public List<MZZone> zones = new List<MZZone>();
        public MZPlan plan = new MZPlan();
        public MZLog log = new MZLog();
        public List<MZCard> cards = new List<MZCard>();
        public int nextCard;
        public int nextComparison;
        public int nextDecision;
        public int nextPlanItem;
    }

    /// <summary>
    /// The single source of truth for the team. It stands in for the Python sync server.
    /// Every action raises a typed event (EventRaised) and then Changed. It has no MonoBehaviour dependency.
    /// </summary>
    public sealed class MZTeamState
    {
        public const int StoryStartHour = 10;
        public const int StoryLengthMinutes = 50;
        /// <summary>40% of story time, 10:20.</summary>
        public const int ProgressCheckMinute = 20;

        readonly MZTeamData data;
        int batchDepth;
        bool pendingChanged;

        public MZTeamState(MZTeamData data)
        {
            this.data = data ?? new MZTeamData();
            Normalize();
        }

        /// <summary>The seed data of the group project story.</summary>
        public static MZTeamState CreateGroupProject() => new MZTeamState(MZScenario.BuildSeedData());

        /// <summary>The seed of the simple demo: 3 users, 6 windows, and 7 zones (MZSimpleScenario).</summary>
        public static MZTeamState CreateSimple() => new MZTeamState(MZSimpleScenario.BuildSeedData());

        public MZTeamData Data => data;
        public IReadOnlyList<MZUser> Users => data.users;
        public IReadOnlyList<MZApp> Apps => data.apps;
        public IReadOnlyList<MZZone> Zones => data.zones;
        public MZPlan Plan => data.plan;
        public MZLog Log => data.log;
        public List<MZCard> Cards => data.cards;
        public int StoryMinute => data.storyMinute;
        public string StoryTime => FormatTime(data.storyMinute);
        public float StoryProgress => Mathf.Clamp01(data.storyMinute / (float)StoryLengthMinutes);

        public event Action Changed;
        /// <summary>Public events for the mediator and the log.</summary>
        public event Action<MZEvent> EventRaised;

        public static string FormatTime(int minute)
        {
            int total = StoryStartHour * 60 + Math.Max(0, minute);
            return (total / 60) + ":" + (total % 60).ToString("00");
        }

        // ------------------------------------------------------------------ lookups

        public MZUser User(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (var u in data.users) if (u.id == id) return u;
            return null;
        }

        public bool IsUser(string id) => User(id) != null;

        public string UserName(string id)
        {
            var u = User(id);
            if (u != null) return u.name;
            return id == MZIds.Team ? "Team" : (id ?? "");
        }

        public MZApp App(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (var a in data.apps) if (a.id == id) return a;
            return null;
        }

        public MZZone Zone(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (var z in data.zones) if (z.id == id) return z;
            return null;
        }

        /// <summary>The zone that holds the app itself (views do not count), or null.</summary>
        public MZZone ZoneOf(string appId)
        {
            if (string.IsNullOrEmpty(appId)) return null;
            foreach (var z in data.zones) if (z.IndexOf(appId) >= 0) return z;
            return null;
        }

        /// <summary>The 0 based cell index of the app in its zone, or -1.</summary>
        public int CellOf(string appId)
        {
            var z = ZoneOf(appId);
            return z != null ? z.IndexOf(appId) : -1;
        }

        public MZZone PrivateZoneOf(string userId)
        {
            foreach (var z in data.zones) if (z.kind == MZZoneKind.Private && z.owner == userId) return z;
            return null;
        }

        /// <summary>The open comparison zone for a fact key, or null.</summary>
        public MZZone ComparisonFor(string topicKey)
        {
            if (string.IsNullOrEmpty(topicKey)) return null;
            foreach (var z in data.zones) if (z.kind == MZZoneKind.Comparison && z.topicKey == topicKey) return z;
            return null;
        }

        /// <summary>An open comparison zone about another topic, which keeps a new one from opening, or null.</summary>
        public MZZone ComparisonBlocking(string topicKey)
        {
            foreach (var z in data.zones) if (z.kind == MZZoneKind.Comparison && z.topicKey != topicKey) return z;
            return null;
        }

        public List<MZZone> Comparisons()
        {
            var list = new List<MZZone>();
            foreach (var z in data.zones) if (z.kind == MZZoneKind.Comparison) list.Add(z);
            return list;
        }

        /// <summary>A pair zone that has both users as members, or null.</summary>
        public MZZone PairZoneOf(string userA, string userB)
        {
            foreach (var z in data.zones)
                if (z.kind == MZZoneKind.Pair && z.HasMember(userA) && z.HasMember(userB)) return z;
            return null;
        }

        public MZCard Card(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (var c in data.cards) if (c.id == id) return c;
            return null;
        }

        /// <summary>Cards for one recipient. Views show only open cards, and only to the recipient.</summary>
        public List<MZCard> CardsFor(string userId, bool openOnly = true)
        {
            var list = new List<MZCard>();
            foreach (var c in data.cards)
                if (c.recipient == userId && (!openOnly || c.state == MZCardState.Open)) list.Add(c);
            return list;
        }

        // ------------------------------------------------------------------ visibility (4.5)

        /// <summary>True for Team, Plan, and Comparison zones, and for zones that list the user as a member.</summary>
        public bool CanSee(string userId, MZZone zone)
        {
            if (zone == null) return false;
            if (zone.kind == MZZoneKind.Team || zone.kind == MZZoneKind.Plan || zone.kind == MZZoneKind.Comparison) return true;
            return zone.HasMember(userId);
        }

        public List<MZZone> VisibleZones(string userId)
        {
            var list = new List<MZZone>();
            foreach (var z in data.zones) if (CanSee(userId, z)) list.Add(z);
            return list;
        }

        /// <summary>True when the app sits in a zone that is not private.</summary>
        public bool IsPublic(MZApp app)
        {
            var z = app != null ? ZoneOf(app.id) : null;
            return z != null && z.kind != MZZoneKind.Private;
        }

        /// <summary>True when the app's zone is visible to the user and is not private.</summary>
        public bool IsPublicTo(string userId, MZApp app)
        {
            var z = app != null ? ZoneOf(app.id) : null;
            return z != null && z.kind != MZZoneKind.Private && CanSee(userId, z);
        }

        /// <summary>True when every teammate can see the app (Team, Plan, or Comparison zone).</summary>
        public bool IsVisibleToAll(MZApp app)
        {
            var z = app != null ? ZoneOf(app.id) : null;
            return z != null && (z.kind == MZZoneKind.Team || z.kind == MZZoneKind.Plan || z.kind == MZZoneKind.Comparison);
        }

        /// <summary>True when the user may see the app's content: their own app, or an app public to them.</summary>
        public bool CanView(string userId, MZApp app) => app != null && (app.owner == userId || IsPublicTo(userId, app));

        /// <summary>True unless the app's zone is Sealed.</summary>
        public bool IsReadableByMediator(MZApp app)
        {
            var z = app != null ? ZoneOf(app.id) : null;
            return z != null && z.mediatorSetting != MZMediatorSetting.Sealed;
        }

        /// <summary>The mediator may send cards about a zone unless it is Quiet or Sealed.</summary>
        public bool MaySendCardsAbout(MZZone zone) => zone != null && zone.mediatorSetting == MZMediatorSetting.Read;

        /// <summary>
        /// What a viewer who cannot see the zone is shown: "Carol's private zone: 4 windows" for a private zone,
        /// "Bob and Carol's zone: 1 window" for a pair zone. It gives only a count, never what the windows are.
        /// </summary>
        public string Footprint(MZZone zone)
        {
            if (zone == null) return "";
            int n = zone.AppCount;
            string windows = n == 0 ? "no windows" : (n == 1 ? "1 window" : n + " windows");
            switch (zone.kind)
            {
                case MZZoneKind.Private:
                    return UserName(zone.owner) + "'s private zone: " + windows;
                case MZZoneKind.Pair:
                    return JoinNames(zone.members) + "'s zone: " + windows;
                default:
                    return zone.title + ": " + windows;
            }
        }

        /// <summary>The footprint text when the viewer cannot see the zone, or null when they can.</summary>
        public string FootprintFor(string viewerId, MZZone zone) => CanSee(viewerId, zone) ? null : Footprint(zone);

        public string JoinNames(IList<string> userIds)
        {
            var names = new List<string>();
            foreach (var id in userIds) names.Add(UserName(id));
            if (names.Count == 0) return "";
            if (names.Count == 1) return names[0];
            if (names.Count == 2) return names[0] + " and " + names[1];
            return string.Join(", ", names.GetRange(0, names.Count - 1)) + ", and " + names[names.Count - 1];
        }

        /// <summary>
        /// The zone name used in sentences: "the Project team zone", "the Bob and Carol pair zone", "the plan area",
        /// "the comparison zone for talk length", or a private zone's title.
        /// </summary>
        public string ZoneLabel(MZZone zone)
        {
            if (zone == null) return "";
            switch (zone.kind)
            {
                case MZZoneKind.Comparison: return "the comparison zone for " + MZWording.TopicLabel(zone.topicKey);
                case MZZoneKind.Team: return "the " + zone.title + " team zone";
                case MZZoneKind.Pair: return "the " + zone.title + " pair zone";
                case MZZoneKind.Plan: return "the plan area";
                default: return zone.title;
            }
        }

        /// <summary>"Project, cell 2" for the app's place, or empty.</summary>
        public string PlaceLabel(string appId)
        {
            var z = ZoneOf(appId);
            return z == null ? "" : z.title + ", cell " + (z.IndexOf(appId) + 1);
        }

        /// <summary>True when a window in the zone (or a view in it) sets a Limit for the zone's topic.</summary>
        public bool IsLimitTopic(MZZone zone)
        {
            if (zone == null || string.IsNullOrEmpty(zone.topicKey)) return false;
            foreach (var c in zone.cells)
            {
                var app = App(MZIds.AppInCell(c));
                var f = app != null ? app.Fact(zone.topicKey) : null;
                if (f != null && f.kind == MZFactKind.Limit) return true;
            }
            return false;
        }

        /// <summary>
        /// The progress check note, one fact per line. Counts come only from public content: the plan, the Decisions
        /// window, and comparison zones. An open issue is a plan line no one has accepted or a comparison zone that is
        /// not settled, and the note says which.
        /// </summary>
        public string ProgressCheckText()
        {
            var plan = data.plan;
            int gray = plan.GrayCount, unsettled = 0;
            foreach (var z in data.zones) if (z.kind == MZZoneKind.Comparison && !z.settled) unsettled++;
            var what = new List<string>();
            if (gray > 0) what.Add(gray == 1 ? "a plan line no one has accepted" : gray + " plan lines no one has accepted");
            if (unsettled > 0) what.Add(unsettled == 1 ? "a comparison zone that is not settled" : unsettled + " comparison zones that are not settled");
            string issues = (gray + unsettled) + (what.Count > 0 ? " (" + string.Join(" and ", what) + ")" : "");
            return "Plan items done: " + plan.DoneCount + " of " + plan.AcceptedCount
                + "\nPlan items with no owner: " + plan.ItemsWithoutOwner
                + "\nDecision steps with no owner: " + plan.StepsWithoutOwner
                + "\nDecisions waiting for confirmation: " + plan.DecisionsNotConfirmedByEveryone(data.users.Count)
                + "\nOpen issues: " + issues
                + "\nIs anything missing from this list?";
        }

        // ------------------------------------------------------------------ the simple demo: audiences and choices

        /// <summary>The users who can see a zone, in the order of the user list: everyone for a team, plan, or comparison zone, and otherwise its members.</summary>
        public List<string> AudienceOf(MZZone zone)
        {
            var list = new List<string>();
            if (zone == null) return list;
            foreach (var u in data.users) if (CanSee(u.id, zone)) list.Add(u.id);
            return list;
        }

        /// <summary>
        /// A zone's title written from the viewer's side: "Only you" for the viewer's own private zone, "Everyone" for
        /// a team zone, and "You and Carol" for a pair zone the viewer is in. The same words label the windows in it.
        /// </summary>
        public string ZoneTitleFor(string viewerId, MZZone zone)
        {
            if (zone == null) return "";
            switch (zone.kind)
            {
                case MZZoneKind.Private:
                    return zone.owner == viewerId ? "Only you" : "Only " + UserName(zone.owner);
                case MZZoneKind.Team:
                    return "Everyone";
                case MZZoneKind.Pair:
                    var others = new List<string>();
                    foreach (var m in zone.members) if (m != viewerId) others.Add(m);
                    return zone.HasMember(viewerId) ? "You and " + JoinNames(others) : JoinNames(zone.members);
                default:
                    return zone.title;
            }
        }

        /// <summary>The pair zones a user is in, ordered by the other member's name ("You and Bob" above "You and Carol").</summary>
        public List<MZZone> PairZonesFor(string userId)
        {
            var list = new List<MZZone>();
            foreach (var z in data.zones) if (z.kind == MZZoneKind.Pair && z.HasMember(userId)) list.Add(z);
            list.Sort((a, b) => string.CompareOrdinal(OtherMemberName(a, userId), OtherMemberName(b, userId)));
            return list;
        }

        string OtherMemberName(MZZone pair, string userId)
        {
            foreach (var m in pair.members) if (m != userId) return UserName(m);
            return "";
        }

        /// <summary>
        /// The "Share with" choices for a user, from narrow to wide: "Only you" (their private zone), each teammate
        /// in alphabetical order (the pair zone with that teammate), and "Everyone" (the team zone). A choice whose
        /// zone does not exist is left out. With three people, "Bob and Carol" is the same audience as Everyone.
        /// </summary>
        public List<MZShareChoice> ShareChoices(string userId)
        {
            // Every zone the user can see is a choice, from narrow to wide: zones only they can see ("Only you"),
            // then smaller groups, then zones everyone sees. Zones with the same audience keep the order of the zone
            // list. A group zone is named by its title, such as "Design review".
            var list = new List<MZShareChoice>();
            if (!IsUser(userId)) return list;
            var zones = new List<MZZone>();
            foreach (var z in data.zones)
                if (z.kind != MZZoneKind.Plan && z.kind != MZZoneKind.Comparison && CanSee(userId, z)) zones.Add(z);
            var order = new Dictionary<MZZone, int>();
            for (int k = 0; k < zones.Count; k++) order[zones[k]] = k;
            zones.Sort((a, b) =>
            {
                int c = AudienceOf(a).Count.CompareTo(AudienceOf(b).Count);
                return c != 0 ? c : order[a].CompareTo(order[b]);
            });
            var used = new HashSet<string>();
            foreach (var z in zones)
            {
                string other = "";
                foreach (var m in AudienceOf(z)) if (m != userId) { other = m; break; }
                string label = z.kind == MZZoneKind.Private && z.owner == userId ? "Only you"
                    : (string.IsNullOrEmpty(z.title) ? ZoneTitleFor(userId, z) : z.title);
                if (!used.Add(label)) label = label + " (" + ZoneTitleFor(userId, z) + ")";
                list.Add(new MZShareChoice { label = label, zoneId = z.id, kind = z.kind, userId = other });
            }
            return list;
        }

        /// <summary>
        /// The values a user may copy into one of their windows ("Change to"): each different value of the fact from
        /// another window the user can view (their own, or one shared with them), leaving out the window's own value.
        /// It never lists a value from a window the user cannot see. The first window with a value names it.
        /// </summary>
        public List<MZSourceOption> ValueOptions(string userId, string appId, string key)
        {
            var list = new List<MZSourceOption>();
            var app = App(appId);
            var own = app != null ? app.Fact(key) : null;
            if (app == null || string.IsNullOrEmpty(key)) return list;
            foreach (var other in data.apps)
            {
                if (other.id == appId || !CanView(userId, other)) continue;
                var f = other.Fact(key);
                if (f == null || float.IsInfinity(f.number) || float.IsNaN(f.number)) continue;
                if (own != null && MZNumber.Same(own.number, f.number)) continue;
                bool seen = false;
                foreach (var o in list) if (MZNumber.Same(o.number, f.number)) { seen = true; break; }
                if (seen) continue;
                list.Add(new MZSourceOption { appId = other.id, label = other.title, number = f.number, text = f.text });
            }
            return list;
        }

        // ------------------------------------------------------------------ the simple demo: zone settings

        /// <summary>
        /// In the simple demo every zone is the same kind of thing: a group of cells with a list of people who can
        /// see it and one person who manages it. The kind is only derived from the members, so the rest of the model
        /// (visibility, sharing events, the agent) keeps working: one member is Private, everyone is Team, and any
        /// other group is Pair.
        /// </summary>
        public MZZoneKind KindForMembers(int memberCount) =>
            memberCount <= 1 ? MZZoneKind.Private : (memberCount >= data.users.Count ? MZZoneKind.Team : MZZoneKind.Pair);

        /// <summary>Who manages a zone. A zone with no controller set is managed by its private owner, if it has one.</summary>
        public string ControllerOf(MZZone zone)
        {
            if (zone == null || zone.isTray) return "";
            if (!string.IsNullOrEmpty(zone.controller)) return zone.controller;
            return zone.kind == MZZoneKind.Private ? zone.owner ?? "" : "";
        }

        /// <summary>
        /// Changes who can see a zone. Only the zone's manager can do it, the manager always stays in the list, and
        /// every member must be a user. A person who leaves the list takes their own windows out of the zone: each one
        /// moves to the first free cell of a zone that only that person can see. If there is no room for one of
        /// them, nothing changes.
        /// </summary>
        public MZZoneEdit SetZoneMembers(string actorId, string zoneId, IList<string> members)
        {
            var zone = Zone(zoneId);
            if (zone == null) return MZZoneEdit.NoSuchZone;
            if (ControllerOf(zone) != actorId) return MZZoneEdit.NotController;
            var next = new List<string>();
            foreach (var u in data.users) if (members != null && members.Contains(u.id)) next.Add(u.id);
            if (!next.Contains(actorId)) return MZZoneEdit.ControllerMustStay;
            if (next.Count == AudienceOf(zone).Count && next.TrueForAll(m => AudienceOf(zone).Contains(m))) return MZZoneEdit.NoChange;

            // Windows of people who leave go to a zone only their owner can see.
            var moves = new List<KeyValuePair<string, MZZone>>();
            var taken = new Dictionary<MZZone, int>();
            foreach (var appId in zone.AppIds())
            {
                var app = App(appId);
                if (app == null || next.Contains(app.owner)) continue;
                MZZone home = null;
                foreach (var z in data.zones)
                {
                    if (z == zone || z.kind != MZZoneKind.Private || z.owner != app.owner) continue;
                    int used; taken.TryGetValue(z, out used);
                    int free = 0;
                    foreach (var c in z.cells) if (MZIds.IsEmpty(c)) free++;
                    if (free - used > 0) { home = z; taken[z] = used + 1; break; }
                }
                if (home == null) return MZZoneEdit.NoRoomForWindows;
                moves.Add(new KeyValuePair<string, MZZone>(appId, home));
            }

            var before = AudienceOf(zone);
            zone.members.Clear();
            zone.members.AddRange(next);
            zone.kind = KindForMembers(next.Count);
            zone.owner = zone.kind == MZZoneKind.Private ? next[0] : "";
            if (string.IsNullOrEmpty(zone.controller)) zone.controller = actorId;

            foreach (var m in moves)
            {
                var app = App(m.Key);
                int fromCell = zone.IndexOf(m.Key);
                Place(app, zone, fromCell, m.Value, m.Value.FirstEmptyCell(), app.owner, false);
            }

            data.log.Add(StoryTime, UserName(actorId) + " changed who can see a zone: " + JoinNames(next), "zone", new List<string>());
            // Every window in the zone is now shared with a different group, so the agent checks them again.
            foreach (var appId in zone.AppIds())
            {
                var app = App(appId);
                bool wider = next.Count > before.Count;
                Raise(new MZEvent { kind = zone.kind == MZZoneKind.Private ? MZEventKind.AppUnshared : (wider ? MZEventKind.AppShared : MZEventKind.AppMoved),
                    actorId = actorId, appId = appId, zoneId = zone.id, fromZoneId = zone.id, cell = zone.IndexOf(appId) });
            }
            Raise(new MZEvent { kind = MZEventKind.ZoneSettingChanged, actorId = actorId, zoneId = zone.id, fromZoneId = zone.id, cell = -1 });
            return MZZoneEdit.Ok;
        }

        /// <summary>Hands a zone to another person who can see it. Only the current manager can do it.</summary>
        public MZZoneEdit SetZoneController(string actorId, string zoneId, string newController)
        {
            var zone = Zone(zoneId);
            if (zone == null) return MZZoneEdit.NoSuchZone;
            if (ControllerOf(zone) != actorId) return MZZoneEdit.NotController;
            if (!IsUser(newController) || !CanSee(newController, zone)) return MZZoneEdit.NotMember;
            if (newController == actorId) return MZZoneEdit.NoChange;
            zone.controller = newController;
            data.log.Add(StoryTime, UserName(actorId) + " gave " + UserName(newController) + " control of a zone", "zone", Audience(zone));
            Raise(new MZEvent { kind = MZEventKind.ZoneSettingChanged, actorId = actorId, zoneId = zone.id, fromZoneId = zone.id, cell = -1 });
            return MZZoneEdit.Ok;
        }

        /// <summary>
        /// Changes a zone's template. Only the manager can do it, and the new template needs a cell for every
        /// window in the zone. The windows keep their order and fill the cells from the first one.
        /// </summary>
        public MZZoneEdit SetZoneTemplate(string actorId, string zoneId, MZTemplate template)
        {
            var zone = Zone(zoneId);
            if (zone == null) return MZZoneEdit.NoSuchZone;
            if (ControllerOf(zone) != actorId) return MZZoneEdit.NotController;
            if (zone.template == template) return MZZoneEdit.NoChange;
            var filled = new List<string>();
            foreach (var c in zone.cells) if (!MZIds.IsEmpty(c)) filled.Add(c);
            int n = template.CellCount();
            if (filled.Count > n) return MZZoneEdit.TooManyWindows;
            zone.template = template;
            zone.cells.Clear();
            for (int i = 0; i < n; i++) zone.cells.Add(i < filled.Count ? filled[i] : "");
            Raise(new MZEvent { kind = MZEventKind.ZoneSettingChanged, actorId = actorId, zoneId = zone.id, fromZoneId = zone.id, cell = -1 });
            return MZZoneEdit.Ok;
        }

        /// <summary>
        /// Creates a zone that only its creator can see and that the creator manages, with DuoZone's 2x2 template.
        /// The creator then shares it, changes its layout, or hands it on with the zone's settings. Returns the zone.
        /// </summary>
        public MZZone CreateZone(string actorId, string title = null)
        {
            if (!IsUser(actorId)) return null;
            int n = 1;
            while (Zone("zone_" + n) != null) n++;
            var z = MZZone.Create("zone_" + n, string.IsNullOrEmpty(title) ? "Zone " + n : title, MZZoneKind.Private, MZTemplate.T2x2, actorId, new[] { actorId });
            z.controller = actorId;
            data.zones.Add(z);
            Raise(new MZEvent { kind = MZEventKind.ZoneSettingChanged, actorId = actorId, zoneId = z.id, fromZoneId = z.id, cell = -1 });
            return z;
        }

        /// <summary>
        /// The spatial system (Part 1): takes a window out of its zone, so it floats in the room and only its owner
        /// sees it. Only the owner can do it. Returns false when the window is not in a zone.
        /// </summary>
        public bool Release(string actorId, string appId)
        {
            var app = App(appId);
            var zone = ZoneOf(appId);
            if (app == null || zone == null || app.owner != actorId) return false;
            int cell = zone.IndexOf(appId);
            zone.cells[cell] = "";
            ClearHiddenViews(app);
            Raise(new MZEvent { kind = zone.kind == MZZoneKind.Private ? MZEventKind.AppMoved : MZEventKind.AppUnshared,
                actorId = actorId, appId = appId, zoneId = "", fromZoneId = zone.id, cell = -1 });
            return true;
        }

        /// <summary>What a person sees when a zone setting cannot change, or null when it changed or nothing changed.</summary>
        public string ZoneEditMessage(MZZoneEdit r, MZZone zone)
        {
            switch (r)
            {
                case MZZoneEdit.NotController: return "Only " + UserName(ControllerOf(zone)) + " can change this zone.";
                case MZZoneEdit.ControllerMustStay: return "You manage this zone, so you stay in it. Give control to someone else first.";
                case MZZoneEdit.NoRoomForWindows: return "There is no free cell to take their windows back.";
                case MZZoneEdit.TooManyWindows: return "This layout has too few cells for the windows here.";
                case MZZoneEdit.NotMember: return "Only someone who can see this zone can manage it.";
                default: return null;
            }
        }

        // ------------------------------------------------------------------ moves (4.5, 4.7)

        /// <summary>
        /// Moves an app. Only the owner can move it, never into another person's private zone, never into a zone
        /// the actor cannot see. A cell below 0 picks the next free cell. Dropping on your own app in the same zone swaps them.
        /// </summary>
        public MoveResult TryMove(string actorId, string appId, string zoneId, int cell)
        {
            var r = ValidateMove(actorId, appId, zoneId, ref cell, out var app, out var zone, out var from, out int fromCell);
            if (r != MoveResult.Ok) return r;

            string occupant = zone.CellAt(cell);
            if (!MZIds.IsEmpty(occupant))
            {
                // ValidateMove allows a taken cell only for a swap with the actor's own window in the same zone.
                zone.cells[fromCell] = occupant;
                zone.cells[cell] = appId;
                if (zone.kind != MZZoneKind.Private)
                    data.log.Add(StoryTime, UserName(actorId) + " moved " + app.title + " to cell " + (cell + 1) + " of " + ZoneLabel(zone), "move", Audience(zone));
                Raise(new MZEvent { kind = MZEventKind.AppMoved, actorId = actorId, appId = appId, zoneId = zone.id, fromZoneId = zone.id, cell = cell });
                return MoveResult.Ok;
            }

            Place(app, from, fromCell, zone, cell, actorId, true);
            return MoveResult.Ok;
        }

        /// <summary>
        /// What TryMove would return for the same arguments, without changing anything. Views use it to decide
        /// which cell to highlight while a window is dragged.
        /// </summary>
        public MoveResult CheckMove(string actorId, string appId, string zoneId, int cell) =>
            ValidateMove(actorId, appId, zoneId, ref cell, out _, out _, out _, out _);

        /// <summary>The move rules shared by TryMove and CheckMove. A cell below 0 becomes the next free cell.</summary>
        MoveResult ValidateMove(string actorId, string appId, string zoneId, ref int cell,
            out MZApp app, out MZZone zone, out MZZone from, out int fromCell)
        {
            from = null;
            fromCell = -1;
            zone = null;
            app = App(appId);
            if (app == null) return MoveResult.NoSuchApp;
            zone = Zone(zoneId);
            if (zone == null) return MoveResult.NoSuchZone;
            if (app.owner != actorId) return MoveResult.NotOwner;
            if (zone.kind == MZZoneKind.Private && zone.owner != actorId) return MoveResult.ForeignPrivateZone;
            if (zone.kind == MZZoneKind.Plan) return MoveResult.PlanZone;
            if (!CanSee(actorId, zone)) return MoveResult.CannotSeeZone;
            if (cell >= zone.cells.Count) return MoveResult.BadCell;

            from = ZoneOf(appId);
            fromCell = from != null ? from.IndexOf(appId) : -1;
            if (cell < 0)
            {
                if (from == zone) return MoveResult.NoChange;
                cell = zone.FirstEmptyCell();
                if (cell < 0) return MoveResult.ZoneFull;
            }
            if (from == zone && fromCell == cell) return MoveResult.NoChange;

            string occupant = zone.CellAt(cell);
            if (MZIds.IsEmpty(occupant)) return MoveResult.Ok;
            var other = MZIds.IsView(occupant) ? null : App(occupant);
            return from == zone && other != null && other.owner == actorId ? MoveResult.Ok : MoveResult.CellTaken;
        }

        /// <summary>Puts an app into a cell, writes the public log line, and raises the share, unshare, or move event.</summary>
        void Place(MZApp app, MZZone from, int fromCell, MZZone to, int toCell, string actorId, bool log)
        {
            if (from != null && fromCell >= 0) from.cells[fromCell] = "";
            to.cells[toCell] = app.id;
            ClearHiddenViews(app);

            bool wasPublic = from != null && from.kind != MZZoneKind.Private;
            bool nowPublic = to.kind != MZZoneKind.Private;
            MZEventKind kind;
            if (from == to) kind = MZEventKind.AppMoved;
            else if (nowPublic) kind = MZEventKind.AppShared;
            else if (wasPublic) kind = MZEventKind.AppUnshared;
            else kind = MZEventKind.AppMoved;

            if (log)
            {
                string who = UserName(actorId);
                if (kind == MZEventKind.AppShared)
                    data.log.Add(StoryTime, who + " shared " + app.title + " into " + ZoneLabel(to) + ", cell " + (toCell + 1), "share", Audience(to));
                else if (kind == MZEventKind.AppUnshared)
                    data.log.Add(StoryTime, who + " unshared " + app.title, "unshare", Audience(from));
                else if (nowPublic)
                    data.log.Add(StoryTime, who + " moved " + app.title + " to cell " + (toCell + 1) + " of " + ZoneLabel(to), "move", Audience(to));
            }

            Raise(new MZEvent { kind = kind, actorId = actorId, appId = app.id, zoneId = to.id, fromZoneId = from != null ? from.id : "", cell = toCell });
        }

        /// <summary>A view of an app may exist only while every teammate can see the app. Otherwise the view is removed.</summary>
        void ClearHiddenViews(MZApp app)
        {
            if (IsVisibleToAll(app)) return;
            string v = MZIds.ViewOf(app.id);
            foreach (var z in data.zones)
                for (int i = 0; i < z.cells.Count; i++)
                    if (z.cells[i] == v) z.cells[i] = "";
        }

        /// <summary>Who may read a log line about a zone. Empty means everyone.</summary>
        List<string> Audience(MZZone zone)
        {
            if (zone == null) return new List<string>();
            switch (zone.kind)
            {
                case MZZoneKind.Private: return new List<string> { zone.owner };
                case MZZoneKind.Pair: return new List<string>(zone.members);
                default: return new List<string>();
            }
        }

        // ------------------------------------------------------------------ comparison zones

        /// <summary>
        /// Opens a 1x3 comparison zone. Cell 1 gets the owner's app (it is shared), cell 2 a read-only view of
        /// the public app, and cell 3 stays empty for a source. If a comparison zone for the topic is already open,
        /// the owner's app joins it. Returns null when the owner's app cannot move.
        /// </summary>
        public MZZone OpenComparison(string topicKey, string requesterId, MZApp ownerApp, MZApp publicApp)
        {
            if (ownerApp == null || ownerApp.owner != requesterId || !IsUser(requesterId) || string.IsNullOrEmpty(topicKey)) return null;
            // One comparison zone at a time: the layout has one place for it, and two would hide each other's windows.
            if (ComparisonBlocking(topicKey) != null) return null;
            using (Batch())
            {
                var existing = ComparisonFor(topicKey);
                if (existing != null)
                {
                    if (existing.IndexOf(ownerApp.id) >= 0) return existing;
                    var r = TryMove(requesterId, ownerApp.id, existing.id, -1);
                    return r == MoveResult.Ok ? existing : null;
                }

                var members = new List<string>();
                foreach (var u in data.users) members.Add(u.id);
                var zone = MZZone.Create(MZIds.ComparisonPrefix + (data.nextComparison + 1), "Compare: " + MZWording.TopicLabel(topicKey),
                    MZZoneKind.Comparison, MZTemplate.T1x3, "", members);
                zone.openedByMediator = true;
                zone.topicKey = topicKey;
                zone.mediatorSetting = MZMediatorSetting.Read;
                if (publicApp != null && publicApp != ownerApp && IsVisibleToAll(publicApp))
                    zone.cells[1] = MZIds.ViewOf(publicApp.id);

                data.zones.Add(zone);
                var opened = data.log.Add(StoryTime, "The mediator opened " + ZoneLabel(zone) + " when " + UserName(requesterId) + " asked to compare", "comparison");
                var res = TryMove(requesterId, ownerApp.id, zone.id, 0);
                if (res != MoveResult.Ok)
                {
                    data.zones.Remove(zone);
                    data.log.entries.Remove(opened);
                    return null;
                }
                data.nextComparison++;
                Raise(new MZEvent { kind = MZEventKind.ComparisonOpened, actorId = requesterId, zoneId = zone.id, topicKey = topicKey, appId = ownerApp.id });
                return zone;
            }
        }

        /// <summary>Closes a comparison zone and returns the shared windows in it to their owners' private zones.</summary>
        public bool CloseComparison(string zoneId, string actorId)
        {
            var zone = Zone(zoneId);
            if (zone == null || zone.kind != MZZoneKind.Comparison || !IsUser(actorId)) return false;
            using (Batch())
            {
                data.log.Add(StoryTime, UserName(actorId) + " closed " + ZoneLabel(zone) + ". Shared windows went back to their owners.", "comparison");
                for (int i = 0; i < zone.cells.Count; i++)
                {
                    string c = zone.cells[i];
                    if (MZIds.IsEmpty(c) || MZIds.IsView(c)) { zone.cells[i] = ""; continue; }
                    var app = App(c);
                    var home = app != null ? PrivateZoneOf(app.owner) : null;
                    if (home == null) { zone.cells[i] = ""; continue; }
                    int cell = home.FirstEmptyCell();
                    if (cell < 0) { home.cells.Add(""); cell = home.cells.Count - 1; }
                    Place(app, zone, i, home, cell, app.owner, false);
                }
                data.zones.Remove(zone);
                Raise(new MZEvent { kind = MZEventKind.ComparisonClosed, actorId = actorId, zoneId = zone.id, topicKey = zone.topicKey });
            }
            return true;
        }

        /// <summary>
        /// "Settled": drafts a decision from the source in cell 3, or from another source in the zone,
        /// or from the agreed value. Returns the decision (the existing one when already settled).
        /// </summary>
        public MZDecision SettleComparison(string zoneId, string actorId)
        {
            var zone = Zone(zoneId);
            if (zone == null || zone.kind != MZZoneKind.Comparison || !IsUser(actorId)) return null;
            if (zone.settled) return data.plan.Decision(zone.decisionId);
            using (Batch())
            {
                string key = zone.topicKey;
                MZApp source = SettleSource(zone);

                MZDecision d;
                if (source != null)
                {
                    var f = source.Fact(key);
                    d = CreateDecision(key, f.number, f.kind == MZFactKind.Limit, f.text, source.title, source.id, actorId, zone.id);
                }
                else
                {
                    MZFact agreed = null;
                    bool allSame = true;
                    foreach (var c in zone.cells)
                    {
                        var a = App(MZIds.AppInCell(c));
                        var f = a != null ? a.Fact(key) : null;
                        if (f == null) continue;
                        if (agreed == null) agreed = f;
                        else if (!MZNumber.Same(agreed.number, f.number)) allSame = false;
                    }
                    // With no source and no agreement, the value of the public window (cell 2) is used.
                    var view = App(MZIds.AppInCell(zone.CellAt(1)));
                    if (!allSame && view != null && view.HasFact(key)) agreed = view.Fact(key);
                    if (agreed == null) return null;
                    d = CreateDecision(key, agreed.number, agreed.kind == MZFactKind.Limit,
                        MZWording.DefaultPhrase(key, agreed.number, agreed.text), "Agreed in the comparison zone", "", actorId, zone.id);
                }

                zone.settled = true;
                zone.decisionId = d.id;
                data.log.Add(StoryTime, UserName(actorId) + " marked " + ZoneLabel(zone) + " settled", "comparison");
                Raise(new MZEvent { kind = MZEventKind.ComparisonSettled, actorId = actorId, zoneId = zone.id, topicKey = key, decisionId = d.id });
                return d;
            }
        }

        /// <summary>
        /// The source window "Settle with this source" uses: a Source window in cell 3, or else any Source window in
        /// the zone (a view counts). A Work window never decides, even in cell 3. Null when the zone holds no source.
        /// </summary>
        public MZApp SettleSource(MZZone zone)
        {
            if (zone == null || zone.kind != MZZoneKind.Comparison) return null;
            string key = zone.topicKey;
            var third = App(MZIds.AppInCell(zone.CellAt(2)));
            if (third != null && third.IsSource && third.HasFact(key)) return third;
            foreach (var c in zone.cells)
            {
                var a = App(MZIds.AppInCell(c));
                if (a != null && a.IsSource && a.HasFact(key)) return a;
            }
            return null;
        }

        /// <summary>"We'll handle it": the team takes the topic on, so the mediator holds further cards on it.</summary>
        public bool HandleComparison(string zoneId, string actorId)
        {
            var zone = Zone(zoneId);
            if (zone == null || zone.kind != MZZoneKind.Comparison || !IsUser(actorId) || zone.handledByTeam) return false;
            zone.handledByTeam = true;
            data.log.Add(StoryTime, UserName(actorId) + " said the team will handle " + MZWording.TopicLabel(zone.topicKey), "comparison");
            Raise(new MZEvent { kind = MZEventKind.ComparisonHandled, actorId = actorId, zoneId = zone.id, topicKey = zone.topicKey });
            return true;
        }

        /// <summary>Stores the options the mediator listed for a Limit topic. Called by MZMediator.AskForOptions.</summary>
        public bool SetComparisonOptions(string zoneId, IEnumerable<string> options, string actorId)
        {
            var zone = Zone(zoneId);
            if (zone == null || zone.kind != MZZoneKind.Comparison) return false;
            zone.options.Clear();
            if (options != null) zone.options.AddRange(options);
            data.log.Add(StoryTime, "The mediator listed options for " + MZWording.TopicLabel(zone.topicKey) + " when " + UserName(actorId) + " asked", "comparison");
            Raise(new MZEvent { kind = MZEventKind.OptionsPosted, actorId = actorId, zoneId = zone.id, topicKey = zone.topicKey });
            return true;
        }

        // ------------------------------------------------------------------ talk and edits

        /// <summary>Adds a public transcript line. A tag such as "need:ta.notes" lets the mediator react.</summary>
        public void Say(string userId, string text, string tag)
        {
            data.log.AddSpoken(StoryTime, userId, text, tag);
            Raise(new MZEvent { kind = MZEventKind.Said, actorId = userId, text = text, tag = tag ?? "" });
        }

        /// <summary>Edits a fact on an app (owner only) and updates the display line that carries it.</summary>
        public bool SetFact(string appId, string key, float number, string text, string actorId)
        {
            var app = App(appId);
            if (app == null || string.IsNullOrEmpty(key) || app.owner != actorId) return false;
            var f = app.Fact(key);
            if (f != null && MZNumber.Same(f.number, number) && f.text == text) return true;
            if (f == null)
            {
                f = new MZFact(key, MZFactKind.Value, number, text, app.IsSource, "");
                app.facts.Add(f);
            }
            f.number = number;
            f.text = text;
            var line = app.LineFor(key);
            if (line != null) line.text = text;
            else app.AddLine(text, key);
            app.lastChanged = StoryTime;
            app.lastChangedKey = key;

            var zone = ZoneOf(appId);
            if (zone != null && zone.kind != MZZoneKind.Private)
                data.log.Add(StoryTime, UserName(actorId) + " changed " + app.title, "change", Audience(zone));
            Raise(new MZEvent { kind = MZEventKind.AppChanged, actorId = actorId, appId = appId, zoneId = zone != null ? zone.id : "", topicKey = key, text = text });
            return true;
        }

        /// <summary>Adds a field to a Template app (owner only), for example form.groupSize.</summary>
        public bool AddField(string appId, string fieldKey, string actorId)
        {
            var app = App(appId);
            if (app == null || string.IsNullOrEmpty(fieldKey) || app.owner != actorId || app.kind != MZAppKind.Template) return false;
            if (app.HasField(fieldKey)) return true;
            app.fields.Add(fieldKey);
            app.AddLine(MZWording.FieldLabel(fieldKey), fieldKey);
            app.lastChanged = StoryTime;
            app.lastChangedKey = fieldKey;
            var zone = ZoneOf(appId);
            if (zone != null && zone.kind != MZZoneKind.Private)
                data.log.Add(StoryTime, UserName(actorId) + " changed " + app.title, "change", Audience(zone));
            Raise(new MZEvent { kind = MZEventKind.AppChanged, actorId = actorId, appId = appId, zoneId = zone != null ? zone.id : "", topicKey = fieldKey });
            return true;
        }

        /// <summary>Changes a zone's mediator setting. Private zones: owner only. Other zones: any member who can see it.</summary>
        public bool SetMediatorSetting(string zoneId, MZMediatorSetting setting, string actorId)
        {
            var zone = Zone(zoneId);
            if (zone == null || !IsUser(actorId)) return false;
            if (zone.kind == MZZoneKind.Private ? zone.owner != actorId : !CanSee(actorId, zone)) return false;
            if (zone.mediatorSetting == setting) return true;
            zone.mediatorSetting = setting;
            if (zone.kind != MZZoneKind.Private)
                data.log.Add(StoryTime, UserName(actorId) + " set the mediator to " + setting + " in " + ZoneLabel(zone), "setting", Audience(zone));
            Raise(new MZEvent { kind = MZEventKind.ZoneSettingChanged, actorId = actorId, zoneId = zone.id, text = setting.ToString() });
            return true;
        }

        // ------------------------------------------------------------------ plan (4.6)

        /// <summary>One person confirms the plan. When everyone has, planConfirmed becomes true.</summary>
        public bool ConfirmPlan(string userId)
        {
            if (!IsUser(userId) || data.plan.confirmedBy.Contains(userId)) return false;
            data.plan.confirmedBy.Add(userId);
            bool complete = data.plan.confirmedBy.Count >= data.users.Count;
            if (complete) data.plan.planConfirmed = true;
            // One running line: "Plan confirmed by 2 of 3" replaces "1 of 3", and the last one says everyone confirmed.
            data.log.AddOrReplace(StoryTime, complete ? "Everyone confirmed the plan" : "Plan confirmed by " + data.plan.confirmedBy.Count + " of " + data.users.Count, "plan", "confirm:plan");
            Raise(new MZEvent { kind = MZEventKind.PlanConfirmed, actorId = userId, complete = complete });
            return true;
        }

        public MZPlanItem AddPlanItem(string text, string source, bool accepted, string actorId, string requiredField = "")
        {
            var item = new MZPlanItem
            {
                id = "plan_" + (++data.nextPlanItem), text = text ?? "", source = source ?? "", accepted = accepted,
                owner = "", status = MZStepStatus.ToDo, requiredField = requiredField ?? ""
            };
            data.plan.items.Add(item);
            if (IsUser(actorId))
            {
                data.log.Add(StoryTime, UserName(actorId) + " added a plan line: " + item.text, "plan");
                Raise(new MZEvent { kind = MZEventKind.PlanItemChanged, actorId = actorId, itemId = item.id });
            }
            return item;
        }

        public bool AcceptPlanItem(string itemId, string actorId)
        {
            var item = data.plan.Item(itemId);
            if (item == null || !IsUser(actorId) || item.accepted) return false;
            item.accepted = true;
            data.log.Add(StoryTime, UserName(actorId) + " accepted the plan line: " + item.text, "plan");
            Raise(new MZEvent { kind = MZEventKind.PlanItemChanged, actorId = actorId, itemId = item.id });
            return true;
        }

        public bool ClaimPlanItem(string itemId, string actorId)
        {
            var item = data.plan.Item(itemId);
            if (item == null || !IsUser(actorId) || !string.IsNullOrEmpty(item.owner)) return false;
            item.owner = actorId;
            data.log.Add(StoryTime, UserName(actorId) + " took the plan line: " + item.text, "plan");
            Raise(new MZEvent { kind = MZEventKind.PlanItemChanged, actorId = actorId, itemId = item.id });
            return true;
        }

        public bool SetPlanItemStatus(string itemId, MZStepStatus status, string actorId)
        {
            var item = data.plan.Item(itemId);
            if (item == null || !IsUser(actorId) || item.status == status) return false;
            item.status = status;
            data.log.Add(StoryTime, UserName(actorId) + " marked " + item.text + " as " + status, "plan");
            Raise(new MZEvent { kind = MZEventKind.PlanItemChanged, actorId = actorId, itemId = item.id });
            return true;
        }

        // ------------------------------------------------------------------ decisions (4.6, 4.8)

        /// <summary>Drafts a decision from a source app that every teammate can see. Returns null otherwise.</summary>
        public MZDecision DraftDecision(string topicKey, string sourceAppId, string actorId)
        {
            var src = App(sourceAppId);
            if (src == null || !IsUser(actorId) || !IsVisibleToAll(src)) return null;
            var f = src.Fact(topicKey);
            if (f == null) return null;
            using (Batch())
                return CreateDecision(topicKey, f.number, f.kind == MZFactKind.Limit, f.text, src.title, src.id, actorId, "");
        }

        MZDecision CreateDecision(string topicKey, float value, bool isLimit, string text, string source, string sourceAppId, string actorId, string zoneId)
        {
            var d = new MZDecision
            {
                id = "dec_" + (++data.nextDecision), topicKey = topicKey, value = value, isLimit = isLimit,
                text = text ?? "", source = source ?? "", sourceAppId = sourceAppId ?? "", zoneId = zoneId ?? ""
            };
            // The steps are the Work windows every teammate can see that state the fact differently.
            foreach (var app in data.apps)
            {
                if (app.role != MZAppRole.Work || !IsUser(app.owner) || !IsVisibleToAll(app)) continue;
                var g = app.Fact(topicKey);
                if (g == null || !DecisionDisagrees(d, g)) continue;
                d.steps.Add(new MZDecisionStep { text = "Update " + app.title, appId = app.id, owner = "", done = false });
            }
            data.plan.decisions.Add(d);
            data.log.Add(StoryTime, UserName(actorId) + " drafted a decision: " + d.text, "decision");
            Raise(new MZEvent { kind = MZEventKind.DecisionDrafted, actorId = actorId, decisionId = d.id, topicKey = topicKey });
            return d;
        }

        /// <summary>True when a fact does not match a decision (for a limit: the value is above it).</summary>
        public static bool DecisionDisagrees(MZDecision d, MZFact g)
        {
            if (d == null || g == null) return false;
            if (d.isLimit) return g.kind == MZFactKind.Value && g.number > d.value + MZNumber.Epsilon;
            return !MZNumber.Same(g.number, d.value);
        }

        /// <summary>"Confirm" for one user. The display counts confirmations and never names who is missing.</summary>
        public bool ConfirmDecision(string decisionId, string userId)
        {
            var d = data.plan.Decision(decisionId);
            if (d == null || !IsUser(userId) || d.confirmedBy.Contains(userId)) return false;
            d.confirmedBy.Add(userId);
            bool complete = d.confirmedBy.Count >= data.users.Count;
            string topic = MZWording.TopicLabel(d.topicKey);
            data.log.AddOrReplace(StoryTime, complete ? "Everyone confirmed the decision on " + topic : "Decision on " + topic + ": " + d.ConfirmationText(data.users.Count),
                "decision", "confirm:" + d.id);
            Raise(new MZEvent { kind = MZEventKind.DecisionConfirmed, actorId = userId, decisionId = d.id, topicKey = d.topicKey, complete = complete });
            return true;
        }

        /// <summary>"Mine" on a step: only the owner of the step's window can claim it.</summary>
        public bool ClaimStep(string decisionId, int stepIndex, string actorId)
        {
            var d = data.plan.Decision(decisionId);
            if (d == null || stepIndex < 0 || stepIndex >= d.steps.Count) return false;
            var step = d.steps[stepIndex];
            var app = App(step.appId);
            if (app == null || app.owner != actorId || !string.IsNullOrEmpty(step.owner)) return false;
            step.owner = actorId;
            data.log.Add(StoryTime, UserName(actorId) + " took the step: " + step.text, "decision");
            Raise(new MZEvent { kind = MZEventKind.StepClaimed, actorId = actorId, decisionId = d.id, appId = app.id, topicKey = d.topicKey, cell = stepIndex });
            return true;
        }

        /// <summary>"Done" on a claimed step: applies the decided value to the window with SetFact.</summary>
        public bool CompleteStep(string decisionId, int stepIndex, string actorId)
        {
            var d = data.plan.Decision(decisionId);
            if (d == null || stepIndex < 0 || stepIndex >= d.steps.Count) return false;
            var step = d.steps[stepIndex];
            if (step.done || step.owner != actorId) return false;
            var app = App(step.appId);
            if (app == null) return false;
            using (Batch())
            {
                if (!SetFact(app.id, d.topicKey, d.value, MZWording.Phrase(app, d.topicKey, d.value, d.text), actorId)) return false;
                step.done = true;
                data.log.Add(StoryTime, UserName(actorId) + " finished the step: " + step.text, "decision");
                Raise(new MZEvent { kind = MZEventKind.StepDone, actorId = actorId, decisionId = d.id, appId = app.id, topicKey = d.topicKey, cell = stepIndex });
            }
            return true;
        }

        // ------------------------------------------------------------------ story time

        /// <summary>Moves story time forward (never back). Reaching 40% raises ProgressCheckDue for the mediator.</summary>
        public void AdvanceStoryTime(int minute)
        {
            minute = Mathf.Clamp(minute, 0, StoryLengthMinutes);
            if (minute <= data.storyMinute) return;
            using (Batch())
            {
                data.storyMinute = minute;
                Raise(new MZEvent { kind = MZEventKind.TimeChanged });
                if (minute >= ProgressCheckMinute && !data.plan.progressCheckShown)
                    Raise(new MZEvent { kind = MZEventKind.ProgressCheckDue });
            }
        }

        /// <summary>Shows the progress check note at the top of the plan window. Called by the mediator.</summary>
        public bool PostProgressCheck()
        {
            if (data.plan.progressCheckShown) return false;
            data.plan.progressCheckShown = true;
            // The note is a snapshot: it says when it was posted and keeps the counts of that moment.
            data.plan.progressCheckText = ProgressCheckText();
            data.plan.progressCheckAt = StoryTime;
            data.log.Add(StoryTime, "The mediator posted a progress check in the plan window", "plan");
            Raise(new MZEvent { kind = MZEventKind.ProgressCheckPosted, text = ProgressCheckText() });
            return true;
        }

        // ------------------------------------------------------------------ cards (used by MZMediator)

        internal string NextCardId() => "card_" + (++data.nextCard);

        internal void AddCard(MZCard card)
        {
            data.cards.Add(card);
            MarkChanged();
        }

        /// <summary>Raises Changed (coalesced inside a batch). The mediator calls it after it changes a card.</summary>
        public void NotifyChanged() => MarkChanged();

        // ------------------------------------------------------------------ events and batching

        /// <summary>Groups several changes so that Changed fires once at the end. Use with "using".</summary>
        public IDisposable Batch()
        {
            batchDepth++;
            return new BatchScope(this);
        }

        sealed class BatchScope : IDisposable
        {
            MZTeamState owner;
            public BatchScope(MZTeamState owner) { this.owner = owner; }
            public void Dispose()
            {
                if (owner == null) return;
                var s = owner;
                owner = null;
                s.EndBatch();
            }
        }

        void EndBatch()
        {
            batchDepth--;
            if (batchDepth > 0) return;
            batchDepth = 0;
            if (!pendingChanged) return;
            pendingChanged = false;
            Changed?.Invoke();
        }

        void MarkChanged()
        {
            if (batchDepth > 0) pendingChanged = true;
            else Changed?.Invoke();
        }

        void Raise(MZEvent e)
        {
            e.time = StoryTime;
            using (Batch())
            {
                EventRaised?.Invoke(e);
                MarkChanged();
            }
        }

        // ------------------------------------------------------------------ JSON

        public string ToJson() => ToJson(false);

        public string ToJson(bool pretty)
        {
            // Pack numbers as text explicitly, so infinity survives even if nested callbacks are skipped.
            foreach (var a in data.apps) foreach (var f in a.facts) f.OnBeforeSerialize();
            foreach (var d in data.plan.decisions) d.OnBeforeSerialize();
            foreach (var c in data.cards) c.OnBeforeSerialize();
            return JsonUtility.ToJson(data, pretty);
        }

        public static MZTeamState FromJson(string json)
        {
            var d = JsonUtility.FromJson<MZTeamData>(json);
            if (d != null)
            {
                if (d.apps != null) foreach (var a in d.apps) if (a.facts != null) foreach (var f in a.facts) f.OnAfterDeserialize();
                if (d.plan != null && d.plan.decisions != null) foreach (var dec in d.plan.decisions) dec.OnAfterDeserialize();
                if (d.cards != null) foreach (var c in d.cards) c.OnAfterDeserialize();
            }
            return new MZTeamState(d);
        }

        void Normalize()
        {
            if (data.users == null) data.users = new List<MZUser>();
            if (data.apps == null) data.apps = new List<MZApp>();
            if (data.zones == null) data.zones = new List<MZZone>();
            if (data.plan == null) data.plan = new MZPlan();
            if (data.log == null) data.log = new MZLog();
            if (data.cards == null) data.cards = new List<MZCard>();
            foreach (var z in data.zones)
            {
                if (z.members == null) z.members = new List<string>();
                if (z.options == null) z.options = new List<string>();
                z.EnsureCells();
            }
            foreach (var a in data.apps)
            {
                if (a.lines == null) a.lines = new List<MZLine>();
                if (a.facts == null) a.facts = new List<MZFact>();
                if (a.fields == null) a.fields = new List<string>();
                if (a.icon == null) a.icon = "";
                if (a.shortName == null) a.shortName = "";
                if (a.valueLabel == null) a.valueLabel = "";
                if (a.unit == null) a.unit = "";
            }
            foreach (var c in data.cards)
                if (c.buttons == null) c.buttons = new List<MZCardButton>();
        }
    }
}
