namespace MultiZone
{
    /// <summary>
    /// String ids for users, zones, apps, fact keys, and template fields.
    /// Cells in a zone hold either an app id, an empty string, or "view:" plus an app id.
    /// </summary>
    public static class MZIds
    {
        // Users. "team" owns the plan and Decisions windows.
        public const string Alice = "alice";
        public const string Bob = "bob";
        public const string Carol = "carol";
        public const string Team = "team";

        // Zones
        public const string PrivAlice = "priv_alice";
        public const string PrivBob = "priv_bob";
        public const string PrivCarol = "priv_carol";
        public const string TeamProject = "team_project";
        public const string PairBC = "pair_bc";
        // The simple demo has a pair zone for each two people (MZSimpleScenario).
        public const string PairAB = "pair_ab";
        public const string PairAC = "pair_ac";
        public const string PlanZone = "plan";
        /// <summary>The free system's "Your windows" tray.</summary>
        public const string Tray = "tray";
        public const string ComparisonPrefix = "cmp_";

        // Apps
        public const string CarolOutline = "carol_outline";
        public const string BobDemo = "bob_demo";
        public const string AliceEmail = "alice_email";
        public const string AliceSurvey = "alice_survey";
        public const string AliceSlides = "alice_slides";
        public const string AliceStyle = "alice_style";
        public const string BobRubric = "bob_rubric";
        public const string BobForm = "bob_form";
        public const string BobScreens = "bob_screens";
        public const string CarolScript = "carol_script";
        public const string CarolTa = "carol_ta";
        public const string CarolReport = "carol_report";
        // More windows in the simple demo, each shown as a screenshot of a work app.
        public const string AliceFigma = "alice_figma";
        public const string AliceCalendar = "alice_calendar";
        public const string BobCode = "bob_code";
        public const string BobGithub = "bob_github";
        public const string CarolChat = "carol_chat";
        public const string CarolSheet = "carol_sheet";
        public const string CourseSite = "course_site";
        public const string PlanWindow = "plan_window";
        public const string DecisionsWindow = "decisions_window";

        // Fact keys
        public const string TalkMinutes = "talk.minutes";
        public const string SurveyResponses = "survey.responses";
        public const string SlideCount = "slides.count";
        public const string TaNotes = "ta.notes";
        // Fact keys of the simple demo (MZSimpleScenario)
        public const string ScreenCount = "screens.count";
        public const string PageCount = "report.pages";

        // Template fields
        public const string FieldRoom = "form.room";
        public const string FieldDate = "form.date";
        public const string FieldTime = "form.time";
        public const string GroupSize = "form.groupSize";

        // Cell and tag prefixes
        public const string ViewPrefix = "view:";
        public const string NeedTagPrefix = "need:";

        public static readonly string[] UserIds = { Alice, Bob, Carol };

        public static string PrivateZoneOf(string userId) => "priv_" + userId;

        public static bool IsEmpty(string cell) => string.IsNullOrEmpty(cell);

        public static bool IsView(string cell) => !string.IsNullOrEmpty(cell) && cell.StartsWith(ViewPrefix, System.StringComparison.Ordinal);

        /// <summary>The app id a view cell points to, or null when the cell is not a view.</summary>
        public static string ViewTarget(string cell) => IsView(cell) ? cell.Substring(ViewPrefix.Length) : null;

        public static string ViewOf(string appId) => ViewPrefix + appId;

        /// <summary>The app id shown in a cell, whether the cell holds the app itself or a view of it.</summary>
        public static string AppInCell(string cell) => IsEmpty(cell) ? null : (IsView(cell) ? ViewTarget(cell) : cell);

        public static string NeedTag(string factKey) => NeedTagPrefix + factKey;
    }
}
