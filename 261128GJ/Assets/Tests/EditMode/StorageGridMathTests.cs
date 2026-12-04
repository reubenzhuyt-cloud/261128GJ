using ExpeditionAnew.Core;
using ExpeditionAnew.UI;
using NUnit.Framework;

/// <summary>
/// 仓库网格与分页边界的纯计算：列数推导、行数/高度、滚动钳制、虚拟化预算、分页钳制。
/// 不碰 Unity 对象，也不依赖场景。
/// </summary>
public sealed class StorageGridMathTests
{
    private const float Gap = StorageGridMath.DefaultGap;

    // ------------------------------------------------------------------ 列数（不溢出）

    [Test]
    public void ColumnsFitWithoutOverflow()
    {
        // 视口可用宽 400，格宽 68，间距 3：n*68 + (n-1)*3 <= 400 → n <= 5.6 → 5
        int columns = StorageGridMath.ResolveColumns(400f, 68f, Gap);
        Assert.That(columns, Is.EqualTo(5));

        float used = columns * 68f + (columns - 1) * Gap;
        Assert.That(used, Is.LessThanOrEqualTo(400f), "排出的总宽不得超出可用宽度。");
    }

    // ------------------------------------------------------------------ 最小格宽 → 列数

    [Test]
    public void MinCellWidthYieldsSevenColumnsAtPhoneWidth()
    {
        // 视口 422、左右各 12 → 可用 398；minCellWidth 48、间距 3
        // n <= (398+3)/(48+3) = 7.86 → 7 列
        float usable = 422f - StorageGridMath.DefaultPadLeft - StorageGridMath.DefaultPadRight;
        int columns = StorageGridMath.ResolveColumns(usable, 48f, Gap);
        Assert.That(columns, Is.EqualTo(7), "422 宽视口必须排出 7 列。");

        float cell = StorageGridMath.FitCellWidth(usable, columns, Gap);
        Assert.That(cell, Is.EqualTo((usable - 6 * Gap) / 7f).Within(.001f));
        Assert.That(columns * cell + (columns - 1) * Gap, Is.LessThanOrEqualTo(usable + .01f),
            "均分后的总宽不得溢出。");
    }

    [Test]
    public void MinCellWidthYieldsThreeColumnsAtNarrowWidth()
    {
        // 可用 200：(200+3)/(48+3) = 3.98 → 3 列
        int columns = StorageGridMath.ResolveColumns(200f, 48f, Gap);
        Assert.That(columns, Is.EqualTo(3), "200 宽必须排出 3 列。");
    }

    [Test]
    public void ExtremelyNarrowViewportFallsBackToOneColumn()
    {
        Assert.That(StorageGridMath.ResolveColumns(20f, 48f, Gap), Is.EqualTo(1), "极窄视口只能 1 列。");
        Assert.That(StorageGridMath.ResolveColumns(1f, 400f, Gap), Is.EqualTo(1));
        Assert.That(StorageGridMath.ResolveColumns(0f, 48f, Gap), Is.EqualTo(1));
    }

    [Test]
    public void FitCellWidthNeverBelowMinimum()
    {
        float cell = StorageGridMath.FitCellWidth(200f, 3, Gap, 48f);
        Assert.That(cell, Is.GreaterThanOrEqualTo(48f), "实际格宽不得低于最小格宽。");

        Assert.That(StorageGridMath.FitCellWidth(0f, 3, Gap, 48f), Is.EqualTo(48f), "无宽度时退回最小值。");
        Assert.That(StorageGridMath.FitCellWidth(400f, 0, Gap, 48f), Is.EqualTo(48f), "列数非法时退回最小值。");
    }

    [Test]
    public void MaxColumnsStillCapsDerivedColumns()
    {
        float usable = 2000f;
        Assert.That(StorageGridMath.ResolveColumns(usable, 48f, Gap, 8), Is.EqualTo(8), "硬上限生效。");
        Assert.That(StorageGridMath.ResolveColumns(usable, 48f, Gap, 0), Is.GreaterThan(8), "0 表示不限制。");
    }

    [TestCase(400f, 68f)]
    [TestCase(430f, 68f)]
    [TestCase(300f, 44f)]
    [TestCase(720f, 68f)]
    [TestCase(1080f, 96f)]
    public void ColumnsNeverOverflowForCommonViewports(float usable, float cell)
    {
        int columns = StorageGridMath.ResolveColumns(usable, cell, Gap);
        Assert.That(columns, Is.GreaterThanOrEqualTo(1));

        float used = columns * cell + (columns - 1) * Gap;
        Assert.That(used, Is.LessThanOrEqualTo(usable + 0.01f),
            $"usable={usable} cell={cell} 排出 {columns} 列总宽 {used} 溢出。");
    }

