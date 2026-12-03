using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using ExpeditionAnew.Data;

namespace ExpeditionAnew.UI
{
    public enum StorageGridMode
    {
        Bag,
        Ware
    }

    /// <summary>
    /// 仓库网格。手工摆放每格 anchoredPosition，不用 GridLayoutGroup，以保证空格数量可控。
    /// **落位由本视图接管**：运行期把每格的 anchorMin/anchorMax/pivot 钉在左上角 (0,1)，
    /// 使 `(PadLeft, -PadTop)` 真正等于「容器左上角 + 内边距」。预制体只负责尺寸与内部编排
    /// （图标、角标、稀有度底色），不再决定格子在网格里的锚点语义。
    ///
    /// **格子尺寸来自预制体**（`cellPrefab` 的根 rect），不由视口反推：
    ///   格宽 = prefab.rect.width，格高 = prefab.rect.height（AspectRatioFitter 已强制其为正方形）
    ///   列数 = 可用宽度能放下的格数，再被 `maxColumns` 钳制
    ///   行距 = 格高 + Gap
    /// 容器高度永远写成「行数 × 行距」，因此外层若有 ScrollRect 就能滚到最后一行。
    ///
    /// 滚动不是本类能凭空创造的：ScrollRect 必须存在于 prefab/scene 里。
    /// 本类只在检测到祖先 ScrollRect 时把内容撑高使其可滚；没有时按可见高度截断并只告警一次。
    /// </summary>
    public sealed class StorageGridView : MonoBehaviour
    {
        /// <summary>列数上限的默认值。真实列数由「可用宽度 ÷ 预制体格宽」推导，见 <see cref="maxColumns"/>。</summary>
        private const int DefaultMaxColumns = 6;

        private const float Gap = 3f;
        private const float PadLeft = 12f;
        private const float PadRight = 12f;
        private const float PadTop = 8f;
        private const float PadBottom = 8f;

        /// <summary>格子最小可读尺寸；低于它整片网格会被压成看不出内容的细线。</summary>
        private const float MinimumCellSize = 12f;

        /// <summary>视口 rect 尚未布局时（width/height 为 0）的兜底格宽。</summary>
        private const float FallbackCellSize = 44f;

        /// <summary>行高下限，避免单元格过小时行距塌陷。</summary>
        private const float MinimumRowHeight = 24f;

        /// <summary>尺寸比较容差（画布单位）。小于它的差异不写布局，避免每次排版都产生 canvas 脏标记。</summary>
        private const float SizeEpsilon = 0.01f;

        [SerializeField] private RectTransform cellContainer;
        [SerializeField] private StorageCellView cellPrefab;
        [SerializeField] private RectTransform viewport;
        [SerializeField] private GameObject emptyTip;

        /// <summary>
        /// 列数硬上限。真实列数 = 可用宽度能放下的格数，再被此值钳制，
        /// 避免超宽视口排出一行几十格。默认 6。
        /// </summary>
        [SerializeField] private int maxColumns = DefaultMaxColumns;

        /// <summary>可选：显式指定滚动容器。留空时自动向上查找（按类型，不按名字/下标）。</summary>
        [SerializeField] private ScrollRect scrollRect;

        private readonly List<StorageCellView> cells = new();
        private readonly List<ItemEntry> items = new();
        private StorageGridMode mode = StorageGridMode.Bag;
        private bool scrollWarned;
        private bool prefabWarned;

        /// <summary>预制体编排的格宽（画布单位）；0 表示尚未解析或未接线。</summary>
        public float CellWidth { get; private set; }

        /// <summary>预制体编排的格高（画布单位）；0 表示尚未解析或未接线。</summary>
        public float CellHeight { get; private set; }

        /// <summary>上一次排版实际采用的列数。</summary>
        public int ColumnCount { get; private set; }

        public event Action<ItemEntry> CellSelected;

        public int VisibleRowCount { get; private set; }
        /// <summary>当前内容总行数（所有条目排满后需要的行数）。</summary>
        public int ContentRowCount { get; private set; }
        /// <summary>是否需要滚动才能看完全部条目。</summary>
        public bool RequiresScroll => ContentRowCount > VisibleRowCount;

