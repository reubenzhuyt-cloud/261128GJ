using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ExpeditionAnew
{
    public sealed class LootGrid : MonoBehaviour
    {
        [SerializeField] public GridLayoutGroup grid;
        [SerializeField] public Text tile;
        [SerializeField] public Text empty;
        private readonly List<Text> cells = new();
        public void BindTab(Text label)
        {
            var scroll = grid.GetComponentInParent<PageScrollRect>(true);
            label.raycastTarget = true;
            var tab = label.gameObject.AddComponent<Button>();
            tab.targetGraphic = label;
            tab.onClick.AddListener(() =>
            {
                scroll.StopMovement();
                scroll.verticalNormalizedPosition = 1f;
            });
        }
        public void Show(Dictionary<string,int> items, ExpeditionRules rules, string emptyMessage)
        {
            int used = 0;
            foreach (var pair in items)
            {
                if (pair.Value == 0) continue;
                if (used == cells.Count) cells.Add(Instantiate(tile, grid.transform));
                var cell = cells[used++];
                cell.gameObject.SetActive(true);
                cell.text = $"◆  {rules.ItemName(pair.Key)}   ×{pair.Value}";
            }
            for (int i = used; i < cells.Count; i++) cells[i].gameObject.SetActive(false);
            empty.gameObject.SetActive(used == 0);
            empty.text = emptyMessage;
        }

        private void LateUpdate()
        {
            var rect = (RectTransform)grid.transform;
            float width = Mathf.Max(1, (rect.rect.width - grid.spacing.x) / 2f);
            if (Mathf.Abs(grid.cellSize.x - width) > 0.1f) grid.cellSize = new Vector2(width, 52);
        }
    }
}