    [Test]
    public void ExactlyFitsBoundary()
    {
        // 5 格 + 4 间距 = 5*68 + 4*3 = 352，正好容纳
        int columns = StorageGridMath.ResolveColumns(352f, 68f, Gap);
        Assert.That(columns, Is.EqualTo(5), "刚好容纳时必须算进去。");
    }

    [Test]
    public void OnePixelShortDropsAColumn()
    {
        int columns = StorageGridMath.ResolveColumns(351f, 68f, Gap);
        Assert.That(columns, Is.EqualTo(4), "差 1px 就必须少一列，否则会溢出。");
    }

    [Test]
    public void OversizedViewportDoesNotOverflow()
    {
        // 超宽视口：能放很多格，但必须仍然严格不溢出。
        int columns = StorageGridMath.ResolveColumns(2000f, 68f, Gap);
        float used = columns * 68f + (columns - 1) * Gap;
        Assert.That(used, Is.LessThanOrEqualTo(2000f));
        Assert.That(columns, Is.GreaterThan(20), "超宽视口应当排出很多列。");
    }

    [Test]
    public void MaxColumnsCapsOnlyWhenPositive()
    {
        Assert.That(StorageGridMath.ResolveColumns(2000f, 68f, Gap, 8), Is.EqualTo(8), "显式上限生效。");
        Assert.That(StorageGridMath.ResolveColumns(2000f, 68f, Gap, 0), Is.GreaterThan(8), "0 表示不限制。");
    }

    [Test]
    public void DegenerateInputsReturnAtLeastOne()
    {
        Assert.That(StorageGridMath.ResolveColumns(0f, 68f, Gap), Is.EqualTo(1));
        Assert.That(StorageGridMath.ResolveColumns(-10f, 68f, Gap), Is.EqualTo(1));
        Assert.That(StorageGridMath.ResolveColumns(400f, 0f, Gap), Is.GreaterThanOrEqualTo(1));
    }

    // ------------------------------------------------------------------ 行数与内容高

    [Test]
    public void ContentRowsRoundsUp()
    {
        Assert.That(StorageGridMath.ContentRows(0, 5), Is.Zero);
        Assert.That(StorageGridMath.ContentRows(1, 5), Is.EqualTo(1));
        Assert.That(StorageGridMath.ContentRows(5, 5), Is.EqualTo(1));
        Assert.That(StorageGridMath.ContentRows(6, 5), Is.EqualTo(2));
        Assert.That(StorageGridMath.ContentRows(50, 5), Is.EqualTo(10));
        Assert.That(StorageGridMath.ContentRows(1000, 5), Is.EqualTo(200));
    }

    [Test]
    public void ContentRowsGuardsBadColumns()
    {
        Assert.That(StorageGridMath.ContentRows(10, 0), Is.Zero);
        Assert.That(StorageGridMath.ContentRows(0, 0), Is.Zero);
    }

    [Test]
    public void VisibleRowsUsesUsableViewport()
    {
        // 视口高 300，上下各 8 → 可用 284；行距 68+3=71 → 4 行
        float rowHeight = StorageGridMath.RowHeight(68f, Gap);
        Assert.That(rowHeight, Is.EqualTo(71f).Within(0.001f));

        int rows = StorageGridMath.VisibleRows(300f, rowHeight);
        Assert.That(rows, Is.EqualTo(4), "300 高只能完整放下 4 行。");
    }

    [Test]
    public void VisibleRowsAtLeastOneWhenTiny()
    {
        Assert.That(StorageGridMath.VisibleRows(10f, 71f), Is.EqualTo(1), "再矮也算 1 行，不能是 0。");
        Assert.That(StorageGridMath.VisibleRows(0f, 71f), Is.Zero, "尺寸未布局时返回 0 由调用方兜底。");
    }

    [Test]
    public void ContentHeightGrowsWithRows()
    {
        float rowHeight = 71f;
        float oneRow = StorageGridMath.ContentHeight(1, rowHeight);
        float tenRows = StorageGridMath.ContentHeight(10, rowHeight);

        Assert.That(oneRow, Is.EqualTo(71f + 8f + 8f).Within(0.001f));
        Assert.That(tenRows, Is.EqualTo(10 * 71f + 8f + 8f).Within(0.001f));
        Assert.That(tenRows, Is.GreaterThan(oneRow));
    }

    [Test]
    public void RowHeightHonoursMinimum()
    {
        Assert.That(StorageGridMath.RowHeight(5f, Gap),
            Is.EqualTo(StorageGridMath.MinimumRowHeight + Gap).Within(0.001f),
            "格子极小时行距不得塌陷。");
    }

    // ------------------------------------------------------------------ 滚动

