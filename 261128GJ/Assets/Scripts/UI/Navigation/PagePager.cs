using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using ExpeditionAnew.Data;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 三页横向翻页：轨道位移 + 圆点 + 由轨道位置驱动的连续淡入淡出。
    ///
    /// 本类是页面可见性的**唯一写入方**：alpha / interactable / blocksRaycasts 全部由
    /// <see cref="ApplyTransitionVisuals"/> 依据轨道实时位置计算，因此视口里任何时刻都有内容，
    /// 不会出现「轨道已停、淡入还没开始」的空帧。
    ///
    /// 手势入口是**每帧轮询**（<see cref="PollPointer"/>），不依赖任何 uGUI 指针事件：
    /// `Game UI/Pages` 上没有任何 Graphic，空白区域的射线根本到不了这里，靠
    /// `IBeginDragHandler` 起手会让「大部分屏幕滑不动」。因此指针按下/位移/抬起一律从
    /// Input System 设备状态读，四阶段状态机 Idle → Pending → Locked → Commit/Cancel。
    ///
    /// 仍然**保留** <see cref="IBeginDragHandler"/> 等接口实现，但只作为兼容通道转发位置，
    /// 且承担一个不可省的副作用：uGUI 的 `ProcessDrag` 只有在 `pointerDrag != null` 时才会
    /// 把 `eligibleForClick` 置否并把 `pointerPress` 清空，也就是「接管后按钮不再收到 onClick」。
    /// 一旦去掉这些接口，命中链上就找不到 `IDragHandler`，拖拽结束会额外触发一次按钮点击。
    ///
    /// 手势状态机必须自愈：现实的指针抬起不一定回到本对象（在矩形外松开、失焦、
    /// 子级 ScrollRect 抢走拖拽）。轮询的边沿检测本身就是自愈路径，另外
    /// 抬起 / 失焦 / 禁用都会收尾，任何残留手势都不会把 pager 永久锁死。
    ///
    /// 轴分流在**锁定之后**做，不在命中时一刀切：页根本身就是纵向 ScrollRect（P2/P3），
    /// 「命中 ScrollRect 就让路」会让那两页永远翻不动。横向归 pager、纵向归 ScrollRect，
    /// 见 <see cref="DecideGesture"/>。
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
            /// <summary>
            /// 横向手势的最小位移（画布像素）。旧值 12f。也是**任何**手势越过 Pending 的起点阈值：
            /// 低于它一律视为「还没开始」，不判轴、不扣轨道。
            /// </summary>
            public const float HorizontalDrag = 8f;

            /// <summary>横向位移须超过纵向位移的倍数才算横向。旧值 1.4f。</summary>
            public const float AxisRatio = 1.25f;

            /// <summary>
            /// 旧「垂直拖拽最小位移」。轴判定已改为纯轴比（<see cref="LockAxis"/>），
            /// 竖直不再需要独立阈值，保留常量只为对齐视觉稿里的 8px 起手值。
            /// </summary>
            public const float VerticalDrag = HorizontalDrag;

            /// <summary>
            /// 判定轴向的**最小位移**（画布像素）。必须明显大于起手阈值：真实的纵向滑动
            /// 在刚越过 8px 时横向抖动经常还占优，用 8px 就锁定会把「竖着滑」判成横向，
            /// 于是 pager 抢走手势、停掉 ScrollRect 的惯性、把轨道横移 —— 用户看到的就是
            /// 「P2 上下滑动被莫名阻断」。多等 4px 让方向读准，代价是翻页晚起手一帧。
            /// </summary>
            public const float AxisLockDistance = 12f;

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

            /// <summary>
            /// 首/末页允许的最大越界位移，以「页宽的比例」表示。
            /// 0 = 完全不允许越界（首尾页拖不动，绝不露出页外背景）；默认 0。
            /// 若想要一点手感，可设 0.05 这类小值，但请勿再回到 0.3。
            /// </summary>
            public const float MaxEdgeOverpull = 0f;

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

        /// <summary>起手点归属：只回答「这里有什么控件」，不决定这次手势归谁。</summary>
        public enum GestureOwner
        {
            /// <summary>空手：命中链上没有任何 ScrollRect / Selectable（只有裸 Graphic 或什么都没有）。</summary>
            None = 0,

            /// <summary>起手压在 ScrollRect（或其子级）上，纵向滚动应该由它处理。</summary>
            Scroll = 1,

            /// <summary>起手压在 Selectable（Button / Slider / Toggle ...）上。</summary>
            Control = 2,

            /// <summary>
            /// 起手压在一个**还能横向滚**的 ScrollRect（或其子级）上：嵌套的横向 pager / 卡片条，
            /// 横向手势必须先交给它，外层 <see cref="PagePager"/> 让路。
            /// </summary>
            HorizontalScroll = 3
        }

        /// <summary>锁定后的轴向。None 表示还没越过轴比门槛，仍应留在 Pending。</summary>
        public enum GestureAxis
        {
            None = 0,
            Horizontal = 1,
            Vertical = 2
        }

        /// <summary>一次手势的最终归属：翻页、让给滚动，还是谁都不要。</summary>
        public enum GestureDecision
        {
            None = 0,
            Pager = 1,
            Scroll = 2
        }

        /// <summary>
        /// 四阶段状态机。`Locked*` 之后再不可回退，只有 Commit / Cancel。
        /// 公开是为了让测试断言「这次按下到底有没有被接管」—— Pending 与 Locked 都算
        /// <see cref="IsDragging"/>，只有阶段能区分。
        /// </summary>
        public enum GesturePhase
        {
            Idle = 0,
            Pending = 1,
            LockedHorizontal = 2,
            LockedVertical = 3
        }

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

        /// <summary>
        /// 圆点按钮的只读视图（按 <see cref="dots"/> 顺序）。场景里所有 onClick 持久监听器都是空的，
        /// 因此由组合根用这份引用把圆点接到命令面；本类自己的圆点逻辑（高亮/尺寸）完全不动。
        /// </summary>
        public IReadOnlyList<Button> DotButtons
        {
            get
            {
                if (dots == null || dots.Count == 0) return Array.Empty<Button>();
                var buttons = new List<Button>(dots.Count);
                for (int i = 0; i < dots.Count; i++)
                {
                    var dot = dots[i];
                    buttons.Add(dot ? dot.GetComponent<Button>() : null);
                }
                return buttons;
            }
        }

        [Header("尺寸")]
        [SerializeField] private float pageWidth;
        [SerializeField] private MonoBehaviour tweenProvider;

        [Header("旧版索引接线（迁移用，场景改为 pages 后删除）")]
        [SerializeField] private CanvasGroup[] pageGroups = new CanvasGroup[MaxPages];
        [SerializeField] private ScrollRect[] verticalScrolls = Array.Empty<ScrollRect>();

        private Canvas canvas;
        private bool migrationDone;
        private bool dotsWarned;
        private int dotPageShown = -1;
        private readonly HashSet<int> warnedPages = new();
        private readonly HashSet<int> warnedAlphaPages = new();
        private readonly HashSet<int> warnedScrolls = new();
        private bool[] pageEnabled = Array.Empty<bool>();
        private IUiTween tween;
        private bool tweenResolved;

        private bool snapping;
        private float snapFromX, snapToX, snapElapsed, snapDuration = Tuning.SnapDuration;
        private int snapTargetPage = -1;

        /// <summary>
        /// 回弹的**起始页**。逻辑页在松手那一刻就提交到 <see cref="CurrentPage"/>，但过渡进度
        /// 必须相对起始页测量（轨道此刻还在起始页边界），否则出页/入页的 alpha 会互换。
        /// -1 = 没有回弹。
        /// </summary>
        private int snapFromPage = -1;

        // ---- 轮询手势状态机 ------------------------------------------------
        private GesturePhase phase = GesturePhase.Idle;

        /// <summary>上一帧的「指针是否按下」，轮询边沿检测用；每帧末尾覆写。</summary>
        private bool pointerWasPressed;

        /// <summary>
        /// 已观察到指针按下、但设备采样还没给出位置的那一帧临时置真：真实的按下与位移
        /// 不可能同帧出现在第一次采样里，宁可晚一帧起手，也不能把起点钉在 (0,0)。
        /// </summary>
        private bool pointerPressPendingSample;

        private int activePointerId = -1;
        private Vector2 pointerStartPos;
        private float pointerStartTime;
        private float gestureDelta;
        private float dragBaseX;
        private float baseY;
        private bool axisReevaluated;

        /// <summary>起手点的控件归属，只在 Pending→Locked 那一刻读一次，之后不再重算。</summary>
        private GestureOwner hitOwner = GestureOwner.None;

        /// <summary>命中判定是否已经做过（每次手势只射线一次）。</summary>
        private bool hitResolved;

        /// <summary>本次手势命中的 ScrollRect（可能为 null）：横向接管时只停它的惯性。</summary>
        private ScrollRect hitScroll;

        /// <summary>
        /// 本次按下已经起手过、但被让路 / 被安全网收掉：在真正抬起之前不得重新起手，
        /// 否则会变成「让路→重起→让路」每帧循环（也让 ScrollRect 的拖动被打断）。
        /// </summary>
        private bool suppressRearmWhileHeld;

        /// <summary>复用的 PointerEventData：轮询每次命中判定都需要一份，避免每帧分配。</summary>
        private PointerEventData probeEventData;

        /// <summary>
        /// uGUI 最近一次交给本组件的指针事件数据。只在安全网里当「按下是否还在」的优先信号：
        /// 抬起时模块会清空 <c>pointerPress</c>/<c>pointerDrag</c>，比设备状态更精确。
        /// </summary>
        private PointerEventData guardEventData;

        /// <summary>RaycastAll 复用缓冲，避免每帧分配数组。</summary>
        private readonly List<RaycastResult> probeResults = new();

        /// <summary>手势开着、却确认不到「指针仍按着」的累计时长（秒）。</summary>
        private float staleGestureSeconds;

        private bool staleGuardWarned;
        private bool dotButtonsWired;

        /// <summary>是否已订阅静态 <see cref="SheetBase.AnyOpened"/>，保证 OnEnable/OnDisable 严格配平。</summary>
        private bool sheetEventsBound;

        /// <summary>
        /// UI 级手势门禁（右侧策略侧拉栏等）。由 Bootstrap 通过 <see cref="SetGestureGate"/> 装入；
        /// 直接读实时状态，关闭时自动放行，无需配对复位。
        /// </summary>
        private Func<bool> gate;
        private readonly HashSet<int> warnedDots = new();

        [Header("诊断")]
        [SerializeField] private bool logGestures = true;

        /// <summary>
        /// 上一次诊断里的轴值；只在状态变化时打日志。
        /// </summary>
        private GestureAxis loggedAxis = GestureAxis.None;

        /// <summary>上一次打印的 alpha/blocksRaycasts 快照，用于「值变化才打」。</summary>
        private readonly Dictionary<int, (float alpha, bool interactable, bool blocks)> loggedVisuals = new();

        /// <summary>
        /// 上一次**真正写进** CanvasGroup 的 (alpha, interactable) 快照，按页号索引。
        /// 这是「不重复写 CanvasGroup」的硬保证：三元组没变就一个属性都不碰，
        /// 避免拖拽期间反复重置 uGUI 的 hover/press 状态而把 pointerDrag 打断。
        /// </summary>
        private readonly Dictionary<int, (float alpha, bool interactable)> appliedVisuals = new();

        /// <summary>轨道偏离边界是否已打过日志（锁存，避免每帧刷屏）。</summary>
        private bool boundaryDeviationLogged;

        public int CurrentPage { get; private set; }

        /// <summary>「逻辑页已提交」通知：只服务玩法/刷新，绝不负责打开可见性。</summary>
        public event Action<int> PageChanged;

        /// <summary>是否正有一个指针在驱动本 pager（诊断用；正常释放后必须为 false）。</summary>
        public bool IsDragging => phase != GesturePhase.Idle;

        /// <summary>当前手势阶段（诊断/测试用；Pending 与 Locked 都算 IsDragging）。</summary>
        public GesturePhase Phase => phase;

        /// <summary>
        /// 手势是否被屏蔽。两个来源，任一为真即屏蔽：
        /// <list type="number">
        /// <item><see cref="SheetBase.OpenCount"/> —— 任一弹层打开。零接线，新增弹层自动生效。</item>
        /// <item><see cref="SetGestureGate"/> / <see cref="SetPageGestureGate"/> 注册的 UI 级门禁
        /// （例如右侧策略侧拉栏展开时屏蔽 P1 的翻页）。页作用域门禁只在
        /// <see cref="CurrentPage"/> 匹配时生效，绝不跨页 latch。</item>
        /// </list>
        /// 不存在第二套并行计数（旧 `blockingSheets` / `blockCount` 已删除）。
        /// </summary>
        public bool IsGestureBlocked => SheetBase.OpenCount > 0 || IsGestureGateOpen;

        /// <summary>
        /// UI 级门禁当前是否生效（诊断/测试用）。委托异常按「不屏蔽」处理：
        /// 宁可漏挡一次，也不能让一个每帧都抛的判定把翻页永久锁死。
        /// </summary>
        public bool IsGestureGateOpen
        {
            get
            {
                if (gate == null) return false;
                try { return gate(); }
                catch { return false; }
            }
        }

        /// <summary>
        /// 注册一条 UI 级手势门禁：委托返回 <c>true</c> 即吞掉横向/纵向手势。
        ///
        /// 与弹层不同，门禁**读实时状态**而不是计数，因此关闭时不需要任何配对复位 ——
        /// 侧拉栏无论是点 handle、拖拽还是外部强制收起，下一次判定都会自动放行，
        /// 不可能因为漏发一次关闭事件把翻页永久锁死。重复注册以最后一次为准。
        /// </summary>
        public void SetGestureGate(Func<bool> blockWhile) => gate = blockWhile;

        /// <summary>解除 UI 级门禁（与 <c>SetGestureGate(null)</c> 等价）。</summary>
        public void ClearGestureGate() => gate = null;

        /// <summary>
        /// 只在**某一页**生效的 UI 级门禁。例：右侧策略侧拉栏属于 P1 的覆盖层，
        /// 玩家在 P1 把它展开后手指继续横滑到 P2/P3，那次开合不得跨页吞掉后续页的翻页手势
        /// （这是「P2/P3 左右滑不动」的根因：门禁只读 IsOpen，没有页作用域，一旦忘了关就永久 latch）。
        ///
        /// <paramref name="page"/> 越界按 <c>MaxPages-1</c> 钳制；<paramref name="blockWhile"/>
        /// 为 null 等价于 <see cref="ClearGestureGate"/>。门禁仍读**实时状态**，不需要配对复位。
        /// </summary>
        public void SetPageGestureGate(int page, Func<bool> blockWhile)
        {
            if (blockWhile == null)
            {
                gate = null;
                return;
            }

            int scope = Mathf.Clamp(page, 0, MaxPages - 1);
            gate = () => CurrentPage == scope && blockWhile();
        }

        /// <summary>
        /// 是否已由 <see cref="StepGesture"/>（测试/外部注入）接管手势入口。一旦置真，
        /// <see cref="Update"/> 不再读真实设备、也不再跑安全网：注入方自己就是唯一驱动者。
        ///
        /// 没有这条闸门时，注入的每个采样都会被同一帧的轮询覆盖（轮询看到真实设备「没按着」
        /// 就会收掉这次手势），表现为「注入的横滑永远停在原页」。真实游戏从不调用
        /// <see cref="StepGesture"/>，因此对玩家路径完全无影响。
        /// </summary>
        private bool externalGestureDrive;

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
                float signed = -track.anchoredPosition.x / width - TransitionAnchor;
                return Mathf.Clamp01(Mathf.Abs(signed));
            }
        }

        /// <summary>
        /// 过渡进度与出/入页必须以**起始页**为原点：逻辑页在松手那一刻就提交给
        /// <see cref="CurrentPage"/>，而轨道还在起始页边界上，用落点页当原点会把 alpha 算反。
        /// 没有回弹时起始页就是当前页，因此稳态路径完全不变。
        /// </summary>
        private int TransitionAnchor =>
            snapping && snapFromPage >= 0 ? snapFromPage : CurrentPage;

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
            GameLog.Ui($"[PagerDBG] {message}");
        }

        /// <summary>`activePointerId` 的展示形式，-1 时明确写 none，避免和 0 号指针混淆。</summary>
        private string DragPointerText => activePointerId >= 0 ? activePointerId.ToString() : "none";

        /// <summary>阶段名的诊断形式。</summary>
        private string PhaseText => phase.ToString();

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
            SubscribeSheetBlocking();
        }

        private void OnDisable()
        {
            ResetGesture();
            UnsubscribeSheetBlocking();
        }

        private void Update()
        {
            if (!isActiveAndEnabled) return;

            // 自愈观测：手势与回弹都不进行时，轨道若还偏离页边界，说明有外部写入（或事件丢失）。
            // 只在「首次发现偏移」时打一次（锁存到回到边界为止），绝不每帧刷屏。
            if (logGestures && track)
            {
                bool idle = !snapping && phase == GesturePhase.Idle;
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

            // 弹层打开期间完全屏蔽手势：不读指针、不开 Pending。
            // 但必须把 pointerWasPressed 钉成 true，维持「按下还没抬起」的错觉 ——
            // 否则解除屏蔽后的第一帧会看到 false→true 的假上升沿，凭空起一次手势。
            // 若屏蔽是「pager 重新启用时弹层早就开着」这类没有事件可收的情况，
            // 这里补一次收尾，保证不会有残留手势/回弹卡在屏蔽态里。
            if (IsGestureBlocked)
            {
                if (phase != GesturePhase.Idle || snapping) CancelGesture();
                pointerWasPressed = true;
                pointerPressPendingSample = false;
                return;
            }

            // 注入方（测试/外部）接管后，本帧不再读真实设备：设备采样是「没按着」，
            // 会把刚注入的手势当成抬起收掉，注入的横滑就永远翻不了页。
            if (externalGestureDrive) return;

            PollPointer(Time.unscaledDeltaTime);
            AdvanceGestureGuard(Time.unscaledDeltaTime);
        }

        // ------------------------------------------------------------------ 手势屏蔽

        /// <summary>
        /// 订阅静态 <see cref="SheetBase.AnyOpened"/>：任一弹层打开的那一帧就立即
        /// <see cref="CancelGesture"/>，不等下一帧 <see cref="Update"/> 轮询才发现。
        ///
        /// 恢复**不需要**事件配平：<see cref="IsGestureBlocked"/> 直接读
        /// <see cref="SheetBase.OpenCount"/>，最后一个弹层关闭的那一刻即为 false，
        /// 不可能残留阻塞计数。<see cref="OnDisable"/> 会解除订阅，
        /// 避免静态事件长期持有已销毁的实例。
        ///
        /// 公开是为了让 EditMode 测试走同一条订阅路径：编辑模式下 `AddComponent` 不会触发
        /// `OnEnable`（与 <see cref="AdvanceSnap"/> / <see cref="StepGesture"/> 同理）。
        /// </summary>
        public void SubscribeSheetBlocking()
        {
            if (sheetEventsBound) return;
            sheetEventsBound = true;
            SheetBase.AnyOpened += OnAnySheetOpened;
        }

        /// <summary>与 <see cref="SubscribeSheetBlocking"/> 严格配平，可重复调用。</summary>
        public void UnsubscribeSheetBlocking()
        {
            if (!sheetEventsBound) return;
            sheetEventsBound = false;
            SheetBase.AnyOpened -= OnAnySheetOpened;
        }

        /// <summary>
        /// 弹层刚打开：中断进行中的拖拽与回弹。`pointerWasPressed` 钉成 true，
        /// 于是解除屏蔽后的第一帧不会看到假上升沿而凭空起一次手势。
        /// </summary>
        private void OnAnySheetOpened()
        {
            if (!this) return;

            pointerWasPressed = true;
            pointerPressPendingSample = false;

            // 无手势也无回弹时无事可做；其余情况一律走既有的 CancelGesture 收尾路径
            // （精确回到 CurrentPage，并 kill 掉轨道上的补间），绝不留半格偏移。
            if (phase == GesturePhase.Idle && !snapping) return;

            LogGesture($"弹层打开 OpenCount={SheetBase.OpenCount} phase={PhaseText} " +
                       $"snapping={snapping} → CancelGesture");
            CancelGesture();
        }

        /// <summary>
        /// 每帧轮询指针，驱动四阶段状态机。**这是手势的唯一入口**：`Pages` 上没有任何
        /// Graphic，uGUI 射线到不了这里，靠事件起手会让大部分屏幕滑不动。
        ///
        /// 公开是为了让 EditMode 测试能注入一次设备采样，走同一条状态机（与
        /// <see cref="AdvanceGestureGuard"/> 同理），不必真的造 Input System 设备。
        /// </summary>
        /// <param name="unscaledDelta">保留参数：安全网已经由 <see cref="AdvanceGestureGuard"/> 驱动。</param>
        public void PollPointer(float unscaledDelta) => StepPointer(ReadPointerSample());

        /// <summary>
        /// 测试/外部驱动的入口：注入一次指针采样。这条路径与真实设备采样完全同源，
        /// 因此 EditMode 不必造 Input System 设备也能驱动整台状态机。
        ///
        /// 一旦走这条路径，<see cref="Update"/> 就停止轮询设备（见
        /// <see cref="externalGestureDrive"/>）：否则同一帧的设备采样会把注入的手势收掉。
        /// </summary>
        public void StepGesture(bool pressed, Vector2 screenPosition, int pointerId = 0)
        {
            externalGestureDrive = true;
            StepPointer(new PointerSample(pressed, true, screenPosition, pointerId));
        }

        /// <summary>
        /// 状态机的单一推进点。`sample` 为 null 表示没有可用指针设备（无设备时保持 Idle）。
        /// </summary>
        private void StepPointer(PointerSample? sample)
        {
            // 弹层屏蔽期间：完全跳过手势处理，只把「按下」状态钉成 true。
            // 注入采样（测试）与真实轮询都从这里走，因此屏蔽对两条路径一致生效。
            // 若这时还有手势或回弹在进行（例如弹层是别的路径打开的），一并收尾到页边界。
            if (IsGestureBlocked)
            {
                if (phase != GesturePhase.Idle || snapping) CancelGesture();
                pointerWasPressed = true;
                pointerPressPendingSample = false;
                return;
            }

            if (!sample.HasValue)
            {
                // 没有可用设备：手势必须收掉，否则一次设备热插拔就能把 pager 锁死。
                if (phase != GesturePhase.Idle) CancelGesture();
                pointerWasPressed = false;
                pointerPressPendingSample = false;
                return;
            }

            var s = sample.Value;
            bool isPressed = s.Pressed;
            bool risingEdge = !pointerWasPressed && isPressed;
            pointerWasPressed = isPressed;

            if (risingEdge)
            {
                // 新的按下：上一次的让路抑制到此为止。
                suppressRearmWhileHeld = false;
                BeginGesture(s);
                pointerPressPendingSample = !s.HasPosition;
                return;
            }

            if (!isPressed)
            {
                pointerPressPendingSample = false;
                suppressRearmWhileHeld = false;
                if (phase == GesturePhase.Idle) return;
                EndGesture();
                return;
            }

            if (phase == GesturePhase.Idle)
            {
                // 已让路或被安全网收掉，但手指还按着：本次按下不再重新起手，
                // 等真正抬起后的下一次按下才重新武装（否则会让路→重起→让路每帧循环，
                // 并反复打断 ScrollRect 正在进行的拖动）。
                suppressRearmWhileHeld = true;
                return;
            }

            if (!s.HasPosition)
            {
                // 采样里还没有位置：保持原起点，等有位置的帧再开始累计，绝不把起点当 (0,0)。
                return;
            }

            if (pointerPressPendingSample)
            {
                // 起手帧缺位置，这一帧才拿到真实坐标：以它为准修正起点。
                pointerPressPendingSample = false;
                pointerStartPos = s.Position;
                pointerStartTime = Time.unscaledTime;
                return;
            }

            AdvanceGesture(s.Position);
        }

        private void BeginGesture(PointerSample sample)
        {
            // 打断回弹：从当前插值位置接着拖，这是「不粘手」的关键。
            snapping = false;
            snapTargetPage = -1;
            snapFromPage = -1;

            phase = GesturePhase.Pending;
            activePointerId = sample.PointerId;
            pointerStartPos = sample.Position;
            pointerStartTime = Time.unscaledTime;
            gestureDelta = 0f;
            axisReevaluated = false;
            hitOwner = GestureOwner.None;
            hitScroll = null;
            hitResolved = false;
            staleGestureSeconds = 0f;
            loggedAxis = GestureAxis.None;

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

            LogGesture($"BeginGesture pointerId={activePointerId} CurrentPage={CurrentPage} " +
                       $"trackX={TrackXText} dragBaseX={dragBaseX:F1} start={pointerStartPos} {BindingSummary()}");
        }

        /// <summary>
        /// 按住期间的每帧推进：Pending 只看位移是否越过起点阈值，越过才判轴；
        /// 判出的轴再交给 <see cref="DecideGesture"/> 决定翻页还是让给 ScrollRect。
        /// 锁定横向后仍允许 24px 内重估一次轴。
        /// </summary>
        private void AdvanceGesture(Vector2 position)
        {
            float scale = CanvasScale;
            // 位移一律按画布像素算：设备采样是屏幕像素，缩放不同的 DPI 下阈值必须等价。
            float dx = (position.x - pointerStartPos.x) / scale;
            float dy = (position.y - pointerStartPos.y) / scale;

            if (phase == GesturePhase.Pending)
            {
                float travel = Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy));
                // 起手阈值只负责「有没有动」；判轴要更大的位移，否则纵向滑动起手的
                // 横向抖动会被判成 Horizontal，进而被 pager 接管、打断 ScrollRect。
                if (travel < Tuning.AxisLockDistance) return;

                var axis = LockAxis(dx, dy);
                if (axis == null)
                {
                    // 轴比还不够明确：留在 Pending，绝不先扣住轨道。
                    return;
                }

                // 命中判定每次手势只做一次：结果缓存在 hitOwner/hitScroll 上，
                // 「点击还是拖动」这类的后续判定复用同一份快照，不再重复射线。
                if (!hitResolved)
                {
                    hitOwner = ResolveHitOwner(out hitScroll);
                    hitResolved = true;
                }

                // 点击 vs 拖动：起手压在 Selectable 上、位移还没到 uGUI 的拖拽阈值时，
                // 这次按下应当按点击走（不接管）；越过阈值才抢过来翻页。
                if (ControlTakesClick(hitOwner, travel, DragThreshold)) return;

                var decision = DecideGesture(axis.Value, hitOwner);
                if (decision != GestureDecision.Pager)
                {
                    // 让路必须是**零侵入**：不停惯性、不清选中态、不动轨道、不写 CanvasGroup。
                    // 只把自己退回 Idle 并抑制本次按下的重新起手，剩下的全交给 ScrollRect。
                    if (decision == GestureDecision.Scroll)
                        LogGesture($"HandOffToScroll axis={axis} owner={hitOwner} " +
                                   $"scroll={(hitScroll ? hitScroll.name : "null")} " +
                                   $"dx={dx:F1} dy={dy:F1} CurrentPage={CurrentPage}");
                    else
                        LogGesture($"Pending→让路 axis={axis} owner={hitOwner} decision={decision} " +
                                   $"dx={dx:F1} dy={dy:F1}");
                    HandOff();
                    return;
                }

                LockGesture(axis.Value, dx, dy);
                return;
            }

            if (phase == GesturePhase.LockedHorizontal)
            {
                float travel = Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy));
                if (!axisReevaluated && travel >= Tuning.RelockDistance)
                {
                    // 只重估一次：斜向起手锁错轴时给一次纠正机会，之后不再来回翻。
                    axisReevaluated = true;
                    if (ReevaluateAxis(GestureAxis.Horizontal, dx, dy) == GestureAxis.Vertical)
                    {
                        // 斜滑锁错了轴：必须先把自己挪过的轨道还原，否则会留下半格偏移，
                        // 再零侵入地交还给 ScrollRect。
                        LogGesture($"轴向重估为纵向（dx={dx:F1} dy={dy:F1}）→ HandOffToScroll");
                        if (track) track.anchoredPosition = new Vector2(Boundary(CurrentPage), baseY);
                        ApplyTransitionVisuals();
                        HandOff();
                        return;
                    }
                }

                if (loggedAxis != GestureAxis.Horizontal)
                {
                    loggedAxis = GestureAxis.Horizontal;
                    LogGesture($"轴向变化 axis=Horizontal dx={dx:F1} dy={dy:F1} " +
                               $"CurrentPage={CurrentPage} owner={hitOwner}");
                }

                TrackHorizontal(dx);
                return;
            }

            // LockedVertical：只识别不消费，等松手统一收尾。
        }

        /// <summary>
        /// 零侵入让路：把 pager 退回 Idle 并抑制本次按下的重新起手，
        /// **不碰** ScrollRect（不停惯性、不改 enabled/horizontal/vertical/content）、
        /// **不碰** EventSystem、**不碰** track、**不写** 任何 CanvasGroup。
        /// 竖直滚动完全归页自己的 ScrollRect；pager 只是不再参与这次按下。
        /// </summary>
        private void HandOff()
        {
            // 手指仍按着，所以必须抑制重起手，否则下一帧轮询又会把它当成新按下（每帧循环），
            // 并且每次都打断 ScrollRect 正在进行的拖动。真正的抬起会清掉这个标志。
            if (pointerWasPressed) suppressRearmWhileHeld = true;
            phase = GesturePhase.Idle;
            activePointerId = -1;
            gestureDelta = 0f;
            axisReevaluated = false;
            loggedAxis = GestureAxis.None;
            hitOwner = GestureOwner.None;
            hitScroll = null;
            hitResolved = false;
            staleGestureSeconds = 0f;
        }

        /// <summary>
        /// 接管：从这一刻开始位移归 pager。命中判定已经在 Pending 分支里做过一次
        /// （<c>hitOwner</c>/<c>hitScroll</c> 是那份快照），这里绝不再射线一次。
        /// </summary>
        private void LockGesture(GestureAxis axis, float dx, float dy)
        {
            LogGesture($"LockGesture axis={axis} owner={hitOwner} " +
                       $"dx={dx:F1} dy={dy:F1} CurrentPage={CurrentPage}");

            if (axis == GestureAxis.Horizontal)
            {
                phase = GesturePhase.LockedHorizontal;
                // 横向接管时停掉命中 ScrollRect 的惯性，避免「翻页的同时内容还在飘」。
                // **不改 ScrollRect.enabled**：纵向 ScrollRect（m_Horizontal=0）在
                // SetContentAnchoredPosition 里会把 position.x 还原成当前值，横向位移本来就
                // 不消费；临时禁用它反而会打断正在进行的纵向拖动，并在恢复那一帧留下速度残留。
                if (hitScroll) hitScroll.StopMovement();
                ReleaseVerticalScrollers(CurrentPage, NeighborToward(dx));
                // 接管后按钮不能再收到 onClick：选中态清掉，按下高亮不会留到翻页结束。
                SetSelectedGameObjectNull();
                TrackHorizontal(dx);
            }
            else
            {
                // 纵向目前规则表一律不归 pager（见 DecideGesture）；保守起见只记阶段，不消费位移。
                phase = GesturePhase.LockedVertical;
            }
        }

        private void TrackHorizontal(float dx)
        {
            float rawX = dragBaseX + dx;
            gestureDelta = rawX - Boundary(CurrentPage);
            if (track) track.anchoredPosition = new Vector2(Rubber(rawX), baseY);
            ApplyTransitionVisuals();
        }

        /// <summary>松手：按当前阶段决定提交翻页还是收尾。</summary>
        private void EndGesture()
        {
            LogGesture($"EndGesture phase={PhaseText} pointerId={DragPointerText} " +
                       $"gestureDelta={gestureDelta:F1} CurrentPage={CurrentPage} trackX={TrackXText}");

            if (phase == GesturePhase.LockedHorizontal)
            {
                FinishDrag();
                return;
            }

            // Pending / LockedVertical：没有扣住轨道，什么都不用还。
            phase = GesturePhase.Idle;
            activePointerId = -1;
            gestureDelta = 0f;
            axisReevaluated = false;
            loggedAxis = GestureAxis.None;
            hitOwner = GestureOwner.None;
            hitScroll = null;
            hitResolved = false;
            suppressRearmWhileHeld = false;
        }

        /// <summary>
        /// 指针采样。true/false 是「按没按」；<c>HasPosition</c> 区分「按了但这一帧还没位置」。
        /// 优先 `Pointer.current`，再依次退到 `Touchscreen` / `Mouse`。任何异常按「无设备」处理：
        /// 宁可少一次手势，也不能让一个每帧都抛的入口把 pager 锁死。
        /// </summary>
        private readonly struct PointerSample
        {
            public readonly bool Pressed;
            public readonly bool HasPosition;
            public readonly Vector2 Position;
            public readonly int PointerId;

            public PointerSample(bool pressed, bool hasPosition, Vector2 position, int pointerId)
            {
                Pressed = pressed;
                HasPosition = hasPosition;
                Position = position;
                PointerId = pointerId;
            }
        }

        private static PointerSample? ReadPointerSample()
        {
            try
            {
                var pointer = Pointer.current;
                if (pointer != null)
                {
                    bool held = pointer.press.isPressed;
                    var positionControl = pointer.position;
                    // 位置控件存在即视为「可读」：鼠标/触摸的位置采样在按下那一帧就已就绪，
                    // 用加上限的 IsActuated() 反而会把贴着屏幕左下角的按下判成「无位置」。
                    bool hasPosition = positionControl != null;
                    var pos = hasPosition ? positionControl.ReadValue() : default;
                    return new PointerSample(held, hasPosition, pos, pointer.deviceId);
                }

                var touchscreen = Touchscreen.current;
                if (touchscreen != null)
                {
                    var touches = touchscreen.touches;
                    for (int i = 0; i < touches.Count; i++)
                    {
                        var touch = touches[i];
                        if (!touch.press.isPressed) continue;
                        return new PointerSample(true, touch.position != null, touch.position.ReadValue(),
                            touch.touchId.ReadValue());
                    }

                    // 触摸屏存在但没有触点按着：明确回报「未按下」，不要退到鼠标造成误判。
                    return new PointerSample(false, false, default, -1);
                }

                var mouse = Mouse.current;
                if (mouse != null)
                    return new PointerSample(mouse.leftButton.isPressed, mouse.position != null,
                        mouse.position.ReadValue(), mouse.deviceId);

                return null;
            }
            catch (Exception)
            {
                // 设备在读取途中被移除、或后端尚未就绪：本帧没有可用采样。
                return null;
            }
        }

        /// <summary>
        /// 硬安全网：手势还开着、却确认不到「指针仍按着」，就逐帧累计；超过
        /// <see cref="Tuning.StaleGestureSeconds"/> 强制收尾，让下一次按下必定生效。
        /// 只在开发构建里告警一次，避免刷屏。
        ///
        /// 轮询下这条守卫退化成「按下状态卡住」的兜底：正常的抬起轮询自己就能看到，
        /// 守卫只处理「设备报告仍按着、但事件链早已断了」或「根本读不到设备」的情况。
        ///
        /// 公开是为了让 EditMode 测试用可控的 delta 驱动同一条代码路径（与 <see cref="AdvanceSnap"/> 同理），
        /// 而不必真的等待一秒。
        /// </summary>
        public void AdvanceGestureGuard(float unscaledDelta)
        {
            if (phase == GesturePhase.Idle)
            {
                staleGestureSeconds = 0f;
                return;
            }

            if (IsPointerHeldForGuard())
            {
                staleGestureSeconds = 0f;
                return;
            }

            // 暂停/卡顿恢复后的巨大帧间隔不能一帧就判死：逐帧钳制，让阈值始终代表真实静默时长。
            staleGestureSeconds += Mathf.Min(Mathf.Max(0f, unscaledDelta), Tuning.MaxGuardStep);
            if (staleGestureSeconds < Tuning.StaleGestureSeconds) return;

            LogGesture($"AdvanceGestureGuard 触发 CancelGesture：staleGestureSeconds={staleGestureSeconds:F2} " +
                       $"阈值={Tuning.StaleGestureSeconds} phase={PhaseText} pointer={DragPointerText} " +
                       $"CurrentPage={CurrentPage}");

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (!staleGuardWarned)
            {
                staleGuardWarned = true;
                GameLog.WarnAlways(LogCategory.UI, $"[PagePager] 手势超过 {Tuning.StaleGestureSeconds}s 没有指针按住，已强制收尾。");
            }
#endif
            CancelGesture();
        }

        /// <summary>
        /// 守卫用的「指针是否仍按着」。uGUI 交来的事件数据是**更高优先**的信号：它在抬起时
        /// 会把 <c>pointerPress</c>/<c>pointerDrag</c> 清空，因此能精确回答「这次按下还在不在」。
        /// 没有事件数据（轮询起手、纯设备输入）时才问设备。
        /// 任何异常一律按「没按着」处理 —— 宁可让安全网收尾，也不能把手势挂死。
        /// </summary>
        private bool IsPointerHeldForGuard()
        {
            if (guardEventData != null)
            {
                try
                {
                    if (guardEventData.pointerPress != null || guardEventData.pointerDrag != null) return true;
                }
                catch (Exception)
                {
                    // 事件数据已被回收：退到设备状态。
                }
            }

            var sample = ReadPointerSample();
            return sample.HasValue && sample.Value.Pressed;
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
            GameLog.WarnAlways(LogCategory.UI, $"[PagePager] 页 {page} 缺少序列化引用「{why}」，在绑定补上之前该页不参与过渡。");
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

                // 逻辑页在**松手这一刻**就提交：轨道再慢慢滑过去。
                // 否则 CurrentPage 要等回弹结束才变，调用方（含拖拽提交路径）在松手后读到的
                // 仍是旧页，表现为「滑了但页码不动」。出页/入页的 alpha 由轨道实时位置推导
                // （见 ApplyTransitionVisuals），因此提前提交不会跳帧。
                CurrentPage = index;
                snapping = true;
                // 视觉原点：回弹途中再次 GoTo 时不能把原点挪到刚落点的那一页，否则半格的
                // 轨道会被读成反向过渡。反向重入（目标正是原起点）时把原点换到刚才那一端。
                if (snapFromPage < 0 || index == snapFromPage) snapFromPage = previous;
                snapTargetPage = index;
                snapFromX = track.anchoredPosition.x;
                snapToX = target;
                snapElapsed = 0f;
                snapDuration = Mathf.Max(0.01f, duration);
                ApplyTransitionVisuals();
                if (index != previous) PageChanged?.Invoke(index);
                return;
            }

            snapping = false;
            snapTargetPage = -1;
            snapFromPage = -1;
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
            snapFromPage = -1;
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
            float trackX = track ? track.anchoredPosition.x : Boundary(CurrentPage);

            // 过渡的原点必须是**起始页**而不是 CurrentPage：逻辑页在松手那一刻就提交了，
            // 轨道却还在起始页边界上（见 TransitionAnchor / snapFromPage）。
            int anchor = TransitionAnchor;
            float signed = width > 1f ? -trackX / width - anchor : 0f;

            int from = anchor;
            int to = anchor;
            float t = 0f;
            if (signed > 0f)
            {
                to = Mathf.Min(MaxPages - 1, anchor + 1);
                t = Mathf.Clamp01(signed);
            }
            else if (signed < 0f)
            {
                to = Mathf.Max(0, anchor - 1);
                t = Mathf.Clamp01(-signed);
            }

            float eased = Mathf.SmoothStep(0f, 1f, t);
            EnsurePageEnabledArray();

            // 任何将要可见的页都必须先处于激活状态，否则 alpha 写了也画不出来。
            if (t > 0f) EnsurePagesActiveForTransition(from, to);

            // 出页在手势/回弹进行中必须保持可接收射线的「屏障」，理由见下面的注释。
            bool inFlight = phase != GesturePhase.Idle || snapping;

            // 「停在当前页边界」= 轨道正好落在 CurrentPage 的页边界（t==0）且没有手势/回弹。
            // 注意不能只用 `!inFlight`：过渡到一半（t=0.5）时没有手势也不在回弹，
            // 但此时两页必须各占一半，绝不能把当前页强行拉到 alpha=1（那会让两页和变成 1.5）。
            bool settled = !inFlight && t <= 0f;

            for (int i = 0; i < pages.Length; i++)
            {
                var binding = pages[i];
                // 场景重载/测试拆卸时引用可能已被销毁；这里静默跳过，避免在拆场期间抛异常。
                if (!binding.group) continue;

                float alpha;
                if (binding.page == from) alpha = 1f - eased;
                else if (binding.page == to && to != from) alpha = Mathf.Max(eased, Tuning.IncomingAlphaFloor * t);
                else alpha = 0f;

                // 交互与可见性用同一个 progress 值，避免「看不见的页吃点击」或「看得见却点不动」。
                // 出页（from）在**手势进行中**必须保持可接收射线：子级 ScrollRect 一旦在
                // pointer-down 后遇到 blocksRaycasts=false，就会永久丢失这一串拖拽事件。
                // 手势结束后（拖拽/回弹都不在进行）才让出页按 alpha 退出射线。
                int page = binding.page;
                bool enabled = page >= 0 && page < pageEnabled.Length && pageEnabled[page];
                bool barrier = inFlight && page == from;
                bool interactive = enabled && (barrier || alpha >= Tuning.InteractiveAlpha);

                if (settled && page == CurrentPage)
                {
                    // 以 CurrentPage 为准：停稳之后它必然是满不透明且可交互的那一页。
                    // 日志里出现过 `page=0 alpha=0.00 blocksRaycasts=False from=1 to=1` ——
                    // 一旦当前页被算成非当前页，blocksRaycasts=false 会让整页控件全部失灵，
                    // pager 是唯一写入方，必须由它兜住这条不变式。
                    if (!Mathf.Approximately(alpha, 1f) || !interactive)
                        WarnCurrentPageAlpha(page, alpha);
                    alpha = 1f;
                    interactive = enabled;
                }

                // 三元组一律先跟**上次真正写入的值**比：相等就一个属性都不写。
                // 这条缓存是「拖拽中绝不重复写 CanvasGroup」的硬保证：ScrollRect 的拖拽
                // 依赖 renderer/raycast 状态稳定，每帧重写 alpha/interactable/blocksRaycasts
                // 会让 uGUI 重建 hover/press 并可能清掉 pointerDrag，表现就是滚动被莫名打断。
                bool wrote = false;
                if (!HasAppliedVisual(page, alpha, interactive))
                {
                    WriteVisual(page, binding.group, alpha, interactive);
                    wrote = true;
                }

                // 只在任一可见性值真的变化时才打，避免 LateUpdate 每帧刷屏。
                if (wrote)
                    LogVisualChange(page, binding.group, from, to, t, inFlight, barrier);
            }

            RefreshDots();
        }

        /// <summary>
        /// 该页是否已经是目标可见性（三元组没变）。缓存与 CanvasGroup 双读：
        /// 场景或别的视图直接改过 CanvasGroup 时缓存会失配，此时以实际值为准重新写一次。
        /// </summary>
        private bool HasAppliedVisual(int page, float alpha, bool interactive)
        {
            if (!appliedVisuals.TryGetValue(page, out var last)) return false;
            if (!Mathf.Approximately(last.alpha, alpha) || last.interactable != interactive) return false;

            // 缓存说「写过」，但外部可能把 group 改掉了：确认一下实际值仍然一致。
            var binding = FindBinding(page);
            if (binding is not { } target || !target.group) return false;
            return Mathf.Approximately(target.group.alpha, alpha)
                   && target.group.interactable == interactive
                   && target.group.blocksRaycasts == interactive;
        }

        private void WriteVisual(int page, CanvasGroup group, float alpha, bool interactive)
        {
            if (!group) return;
            if (!Mathf.Approximately(group.alpha, alpha)) group.alpha = alpha;
            if (group.interactable != interactive) group.interactable = interactive;
            if (group.blocksRaycasts != interactive) group.blocksRaycasts = interactive;
            appliedVisuals[page] = (alpha, interactive);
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

        /// <summary>
        /// 当前页被算成不满不透明时的**一次**告警（页号为 key，锁存）。
        /// 这是「当前页被判成非当前页 → blocksRaycasts=false → 整页控件失灵」的探测器：
        /// 正常路径下永远不该出现，出现就说明轨道位置与 CurrentPage 已经不一致。
        /// </summary>
        private void WarnCurrentPageAlpha(int page, float computed)
        {
            if (!warnedAlphaPages.Add(page)) return;
            GameLog.WarnAlways(LogCategory.UI, $"[PagerDBG] 页 {page} 是 CurrentPage 但算出的 alpha={computed:F2}" +
                             $"（from==to 且无手势/回弹），已强制按 alpha=1、可交互写入。" +
                             "轨道位置与 CurrentPage 可能已经不一致。");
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
            float x = Mathf.Abs(delta.x) / scale;
            float y = Mathf.Abs(delta.y) / scale;
            return x > Tuning.HorizontalDrag && x > y * Tuning.AxisRatio;
        }

        // ------------------------------------------------------ 纯函数（可单测）
        //
        // 这里三件事刻意分开，因为各自的答案不同：
        //   ResolveOwner  —— 「起手点有什么控件」（一次性快照）
        //   LockAxis      —— 「这次手势朝哪个轴」（纯几何）
        //   DecideGesture —— 「这次手势该归谁」（规则表，轴锁定之后才问）
        // 上一版把三者合成一步，于是「命中 ScrollRect 就让路」把页根本身就是 ScrollRect 的
        // P2/P3 直接判死：整页都滑不动。分开之后横向永远归 pager。

        /// <summary>
        /// 起手点归属：从 <paramref name="hit"/> 沿父链往上，第一个「有主张」的控件说了算。
        /// 只回答「这里有什么」，**不决定**这次手势归谁；归属见 <see cref="DecideGesture"/>。
        /// 顺序即优先级：可滚的 ScrollRect（滚动）→ Selectable（Button/Slider/Toggle）→ 都不主张。
        ///
        /// **裸 Graphic 不终止上溯**：P2 的页根就是纵向 ScrollRect，页内卡片却各自带 Image。
        /// 旧实现遇到任意 Graphic 就 `return None`，于是卡片上的纵向拖拽既没交给 ScrollRect、
        /// pager 也不消费，用户看到的就是「P2 上下滑动没反应」。现在 Graphic 直接跳过，
        /// 继续往父链找真正能滚的 ScrollRect。
        ///
        /// 滚不动的 ScrollRect（内容矮于视口 / 非纵向）同样跳过，避免它独占一次没有意义的纵向手势。
        /// </summary>
        public static GestureOwner ResolveOwner(GameObject hit) => ResolveOwner(hit, out _);

        /// <summary>
        /// 同 <see cref="ResolveOwner(GameObject)"/>，额外交出真正接下纵向手势的那个 ScrollRect
        /// （横向接管时用它停惯性）。没有可滚的 ScrollRect 时 <paramref name="scroll"/> 为 null。
        /// </summary>
        public static GestureOwner ResolveOwner(GameObject hit, out ScrollRect scroll)
        {
            scroll = null;
            if (!hit) return GestureOwner.None;
            for (var t = hit.transform; t; t = t.parent)
            {
                if (t.TryGetComponent<ScrollRect>(out var found))
                {
                    // 纵向优先，保持既有行为不变：页根的两轴 ScrollRect 仍然由纵向分支接管。
                    if (ScrollTakesVertical(found))
                    {
                        scroll = found;
                        return GestureOwner.Scroll;
                    }

                    // 横向只在「纵向不主张」时兜底：BtmPanel 的预设卡片条是 horizontal-only，
                    // 不先让给它，外层 pager 会把「切预设」判成「翻页」。
                    if (ScrollTakesHorizontal(found))
                    {
                        scroll = found;
                        return GestureOwner.HorizontalScroll;
                    }

                    continue;
                }

                if (t.TryGetComponent<Selectable>(out _)) return GestureOwner.Control;
            }

            return GestureOwner.None;
        }

        /// <summary>
        /// 这个 ScrollRect 值不值得收下横向手势。判定纯函数化在
        /// <see cref="PagePagerMath.ShouldScrollTakeHorizontal"/>，这里只负责取尺寸。
        /// </summary>
        private static bool ScrollTakesHorizontal(ScrollRect scroll)
        {
            if (!scroll || !scroll.horizontal) return false;

            var content = scroll.content;
            var viewport = scroll.viewport ? scroll.viewport : scroll.transform as RectTransform;
            float contentWidth = content ? content.rect.width : 0f;
            float viewportWidth = viewport ? viewport.rect.width : 0f;

            return PagePagerMath.ShouldScrollTakeHorizontal(true, contentWidth, viewportWidth);
        }

        /// <summary>
        /// 这个 ScrollRect 值不值得收下纵向手势。判定本身纯函数化在
        /// <see cref="PagePagerMath.ShouldScrollTakeVertical"/>，这里只负责取尺寸。
        /// 起手时方向未知，故按 0 位移问一次：弹性模式一律收下，钳制模式贴边时也收下。
        /// </summary>
        private static bool ScrollTakesVertical(ScrollRect scroll)
        {
            if (!scroll || !scroll.vertical) return false;

            var content = scroll.content;
            var viewport = scroll.viewport ? scroll.viewport : scroll.transform as RectTransform;
            float contentHeight = content ? content.rect.height : 0f;
            float viewportHeight = viewport ? viewport.rect.height : 0f;

            // 弹性模式不需要读归一化位置（贴边越界回弹也要它来表现），顺带避开
            // content 为空时 uGUI 的归一化 getter 触发的 UpdateBounds 告警。
            bool elastic = scroll.movementType == ScrollRect.MovementType.Elastic;
            float normalized = 0.5f;
            if (!elastic && content) normalized = scroll.verticalNormalizedPosition;

            return PagePagerMath.ShouldScrollTakeVertical(
                true, contentHeight, viewportHeight, normalized, 0f, elastic);
        }

        /// <summary>
        /// 轴判定：纯几何，不看阈值、不看命中对象。返回 null 表示「还不够明确」——
        /// 调用方必须继续留在 Pending，绝不能先扣住位移。
        /// </summary>
        public static GestureAxis? LockAxis(float dx, float dy)
        {
            float x = Mathf.Abs(dx);
            float y = Mathf.Abs(dy);
            if (x <= 0f && y <= 0f) return null;
            if (x > y * Tuning.AxisRatio) return GestureAxis.Horizontal;
            if (y > x * Tuning.AxisRatio) return GestureAxis.Vertical;
            return null;
        }

        /// <summary>
        /// 归属规则表。横向默认归 Pager：ScrollRect 是纵向的（m_Horizontal=0），
        /// 它本来就不消费横向位移，两者不冲突。
        /// **例外**是还能横向滚的嵌套滚动区（BtmPanel 的预设卡片条）：
        /// 那时横向必须让给它，否则外层翻页会吃掉「切预设」的手势。
        /// 纵向只在起手于 ScrollRect 时让给它。
        /// </summary>
        public static GestureDecision DecideGesture(GestureAxis axis, GestureOwner owner)
        {
            if (axis == GestureAxis.Horizontal)
                return owner == GestureOwner.HorizontalScroll ? GestureDecision.Scroll : GestureDecision.Pager;
            if (axis == GestureAxis.Vertical && owner == GestureOwner.Scroll) return GestureDecision.Scroll;
            return GestureDecision.None;
        }

        /// <summary>
        /// 点击优先还是拖动优先：起手压在 Selectable 上、位移还没到 uGUI 的拖拽阈值时，
        /// 这次按下应当按点击走（返回 true = pager 不接管）；越过阈值才抢过来。
        /// 非 Selectable 起手点没有点击可让，直接接管。
        /// </summary>
        public static bool ControlTakesClick(GestureOwner owner, float travel, float dragThreshold)
        {
            if (owner != GestureOwner.Control) return false;
            return travel < dragThreshold;
        }

        /// <summary>
        /// 轴重估（每次手势最多一次）。已锁横向时若几何重新判定为纵向，说明斜滑锁错了轴，
        /// 调用方必须交还 ScrollRect。判定不明确时保持原轴，绝不靠抖动来回翻。
        /// </summary>
        public static GestureAxis ReevaluateAxis(GestureAxis current, float dx, float dy)
        {
            var again = LockAxis(dx, dy);
            return again ?? current;
        }

        /// <summary>uGUI 的拖拽阈值：超过它 uGUI 才发 IEndDrag，低于它松手就是一次点击。</summary>
        private static float DragThreshold
        {
            get
            {
                var system = EventSystem.current;
                return system ? system.pixelDragThreshold : 10f;
            }
        }

        /// <summary>
        /// 接管后阻止按钮收到 onClick。清掉选中态让按下高亮不残留；onClick 本身由 uGUI
        /// 的 `ProcessDrag` 拦住 —— 本组件实现了 IDragHandler，`pointerDrag` 非空时模块会
        /// 把 `eligibleForClick` 置否并清空 `pointerPress`，因此不会补发点击。
        /// </summary>
        private static void SetSelectedGameObjectNull()
        {
            var system = EventSystem.current;
            if (system) system.SetSelectedGameObject(null);
        }

        /// <summary>
        /// 测试注入用的命中探针：非 null 时用它替代 EventSystem 射线。
        /// 命中判定本身是纯函数（<see cref="ResolveOwner"/>），但「射线打到了谁」需要
        /// 真实场景；EditMode 里没有 Canvas/EventSystem，用这条缝注入起手点归属。
        /// </summary>
        public Func<Vector2, GestureOwner> HitOwnerProbe { get; set; }

        /// <summary>
        /// 用 EventSystem 的射线拿到起手点的命中链，取最上层的对象判归属。
        /// 不用 <c>IsPointerOverGameObject()</c>：它只回答「有没有命中」，拿不到具体对象。
        /// </summary>
        private GestureOwner ResolveHitOwner(out ScrollRect scroll)
        {
            scroll = null;
            if (HitOwnerProbe != null) return HitOwnerProbe(pointerStartPos);

            var system = EventSystem.current;
            if (!system) return GestureOwner.None;

            if (probeEventData == null) probeEventData = new PointerEventData(system);
            probeEventData.position = pointerStartPos;
            probeEventData.pressPosition = pointerStartPos;
            probeEventData.pointerId = activePointerId;
            probeEventData.button = PointerEventData.InputButton.Left;

            probeResults.Clear();
            system.RaycastAll(probeEventData, probeResults);
            if (probeResults.Count == 0) return GestureOwner.None;

            var hit = probeResults[0].gameObject;
            // 归属与「谁接下这次纵向手势」由同一次上溯给出，绝不再单独找一遍：
            // 两处判定若不一致，就会出现在 A 处判 Scroll、却把 B 的惯性停掉的错位。
            return ResolveOwner(hit, out scroll);
        }

        /// <summary>
        /// uGUI 指针按下：轮询状态机是唯一入口，这里只做兼容转发（位置规则由 uGUI 给出时更准）。
        /// 仍然实现接口还有一个不可省的作用：让命中链上存在一个 `IDragHandler`，
        /// 于是 uGUI 的 `ProcessDrag` 才会把 `eligibleForClick` 置否、`pointerPress` 清空，
        /// 接管翻页后按钮就不会再收到一次 onClick。
        /// </summary>
        public void OnPointerDown(PointerEventData eventData)
        {
            guardEventData = eventData;
            LogGesture($"OnPointerDown pointerId={eventData.pointerId} button={eventData.button} " +
                       $"phase={PhaseText} CurrentPage={CurrentPage} trackX={TrackXText} " +
                       $"snapping={snapping} {BindingSummary()}");

            // 另一次按下说明旧手势已经没人管了（抬起可能落在矩形外或被子级吃掉）。
            // 同一个指针的重复 PointerDown 不重置，否则会把正在进行的拖拽打断。
            if (phase != GesturePhase.Idle && eventData.pointerId != activePointerId) ResetGesture();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            guardEventData = eventData;
            LogGesture($"OnPointerUp pointerId={eventData.pointerId} phase={PhaseText} " +
                       $"gestureDelta={gestureDelta:F1} CurrentPage={CurrentPage} trackX={TrackXText}");

            // 轮询会自己看到抬起；这里补一条收尾路径，保证事件先到时不至于挂一帧。
            if (phase != GesturePhase.Idle && eventData.pointerId == activePointerId) EndGesture();

            // 回弹途中被点一下：没有接续拖拽，就把轨道落回最近的页边界。
            if (phase == GesturePhase.Idle && !snapping && track &&
                Mathf.Abs(track.anchoredPosition.x - Boundary(CurrentPage)) > .01f)
            {
                GoTo(CurrentPage, true);
            }
        }

        /// <summary>
        /// 兼容通道：uGUI 判定拖拽已开始时补一个起点（轮询已经起手时不动，否则会吞掉已累计的位移）。
        /// 正常的轴判定与接管仍然只在轮询里发生，避免两条路径各自扣一次位移。
        /// </summary>
        public void OnBeginDrag(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left) return;
            if (IsGestureBlocked) return;
            if (phase != GesturePhase.Idle) return;

            // 本次按下已经让路给 ScrollRect / 已被安全网收掉：不得借 uGUI 事件重新起手。
            if (suppressRearmWhileHeld || pointerWasPressed) return;

            // 与旧实现保持一致：起点取 uGUI 此刻的位置（EditMode 测试也依赖这条语义）。
            BeginGesture(new PointerSample(true, true, eventData.position, eventData.pointerId));
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (phase == GesturePhase.Idle) return;
            if (eventData.pointerId != activePointerId) return;
            // 有拖拽事件就说明手势活着：任何一次真实拖动都重置安全网计数，避免误判收尾。
            staleGestureSeconds = 0f;
            AdvanceGesture(eventData.position);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            LogGesture($"OnEndDrag pointerId={eventData.pointerId} phase={PhaseText} " +
                       $"gestureDelta={gestureDelta:F1} CurrentPage={CurrentPage} trackX={TrackXText}");
            if (phase == GesturePhase.Idle) return;
            if (eventData.pointerId == activePointerId) EndGesture();
            else StopPointerGesture();
        }


        /// <summary>收尾：提交翻页或弹回当前页。两者都走缓出回弹，绝不留半格偏移。</summary>
        private void FinishDrag()
        {
            int? target = phase == GesturePhase.LockedHorizontal ? TargetPage(gestureDelta) : null;

            // 复述一遍判定依据，但**不参与任何计算**：仅用于让日志能回答「走的哪条分支」。
            if (logGestures)
            {
                float width = PageWidth;
                float seconds = Mathf.Max(0.001f, Time.unscaledTime - pointerStartTime);
                float velocity = gestureDelta * CanvasScale / (seconds * 1000f);
                bool distHit = Mathf.Abs(gestureDelta) > width * Tuning.CommitFraction;
                bool flickHit = Mathf.Abs(velocity) > Tuning.FlickVelocity;
                string branch = !distHit && !flickHit ? "都不到→弹回"
                    : distHit && flickHit ? "距离+甩动都命中"
                    : distHit ? "距离 > 0.25 页" : "甩动";
                LogGesture($"FinishDrag phase={PhaseText} gestureDelta={gestureDelta:F1} width={width:F1} " +
                           $"velocity={velocity:F3}px/ms 距离阈值={width * Tuning.CommitFraction:F1} 甩动阈值={Tuning.FlickVelocity} " +
                           $"branch={branch} target={(target.HasValue ? target.Value.ToString() : "null(弹回)")} " +
                           $"CurrentPage={CurrentPage} → GoTo({target ?? CurrentPage})");
            }

            phase = GesturePhase.Idle;
            activePointerId = -1;
            gestureDelta = 0f;
            axisReevaluated = false;
            loggedAxis = GestureAxis.None;
            hitOwner = GestureOwner.None;
            hitScroll = null;
            hitResolved = false;
            GoTo(target ?? CurrentPage, true);
        }

        /// <summary>按位移或速度预测落点页；两者是「或」关系，短促甩动也能翻页。</summary>
        private int? TargetPage(float dx)
        {
            float width = PageWidth;
            float seconds = Mathf.Max(0.001f, Time.unscaledTime - pointerStartTime);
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
                       $"phase={PhaseText} snapping={snapping}");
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
            if (phase != GesturePhase.Idle)
                LogGesture($"清空手势 phase={PhaseText} pointer={DragPointerText}（来源 {caller}）");
            // 收手势时手指可能还按着（让路给 ScrollRect）：本次按下不得被轮询重新起手，
            // 否则会变成「让路→重起→让路」每帧循环，并反复打断 ScrollRect 的拖动。
            if (pointerWasPressed) suppressRearmWhileHeld = true;
            phase = GesturePhase.Idle;
            activePointerId = -1;
            gestureDelta = 0f;
            axisReevaluated = false;
            loggedAxis = GestureAxis.None;
            hitOwner = GestureOwner.None;
            hitScroll = null;
            hitResolved = false;
            staleGestureSeconds = 0f;
        }

        private void ResetGesture()
        {
            // 不清 pointerWasPressed / suppressRearmWhileHeld：手指可能还按着，
            // 清了就会让下一次轮询把它当成「新的按下」重新起手，
            // 于是 Cancel（轴重估、失焦）之后立刻又接管，形成每帧循环。
            // 真正的抬起会由 StepPointer 的下降沿清掉这两个标志。
            StopPointerGesture();
            snapping = false;
            snapTargetPage = -1;
            snapFromPage = -1;
            pointerPressPendingSample = false;
        }

        private float Boundary(int page) => -Mathf.Clamp(page, 0, MaxPages - 1) * PageWidth;

        /// <summary>
        /// 越界橡皮筋：在首/末页拖拽时保留一点抵抗感，但**绝不露出页外内容**。
        ///
        /// 原实现允许最多 30% 页宽的越界位移（<c>EdgeFactor=0.3</c>），会露出相邻页的空白背景。
        /// 现在用 <see cref="Tuning.MaxEdgeOverpull"/> 封顶（默认 0 = 完全不允许越界），
        /// 因此首尾页不会滑出去看到别的东西。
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
            float cap = Tuning.MaxEdgeOverpull * Mathf.Max(1f, width);
            if (cap <= 0f) return 0f;

            float normalized = width > 1f ? Mathf.Clamp01(overpull / width) : 1f;
            float progressive = 1f - Tuning.EdgeSoftening * normalized;
            float resisted = overpull * Tuning.EdgeFactor * Mathf.Max(0f, progressive);
            return Mathf.Min(resisted, cap);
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
            ScrollRect scroll = binding is { } target ? target.scroll : null;

            // 绑定里没接上的兜底：先看旧版 verticalScrolls（下标即页号），再退到页面根上的 ScrollRect。
            // 场景侧 `PageBinding.scroll` 空缺时，没有这层兜底就会留下「翻页时内容还在飘」。
            if (!scroll) scroll = ScrollForPage(page);

            if (!scroll)
            {
                if (warnedScrolls.Add(page))
                    GameLog.WarnAlways(LogCategory.UI,
                        $"[PagePager] 页 {page} 找不到纵向 ScrollRect（绑定与兜底均为空），翻页时不会停止它的惯性。");
                return;
            }

            scroll.StopMovement();
        }

        /// <summary>
        /// 页对应的纵向 ScrollRect 兜底：旧版 <see cref="verticalScrolls"/>（下标即页号）优先，
        /// 其次取该页根节点自身或子级上的第一个纵向 ScrollRect。
        /// </summary>
        private ScrollRect ScrollForPage(int page)
        {
            if (verticalScrolls != null && page >= 0 && page < verticalScrolls.Length && verticalScrolls[page])
                return verticalScrolls[page];

            var binding = FindBinding(page);
            if (binding is not { } target || !target.group) return null;

            var root = target.root ? (Component)target.root : target.group;
            if (!root) return null;

            if (root.TryGetComponent<ScrollRect>(out var self) && self.vertical) return self;
            var nested = root.GetComponentsInChildren<ScrollRect>(true);
            for (int i = 0; i < nested.Length; i++)
                if (nested[i] && nested[i].vertical) return nested[i];
            return null;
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
                        GameLog.WarnAlways(LogCategory.UI, $"[PagePager] 圆点兜底接线里页 {entry.page} 的按钮为空，已跳过。");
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
                GameLog.WarnAlways(LogCategory.UI, $"[PagePager] dotPages({dotPages.Length}) 与 dots({dots.Count}) 数量不一致，多出的圆点按顺序高亮。");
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
