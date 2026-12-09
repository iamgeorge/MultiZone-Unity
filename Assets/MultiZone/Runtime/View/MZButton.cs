using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MultiZone.View
{
    /// <summary>
    /// The Button that MZUI.AddButton adds. It ignores a second pointer click on the same button that comes less than
    /// MinInterval seconds (MZTime, which is unscaled time) after the click it accepted last.
    ///
    /// The reason is the Unity Editor under the visionOS build target. There PolySpatial adds its own play mode input,
    /// which turns each mouse press into a simulated pinch on the same button, while the mouse itself also reaches the
    /// button through the EventSystem. When the button still exists when the simulated pinch ends, one mouse click
    /// would press the button twice, so Next could move two steps. On the headset each pinch arrives once, so the guard
    /// changes nothing there.
    ///
    /// The guard works only on pointer clicks. Code that calls onClick.Invoke() directly, such as the Editor checks,
    /// always runs. Pointer down, drag, and pointer up events are not touched, so dragging a window works as before.
    /// </summary>
    public sealed class MZButton : Button
    {
        /// <summary>A second click on the same button within this many seconds is ignored.</summary>
        public const float MinInterval = 0.25f;

        float lastClick = float.NegativeInfinity;

        public override void OnPointerClick(PointerEventData eventData)
        {
            // Check only clicks that would press the button, so an ignored or inactive click never starts the wait.
            if (eventData != null && eventData.button == PointerEventData.InputButton.Left && IsActive() && IsInteractable())
            {
                if (!AcceptClick(MZTime.Now)) return;
            }
            base.OnPointerClick(eventData);
        }

        /// <summary>
        /// Returns true, and remembers the time, when a click at the given time (MZTime.Now) should press the button.
        /// Returns false for a click less than MinInterval seconds after the last accepted click. A time earlier than
        /// the last accepted click, which happens only when the clock starts again, counts as a new click.
        /// </summary>
        public bool AcceptClick(float unscaledTime)
        {
            if (unscaledTime >= lastClick && unscaledTime - lastClick < MinInterval) return false;
            lastClick = unscaledTime;
            return true;
        }
    }
}
