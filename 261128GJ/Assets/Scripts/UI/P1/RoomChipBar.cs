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
            Harvest();
            EnsureCount(roomCount);

            // 索引约定：只有一套——`current` 是 1 基房号，chip[i] 显示第 i+1 房间。
            // 这里不加任何偏移，直接用序号比较，保证高亮的那枚与「房间 r/R」的 r 相同。
            for (int i = 0; i < chips.Count; i++)
            {
                var chip = chips[i];
                if (!chip) continue;
                bool visible = i < roomCount;
                chip.gameObject.SetActive(visible);
                if (!visible) continue;

                int roomNumber = i + 1;
                bool done = roomNumber < current;
                bool now = roomNumber == current;
                chip.SetLabel(roomNumber.ToString(CultureInfo.InvariantCulture));
                chip.SetState(done, now);
            }
        }

        /// <summary>
        /// 场景里预摆的 chip 必须收进列表，否则 chips[i] 与视觉顺序错位，
        /// 高亮就会落到相邻的那一枚上（表现为差一）。
        /// </summary>
        private void Harvest()
        {
            if (chips.Count > 0 || !container) return;
            for (int i = 0; i < container.childCount; i++)
            {
                var existing = container.GetChild(i).GetComponent<RoomChipView>();
                if (existing) chips.Add(existing);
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
