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
    /// 文案刻意不含「第」「大关」「房间」等修饰词：关卡就是 <c>大关-小关</c> 的纯编号，
    /// 远征序号就是 <c>远征 #NN</c>。
    ///
    /// 动效只用 <see cref="RectTransform.localScale"/> 逐帧插值（脉动 / 回弹 / 标签脉冲），
    /// 不新建对象、不直接调 XTween。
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
        private bool hasApplied;
        private bool running;
        private int activeIndex = -1;
        private int shownRoom;
        private bool shownAtGate;
        private int shownDepth;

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
        /// 按快照刷新。远征未开始时整块隐藏；换房间 / 换层 / 首领门变化时
        /// 给对应的新格与标签各播一次回弹。
        /// </summary>
        public void Apply(in P1View.P1Snapshot snapshot)
        {
            running = snapshot.Running;
            if (!running)
            {
                SetGroupActive(false);
                hasApplied = false;
                activeIndex = -1;
                return;
            }

            SetGroupActive(true);

            int depth = Mathf.Max(1, snapshot.Floor);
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
                    label.fontStyle = i == activeIndex && state == StageCellState.Active
                        ? FontStyle.Bold
                        : FontStyle.Normal;
                }

                var dash = DashAt(i);
                if (dash)
                {
                    dash.enabled = true;
                    dash.text = dashSymbol;
                    dash.color = dashColor;
                }
            }

            activeIndex = snapshot.AtGate || snapshot.Room >= CellCount - 1
                ? CellCount - 1
                : Mathf.Max(0, snapshot.Room);

            // 首次 Apply 与「重新开始一趟」只落状态不播动画，避免开局所有格子一起弹。
            bool geometryChanged = snapshot.Room != shownRoom || snapshot.AtGate != shownAtGate ||
                                   depth != shownDepth;
            bool canAnimate = hasApplied && geometryChanged;
            if (canAnimate)
            {
                float now = Time.unscaledTime;
                symbolBounceAt[activeIndex] = now;
                labelBounceAt[activeIndex] = now;
            }

            hasApplied = true;
            shownRoom = snapshot.Room;
            shownAtGate = snapshot.AtGate;
            shownDepth = depth;
        }

        private void Update()
        {
            if (!hasApplied || !running) return;

            float now = Time.unscaledTime;
            float pulse = 1f + PulseAmplitude * (.5f + .5f * Mathf.Sin(now * Mathf.PI * 2f / PulsePeriod));

            for (int i = 0; i < CellCount; i++)
            {
                float symbolScale = 1f;
                if (i == activeIndex && cells[i] == StageCellState.Active) symbolScale *= pulse;

                float symbolProgress = Progress(now, symbolBounceAt[i], SymbolBounceSeconds);
                if (symbolProgress >= 0f)
                    symbolScale *= Mathf.Lerp(SymbolBouncePeak, 1f, EaseOutBack(symbolProgress));

                ApplyScale(SymbolRect(i), symbolScale);

                float labelProgress = Progress(now, labelBounceAt[i], LabelPulseSeconds);
                float labelScale = labelProgress < 0f
                    ? 1f
                    : Mathf.Lerp(LabelPulsePeak, 1f, Mathf.SmoothStep(0f, 1f, labelProgress));
                ApplyScale(LabelRect(i), labelScale);
            }
        }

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
