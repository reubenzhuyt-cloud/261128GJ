using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    public sealed class PagePager : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private const int PageCount = 3;
        private const float MinDrag = 12f;
        private const float VerticalThreshold = 8f;
        private const float AxisRatio = 1.4f;
        private const float EdgeFactor = 0.3f;
        private const float VelocityThreshold = 0.45f;
        private const float CommitFraction = 0.18f;
        private const float DotExtent = 7f;
        private const float DotActiveExtent = 18f;
        private static readonly Color DotIdle = new(.31f, .25f, .14f, .26f);
        private static readonly Color DotActive = new(.64f, .51f, .25f);

        [SerializeField] private RectTransform track;
        [SerializeField] private List<Image> dots = new();
        [SerializeField] private CanvasGroup[] pageGroups = new CanvasGroup[PageCount];
        [SerializeField] private float pageWidth;
        [SerializeField] private PageScrollRect[] verticalScrollers = Array.Empty<PageScrollRect>();
        [SerializeField] private ScrollRect[] verticalScrolls = Array.Empty<ScrollRect>();
        [SerializeField] private MonoBehaviour tweenProvider;

        private Canvas canvas;
        private int? dragPointer;
        private int dragAxis;
        private float dragStartX, dragStartTime, dragDelta, baseY;
        private bool dotsWired;
        private IUiTween tween;
        private bool tweenResolved;

        public int CurrentPage { get; private set; }
        public event Action<int> PageChanged;

        private IUiTween Tween =>
            UiTweenAccess.Resolve(tweenProvider, this, ref tween, ref tweenResolved);

        public float PageWidth
        {
            get
            {
                if (pageWidth > 1f) return pageWidth;
                if (track && track.parent is RectTransform parent && parent.rect.width > 1f) return parent.rect.width;
                if (track) return track.rect.width / Mathf.Max(1, track.childCount);
                return 1f;
            }
        }

        private float CanvasScale
        {
            get
            {
                if (!canvas) canvas = GetComponentInParent<Canvas>();
                return canvas && canvas.scaleFactor > 0f ? canvas.scaleFactor : 1f;
            }
        }

        private void Awake()
        {
            if (track) baseY = track.anchoredPosition.y;
            WireDots();
            GoTo(CurrentPage, false);
        }

        private void OnEnable()
        {
            dragPointer = null;
            dragAxis = 0;
            dragDelta = 0f;
            tweenResolved = false;
            tween = null;
            if (track) GoTo(CurrentPage, false);
        }

        private void OnDisable()
        {
            dragPointer = null;
            dragAxis = 0;
        }

        public void GoTo(int index, bool animate)
        {
            index = Mathf.Clamp(index, 0, PageCount - 1);
            bool changed = index != CurrentPage;
            CurrentPage = index;
            if (track)
            {
                var target = new Vector2(-index * PageWidth, baseY);
                var active = Tween;
                if (active != null) active.KillAll(track);
                if (animate && active != null) active.MoveTo(track, target);
                else track.anchoredPosition = target;
            }
            RefreshDots();
            if (changed) PageChanged?.Invoke(index);
        }

        public void SetPageEnabled(int index, bool enabled)
        {
            if (pageGroups == null || index < 0 || index >= pageGroups.Length || !pageGroups[index]) return;
            pageGroups[index].interactable = enabled;
            pageGroups[index].blocksRaycasts = enabled;
        }

        public bool IsHorizontalGesture(Vector2 delta)
        {
            float scale = CanvasScale;
            float x = Mathf.Abs(delta.x) / scale;
            float y = Mathf.Abs(delta.y) / scale;
            return x > MinDrag && x > y * AxisRatio;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (!enabled || dragPointer != null || eventData.button != PointerEventData.InputButton.Left) return;
            dragPointer = eventData.pointerId;
            dragAxis = 0;
            dragDelta = 0f;
            dragStartX = eventData.position.x;
            dragStartTime = Time.unscaledTime;
            if (track)
            {
                baseY = track.anchoredPosition.y;
                var active = Tween;
                if (active != null) active.KillAll(track);
            }
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (dragPointer != eventData.pointerId) return;
            float scale = CanvasScale;
            float dx = (eventData.position.x - dragStartX) / scale;
            float dy = (eventData.position.y - eventData.pressPosition.y) / scale;
            if (dragAxis == 0)
            {
                dragAxis = ResolveAxis(dx, dy);
                if (dragAxis != 1) return;
                ReleaseVerticalScrollers();
            }
            dragDelta = dx;
            if (track) track.anchoredPosition = new Vector2(-CurrentPage * PageWidth + Rubber(dx), baseY);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (dragPointer != eventData.pointerId) return;
            dragPointer = null;
            int axis = dragAxis;
            dragAxis = 0;
            if (axis != 1)
            {
                GoTo(CurrentPage, false);
                return;
            }

            float width = PageWidth;
            float seconds = Mathf.Max(0.001f, Time.unscaledTime - dragStartTime);
            float velocity = dragDelta * CanvasScale / (seconds * 1000f);
            int next = CurrentPage;
            if (dragDelta < -width * CommitFraction || velocity < -VelocityThreshold) next = CurrentPage + 1;
            else if (dragDelta > width * CommitFraction || velocity > VelocityThreshold) next = CurrentPage - 1;
            GoTo(next, true);
        }

        private int ResolveAxis(float dx, float dy)
        {
            float x = Mathf.Abs(dx);
            float y = Mathf.Abs(dy);
            if (x > MinDrag && x > y * AxisRatio) return 1;
            return y > VerticalThreshold ? 2 : 0;
        }

        private float Rubber(float dx)
        {
            if ((CurrentPage == 0 && dx > 0f) || (CurrentPage == PageCount - 1 && dx < 0f)) return dx * EdgeFactor;
            return dx;
        }

        private void ReleaseVerticalScrollers()
        {
            // 旧接线（PageScrollRect，绑在 PageNavigator）保持原行为：全部停止。
            if (verticalScrollers != null)
            {
                for (int i = 0; i < verticalScrollers.Length; i++)
                    if (verticalScrollers[i]) verticalScrollers[i].StopMovement();
            }

            // 新接线（原生 ScrollRect，P2 页）：只停当前页那一个。
            if (verticalScrolls != null && CurrentPage >= 0 && CurrentPage < verticalScrolls.Length)
            {
                var active = verticalScrolls[CurrentPage];
                if (active) active.StopMovement();
            }
        }

        private void RefreshDots()
        {
            if (dots == null) return;
            for (int i = 0; i < dots.Count; i++)
            {
                if (!dots[i]) continue;
                bool active = i == CurrentPage;
                dots[i].color = active ? DotActive : DotIdle;
                if (dots[i].transform is RectTransform rect)
                    rect.sizeDelta = new Vector2(active ? DotActiveExtent : DotExtent, DotExtent);
            }
        }

        private void WireDots()
        {
            if (dotsWired) return;
            dotsWired = true;
            for (int i = 0; i < dots.Count; i++)
            {
                if (!dots[i]) continue;
                var button = dots[i].GetComponent<Button>();
                if (!button) continue;
                int index = i;
                button.onClick.AddListener(() => GoTo(index, true));
            }
        }
    }

    internal static class UiTweenAccess
    {
        public static IUiTween Resolve(MonoBehaviour provider, Component owner,
            ref IUiTween cache, ref bool resolved)
        {
            if (cache != null) return cache;
            if (resolved) return null;
            if (provider is IUiTween provided) cache = provided;
            if (cache == null && owner) cache = owner.GetComponentInParent<IUiTween>();
            if (cache == null && owner) cache = owner.GetComponentInChildren<IUiTween>(true);
            resolved = true;
            return cache;
        }
    }
}
