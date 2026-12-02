using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 三页横向翻页：轨道位移 + 圆点 + 由轨道位置驱动的连续淡入淡出。
    ///
    /// 本类是页面可见性的**唯一写入方**：alpha / interactable / blocksRaycasts 全部由
    /// <see cref="ApplyTransitionVisuals"/> 依据轨道实时位置计算，因此视口里任何时刻都有内容，
    /// 不会出现「轨道已停、淡入还没开始」的空帧。
    ///
    /// 手势状态机必须自愈：现实的指针抬起不一定会以 IEndDrag 回到本对象
    /// （在矩形外松开、失焦、子级 ScrollRect 抢走拖拽）。因此每一次新的按下都无条件
    /// 重置手势，抬起 / 结束拖拽 / 失焦 / 禁用四条路径都会收尾，任何残留手势都不会
    /// 把 pager 永久锁死。
    ///
    /// 读指针状态一律走 Input System（`Pointer` / `Mouse` / `Touchscreen`），**绝不**读 legacy
    /// `UnityEngine.Input`：本项目 Active Input Handling 为 Input System only，读 legacy 会直接抛
    /// `InvalidOperationException`，而守卫是每帧跑的，抛一次就等价于永久锁死。
    ///
    /// 页与组件的关系一律由 <see cref="PageBinding.page"/> 显式给出，绝不依赖数组下标、
    /// 兄弟顺序或对象名字，因此手工调整场景层级不会静默错页。
    /// </summary>
    public sealed class PagePager : MonoBehaviour,
        IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerDownHandler, IPointerUpHandler
    {
        /// <summary>
        /// 显式页绑定。`page` 是唯一真源：0=P1、1=P2、2=P3。
        /// 场景里新增/移动页面时只需改这里，不需要保证列表顺序。
        /// </summary>
        [Serializable]
        public struct PageBinding
        {
            [Tooltip("页号（0=P1，1=P2，2=P3）。显式值，不是列表位置。")]
            public int page;

            [Tooltip("页面根节点；翻页开始前会被激活，避免「移动一个未激活的页面」。")]
            public RectTransform root;

            [Tooltip("页面 CanvasGroup；alpha / interactable / blocksRaycasts 由 pager 独占写入。")]
            public CanvasGroup group;

            [Tooltip("该页的纵向 ScrollRect；横向手势接管时停掉它的惯性。")]
            public ScrollRect scroll;
        }

        /// <summary>
        /// 圆点兜底接线：`page` 显式给出目标页，绝不依赖列表位置或层级顺序。
        /// </summary>
        [Serializable]
        public struct DotBinding
        {
            [Tooltip("目标页号（0=P1，1=P2，2=P3）。显式值，不是列表位置。")]
            public int page;

            [Tooltip("该页对应的圆点按钮；为空时不接线并告警。")]
            public Button button;
        }

        /// <summary>
        /// 全部可调参数集中一张表：改手势手感只改这里，避免字面量散落在方法里漂移。
        /// 括号内为本次改动前的旧值，便于审计。
        /// </summary>
        private static class Tuning
        {
            /// <summary>横向手势的最小位移（画布像素）。旧值 12f。</summary>
            public const float HorizontalDrag = 8f;

            /// <summary>横向位移须超过纵向位移的倍数才算横向。旧值 1.4f。</summary>
            public const float AxisRatio = 1.25f;

            /// <summary>垂直拖拽的最小位移，低于它视为「尚未定向」。</summary>
            public const float VerticalDrag = 8f;

            /// <summary>轴向锁定后，移动超过该距离再重估一次，避免斜滑锁死在错误的轴上。</summary>
            public const float RelockDistance = 24f;

            /// <summary>甩动提交的速度阈值（画布像素/毫秒）。与距离阈值是「或」的关系。</summary>
            public const float FlickVelocity = 0.45f;

            /// <summary>距离提交比例：拖过 1/4 页就翻页。旧值 0.18f。</summary>
            public const float CommitFraction = 0.25f;

            /// <summary>越界橡皮筋的基础系数。旧值 0.3f（保持不变）。</summary>
            public const float EdgeFactor = 0.3f;

            /// <summary>越界越远阻力越大：额外按 0.5 比例削弱。0 表示硬墙。</summary>
            public const float EdgeSoftening = 0.5f;

            /// <summary>回弹动画时长（秒）。要求精确落在页边界，因此用缓出三次曲线。</summary>
            public const float SnapDuration = 0.2f;

            /// <summary>
            /// 圆点点击的整页扫过时长（秒）。比拖拽回弹更短，让「点一下就到位」读作干脆的切换，
            /// 而不是一次慢滑。它是独立常量，不复用 <see cref="SnapDuration"/>。
            /// </summary>
            public const float DotJumpDuration = 0.19f;

            /// <summary>
            /// 半透明遮罩的 alpha 阈值：低于它的页不接收射线。
            /// 旧值 0.5 —— 出页淡出到 0.5 以下即失活，而 ScrollRect 一旦丢失按下就不再来事件，
            /// 这正是「滑一次后 pager 死掉」的成因，现已降到 0.1。
            /// </summary>
            public const float InteractiveAlpha = 0.1f;

            /// <summary>进入页的最低不透明度系数：即使刚露头也要读作「正在到来」，不是空洞。0.35 即 35%。</summary>
            public const float IncomingAlphaFloor = 0.35f;

            /// <summary>
            /// 手势「挂死」的安全阈值（秒）。指针已不在屏幕上而手势仍开着，超过此时长就强制收尾，
            /// 保证坏事件（漏发的抬起、被吃掉的 EndDrag）不会永久锁死 pager。
            /// </summary>
            public const float StaleGestureSeconds = 1f;

            /// <summary>
            /// 安全网单帧累加的上限（秒）。暂停/卡顿恢复后的巨大帧间隔不能一帧就判死手势，
            /// 逐帧钳制后「1 秒」代表的始终是真实的 1 秒输入静默。
            /// </summary>
            public const float MaxGuardStep = 0.25f;

            /// <summary>圆点：常态宽度。</summary>
            public const float DotExtent = 7f;

            /// <summary>圆点：当前页宽度。</summary>
            public const float DotActiveExtent = 18f;
        }

        /// <summary>页数上限。用于钳制越界请求；真实页由 <see cref="pages"/> 决定。</summary>
        public const int MaxPages = 3;

        private const int AxisNone = 0;
        private const int AxisHorizontal = 1;
        private const int AxisVertical = 2;

        private static readonly Color DotIdle = new(.31f, .25f, .14f, .26f);
        private static readonly Color DotActive = new(.64f, .51f, .25f);

        [Header("轨道与页绑定")]
        [SerializeField] private RectTransform track;

        [Tooltip("显式页绑定；page 必须填写，顺序无意义。")]
        [SerializeField] private PageBinding[] pages = Array.Empty<PageBinding>();

        [Header("圆点")]
        [SerializeField] private List<Image> dots = new();

        [Tooltip("可选：圆点 i 对应的页号（只影响高亮顺序）。留空表示按顺序高亮。")]
        [SerializeField] private int[] dotPages = Array.Empty<int>();

        [Tooltip("可选兜底接线：每项显式给出 page 与其按钮。场景 Inspector 的 onClick " +
                 "仍是权威；此项只在按钮尚未挂持久监听器时补一份，避免圆点变成死 UI。")]
        [SerializeField] private DotBinding[] dotButtons = Array.Empty<DotBinding>();

        [Header("尺寸")]
        [SerializeField] private float pageWidth;
        [SerializeField] private MonoBehaviour tweenProvider;

        [Header("旧版索引接线（迁移用，场景改为 pages 后删除）")]
        [SerializeField] private CanvasGroup[] pageGroups = new CanvasGroup[MaxPages];
        [SerializeField] private ScrollRect[] verticalScrolls = Array.Empty<ScrollRect>();

        private Canvas canvas;
        private int? dragPointer;
        private int dragAxis;
        private bool axisRelocked;
        private float dragStartX, dragStartTime, dragDelta, dragBaseX, baseY;
        private bool migrationDone;
        private bool dotsWarned;
        private int dotPageShown = -1;
        private readonly HashSet<int> warnedPages = new();
        private bool[] pageEnabled = Array.Empty<bool>();
        private IUiTween tween;
        private bool tweenResolved;

        private bool snapping;
        private float snapFromX, snapToX, snapElapsed, snapDuration = Tuning.SnapDuration;
        private int snapTargetPage = -1;

        /// <summary>手势开着、却确认不到「指针仍按在 pager 上」的累计时长（秒）。</summary>
        private float staleGestureSeconds;

        /// <summary>
        /// 本指针最近一次的事件数据。uGUI 对同一个指针始终复用这一个实例，抬起时会清空
        /// <c>pointerPress</c> / <c>pointerDrag</c>，因此它本身就是「指针是否还按着」的真源，
        /// 不需要再去问 legacy <c>UnityEngine.Input</c>（本项目已切到 Input System，读它会抛异常）。
        /// </summary>
        private PointerEventData dragEventData;

        private bool staleGuardWarned;
        private bool dotButtonsWired;
        private readonly HashSet<int> warnedDots = new();

        [Header("诊断")]
        [SerializeField] private bool logGestures = true;

        /// <summary>上一次 OnDrag 诊断里的 AxisNone→已定向 跳变判定用的轴值；只在状态变化时打日志。</summary>
        private int loggedAxis = AxisNone;

        /// <summary>上一次打印的 alpha/blocksRaycasts 快照，用于「值变化才打」。</summary>
        private readonly Dictionary<int, (float alpha, bool interactable, bool blocks)> loggedVisuals = new();

        /// <summary>轨道偏离边界是否已打过日志（锁存，避免每帧刷屏）。</summary>
        private bool boundaryDeviationLogged;

        public int CurrentPage { get; private set; }

        /// <summary>「逻辑页已提交」通知：只服务玩法/刷新，绝不负责打开可见性。</summary>
        public event Action<int> PageChanged;

        /// <summary>是否正有一个指针在驱动本 pager（诊断用；正常释放后必须为 false）。</summary>
        public bool IsDragging => dragPointer.HasValue;

        /// <summary>是否正在回弹到页边界。</summary>
        public bool IsSnapping => snapping;

        /// <summary>
        /// 当前过渡进度：0 = 正好停在 <see cref="CurrentPage"/>，1 = 正好停在相邻页。
        /// 由轨道实时位置推导，不读任何缓存标志。
        /// </summary>
        public float TransitionProgress
        {
            get
            {
                float width = PageWidth;
                if (!track || width <= 1f) return 0f;
                float signed = -track.anchoredPosition.x / width - CurrentPage;
                return Mathf.Clamp01(Mathf.Abs(signed));
            }
        }

        private IUiTween Tween =>
            UiTweenAccess.Resolve(tweenProvider, this, ref tween, ref tweenResolved);

        public float PageWidth
        {
            get
            {
                if (pageWidth > 1f) return pageWidth;
                if (!track) return 1f;
                // 页数只从显式绑定推导，绝不数子节点：子节点数量随美术改动而变化。
                int count = pages != null && pages.Length > 0 ? pages.Length : MaxPages;
                return track.rect.width / Mathf.Max(1, count);
            }
        }

        // ------------------------------------------------------------------ 诊断

        /// <summary>统一诊断出口。前缀 `[PagerDBG]` 便于 Console 过滤；Inspector 可关闭。</summary>
        private void LogGesture(string message)
        {
            if (!logGestures) return;
            Debug.Log($"[PagerDBG] {message}");
        }

        /// <summary>`dragPointer` 的展示形式，null 时明确写 none，避免和 0 号指针混淆。</summary>
        private string DragPointerText => dragPointer.HasValue ? dragPointer.Value.ToString() : "none";

        /// <summary>轨道横坐标的展示形式（无轨道时写 N/A）。</summary>
        private string TrackXText => track ? track.anchoredPosition.x.ToString("F1") : "N/A";

        /// <summary>当前生效的绑定数量与缺失项摘要，用于判断「binding 是否找到」。</summary>
        private string BindingSummary()
        {
            if (pages == null || pages.Length == 0) return "bindings=0";
            int withGroup = 0, withRoot = 0, withScroll = 0;
            for (int i = 0; i < pages.Length; i++)
            {
                if (pages[i].group) withGroup++;
                if (pages[i].root) withRoot++;
                if (pages[i].scroll) withScroll++;
            }
            return $"bindings={pages.Length} group={withGroup} root={withRoot} scroll={withScroll}";
        }

        private float CanvasScale
        {
            get
            {
                if (!canvas) canvas = GetComponentInParent<Canvas>();
                return canvas && canvas.scaleFactor > 0f ? canvas.scaleFactor : 1f;
            }
        }

        // ------------------------------------------------------------------ 生命周期

        private void Awake()
        {
            if (track) baseY = track.anchoredPosition.y;
            EnsureBindings();
            GoTo(CurrentPage, false);
        }

        private void OnEnable()
        {
            ResetGesture();
            tweenResolved = false;
            tween = null;
            EnsureBindings();
            WireDotButtons();
            GoTo(CurrentPage, false);
        }

        private void OnDisable() => ResetGesture();

        private void Update()
        {
            if (!isActiveAndEnabled) return;

            // 自愈观测：手势与回弹都不进行时，轨道若还偏离页边界，说明有外部写入（或事件丢失）。
            // 只在「首次发现偏移」时打一次（锁存到回到边界为止），绝不每帧刷屏。
            if (logGestures && track)
            {
                bool idle = !snapping && dragPointer == null;
                float boundary = Boundary(CurrentPage);
                bool offBoundary = idle && Mathf.Abs(track.anchoredPosition.x - boundary) > .5f;
                if (offBoundary && !boundaryDeviationLogged)
                {
                    boundaryDeviationLogged = true;
                    LogGesture($"Update 发现轨道偏离边界：trackX={track.anchoredPosition.x:F1} " +
                               $"边界={boundary:F1} CurrentPage={CurrentPage}（无手势、未回弹）");
                }
                else if (!offBoundary)
                {
                    boundaryDeviationLogged = false;
                }
            }

            AdvanceSnap(Time.unscaledDeltaTime);
            AdvanceGestureGuard(Time.unscaledDeltaTime);
        }

        /// <summary>
        /// 硬安全网：手势还开着、却确认不到「指针仍按在 pager 上」，就逐帧累计；超过
        /// <see cref="Tuning.StaleGestureSeconds"/> 强制收尾，让下一次按下必定生效。
        /// 只在开发构建里告警一次，避免刷屏。
        ///
        /// 公开是为了让 EditMode 测试用可控的 delta 驱动同一条代码路径（与 <see cref="AdvanceSnap"/> 同理），
        /// 而不必真的等待一秒。
        /// </summary>
        public void AdvanceGestureGuard(float unscaledDelta)
        {
            if (dragPointer == null)
            {
                staleGestureSeconds = 0f;
                return;
            }

            if (IsPointerHeld())
            {
                staleGestureSeconds = 0f;
                return;
            }

            // 暂停/卡顿恢复后的巨大帧间隔不能一帧就判死：逐帧钳制，让阈值始终代表真实静默时长。
            staleGestureSeconds += Mathf.Min(Mathf.Max(0f, unscaledDelta), Tuning.MaxGuardStep);
            if (staleGestureSeconds < Tuning.StaleGestureSeconds) return;

            LogGesture($"AdvanceGestureGuard 触发 CancelGesture：staleGestureSeconds={staleGestureSeconds:F2} " +
                       $"阈值={Tuning.StaleGestureSeconds} IsPointerHeld()=False dragPointer={DragPointerText} " +
                       $"CurrentPage={CurrentPage}");

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (!staleGuardWarned)
            {
                staleGuardWarned = true;
                Debug.LogWarning($"[PagePager] 手势超过 {Tuning.StaleGestureSeconds}s 没有指针按住，已强制收尾" +
                                 "（抬起事件可能被子级 ScrollRect 吃掉）。");
            }
#endif
            CancelGesture();
        }

        /// <summary>
        /// 指针是否仍按在 pager 上。主信号必须是 uGUI 交给本组件的**这个指针**的事件数据：
        /// 抬起时模块会把 <c>pointerPress</c>/<c>pointerDrag</c> 置空，因此它精确回答「按在 pager 上」。
        /// 不能反过来先问设备——用户在别处按住时设备也是 pressed，那样挂死的手势就永远不会被收掉。
        /// 只有完全没有事件数据时才退到设备状态（防御性路径）。
        /// 任何异常一律按「没按着」处理 —— 宁可让安全网收尾，也不能把手势挂死。
        /// </summary>
        private bool IsPointerHeld()
        {
            if (dragEventData != null)
            {
                try
                {
                    return dragEventData.pointerPress != null || dragEventData.pointerDrag != null;
                }
                catch (Exception)
                {
                    return false;
                }
            }

            return TryReadDevicePointerHeld() ?? false;
        }

        /// <summary>
        /// 读设备层「是否还有指针按着」。true/false 为确定结论；null 表示没有可用设备
        /// （后端未就绪或读取出错），由调用方决定退路。
        /// </summary>
        private static bool? TryReadDevicePointerHeld()
        {
            try
            {
                bool anyDevice = false;

                var pointer = Pointer.current;
                if (pointer != null)
                {
                    anyDevice = true;
                    if (pointer.press.isPressed) return true;
                }

                var touchscreen = Touchscreen.current;
                if (touchscreen != null)
                {
                    anyDevice = true;
                    var touches = touchscreen.touches;
                    for (int i = 0; i < touches.Count; i++)
                        if (touches[i].press.isPressed) return true;
                }

                var mouse = Mouse.current;
                if (mouse != null)
                {
                    anyDevice = true;
                    if (mouse.leftButton.isPressed) return true;
                }

                return anyDevice ? false : null;
            }
            catch (Exception)
            {
                // 设备在读取途中被移除、或后端尚未就绪：无法据此判断，交给调用方的退路。
                return null;
            }
        }

        /// <summary>
        /// 每帧重算一次可见性，保证 pager 是页面 alpha / interactable / blocksRaycasts 的
        /// 最后一个写入方：其他视图在 OnEnable 里写过的 alpha 不会留到渲染。
        /// 值未变化时不写，避免无谓的 canvas 脏标记。
        /// </summary>
        private void LateUpdate() => ApplyTransitionVisuals();

        /// <summary>切出窗口时指针抬起永远收不到；此时把 pager 收回整页，避免手势挂死。</summary>
        private void OnApplicationFocus(bool focused)
        {
            if (!focused) CancelGesture();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) CancelGesture();
        }

        // ------------------------------------------------------------------ 显式绑定

        /// <summary>
        /// 注入显式页绑定（场景 Inspector 之外的第二条入口：测试与运行时重建）。
        /// 传入后旧版索引数组不再参与任何决策。
        /// </summary>
        public void BindPages(PageBinding[] bindings)
        {
            pages = bindings ?? Array.Empty<PageBinding>();
            migrationDone = true;
            warnedPages.Clear();
            EnsurePageEnabledArray();
            ApplyTransitionVisuals();
        }

        /// <summary>
        /// 解析绑定。优先使用显式 <see cref="pages"/>；为空时才按旧版索引数组迁移一次，
        /// 迁移的对应关系在此处一次性写死为 page = 下标，之后所有读取都走显式字段。
        /// </summary>
        private void EnsureBindings()
        {
            EnsurePageEnabledArray();
            if (migrationDone) return;
            migrationDone = true;

            if (pages != null && pages.Length > 0 && HasAnyGroup(pages))
            {
                LogBindings();
                return;
            }

            var migrated = new List<PageBinding>();
            if (pageGroups != null)
            {
                for (int i = 0; i < pageGroups.Length; i++)
                {
                    var group = pageGroups[i];
                    if (!group) continue;
                    migrated.Add(new PageBinding
                    {
                        page = i,
                        root = group.transform as RectTransform,
                        group = group,
                        scroll = verticalScrolls != null && i < verticalScrolls.Length ? verticalScrolls[i] : null
                    });
                }
            }

            if (migrated.Count > 0) pages = migrated.ToArray();
            LogBindings();
        }

        /// <summary>只打一次绑定摘要：EnsureBindings 会被 LateUpdate 频繁调用，绝不能每帧刷屏。</summary>
        private void LogBindings()
        {
            if (!logGestures) return;
            var detail = new System.Text.StringBuilder();
            if (pages != null)
            {
                for (int i = 0; i < pages.Length; i++)
                {
                    detail.Append($" #p{pages[i].page}[root={(pages[i].root ? "ok" : "NULL")},")
                        .Append($"group={(pages[i].group ? "ok" : "NULL")},")
                        .Append($"scroll={(pages[i].scroll ? "ok" : "NULL")}]");
                }
            }
            LogGesture($"EnsureBindings {BindingSummary()}{detail} pageWidth={PageWidth:F1} track={(track ? "ok" : "NULL")}");
        }

        private static bool HasAnyGroup(PageBinding[] bindings)
        {
            if (bindings == null) return false;
            for (int i = 0; i < bindings.Length; i++)
                if (bindings[i].group) return true;
            return false;
        }

        private void EnsurePageEnabledArray()
        {
            if (pageEnabled != null && pageEnabled.Length >= MaxPages) return;
            pageEnabled = new bool[MaxPages];
            for (int i = 0; i < pageEnabled.Length; i++) pageEnabled[i] = true;
        }
        private PageBinding? FindBinding(int page)
        {
            EnsureBindings();
            if (pages == null) return null;
            for (int i = 0; i < pages.Length; i++)
                if (pages[i].page == page) return pages[i];
            return null;
        }

        private void WarnPage(int page, string why)
        {
            if (!warnedPages.Add(page)) return;
            Debug.LogWarning($"[PagePager] 页 {page} 缺少序列化引用「{why}」，在绑定补上之前该页不参与过渡。");
        }

        // ------------------------------------------------------------------ 翻页

        public void GoTo(int index, bool animate)
        {
            GoTo(index, animate, Tuning.SnapDuration);
        }

        /// <summary>
        /// 翻页。`duration` 允许圆点点击用更短的扫过时间，而不影响拖拽回弹手感。
        /// 回弹一律走本类的缓出动画，不依赖任何 tween 完成回调，因此手势随时可重新开始。
        /// </summary>
        public void GoTo(int index, bool animate, float duration)
        {
            EnsureBindings();
            index = Mathf.Clamp(index, 0, MaxPages - 1);
            int previous = CurrentPage;

            if (!track)
            {
                // 无轨道（测试或极简场景）：只落状态，不碰布局。
                snapping = false;
                CurrentPage = index;
                ApplyTransitionVisuals();
                if (index != previous) PageChanged?.Invoke(index);
                return;
            }

            var activeTween = Tween;
            if (activeTween != null) activeTween.KillAll(track);

            float target = Boundary(index);
            if (animate && isActiveAndEnabled)
            {
                EnsurePagesActiveForTransition(previous, index);
                snapping = true;
                snapTargetPage = index;
                snapFromX = track.anchoredPosition.x;
                snapToX = target;
                snapElapsed = 0f;
                snapDuration = Mathf.Max(0.01f, duration);
                ApplyTransitionVisuals();
                return;
            }

            snapping = false;
            snapTargetPage = -1;
            track.anchoredPosition = new Vector2(target, baseY);
            CurrentPage = index;
            ApplyTransitionVisuals();
            if (index != previous) PageChanged?.Invoke(index);
        }

        /// <summary>
        /// 圆点/直接命令入口：忽略拖拽距离与阈值，短时长一次到位。
        /// 中途每一帧都由 <see cref="ApplyTransitionVisuals"/> 连续重算，因此跨页（0→2）也不会闪空。
        /// </summary>
        public void JumpTo(int index)
        {
            GoTo(index, true, Tuning.DotJumpDuration);
        }

        /// <summary>
        /// 推进回弹动画。由 <see cref="Update"/> 每帧调用；公开是为了让 EditMode 测试
        /// 在不进 Play Mode 的情况下驱动同一条代码路径。
        /// </summary>
        public void AdvanceSnap(float unscaledDelta)
        {
            if (!snapping || !track) return;

            snapElapsed += Mathf.Max(0f, unscaledDelta);
            float t = snapDuration > 0f
                ? Mathf.Clamp01(snapElapsed / snapDuration)
                : 1f;
            // 缓出三次：起步快、收尾稳，且端点绝对精确。
            float eased = 1f - Mathf.Pow(1f - t, 3f);
            track.anchoredPosition = new Vector2(Mathf.Lerp(snapFromX, snapToX, eased), baseY);
            ApplyTransitionVisuals();

            if (t < 1f) return;

            // 收尾必须精确落在页边界，零残差。
            snapping = false;
            track.anchoredPosition = new Vector2(snapToX, baseY);
            int target = snapTargetPage;
            snapTargetPage = -1;
            bool changed = target != CurrentPage;
            CurrentPage = target;
            ApplyTransitionVisuals();
            if (changed) PageChanged?.Invoke(target);
        }

        public void SetPageEnabled(int index, bool enabled)
        {
            EnsurePageEnabledArray();
            if (index < 0 || index >= pageEnabled.Length) return;
            pageEnabled[index] = enabled;
            ApplyTransitionVisuals();
        }

        // ------------------------------------------------------------------ 连续淡入淡出

        /// <summary>
        /// 唯一写入页面可见性的方法。progress 完全由 <see cref="track"/> 的实时位置推导：
        /// 出页 alpha = 1 - eased(progress)，入页 alpha = eased(progress)（有 0.35 下限）。
        /// 两者互补，因此不存在「视口里什么都没有」的瞬间。
        ///
        /// 例外说明：这里的 alpha 是**状态**而不是动画，必须逐帧直接写 CanvasGroup.alpha，
        /// 不能交给 IUiTween —— 否则拖拽期间会与一次性补间互相打架。
        /// </summary>
        public void ApplyTransitionVisuals()
        {
            // 组件已被销毁/拆场时什么都不做（LateUpdate 与外部调用都可能在拆卸期间进来）。
            if (!this) return;
            EnsureBindings();
            if (pages == null || pages.Length == 0) return;

            float width = PageWidth;
            float trackX = track ? track.anchoredPosition.x : Boundary(CurrentPage);            float signed = width > 1f ? -trackX / width - CurrentPage : 0f;

            int from = CurrentPage;
            int to = CurrentPage;
            float t = 0f;
            if (signed > 0f)
            {
                to = Mathf.Min(MaxPages - 1, CurrentPage + 1);
                t = Mathf.Clamp01(signed);
            }
            else if (signed < 0f)
            {
                to = Mathf.Max(0, CurrentPage - 1);
                t = Mathf.Clamp01(-signed);
            }

            float eased = Mathf.SmoothStep(0f, 1f, t);
            EnsurePageEnabledArray();

            // 任何将要可见的页都必须先处于激活状态，否则 alpha 写了也画不出来。
            if (t > 0f) EnsurePagesActiveForTransition(from, to);

            // 出页在手势/回弹进行中必须保持可接收射线的「屏障」，理由见下面的注释。
            bool inFlight = dragPointer.HasValue || snapping;

            for (int i = 0; i < pages.Length; i++)
            {
                var binding = pages[i];
                // 场景重载/测试拆卸时引用可能已被销毁；这里静默跳过，避免在拆场期间抛异常。
                if (!binding.group) continue;

                float alpha;
                if (binding.page == from) alpha = 1f - eased;
                else if (binding.page == to && to != from) alpha = Mathf.Max(eased, Tuning.IncomingAlphaFloor * t);
                else alpha = 0f;

                if (!Mathf.Approximately(binding.group.alpha, alpha)) binding.group.alpha = alpha;

                // 交互与可见性用同一个 progress 值，避免「看不见的页吃点击」或「看得见却点不动」。
                // 出页（from）在**手势进行中**必须保持可接收射线：子级 ScrollRect 一旦在
                // pointer-down 后遇到 blocksRaycasts=false，就会永久丢失这一串拖拽事件，
                // pager 再也收不到 EndDrag —— 那正是「滑一次就死」的根因。
                // 手势结束后（拖拽/回弹都不在进行）才让出页按 alpha 退出射线。
                int page = binding.page;
                bool enabled = page >= 0 && page < pageEnabled.Length && pageEnabled[page];
                bool barrier = inFlight && page == from;
                bool interactive = enabled && (barrier || alpha >= Tuning.InteractiveAlpha);
                bool alphaChanged = !Mathf.Approximately(binding.group.alpha, alpha);
                bool interactiveChanged = binding.group.interactable != interactive;
                bool blocksChanged = binding.group.blocksRaycasts != interactive;
                if (alphaChanged) binding.group.alpha = alpha;
                if (interactiveChanged) binding.group.interactable = interactive;
                if (blocksChanged) binding.group.blocksRaycasts = interactive;

                // 只在任一可见性值真的变化时才打，避免 LateUpdate 每帧刷屏。
                if (alphaChanged || interactiveChanged || blocksChanged)
                    LogVisualChange(page, binding.group, from, to, t, inFlight, barrier);
            }

            RefreshDots();
        }

        /// <summary>可见性值变化时的诊断。`blocksRaycasts=false` 是"后续 pointer 进不来"的头号嫌疑。</summary>
        private void LogVisualChange(int page, CanvasGroup group, int from, int to, float t, bool inFlight, bool barrier)
        {
            if (!logGestures || !group) return;
            bool blocks = group.blocksRaycasts;
            var key = page;
            bool changed = !loggedVisuals.TryGetValue(key, out var last) ||
                           !Mathf.Approximately(last.alpha, group.alpha) ||
                           last.interactable != group.interactable ||
                           last.blocks != blocks;
            if (!changed) return;
            loggedVisuals[key] = (group.alpha, group.interactable, blocks);

            string tag = !blocks ? "  <== blocksRaycasts=FALSE（该页不再接收射线）"
                : barrier ? "  (barrier=出页保持射线)"
                : string.Empty;
            LogGesture($"ApplyTransitionVisuals page={page} alpha={group.alpha:F2} interactable={group.interactable} " +
                       $"blocksRaycasts={blocks} from={from} to={to} t={t:F2} inFlight={inFlight}{tag}");
        }

        /// <summary>即将可见的页必须先激活再移动，否则移动过程里画的是未激活节点。</summary>
        private void EnsurePagesActiveForTransition(int from, int to)
        {
            ActivatePage(from);
            ActivatePage(to);
        }

        private void ActivatePage(int page)
        {
            var binding = FindBinding(page);
            if (!binding.HasValue) return;
            var target = binding.Value;
            if (!target.group) return;
            var root = target.root ? (Component)target.root : target.group;
            if (root && !root.gameObject.activeSelf) root.gameObject.SetActive(true);
        }

        // ------------------------------------------------------------------ 手势

        /// <summary>水平手势判据：位移够大，且横向明显压过纵向。</summary>
        public bool IsHorizontalGesture(Vector2 delta)
        {
            float scale = CanvasScale;
            return IsHorizontal(Mathf.Abs(delta.x) / scale, Mathf.Abs(delta.y) / scale);
        }

        /// <summary>
        /// 每一次按下都无条件重置手势：上一次的抬起可能落在矩形外或被子级 ScrollRect 吃掉，
        /// 只靠 IEndDrag 清理会让 pager 永久失效。这里只停手势，不挪轨道，
        /// 因此抓住正在回弹的轨道时会从当前位置继续，不会跳。
        /// </summary>
        public void OnPointerDown(PointerEventData eventData)
        {
            LogGesture($"OnPointerDown pointerId={eventData.pointerId} button={eventData.button} " +
                       $"现有dragPointer={DragPointerText} CurrentPage={CurrentPage} trackX={TrackXText} " +
                       $"snapping={snapping} {BindingSummary()}");
            dragEventData = eventData;
            StopPointerGesture();
            ReleaseVerticalScrollers(CurrentPage, null);
        }

        /// <summary>抬起是 IEndDrag 之外的第二条收尾路径，保证任何按下都能闭合。</summary>
        public void OnPointerUp(PointerEventData eventData)
        {
            LogGesture($"OnPointerUp pointerId={eventData.pointerId} 现有dragPointer={DragPointerText} " +
                       $"dragDelta={dragDelta:F1} CurrentPage={CurrentPage} trackX={TrackXText}");
            dragEventData = eventData;

            if (dragPointer == null)
            {
                // 回弹途中被点一下：没有接续拖拽，就把轨道落回最近的页边界。
                if (!snapping && track && Mathf.Abs(track.anchoredPosition.x - Boundary(CurrentPage)) > .01f)
                {
                    var snapTarget = TargetPage(0f) ?? CurrentPage;
                    LogGesture($"OnPointerUp 无手势且未在回弹：轨道偏离边界，触发 GoTo({snapTarget})");
                    GoTo(snapTarget, true);
                }
                else
                {
                    LogGesture("OnPointerUp 无手势：不触发 GoTo（已在边界或正在回弹）");
                }
                return;
            }

            if (dragPointer != eventData.pointerId)
            {
                LogGesture($"OnPointerUp 指针不匹配（dragPointer={DragPointerText} up={eventData.pointerId}），忽略");
                return;
            }
            LogGesture("OnPointerUp 指针匹配 → FinishDrag()");
            FinishDrag();
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (!enabled)
            {
                LogGesture($"OnBeginDrag 被拒绝：组件 enabled=false（pointerId={eventData.pointerId}）");
                return;
            }
            if (eventData.button != PointerEventData.InputButton.Left)
            {
                LogGesture($"OnBeginDrag 被拒绝：不是左键（button={eventData.button} pointerId={eventData.pointerId}）");
                return;
            }
            // 同一指针重复 BeginDrag 才是真正的重复事件；别的指针说明旧手势已失效，先收尾。
            if (dragPointer != null)
            {
                if (dragPointer == eventData.pointerId)
                {
                    LogGesture($"OnBeginDrag 被拒绝：同一 pointer {eventData.pointerId} 已存在，忽略（这是「第二次拖不动」的头号原因）");
                    return;
                }
                LogGesture($"OnBeginDrag 发现旧 pointer {DragPointerText} 残留（新 pointer={eventData.pointerId}）→ StopPointerGesture()");
                StopPointerGesture();
            }

            // 打断回弹：从当前插值位置接着拖，这是「不粘手」的关键。
            snapping = false;
            snapTargetPage = -1;

            dragPointer = eventData.pointerId;
            dragEventData = eventData;
            // 新手势从零开始计时：上一次手势的静默累计绝不能算到这一次头上。
            staleGestureSeconds = 0f;
            dragAxis = AxisNone;
            axisRelocked = false;
            dragDelta = 0f;
            loggedAxis = AxisNone;
            dragStartX = eventData.position.x;
            dragStartTime = Time.unscaledTime;
            if (track)
            {
                baseY = track.anchoredPosition.y;
                dragBaseX = track.anchoredPosition.x;
                var activeTween = Tween;
                if (activeTween != null) activeTween.KillAll(track);
            }
            else
            {
                dragBaseX = Boundary(CurrentPage);
            }

            LogGesture($"OnBeginDrag 接受 pointerId={eventData.pointerId} CurrentPage={CurrentPage} " +
                       $"trackX={TrackXText} dragBaseX={dragBaseX:F1} startX={dragStartX:F1} " +
                       $"{BindingSummary()}");
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (dragPointer != eventData.pointerId) return;
            // 有拖拽事件就说明手势活着：任何一次真实拖动都重置安全网计数，避免误判收尾。
            staleGestureSeconds = 0f;
            float scale = CanvasScale;
            float dx = (eventData.position.x - dragStartX) / scale;
            float dy = (eventData.position.y - eventData.pressPosition.y) / scale;

            if (dragAxis == AxisNone)
            {
                dragAxis = ResolveAxis(dx, dy);
                if (dragAxis == AxisNone) return;
                if (dragAxis == AxisHorizontal)
                    ReleaseVerticalScrollers(CurrentPage, NeighborToward(dx));
            }
            else if (!axisRelocked && Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) >= Tuning.RelockDistance)
            {
                // 只重估一次：斜向起手锁错轴时给一次纠正机会，之后不再来回翻。
                axisRelocked = true;
                int again = ResolveAxis(dx, dy);
                if (again != dragAxis)
                {
                    dragAxis = again;
                    if (again != AxisHorizontal)
                    {
                        // 交还给纵向滚动：停手势并把轨道放回整页，不留半格。
                        LogGesture($"OnDrag 轴向重估为纵向（dx={dx:F1} dy={dy:F1}）→ StopPointerGesture 交还 ScrollRect");
                        StopPointerGesture();
                        loggedAxis = AxisNone;
                        if (track) track.anchoredPosition = new Vector2(Boundary(CurrentPage), baseY);
                        ApplyTransitionVisuals();
                        return;
                    }
                }
            }

            // 只在「轴向判定」或「首次进入横向」这类状态变化时打，绝不每帧打。
            if (loggedAxis != dragAxis)
            {
                loggedAxis = dragAxis;
                LogGesture($"OnDrag 轴向变化 axis={AxisName(dragAxis)} dx={dx:F1} dy={dy:F1} " +
                           $"IsDragging={IsDragging} dragDelta={dragDelta:F1} CurrentPage={CurrentPage}");
            }

            if (dragAxis != AxisHorizontal) return;

            float rawX = dragBaseX + dx;
            dragDelta = rawX - Boundary(CurrentPage);
            if (track) track.anchoredPosition = new Vector2(Rubber(rawX), baseY);
            ApplyTransitionVisuals();
        }

        private static string AxisName(int axis) =>
            axis == AxisHorizontal ? "Horizontal" : axis == AxisVertical ? "Vertical" : "None";

        public void OnEndDrag(PointerEventData eventData)
        {
            LogGesture($"OnEndDrag pointerId={eventData.pointerId} 现有dragPointer={DragPointerText} " +
                       $"axis={AxisName(dragAxis)} dragDelta={dragDelta:F1} CurrentPage={CurrentPage} trackX={TrackXText}");
            dragEventData = eventData;
            if (dragPointer == eventData.pointerId)
            {
                FinishDrag();
                return;
            }

            // 结束事件来自别的指针：不能替本手势翻页，但旧手势的指针显然已经不在了，
            // 必须清掉，否则下一次 OnBeginDrag 会被它挡住。
            if (dragPointer != null)
            {
                LogGesture($"OnEndDrag 指针不匹配（dragPointer={DragPointerText} end={eventData.pointerId}）→ StopPointerGesture()");
                StopPointerGesture();
            }
            else
            {
                LogGesture("OnEndDrag 时已无手势，忽略");
            }
        }

        /// <summary>收尾：提交翻页或弹回当前页。两者都走缓出回弹，绝不留半格偏移。</summary>
        private void FinishDrag()
        {
            int axis = dragAxis;
            int? target = axis == AxisHorizontal ? TargetPage(dragDelta) : null;

            // 复述一遍判定依据，但**不参与任何计算**：仅用于让日志能回答「走的哪条分支」。
            if (logGestures)
            {
                float width = PageWidth;
                float seconds = Mathf.Max(0.001f, Time.unscaledTime - dragStartTime);
                float velocity = dragDelta * CanvasScale / (seconds * 1000f);
                bool distHit = Mathf.Abs(dragDelta) > width * Tuning.CommitFraction;
                bool flickHit = Mathf.Abs(velocity) > Tuning.FlickVelocity;
                string branch = !distHit && !flickHit ? "都不到→弹回"
                    : distHit && flickHit ? "距离+甩动都命中"
                    : distHit ? "距离 > 0.25 页" : "甩动";
                LogGesture($"FinishDrag axis={AxisName(axis)} dragDelta={dragDelta:F1} width={width:F1} " +
                           $"velocity={velocity:F3}px/ms 距离阈值={width * Tuning.CommitFraction:F1} 甩动阈值={Tuning.FlickVelocity} " +
                           $"branch={branch} target={(target.HasValue ? target.Value.ToString() : "null(弹回)")} " +
                           $"CurrentPage={CurrentPage} → GoTo({target ?? CurrentPage})");
            }

            dragPointer = null;
            dragAxis = AxisNone;
            axisRelocked = false;
            loggedAxis = AxisNone;
            GoTo(target ?? CurrentPage, true);
        }

        /// <summary>按位移或速度预测落点页；两者是「或」关系，短促甩动也能翻页。</summary>
        private int? TargetPage(float dx)
        {
            float width = PageWidth;
            float seconds = Mathf.Max(0.001f, Time.unscaledTime - dragStartTime);
            float velocity = dx * CanvasScale / (seconds * 1000f);
            bool farLeft = dx < -width * Tuning.CommitFraction;
            bool farRight = dx > width * Tuning.CommitFraction;
            bool flickLeft = velocity < -Tuning.FlickVelocity;
            bool flickRight = velocity > Tuning.FlickVelocity;

            if (farLeft || flickLeft) return CurrentPage + 1;
            if (farRight || flickRight) return CurrentPage - 1;
            return null;
        }

        /// <summary>拖拽过程中（速度尚未可信）按位移方向判断相邻页，用于停滚动。</summary>
        private int? NeighborToward(float dx)
        {
            if (dx < 0f && CurrentPage + 1 < MaxPages) return CurrentPage + 1;
            if (dx > 0f && CurrentPage > 0) return CurrentPage - 1;
            return null;
        }

        /// <summary>
        /// 放弃当前手势并立即回到整页。失焦 / 切后台 / 被外部打断都应走这条路径，
        /// 保证不会留下半格偏移或挂死的手势状态。
        /// </summary>
        public void CancelGesture([CallerMemberName] string caller = "")
        {
            LogGesture($"CancelGesture 来源={caller} CurrentPage={CurrentPage} trackX={TrackXText} " +
                       $"dragPointer={DragPointerText} snapping={snapping}");
            ResetGesture();
            if (!track) return;
            var activeTween = Tween;
            if (activeTween != null) activeTween.KillAll(track);
            track.anchoredPosition = new Vector2(Boundary(CurrentPage), baseY);
            ApplyTransitionVisuals();
        }

        /// <summary>只清指针状态，不动轨道。用于 pointer-down 与轴纠正，避免打断回弹时跳位。</summary>
        private void StopPointerGesture([CallerMemberName] string caller = "")
        {
            if (dragPointer != null)
                LogGesture($"清空 dragPointer={DragPointerText}（来源 {caller}）");
            dragPointer = null;
            dragAxis = AxisNone;
            dragDelta = 0f;
            axisRelocked = false;
            loggedAxis = AxisNone;
        }

        private void ResetGesture()
        {
            StopPointerGesture();
            snapping = false;
            snapTargetPage = -1;
        }

        private static bool IsHorizontal(float x, float y) =>
            x > Tuning.HorizontalDrag && x > y * Tuning.AxisRatio;

        private int ResolveAxis(float dx, float dy)
        {
            float x = Mathf.Abs(dx);
            float y = Mathf.Abs(dy);
            if (IsHorizontal(x, y)) return AxisHorizontal;
            return y > Tuning.VerticalDrag ? AxisVertical : AxisNone;
        }

        private float Boundary(int page) => -Mathf.Clamp(page, 0, MaxPages - 1) * PageWidth;

        /// <summary>
        /// 越界橡皮筋：超出首/末页后阻力逐渐增大（越拉越硬），而不是撞上硬墙。
        /// 页内位移原样返回，保证页内跟手。
        /// </summary>
        private float Rubber(float rawX)
        {
            float width = PageWidth;
            float min = Boundary(MaxPages - 1);
            float max = 0f;
            if (rawX > max) return max + Resist(rawX - max, width);
            if (rawX < min) return min - Resist(min - rawX, width);
            return rawX;
        }

        private static float Resist(float overpull, float width)
        {
            float normalized = width > 1f ? Mathf.Clamp01(overpull / width) : 1f;
            float progressive = 1f - Tuning.EdgeSoftening * normalized;
            return overpull * Tuning.EdgeFactor * Mathf.Max(0f, progressive);
        }

        /// <summary>停掉与本次手势有关的页的纵向滚动：离开页与落点页各一次。</summary>
        private void ReleaseVerticalScrollers(int from, int? to)
        {
            StopVerticalScroll(from);
            if (to.HasValue) StopVerticalScroll(to.Value);
        }

        private void StopVerticalScroll(int page)
        {
            var binding = FindBinding(page);
            if (binding is not { } target || !target.scroll) return;
            target.scroll.StopMovement();
        }

        // ------------------------------------------------------------------ 圆点

        /// <summary>
        /// 圆点兜底接线。场景里的 onClick 持久监听器是**权威**：只有当某个圆点按钮
        /// 还没有任何持久监听器时才补一条代码监听器，避免同一个点击被触发两次。
        /// `page` 由 <see cref="DotBinding.page"/> 显式给出，绝不读列表位置或层级顺序。
        /// </summary>
        private void WireDotButtons()
        {
            if (dotButtonsWired) return;
            dotButtonsWired = true;
            if (dotButtons == null) return;

            for (int i = 0; i < dotButtons.Length; i++)
            {
                var entry = dotButtons[i];
                if (!entry.button)
                {
                    if (warnedDots.Add(entry.page))
                        Debug.LogWarning($"[PagePager] 圆点兜底接线里页 {entry.page} 的按钮为空，已跳过。");
                    continue;
                }

                if (HasPersistentListener(entry.button))
                {
                    // 场景已接线：保持 Inspector 权威，不重复订阅。
                    continue;
                }

                int page = entry.page;
                entry.button.onClick.AddListener(() => JumpTo(page));
            }
        }

        /// <summary>按钮是否已经有场景/预制体持久监听器（有则说明人工接线已完成）。</summary>
        private static bool HasPersistentListener(Button button)
        {
            int persistent = button.onClick.GetPersistentEventCount();
            return persistent > 0;
        }

        /// <summary>圆点只做高亮：点击由场景里的 onClick 持久监听器直接调 CmdGoToPage。</summary>
        private void RefreshDots()
        {
            if (dots == null || dotPageShown == CurrentPage) return;
            dotPageShown = CurrentPage;
            for (int i = 0; i < dots.Count; i++)
            {
                if (!dots[i]) continue;
                int page = ResolveDotPage(i);
                bool active = page == CurrentPage;
                dots[i].color = active ? DotActive : DotIdle;
                if (dots[i].transform is RectTransform rect)
                    rect.sizeDelta = new Vector2(active ? Tuning.DotActiveExtent : Tuning.DotExtent, Tuning.DotExtent);
            }
        }

        /// <summary>
        /// 圆点 i → 页号。优先读显式的 <see cref="dotPages"/>；未配置时退化为顺序一致，
        /// 而且只影响高亮外观，不影响任何点击行为（点击走场景持久监听器）。
        /// </summary>
        private int ResolveDotPage(int dotIndex)
        {
            if (dotPages == null || dotPages.Length == 0) return dotIndex;
            if (dotIndex >= dotPages.Length) return dotIndex;
            if (!dotsWarned && dotPages.Length != dots.Count)
            {
                dotsWarned = true;
                Debug.LogWarning($"[PagePager] dotPages({dotPages.Length}) 与 dots({dots.Count}) 数量不一致，多出的圆点按顺序高亮。");
            }
            return dotPages[dotIndex];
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