    [Test]
    public void NeedsScrollOnlyWhenContentExceedsViewport()
    {
        Assert.That(StorageGridMath.NeedsScroll(1000f, 300f), Is.True);
        Assert.That(StorageGridMath.NeedsScroll(100f, 300f), Is.False);
        Assert.That(StorageGridMath.NeedsScroll(300f, 300f), Is.False, "刚好一屏不应该需要滚动。");
    }

    [TestCase(-5f, 0f)]
    [TestCase(0f, 0f)]
    [TestCase(0.5f, 0.5f)]
    [TestCase(1f, 1f)]
    [TestCase(2.5f, 1f)]
    public void ClampNormalizedPositionBounds(float input, float expected)
    {
        Assert.That(StorageGridMath.ClampNormalizedPosition(input), Is.EqualTo(expected).Within(1e-5f));
    }

    // ------------------------------------------------------------------ 虚拟化预算

    [Test]
    public void InstanceBudgetCoversVisibleRowsPlusBuffer()
    {
        // 可见 4 行、5 列、缓冲 2 行 → (4+4)*5 = 40
        int budget = StorageGridMath.InstanceBudget(4, 5, 2);
        Assert.That(budget, Is.EqualTo(40));
    }

    [Test]
    public void InstanceBudgetIsFarBelowThousandCellWarehouse()
    {
        int budget = StorageGridMath.InstanceBudget(6, 5, 2);
        Assert.That(budget, Is.LessThan(200), "1000 格仓库的实例预算必须远小于 1000。");
        Assert.That(budget, Is.GreaterThan(0));
    }

    [Test]
    public void InstanceBudgetHonoursHardCap()
    {
        Assert.That(StorageGridMath.InstanceBudget(50, 20, 2, 240), Is.EqualTo(240), "硬上限生效。");
    }

    [Test]
    public void InstanceBudgetDegenerateReturnsZero()
    {
        Assert.That(StorageGridMath.InstanceBudget(0, 5), Is.Zero);
        Assert.That(StorageGridMath.InstanceBudget(4, 0), Is.Zero);
    }

    // ------------------------------------------------------------------ 容量默认值

    [Test]
    public void CapacityDefaultsMatchUserRequirement()
    {
        Assert.That(StorageCapacityDefaults.Bag, Is.EqualTo(50), "背包默认 50 格。");
        Assert.That(StorageCapacityDefaults.Warehouse, Is.EqualTo(1000), "仓库默认 1000 格。");
    }

    [Test]
    public void GridMathExposesSameDefaultsAsCore()
    {
        Assert.That(StorageGridMath.DefaultBagCapacity, Is.EqualTo(StorageCapacityDefaults.Bag));
        Assert.That(StorageGridMath.DefaultWarehouseCapacity, Is.EqualTo(StorageCapacityDefaults.Warehouse));
    }

    // ------------------------------------------------------------------ 分页钳制

    [Test]
    public void ClampPageKeepsInRange()
    {
        Assert.That(StorageGridMath.ClampPage(-1, 3), Is.Zero, "首页之前钳到 0。");
        Assert.That(StorageGridMath.ClampPage(0, 3), Is.Zero);
        Assert.That(StorageGridMath.ClampPage(2, 3), Is.EqualTo(2));
        Assert.That(StorageGridMath.ClampPage(3, 3), Is.EqualTo(2), "末页之后钳到最后。");
        Assert.That(StorageGridMath.ClampPage(9, 3), Is.EqualTo(2));
    }

    [Test]
    public void ClampTrackPreventsOverscroll()
    {
        const float minX = -860f; // 第 3 页（430*2）
        const float maxX = 0f;

        Assert.That(StorageGridMath.ClampTrack(120f, minX, maxX), Is.EqualTo(0f),
            "首尾钳制：往右拖不得超过首页基准。");
        Assert.That(StorageGridMath.ClampTrack(-900f, minX, maxX), Is.EqualTo(-860f),
            "往左拖不得超过末页基准。");
        Assert.That(StorageGridMath.ClampTrack(-430f, minX, maxX), Is.EqualTo(-430f), "页内位移保持原样。");
    }

    [Test]
    public void ClampTrackHandlesSwappedBounds()
    {
        Assert.That(StorageGridMath.ClampTrack(50f, 0f, -860f), Is.EqualTo(0f));
    }

    // ------------------------------------------------------------------ 虚拟化窗口

    private const float RowH = 49f;
    private const float ViewH = 200f;

    [Test]
    public void VisibleRowRangeAtTopStartsAtZero()
    {
        var range = StorageGridMath.VisibleRowRange(0f, RowH, ViewH, 2, 100);

        Assert.That(range.First, Is.Zero, "顶部窗口必须从第 0 行开始（无负行）。");
        // 200/49 = 4.08 → 可见到第 4 行（部分可见），+2 缓冲 → 末行 6
        Assert.That(range.Last, Is.EqualTo(6));
        Assert.That(range.Count, Is.EqualTo(7));
    }

