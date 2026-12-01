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

        public void Bind(string labelText, int amount, Color dotColor)
        {
            if (label) label.text = labelText;
            if (value) value.text = Number(amount);
            if (dot) dot.color = dotColor;
        }

        internal static string Number(int amount) => amount.ToString("N0", CultureInfo.InvariantCulture);
    }
}
