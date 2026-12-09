using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace MultiZone.Tests
{
    /// <summary>Shared helpers for the MultiZone EditMode tests.</summary>
    public static class MZTestUtil
    {
        /// <summary>
        /// An independent check of the card privacy rule. Returns a string from a window the recipient cannot see
        /// (another person's private window, or a pair zone the recipient is not in) that the card text contains,
        /// unless the same string also appears somewhere the recipient may read. Returns null when the card is clean.
        /// </summary>
        public static string FindLeak(MZTeamState s, MZCard card)
        {
            var hidden = new List<string>();
            var visible = new List<string>();
            foreach (var app in s.Apps)
            {
                bool canRead = app.owner == card.recipient || s.IsPublicTo(card.recipient, app) || app.id == MZIds.DecisionsWindow;
                var into = canRead ? visible : hidden;
                into.Add(app.title);
                into.Add(app.sourceNote);
                foreach (var l in app.lines) into.Add(l.text);
                foreach (var f in app.facts) into.Add(f.text);
            }
            foreach (var t in s.Log.transcript) visible.Add(t.text);
            foreach (var i in s.Plan.items) visible.Add(i.text);
            foreach (var d in s.Plan.decisions) { visible.Add(d.text); visible.Add(d.source); }

            foreach (var h in hidden)
            {
                if (string.IsNullOrEmpty(h) || h.Length < 8) continue;
                if (card.text.IndexOf(h, StringComparison.OrdinalIgnoreCase) < 0) continue;
                bool alsoVisible = false;
                foreach (var v in visible)
                    if (!string.IsNullOrEmpty(v) && v.IndexOf(h, StringComparison.OrdinalIgnoreCase) >= 0) { alsoVisible = true; break; }
                if (!alsoVisible) return h;
            }
            return null;
        }

        /// <summary>The end state of the 17-step story.</summary>
        public static void AssertEndState(MZTeamState s)
        {
            Assert.AreEqual(10f, s.App(MZIds.CarolOutline).Fact(MZIds.TalkMinutes).number, 0.001f, "talk length on the talk outline");
            Assert.AreEqual(10f, s.App(MZIds.BobDemo).Fact(MZIds.TalkMinutes).number, 0.001f, "talk length on the demo plan");
            Assert.AreEqual(10f, s.App(MZIds.CarolScript).Fact(MZIds.TalkMinutes).number, 0.001f, "talk length on the talk script");
            Assert.IsTrue(s.Plan.planConfirmed, "plan confirmed");
            Assert.IsTrue(s.App(MZIds.BobForm).HasField(MZIds.GroupSize), "booking form has a group size field");
            Assert.AreEqual(MZIds.PairBC, s.ZoneOf(MZIds.CarolTa).id, "the TA's email in the pair zone");
            Assert.AreEqual(26f, s.App(MZIds.CarolOutline).Fact(MZIds.SurveyResponses).number, 0.001f, "survey answers on the talk outline");
            Assert.IsTrue(s.Plan.progressCheckShown, "progress check shown");
            Assert.AreEqual(0, s.Comparisons().Count, "no comparison zone left open");
        }

        public static int CountKind(List<MZCard> cards, MZCardKind kind)
        {
            int n = 0;
            foreach (var c in cards) if (c.kind == kind) n++;
            return n;
        }

        public static MZCard Find(MZTeamState s, string recipient, string anchorId, string topicKey)
        {
            foreach (var c in s.Cards)
                if (c.recipient == recipient && c.anchorAppId == anchorId && c.topicKey == topicKey) return c;
            return null;
        }
    }
}
