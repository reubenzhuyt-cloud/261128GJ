using UnityEngine;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    /// <summary>战斗区顶部的一个房间标记。已完成划掉，当前高亮。</summary>
    public sealed class RoomChipView : MonoBehaviour
    {
        [SerializeField] private Text label;
        [SerializeField] private Image background;

        private static readonly Color DoneTint = new(.09f, .09f, .07f, .55f);
        private static readonly Color CurrentTint = new(.85f, .68f, .32f);
        private static readonly Color PendingTint = new(.09f, .09f, .07f, .55f);
        private static readonly Color DoneText = new(.66f, .63f, .55f);
        private static readonly Color CurrentText = new(.20f, .15f, .06f);
        private static readonly Color PendingText = new(.90f, .87f, .78f);

        public void SetLabel(string text)
        {
            if (!label) return;
            // 标签必须可渲染：预制体里若存了 disabled 的 Text，会重现有色药丸却无字的空洞态。
            label.enabled = true;
            label.text = text ?? string.Empty;
        }

        public void SetState(bool done, bool current)
        {
            if (label)
            {
                label.color = current ? CurrentText : done ? DoneText : PendingText;
                label.fontStyle = current ? FontStyle.Bold : FontStyle.Normal;
            }
            if (background) background.color = current ? CurrentTint : done ? DoneTint : PendingTint;
        }
    }
}
