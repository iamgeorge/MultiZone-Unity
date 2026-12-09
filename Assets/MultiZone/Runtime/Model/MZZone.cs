using System;
using System.Collections.Generic;

namespace MultiZone
{
    public enum MZZoneKind { Private, Pair, Team, Comparison, Plan }

    /// <summary>Read: the mediator reads and sends cards. Quiet: it reads but sends no cards. Sealed: it does not read.</summary>
    public enum MZMediatorSetting { Read, Quiet, Sealed }

    /// <summary>
    /// A zone and its cells. Each cell holds an app id, an empty string, or "view:" plus an app id
    /// (a read-only view used in comparison zones). Cell indexes are 0 based; the UI shows index + 1.
    /// </summary>
    [Serializable]
    public class MZZone
    {
        public string id;
        public string title;
        public MZZoneKind kind;
        public List<string> members = new List<string>();
        public string owner;
        /// <summary>
        /// The simple demo: the person who manages the zone. Only they can change who can see it, its template, and
        /// who manages it. Empty in the full demo.
        /// </summary>
        public string controller = "";
        /// <summary>The free system's "Your windows" tray: it holds a person's windows to start with, and nobody manages it.</summary>
        public bool isTray;
        public MZTemplate template;
        public List<string> cells = new List<string>();
        public MZMediatorSetting mediatorSetting;
        public bool openedByMediator;
        /// <summary>For comparison zones, the fact key they compare.</summary>
        public string topicKey;
        /// <summary>Set by "We'll handle it".</summary>
        public bool handledByTeam;
        /// <summary>Set by "Settled" in a comparison zone.</summary>
        public bool settled;
        /// <summary>The decision drafted when this comparison zone was settled.</summary>
        public string decisionId;
        /// <summary>Options the mediator listed for a Limit topic. It lists options and never picks one.</summary>
        public List<string> options = new List<string>();

        public static MZZone Create(string id, string title, MZZoneKind kind, MZTemplate template, string owner, IEnumerable<string> members)
        {
            var z = new MZZone { id = id, title = title, kind = kind, template = template, owner = owner ?? "", topicKey = "", decisionId = "" };
            if (members != null) z.members.AddRange(members);
            z.EnsureCells();
            return z;
        }

        public int CellCount => cells.Count;
        public bool IsShared => kind != MZZoneKind.Private;

        /// <summary>Makes sure there is one cell per template cell and no null entries.</summary>
        public void EnsureCells()
        {
            if (cells == null) cells = new List<string>();
            int n = template.CellCount();
            while (cells.Count < n) cells.Add("");
            for (int i = 0; i < cells.Count; i++) if (cells[i] == null) cells[i] = "";
        }

        public string CellAt(int index) => index >= 0 && index < cells.Count ? (cells[index] ?? "") : "";

        public bool IsCellEmpty(int index) => string.IsNullOrEmpty(CellAt(index));

        public int FirstEmptyCell()
        {
            for (int i = 0; i < cells.Count; i++) if (string.IsNullOrEmpty(cells[i])) return i;
            return -1;
        }

        /// <summary>The cell that holds this app itself (not a view of it), or -1.</summary>
        public int IndexOf(string appId)
        {
            if (string.IsNullOrEmpty(appId)) return -1;
            for (int i = 0; i < cells.Count; i++) if (cells[i] == appId) return i;
            return -1;
        }

        /// <summary>The cell that holds a view of this app, or -1.</summary>
        public int IndexOfView(string appId)
        {
            if (string.IsNullOrEmpty(appId)) return -1;
            string v = MZIds.ViewOf(appId);
            for (int i = 0; i < cells.Count; i++) if (cells[i] == v) return i;
            return -1;
        }

        /// <summary>Number of cells that hold real apps (views do not count).</summary>
        public int AppCount
        {
            get
            {
                int n = 0;
                foreach (var c in cells) if (!MZIds.IsEmpty(c) && !MZIds.IsView(c)) n++;
                return n;
            }
        }

        /// <summary>Ids of the real apps in this zone, in cell order.</summary>
        public List<string> AppIds()
        {
            var list = new List<string>();
            foreach (var c in cells) if (!MZIds.IsEmpty(c) && !MZIds.IsView(c)) list.Add(c);
            return list;
        }

        public bool HasMember(string userId) => !string.IsNullOrEmpty(userId) && members.Contains(userId);
    }
}
