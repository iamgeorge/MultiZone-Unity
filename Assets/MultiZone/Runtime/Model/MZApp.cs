using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace MultiZone
{
    public enum MZAppKind { TextDoc, Checkout, Email, Spec, Mockup, List, Template, Plan, Decisions }

    /// <summary>Work apps are things people change. Source apps are documents that settle facts.</summary>
    public enum MZAppRole { Work, Source }

    /// <summary>A Value states a number. A Limit sets the largest allowed number.</summary>
    public enum MZFactKind { Value, Limit }

    /// <summary>
    /// A planted fact on an app, for example talk.minutes = 10.
    /// The number is stored as text in JSON so that float.PositiveInfinity survives a round trip.
    /// </summary>
    [Serializable]
    public class MZFact : ISerializationCallbackReceiver
    {
        public string key;
        public MZFactKind kind;
        [NonSerialized] public float number;
        [SerializeField] string numberText;
        public string text;
        public bool isSource;
        public string date;

        public MZFact() { }

        public MZFact(string key, MZFactKind kind, float number, string text, bool isSource, string date)
        {
            this.key = key;
            this.kind = kind;
            this.number = number;
            this.text = text;
            this.isSource = isSource;
            this.date = date ?? "";
        }

        public void OnBeforeSerialize() { numberText = MZNumber.Encode(number); }
        public void OnAfterDeserialize() { number = MZNumber.Decode(numberText); }
    }

    /// <summary>One display line of an app. A line can carry a fact key so the view can highlight it.</summary>
    [Serializable]
    public class MZLine
    {
        public string text;
        public string factKey;

        public MZLine() { }

        public MZLine(string text, string factKey = "")
        {
            this.text = text;
            this.factKey = factKey ?? "";
        }
    }

    /// <summary>One app window. The mediator setting comes from the zone, not the app.</summary>
    [Serializable]
    public class MZApp
    {
        public string id;
        public string title;
        public MZAppKind kind;
        public string owner;
        public MZAppRole role;
        public List<MZLine> lines = new List<MZLine>();
        public List<MZFact> facts = new List<MZFact>();
        /// <summary>Field keys for Template apps, for example form.groupSize.</summary>
        public List<string> fields = new List<string>();
        public string sourceNote;
        public string lastChanged;
        /// <summary>The fact key or field of the line that changed last, so the view can mark it while the story time is the same.</summary>
        public string lastChangedKey;

        // The simple demo (MZSimpleScenario) also fills the four fields below. The full demo leaves them empty, and
        // JsonUtility gives a missing field an empty string, so older JSON still loads.
        /// <summary>The symbol on the window's icon tile: "page", "play", "mail", "slides", "phone", or "pagefold".</summary>
        public string icon = "";
        /// <summary>The simple demo: the screenshot in Resources/AppShots that the window shows, or empty.</summary>
        public string shot = "";
        /// <summary>How the agent names the window in a line, such as "talk outline". Empty means the title in lower case.</summary>
        public string shortName = "";
        /// <summary>The small label above the big value, such as "Talk length". Empty for none.</summary>
        public string valueLabel = "";
        /// <summary>The unit after the big value, such as "min" or "slides". Empty in the full demo.</summary>
        public string unit = "";

        /// <summary>The short name, or the title in lower case when the short name is empty.</summary>
        public string ShortLabel => !string.IsNullOrEmpty(shortName) ? shortName : (title ?? "").ToLowerInvariant();

        public bool IsTeamOwned => owner == MZIds.Team;
        public bool IsSource => role == MZAppRole.Source;

        public MZFact Fact(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            foreach (var f in facts) if (f != null && f.key == key) return f;
            return null;
        }

        public bool HasFact(string key) => Fact(key) != null;

        public bool HasField(string fieldKey) => !string.IsNullOrEmpty(fieldKey) && fields.Contains(fieldKey);

        /// <summary>The display line that carries a fact or field key, or null.</summary>
        public MZLine LineFor(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            foreach (var l in lines) if (l != null && l.factKey == key) return l;
            return null;
        }

        /// <summary>Adds a fact and a display line that carries it.</summary>
        public MZFact AddFact(MZFact fact, string lineText = null)
        {
            facts.Add(fact);
            lines.Add(new MZLine(lineText ?? fact.text, fact.key));
            return fact;
        }

        public MZLine AddLine(string text, string factKey = "")
        {
            var l = new MZLine(text, factKey);
            lines.Add(l);
            return l;
        }
    }

    /// <summary>Number helpers: comparison, JSON-safe text encoding, and display formatting.</summary>
    public static class MZNumber
    {
        public const float Epsilon = 0.0001f;

        public static bool Same(float a, float b)
        {
            if (float.IsNaN(a) || float.IsNaN(b)) return float.IsNaN(a) && float.IsNaN(b);
            if (float.IsInfinity(a) || float.IsInfinity(b)) return a.Equals(b);
            return Math.Abs(a - b) < Epsilon;
        }

        public static string Encode(float v)
        {
            if (float.IsPositiveInfinity(v)) return "inf";
            if (float.IsNegativeInfinity(v)) return "-inf";
            if (float.IsNaN(v)) return "nan";
            return v.ToString("R", CultureInfo.InvariantCulture);
        }

        public static float Decode(string s)
        {
            if (string.IsNullOrEmpty(s)) return 0f;
            switch (s)
            {
                case "inf": return float.PositiveInfinity;
                case "-inf": return float.NegativeInfinity;
                case "nan": return float.NaN;
            }
            return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0f;
        }

        /// <summary>Short display form: 50, 1.5, or "none" for infinity.</summary>
        public static string Format(float v)
        {
            if (float.IsPositiveInfinity(v)) return "none";
            if (float.IsNegativeInfinity(v)) return "none";
            return v.ToString("0.##", CultureInfo.InvariantCulture);
        }
    }
}
