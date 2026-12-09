using NUnit.Framework;
using UnityEngine;

namespace MultiZone.Tests
{
    /// <summary>The cell and divider geometry of Part 1's zones (MZTemplates.CellRects(t, split) and Dividers).</summary>
    public class MZSpaceGeometryTests
    {
        static readonly MZTemplate[] All = (MZTemplate[])System.Enum.GetValues(typeof(MZTemplate));
        static readonly Vector2[] Splits = { MZTemplates.DefaultSplit, new Vector2(0.2f, 0.8f), new Vector2(0.7f, 0.3f), new Vector2(0f, 1f), new Vector2(0.35f, 0.62f) };
        const float Eps = 1e-4f;

        [Test]
        public void AtTheDefaultSplitCellsAreTheOldCells()
        {
            foreach (var t in All)
            {
                var a = t.CellRects();
                var b = t.CellRects(MZTemplates.DefaultSplit);
                Assert.AreEqual(a.Length, b.Length, t.ToString());
                for (int i = 0; i < a.Length; i++)
                {
                    Assert.AreEqual(a[i].x, b[i].x, Eps, t + " cell " + i + " x");
                    Assert.AreEqual(a[i].y, b[i].y, Eps, t + " cell " + i + " y");
                    Assert.AreEqual(a[i].width, b[i].width, Eps, t + " cell " + i + " width");
                    Assert.AreEqual(a[i].height, b[i].height, Eps, t + " cell " + i + " height");
                }
            }
        }

        [Test]
        public void CellsFillTheGridWithoutOverlapForEverySplit()
        {
            foreach (var t in All)
                foreach (var s in Splits)
                {
                    var r = t.CellRects(s);
                    Assert.AreEqual(t.CellCount(), r.Length, t + " " + s);
                    float area = 0f;
                    for (int i = 0; i < r.Length; i++)
                    {
                        Assert.GreaterOrEqual(r[i].xMin, -Eps); Assert.GreaterOrEqual(r[i].yMin, -Eps);
                        Assert.LessOrEqual(r[i].xMax, 1f + Eps); Assert.LessOrEqual(r[i].yMax, 1f + Eps);
                        Assert.Greater(r[i].width, 0.19f, t + " " + s + " cell " + i + " is too narrow");
                        Assert.Greater(r[i].height, 0.19f, t + " " + s + " cell " + i + " is too short");
                        area += r[i].width * r[i].height;
                        for (int j = i + 1; j < r.Length; j++)
                        {
                            float ox = Mathf.Min(r[i].xMax, r[j].xMax) - Mathf.Max(r[i].xMin, r[j].xMin);
                            float oy = Mathf.Min(r[i].yMax, r[j].yMax) - Mathf.Max(r[i].yMin, r[j].yMin);
                            Assert.IsFalse(ox > Eps && oy > Eps, t + " " + s + ": cells " + i + " and " + j + " overlap");
                        }
                    }
                    Assert.AreEqual(1f, area, 1e-3f, t + " " + s + ": the cells do not fill the grid");
                }
        }

        [Test]
        public void EveryDividerIsAnEdgeBetweenCells()
        {
            foreach (var t in All)
                foreach (var s in Splits)
                {
                    var r = t.CellRects(s);
                    foreach (var d in t.Dividers(s))
                    {
                        Assert.Greater(d.to - d.from, 0.1f, t + " " + s + ": a divider has no length");
                        float before = 0f, after = 0f;
                        foreach (var c in r)
                        {
                            float lo = d.vertical ? c.yMin : c.xMin, hi = d.vertical ? c.yMax : c.xMax;
                            float cover = Mathf.Max(0f, Mathf.Min(hi, d.to) - Mathf.Max(lo, d.from));
                            float near = d.vertical ? c.xMax : c.yMax, far = d.vertical ? c.xMin : c.yMin;
                            if (Mathf.Abs(near - d.pos) < Eps) before += cover;
                            if (Mathf.Abs(far - d.pos) < Eps) after += cover;
                        }
                        float len = d.to - d.from;
                        Assert.AreEqual(len, before, 1e-3f, t + " " + s + ": cells do not end along the whole divider");
                        Assert.AreEqual(len, after, 1e-3f, t + " " + s + ": cells do not start along the whole divider");
                    }
                }
        }

        [Test]
        public void DividerCountsMatchDuoZone()
        {
            Assert.AreEqual(0, MZTemplate.T1x1.Dividers(MZTemplates.DefaultSplit).Length);
            Assert.AreEqual(0, MZTemplate.T1x3.Dividers(MZTemplates.DefaultSplit).Length);
            Assert.AreEqual(1, MZTemplate.T1x2.Dividers(MZTemplates.DefaultSplit).Length);
            Assert.AreEqual(1, MZTemplate.T2x1.Dividers(MZTemplates.DefaultSplit).Length);
            foreach (var t in new[] { MZTemplate.T2x2, MZTemplate.TTop1Bottom2, MZTemplate.TTop2Bottom1, MZTemplate.TLeft1Right2, MZTemplate.TRight1Left2 })
                Assert.AreEqual(2, t.Dividers(MZTemplates.DefaultSplit).Length, t.ToString());
        }

        [Test]
        public void SplitsAreClamped()
        {
            var r = MZTemplate.T1x2.CellRects(new Vector2(0f, 0.5f));
            Assert.AreEqual(MZTemplates.MinSplit, r[0].width, Eps);
            r = MZTemplate.T1x2.CellRects(new Vector2(1f, 0.5f));
            Assert.AreEqual(MZTemplates.MaxSplit, r[0].width, Eps);
        }
    }
}
