using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    // One header resource pill: coloured dot, label and numeric value.
    public sealed class ResourcePillView : MonoBehaviour
    {
        [SerializeField] private Image dot;
        [SerializeField] private Text label;
        [SerializeField] private Text value;

        [Tooltip("药丸自身的点击按钮（预制体上预先挂好，代码不 AddComponent）。为空时药丸不可点击。")]
        [SerializeField] private Button button;

        /// <summary>药丸被点击。订阅方负责决定打开哪张表；本类不持有点击业务。</summary>
        public event Action Clicked;

        private void OnEnable()
        {
            if (button) button.onClick.AddListener(OnClicked);
        }

        private void OnDisable()
        {
            if (button) button.onClick.RemoveListener(OnClicked);
        }

        private void OnClicked() => Clicked?.Invoke();

        /// <summary>
        /// 绑定一条资源。数字必须始终可见：
        /// 有 value 槽就把数字写进 value；label 为空时不要留白，数字退回 label 槽，
        /// 保证绝不出现「有色药丸但无任何文字」的空药丸。
        /// </summary>
        public void Bind(string labelText, int amount, Color dotColor)
        {
            string number = Number(amount);
            bool hasLabel = label != null;
            bool hasValue = value != null;
            bool labelBlank = string.IsNullOrWhiteSpace(labelText);

            if (hasLabel)
            {
                label.enabled = true;
                label.text = labelBlank ? (hasValue ? string.Empty : number) : labelText;
            }

            if (hasValue)
            {
                value.enabled = true;
                value.text = number;
            }

            if (dot)
            {
                dot.enabled = true;
                dot.color = dotColor;
            }
        }

        /// <summary>资源显示名，供调用方在未接线时取默认值。</summary>
        public const string FallbackGoldLabel = "王国币";
        public const string FallbackCrystalLabel = "黑晶矿";

        internal static string Number(int amount) => amount.ToString("N0", CultureInfo.InvariantCulture);
    }
}
