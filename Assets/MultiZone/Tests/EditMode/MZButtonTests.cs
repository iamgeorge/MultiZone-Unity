using MultiZone.View;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace MultiZone.Tests
{
    /// <summary>
    /// The click guard of MZButton: a second click on the same button within 0.25 s of unscaled time does nothing.
    /// The PlayMode test SecondClickWithinQuarterSecondIsIgnored checks the same guard with real pointer clicks.
    /// </summary>
    public sealed class MZButtonTests
    {
        GameObject go;

        [TearDown]
        public void TearDown()
        {
            if (go != null) Object.DestroyImmediate(go);
            go = null;
        }

        [Test]
        public void SecondClickWithinQuarterSecondIsIgnored()
        {
            go = new GameObject("Guard", typeof(RectTransform));
            var b = go.AddComponent<MZButton>();
            Assert.AreEqual(0.25f, MZButton.MinInterval);
            Assert.IsTrue(b.AcceptClick(10f), "The first click must press the button");
            Assert.IsFalse(b.AcceptClick(10f), "A second click at the same moment must be ignored");
            Assert.IsFalse(b.AcceptClick(10.1f));
            Assert.IsFalse(b.AcceptClick(10.249f));
            Assert.IsTrue(b.AcceptClick(10.25f), "A click 0.25 s after the first must press the button");
            Assert.IsFalse(b.AcceptClick(10.3f), "The wait counts from the last click that pressed the button");
            Assert.IsTrue(b.AcceptClick(10.6f));
            Assert.IsTrue(b.AcceptClick(1f), "A clock that starts again must not block the button");
        }

        [Test]
        public void EachButtonHasItsOwnGuard()
        {
            go = new GameObject("Guards", typeof(RectTransform));
            var a = new GameObject("A", typeof(RectTransform)).AddComponent<MZButton>();
            var b = new GameObject("B", typeof(RectTransform)).AddComponent<MZButton>();
            a.transform.SetParent(go.transform, false);
            b.transform.SetParent(go.transform, false);
            Assert.IsTrue(a.AcceptClick(5f));
            Assert.IsTrue(b.AcceptClick(5.05f), "A click on another button must not wait for the first one");
            Assert.IsFalse(a.AcceptClick(5.1f));
        }

        [Test]
        public void AddButtonAddsTheGuardAndCodeCallsAlwaysRun()
        {
            go = new GameObject("Button", typeof(RectTransform));
            var img = go.AddComponent<Image>();
            int pressed = 0;
            var button = MZUI.AddButton(img, () => pressed++);
            Assert.IsInstanceOf<MZButton>(button, "MZUI.AddButton must add an MZButton");
            Assert.AreSame(button, go.GetComponent<Button>(), "Code that looks for a Button must still find it");
            Assert.IsNotNull(go.GetComponent<MZDragSink>(), "A drag that starts on the button must still stay with the button");
            // The guard is only on pointer clicks. The Editor checks call onClick.Invoke and must press every time.
            button.onClick.Invoke();
            button.onClick.Invoke();
            Assert.AreEqual(2, pressed);
        }
    }
}
