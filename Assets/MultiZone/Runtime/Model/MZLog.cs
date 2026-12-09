using System;
using System.Collections.Generic;

namespace MultiZone
{
    /// <summary>One line of the public event log. An empty audience means everyone may see it.</summary>
    [Serializable]
    public class MZLogEntry
    {
        public string time;
        public string text;
        public string kind;
        /// <summary>Lines with the same key replace each other (for example the running count of confirmations), or empty.</summary>
        public string key = "";
        public List<string> audience = new List<string>();

        public bool VisibleTo(string userId) => audience == null || audience.Count == 0 || audience.Contains(userId);

        /// <summary>"10:06 Carol shared Talk outline into the Project team zone, cell 2"</summary>
        public string Display => time + " " + text;
    }

    /// <summary>One spoken line in the transcript. Spoken lines are public.</summary>
    [Serializable]
    public class MZSpokenLine
    {
        public string time;
        public string userId;
        public string text;
        public string tag;
    }

    /// <summary>
    /// The public event log, the transcript, and the mediator notes. The notes are a study record
    /// (answers to cards, false alarms) and are never shown to teammates.
    /// </summary>
    [Serializable]
    public class MZLog
    {
        public List<MZLogEntry> entries = new List<MZLogEntry>();
        public List<MZSpokenLine> transcript = new List<MZSpokenLine>();
        public List<MZLogEntry> mediatorNotes = new List<MZLogEntry>();

        public MZLogEntry Add(string time, string text, string kind, IEnumerable<string> audience = null)
        {
            var e = new MZLogEntry { time = time ?? "", text = text ?? "", kind = kind ?? "" };
            if (audience != null) e.audience.AddRange(audience);
            entries.Add(e);
            return e;
        }

        /// <summary>
        /// Adds a line that replaces the earlier line with the same key, so a running count such as "2 of 3 confirmed"
        /// takes one line instead of one line per step. The new line goes to the end, as the newest.
        /// </summary>
        public MZLogEntry AddOrReplace(string time, string text, string kind, string key, IEnumerable<string> audience = null)
        {
            if (!string.IsNullOrEmpty(key)) entries.RemoveAll(x => x.key == key);
            var e = Add(time, text, kind, audience);
            e.key = key ?? "";
            return e;
        }

        public MZSpokenLine AddSpoken(string time, string userId, string text, string tag)
        {
            var l = new MZSpokenLine { time = time ?? "", userId = userId ?? "", text = text ?? "", tag = tag ?? "" };
            transcript.Add(l);
            return l;
        }

        public MZLogEntry Note(string time, string text, string kind)
        {
            var e = new MZLogEntry { time = time ?? "", text = text ?? "", kind = kind ?? "" };
            mediatorNotes.Add(e);
            return e;
        }

        /// <summary>The last entries a user may see, oldest first.</summary>
        public List<MZLogEntry> VisibleTo(string userId, int last = 5)
        {
            var list = new List<MZLogEntry>();
            for (int i = entries.Count - 1; i >= 0 && list.Count < last; i--)
                if (entries[i].VisibleTo(userId)) list.Add(entries[i]);
            list.Reverse();
            return list;
        }

        /// <summary>The last spoken lines, oldest first.</summary>
        public List<MZSpokenLine> LastSpoken(int count = 3)
        {
            int start = Math.Max(0, transcript.Count - count);
            return transcript.GetRange(start, transcript.Count - start);
        }
    }
}
