using ExpeditionAnew.Data;
using UnityEngine;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 「自动决策模型撤离概率」小读数（<c>AutoDecisionRatePanel</c>）的纯写入器：
    /// 只会写 label / value 两个场景 Text 的文案。
    ///
    /// 文案必须**自带含义**：label 缺省为「继续概率」，value 恒为整数百分比 <c>68%</c>；
    /// 只写裸 <c>%</c> 会让玩家读不出这是什么概率（v2 §7.2）。
    /// 所有节点由场景提供，缺引用时 <see cref="GameLog.Warn"/> 一次并跳过，绝不补建（AGENTS.md §9）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DecisionRateView : MonoBehaviour
    {
        /// <summary>概率文本格式：整数百分比，例 <c>68%</c>。</summary>
        public const string Format = "{0}%";

        /// <summary>没有传入说明文案时的兜底标签（仍是完整语义，不是裸 <c>%</c>）。</summary>
        public static readonly string DefaultLabel = StrategyLabels.ProbabilityLine(0f);

        [Header("场景节点（禁止运行时创建）")]
        [Tooltip("左侧说明文案，例「当前自动决策模型撤离概率」。")]
        [SerializeField] private Text label;

        [Tooltip("右侧数值，例「68%」。")]
        [SerializeField] private Text value;

        [Tooltip("点数值展开策略侧拉栏。由场景提供 Button；为空时只显示不响应。")]
        [SerializeField] private Button openButton;

        /// <summary>展开按钮（场景对象），供 Bootstrap 接到 <c>StrategyPanelView.Show</c>。</summary>
        public Button OpenButton => openButton;

        /// <summary>最近一次写入的概率（0..1），供测试/调试读取。</summary>
        public float ShownProbability { get; private set; }

        /// <summary>最近一次写入时预测是否有效（无效时界面显示占位）。</summary>
        public bool ShownHasForecast { get; private set; }

        private bool warned;

        /// <summary>
        /// 刷新读数。<paramref name="labelText"/> 为空时沿用场景里已有的说明文案，
        /// 若场景文案也是空串则写 <see cref="StrategyLabels.ProbabilityLine"/> 的短标签（绝不显示裸 <c>%</c>）。
        /// <paramref name="hasForecast"/> 为假时（教程态/无进行中的远征）显示占位，
        /// 不把缺省 0 渲染成「0%」——那会被读成「一定撤离」。
        /// </summary>
        public void Apply(string labelText, float probability, bool hasForecast = true)
        {
            ShownProbability = Mathf.Clamp01(probability);
            ShownHasForecast = hasForecast;

            if (label)
            {
                if (!string.IsNullOrEmpty(labelText))
                {
                    label.enabled = true;
                    label.text = labelText;
                }
                else if (string.IsNullOrEmpty(label.text))
                {
                    label.enabled = true;
                    label.text = DefaultLabel;
                }
            }
            else
            {
                WarnMissing("label");
            }

            if (value)
            {
                value.enabled = true;
                value.text = ShownHasForecast
                    ? FormatProbability(ShownProbability)
                    : StrategyLabels.ProbabilityUnknown;
            }
            else
            {
                WarnMissing("value");
            }
        }

        /// <summary>概率文案：四舍五入到整数百分比。</summary>
        public static string FormatProbability(float probability) =>
            string.Format(System.Globalization.CultureInfo.InvariantCulture, Format,
                Mathf.RoundToInt(Mathf.Clamp01(probability) * 100f));

        private void WarnMissing(string field)
        {
            if (warned) return;
            warned = true;
            GameLog.Warn(LogCategory.UI,
                $"[DecisionRateView] 场景缺少序列化引用「{field}」，自动决策读数已跳过。");
        }
    }
}
