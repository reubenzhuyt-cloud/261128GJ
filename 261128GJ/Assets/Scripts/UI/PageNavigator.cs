using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    public sealed class PageNavigator : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private const int PageCount = 3;
        private const float DirectionRatio = 1.35f;
        private const float MinimumSwipe = 64f;
        private static readonly Color Selected = new(.85f,.72f,.40f);
        private static readonly Color Unselected = new(.88f,.85f,.77f);

        [SerializeField] private GameObject[] pages = new GameObject[PageCount];
        [SerializeField] private Button[] tabs = new Button[PageCount];
        [SerializeField] private Canvas canvas;
        private int? dragPointer;

        public int CurrentPage { get; private set; }

        private void Awake() => Refresh();

        public void ShowExpedition() => SelectPage(0);
        public void ShowCharacter() => SelectPage(1);
        public void ShowSettings() => SelectPage(2);

        public bool SelectPage(int page)
        {
            page = Mathf.Clamp(page, 0, PageCount - 1);
            if (page == CurrentPage)
                return false;

            CurrentPage = page;
            Refresh();
            return true;
        }

        public void CompleteSwipe(Vector2 delta)
        {
            float scale = canvas ? canvas.scaleFactor : 1f;
            SelectPage(CurrentPage + SwipePageOffset(delta, scale));
        }

        public static int SwipePageOffset(Vector2 delta, float canvasScale)
        {
            if (Mathf.Abs(delta.x) < MinimumSwipe * canvasScale || DragAxis(delta) != 1)
                return 0;

            return delta.x < 0f ? 1 : -1;
        }

        // The margin between the axes keeps near-diagonal motion undecided.
        internal static int DragAxis(Vector2 delta)
        {
            float x = Mathf.Abs(delta.x);
            float y = Mathf.Abs(delta.y);
            if (x > y * DirectionRatio)
                return 1;
            return y > x * DirectionRatio ? 2 : 0;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left && dragPointer == null)
                dragPointer = eventData.pointerId;
        }

        public void OnDrag(PointerEventData eventData) { }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (dragPointer != eventData.pointerId)
                return;

            dragPointer = null;
            CompleteSwipe(eventData.position - eventData.pressPosition);
        }

        private void OnDisable() => dragPointer = null;

        private void Refresh()
        {
            for (int i = 0; i < PageCount; i++)
            {
                if (i < pages.Length && pages[i])
                    pages[i].SetActive(i == CurrentPage);
                if (i < tabs.Length && tabs[i] && tabs[i].image)
                    tabs[i].image.color = i == CurrentPage ? Selected : Unselected;
            }
        }
    }
}
