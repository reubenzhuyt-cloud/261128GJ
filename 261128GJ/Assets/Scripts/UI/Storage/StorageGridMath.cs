using UnityEngine;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 仓库网格的全部纯计算：列数推导、可见行数、内容高度、滚动位置钳制。
    /// 刻意不碰 Unity 对象，便于 EditMode 直接断言。
    ///
    /// 尺寸真源是 `StorageCell.prefab` 的编排尺寸（不是视口反推）：
    /// 列数 = 可用宽度能整格放下的数量，公式反推自「n 格 + (n−1) 个 Gap ≤ 可用宽度」。
    /// </summary>
    public static class StorageGridMath
    {
        /// <summary>格子间距（画布单位）。</summary>
        public const float DefaultGap = 3f;

        /// <summary>视口左右内边距之和的一半（保留常量供调用方引用）。</summary>
        public const float DefaultPadLeft = 12f;
        public const float DefaultPadRight = 12f;
        public const float DefaultPadTop = 8f;
        public const float DefaultPadBottom = 8f;

        /// <summary>格子最小可读尺寸；低于它整片网格会被压成细线。</summary>
        public const float MinimumCellSize = 12f;

        /// <summary>行高下限，避免单元格过小时行距塌陷。</summary>
        public const float MinimumRowHeight = 24f;

        /// <summary>兜底容量：背包 50 格（真源在 <see cref="ExpeditionAnew.Core.StorageCapacityDefaults"/>）。</summary>
        public const int DefaultBagCapacity = ExpeditionAnew.Core.StorageCapacityDefaults.Bag;

        /// <summary>兜底容量：仓库 1000 格（真源在 <see cref="ExpeditionAnew.Core.StorageCapacityDefaults"/>）。</summary>
        public const int DefaultWarehouseCapacity = ExpeditionAnew.Core.StorageCapacityDefaults.Warehouse;

        /// <summary>
        /// 列数 = 可用宽度能放下的「最小格宽」数量。
        /// 这里的分母是**最小可接受格宽**，不是预制体固有格宽：格宽随列数拉伸填满一屏，
        /// 因此 422 宽视口（可用 398）、间距 3、最小格宽 48 会推出 7 列而不是 5 列。
        /// 只按几何推导；调用方若要限宽可传 <paramref name="maxColumns"/>。
        /// </summary>
        /// <param name="usableWidth">去掉左右内边距后的可用宽度。</param>
        /// <param name="minCellWidth">最小可接受格宽（列数上限由它决定）。</param>
        /// <param name="gap">格间距。</param>
        /// <param name="maxColumns">可选硬上限；≤0 表示不限制。</param>
        public static int ResolveColumns(float usableWidth, float minCellWidth, float gap = DefaultGap,
            int maxColumns = 0)
        {
            if (minCellWidth <= 0f) return Mathf.Max(1, maxColumns);
            if (usableWidth <= 0f) return 1;

            // n 格 + (n−1) 间距 ≤ usableWidth  ⇒  n ≤ (usableWidth + gap) / (minCellWidth + gap)
            int fit = Mathf.FloorToInt((usableWidth + gap) / (minCellWidth + gap));
            fit = Mathf.Max(1, fit);

            return maxColumns > 0 ? Mathf.Min(fit, maxColumns) : fit;
        }

        /// <summary>
        /// 列数确定后，把可用宽度均分给每一格（含间距）得到的实际格宽。
        /// 结果不会小于 <paramref name="minimumCellWidth"/>，避免视口异常时把格子压成一条线。
        /// </summary>
        public static float FitCellWidth(float usableWidth, int columns, float gap = DefaultGap,
            float minimumCellWidth = 0f)
        {
            if (columns <= 0 || usableWidth <= 0f) return Mathf.Max(0f, minimumCellWidth);
            float cell = (usableWidth - (columns - 1) * gap) / columns;
            return Mathf.Max(cell, minimumCellWidth);
        }

        /// <summary>
        /// 从顶部算起的滚动像素偏移。<c>verticalNormalizedPosition</c> 1 表示顶部，
        /// 内容不足一屏时恒为 0（不产生负偏移）。
        /// </summary>
        public static float ScrollOffsetFromTop(float normalizedPosition, float contentHeight, float viewportHeight)
        {
            float scrollable = Mathf.Max(0f, contentHeight - viewportHeight);
            if (scrollable <= 0f) return 0f;
            return (1f - Mathf.Clamp01(normalizedPosition)) * scrollable;
        }

        /// <summary>需要实例化/排布的行区间（闭区间）。<see cref="Count"/> 为 0 表示空。</summary>
        public readonly struct RowRange
        {
            public readonly int First;
            public readonly int Last;

            public RowRange(int first, int last)
            {
                First = first;
                Last = last;
            }

            public int Count => Last < First ? 0 : Last - First + 1;
        }

        /// <summary>
        /// 虚拟化的可见行区间：从 <paramref name="scrollOffset"/> 起，视口内可见行上下各外扩
        /// <paramref name="bufferRows"/> 行，并钳在 [0, totalRows−1]。
        /// 总行数少于可见行数时不会越界，也不会返回空区间（只要 totalRows &gt; 0）。
        /// </summary>
        public static RowRange VisibleRowRange(float scrollOffset, float rowHeight, float viewportHeight,
            int bufferRows, int totalRows)
        {
            if (totalRows <= 0 || rowHeight <= 0f) return new RowRange(0, -1);

            float offset = Mathf.Max(0f, scrollOffset);
            int firstVisible = Mathf.Clamp(Mathf.FloorToInt(offset / rowHeight), 0, totalRows - 1);

            int lastVisible;
            if (viewportHeight <= 0f)
            {
                lastVisible = firstVisible;
            }
            else
            {
                // 视口底边落在哪一行；减一个极小量避免「刚好一行高」多算一行。
                lastVisible = Mathf.FloorToInt((offset + viewportHeight - MinStep) / rowHeight);
            }

            int buffer = Mathf.Max(0, bufferRows);
            int first = Mathf.Clamp(firstVisible - buffer, 0, totalRows - 1);
            int last = Mathf.Clamp(lastVisible + buffer, first, totalRows - 1);
            return new RowRange(first, last);
        }

        /// <summary>浮点比较的极小量，用于「刚好整行」的边界判定。</summary>
        private const float MinStep = 1e-3f;

        /// <summary>内容需要的总行数（向上取整；0 条也为 0 行）。</summary>
        public static int ContentRows(int itemCount, int columns)
        {
            if (itemCount <= 0) return 0;
            if (columns <= 0) return 0;
            return (itemCount + columns - 1) / columns;
        }

        /// <summary>视口内能完整显示的行数（至少 1 行）。</summary>
        public static int VisibleRows(float viewportHeight, float rowHeight,
            float padTop = DefaultPadTop, float padBottom = DefaultPadBottom)
        {
            if (viewportHeight <= 0f || rowHeight <= 0f) return 0;
            float usable = Mathf.Max(0f, viewportHeight - padTop - padBottom);
            return Mathf.Max(1, Mathf.FloorToInt(usable / rowHeight));
        }

        /// <summary>内容总高度 = 行数 × 行距 + 上下内边距。</summary>
        public static float ContentHeight(int rows, float rowHeight,
            float padTop = DefaultPadTop, float padBottom = DefaultPadBottom)
        {
            if (rows <= 0) return padTop + padBottom;
            return rows * rowHeight + padTop + padBottom;
        }

        /// <summary>行距 = 格高（含最小行高） + 间距。</summary>
        public static float RowHeight(float cellHeight, float gap = DefaultGap) =>
            Mathf.Max(MinimumRowHeight, cellHeight) + gap;

        /// <summary>把归一化滚动位置钳到 [0,1]。ScrollRect 在内容不足一屏时会给出越界值。</summary>
        public static float ClampNormalizedPosition(float value) => Mathf.Clamp01(value);

        /// <summary>
        /// 内容是否需要滚动：内容总高 > 视口可用高。
        /// 相等时不需要（避免出现「能滚 1px」的抖动）。
        /// </summary>
        public static bool NeedsScroll(float contentHeight, float viewportHeight, float epsilon = 0.5f) =>
            contentHeight > viewportHeight + epsilon;

        /// <summary>
        /// 拖拽过程中的轨道 X 钳制：首尾页不产生向外的位移。
        /// </summary>
        /// <param name="rawX">未钳制的轨道 X。</param>
        /// <param name="minX">最右页（最后 index）的 X，负数。</param>
        /// <param name="maxX">首页的 X，通常为 0。</param>
        public static float ClampTrack(float rawX, float minX, float maxX) =>
            Mathf.Clamp(rawX, Mathf.Min(minX, maxX), Mathf.Max(minX, maxX));

        /// <summary>页号钳制：越界一律落到 [0, pageCount−1]。</summary>
        public static int ClampPage(int page, int pageCount) =>
            pageCount <= 0 ? 0 : Mathf.Clamp(page, 0, pageCount - 1);

        /// <summary>
        /// 虚拟化预算：只为「可见行 + 缓冲区」建实例，并给出上限。
        /// </summary>
        /// <param name="visibleRows">视口内完整可见的行数。</param>
        /// <param name="columns">每行列数。</param>
        /// <param name="bufferRows">上下各预留的缓冲行数。</param>
        /// <param name="maxCells">硬上限（防止异常视口把预算撑爆）。</param>
        public static int InstanceBudget(int visibleRows, int columns, int bufferRows = 2, int maxCells = 240)
        {
            if (visibleRows <= 0 || columns <= 0) return 0;
            int rows = visibleRows + Mathf.Max(0, bufferRows) * 2;
            return Mathf.Clamp(rows * columns, 0, Mathf.Max(0, maxCells));
        }
    }
}
