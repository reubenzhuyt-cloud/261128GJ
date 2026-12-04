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
    /// 使 `(PadLeft, -PadTop)` 真正等于「容器左上角 + 内边距」。预制体只负责尺寸与内部编排。
    ///
    /// **列数按可用宽度推导**（见 <see cref="StorageGridMath.ResolveColumns"/>）：分母是
    /// <see cref="minCellWidth"/> 而不是预制体固有格宽，所以格宽会随列数拉伸填满一屏。
    /// 422 宽视口（可用 398）、间距 3、最小格宽 48 → 7 列。
    ///
    /// **解耦**：每个网格根节点（`BagGrid` / `WarehouseGrid` / P2 的 `gearGrid`）各自持有
    /// 自己的 cell 池、scrollRect 与滚动位置 —— 全部是实例字段，无静态/单例共享。
    ///
    /// **滚动**：本类不创建 ScrollRect（AGENTS.md §9），只驱动场景里已有的那个：
    /// 撑高 `content`、按内容决定 `vertical` 开关、把 `verticalNormalizedPosition` 钳到 [0,1]，
    /// 并把 `movementType` 强制为 `Clamped`（禁止 `Unrestricted` 滚到空白）。
    ///
    /// **虚拟化**：只为「可见行 + 缓冲行」建实例（<see cref="StorageGridMath.VisibleRowRange"/>），
    /// 滚动时复用实例、只改位置与绑定数据，因此仓库 1000 格也不会 Instantiate 1000 次。
    /// </summary>
    public sealed class StorageGridView : MonoBehaviour
    {
        private const float SizeEpsilon = 0.01f;

        [Header("场景引用")]
        [SerializeField] private RectTransform cellContainer;
        [SerializeField] private StorageCellView cellPrefab;
        [SerializeField] private RectTransform viewport;
        [SerializeField] private GameObject emptyTip;

        [Header("布局")]
        [Tooltip("最小格宽。列数由「可用宽度 ÷ 最小格宽」推导，实际格宽再均分拉伸。")]
        [SerializeField] private float minCellWidth = 48f;

        [Tooltip("列数硬上限。0 = 不限制，完全按可用宽度与最小格宽推导。")]
        [SerializeField] private int maxColumns = 8;

        [Tooltip("上下各预留的缓冲行数（虚拟化用）。")]
        [SerializeField] private int bufferRows = 2;

        [Tooltip("实例硬上限，防止异常视口把池撑爆。")]
        [SerializeField] private int maxInstances = 240;

        [Header("间距与内边距")]
        [SerializeField] private float gap = StorageGridMath.DefaultGap;
        [SerializeField] private float padLeft = StorageGridMath.DefaultPadLeft;
        [SerializeField] private float padRight = StorageGridMath.DefaultPadRight;
        [SerializeField] private float padTop = StorageGridMath.DefaultPadTop;
        [SerializeField] private float padBottom = StorageGridMath.DefaultPadBottom;

        [Header("滚动")]
        [Tooltip("可选：显式指定滚动容器。留空时自动向上查找（按类型，不按名字/下标）。")]
        [SerializeField] private ScrollRect scrollRect;

        [Tooltip("是否强制 movementType = Clamped（禁止 Unrestricted 滚到空白）。")]
        [SerializeField] private bool forceClamped = true;

        private readonly List<StorageCellView> cells = new();
        private readonly List<ItemEntry> items = new();
        private StorageGridMode mode = StorageGridMode.Bag;
        private bool scrollWarned;
        private bool prefabWarned;
        private bool clampWarned;
        private bool subscribedScroll;
        private bool suppressScrollCallback;

        /// <summary>祖先里不属于本网格的滚动器（P2 的整页 ScrollRect）。只读，绝不改写它的属性。</summary>
        private ScrollRect ancestorScroll;

        /// <summary>本网格是否持有自己的滚动器。只有持有时才由本类撑高内容、开关 vertical、钳位置。</summary>
        private bool ownsScroll;

        /// <summary>预制体编排的格宽（画布单位）；0 表示尚未解析或未接线。</summary>
        public float CellWidth { get; private set; }

        /// <summary>预制体编排的格高（画布单位）；0 表示尚未解析或未接线。</summary>
        public float CellHeight { get; private set; }

        /// <summary>上一次排版实际采用的列数。</summary>
        public int ColumnCount { get; private set; }

        /// <summary>当前内容总行数（所有条目排满后需要的行数）。</summary>
        public int ContentRowCount { get; private set; }

        /// <summary>视口内完整可见的行数。</summary>
        public int VisibleRowCount { get; private set; }

        /// <summary>实际创建过的 cell 实例数（虚拟化验证用）。</summary>
        public int InstanceCount => cells.Count;

        /// <summary>当前正在显示的行区间（虚拟化窗口）。</summary>
        public StorageGridMath.RowRange VisibleRows => window;

        public event Action<ItemEntry> CellSelected;

        /// <summary>是否需要滚动才能看完全部条目。</summary>
        public bool RequiresScroll => ContentRowCount > VisibleRowCount;

        public StorageGridMode Mode => mode;
        public int ItemCount => items.Count;

        private StorageGridMath.RowRange window = new(0, -1);
        private int layoutRowsCache = 1;
        private float rowHeightCache = 1f;
        private int columnsCache = 1;

        private void Awake()
        {
            if (!cellContainer) cellContainer = transform as RectTransform;
            if (!viewport) viewport = cellContainer;
            ResolveScroll();
        }

        private void OnEnable()
        {
            ResolveScroll();
        }

        private void OnDisable()
        {
            UnsubscribeScroll();
        }

        /// <summary>
        /// 解析滚动容器：显式字段优先，否则只认「属于自己的」ScrollRect。
        /// 不能盲取 `GetComponentInParent`：P2 的 `gearGrid` 挂在整页 ScrollRect 里面，
        /// 盲取会把这个网格的滚动开关写到整页滚动器上（关掉整页滚动、并把位置钳到顶）。
        /// </summary>
        private void ResolveScroll()
        {
            if (!scrollRect)
            {
                var candidate = GetComponentInParent<ScrollRect>();
                if (!candidate) return;
                if (IsOwnScroll(candidate)) scrollRect = candidate;
                else ancestorScroll = candidate;
            }

            if (!scrollRect)
            {
                ownsScroll = false;
                EnsureAncestorSubscription();
                return;
            }

            ownsScroll = true;

            // 「滚出内容」的根因是 Unrestricted / 过强的 Elastic：强制 Clamped，
            // 让 ScrollRect 自己把位置钳在 [0,1]。
            if (forceClamped && scrollRect.movementType != ScrollRect.MovementType.Clamped)
                scrollRect.movementType = ScrollRect.MovementType.Clamped;

            if (!subscribedScroll)
            {
                scrollRect.onValueChanged.AddListener(OnScrollChanged);
                subscribedScroll = true;
            }
        }

        /// <summary>
        /// 这个 ScrollRect 是否是本网格的容器：网格容器向上两代内必须出现
        /// ScrollRect 的 viewport（或 ScrollRect 自身）。整页级滚动器因此不会被误认。
        /// </summary>
        private bool IsOwnScroll(ScrollRect candidate)
        {
            if (!candidate || !cellContainer) return false;

            var viewportRect = candidate.viewport ? candidate.viewport : candidate.transform as RectTransform;
            Transform cursor = cellContainer;
            for (int depth = 0; depth < 3 && cursor; depth++)
            {
                if (cursor == viewportRect || cursor == candidate.transform) return true;
                cursor = cursor.parent;
            }
            return false;
        }

        /// <summary>
        /// 祖先滚动器场景（P2 整页滚动）：内容高度交回它驱动，但本网格仍需在它滚动时
        /// 重算窗口，否则滚动后可见行会停在旧位置。这里只监听，绝不改它的任何属性。
        /// </summary>
        private void EnsureAncestorSubscription()
        {
            if (subscribedScroll || !ancestorScroll) return;
            ancestorScroll.onValueChanged.AddListener(OnScrollChanged);
            subscribedScroll = true;
        }

        private void UnsubscribeScroll()
        {
            if (!subscribedScroll) return;
            if (scrollRect) scrollRect.onValueChanged.RemoveListener(OnScrollChanged);
            if (ancestorScroll) ancestorScroll.onValueChanged.RemoveListener(OnScrollChanged);
            subscribedScroll = false;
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
            ApplyScroll(resetToTop: true);
        }

        public void Clear()
        {
            items.Clear();
            for (int i = 0; i < cells.Count; i++)
                if (cells[i]) cells[i].gameObject.SetActive(false);
            VisibleRowCount = 0;
            ContentRowCount = 0;
            window = new StorageGridMath.RowRange(0, -1);
            if (emptyTip) emptyTip.SetActive(true);
            ApplyScroll(resetToTop: true);
        }

        /// <summary>
        /// 重新布局并重绑当前条目。用于宿主面板刚被 SetActive(true)、
        /// rect 尺寸从 0 变为真实值之后补一次排版（否则空格会停留在兜底尺寸）。
        /// </summary>
        public void Refresh()
        {
            if (!cellContainer || !cellPrefab) return;
            ResolveScroll();
            Layout();
            ApplyScroll(resetToTop: false);
        }

        /// <summary>滚回顶部。打开背包/仓库或换页签时调用；祖先滚动器场景交给宿主处理。</summary>
        public void ScrollToTop()
        {
            if (!scrollRect || !ownsScroll) return;
            suppressScrollCallback = true;
            scrollRect.verticalNormalizedPosition = 1f;
            suppressScrollCallback = false;
            RebuildWindow(columnsCache, CellWidth, CellHeight, rowHeightCache, layoutRowsCache);
        }

        // ------------------------------------------------------------------ 布局

        private void Layout()
        {
            float width = ResolveWidth();
            float height = ResolveHeight();

            var prefabSize = ResolvePrefabCellSize();
            float prefabHeight = prefabSize.y;

            float usableWidth = Mathf.Max(0f, width - padLeft - padRight);
            // 列数由「可用宽度 ÷ 最小格宽」推导；实际格宽再把可用宽度均分给每格（正方形）。
            int columns = StorageGridMath.ResolveColumns(usableWidth, minCellWidth, gap, maxColumns);
            float cellWidth = StorageGridMath.FitCellWidth(usableWidth, columns, gap, minCellWidth);
            if (cellWidth <= 0f) cellWidth = Mathf.Max(Mathf.Min(prefabHeight, minCellWidth), StorageGridMath.MinimumCellSize);

            // 预制体保证正方形（AspectRatioFitter），因此格高跟随推导出的格宽。
            float cellHeight = cellWidth;
            if (cellHeight <= 0f) cellHeight = prefabHeight;
            if (cellHeight <= 0f) cellHeight = minCellWidth;

            float rowHeight = StorageGridMath.RowHeight(cellHeight, gap);

            CellWidth = cellWidth;
            CellHeight = cellHeight;
            rowHeightCache = rowHeight;
            columnsCache = columns;

            ContentRowCount = StorageGridMath.ContentRows(items.Count, columns);
            VisibleRowCount = StorageGridMath.VisibleRows(height, rowHeight, padTop, padBottom);

            if (VisibleRowCount <= 0) VisibleRowCount = Mathf.Max(1, ContentRowCount);
            ColumnCount = columns;

            // 容器高度：既要能容纳全部内容（可滚），又不能少于一件内容（空网格也有高度）。
            // 虚拟化只影响「建多少实例」，不影响内容总高。
            int layoutRows = Mathf.Max(VisibleRowCount, ContentRowCount);
            float contentHeight = StorageGridMath.ContentHeight(layoutRows, rowHeight, padTop, padBottom);

            cellContainer.anchorMin = new Vector2(0f, 1f);
            cellContainer.anchorMax = new Vector2(1f, 1f);
            cellContainer.pivot = new Vector2(0f, 1f);
            cellContainer.sizeDelta = new Vector2(0f, contentHeight);
            // 场景 override 里残留了 m_AnchoredPosition.x，显式归零让容器左上角贴住视口左上角。
            cellContainer.anchoredPosition = Vector2.zero;

            if (RequiresScroll && !scrollRect && !ancestorScroll && !scrollWarned)
            {
                scrollWarned = true;
                GameLog.WarnAlways(LogCategory.UI,
                    $"[{nameof(StorageGridView)}] 条目 {items.Count} 件超过可见 {VisibleRowCount} 行，" +
                    "但层级里没有 ScrollRect，超出部分不可见。需要场景为网格添加 ScrollRect。");
            }

            RebuildWindow(columns, cellWidth, cellHeight, rowHeight, layoutRows);
        }

        /// <summary>按当前滚动位置算出可见行窗口，并把实例摆到对应的绝对行上。</summary>
        private void RebuildWindow(int columns, float cellWidth, float cellHeight, float rowHeight, int displayRows)
        {
            float contentHeight = cellContainer ? cellContainer.rect.height : 0f;
            float viewportHeight = ResolveHeight();
            int needed;

            if (ownsScroll && scrollRect)
            {
                // 自带滚动器：按真实滚动偏移开窗，滚动时只换数据不重建实例。
                float offset = StorageGridMath.ScrollOffsetFromTop(
                    scrollRect.verticalNormalizedPosition, contentHeight, viewportHeight);
                window = StorageGridMath.VisibleRowRange(
                    offset, rowHeight, viewportHeight, bufferRows, displayRows);
                needed = window.Count * columns;
            }
            else if (ancestorScroll)
            {
                // 祖先滚动器（P2 的 gearGrid 在整页 ScrollRect 的 content 里）：本网格拿不到
                // 自己的偏移，开窗会让整页滚出去的行永久空白。装备数量本就有上限，直接铺满。
                window = new StorageGridMath.RowRange(0, Mathf.Max(0, displayRows) - 1);
                needed = Mathf.Max(0, displayRows) * columns;
            }
            else
            {
                // 没有任何滚动器：只能看到首屏。仍开窗以避免 1000 件时建 1000 个实例，
                // 并在 Layout 里告警一次提示场景补 ScrollRect。
                window = StorageGridMath.VisibleRowRange(
                    0f, rowHeight, viewportHeight, bufferRows, displayRows);
                needed = window.Count * columns;
            }

            layoutRowsCache = displayRows;

            EnsureCellPool(Mathf.Min(needed, Mathf.Max(0, maxInstances)));
            PlaceCells(columns, cellWidth, cellHeight, rowHeight);
            BindCells();
        }

        /// <summary>把池里的实例按窗口映射到绝对行，超出窗口的隐藏。</summary>
        private void PlaceCells(int columns, float cellWidth, float cellHeight, float rowHeight)
        {
            int firstRow = window.Count == 0 ? 0 : window.First;

            for (int i = 0; i < cells.Count; i++)
            {
                var cell = cells[i];
                if (!cell) continue;

                // 实例顺序对应窗口内的相对行 r，绝对行 = firstRow + r。
                int absRow = firstRow + i / columns;
                int col = i % columns;

                if (window.Count == 0 || absRow > window.Last)
                {
                    if (cell.gameObject.activeSelf) cell.gameObject.SetActive(false);
                    continue;
                }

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
                    padLeft + col * (cellWidth + gap),
                    -(padTop + absRow * rowHeight));
                if (!cell.gameObject.activeSelf) cell.gameObject.SetActive(true);
            }
        }

        /// <summary>按需扩容/缩容到 <paramref name="needed"/>，多出来的实例隐藏（不销毁，便于复用）。</summary>
        private void EnsureCellPool(int needed)
        {
            needed = Mathf.Clamp(needed, 0, Mathf.Max(0, maxInstances));

            while (cells.Count < needed)
            {
                var made = Instantiate(cellPrefab, cellContainer);
                made.gameObject.SetActive(true);
                made.Clicked += OnCellClicked;
                cells.Add(made);
            }

            for (int i = needed; i < cells.Count; i++)
                if (cells[i] && cells[i].gameObject.activeSelf) cells[i].gameObject.SetActive(false);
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
                GameLog.WarnAlways(LogCategory.UI,
                    $"[{nameof(StorageGridView)}] 未解析到「cellPrefab」的编排尺寸" +
                    "（引用为空或其 rect 为 0），本次回退到按视口宽度推导格子。");
            }

            // 兜底：按视口宽度与最小格宽均分，保证没接线时网格也不至于空白。
            float fallbackWidth = ResolveWidth();
            float usable = Mathf.Max(0f, fallbackWidth - padLeft - padRight);
            int fallbackColumns = StorageGridMath.ResolveColumns(usable, minCellWidth, gap, maxColumns);
            float cell = StorageGridMath.FitCellWidth(usable, fallbackColumns, gap, minCellWidth);
            if (cell < StorageGridMath.MinimumCellSize) cell = StorageGridMath.MinimumCellSize;
            CellWidth = cell;
            CellHeight = cell;
            return new Vector2(cell, cell);
        }

        /// <summary>
        /// 写格子尺寸。预制体已经用 sizeDelta 编排好时，只有真实差异才写，
        /// 避免每次排版都改布局；锚点在两轴都拉伸时 sizeDelta 是相对父级的偏移，需要换算。
        /// </summary>
        private static void ApplyCellSize(RectTransform cell, float cellWidth, float cellHeight)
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

        // ------------------------------------------------------------------ 滚动

        private void OnScrollChanged(Vector2 _)
        {
            if (suppressScrollCallback) return;
            if (!cellContainer || !cellPrefab) return;
            if (!ownsScroll) return;
            if (ContentRowCount <= VisibleRowCount) return;

            RebuildWindow(columnsCache, CellWidth, CellHeight, rowHeightCache, layoutRowsCache);
        }

        /// <summary>
        /// 按内容高度决定滚动开关与位置：
        /// 内容不足一屏 → 关掉 vertical 并把位置复位到顶；超出 → 打开 vertical。
        /// 无论哪条路径都把归一化位置钳在 [0,1]，避免 ScrollRect 的越界值把内容拉出视口。
        /// </summary>
        private void ApplyScroll(bool resetToTop)
        {
            // 祖先滚动器场景（P2 整页滚动）不改写它：撑高内容、开关 vertical 都归它管。
            if (!scrollRect || !ownsScroll) return;

            float contentHeight = cellContainer ? cellContainer.rect.height : 0f;
            float viewportHeight = ResolveHeight();
            bool needs = StorageGridMath.NeedsScroll(contentHeight, viewportHeight);

            float before = scrollRect.verticalNormalizedPosition;
            bool wasOutOfRange = before < 0f || before > 1f;

            float target = !needs
                ? 1f
                : (resetToTop ? 1f : StorageGridMath.ClampNormalizedPosition(before));

            // 写 vertical / 位置会同步触发 onValueChanged，此时网格窗口已是最新，无需重排。
            suppressScrollCallback = true;
            scrollRect.vertical = needs;
            scrollRect.verticalNormalizedPosition = target;
            suppressScrollCallback = false;

            // 位置被钳制过 → 窗口必须按新位置重排，否则会停留在旧行。
            if (needs && Mathf.Abs(target - before) > 1e-4f)
                RebuildWindow(columnsCache, CellWidth, CellHeight, rowHeightCache, layoutRowsCache);

            if (needs && wasOutOfRange && !clampWarned)
            {
                clampWarned = true;
                GameLog.WarnAlways(LogCategory.UI,
                    $"[{nameof(StorageGridView)}] verticalNormalizedPosition 越界，已钳回 [0,1]。" +
                    "建议把 ScrollRect.movementType 设为 Clamped。");
            }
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

        // ------------------------------------------------------------------ 绑定

        /// <summary>把窗口内的实例绑到绝对格号对应的条目；窗口外实例保持隐藏。</summary>
        private void BindCells()
        {
            if (window.Count == 0)
            {
                for (int i = 0; i < cells.Count; i++)
                {
                    var cell = cells[i];
                    if (cell && cell.gameObject.activeSelf) cell.BindEmpty();
                }
                return;
            }

            int firstRow = window.First;
            int columns = Mathf.Max(1, columnsCache);
            int count = items.Count;

            for (int i = 0; i < cells.Count; i++)
            {
                var cell = cells[i];
                if (!cell) continue;

                int absRow = firstRow + i / columns;
                if (!cell.gameObject.activeSelf || absRow > window.Last) continue;

                int absIndex = absRow * columns + i % columns;
                if (absIndex < count) cell.Bind(items[absIndex], absIndex);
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
            UnsubscribeScroll();
            for (int i = 0; i < cells.Count; i++)
                if (cells[i]) cells[i].Clicked -= OnCellClicked;
        }
    }
}
