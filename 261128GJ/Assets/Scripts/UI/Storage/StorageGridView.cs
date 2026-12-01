using System;
using System.Collections.Generic;
using UnityEngine;

namespace ExpeditionAnew.UI
{
    public enum StorageGridMode
    {
        Bag,
        Ware
    }

    /// <summary>
    /// 6 列仓库网格。手工摆放每格 anchoredPosition，不用 GridLayoutGroup，
    /// 以保证格子严格正方形且空格数量可控。
    ///
    /// 填充算法（照抄 docs/ui/expedition-anew-ui-mockup.html 的 fillRows / renderGrid）：
    ///   cellSize = (viewport.width - 24 - 15) / 6      // 24 = 左右内边距 12*2，15 = 5 个间距 * 3
    ///   rowHeight = max(24, cellSize) + 3
    ///   rows      = max(neededRows, floor((viewport.height - 12) / rowHeight))
    ///   cells     = max(42, rows * 6)
    /// 前 items.Count 格绑定物品，其余为空格（.cell.empty）。
    /// </summary>
    public sealed class StorageGridView : MonoBehaviour
    {
        private const int Columns = 6;
        private const float Gap = 3f;
        private const float PadLeft = 12f;
        private const float PadTop = 8f;
        private const float PadBottom = 15f;
        private const float HorizontalPadding = 24f;
        private const float HorizontalGaps = 15f;
        private const float HeightPadding = 12f;
        private const int MinCells = 42;

        /// <summary>视口 rect 尚未布局时的兜底格宽，保证空格至少可见。</summary>
        private const float FallbackCellSize = 44f;
        private const float MinimumCellSize = 12f;

        [SerializeField] private RectTransform cellContainer;
        [SerializeField] private StorageCellView cellPrefab;
        [SerializeField] private RectTransform viewport;
        [SerializeField] private GameObject emptyTip;

        private readonly List<StorageCellView> cells = new();
        private readonly List<ItemEntry> items = new();
        private StorageGridMode mode = StorageGridMode.Bag;

        public event Action<ItemEntry> CellSelected;

        public int VisibleRowCount { get; private set; }

        public StorageGridMode Mode => mode;
        public int ItemCount => items.Count;

        private void Awake()
        {
            if (!cellContainer) cellContainer = transform as RectTransform;
            if (!viewport) viewport = cellContainer;
        }

        public void SetItems(IReadOnlyList<ItemEntry> entries, StorageGridMode gridMode)
        {
            mode = gridMode;
            items.Clear();
            if (entries != null)
            {
                for (int i = 0; i < entries.Count; i++)
                    if (entries[i].IsValid) items.Add(entries[i]);
            }

            if (emptyTip) emptyTip.SetActive(items.Count == 0);
            if (!cellContainer || !cellPrefab) return;

            Layout();
            BindCells();
        }

        public void Clear()
        {
            items.Clear();
            for (int i = 0; i < cells.Count; i++)
                if (cells[i]) cells[i].gameObject.SetActive(false);
            VisibleRowCount = 0;
            if (emptyTip) emptyTip.SetActive(true);
        }

        /// <summary>
        /// 重新布局并重绑当前条目。用于宿主面板刚被 SetActive(true)、
        /// rect 尺寸从 0 变为真实值之后补一次排版（否则空格会停留在兜底尺寸）。
        /// </summary>
        public void Refresh()
        {
            if (!cellContainer || !cellPrefab) return;
            Layout();
            BindCells();
        }

        private void Layout()
        {
            float width = viewport ? viewport.rect.width : 0f;
            float height = viewport ? viewport.rect.height : 0f;
            if (width <= 0f && cellContainer) width = cellContainer.rect.width;
            if (height <= 0f && cellContainer) height = cellContainer.rect.height;

            // 首帧或未接线时 rect 可能还是 0，用最小格宽兜底，避免整片格子被压成 0 像素。
            float cellSize = width > 0f
                ? Mathf.Max(0f, (width - HorizontalPadding - HorizontalGaps) / Columns)
                : FallbackCellSize;
            if (cellSize < MinimumCellSize) cellSize = MinimumCellSize;
            float rowHeight = Mathf.Max(24f, cellSize) + Gap;

            int neededRows = Mathf.CeilToInt(items.Count / (float)Columns);
            int fittingRows = height > 0f ? Mathf.FloorToInt((height - HeightPadding) / rowHeight) : 0;
            if (fittingRows < 1) fittingRows = 1;
            int rows = Mathf.Max(neededRows, fittingRows);
            VisibleRowCount = rows;

            int total = Mathf.Max(MinCells, rows * Columns);

            // 容器高度跟随总行数，让外层 ScrollRect 能滚到最后一格。
            cellContainer.anchorMin = new Vector2(0f, 1f);
            cellContainer.anchorMax = new Vector2(1f, 1f);
            cellContainer.pivot = new Vector2(0f, 1f);
            cellContainer.sizeDelta = new Vector2(0f, rows * (Mathf.Max(24f, cellSize) + Gap) + PadTop + PadBottom);

            for (int i = 0; i < total; i++)
            {
                var cell = EnsureCell(i);
                if (!cell) continue;

                int col = i % Columns;
                int row = i / Columns;
                var rt = (RectTransform)cell.transform;
                rt.anchorMin = new Vector2(0f, 1f);
                rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0f, 1f);
                rt.sizeDelta = new Vector2(cellSize, cellSize);
                rt.anchoredPosition = new Vector2(
                    PadLeft + col * (cellSize + Gap),
                    -(PadTop + row * (cellSize + Gap)));
                cell.gameObject.SetActive(true);
            }

            for (int i = total; i < cells.Count; i++)
                if (cells[i]) cells[i].gameObject.SetActive(false);
        }

        private StorageCellView EnsureCell(int index)
        {
            while (cells.Count <= index)
            {
                var made = Instantiate(cellPrefab, cellContainer);
                made.gameObject.SetActive(true);
                made.Clicked += OnCellClicked;
                cells.Add(made);
            }
            return cells[index];
        }

        private void BindCells()
        {
            int count = items.Count;
            for (int i = 0; i < cells.Count; i++)
            {
                var cell = cells[i];
                if (!cell || !cell.gameObject.activeSelf) continue;
                if (i < count) cell.Bind(items[i], i);
                else cell.BindEmpty();
            }
        }

        private void OnCellClicked(int index)
        {
            if (index < 0 || index >= items.Count) return;
            CellSelected?.Invoke(items[index]);
        }

        private void OnDestroy()
        {
            for (int i = 0; i < cells.Count; i++)
                if (cells[i]) cells[i].Clicked -= OnCellClicked;
        }
    }
}