        public StorageGridMode Mode => mode;
        public int ItemCount => items.Count;

        private void Awake()
        {
            if (!cellContainer) cellContainer = transform as RectTransform;
            if (!viewport) viewport = cellContainer;
            if (!scrollRect) scrollRect = GetComponentInParent<ScrollRect>();
        }

        private void OnEnable()
        {
            if (!scrollRect) scrollRect = GetComponentInParent<ScrollRect>();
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
            ContentRowCount = 0;
            if (emptyTip) emptyTip.SetActive(true);
        }

        /// <summary>
        /// 重新布局并重绑当前条目。用于宿主面板刚被 SetActive(true)、
        /// rect 尺寸从 0 变为真实值之后补一次排版（否则空格会停留在兜底尺寸）。
        /// </summary>
        public void Refresh()
        {
            if (!cellContainer || !cellPrefab) return;
            if (!scrollRect) scrollRect = GetComponentInParent<ScrollRect>();
            Layout();
            BindCells();
        }

        private void Layout()
        {
            float width = ResolveWidth();
            float height = ResolveHeight();

            // 格子尺寸来自预制体，不再由视口反推——预制体才是排版真源。
            var prefabSize = ResolvePrefabCellSize();
            float cellWidth = prefabSize.x;
            float cellHeight = prefabSize.y;

            float usableWidth = Mathf.Max(0f, width - PadLeft - PadRight);
            int columns = ResolveColumns(usableWidth, cellWidth);
            float rowHeight = Mathf.Max(MinimumRowHeight, cellHeight) + Gap;

            ContentRowCount = Mathf.CeilToInt(items.Count / (float)columns);
            int visibleRows = height > 0f
                ? Mathf.Max(1, Mathf.FloorToInt((height - PadTop - PadBottom) / rowHeight))
                : ContentRowCount;

            VisibleRowCount = visibleRows;
            ColumnCount = columns;

            // 容器高度始终按内容行数写：外层有 ScrollRect 时可滚，没有时多出的部分被 RectMask2D 裁掉。
            int rows = Mathf.Max(visibleRows, ContentRowCount);
            float contentHeight = rows * rowHeight + PadTop + PadBottom;

            cellContainer.anchorMin = new Vector2(0f, 1f);
            cellContainer.anchorMax = new Vector2(1f, 1f);
            cellContainer.pivot = new Vector2(0f, 1f);
            // 横向铺满父级（anchorMin.x=0 / anchorMax.x=1 → sizeDelta.x=0），纵向取内容高度。
            cellContainer.sizeDelta = new Vector2(0f, contentHeight);
            // 场景 override 里残留了 m_AnchoredPosition.x，显式归零让容器左上角贴住视口左上角。
            cellContainer.anchoredPosition = Vector2.zero;

            if (RequiresScroll && !scrollRect && !scrollWarned)
            {
                scrollWarned = true;
                GameLog.WarnAlways(LogCategory.UI, $"[{nameof(StorageGridView)}] 条目 {items.Count} 件超过可见 {visibleRows} 行的容量，" +
                                 "但层级里没有 ScrollRect，超出部分不可见。需要场景为网格添加 ScrollRect。");
            }

            int total = rows * columns;
            for (int i = 0; i < total; i++)
            {
                var cell = EnsureCell(i);
                if (!cell) continue;

                int col = i % columns;
                int row = i / columns;
                var rt = (RectTransform)cell.transform;

                // 网格原点是容器左上角：锚点/轴心必须钉在左上，否则预制体的中心锚点
                // 会把 (PadLeft, -PadTop) 解释成「相对容器中心的偏移」，整片格子偏右下、末行被裁。
                var topLeft = new Vector2(0f, 1f);
                if (rt.anchorMin != topLeft || rt.anchorMax != topLeft || rt.pivot != topLeft)
                {
                    rt.anchorMin = topLeft;
                    rt.anchorMax = topLeft;
                    rt.pivot = topLeft;
                }

                ApplyCellSize(rt, cellWidth, cellHeight);
                rt.anchoredPosition = new Vector2(
                    PadLeft + col * (cellWidth + Gap),
                    -(PadTop + row * (rowHeight)));
                cell.gameObject.SetActive(true);
            }

            for (int i = total; i < cells.Count; i++)
                if (cells[i]) cells[i].gameObject.SetActive(false);
        }

