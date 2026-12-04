using System;
using System.Collections.Generic;
using System.Globalization;
using ExpeditionAnew.Core;
using ExpeditionAnew.Data;
using UnityEngine;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 右侧策略侧拉栏（<c>RightPanel</c>）的**纯写入器**：把当前预设、继续概率、决策理由
    /// 与 5 个策略上限写进场景里已有的 Text / 卡片，并把点击翻译成事件交给 Bootstrap。
    ///
    /// 布局（由场景决定，本类不摆位置）：
    ///   MidPanel —— 预设名 + 继续概率 + 理由 + 5 个策略值；
    ///   BtmPanel —— 3 张预设卡片（横向 <see cref="ScrollRect"/> 卡片条里的标题 + 摘要）。
    ///
    /// 卡片条**不复用 <see cref="PagePager"/>**：外层 pager 每帧轮询指针并独占 track、回弹与
    /// CanvasGroup 过渡，同一个组件兼任内层卡片条会与外层翻页抢手势、抢动画。因此卡片条是
    /// 场景里的普通 <see cref="ScrollRect"/>，外层 pager 通过
    /// <see cref="PagePager.GestureOwner.HorizontalScroll"/> 分支在横向让路（见 PagePagerMath）。
    ///
    /// **不构造任何可见对象**（AGENTS.md §9）：所有节点由场景提供，缺引用时
    /// <see cref="GameLog.Warn"/> 一次并跳过该项，绝不补建。
    /// 数值只读 <see cref="RetreatPreset"/> / <see cref="PolicyLimits"/>，本类不持有任何平衡常量。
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

        [Tooltip("5 个策略值，顺序：maxDepth / minHealth / maxHealth / maxPickupPriority / maxSpareGear。")]
        [SerializeField] private Text[] policyValueTexts = new Text[5];

        [Header("BtmPanel：决策方案")]
        [Tooltip("BtmPanel 内的横向卡片条（ScrollRect）。为空时只写卡片文本，不处理滑动。")]
        [SerializeField] private ScrollRect presetStrip;

        [Tooltip("3 张卡片的标题。")]
        [SerializeField] private Text[] presetCardLabels = new Text[3];

        /// <summary>3 张卡片的摘要（可空）。</summary>
        [SerializeField] private Text[] presetCardDetails = new Text[3];

        [Header("BtmPanel 翻页提示（可空；缺失时告警并跳过）")]
        [Tooltip("当前页码，例「1/3」。")]
        [SerializeField] private Text presetHintText;

        [Tooltip("上一张卡片按钮（首张时 interactable=false）。")]
        [SerializeField] private Button presetPrevButton;

        [Tooltip("下一张卡片按钮（末张时 interactable=false）。")]
        [SerializeField] private Button presetNextButton;

        private readonly List<UnityEngine.Events.UnityAction> cardActions = new();
        private bool cardButtonsWired;
        private bool warned;
        private bool warnedPager;

        private UnityEngine.Events.UnityAction prevAction;
        private UnityEngine.Events.UnityAction nextAction;
        private UnityEngine.Events.UnityAction<Vector2> scrollAction;

        private const string HintFormat = "{0}/{1}";

        private int cardCount;
        private bool pagerWired;
        private string boundHint;
        private int currentStep;

        // ---- 脏检查缓存：内容没变就不写 Text（Text.text setter 会触发 SetVerticesDirty）----
        private string boundPresetName;
        private string boundProbability;
        private string boundReason;
        private readonly string[] boundPolicy = new string[5];
        private readonly string[] boundCardLabels = new string[3];
        private readonly string[] boundCardDetails = new string[3];

        /// <summary>用户点了第 index 张预设卡片（0 基）。</summary>
        public event Action<int> PresetSelected;

        /// <summary>当前展示的预设下标（-1 = 还没 Bind 过）。</summary>
        public int ShownPresetIndex { get; private set; } = -1;

        /// <summary>当前展示的继续概率（0..1）。</summary>
        public float ShownProbability { get; private set; }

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
        ///
        /// **脏检查**：组合根每帧都会调本方法，但只有内容真正变化时才写 <c>Text.text</c>
        /// （setter 会触发 <c>SetVerticesDirty</c>，白跑一遍重建）。
        /// </summary>
        public void Bind(IReadOnlyList<RetreatPreset> presets, PolicyLimits limits, int presetIndex,
            string reason, float probability, int pickupPriority = 0)
        {
            ShownPresetIndex = presetIndex;
            ShownProbability = probability;

            var preset = presets != null && presetIndex >= 0 && presetIndex < presets.Count
                ? presets[presetIndex]
                : null;

            Write(ref boundPresetName, presetNameText, preset != null ? preset.name : string.Empty);
            Write(ref boundProbability, probabilityText, FormatProbability(probability));
            Write(ref boundReason, reasonText, reason ?? string.Empty);

            BindPolicy(preset, limits, pickupPriority);
            BindCards(presets);
            BindPager();
        }

        /// <summary>概率文案：四舍五入到整数百分比，例 <c>68%</c>。</summary>
        public static string FormatProbability(float probability) =>
            string.Format(CultureInfo.InvariantCulture, ProbabilityFormat, Mathf.RoundToInt(Mathf.Clamp01(probability) * 100f));

        // ------------------------------------------------------------------ 内部

        private void BindPolicy(RetreatPreset preset, PolicyLimits limits, int pickupPriority)
        {
            if (policyValueTexts == null) return;

            int depth = preset?.maxDepth ?? 0;
            int retreat = preset?.healthLine ?? 0;
            int medicine = preset?.medicineLine ?? 0;
            int spare = preset?.spareGear ?? 0;

            // 顺序固定：maxDepth / minHealth / maxHealth / maxPickupPriority / maxSpareGear。
            string[] values =
            {
                depth.ToString(CultureInfo.InvariantCulture),
                retreat.ToString(CultureInfo.InvariantCulture),
                medicine.ToString(CultureInfo.InvariantCulture),
                Mathf.Clamp(pickupPriority, 0, limits?.maxPickupPriority ?? 0).ToString(CultureInfo.InvariantCulture),
                spare.ToString(CultureInfo.InvariantCulture)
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
                Write(ref boundCardDetails[i], At(presetCardDetails, i), Summary(presets[i]));
            }

            WireCardButtons(count);
            cardCount = count;
        }

        /// <summary>卡片摘要：一行说明这套预设的取向（数值全部来自预设本身）。</summary>
        private static string Summary(RetreatPreset preset) =>
            preset == null ? string.Empty : FormatProbability((float)preset.threshold);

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

        // ------------------------------------------------------------------ 翻页提示

        /// <summary>
        /// 接卡片条翻页提示：页码文本 + 上/下一张按钮。全部字段可空，缺失只告警并跳过，
        /// 绝不补建节点（AGENTS.md §9）。
        ///
        /// 当前页**只在事件里推进**：订阅 <see cref="ScrollRect.onValueChanged"/> 时读一次位置，
        /// 之后由回调与点按改写 <see cref="currentStep"/>；<see cref="Bind"/> 每帧调用本方法时
        /// 直接用缓存值，不每帧读 <c>horizontalNormalizedPosition</c>。
        /// </summary>
        private void BindPager() => BindPagerCore(currentStep);

        private void BindPagerCore(int step)
        {
            // 三个新字段全部可空：都没接时告警一次并整块跳过（不订阅滚动、不补建节点）。
            if (!presetHintText && !presetPrevButton && !presetNextButton)
            {
                WarnPager("presetHintText / presetPrevButton / presetNextButton");
                return;
            }

            if (!pagerWired) WirePager();

            int count = cardCount;

            if (count <= 0)
            {
                // 还没拿到预设（规则未就绪）：不写提示文本，按钮一律置灰。
                if (presetPrevButton) presetPrevButton.interactable = false;
                if (presetNextButton) presetNextButton.interactable = false;
                return;
            }

            step = Mathf.Clamp(step, 0, count - 1);
            currentStep = step;

            if (presetHintText)
            {
                string hint = string.Format(CultureInfo.InvariantCulture, HintFormat, step + 1, count);
                Write(ref boundHint, presetHintText, hint);
            }

            // 首/尾置灰而不是隐藏：隐藏会让按钮行布局跳动，置灰还能保留可点区域与视觉节奏。
            // 卡片条没有横向余量（content 宽 ≤ 视口宽）时也一律置灰，此时没有可翻的页。
            bool canPage = count > 1 && StripCanScroll();
            if (presetPrevButton) presetPrevButton.interactable = canPage && step > 0;
            if (presetNextButton) presetNextButton.interactable = canPage && step < count - 1;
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
                currentStep = StepFromPosition();
            }

            if (presetPrevButton)
            {
                prevAction = () => StepPage(-1);
                presetPrevButton.onClick.RemoveListener(prevAction);
                presetPrevButton.onClick.AddListener(prevAction);
            }
            else WarnPager("presetPrevButton");

            if (presetNextButton)
            {
                nextAction = () => StepPage(1);
                presetNextButton.onClick.RemoveListener(nextAction);
                presetNextButton.onClick.AddListener(nextAction);
            }
            else WarnPager("presetNextButton");

            if (!presetHintText) WarnPager("presetHintText");
            if (!presetStrip) WarnPager("presetStrip");
        }

        /// <summary>滚动位置变化（手指拖 / ScrollRect 惯性回弹 / 我们自己的赋值）回调。</summary>
        private void OnStripScrolled(Vector2 _)
        {
            currentStep = StepFromPosition();
            BindPagerCore(currentStep);
        }

        /// <summary>
        /// 当前页 = 卡片条归一化位置按「卡片数 - 1」均分后的最近整数。
        /// 卡片等宽时这与「一张卡一页」等价，且不需要知道卡片实际像素宽度。
        /// 卡片条没有横向余量（content 宽 ≤ 视口宽）时恒为 0：否则归一化位置会
        /// 退化到 0/1，页码会跳到最后一页。
        /// </summary>
        private int StepFromPosition()
        {
            int count = cardCount;
            if (count <= 1 || !StripCanScroll()) return 0;

            float pos = Mathf.Clamp01(presetStrip.horizontalNormalizedPosition);
            return Mathf.Clamp(Mathf.RoundToInt(pos * (count - 1)), 0, count - 1);
        }

        /// <summary>
        /// 卡片条是否真的能横向滚。复用外层 pager 的同一判据
        /// <see cref="PagePagerMath.ShouldScrollTakeHorizontal"/>：content 宽 ≤ 视口宽时
        /// 横向手势会回给外层翻页，这里也就没有「上一张/下一张」可翻。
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

        /// <summary>上/下一张：直接设归一化位置，交给 ScrollRect 自己的 <c>onValueChanged</c> 回写提示。</summary>
        private void StepPage(int delta)
        {
            if (cardCount <= 1 || !StripCanScroll()) return;

            int next = Mathf.Clamp(currentStep + delta, 0, cardCount - 1);
            presetStrip.horizontalNormalizedPosition = next / (float)(cardCount - 1);
            BindPagerCore(next);
        }

        private void OnDisable() => UnwirePager();

        private void OnDestroy() => UnwirePager();

        /// <summary>解绑所有事件，避免重载/销毁后监听器残留（滚动条会持有本对象）。</summary>
        private void UnwirePager()
        {
            if (!pagerWired) return;
            pagerWired = false;

            if (presetStrip && scrollAction != null) presetStrip.onValueChanged.RemoveListener(scrollAction);
            if (presetPrevButton && prevAction != null) presetPrevButton.onClick.RemoveListener(prevAction);
            if (presetNextButton && nextAction != null) presetNextButton.onClick.RemoveListener(nextAction);

            scrollAction = null;
            prevAction = null;
            nextAction = null;
        }

        private void WarnPager(string field)
        {
            if (warnedPager) return;
            warnedPager = true;
            GameLog.Warn(LogCategory.UI,
                $"[StrategyPanelView] 场景缺少翻页提示引用「{field}」，卡片条翻页提示已跳过。");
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
