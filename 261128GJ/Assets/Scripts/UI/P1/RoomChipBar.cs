using System.Collections.Generic;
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

            for (int i = 0; i < chips.Count; i++)
            {
                var chip = chips[i];
                if (!chip) continue;
                bool visible = i < roomCount;
                chip.gameObject.SetActive(visible);
                if (!visible) continue;

                bool done = i <= clearedThrough;
                bool now = i == current && !done;
                chip.SetLabel((i + 1).ToString());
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