        /// <summary>
        /// 读取预制体根节点的编排尺寸。格高由 AspectRatioFitter 强制等于格宽，
        /// 因此优先取 height，读不到再退回 width。
        /// </summary>
        private Vector2 ResolvePrefabCellSize()
        {
            if (cellPrefab)
            {
                var prefabRect = cellPrefab.transform as RectTransform;
                if (prefabRect)
                {
                    float w = prefabRect.rect.width;
                    float h = prefabRect.rect.height;
                    if (h <= 0f) h = w;
                    if (w > 0f && h > 0f)
                    {
                        CellWidth = w;
                        CellHeight = h;
                        return new Vector2(w, h);
                    }
                }
            }

            if (!prefabWarned)
            {
                prefabWarned = true;
                GameLog.WarnAlways(LogCategory.UI, $"[{nameof(StorageGridView)}] 未解析到「cellPrefab」的编排尺寸" +
                                 "（引用为空或其 rect 为 0），本次回退到按视口宽度推导格子。");
            }

            // 兜底：沿用「按视口宽度均分」的旧算法，保证没接线时网格也不至于空白。
            float fallbackWidth = ResolveWidth();
            float usable = Mathf.Max(0f, fallbackWidth - PadLeft - PadRight - (maxColumns - 1) * Gap);
            float cell = fallbackWidth > 0f ? usable / Mathf.Max(1, maxColumns) : FallbackCellSize;
            if (cell < MinimumCellSize) cell = MinimumCellSize;
            CellWidth = cell;
            CellHeight = cell;
            return new Vector2(cell, cell);
        }

        /// <summary>
        /// 列数 = 可用宽度能放下的格数，再被 <see cref="maxColumns"/> 钳制。
        /// 反推自「n 格 + (n-1) 个间距 ≤ 可用宽度」。
        /// </summary>
        private int ResolveColumns(float usableWidth, float cellWidth)
        {
            int cap = Mathf.Max(1, maxColumns);
            if (cellWidth <= 0f) return cap;
            int fit = Mathf.FloorToInt((usableWidth + Gap) / (cellWidth + Gap));
            return Mathf.Clamp(fit, 1, cap);
        }

        /// <summary>
        /// 写格子尺寸。预制体已经用 sizeDelta 编排好时，只有真实差异才写，
        /// 避免每次排版都改布局；锚点在两轴都拉伸时 sizeDelta 是相对父级的偏移，需要换算。
        /// </summary>
        private void ApplyCellSize(RectTransform cell, float cellWidth, float cellHeight)
        {
            if (!cell) return;
            var parent = cell.parent as RectTransform;
            var parentSize = parent ? parent.rect.size : Vector2.zero;

            var delta = new Vector2(cellWidth, cellHeight);
            if (!Mathf.Approximately(cell.anchorMin.x, cell.anchorMax.x)) delta.x = cellWidth - parentSize.x;
            if (!Mathf.Approximately(cell.anchorMin.y, cell.anchorMax.y)) delta.y = cellHeight - parentSize.y;

            if ((cell.sizeDelta - delta).sqrMagnitude < SizeEpsilon) return;
            cell.sizeDelta = delta;
        }

        /// <summary>视口宽：优先 viewport 自身 rect，退到 cellContainer，再退到自身。</summary>
        private float ResolveWidth()
        {
            if (viewport && viewport.rect.width > 0f) return viewport.rect.width;
            if (cellContainer && cellContainer.rect.width > 0f) return cellContainer.rect.width;
            return transform is RectTransform self ? self.rect.width : 0f;
        }

        /// <summary>视口高：同上。</summary>
        private float ResolveHeight()
        {
            if (viewport && viewport.rect.height > 0f) return viewport.rect.height;
            if (cellContainer && cellContainer.rect.height > 0f) return cellContainer.rect.height;
            return transform is RectTransform self ? self.rect.height : 0f;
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
