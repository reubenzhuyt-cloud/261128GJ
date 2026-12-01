using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    public sealed class PageScrollRect : ScrollRect
    {
        [SerializeField] private PageNavigator navigator;
        private int? pointer;
        private int axis;

        public override void OnBeginDrag(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left || pointer != null)
                return;

            pointer = eventData.pointerId;
            LockAxis(eventData);
        }

        public override void OnDrag(PointerEventData eventData)
        {
            if (pointer != eventData.pointerId)
                return;

            if (axis == 0)
                LockAxis(eventData);
            if (axis == 2)
                base.OnDrag(eventData);
        }

        public override void OnEndDrag(PointerEventData eventData)
        {
            if (pointer != eventData.pointerId)
                return;

            int completedAxis = axis;
            pointer = null;
            axis = 0;
            if (completedAxis == 2)
                base.OnEndDrag(eventData);
            else if (completedAxis == 1 && navigator)
                navigator.CompleteSwipe(eventData.position - eventData.pressPosition);
        }

        protected override void OnDisable()
        {
            pointer = null;
            axis = 0;
            base.OnDisable();
            StopMovement();
        }

        private void LockAxis(PointerEventData eventData)
        {
            axis = PageNavigator.DragAxis(eventData.position - eventData.pressPosition);
            if (axis == 2)
                base.OnBeginDrag(eventData);
        }
    }
}
