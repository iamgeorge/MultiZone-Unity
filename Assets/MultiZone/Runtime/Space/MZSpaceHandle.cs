using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace MultiZone.View
{
    /// <summary>
    /// A grab target that passes its pointer events on: the bar under a zone (move) and the knob at its corner
    /// (resize). The drag threshold is off, so a pinch moves it at once, as with windows.
    /// </summary>
    public sealed class MZSpaceHandle : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler, IInitializePotentialDragHandler
    {
        public Action<PointerEventData> down, drag, up;
        int pointerId = int.MinValue;

        public void OnInitializePotentialDrag(PointerEventData e)
        {
            if (e != null) e.useDragThreshold = false;
        }

        public void OnPointerDown(PointerEventData e)
        {
            if (e == null || e.button != PointerEventData.InputButton.Left) return;
            pointerId = e.pointerId;
            down?.Invoke(e);
        }

        public void OnDrag(PointerEventData e)
        {
            if (e == null || e.pointerId != pointerId) return;
            drag?.Invoke(e);
        }

        public void OnPointerUp(PointerEventData e)
        {
            if (e == null || e.pointerId != pointerId) return;
            pointerId = int.MinValue;
            up?.Invoke(e);
        }
    }
}
