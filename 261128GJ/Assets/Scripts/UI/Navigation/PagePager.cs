using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 三页横向翻页：轨道位移 + 圆点。
    ///
    /// 手势状态机必须自愈：现实的指针抬起不一定会以 IEndDrag 回到本对象
    /// （在矩形外松开、失焦、子级 ScrollRect 抢走拖拽）。因此每一次新的按下都无条件
    /// 重置手势，抬起 / 结束拖拽 / 失焦 / 禁用四条路径都会收尾，任何残留手势都不会
    /// 把 pager 永久锁死。
    /// </summary>
    public sealed class PagePager : MonoBehaviour,
        IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerDownHandler, IPointerUpHandler
    {
        private const int PageCount = 3;
        private const float EdgeFactor = 0.3f;
        private const float VelocityThreshold = 0.45f;
        private const float CommitFraction = 0.18f;
        private const float DotExtent = 7f;
        private const float DotActiveExtent = 18f;
        private static readonly Color DotIdle = new(.31f, .25f, .14f, .26f);
        private static readonly Color DotActive = new(.64f, .51f, .25f);

        /// <summary>手势轴向裁决判据：水平 / 垂直共用一个阈值表，避免两处字面量漂移。</summary>
        private static class Threshold
        {
            /// <summary>水平拖拽的最小位移（画布像素）。</summary>
            public const float HorizontalDrag = 12f;

            /// <summary>水平位移须超过垂直位移的倍数，才算横向手势。</summary>
            public const float AxisRatio = 1.4f;

            /// <summary>垂直拖拽的最小位移，低于它视为「尚未定向」。</summary>
            public const float VerticalDrag = 8f;
        }

        private const int AxisNone = 0;
        private const int AxisHorizontal = 1;
        private const int AxisVertical = 2;

        [SerializeField] private RectTransform track;
        [SerializeField] private List<Image> dots = new();
        [SerializeField] private CanvasGroup[] pageGroups = new CanvasGroup[PageCount];
        [SerializeField] private float pageWidth;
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

        /// <summary>是否正有一个指针在驱动本 pager（诊断用；正常释放后必须为 false）。</summary>
        public bool IsDragging => dragPointer.HasValue;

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
            ResetGesture();
            tweenResolved = false;
            tween = null;
            if (track) GoTo(CurrentPage, false);
        }

        private void OnDisable() => ResetGesture();

        /// <summary>切出窗口时指针抬起永远收不到；此时把 pager 收回整页，避免手势挂死。</summary>
        private void OnApplicationFocus(bool focused)
        {
            if (!focused) CancelGesture();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) CancelGesture();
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

        /// <summary>水平手势判据：位移够大，且横向明显压过纵向。</summary>
        public bool IsHorizontalGesture(Vector2 delta)
        {
            float scale = CanvasScale;
            return IsHorizontal(Mathf.Abs(delta.x) / scale, Mathf.Abs(delta.y) / scale);
        }

        /// <summary>
        /// 每一次按下都无条件重置手势：上一次的抬起可能落在矩形外或被子级 ScrollRect 吃掉，
        /// 只靠 IEndDrag 清理会让 pager 永久失效。
        /// </summary>
        public void OnPointerDown(PointerEventData eventData)
        {
            AbortGesture();
        }

        /// <summary>抬起是 IEndDrag 之外的第二条收尾路径，保证任何按下都能闭合。</summary>
        public void OnPointerUp(PointerEventData eventData)
        {
            if (dragPointer == null) return;
            if (dragPointer != eventData.pointerId) return;
            FinishDrag();
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (!enabled || eventData.button != PointerEventData.InputButton.Left) return;
            // 同一指针重复 BeginDrag 才是真正的重复事件；别的指针说明旧手势已失效，先收尾。
            if (dragPointer != null)
            {
                if (dragPointer == eventData.pointerId) return;
                AbortGesture();
            }

            dragPointer = eventData.pointerId;
            dragAxis = AxisNone;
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
            if (dragAxis == AxisNone)
            {
                dragAxis = ResolveAxis(dx, dy);
                if (dragAxis != AxisHorizontal) return;
                // 纵向 ScrollRect 已经把这一拖当滚动处理了，横向接管时必须停掉它，
                // 否则翻页的同时页面自己还在惯性滚动。
                ReleaseVerticalScrollers(CurrentPage, NeighborToward(dx));
            }
            dragDelta = dx;
            if (track) track.anchoredPosition = new Vector2(-CurrentPage * PageWidth + Rubber(dx), baseY);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (dragPointer == eventData.pointerId)
            {
                FinishDrag();
                return;
            }

            // 结束事件来自别的指针：不能替本手势翻页，但旧手势的指针显然已经不在了，
            // 必须清掉，否则下一次 OnBeginDrag 会被它挡住。
            if (dragPointer != null) AbortGesture();
        }

        /// <summary>收尾并落到整页：提交翻页或弹回当前页，绝不留半格偏移。</summary>
        private void FinishDrag()
        {
            int axis = dragAxis;
            dragPointer = null;
            dragAxis = AxisNone;
            if (axis != AxisHorizontal)
            {
                GoTo(CurrentPage, false);
                return;
            }

            GoTo(TargetPage(dragDelta) ?? CurrentPage, true);
        }

        /// <summary>按位移与速度预测落点页；没有明显方向时返回 null（保持当前页）。</summary>
        private int? TargetPage(float dx)
        {
            float width = PageWidth;
            float seconds = Mathf.Max(0.001f, Time.unscaledTime - dragStartTime);
            float velocity = dx * CanvasScale / (seconds * 1000f);
            if (dx < -width * CommitFraction || velocity < -VelocityThreshold) return CurrentPage + 1;
            if (dx > width * CommitFraction || velocity > VelocityThreshold) return CurrentPage - 1;
            return null;
        }

        /// <summary>拖拽过程中（速度尚未可信）按位移方向判断相邻页，用于停滚动。</summary>
        private int? NeighborToward(float dx)
        {
            if (dx < 0f && CurrentPage + 1 < PageCount) return CurrentPage + 1;
            if (dx > 0f && CurrentPage > 0) return CurrentPage - 1;
            return null;
        }

        /// <summary>
        /// 放弃当前手势并弹回整页。任何「指针抬起收不到」的路径（失焦、切后台、被外部打断）
        /// 都应调用它，保证不会留下半格偏移或挂死的手势状态。
        /// </summary>
        public void CancelGesture()
        {
            AbortGesture();
        }

        private void AbortGesture()
        {
            dragPointer = null;
            dragAxis = AxisNone;
            dragDelta = 0f;
            if (!track) return;
            var active = Tween;
            if (active != null) active.KillAll(track);
            track.anchoredPosition = new Vector2(-CurrentPage * PageWidth, baseY);
        }

        private void ResetGesture()
        {
            dragPointer = null;
            dragAxis = AxisNone;
            dragDelta = 0f;
        }

        private static bool IsHorizontal(float x, float y) =>
            x > Threshold.HorizontalDrag && x > y * Threshold.AxisRatio;

        private int ResolveAxis(float dx, float dy)
        {
            float x = Mathf.Abs(dx);
            float y = Mathf.Abs(dy);
            if (IsHorizontal(x, y)) return AxisHorizontal;
            return y > Threshold.VerticalDrag ? AxisVertical : AxisNone;
        }

        private float Rubber(float dx)
        {
            if ((CurrentPage == 0 && dx > 0f) || (CurrentPage == PageCount - 1 && dx < 0f)) return dx * EdgeFactor;
            return dx;
        }

        /// <summary>停掉与本次手势有关的页的纵向滚动：离开页与落点页各一次。</summary>
        private void ReleaseVerticalScrollers(int from, int? to)
        {
            StopVerticalScroll(from);
            if (to.HasValue) StopVerticalScroll(to.Value);
        }

        private void StopVerticalScroll(int page)
        {
            if (verticalScrolls == null || page < 0 || page >= verticalScrolls.Length) return;
            var active = verticalScrolls[page];
            if (active) active.StopMovement();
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