    [Test]
    public void VisibleRowRangeInMiddleIsCentredOnOffset()
    {
        // 偏移 10 行：10*49 = 490 → 首个可见行 10，可见到 14，±2 缓冲 → 8..16
        var range = StorageGridMath.VisibleRowRange(10 * RowH, RowH, ViewH, 2, 100);

        Assert.That(range.First, Is.EqualTo(8));
        Assert.That(range.Last, Is.EqualTo(16));
    }

    [Test]
    public void VisibleRowRangeAtBottomClampsToTotalRows()
    {
        // 滚到最底：偏移 = 内容高 − 视口高；结果末行不得超过 99
        var range = StorageGridMath.VisibleRowRange(100 * RowH, RowH, ViewH, 2, 100);

        Assert.That(range.Last, Is.EqualTo(99), "末行不得超过 totalRows−1。");
        Assert.That(range.First, Is.LessThanOrEqualTo(range.Last));
        Assert.That(range.First, Is.GreaterThanOrEqualTo(0));
    }

    [Test]
    public void VisibleRowRangeCoversAllRowsWhenFewerThanViewport()
    {
        // 只有 2 行内容，视口能放 5 行：不得越界，且必须覆盖全部内容行
        var range = StorageGridMath.VisibleRowRange(0f, RowH, ViewH, 2, 2);

        Assert.That(range.First, Is.Zero);
        Assert.That(range.Last, Is.EqualTo(1));
        Assert.That(range.Count, Is.EqualTo(2), "内容少于可见行时必须完整覆盖，不多建实例。");
    }

    [Test]
    public void VisibleRowRangeIsEmptyForNoRows()
    {
        var range = StorageGridMath.VisibleRowRange(0f, RowH, ViewH, 2, 0);
        Assert.That(range.Count, Is.Zero, "零行时区间必须为空。");

        var degenerate = StorageGridMath.VisibleRowRange(0f, 0f, ViewH, 2, 10);
        Assert.That(degenerate.Count, Is.Zero, "行高非法时区间必须为空。");
    }

    [Test]
    public void VisibleRowRangeNeverExceedsBudgetForThousandRows()
    {
        // 1000 行、视口 200/行高 49、缓冲 2 行 → 窗口恒定 ≤ 10 行，与总行数无关
        var middle = StorageGridMath.VisibleRowRange(500 * RowH, RowH, ViewH, 2, 1000);
        Assert.That(middle.Count, Is.LessThanOrEqualTo(10), "窗口行数必须有上限，不随总行数增长。");
        Assert.That(middle.Count, Is.GreaterThan(0));

        foreach (float row in new[] { 0f, 100f, 500f, 990f })
        {
            var range = StorageGridMath.VisibleRowRange(row * RowH, RowH, ViewH, 2, 1000);
            Assert.That(range.Count, Is.LessThanOrEqualTo(10),
                $"第 {row} 行的窗口必须有上限（首/末行因钳制会略小）。");
            Assert.That(range.Count, Is.GreaterThan(0));
        }

        Assert.That(middle.Count, Is.LessThan(1000 / 50), "1000 格仓库的窗口必须远小于总行数。");
    }

    // ------------------------------------------------------------------ 滚动偏移不越界

    [Test]
    public void ScrollOffsetIsZeroWhenContentFits()
    {
        Assert.That(StorageGridMath.ScrollOffsetFromTop(1f, 100f, 300f), Is.Zero,
            "内容不足一屏不得产生偏移。");
        Assert.That(StorageGridMath.ScrollOffsetFromTop(0.3f, 300f, 300f), Is.Zero,
            "刚好一屏同样不产生偏移。");
    }

    [Test]
    public void ScrollOffsetGrowsTowardBottomAndIsClamped()
    {
        // 内容 1000，视口 200 → 可滚 800
        Assert.That(StorageGridMath.ScrollOffsetFromTop(1f, 1000f, 200f), Is.Zero, "顶部偏移为 0。");
        Assert.That(StorageGridMath.ScrollOffsetFromTop(0f, 1000f, 200f), Is.EqualTo(800f).Within(.001f),
            "底部偏移等于可滚距离。");
        Assert.That(StorageGridMath.ScrollOffsetFromTop(-5f, 1000f, 200f), Is.EqualTo(800f).Within(.001f),
            "越界归一化位置必须被钳住，不得产生超过可滚距离的偏移。");
        Assert.That(StorageGridMath.ScrollOffsetFromTop(9f, 1000f, 200f), Is.Zero,
            "超过 1 的归一化位置钳到顶部。");
    }
}
