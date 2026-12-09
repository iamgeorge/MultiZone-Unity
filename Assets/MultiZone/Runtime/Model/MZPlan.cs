using System;
using System.Collections.Generic;
using UnityEngine;

namespace MultiZone
{
    public enum MZStepStatus { ToDo, Doing, Done }

    /// <summary>One plan line. A line that is not accepted shows gray.</summary>
    [Serializable]
    public class MZPlanItem
    {
        public string id;
        public string text;
        public string source;
        public bool accepted;
        /// <summary>The user who claimed it with "Mine", or empty.</summary>
        public string owner;
        public MZStepStatus status;
        /// <summary>A template field the plan requires, for example form.groupSize, or empty.</summary>
        public string requiredField;
    }

    /// <summary>A next step of a decision: change one window. The owner is empty until someone claims it.</summary>
    [Serializable]
    public class MZDecisionStep
    {
        public string text;
        public string appId;
        public string owner;
        public bool done;
    }

    /// <summary>A team decision in the Decisions window. Confirmations are counted, never named.</summary>
    [Serializable]
    public class MZDecision : ISerializationCallbackReceiver
    {
        public string id;
        public string topicKey;
        public string text;
        public string source;
        public string sourceAppId;
        /// <summary>The comparison zone it came from, or empty.</summary>
        public string zoneId;
        [NonSerialized] public float value;
        [SerializeField] string valueText;
        /// <summary>True when the decision sets a limit (values above it disagree).</summary>
        public bool isLimit;
        public List<MZDecisionStep> steps = new List<MZDecisionStep>();
        public List<string> confirmedBy = new List<string>();

        public int ConfirmedCount => confirmedBy.Count;
        public bool IsConfirmedBy(string userId) => confirmedBy.Contains(userId);

        /// <summary>"2 of 3 confirmed", or "Confirmed by all 3". It never names who is missing.</summary>
        public string ConfirmationText(int teamSize) =>
            confirmedBy.Count >= teamSize ? "Confirmed by all " + teamSize : confirmedBy.Count + " of " + teamSize + " confirmed";

        public void OnBeforeSerialize() { valueText = MZNumber.Encode(value); }
        public void OnAfterDeserialize() { value = MZNumber.Decode(valueText); }
    }

    /// <summary>The plan window and the Decisions window content.</summary>
    [Serializable]
    public class MZPlan
    {
        public List<MZPlanItem> items = new List<MZPlanItem>();
        public List<MZDecision> decisions = new List<MZDecision>();
        /// <summary>Users who confirmed the plan. The plan is confirmed when everyone has.</summary>
        public List<string> confirmedBy = new List<string>();
        public bool planConfirmed;
        /// <summary>True once the mediator posted the progress check note at 40% of story time.</summary>
        public bool progressCheckShown;
        /// <summary>The progress check as the mediator posted it (MZTeamState.ProgressCheckText at that moment), and when.</summary>
        public string progressCheckText = "";
        public string progressCheckAt = "";

        public MZPlanItem Item(string id)
        {
            foreach (var i in items) if (i.id == id) return i;
            return null;
        }

        public MZDecision Decision(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (var d in decisions) if (d.id == id) return d;
            return null;
        }

        /// <summary>The latest decision on a fact key, or null.</summary>
        public MZDecision DecisionFor(string topicKey)
        {
            for (int i = decisions.Count - 1; i >= 0; i--) if (decisions[i].topicKey == topicKey) return decisions[i];
            return null;
        }

        public int AcceptedCount { get { int n = 0; foreach (var i in items) if (i.accepted) n++; return n; } }
        public int DoneCount { get { int n = 0; foreach (var i in items) if (i.accepted && i.status == MZStepStatus.Done) n++; return n; } }
        public int GrayCount { get { int n = 0; foreach (var i in items) if (!i.accepted) n++; return n; } }
        /// <summary>Accepted plan lines that are not done and that nobody has taken with "Mine".</summary>
        public int ItemsWithoutOwner { get { int n = 0; foreach (var i in items) if (i.accepted && i.status != MZStepStatus.Done && string.IsNullOrEmpty(i.owner)) n++; return n; } }

        public int StepsWithoutOwner
        {
            get
            {
                int n = 0;
                foreach (var d in decisions) foreach (var s in d.steps) if (!s.done && string.IsNullOrEmpty(s.owner)) n++;
                return n;
            }
        }

        public int DecisionsNotConfirmedByEveryone(int teamSize)
        {
            int n = 0;
            foreach (var d in decisions) if (d.confirmedBy.Count < teamSize) n++;
            return n;
        }
    }
}
