using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 战斗区顶部的房间进度条（对应 HTML 的 .battle-top .rooms）。
    /// 房间数固定来自规则 rooms 数量，但这里只按传入的 roomCount 渲染。
    /// </summary>
    public sealed class RoomChipBar : MonoBehaviour
    {
        [SerializeField] private RectTransform container;
        [SerializeField] private RoomChipView prefab;

        private readonly List<RoomChipView> chips = new();

        public void Build(int roomCount, int current, int clearedThrough)
        {
            if (!container) container = transform as RectTransform;
            if (!prefab || !container) return;

            roomCount = Mathf.Max(0, roomCount);
            EnsureCount(roomCount);

            // 索引约定：chip[i] 显示第 i+1 房间（1 基），因此「点亮哪枚」直接用 1 基房号比较，
            // 与 StatusText 里的「房间 r/R」数字严格一致。
            for (int i = 0; i < chips.Count; i++)
            {
                var chip = chips[i];
                if (!chip) continue;
                bool visible = i < roomCount;
                chip.gameObject.SetActive(visible);
                if (!visible) continue;

                int number = i + 1;
                bool done = number < current;
                bool now = number == current;
                chip.SetLabel(number.ToString(CultureInfo.InvariantCulture));
                chip.SetState(done, now);
            }
        }

        private void EnsureCount(int count)
        {
            while (chips.Count < count)
            {
                var made = Instantiate(prefab, container);
                made.gameObject.SetActive(true);
                chips.Add(made);
            }
        }
    }
}
