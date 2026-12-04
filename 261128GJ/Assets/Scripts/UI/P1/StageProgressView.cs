using System.Globalization;
using ExpeditionAnew.Data;
using UnityEngine;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 关卡进度块：上行「远征 #03」+ 5 个进度符号，下行 5 个关卡标签（<c>1-1</c>…<c>1-5</c>）。
    ///
    /// **纯写入器**：所有节点由场景提供（AGENTS.md §9）。本类只做赋值、<c>SetActive</c>、
    /// 改颜色、改 <c>localScale</c>。缺引用时 <see cref="GameLog.Error"/> 一次并跳过该层表现，
    /// 绝不运行时建节点。
    ///
    /// **解耦**：本类不轮询 <see cref="Gameplay.ExpeditionGame"/>，只在
    /// <see cref="Apply(in P1View.P1Snapshot)"/> 被调用时读快照；<c>Update</c> 只跑插值。
    /// 数据来源是 <c>P1View.RefreshFromState</c>（<c>GameBootstrapper.Refresh</c> 每帧按签名变更推送）。
    ///
    /// **状态机**：<see cref="State"/> 只在这个 <c>Apply</c> 里迁移。
    /// 相邻切关（|Δ|≤1 且同 depth）走过渡；跨格跳变 / 换层 / 首帧 / 重新显示一律瞬时。
    ///
    /// 文案刻意不含「第」「大关」「房间」等修饰词：关卡就是 <c>大关-小关</c> 的纯编号，
    /// 远征序号就是 <c>远征 #NN</c>。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StageProgressView : MonoBehaviour
    {
        /// <summary>进度格数量：与规则里的 5 个房间一一对应。</summary>
        public const int CellCount = 5;

        private const float PulsePeriod = 1.4f;
        private const float PulseAmplitude = .25f;
        private const float SymbolBounceSeconds = .25f;
        private const float SymbolBouncePeak = 1.6f;
        private const float LabelPulseSeconds = .2f;
        private const float LabelPulsePeak = 1.15f;

        private const string LoopFormat = "远征 #{0:00}";
        private const string LabelFormat = "{0}-{1}";

        [Header("场景节点（禁止运行时创建）")]
        [Tooltip("「远征 #03」编号文本，挂在 StageBar 内部左上。")]
        [SerializeField] private Text loopLabel;

        [Tooltip("5 个进度符号，按房间顺序 1..5。")]
        [SerializeField] private Text[] symbolLabels = new Text[CellCount];

        [Tooltip("5 个关卡标签（1-1…1-5），按房间顺序。")]
        [SerializeField] private Text[] stageLabels = new Text[CellCount];

        [Tooltip("4 个分隔短线，可为空。")]
        [SerializeField] private Text[] dashLabels = new Text[CellCount - 1];

        [Header("文案")]
        [Tooltip("未挑战符号。")]
        [SerializeField] private string pendingSymbol = "o";
        [Tooltip("进行中符号。")]
        [SerializeField] private string activeSymbol = "O";
        [Tooltip("已完成符号。")]
        [SerializeField] private string doneSymbol = "●";
        [Tooltip("首领符号。")]
        [SerializeField] private string bossSymbol = "*";
        [Tooltip("分隔短线。")]
        [SerializeField] private string dashSymbol = "-";

        [Header("缩放（当前关卡放大，其余缩小）")]
        [Tooltip("非当前关卡标签/符号的缩放。")]
        [SerializeField] private float inactiveScale = StageTransitionMath.DefaultInactiveScale;

        [Tooltip("当前关卡（Active）标签/符号的缩放。场景里第一个格已摆成该值的样张。")]
        [SerializeField] private float activeScale = StageTransitionMath.DefaultActiveScale;

        [Tooltip("分隔短线（-）的缩放。短横不是关卡，不随 Active 放大，也不参与过渡。")]
        [SerializeField] private float dashScale = StageTransitionMath.DefaultDashScale;

        [Header("过渡（相邻切关才播）")]
        [Tooltip("旧格缩小 / 新格放大的时长（秒）。")]
        [SerializeField] private float transitionSeconds = StageTransitionMath.DefaultTransitionSeconds;

        [Tooltip("新格回弹的过冲倍率（1.09 ≈ 0.75 → 0.82）。1 = 不回弹。")]
        [SerializeField] private float overshootFactor = StageTransitionMath.DefaultOvershootFactor;

        [Tooltip("新格回弹的总时长（秒），应 >= transitionSeconds。")]
        [SerializeField] private float overshootSeconds = StageTransitionMath.DefaultOvershootSeconds;

        [Header("颜色（默认取自 UiTheme 三态令牌，勿在代码里另起一套）")]
        [SerializeField] private Color pendingColor = UiTheme.StagePending;
        [SerializeField] private Color activeColor = UiTheme.StageActive;
        [SerializeField] private Color doneColor = UiTheme.StageDone;
        [SerializeField] private Color bossColor = new Color32(0xe6, 0xc8, 0x83, 0xff);
        [SerializeField] private Color loopColor = new Color32(0x9a, 0xa0, 0xa9, 0xff);
        [SerializeField] private Color dashColor = UiTheme.StagePending;

        private readonly StageCellState[] cells = new StageCellState[CellCount];
        private readonly float[] symbolBounceAt = new float[CellCount];
        private readonly float[] labelBounceAt = new float[CellCount];

        private bool warnedMissingNodes;
        private bool running;
        private int activeIndex = -1;
        private int shownRoom;
        private bool shownAtGate;
        private int shownDepth;
        private bool hasSnapshot;
        private StageProgressLook appliedLook;
        private bool hasAppliedLook;

        // ---- 过渡状态机（只在 Apply 里迁移，Update 只读它做插值）----

        /// <summary>当前可视状态。</summary>
        public StageProgressVisualState State { get; private set; } = StageProgressVisualState.Idle;

        /// <summary>上一次的当前格（-1 表示还没有）。</summary>
        public int LastActiveIndex => activeIndex;

        /// <summary>是否有过渡正在播放（<see cref="State"/> == Transitioning）。</summary>
        public bool IsAnimating => State == StageProgressVisualState.Transitioning;

        /// <summary>最近一次**真正落地**到画面的视觉输入（幂等 no-op 不更新）。</summary>
        public StageProgressLook AppliedLook => appliedLook;

        /// <summary>
        /// 视觉刷新次数：只有真正写节点（文案/颜色/缩放/状态迁移）才 +1。
        /// 幂等 no-op 不增加，供测试与调试证明「无关卡变化时不重放动画」。
        /// </summary>
        public int RefreshCount { get; private set; }

        private int transitionFromIndex = -1;
        private int transitionToIndex = -1;
        private float transitionStart;

        /// <summary>第 <paramref name="index"/> 格的判定状态（供测试/调试读取）。</summary>
        public StageCellState CellState(int index) =>
            index >= 0 && index < CellCount ? cells[index] : StageCellState.Pending;

        /// <summary>第 <paramref name="index"/> 格当前显示的符号。</summary>
        public string CellSymbol(int index) =>
            index >= 0 && index < CellCount && SymbolAt(index) ? SymbolAt(index).text : string.Empty;

        /// <summary>第 <paramref name="index"/> 格当前文字颜色。</summary>
        public Color CellColor(int index) =>
            index >= 0 && index < CellCount && SymbolAt(index) ? SymbolAt(index).color : Color.clear;

        /// <summary>第 <paramref name="index"/> 个关卡标签的文案，例 <c>2-3</c>。</summary>
        public string LabelText(int index) =>
            index >= 0 && index < CellCount && LabelAt(index) ? LabelAt(index).text : string.Empty;

        /// <summary>上行左侧的编号文案，例 <c>远征 #03</c>。</summary>
        public string LoopLabel => loopLabel ? loopLabel.text : string.Empty;

        /// <summary>整块当前是否可见（远征进行中才显示）。</summary>
        public bool IsShown
        {
            get
            {
                if (loopLabel) return loopLabel.gameObject.activeInHierarchy;
                var symbol = SymbolAt(0);
                return symbol && symbol.gameObject.activeInHierarchy;
            }
        }

        /// <summary>
        /// 整块显隐的统一入口。**必须同时**管 <c>loopLabel</c> —— 用户把它放在了
        /// <c>Progress</c> 的**兄弟**节点（`StageBar/LoopLabel` 而非 `StageBar/Progress/LoopLabel`），
        /// 只关自己会出现「没有进度符号但还挂着远征编号」的错位。
        ///
        /// 关闭时**不改缩放**也不清状态；下次 <see cref="Apply"/> 会按当前状态走瞬时（不复用上次过渡）。
        /// </summary>
        public void SetVisible(bool on)
        {
            SetGroupActive(on);
            if (on) return;

            // 关掉时打断进行中的过渡，避免重新显示时停在中间帧。
            // 注意：状态重置必须先于任何提前 return（SetGroupActive 在缺引用时会直接返回）。
            State = StageProgressVisualState.Idle;
            transitionFromIndex = -1;
            transitionToIndex = -1;
            hasSnapshot = false;
            hasAppliedLook = false;
            activeIndex = -1;
        }

        /// <summary>
        /// 按快照刷新。这是**唯一**的状态入口（解耦：本类不轮询游戏状态）。
        ///
        /// **幂等**：先按 <see cref="StageProgressLook"/> 比对「视觉相关字段」；与上次已应用的
        /// 完全相同则整段 no-op（不重置状态机、不启 tween、不写 scale）。战斗中血量每帧变化会
        /// 让组合根每帧重新 <c>Apply</c>，没有这层拦截就会把关卡没变时的回弹/过渡反复重播。
        ///
        /// 真正需要刷新时才迁移 <see cref="State"/>：
        /// <see cref="StageProgressVisualState.Idle"/> → <c>Entering</c>（首帧）；
        /// 相邻切关 → <c>Transitioning</c>；跨格跳变 / 换层 → 直接 <c>Settled</c>（瞬时）。
        /// </summary>
        public void Apply(in P1View.P1Snapshot snapshot)
        {
            if (!snapshot.Running)
            {
                running = false;
                SetGroupActive(false);
                hasSnapshot = false;
                hasAppliedLook = false;
                activeIndex = -1;
                State = StageProgressVisualState.Idle;
                return;
            }

            int depth = Mathf.Max(1, snapshot.Floor);
            int newIndex = snapshot.AtGate || snapshot.Room >= CellCount - 1
                ? CellCount - 1
                : Mathf.Max(0, snapshot.Room);

            var look = new StageProgressLook(
                Mathf.Max(1, snapshot.ExpeditionCount), depth, Mathf.Max(0, snapshot.Room), snapshot.AtGate);

            // 守卫：只由上面这些字段决定画面。相同输入重复 Apply 必须完全 no-op，
            // 否则战斗中每次掉血都会把「轻回弹」重放一遍（进度块看起来一直在跳舞）。
            if (hasSnapshot && hasAppliedLook && appliedLook.EquivalentTo(look))
            {
                running = true;
                return;
            }

            running = true;
            SetGroupActive(true);

            bool hasOld = hasSnapshot;
            int oldIndex = activeIndex;
            int oldDepth = shownDepth;

            bool transition = StageTransitionMath.ShouldTransition(
                oldIndex, newIndex, oldDepth, depth, hasOld);

            // 状态落地：文案/颜色/基准缩放都**瞬时**写（颜色不做插值）。
            WriteCells(snapshot, depth, newIndex);

            if (transition)
            {
                // 过渡：只在缩放上做插值，起点是旧布局的基准值。
                transitionFromIndex = oldIndex;
                transitionToIndex = newIndex;
                transitionStart = Time.unscaledTime;
                State = StageProgressVisualState.Transitioning;
            }
            else
            {
                // 瞬时：直接落到最终缩放（首帧 / 跨格 / 换层 / 重新显示）。
                transitionFromIndex = -1;
                transitionToIndex = -1;
                ApplyFinalScales();

                State = hasOld
                    ? StageProgressVisualState.Settled
                    : StageProgressVisualState.Entering;

                // Entering 只标记「首次落地」，同一次 Apply 内即视为稳定。
                if (State == StageProgressVisualState.Entering) State = StageProgressVisualState.Settled;

                // 首次 / 瞬时切换也播一次轻回弹，避免显得死板（用户说的「几个小动效」）。
                if (hasOld) BounceCell(newIndex);
            }

            activeIndex = newIndex;
            shownRoom = snapshot.Room;
            shownAtGate = snapshot.AtGate;
            shownDepth = depth;
            hasSnapshot = true;
            appliedLook = look;
            hasAppliedLook = true;
            RefreshCount++;
        }

        /// <summary>把 5 格的文案 / 颜色 / 基准缩放一次性写入（颜色不做插值）。</summary>
        private void WriteCells(in P1View.P1Snapshot snapshot, int depth, int newIndex)
        {
            if (loopLabel)
            {
                loopLabel.enabled = true;
                loopLabel.color = loopColor;
                loopLabel.text = string.Format(CultureInfo.InvariantCulture, LoopFormat,
                    Mathf.Max(1, snapshot.ExpeditionCount));
            }

            for (int i = 0; i < CellCount; i++)
            {
                var state = StageProgressState.Resolve(i, snapshot.Room, snapshot.AtGate);
                cells[i] = state;

                var symbol = SymbolAt(i);
                if (symbol)
                {
                    symbol.enabled = true;
                    symbol.text = SymbolFor(i, state);
                    symbol.color = SymbolColorFor(i, state);
                }

                var label = LabelAt(i);
                if (label)
                {
                    label.enabled = true;
                    label.text = string.Format(CultureInfo.InvariantCulture, LabelFormat, depth, i + 1);
                    label.color = LabelColorFor(i, state);
                    // 只在「当前格」加粗，且不改变字号（字号归场景，代码不覆盖）。
                    label.fontStyle = i == newIndex && state == StageCellState.Active
                        ? FontStyle.Bold
                        : FontStyle.Normal;
                }

                var dash = DashAt(i);
                if (dash)
                {
                    dash.enabled = true;
                    dash.text = dashSymbol;
                    dash.color = dashColor;
                    // 短线不是关卡：永远小，也不参与过渡。
                    ApplyScale(DashRect(i), dashScale);
                }
            }
        }

        /// <summary>把所有格直接落到最终基准缩放（瞬时路径）。</summary>
        private void ApplyFinalScales()
        {
            for (int i = 0; i < CellCount; i++)
            {
                float scale = ScaleForState(cells[i], inactiveScale, activeScale);
                ApplyScale(SymbolRect(i), scale);
                ApplyScale(LabelRect(i), scale);
            }
        }

        /// <summary>给某一格播一次轻回弹（乘在基准之上，不覆盖基准）。</summary>
        private void BounceCell(int index)
        {
            if (index < 0 || index >= CellCount) return;
            float now = Time.unscaledTime;
            symbolBounceAt[index] = now;
            labelBounceAt[index] = now;
        }

        private void Update()
        {
            if (!running || !hasSnapshot) return;

            float now = Time.unscaledTime;
            float pulse = 1f + PulseAmplitude * (.5f + .5f * Mathf.Sin(now * Mathf.PI * 2f / PulsePeriod));

            bool transitioning = State == StageProgressVisualState.Transitioning;
            float transitionProgress = transitioning
                ? Mathf.Clamp01((now - transitionStart) / Mathf.Max(0.01f, transitionSeconds))
                : 1f;
            float overshootT = transitioning
                ? Mathf.Clamp01((now - transitionStart) / Mathf.Max(0.01f, overshootSeconds))
                : 1f;

            if (transitioning && overshootT >= 1f)
            {
                // 过渡结束：落回最终基准，回到稳定态。
                State = StageProgressVisualState.Settled;
                transitionFromIndex = -1;
                transitionToIndex = -1;
                ApplyFinalScales();
                return;
            }

            for (int i = 0; i < CellCount; i++)
            {
                float symbolBase = ResolveTransitionScale(i, transitionProgress, overshootT, transitioning);
                float symbolFactor = 1f;

                if (i == activeIndex && cells[i] == StageCellState.Active) symbolFactor *= pulse;

                float symbolProgress = Progress(now, symbolBounceAt[i], SymbolBounceSeconds);
                if (symbolProgress >= 0f)
                    symbolFactor *= Mathf.Lerp(SymbolBouncePeak, 1f, EaseOutBack(symbolProgress));

                ApplyScale(SymbolRect(i), symbolBase * symbolFactor);

                float labelBase = ResolveTransitionScale(i, transitionProgress, overshootT, transitioning);
                float labelProgress = Progress(now, labelBounceAt[i], LabelPulseSeconds);
                float labelFactor = labelProgress < 0f
                    ? 1f
                    : Mathf.Lerp(LabelPulsePeak, 1f, Mathf.SmoothStep(0f, 1f, labelProgress));
                ApplyScale(LabelRect(i), labelBase * labelFactor);

                // 短线不参与任何动画，基准恒为 dashScale。
                ApplyScale(DashRect(i), dashScale);
            }
        }

        /// <summary>
        /// 某格在过渡中的缩放：旧格 <c>active→inactive</c>、新格 <c>inactive→峰值→active</c>、
        /// 其余格恒为自身基准。非过渡态直接返回基准。
        /// </summary>
        private float ResolveTransitionScale(int index, float shrinkT, float overshootT, bool transitioning)
        {
            float baseScale = ScaleForState(cells[index], inactiveScale, activeScale);
            if (!transitioning) return baseScale;

            if (index == transitionFromIndex)
                return StageTransitionMath.ShrinkScale(activeScale, inactiveScale, shrinkT);

            if (index == transitionToIndex)
            {
                float peak = StageTransitionMath.PeakFor(activeScale, overshootFactor);
                return StageTransitionMath.OvershootScale(inactiveScale, peak, activeScale, overshootT);
            }

            return baseScale;
        }

        /// <summary>
        /// 某格在其状态下应有的**基准**缩放（回弹/脉动在这个基准之上乘系数，绝不覆盖它）。
        /// 纯函数，便于 EditMode 断言。
        /// </summary>
        public static float ScaleForState(StageCellState state, float inactive, float active) =>
            state == StageCellState.Active ? active : inactive;

        /// <summary>当前格的基准缩放（供 Update 与测试读取）。</summary>
        public float BaseScaleFor(int index) =>
            ScaleForState(CellState(index), inactiveScale, activeScale);

        /// <summary>分隔短线的基准缩放（与关卡状态无关）。</summary>
        public float DashScale => dashScale;

        private Text SymbolAt(int index)
        {
            if (symbolLabels == null || index < 0 || index >= symbolLabels.Length) return null;
            var symbol = symbolLabels[index];
            if (!symbol && !warnedMissingNodes) WarnMissing();
            return symbol;
        }

        private Text LabelAt(int index)
        {
            if (stageLabels == null || index < 0 || index >= stageLabels.Length) return null;
            var label = stageLabels[index];
            if (!label && !warnedMissingNodes) WarnMissing();
            return label;
        }

        private Text DashAt(int index)
        {
            if (dashLabels == null || index < 0 || index >= dashLabels.Length) return null;
            return dashLabels[index];
        }

        private RectTransform SymbolRect(int index)
        {
            var symbol = SymbolAt(index);
            return symbol ? (RectTransform)symbol.transform : null;
        }

        private RectTransform LabelRect(int index)
        {
            var label = LabelAt(index);
            return label ? (RectTransform)label.transform : null;
        }

        private RectTransform DashRect(int index)
        {
            var dash = DashAt(index);
            return dash ? (RectTransform)dash.transform : null;
        }

        /// <summary>
        /// 整块显隐：只切已有节点，不建节点。缺全部引用时不报错（那就是「没接进度块」）。
        /// </summary>
        private void SetGroupActive(bool show)
        {
            bool any = loopLabel;
            for (int i = 0; i < CellCount && !any; i++) any = SymbolAt(i) || LabelAt(i);
            if (!any)
            {
                WarnMissing();
                return;
            }

            if (loopLabel && loopLabel.gameObject.activeSelf != show) loopLabel.gameObject.SetActive(show);
            for (int i = 0; i < CellCount; i++)
            {
                var symbol = SymbolAt(i);
                if (symbol && symbol.gameObject.activeSelf != show) symbol.gameObject.SetActive(show);
                var label = LabelAt(i);
                if (label && label.gameObject.activeSelf != show) label.gameObject.SetActive(show);
                var dash = DashAt(i);
                if (dash && dash.gameObject.activeSelf != show) dash.gameObject.SetActive(show);
            }
        }

        private void WarnMissing()
        {
            if (warnedMissingNodes) return;
            warnedMissingNodes = true;
            GameLog.Error(LogCategory.UI,
                "[StageProgressView] 场景节点引用缺失（loopLabel / symbolLabels / stageLabels）。" +
                "请在 StageBar 内建好进度块并接线，本块已跳过表现。");
        }

        private string SymbolFor(int index, StageCellState state) =>
            StageProgressState.Glyph(index, CellCount, state,
                new StageGlyphs(pendingSymbol, activeSymbol, doneSymbol, bossSymbol));

        /// <summary>符号色：首领格在非未挑战时统一金色（完成 / 进行中都变色）。</summary>
        private Color SymbolColorFor(int index, StageCellState state) =>
            Rgba(StageProgressState.ColorRgba(index, CellCount, state,
                new StagePalette(Rgba(pendingColor), Rgba(activeColor), Rgba(doneColor), Rgba(bossColor))));

        /// <summary>
        /// 标签色：已完成黄、进行中绿（末格进行中也绿，金色只留给「已完成的首领」）、未挑战灰。
        /// 与符号一致：金色是「完成」的强调色，绝不能用于进行中。
        /// </summary>
        private Color LabelColorFor(int index, StageCellState state) => state switch
        {
            StageCellState.Done => index == CellCount - 1 ? bossColor : doneColor,
            StageCellState.Active => activeColor,
            _ => pendingColor
        };

        private static uint Rgba(Color color) =>
            ((uint)Mathf.RoundToInt(Mathf.Clamp01(color.r) * 255f) << 24) |
            ((uint)Mathf.RoundToInt(Mathf.Clamp01(color.g) * 255f) << 16) |
            ((uint)Mathf.RoundToInt(Mathf.Clamp01(color.b) * 255f) << 8) |
            (uint)Mathf.RoundToInt(Mathf.Clamp01(color.a) * 255f);

        private static Color Rgba(uint rgba) => new Color32(
            (byte)(rgba >> 24), (byte)(rgba >> 16), (byte)(rgba >> 8), (byte)rgba);

        /// <summary>返回 0..1 的动画进度；不在播放窗口内返回 -1。</summary>
        private static float Progress(float now, float start, float duration)
        {
            if (start <= 0f || duration <= 0f) return -1f;
            float elapsed = now - start;
            if (elapsed < 0f || elapsed >= duration) return -1f;
            return elapsed / duration;
        }

        private static void ApplyScale(RectTransform rect, float scale)
        {
            if (!rect) return;
            if (Mathf.Approximately(rect.localScale.x, scale) &&
                Mathf.Approximately(rect.localScale.y, scale)) return;
            rect.localScale = new Vector3(scale, scale, 1f);
        }

        /// <summary>EaseOutBack：末段略过 1 再落回，形成「放大后回弹」的收尾。</summary>
        private static float EaseOutBack(float t)
        {
            const float c1 = 1.70158f;
            const float c3 = c1 + 1f;
            float p = t - 1f;
            return 1f + c3 * p * p * p + c1 * p * p;
        }
    }
}
