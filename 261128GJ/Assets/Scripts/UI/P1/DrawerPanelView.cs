using ExpeditionAnew.Data;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 右侧侧拉栏（<c>RightPanel</c>）的开合表现：点 handle 切换、向左划展开、向右划收起。
    ///
    /// **纯位移写入器**（AGENTS.md §9）：只改已有 <see cref="RectTransform"/> 的
    /// <c>anchoredPosition</c>，绝不建节点、不补组件。位移一律走 <see cref="IUiTween"/>，
    /// 本类绝不直接调用 XTween。
    ///
    /// 裁剪由场景里的 <c>RectMask2D</c> 负责（挂在 P1 页根），本类不假设面板可见区域无裁剪，
    /// 因此只依赖 anchoredPosition 与自身宽度，不读屏幕坐标。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DrawerPanelView : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        [Header("场景节点（禁止运行时创建）")]
        [Tooltip("RightPanel 根。为空时整块跳过，不崩。")]
        [SerializeField] private RectTransform panel;

        [Tooltip("把手按钮：点击切换开合。挂在收起后仍露出的那一小条上。")]
        [SerializeField] private Button handleButton;

        [Tooltip("可拖拽区域；为空时用 panel 自身。")]
        [SerializeField] private RectTransform dragArea;

        [Header("开合")]
        [Tooltip("收起后仍在父级内露出的像素数（把手宽度）。")]
        [SerializeField] private float collapsedPeekPixels = 8f;

        [Tooltip("展开/收起的位移时长（秒）。")]
        [SerializeField] private float slideSeconds = 0.22f;

        [Tooltip("松手时位移超过 panel 宽度的这个比例才算划过，否则回弹。")]
        [SerializeField] private float swipeThresholdFraction = 0.25f;

        private bool isOpen;
        private bool dragging;
        private float dragBaseX;
        private float dragStartPointerX;
        private bool warned;
        private IUiTween tween;
        private bool tweenResolved;

        /// <summary>当前是否展开。</summary>
        public bool IsOpen => isOpen;

        /// <summary>收起时的目标横向位置（供测试/调试读取）。</summary>
        public float CollapsedX => DrawerMath.ClosedX(Width, collapsedPeekPixels);

        private float Width => panel ? panel.rect.width : 0f;

        private IUiTween Tween => P1Tween.Resolve(null, this, nameof(DrawerPanelView), ref tween, ref tweenResolved);

        private void OnEnable()
        {
            if (handleButton)
            {
                handleButton.onClick.RemoveListener(Toggle);
                handleButton.onClick.AddListener(Toggle);
            }

            // 启动即收起：只露把手。布局还没出来时宽度为 0，此时按展开位落位，
            // 下一帧 Start 再按真实宽度校正一次。
            ApplyPosition();
        }

        private void Start()
        {
            if (!isOpen) ApplyPosition();
        }

        private void OnDisable()
        {
            if (handleButton) handleButton.onClick.RemoveListener(Toggle);
        }

        /// <summary>展开。</summary>
        public void Open()
        {
            if (!panel)
            {
                WarnMissing();
                return;
            }

            if (isOpen && Mathf.Abs(panel.anchoredPosition.x - DrawerMath.OpenX) < .01f) return;
            isOpen = true;
            SlideTo(DrawerMath.OpenX);
        }

        /// <summary>收起。</summary>
        public void Close()
        {
            if (!panel)
            {
                WarnMissing();
                return;
            }

            float target = CollapsedX;
            if (!isOpen && Mathf.Abs(panel.anchoredPosition.x - target) < .01f) return;
            isOpen = false;
            SlideTo(target);
        }

        /// <summary>切换开合。</summary>
        public void Toggle()
        {
            if (isOpen) Close();
            else Open();
        }

        // ------------------------------------------------------------------ 拖拽转发

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (!panel || eventData == null) return;
            // 有独立拖拽区时只接受落在那块区域里的拖拽，其余（卡片、按钮）留在原地。
            if (dragArea && !RectTransformUtility.RectangleContainsScreenPoint(
                    dragArea, eventData.position, eventData.pressEventCamera))
                return;

            dragging = true;
            dragBaseX = panel.anchoredPosition.x;
            dragStartPointerX = eventData.position.x;
            Tween?.KillAll(panel);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!dragging || !panel || eventData == null) return;
            float delta = eventData.position.x - dragStartPointerX;
            float x = Mathf.Clamp(dragBaseX + delta, DrawerMath.OpenX, Mathf.Max(DrawerMath.OpenX, CollapsedX));
            panel.anchoredPosition = new Vector2(x, panel.anchoredPosition.y);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (!dragging) return;
            dragging = false;
            if (!panel) return;

            float delta = eventData == null ? 0f : eventData.position.x - dragStartPointerX;
            bool target = DrawerMath.DecideTarget(delta, Width, swipeThresholdFraction, isOpen);
            if (target) Open();
            else Close();
        }

        // ------------------------------------------------------------------ 内部

        private void SlideTo(float x)
        {
            if (!panel) return;
            var y = panel.anchoredPosition.y;
            var to = new Vector2(x, y);
            var activeTween = Tween;
            if (activeTween == null)
            {
                // 没有动画门面：直接落到终态，绝不因为缺 tween 而卡在中间。
                panel.anchoredPosition = to;
                return;
            }

            activeTween.MoveTo(panel, to, slideSeconds);
        }

        private void ApplyPosition()
        {
            if (!panel) return;
            float x = isOpen ? DrawerMath.OpenX : CollapsedX;
            panel.anchoredPosition = new Vector2(x, panel.anchoredPosition.y);
        }

        private void WarnMissing()
        {
            if (warned) return;
            warned = true;
            GameLog.Warn(LogCategory.UI,
                "[DrawerPanelView] panel 引用为空，侧拉栏开合已跳过。请在 RightPanel 上接线 panel/handleButton。");
        }
    }
}
