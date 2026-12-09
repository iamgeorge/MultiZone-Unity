using UnityEngine;

namespace MultiZone
{
    /// <summary>
    /// Grid templates. DuoZone's six arrangement templates are T1x1 (single), T2x2 (four cells), and the four
    /// three-cell templates with one large cell and two small ones: TTop1Bottom2, TTop2Bottom1, TLeft1Right2, and
    /// TRight1Left2. T1x2 is two cells side by side, T2x1 is two cells stacked, and T1x3 is three cells in a row;
    /// the full demo uses them. New values go at the end, because saved states store the number.
    /// The geometry lives in <see cref="MZTemplates"/>, because C# enums cannot hold methods.
    /// </summary>
    public enum MZTemplate { T1x1, T2x2, T1x2, T2x1, T1x3, TTop1Bottom2, TTop2Bottom1, TLeft1Right2, TRight1Left2 }

    /// <summary>One movable line between cells, normalized (0 to 1) with the origin at the grid's top left.</summary>
    public struct MZDivider
    {
        /// <summary>True for a vertical line (it moves left and right and sets split.x).</summary>
        public bool vertical;
        /// <summary>Where the line sits across its axis: x for a vertical line, y for a horizontal one.</summary>
        public float pos;
        /// <summary>Where the line starts and ends along its length.</summary>
        public float from, to;

        public static MZDivider Vertical(float x, float from, float to) => new MZDivider { vertical = true, pos = x, from = from, to = to };
        public static MZDivider Horizontal(float y, float from, float to) => new MZDivider { vertical = false, pos = y, from = from, to = to };
    }

    /// <summary>Cell geometry for templates. Rects are normalized (0 to 1) with the origin at the top left.</summary>
    public static class MZTemplates
    {
        public static int Columns(this MZTemplate t)
        {
            switch (t)
            {
                case MZTemplate.T2x2: return 2;
                case MZTemplate.T1x2: return 2;
                case MZTemplate.T1x3: return 3;
                default: return 1;
            }
        }

        public static int Rows(this MZTemplate t)
        {
            switch (t)
            {
                case MZTemplate.T2x2: return 2;
                case MZTemplate.T2x1: return 2;
                default: return 1;
            }
        }

        /// <summary>True for DuoZone's three-cell templates with one large cell and two small ones.</summary>
        public static bool IsOneAndTwo(this MZTemplate t) =>
            t == MZTemplate.TTop1Bottom2 || t == MZTemplate.TTop2Bottom1 || t == MZTemplate.TLeft1Right2 || t == MZTemplate.TRight1Left2;

        public static int CellCount(this MZTemplate t) => IsOneAndTwo(t) ? 3 : Columns(t) * Rows(t);

        /// <summary>The templates a person can pick for a zone in the simple demo, in DuoZone's order.</summary>
        public static readonly MZTemplate[] DuoZoneTemplates =
        {
            MZTemplate.T1x1, MZTemplate.T2x2, MZTemplate.TTop1Bottom2, MZTemplate.TTop2Bottom1, MZTemplate.TLeft1Right2, MZTemplate.TRight1Left2,
        };

        /// <summary>All cell rects in reading order. Cell number n (from 1) is index n - 1.</summary>
        public static Rect[] CellRects(this MZTemplate t)
        {
            // The large cell comes first, then the two small ones in reading order.
            switch (t)
            {
                case MZTemplate.TTop1Bottom2: return new[] { new Rect(0f, 0f, 1f, 0.5f), new Rect(0f, 0.5f, 0.5f, 0.5f), new Rect(0.5f, 0.5f, 0.5f, 0.5f) };
                case MZTemplate.TTop2Bottom1: return new[] { new Rect(0f, 0.5f, 1f, 0.5f), new Rect(0f, 0f, 0.5f, 0.5f), new Rect(0.5f, 0f, 0.5f, 0.5f) };
                case MZTemplate.TLeft1Right2: return new[] { new Rect(0f, 0f, 0.5f, 1f), new Rect(0.5f, 0f, 0.5f, 0.5f), new Rect(0.5f, 0.5f, 0.5f, 0.5f) };
                case MZTemplate.TRight1Left2: return new[] { new Rect(0.5f, 0f, 0.5f, 1f), new Rect(0f, 0f, 0.5f, 0.5f), new Rect(0f, 0.5f, 0.5f, 0.5f) };
            }
            int cols = Columns(t), rows = Rows(t);
            var rects = new Rect[cols * rows];
            float w = 1f / cols, h = 1f / rows;
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                    rects[r * cols + c] = new Rect(c * w, r * h, w, h);
            return rects;
        }

        /// <summary>Where the dividers sit before anyone moves them: halfway across and halfway down.</summary>
        public static readonly Vector2 DefaultSplit = new Vector2(0.5f, 0.5f);

