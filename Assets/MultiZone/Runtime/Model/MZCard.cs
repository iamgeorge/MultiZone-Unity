using System;
using System.Collections.Generic;
using UnityEngine;

namespace MultiZone
{
    public enum MZCardKind { Conflict, Share, PlanDrift, Question }

    /// <summary>
    /// Open cards show to their recipient. Done, Dismissed, and Snoozed follow a button press. Withdrawn means the
    /// mediator took the card back because what it quoted is no longer public to the recipient, or the two windows
    /// no longer disagree. A snoozed or withdrawn card opens again, with fresh text, when a new public event calls for it.
    /// </summary>
    public enum MZCardState { Open, Done, Dismissed, Snoozed, Withdrawn }

    [Serializable]
    public class MZCardButton
    {
        public string label;
        public string subtitle;
        /// <summary>
        /// The MZButtons label that the mediator acts on, so a button can read "Share with everyone" while it presses
        /// "Share now". Empty means the label is the action, as on every card of the full demo.
        /// </summary>
        public string action;

        public MZCardButton() { }

        public MZCardButton(string label, string subtitle = "", string action = "")
        {
            this.label = label;
            this.subtitle = subtitle ?? "";
            this.action = action ?? "";
        }

        /// <summary>What the mediator acts on: the action, or the label when the action is empty.</summary>
        public string Action => string.IsNullOrEmpty(action) ? label : action;
    }

    /// <summary>Button labels for cards, comparison zones, and the Decisions window. Views pass these to the mediator.</summary>
    public static class MZButtons
    {
        // Card buttons
        public const string CompareWithTeam = "Compare with team";
        public const string CompareSubtitle = "Shares your window with the team";
        public const string ChangeMine = "Change mine";
        public const string NotNow = "Not now";
        public const string NotAConflict = "Not a conflict";
        public const string ShareNow = "Share now";
        /// <summary>Dismisses a Share card. The window stays private.</summary>
        public const string Never = "Keep private";
        /// <summary>The PlanDrift card's version of "Change mine": it adds the missing field to the template.</summary>
        public const string AddTheField = "Add the field";
        public const string PlanIsWrong = "Plan is wrong";
        /// <summary>Closes the source picker that "Change mine" opened.</summary>
        public const string Cancel = "Cancel";

        // Comparison zone controls. The question in the zone's strip comes from MZWording.ComparisonQuestion.
        /// <summary>Settles the topic from the source window in the zone (cell 3 first). Shown when the zone holds a source.</summary>
        public const string Settled = "Settle with this source";
        /// <summary>Settles the topic on the value the windows agree on, or the value in cell 2. Shown when the zone holds no source.</summary>
        public const string SettleWithoutSource = "Settle without a source";
        public const string AskForOptions = "Ask the mediator for options";
        public const string WellHandleIt = "We'll handle it";
        public const string Close = "Close";

        // Decisions window controls ("Mine" and "Done" are also used on plan lines)
        public const string Confirm = "Confirm";
        public const string Mine = "Mine";
        public const string Done = "Done";

        // Plan window controls
        public const string ConfirmPlan = "Confirm plan";
        /// <summary>Accepts a gray plan line.</summary>
        public const string Accept = "Accept";
        /// <summary>Moves a claimed plan line from to do to in progress.</summary>
        public const string Start = "Start";
    }

    /// <summary>A mediator card. Only the recipient ever sees it.</summary>
    [Serializable]
    public class MZCard : ISerializationCallbackReceiver
    {
        /// <summary>The card header names the recipient, so a screenshot or a video says whose card it is.</summary>
        public static string HeaderFor(string recipientName) => "AI mediator. Only " + recipientName + " sees this.";

        public string id;
        public MZCardKind kind;
        public string recipient;
        /// <summary>The recipient's own window the card is about.</summary>
        public string anchorAppId;
        /// <summary>The public app it compares against (an app id, plan_window, decisions_window, or empty for a spoken line).</summary>
        public string otherAppId;
        public string topicKey;
        public string text;
        public List<MZCardButton> buttons = new List<MZCardButton>();
        public MZCardState state;
        /// <summary>For Share cards, the zone that "Share now" uses when no comparison zone is open for the topic.</summary>
        public string targetZoneId;
        /// <summary>True while the "Change mine" source picker replaces the buttons.</summary>
        public bool pickerOpen;
        /// <summary>The mediator rule (1 to 4) that produced the card.</summary>
        public int rule;
        public string createdAt;
        public string planItemId;
        public string decisionId;
        /// <summary>
        /// True when the card shows as a small tab. Each recipient has at most one full card at a time, so cards do
        /// not cover each other's evidence. A new card opens in full and folds the recipient's other cards into tabs.
        /// </summary>
        public bool collapsed;
        /// <summary>
        /// The simple demo: true once the recipient's bubble has shown the line. The agent's orb glows while the
        /// recipient has an open line that is not spoken yet. A line that comes back, or that the mediator writes
        /// again with the other template, is not spoken again.
        /// </summary>
        public bool spoken;
        /// <summary>
        /// The simple demo: the shared window's value when the card was first made. When the shared value changes, the
        /// line uses the "now ... still" template. Stored in JSON as text, like MZFact.number. NaN means none.
        /// </summary>
        [NonSerialized] public float firstOtherNumber = float.NaN;
        [SerializeField] string firstOtherNumberText;

        public void OnBeforeSerialize() { firstOtherNumberText = MZNumber.Encode(firstOtherNumber); }
        public void OnAfterDeserialize() { firstOtherNumber = string.IsNullOrEmpty(firstOtherNumberText) ? float.NaN : MZNumber.Decode(firstOtherNumberText); }

        public bool IsOpen => state == MZCardState.Open;

        public bool HasButton(string label)
        {
            foreach (var b in buttons) if (b.label == label) return true;
            return false;
        }

        public static List<MZCardButton> ButtonsFor(MZCardKind kind)
        {
            var list = new List<MZCardButton>();
            switch (kind)
            {
                case MZCardKind.Conflict:
                    list.Add(new MZCardButton(MZButtons.CompareWithTeam, MZButtons.CompareSubtitle));
                    list.Add(new MZCardButton(MZButtons.ChangeMine));
                    list.Add(new MZCardButton(MZButtons.NotNow));
                    list.Add(new MZCardButton(MZButtons.NotAConflict));
                    break;
                case MZCardKind.Share:
                    list.Add(new MZCardButton(MZButtons.ShareNow));
                    list.Add(new MZCardButton(MZButtons.NotNow));
                    list.Add(new MZCardButton(MZButtons.Never));
                    break;
                case MZCardKind.PlanDrift:
                    list.Add(new MZCardButton(MZButtons.AddTheField));
                    list.Add(new MZCardButton(MZButtons.PlanIsWrong));
                    list.Add(new MZCardButton(MZButtons.NotNow));
                    break;
                default:
                    list.Add(new MZCardButton(MZButtons.NotNow));
                    list.Add(new MZCardButton(MZButtons.Never));
                    break;
            }
            return list;
        }
    }

    /// <summary>One entry of the "Change mine" source picker.</summary>
    [Serializable]
    public class MZSourceOption
    {
        /// <summary>The app to take the value from, or decisions_window for a team decision.</summary>
        public string appId;
        public string label;
        public float number;
        public string text;
    }
}
