using UnityEngine;
using UnityEngine.EventSystems;

namespace MultiZone.View
{
    /// <summary>
    /// Keeps drag events that start on a button from reaching a draggable panel above it. Without it, uGUI would
    /// hand the drag to the panel as soon as the pointer moved past the drag threshold, and the click would be
    /// cancelled. A small hand movement during a pinch on Vision Pro is enough for that. MZUI.AddButton adds it.
    /// The sink also keeps the drag threshold for a press on a button. MZPanelView turns the threshold off for a
    /// pinch, but uGUI asks only the nearest drag handler, which is this sink, so the panel is never asked.
    /// </summary>
    public sealed class MZDragSink : MonoBehaviour, IDragHandler
    {
        public void OnDrag(PointerEventData eventData) { }
    }
}
