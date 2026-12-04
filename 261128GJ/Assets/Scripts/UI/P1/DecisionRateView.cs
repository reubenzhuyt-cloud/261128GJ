using ExpeditionAnew.Data;
using UnityEngine;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 「自动决策模型撤离概率」小读数（<c>AutoDecisionRatePanel</c>）的纯写入器：
    /// 只会写 label / value 两个场景 Text 的文案。
    ///
    /// 文案格式固定为 <c>68%</c>（整数百分比，无前缀冒号）。
    /// 所有节点由场景提供，缺引用时 <see cref="GameLog.Warn"/> 一次并跳过，绝不补建（AGENTS.md §9）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DecisionRateView : MonoBehaviour
    {
        /// <summary>概率文本格式：整数百分比，例 <c>68%</c>。</summary>
        public const string Format = "{0}%";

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

        private bool warned;

        /// <summary>
        /// 刷新读数。<paramref name="labelText"/> 为空时只更新数值，不清空已有说明文案。
        /// </summary>
        public void Apply(string labelText, float probability)
        {
            ShownProbability = Mathf.Clamp01(probability);

            if (label)
            {
                if (!string.IsNullOrEmpty(labelText))
                {
                    label.enabled = true;
                    label.text = labelText;
                }
            }
            else
            {
                WarnMissing("label");
            }

            if (value)
            {
                value.enabled = true;
                value.text = FormatProbability(ShownProbability);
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