        /// <summary>How far a divider can move, as a fraction of the zone's grid, so no cell gets too small.</summary>
        public const float MinSplit = 0.2f, MaxSplit = 0.8f;

        /// <summary>
        /// The cell rects when the dividers are moved. split.x is where the vertical divider sits (0 to 1, from the
        /// left) and split.y where the horizontal one sits (from the top). T1x1 and T1x3 have no movable dividers.
        /// With DefaultSplit this returns the same rects as CellRects(t).
        /// </summary>
        public static Rect[] CellRects(this MZTemplate t, Vector2 split)
        {
            float x = Mathf.Clamp(split.x, MinSplit, MaxSplit), y = Mathf.Clamp(split.y, MinSplit, MaxSplit);
            switch (t)
            {
                case MZTemplate.T2x2: return new[] { new Rect(0f, 0f, x, y), new Rect(x, 0f, 1f - x, y), new Rect(0f, y, x, 1f - y), new Rect(x, y, 1f - x, 1f - y) };
                case MZTemplate.T1x2: return new[] { new Rect(0f, 0f, x, 1f), new Rect(x, 0f, 1f - x, 1f) };
                case MZTemplate.T2x1: return new[] { new Rect(0f, 0f, 1f, y), new Rect(0f, y, 1f, 1f - y) };
                case MZTemplate.TTop1Bottom2: return new[] { new Rect(0f, 0f, 1f, y), new Rect(0f, y, x, 1f - y), new Rect(x, y, 1f - x, 1f - y) };
                case MZTemplate.TTop2Bottom1: return new[] { new Rect(0f, y, 1f, 1f - y), new Rect(0f, 0f, x, y), new Rect(x, 0f, 1f - x, y) };
                case MZTemplate.TLeft1Right2: return new[] { new Rect(0f, 0f, x, 1f), new Rect(x, 0f, 1f - x, y), new Rect(x, y, 1f - x, 1f - y) };
                case MZTemplate.TRight1Left2: return new[] { new Rect(x, 0f, 1f - x, 1f), new Rect(0f, 0f, x, y), new Rect(0f, y, x, 1f - y) };
                default: return CellRects(t);
            }
        }

        /// <summary>
        /// The movable dividers of a template, normalized like the cells. A vertical divider is the line x = pos
        /// from y = from to y = to, and moves split.x (axis 0); a horizontal one is y = pos from x = from to x = to,
        /// and moves split.y (axis 1).
        /// </summary>
        public static MZDivider[] Dividers(this MZTemplate t, Vector2 split)
        {
            float x = Mathf.Clamp(split.x, MinSplit, MaxSplit), y = Mathf.Clamp(split.y, MinSplit, MaxSplit);
            switch (t)
            {
                case MZTemplate.T2x2: return new[] { MZDivider.Vertical(x, 0f, 1f), MZDivider.Horizontal(y, 0f, 1f) };
                case MZTemplate.T1x2: return new[] { MZDivider.Vertical(x, 0f, 1f) };
                case MZTemplate.T2x1: return new[] { MZDivider.Horizontal(y, 0f, 1f) };
                case MZTemplate.TTop1Bottom2: return new[] { MZDivider.Horizontal(y, 0f, 1f), MZDivider.Vertical(x, y, 1f) };
                case MZTemplate.TTop2Bottom1: return new[] { MZDivider.Horizontal(y, 0f, 1f), MZDivider.Vertical(x, 0f, y) };
                case MZTemplate.TLeft1Right2: return new[] { MZDivider.Vertical(x, 0f, 1f), MZDivider.Horizontal(y, x, 1f) };
                case MZTemplate.TRight1Left2: return new[] { MZDivider.Vertical(x, 0f, 1f), MZDivider.Horizontal(y, 0f, x) };
                default: return new MZDivider[0];
            }
        }

        /// <summary>The rect for one cell index (0 based). Out of range indexes return the whole area.</summary>
        public static Rect CellRect(this MZTemplate t, int index)
        {
            var rects = CellRects(t);
            return index >= 0 && index < rects.Length ? rects[index] : new Rect(0f, 0f, 1f, 1f);
        }

        /// <summary>Short label such as "2x2" or "1x3".</summary>
        public static string Label(this MZTemplate t)
        {
            switch (t)
            {
                case MZTemplate.TTop1Bottom2: return "1 over 2";
                case MZTemplate.TTop2Bottom1: return "2 over 1";
                case MZTemplate.TLeft1Right2: return "1 left, 2 right";
                case MZTemplate.TRight1Left2: return "2 left, 1 right";
                default: return t.ToString().Substring(1);
            }
        }
    }
}
