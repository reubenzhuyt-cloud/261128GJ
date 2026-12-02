# Storage Grid

> last-verified: 5dbaf0c @ 2026-12-02

## 职责范围
拥有背包/仓库网格与单元格的排版。不负责物品数据与图标绑定（见 data/item-catalog.md），不负责页面级布局（见 bootstrap/scene.md）。

## 关键路径
- `261128GJ/Assets/Scripts/UI/Storage/StorageGridView.cs` — 网格容器与列数推导
- `261128GJ/Assets/Scripts/UI/Storage/StorageCellView.cs` — 单元格（图标 + 数量 + 稀有度）
- `261128GJ/Assets/Prefabs/UI/StorageGrid.prefab`、`StorageCell.prefab` — 预制体真源

## 核心符号
- `StorageGridView` (`StorageGridView.cs`) — `mode`（`StorageGridMode.Bag/Ware`）、`SetItems(...)`；只读 `CellWidth` (`:73`)/`ColumnCount` (`:79`)/`VisibleRowCount` (`:83`)/`RequiresScroll` (`:87`)。
- `StorageGridView.ResolveColumns(usableWidth, cellWidth)` (`:259`) — `floor((usable+Gap)/(cellWidth+Gap))`，再由 `maxColumns`（默认 6，`:61`）钳制。
- `StorageGridView` 单元格尺寸 — 读 `cellPrefab` 根 rect（格宽 = `rect.width`，格高 = `rect.height` 且 ≤0 时退回格宽），只写 `sizeDelta`，不覆写 `anchorMin/anchorMax/pivot`。
- `StorageCellView` — 图标用 `IconThumb`（缩略图 → 大图 → `glyph` 顺序），`Image.preserveAspect = true`。

## 依赖关系
- 上游: data/item-catalog.md、ui/prefabs.md。
- 下游: ui/p1-expedition.md（背包/仓库）、ui/p2-character.md（`gearGrid`）、tests/playmode.md。

## 数据与配置
- 格尺寸远真源是 `StorageCell.prefab` 的编排尺寸（`sizeDelta=(68,0)` + `AspectRatioFitter` `WidthControlsHeight`），不在代码里换算。
- `maxColumns`、`Gap`、`Pad*` 为网格序列化字段。

## 已知约束 / 坑
- 改 `StorageCell.prefab` 的编排尺寸会直接改变列数与每行可见格数；`cellPrefab` 缺失时回退旧视口算法并只告警一次。
- 不要恢复「由视口反推格子」或运行期图标缩放（`IconZoom.cs` 已回退删除），图标尺寸交回预制体作者。
- 尺寸换算：Canvas 参考宽 430、实机 1280px 时 `scaleFactor≈2.974`，64 逻辑单位 ≈ 190px；64×64 缩略图在格子里会被放大约 3×。
- 若强行调 `maxColumns` 到 6 且视口不足以容下，图标会溢出格子（历史实测 5 列才正确）。

## Links
- Parent: INDEX.md