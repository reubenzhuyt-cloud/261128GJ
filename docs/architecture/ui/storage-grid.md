# Storage Grid

> last-verified: 36ae86e @ 2026-12-04

## 职责范围
拥有背包/仓库网格与单元格的排版。不负责物品数据与图标绑定（见 data/item-catalog.md），不负责页面级布局（见 bootstrap/scene.md）。

## 关键路径
- `261128GJ/Assets/Scripts/UI/Storage/StorageGridView.cs` — 网格容器、列数推导与虚拟化
- `261128GJ/Assets/Scripts/UI/Storage/StorageGridMath.cs` — 排版/滚动/虚拟化纯函数
- `261128GJ/Assets/Prefabs/UI/StorageGrid.prefab` — 网格根自带 ScrollRect 并绑定 `StorageGridView.scrollRect` (`:273`)
- `261128GJ/Assets/Scripts/Core/StorageCapacityDefaults.cs` — 容量真源 50/1000
- `261128GJ/Assets/Scripts/UI/Storage/StorageCellView.cs` — 单元格（图标 + 数量 + 稀有度）
- `261128GJ/Assets/Prefabs/UI/StorageGrid.prefab`、`StorageCell.prefab` — 预制体真源

## 核心符号
- `StorageGridView` (`StorageGridView.cs`) — `mode`（`StorageGridMode.Bag/Ware`）、`SetItems`(`:210`)/`Refresh`(`:243`)/`ScrollToTop()`(`:252`)；序列化字段 `minCellWidth=48`/`maxColumns=8`/`bufferRows=2`/`maxInstances=240`/`forceClamped=true` (`:46`–`:69`)；只读 `InstanceCount`(`:102`)/`VisibleRows`(`:105`)。`ownsScroll`/`ancestorScroll` (`:84`/`:81`) 用 `IsOwnScroll` (`:177`) 只认本网格两代内的 ScrollRect，只监听祖先、绝不改写其属性（修 P2 `gearGrid` 误认整页滚动器）。`movementType` 强制 `Clamped`。
- `StorageGridMath` (`StorageGridMath.cs:12`) — 纯函数 `ResolveColumns(usableWidth,minCellWidth,gap,maxColumns)` (`:45`，几何推导不再写死 5/6)、`FitCellWidth` (`:62`)、`ScrollOffsetFromTop` (`:74`)、`VisibleRowRange`(`:101`)/`RowRange`(`:82`)、`ContentRows`/`VisibleRows`/`ContentHeight`/`RowHeight`/`NeedsScroll`/`ClampNormalizedPosition`/`ClampTrack`/`ClampPage`/`InstanceBudget`(`:188`)；`DefaultBagCapacity`/`DefaultWarehouseCapacity` (`:30`/`:33`) 引用 Core 常量。
- 虚拟化：`EnsureCellPool` 只建 `InstanceBudget(可见行,列,bufferRows=2,maxInstances=240)` 个实例（按条目数封顶），多余 `SetActive(false)` 复用，容器高度仍按总行数写；`CellContainer` 的 anchor 运行期统一为 (0,1)-(1,1)+pivot(0,1)。
- `StorageCellView` — 图标用 `IconThumb`（缩略图 → 大图 → `glyph` 顺序），`Image.preserveAspect = true`。

## 依赖关系
- 上游: data/item-catalog.md、ui/prefabs.md。
- 下游: ui/p1-expedition.md（背包/仓库）、ui/p2-character.md（`gearGrid`）、tests/playmode.md。

## 数据与配置
- 列数由 `minCellWidth`（默认 48）几何推导，不再用预制体格宽 68；`UiTheme.GridColumns` 现为 8（上限语义，`UiTheme.cs:49`）。容量真源 `StorageCapacityDefaults.Bag=50`/`Warehouse=1000`（`StorageCapacityDefaults.cs:11`–`:12`），`ExpeditionRules.json` 的 `daily.bagCapacity/warehouseCapacity` 现为 50/1000，可覆盖。
- `Gap`/`Pad*` 从 `const` 改为序列化字段，默认值仍取 `StorageGridMath.Default*`。

## 已知约束 / 坑
- 改 `StorageCell.prefab` 的编排尺寸会直接改变列数与每行可见格数；`cellPrefab` 缺失时回退旧视口算法并只告警一次。
- 不要恢复「由视口反推格子」或运行期图标缩放（`IconZoom.cs` 已回退删除），图标尺寸交回预制体作者。
- 尺寸换算：Canvas 参考宽 430、实机 1280px 时 `scaleFactor≈2.974`，64 逻辑单位 ≈ 190px；64×64 缩略图在格子里会被放大约 3×。
- 改 `StorageCell.prefab` 的 68 不再改变列数，只有改 `minCellWidth` 才会；预制体尺寸仍决定格内图标比例。
- 滚动接线在预制体层已落地：`StorageGrid.prefab` 根节点自带 `ScrollRect`（content=`CellContainer`、viewport=`Viewport`、Vertical=1，`StorageGrid.prefab:298`–`:307`），并绑定到 `StorageGridView.scrollRect` (`:273`)、`forceClamped: 1` (`:274`)；运行时由代码把 `movementType` 强制为 `Clamped`，不要再把「网格无 ScrollRect / 不可滚」当成现状。场景 `P2`/`P3` 页级 ScrollRect (`ExpeditionPreview.unity:12003`/`:16345`) 与本网格的滚动是两层，勿混改。
- 虚拟化尚未做「按滚动位置平移行窗口」：仓库填到 1000 条时，滚到底部靠后条目会因实例不足不可见（<240 条时行为正确）；需补按偏移重绑实例的窗口逻辑。
- `maxInstances=240` 是硬上限；视口若能同时显示 >240 格需同步调高。

## Links
- Parent: INDEX.md