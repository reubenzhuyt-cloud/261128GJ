using System;
using System.Collections.Generic;
using System.Globalization;
using ExpeditionAnew.Core;
using ExpeditionAnew.Data;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 右侧策略侧拉栏（<c>RightPanel</c>）的**纯写入器**：把当前预设、继续概率、决策理由
    /// 与 5 个策略上限写进场景里已有的 Text，并把点击翻译成事件交给 Bootstrap。
    ///
    /// 布局（由场景决定，本类不摆位置）：
    ///   MidPanel —— 预设名 + 继续概率 + 理由 + 5 个策略值；
    ///   BtmPanel —— 3 张预设卡（横向 <see cref="ScrollRect"/> 的单卡视口窗口）。
    ///
    /// 卡片条**不复用 <see cref="PagePager"/>**：外层 pager 每帧轮询指针并独占 track、回弹与
    /// CanvasGroup 过渡，同一个组件兼任内层卡片条会与外层翻页抢手势、抢动画。因此卡片条是
    /// 场景里的普通 <see cref="ScrollRect"/>，外层 pager 通过
    /// <see cref="PagePager.GestureOwner.HorizontalScroll"/> 分支在横向让路（见 PagePagerMath）。
    ///
    /// 卡片条没有上/下键：自由拖动，松手后按「过半吸附」落到 0/1/2
    /// （<see cref="SnapIndex(float,int,float,float,float)"/>）。
    ///
    /// **颜色只读不写**：三档的底色/边框/文字色是用户在场景里手调的，本类绝不写
    /// <c>Graphic.color</c>。激活态只用非颜色线索（角标 <c>SetActive</c> + <c>localScale</c>）。
    ///
    /// **不构造任何可见对象**（AGENTS.md §9）：所有节点由场景提供，缺引用时
    /// <see cref="GameLog.Warn"/> 一次并跳过该项，绝不补建。
    /// 数值只读 <see cref="RetreatPreset"/> / <see cref="PolicyLimits"/>，本类不持有任何平衡常量；
    /// 中文文案集中在 <see cref="StrategyLabels"/>。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StrategyPanelView : MonoBehaviour
    {
        /// <summary>概率文本格式：整数百分比，例 <c>68%</c>（不带前缀冒号）。</summary>
        public const string ProbabilityFormat = "{0}%";

        [Header("面板")]
        [Tooltip("RightPanel 根；Show/Hide 只切它的开合。")]
        [SerializeField] private GameObject panelRoot;

        [Tooltip("同一个 RightPanel 上的开合表现（点 handle / 拖拽）。")]
        [SerializeField] private DrawerPanelView drawer;

        [Header("MidPanel：当前决策")]
        [SerializeField] private Text presetNameText;
        [SerializeField] private Text probabilityText;
        [SerializeField] private Text reasonText;

        [Tooltip("5 个策略值，顺序：目标层 / 血量硬线 / 喝药阈值 / 优先拾取 / 装备损失容忍。")]
        [SerializeField] private Text[] policyValueTexts = new Text[5];

        [Header("BtmPanel：决策方案")]
        [Tooltip("BtmPanel 内的横向卡片条（ScrollRect）。为空时只写卡片文本，不处理滑动。")]
        [SerializeField] private ScrollRect presetStrip;

        [Tooltip("3 张卡片的标题。")]
        [SerializeField] private Text[] presetCardLabels = new Text[3];

        /// <summary>3 张卡片的摘要（可空）。</summary>
        [SerializeField] private Text[] presetCardDetails = new Text[3];

        [Tooltip("可选：激活卡片的角标/描边等**非颜色**线索子节点（场景预置）。留空则只靠缩放表达。")]
        [SerializeField] private GameObject[] presetCardActiveMarks = new GameObject[3];

        [Header("激活线索（非颜色：只改 localScale，绝不写 color）")]
        [Tooltip("激活卡的缩放。")]
        [SerializeField] private float activeCardScale = 1f;

        [Tooltip("未激活卡的缩放。")]
        [SerializeField] private float inactiveCardScale = 0.92f;

        [Header("BtmPanel 页码提示（可空；缺失时告警并跳过）")]
        [Tooltip("当前页码，例「1/3」。")]
        [SerializeField] private Text presetHintText;

        [Tooltip("上一张卡片按钮。已停用（保留引用，避免场景接线缺口误报）；改由拖动吸附。")]
        [SerializeField] private Button presetPrevButton;

        [Tooltip("下一张卡片按钮。已停用（保留引用，避免场景接线缺口误报）；改由拖动吸附。")]
        [SerializeField] private Button presetNextButton;

        [Header("吸附")]
        [Tooltip("松手后停止移动多久才吸附到最近档位（秒）。")]
        [SerializeField] private float snapDelaySeconds = 0.08f;

        [Tooltip("吸附缓动时长（秒）。")]
        [SerializeField] private float snapSeconds = 0.18f;

        [Header("自动推进")]
        [Tooltip("门后自动推进开关（场景里的 Toggle）。为空时只告警一次并跳过开关，其余功能正常。")]
        [SerializeField] private Toggle autoAdvanceToggle;

        private readonly List<UnityEngine.Events.UnityAction> cardActions = new();
        private bool cardButtonsWired;
        private bool warned;
        private bool warnedPager;
        private bool pagerButtonsHidden;

        private UnityEngine.Events.UnityAction<Vector2> scrollAction;

        private const string HintFormat = "{0}/{1}";

        private int cardCount;
        private bool pagerWired;
        private string boundHint;
        private int currentStep;

        // ---- 磁吸：拖动结束后静止一段时间再吸附到最近档位 ----
        private float stripRestSeconds;
        private float snapElapsed;
        private float lastStripPosition;
        private bool hasStripPosition;
        private bool stripSnapping;
        private bool aligned;
        private int alignedPreset = -1;
        private IUiTween tween;
        private bool tweenResolved;

        // 本次吸附决策过的目标档位（空 = 无待提交）。提交只发生在「松手且静止」这一刻，
        // 因此它同时充当「只提交一次」的闸门；<see cref="Bind"/> 回写到新档后清空。
        private int? pendingPresetTarget;

        // 手指是否还在卡片条上（由 Update 轮询 Input System 维护）。收起侧拉栏时据此判断
        // 「要不要立刻把当前落点提交」，空闲拆卸则完全 no-op。
        private bool stripDragging;
        private bool drawerWasOpen;
        private bool warnedAutoAdvance;
        private UnityEngine.Events.UnityAction<bool> autoAdvanceAction;
        private bool autoAdvanceWired;
        private bool autoAdvanceValue;
        private bool hasAutoAdvanceValue;

        // ---- 脏检查缓存：内容没变就不写 Text（Text.text setter 会触发 SetVerticesDirty）----
        private string boundPresetName;
        private string boundProbability;
        private string boundReason;
        private readonly string[] boundPolicy = new string[5];
        private readonly string[] boundCardLabels = new string[3];
        private readonly string[] boundCardDetails = new string[3];
        private readonly bool[] boundCardActive = new bool[3];
        private bool cardActivationBound;

        /// <summary>用户点了第 index 张预设卡片（0 基）。</summary>
        public event Action<int> PresetSelected;

        /// <summary>用户切换了「门后自动推进」开关。</summary>
        public event Action<bool> AutoAdvanceChanged;

        /// <summary>场景里的自动推进开关（可空；供 Bootstrap 接线/测试读取）。</summary>
        public Toggle AutoAdvanceToggle => autoAdvanceToggle;

        /// <summary>当前展示的预设下标（-1 = 还没 Bind 过）。</summary>
        public int ShownPresetIndex { get; private set; } = -1;

        /// <summary>当前展示的继续概率（0..1）。</summary>
        public float ShownProbability { get; private set; }

        /// <summary>最近一次绑定时概率是否有效（无效时显示占位而不是 0%）。</summary>
        public bool ShownHasForecast { get; private set; } = true;

        /// <summary>当前展示的档位（0 基；无卡片时为 0）。</summary>
        public int ShownStep => currentStep;

        /// <summary>当前激活的方案下标（唯一来源：快照 <c>PresetIndex</c>，越界钳到 0=保守）。</summary>
        public int ActivePresetShown => StrategyLabels.ActivePreset(ShownPresetIndex, cardCount);

        /// <summary>侧拉栏开合表现（场景对象）；Bootstrap 用它装 UI 级手势门禁。</summary>
        public DrawerPanelView Drawer => drawer;

        /// <summary>展开侧拉栏。</summary>
        public void Show()
        {
            if (drawer)
            {
                drawer.Open();
                return;
            }

            if (!panelRoot)
            {
                WarnMissing("panelRoot / drawer");
                return;
            }

            // 没有 DrawerPanelView 时退化为纯显隐（仍是 AGENTS.md §9 允许的操作）。
            panelRoot.SetActive(true);
        }

        /// <summary>收起侧拉栏。</summary>
        public void Hide()
        {
            if (drawer)
            {
                drawer.Close();
                return;
            }

            if (!panelRoot)
            {
                WarnMissing("panelRoot / drawer");
                return;
            }

            panelRoot.SetActive(false);
        }

        /// <summary>
        /// 按当前策略刷新整块。只写文本与可交互性，不摆位置、不建节点。
        /// <paramref name="pickupPriority"/> 是**当前生效值**（来自存档），预设本身不携带它；
        /// 省略时按「不偏好」(0) 显示。
        /// <paramref name="atGate"/> 为假时（层内房间之间）不显示决策理由行 ——
        /// 那里没有抉择，见 v2 §7.2。
        ///
        /// **脏检查**：组合根每帧都会调本方法，但只有内容真正变化时才写 <c>Text.text</c>
        /// （setter 会触发 <c>SetVerticesDirty</c>，白跑一遍重建）。
        /// </summary>
        public void Bind(IReadOnlyList<RetreatPreset> presets, PolicyLimits limits, int presetIndex,
            string reason, float probability, int pickupPriority = 0,
            float risk = 0f, float threshold = 0f, bool atGate = true, bool hasForecast = true)
        {
            ShownPresetIndex = presetIndex;
            ShownProbability = probability;
            ShownHasForecast = hasForecast;

            // 快照已经追上了这次待提交的目标：闸门可以安全清除（提交已被 Bootstrap 落盘）。
            if (pendingPresetTarget.HasValue && pendingPresetTarget.Value == presetIndex)
                pendingPresetTarget = null;

            var preset = presets != null && presetIndex >= 0 && presetIndex < presets.Count
                ? presets[presetIndex]
                : null;

            Write(ref boundPresetName, presetNameText, preset != null ? preset.name : string.Empty);
            Write(ref boundProbability, probabilityText, StrategyLabels.ProbabilityLine(probability, hasForecast));
            Write(ref boundReason, reasonText, StrategyLabels.DecisionReason(risk, threshold, reason));
            if (reasonText) reasonText.gameObject.SetActive(atGate && !string.IsNullOrEmpty(boundReason));

            BindPolicy(preset, limits, pickupPriority);
            BindCards(presets);
            BindCardActivation(presets == null ? 0 : presets.Count, presetIndex);
            BindPager();
            BindAutoAdvance();
            AlignStripToActive(presetIndex);
        }

        /// <summary>
        /// 把存档里的自动推进开关同步到场景 Toggle。用 <c>SetIsOnWithoutNotify</c>：
        /// 回写不能触发 <see cref="AutoAdvanceChanged"/>，否则每次刷新都会再写一次存档。
        /// 引用为空只告警一次并跳过（AGENTS.md §9：不兜底建对象）。
        /// </summary>
        private void BindAutoAdvance()
        {
            if (!autoAdvanceToggle)
            {
                WarnAutoAdvance();
                return;
            }

            WireAutoAdvance();
            if (!hasAutoAdvanceValue) return; // 还没从 Bootstrap 收到过真值
            autoAdvanceToggle.SetIsOnWithoutNotify(autoAdvanceValue);
        }

        /// <summary>把「自动推进开/关」推给开关（由 Bootstrap 在每次刷新时调用）。</summary>
        public void SetAutoAdvanceShown(bool enabled)
        {
            autoAdvanceValue = enabled;
            hasAutoAdvanceValue = true;
            BindAutoAdvance();
        }

        /// <summary>开关的当前展示值（供测试/调试读取）。</summary>
        public bool AutoAdvanceShown => autoAdvanceValue;

        private void WireAutoAdvance()
        {
            if (autoAdvanceWired || !autoAdvanceToggle) return;
            autoAdvanceWired = true;
            if (autoAdvanceAction == null) autoAdvanceAction = OnAutoAdvanceToggled;
            autoAdvanceToggle.onValueChanged.RemoveListener(autoAdvanceAction);
            autoAdvanceToggle.onValueChanged.AddListener(autoAdvanceAction);
        }

        private void UnwireAutoAdvance()
        {
            if (!autoAdvanceWired) return;
            autoAdvanceWired = false;
            if (autoAdvanceToggle && autoAdvanceAction != null)
                autoAdvanceToggle.onValueChanged.RemoveListener(autoAdvanceAction);
        }

        private void OnAutoAdvanceToggled(bool enabled)
        {
            autoAdvanceValue = enabled;
            hasAutoAdvanceValue = true;
            AutoAdvanceChanged?.Invoke(enabled);
        }

        private void WarnAutoAdvance()
        {
            if (warnedAutoAdvance) return;
            warnedAutoAdvance = true;
            GameLog.Error(LogCategory.UI,
                "[StrategyPanelView] 场景缺少序列化引用「autoAdvanceToggle」，自动推进开关已跳过。");
        }

        /// <summary>
        /// 卡片条对齐到激活档（快照 <c>PresetIndex</c>）：窗口里当前的卡必须就是激活那张。
        /// 只在激活档**变化**时动一次，且不派发 <see cref="PresetSelected"/>
        /// （否则快照回写会变成自激循环）。按下、吸附中、或有待提交的档位时不抢位置。
        /// </summary>
        private void AlignStripToActive(int presetIndex)
        {
            int active = StrategyLabels.ActivePreset(presetIndex, cardCount);

            if (aligned && alignedPreset == active) return;

            // 用户正在拖、吸附中、或有待提交目标时不抢位置，**也不记已对齐**：
            // 否则这次对齐会被永久吞掉（下次同值就直接早退了）。
            if (!presetStrip || stripSnapping || pendingPresetTarget.HasValue || IsPointerPressed() ||
                cardCount <= 1 || !StripCanScroll())
                return;

            aligned = true;
            alignedPreset = active;

            float targetPosition = PageScrollPosition(active, cardCount, StripContentWidth(), StripViewportWidth());
            currentStep = active;
            presetStrip.StopMovement();
            presetStrip.horizontalNormalizedPosition = targetPosition;
            lastStripPosition = targetPosition;
            BindPagerCore(active);
        }

        /// <summary>概率文案：四舍五入到整数百分比，例 <c>68%</c>。</summary>
        public static string FormatProbability(float probability) =>
            string.Format(CultureInfo.InvariantCulture, ProbabilityFormat, Mathf.RoundToInt(Mathf.Clamp01(probability) * 100f));

        /// <summary>
        /// 吸附落点（页比例版）：<paramref name="position"/> 视为「首页→末页」的 0..1 进度，
        /// 直接按 <see cref="SnapIndex(float,int,float,float,float)"/> 的规则落档。
        /// 仅在 content 宽 ≈ 页数 × 视口宽这种等宽分页时才与真实滚动位置等价；
        /// 真实 ScrollRect 请用带几何参数的重载。
        /// </summary>
        public static int SnapPage(float position, int pages) =>
            SnapIndex(position, pages, CommitThreshold);

        /// <summary>
        /// 连续页号：把 ScrollRect 的归一化位置换算成 0..pageCount-1 的小数页号。
        ///
        /// 单卡视口下「一页」= content 宽 / 页数，可滚距离 = content 宽 - 视口宽，
        /// 因此小数页号 = 归一化位置 × 可滚距离 / 一页宽。几何读不到（未布局）时
        /// 退化为等宽假设，绝不抛错。
        /// </summary>
        public static float FractionalPage(float normalized, int pageCount, float contentWidth, float viewportWidth)
        {
            if (pageCount <= 1) return 0f;
            if (float.IsNaN(normalized)) return 0f;

            float position = Mathf.Clamp01(normalized);
            float scrollable = contentWidth - viewportWidth;
            if (contentWidth <= 0f || scrollable <= 0f) return 0f;

            return position * scrollable / (contentWidth / pageCount);
        }

        /// <summary>
        /// 「过半吸附」的唯一落点规则，纯函数、无场景依赖：
        /// <paramref name="position"/> 是 0..1 的**页比例**（0=首页，1=末页），
        /// 页内进度达到 <paramref name="threshold"/>（默认 0.5 = 过半）才落到下一档。
        /// <list type="bullet">
        /// <item>向左拖过半程 → 吸附到下一档；未过半 → 回弹当前档。</item>
        /// <item>首尾越界一律钳制，绝不出现负档或超出页数。</item>
        /// </list>
        /// </summary>
        public static int SnapIndex(float position, int pageCount, float threshold)
        {
            if (pageCount <= 1) return 0;
            if (float.IsNaN(position)) return 0;

            float raw = Mathf.Clamp01(position) * (pageCount - 1);
            return Commit(raw, pageCount, threshold);
        }

        /// <summary>
        /// 带几何的落点：先从真实滚动位置算出小数页号，再按过半规则取整。
        /// </summary>
        public static int SnapIndex(float normalized, int pageCount, float contentWidth, float viewportWidth, float threshold)
        {
            if (pageCount <= 1) return 0;
            return Commit(FractionalPage(normalized, pageCount, contentWidth, viewportWidth), pageCount, threshold);
        }

        private static int Commit(float fractionalPage, int pageCount, float threshold)
        {
            if (float.IsNaN(fractionalPage)) return 0;

            float clamped = Mathf.Clamp(fractionalPage, 0f, pageCount - 1);
            int lower = Mathf.FloorToInt(clamped);
            float fraction = clamped - lower;

            // 页内进度达到阈值才进下一档；已在末页时不再加一（会越界）。
            int page = fraction >= Mathf.Clamp01(threshold) ? lower + 1 : lower;
            return Mathf.Clamp(page, 0, pageCount - 1);
        }

        /// <summary>过半判定的默认阈值（0.5 = 恰好一半）。</summary>
        public const float CommitThreshold = 0.5f;

        /// <summary>档位对应的**页比例**（等宽分页假设下与归一化位置一致）。</summary>
        public static float PagePosition(int page, int pages)
        {
            if (pages <= 1) return 0f;
            return Mathf.Clamp01(page / (float)(pages - 1));
        }

        /// <summary>
        /// 档位对应的真实归一化位置：单卡视口下 = 页号 × 一页宽 / 可滚距离。
        /// 几何读不到时退化为 <see cref="PagePosition"/>。
        /// </summary>
        public static float PageScrollPosition(int page, int pages, float contentWidth, float viewportWidth)
        {
            if (pages <= 1) return 0f;

            float scrollable = contentWidth - viewportWidth;
            float pageWidth = contentWidth > 0f ? contentWidth / pages : 0f;
            if (scrollable <= 0f || pageWidth <= 0f) return PagePosition(page, pages);

            return Mathf.Clamp01(page * pageWidth / scrollable);
        }

        // ------------------------------------------------------------------ 内部

        private IUiTween Tween => P1Tween.Resolve(null, this, nameof(StrategyPanelView), ref tween, ref tweenResolved);

        private void BindPolicy(RetreatPreset preset, PolicyLimits limits, int pickupPriority)
        {
            if (policyValueTexts == null) return;

            int depth = preset?.maxDepth ?? 0;
            int retreat = preset?.healthLine ?? 0;
            int medicine = preset?.medicineLine ?? 0;
            int priority = Mathf.Clamp(pickupPriority, 0, limits?.maxPickupPriority ?? 0);
            int spare = preset?.spareGear ?? 0;

            // 顺序固定：目标层 / 血量硬线 / 喝药阈值 / 优先拾取 / 装备损失容忍。
            string[] values =
            {
                StrategyLabels.TargetFloor(depth),
                StrategyLabels.RetreatHealth(retreat),
                StrategyLabels.SupplyThreshold(medicine),
                StrategyLabels.PickupPriority(priority),
                StrategyLabels.GearLossTolerance(spare)
            };

            for (int i = 0; i < policyValueTexts.Length && i < values.Length && i < boundPolicy.Length; i++)
                Write(ref boundPolicy[i], policyValueTexts[i], values[i]);
        }

        private void BindCards(IReadOnlyList<RetreatPreset> presets)
        {
            int count = presets?.Count ?? 0;

            for (int i = 0; i < count && i < boundCardLabels.Length; i++)
            {
                Write(ref boundCardLabels[i], At(presetCardLabels, i), presets[i]?.name ?? string.Empty);
                Write(ref boundCardDetails[i], At(presetCardDetails, i), StrategyLabels.PresetSummaryCompact(presets[i]));
            }

            WireCardButtons(count);
            cardCount = count;
        }

        /// <summary>
        /// 3 张卡片本体上的 Button 由场景提供，这里只挂「点我选中」的转发。
        /// 卡片条是横向 ScrollRect：按下不动 = 点击，越过拖拽阈值才变成滑动，
        /// uGUI 的 <c>Selectable</c> 会自己抑制这次 onClick，因此不会被滑动手势误触发。
        /// 幂等：先 Remove 再 Add，并用 <c>cardButtonsWired</c> 挡住重复挂载。
        /// </summary>
        private void WireCardButtons(int count)
        {
            if (cardButtonsWired) return;

            for (int i = 0; i < count; i++)
            {
                var label = At(presetCardLabels, i);
                var button = label ? label.GetComponentInParent<Button>(true) : null;
                if (!button) continue;

                int index = i;
                var action = new UnityEngine.Events.UnityAction(() => PresetSelected?.Invoke(index));
                button.onClick.RemoveListener(action);
                button.onClick.AddListener(action);
                cardActions.Add(action);
            }

            cardButtonsWired = cardActions.Count > 0;
        }

        private static Text At(Text[] array, int index) =>
            array != null && index >= 0 && index < array.Length ? array[index] : null;

        // ------------------------------------------------------------------ 激活态

        /// <summary>
        /// 三卡「3 选 1」激活态：**唯一来源是 <c>P1Snapshot.PresetIndex</c>**
        /// （<see cref="StrategyLabels.ActivePreset"/> 把越界钳到 0=保守）。
        ///
        /// **不写任何颜色**：三档的底色/边框/文字色是用户在场景里手调的，代码只读不写。
        /// 激活线索只用非颜色手段 —— 场景预置的角标子节点 <see cref="presetCardActiveMarks"/>
        /// 的 <c>SetActive</c>，以及卡片的 <c>localScale</c>。两者都缺失时完全 no-op（不补建节点）。
        ///
        /// **首次绑定必须无条件写一次**：<see cref="boundCardActive"/> 是纯脏检查缓存，
        /// 初值全 <c>false</c>；而场景里三张卡的 <c>localScale</c> 初始都是 1。若首次绑定
        /// 也走脏检查，`PresetIndex = 0` 时三张卡会全部读到「不需要写」而保持同样缩放，
        /// 「唯一激活卡」就无从判定（验收用例按缩放取最大值）。因此首帧强制落一次激活态。
        /// </summary>
        private void BindCardActivation(int count, int presetIndex)
        {
            int active = StrategyLabels.ActivePreset(presetIndex, count);

            bool force = !cardActivationBound && count > 0;
            if (count > 0) cardActivationBound = true;

            for (int i = 0; i < boundCardActive.Length; i++)
            {
                bool isActive = i < count && i == active;
                if (!force && boundCardActive[i] == isActive) continue;
                boundCardActive[i] = isActive;

                var mark = At(presetCardActiveMarks, i);
                if (mark) mark.SetActive(isActive);

                var label = At(presetCardLabels, i);
                var card = label ? label.transform.parent : null;
                if (card is RectTransform rect)
                {
                    float scale = isActive ? activeCardScale : inactiveCardScale;
                    rect.localScale = new Vector3(scale, scale, 1f);
                }
            }
        }

        private static GameObject At(GameObject[] array, int index) =>
            array != null && index >= 0 && index < array.Length ? array[index] : null;

        // ------------------------------------------------------------------ 页码提示与吸附

        /// <summary>
        /// 接卡片条页码提示：只写 <c>N/M</c> 文本，上/下一张按钮一律停用（容器与引用保留）。
        /// 字段可空，缺失只告警并跳过，绝不补建节点（AGENTS.md §9）。
        /// </summary>
        private void BindPager() => BindPagerCore(currentStep);

        private void BindPagerCore(int step)
        {
            // 滚动订阅是吸附的唯一位置来源，必须无条件建立（与页码提示是否接线无关）。
            if (!pagerWired) WirePager();

            HidePagerButtons();

            int count = cardCount;

            if (count <= 0)
            {
                // 还没拿到预设（规则未就绪）：不写提示文本。
                return;
            }

            step = Mathf.Clamp(step, 0, count - 1);
            currentStep = step;

            // 定稿布局里 N/M 提示可能还没接：那不是接线缺口，静默跳过即可。
            if (presetHintText)
            {
                string hint = string.Format(CultureInfo.InvariantCulture, HintFormat, step + 1, count);
                Write(ref boundHint, presetHintText, hint);
            }
        }

        /// <summary>
        /// 按键退场：底部改为「磁吸拖动」后上/下一张按钮没有任何调用者，直接 SetActive(false)
        /// 让它们从布局里消失（引用仍保留，所以不会触发场景接线告警）。
        /// </summary>
        private void HidePagerButtons()
        {
            if (pagerButtonsHidden) return;
            pagerButtonsHidden = true;
            if (presetPrevButton) presetPrevButton.gameObject.SetActive(false);
            if (presetNextButton) presetNextButton.gameObject.SetActive(false);
        }

        private void WirePager()
        {
            pagerWired = true;

            if (presetStrip)
            {
                scrollAction = OnStripScrolled;
                presetStrip.onValueChanged.RemoveListener(scrollAction);
                presetStrip.onValueChanged.AddListener(scrollAction);
                // 唯一一次读位置：把订阅时的实际页码带进缓存。
                lastStripPosition = Mathf.Clamp01(presetStrip.horizontalNormalizedPosition);
                hasStripPosition = true;
                currentStep = StepFromPosition(lastStripPosition);
            }

            if (!presetStrip) WarnPager("presetStrip");
        }

        /// <summary>滚动位置变化（手指拖 / ScrollRect 惯性回弹 / 我们自己的赋值）回调。</summary>
        private void OnStripScrolled(Vector2 normalized)
        {
            if (stripSnapping) return;

            lastStripPosition = Mathf.Clamp01(normalized.x);
            hasStripPosition = true;
            stripRestSeconds = 0f;

            currentStep = StepFromPosition(lastStripPosition);
            BindPagerCore(currentStep);
        }

        /// <summary>
        /// 指针是否仍按着。吸附必须只在松手后发生：手指还按着时 ScrollRect 的
        /// <c>onValueChanged</c> 仍会因为触摸拖动而持续触发，此时吸附会把轨道从手指下抢走，
        /// 表现为「滑半格就弹回、选不中」。
        ///
        /// 与 <see cref="PagePager"/> 同一口径：优先 Input System 的 <c>Pointer.current</c>，
        /// 再退到触摸屏 / 鼠标；任何异常按「没按着」处理（宁可早吸附，也不把状态挂死）。
        /// </summary>
        private bool IsPointerPressed()
        {
            try
            {
                var pointer = Pointer.current;
                if (pointer != null) return pointer.press.isPressed;

                var touchscreen = Touchscreen.current;
                if (touchscreen != null)
                {
                    var touches = touchscreen.touches;
                    for (int i = 0; i < touches.Count; i++)
                        if (touches[i].press.isPressed) return true;
                    return false;
                }

                var mouse = Mouse.current;
                if (mouse != null) return mouse.leftButton.isPressed;
                return false;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// 静止检测 + 吸附。卡片条自由拖动，松手后惯性会自然衰减；
        /// 位置停止变化达到 <see cref="snapDelaySeconds"/> 就把最近档位吸附到位并带缓动。
        ///
        /// **按下期间绝不吸附**：手指还在拖着时只把静止计时清零（等价于「仍在动」）。
        /// **提交只在这里发生一次**：<see cref="ResolveSnap"/> 记录待提交档位
        /// 并立刻派发 <see cref="PresetSelected"/>，缓动落地回调不再提交，因此不会双写存档。
        ///
        /// **不读 ScrollRect 位置属性**：归一化位置的 getter 会 `EnsureLayoutHasRebuilt` →
        /// `Canvas.ForceUpdateCanvases()`，每帧读一次等于全局强制重排版，会打断其他页的滚动状态。
        /// 位置只从 <c>onValueChanged</c> 缓存，这里只推进计时器。
        /// </summary>
        private void Update()
        {
            if (!presetStrip) return;

            // 侧拉栏被自己的 handle 收起时收不到任何事件（开合表现完全在 DrawerPanelView 内），
            // 这里只在「开着 → 关了」这一帧补一次落定，避免把选择吞掉。
            SyncDrawerClosed();

            // 吸附缓动期间只推进计时器：到位（或被时长兜底）后解除吸附态，恢复页码联动。
            if (stripSnapping)
            {
                snapElapsed += Time.unscaledDeltaTime;
                if (snapElapsed >= snapSeconds) EndSnap();
                return;
            }

            bool pressed = IsPointerPressed();
            // 新的一次按下 = 一次新的选择尝试：清掉上一次的提交闸门，
            // 否则「Bootstrap 拒绝了一次 ChangePreset」会让该档位永久无法再选。
            if (pressed && !stripDragging) pendingPresetTarget = null;
            bool released = stripDragging && !pressed;
            stripDragging = pressed;

            if (pressed)
            {
                // 手指还在拖：只把静止计时清零（等价于「仍在动」）。
                stripRestSeconds = 0f;
                return;
            }

            if (!ShouldAttemptSnap(pressed, hasStripPosition, cardCount, StripCanScroll())) return;

            // 松手这一刻重新开始算静止时长，避免「拖动中途已经静止很久」的计时把吸附提前触发。
            if (released) stripRestSeconds = 0f;

            if (!HasStripOverflow())
            {
                // 用户恰好停在一页的落点上：没有可吸附的位移，但**仍要提交一次**，
                // 否则「拖到正好一页」这种最常见的操作会永远选不中（用户报的「滑不动」）。
                if (released) CommitPreset(StepFromPosition(lastStripPosition));
                return;
            }

            stripRestSeconds += Time.unscaledDeltaTime;
            if (stripRestSeconds < snapDelaySeconds) return;

            ResolveSnap(lastStripPosition);
        }

        /// <summary>
        /// 是否允许尝试吸附/提交（纯函数，EditMode 可直接断言）。四项同时成立才动：
        /// 指针已松开、有位置缓存、不止一张卡、卡片条真能横向滚。
        ///
        /// **按下期间恒为假**是用户报「滑不动」的核心修复：手指还在拖动时 ScrollRect
        /// 仍在派发 <c>onValueChanged</c>，此时吸附会把轨道抢回当前档位，表现为「永远选不中下一张」。
        /// </summary>
        public static bool ShouldAttemptSnap(bool pointerPressed, bool hasPosition, int cardCount, bool canScroll) =>
            !pointerPressed && hasPosition && cardCount > 1 && canScroll;

        /// <summary>
        /// 吸附缓动收尾：解除吸附态。**不提交**（提交已在 <see cref="ResolveSnap"/> 完成）。
        /// 同时把「已对齐」标记作废：吸附落了新档，下一次 <see cref="Bind"/> 必须能重新对齐到激活档，
        /// 否则拖动后回弹会把窗口留在错的那张卡上。
        /// </summary>
        private void EndSnap()
        {
            stripSnapping = false;
            snapElapsed = 0f;
            aligned = false;
            alignedPreset = -1;
        }

        /// <summary>
        /// 决定并提交吸附目标。松手静止后调用一次：
        /// <list type="number">
        /// <item>目标档位只可能是 0..cardCount-1（<see cref="SnapIndex(float,int,float,float,float)"/>）。</item>
        /// <item>已经在目标档位时也照样 <see cref="CommitPreset"/>：可能与当前展示档不同，不能吞掉。</item>
        /// <item>目标 != 当前展示档位时派发**恰好一次** <see cref="PresetSelected"/>；
        /// 之后由 <see cref="Bind"/> 回写 <see cref="ShownPresetIndex"/>，因此不会二次提交。</item>
        /// </list>
        ///
        /// **量测全程在吸附闸门下**：改 <c>horizontalNormalizedPosition</c> 会同步派发
        /// <c>onValueChanged</c>，闸门没关时 <see cref="OnStripScrolled"/> 会把缓存写成「目标位置」，
        /// 于是下一次静止检测误判「已到位」、提交永久丢失（用户报的「滑不动」根因之一）。
        /// 量完把归一化位置还原成**原来的** <paramref name="position"/>，缓存也只写这个原值。
        /// </summary>
        private void ResolveSnap(float position)
        {
            int pages = cardCount;
            if (pages <= 1) return;

            float contentWidth = StripContentWidth();
            float viewportWidth = StripViewportWidth();
            int target = SnapIndex(position, pages, contentWidth, viewportWidth, CommitThreshold);
            float targetPosition = PageScrollPosition(target, pages, contentWidth, viewportWidth);
            stripRestSeconds = 0f;

            var content = presetStrip.content;
            if (!content) return;

            // 关闸 → 量目标锚点 → 原样还原。闸门必须在**任何合成写入之前**关上：
            // 若量测时它还是 false，合成 onValueChanged 会把缓存改成目标位置，
            // 下一帧就会误判「已到位」而吞掉提交（用户报的「滑不动」根因之一）。
            Vector2 start = content.anchoredPosition;
            stripSnapping = true;
            snapElapsed = 0f;
            presetStrip.horizontalNormalizedPosition = targetPosition;
            Vector2 end = content.anchoredPosition;
            content.anchoredPosition = start;

            // 停惯性：ScrollRect.LateUpdate 在 !m_Dragging 且 velocity 非零时会继续推 content，
            // 与吸附缓动互相拉扯。velocity 归零后它在页内（offset=0）就完全不再动 content。
            presetStrip.StopMovement();

            currentStep = target;
            // 缓存写「落点」而不是拖动位置：uGUI 的 tween 是直接改 anchoredPosition，不会派发
            // onValueChanged，若缓存留在拖动位置，下一帧会再判一次「未对齐」并把轨道拽回去。
            lastStripPosition = targetPosition;
            hasStripPosition = true;
            BindPagerCore(target);
            CommitPreset(target);

            // 已经在目标档位：不需要缓动（`end` 就是当前锚点）。
            if (Mathf.Abs(targetPosition - position) < 0.001f)
            {
                presetStrip.horizontalNormalizedPosition = targetPosition;
                lastStripPosition = targetPosition;
                EndSnap();
                return;
            }

            var activeTween = Tween;
            if (activeTween == null)
            {
                // 没有缓动门面：直接落位，绝不卡在中间（仍在闸门下写，回调不改缓存）。
                presetStrip.horizontalNormalizedPosition = targetPosition;
                lastStripPosition = targetPosition;
                EndSnap();
                return;
            }

            activeTween.MoveTo(content, end, snapSeconds);
        }

        /// <summary>
        /// 是否该为 <paramref name="target"/> 派发一次 <see cref="PresetSelected"/>（纯函数）：
        /// 越界不提交、已与展示档位一致不提交、已经为同一目标提交过（<paramref name="pendingTarget"/>
        /// 非 -1）不提交。其余情况恰好提交一次。
        /// </summary>
        public static bool ShouldCommitPreset(int target, int cardCount, int shownPresetIndex, int pendingTarget) =>
            target >= 0 && target < cardCount && target != shownPresetIndex && pendingTarget != target;

        /// <summary>
        /// 提交一次预设选择。派发后打上待提交闸门，直到 <see cref="Bind"/> 把展示档位
        /// 同步成新值（正常路径）或被新的目标覆盖；这样缓动落地、下一帧静止检测都不会重复提交。
        /// 「已经停在目标档位」也算一次提交：它可能仍与快照里的档位不同（例如拖动后回弹）。
        /// </summary>
        private void CommitPreset(int target)
        {
            int pending = pendingPresetTarget ?? -1;
            if (!ShouldCommitPreset(target, cardCount, ShownPresetIndex, pending)) return;
            pendingPresetTarget = target;
            PresetSelected?.Invoke(target);
        }

        /// <summary>当前位置离吸附落点还有距离（已经停在档位上就不必再吸附一遍）。</summary>
        private bool HasStripOverflow()
        {
            int pages = cardCount;
            if (pages <= 1) return false;

            float contentWidth = StripContentWidth();
            float viewportWidth = StripViewportWidth();
            int snapped = SnapIndex(lastStripPosition, pages, contentWidth, viewportWidth, CommitThreshold);
            float snappedPosition = PageScrollPosition(snapped, pages, contentWidth, viewportWidth);
            return Mathf.Abs(snappedPosition - lastStripPosition) > 0.001f;
        }

        /// <summary>
        /// 当前展示档位 = 「过半吸附」落点。卡片条没有横向余量（content 宽 ≤ 视口宽）时恒为 0：
        /// 否则归一化位置会退化到 0/1，页码会跳到最后一页。
        /// </summary>
        private int StepFromPosition(float position)
        {
            if (cardCount <= 1 || !StripCanScroll()) return 0;
            return SnapIndex(position, cardCount, StripContentWidth(), StripViewportWidth(), CommitThreshold);
        }

        private float StripContentWidth()
        {
            var content = presetStrip ? presetStrip.content : null;
            return content ? content.rect.width : 0f;
        }

        private float StripViewportWidth()
        {
            if (!presetStrip) return 0f;
            var viewport = presetStrip.viewport ? presetStrip.viewport : presetStrip.transform as RectTransform;
            return viewport ? viewport.rect.width : 0f;
        }

        /// <summary>
        /// 卡片条是否真的能横向滚。复用外层 pager 的同一判据
        /// <see cref="PagePagerMath.ShouldScrollTakeHorizontal"/>：content 宽 ≤ 视口宽时
        /// 横向手势会回给外层翻页，这里也就没有可吸附的档位。
        /// </summary>
        private bool StripCanScroll()
        {
            if (!presetStrip) return false;
            var content = presetStrip.content;
            var viewport = presetStrip.viewport ? presetStrip.viewport : presetStrip.transform as RectTransform;
            return PagePagerMath.ShouldScrollTakeHorizontal(true,
                content ? content.rect.width : 0f,
                viewport ? viewport.rect.width : 0f);
        }

        /// <summary>
        /// 侧拉栏由它自己的 handle 收起时视图收不到任何回调：这里只在「开着 → 关了」的
        /// 那一帧把未完成的拖动落定一次，之后完全 no-op（不能每帧提交）。
        /// </summary>
        private void SyncDrawerClosed()
        {
            bool open = drawer && drawer.IsOpen;
            bool justClosed = drawerWasOpen && !open;
            drawerWasOpen = open;
            if (justClosed) FlushPendingSnap();
        }

        /// <summary>
        /// 侧拉栏收起时解析掉一次未完成的拖动：按当前位置**提交一次**（用户的手势不该被吞掉），
        /// 并停掉吸附计时。由 Bootstrap 在关闭侧拉栏时调用；空闲时完全 no-op。
        /// </summary>
        public void FlushPendingSnap()
        {
            bool midDrag = stripDragging || stripSnapping;
            stripDragging = false;
            stripSnapping = false;
            stripRestSeconds = 0f;
            snapElapsed = 0f;

            if (!midDrag || !hasStripPosition || cardCount <= 1 || !StripCanScroll()) return;
            CommitPreset(StepFromPosition(lastStripPosition));
        }

        /// <summary>
        /// 停用时**干净取消**未完成的吸附：清计时、清吸附态、解除缓动，绝不把
        /// <c>stripSnapping</c> 或一个跑着的 tween 带到禁用/销毁的对象上。
        /// 这里不提交：停用多半是整页拆卸（切档/卸载），提交会变成一次幽灵存档写。
        /// 只用**已解析**的 tween 缓存，绝不在这里触发解析（解析失败会告警，污染拆卸路径）。
        /// </summary>
        private void CancelPendingSnap()
        {
            // 只在**已解析**的缓存上取消，绝不在这里触发解析（失败会告警，污染拆卸路径）。
            // 门面对象可能随场景一起销毁，取消失败按「已无缓动」处理。
            if (tween != null && presetStrip && presetStrip.content)
            {
                try { tween.KillAll(presetStrip.content); }
                catch (Exception) { /* 门面已销毁：没有缓动可取消 */ }
            }

            stripDragging = false;
            stripSnapping = false;
            stripRestSeconds = 0f;
            snapElapsed = 0f;
        }

        private void OnDisable()
        {
            CancelPendingSnap();
            UnwirePager();
            UnwireAutoAdvance();
            hasStripPosition = false;
            aligned = false;
            alignedPreset = -1;
        }

        private void OnDestroy() => UnwirePager();

        /// <summary>解绑所有事件，避免重载/销毁后监听器残留（滚动条会持有本对象）。</summary>
        private void UnwirePager()
        {
            if (!pagerWired) return;
            pagerWired = false;

            if (presetStrip && scrollAction != null) presetStrip.onValueChanged.RemoveListener(scrollAction);

            scrollAction = null;
        }

        private void WarnPager(string field)
        {
            if (warnedPager) return;
            warnedPager = true;
            GameLog.Warn(LogCategory.UI,
                $"[StrategyPanelView] 场景缺少页码提示引用「{field}」，卡片条页码提示已跳过。");
        }

        /// <summary>
        /// 脏检查写入：<paramref name="cache"/> 与 <paramref name="text"/> 相同则完全不动节点。
        /// <paramref name="text"/> 为空时只更新缓存，不写。
        /// </summary>
        private static void Write(ref string cache, Text text, string value)
        {
            if (text && cache != value) text.text = value;
            cache = value;
        }

        private void WarnMissing(string field)
        {
            if (warned) return;
            warned = true;
            GameLog.Warn(LogCategory.UI,
                $"[StrategyPanelView] 场景缺少序列化引用「{field}」，对应部分已停用。");
        }
    }
}
