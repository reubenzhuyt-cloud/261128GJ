# TODO

> 未完成的接线与已知缺口。完成一项就划掉并写清 commit。

## UI / 手势

- [ ] **P1 背包网格缺 ScrollRect，竖直方向滚不动**
  - 现状：`Game UI/.../Loot` → `BagGrid` 祖先链上**没有** `ScrollRect`（用户已确认）。
  - `StorageGridView`（`261128GJ/Assets/Scripts/UI/Storage/StorageGridView.cs:96`）靠 `GetComponentInParent<ScrollRect>()` 找滚动容器，找不到只在 `:177` 告警一次并用 `RectMask2D` 裁切，因此内容超出视口也滚不了。
  - 要做的：在 `Loot` 下新增一个竖向 `ScrollRect`，`Content` 指向 `BagGrid` 的容器节点，`Viewport` 复用现有 `RectMask2D` 节点，`m_Horizontal: 0` / `m_Vertical: 1` / `m_MovementType: Elastic`。
  - 副作用：加完之后 `PagePager` 的竖直手势会自动走 `DecideGesture(axis=Vertical, owner=Scroll)` → `Scroll` 分支，Pager 侧不需要额外代码。
  - 同时确认 `WarehouseGrid` 是否需要同样的处理。

- [ ] **`Assets/Materials/SpriteLit2D.mat` 已被删除**
  - 曾提交过（commit `efba0d5`），后来在工作区被删。`SpriteLit2D.shader` 仍在。
  - 需要决定：恢复该材质，或连同 shader 一起删除，避免留下无材质的 shader。

- [ ] **`Assets/Materials/IconLit3D 2.mat` 命名不规范**
  - 带空格和数字后缀（`IconLit3D 1.mat` 同问题，已计划改名为 `Sprite3D.mat`）。
  - 被 `/inspector/ShowPlane` 上方的 Plane 使用，改名需保留 GUID。

## 数据 / 内容

- [ ] **装备 `g1`–`g9` 的详情视图是空白**
  - 这 9 件装备的 `Icon` 与 `IconThumb` 两级贴图都为 `null`，检视面片没有可显示的图。
  - 待选定方案：补图标 / 新增 `ArtGlyph` + `ArtGlyphBg` 节点走字形回退 / 恢复稀有度色块。

- [ ] **56 个收集品仍是占位数据**
  - `value: 0`、`description: "[占位] 待策划案数值"`；`Sell` 因 `value <= 0` 拒绝出售；没有任何掉落来源；`codex` 未实现。
  - 另有 4 个条目缺失（秘银锭、黑晶矿粒、王国旧铜币、旧军旗碎片）、2 个被改名（活木条→活木皮、循环石环碎块→循石环碎块）。

- [ ] **8 个装备的属性/价格超出设计文档 §5.1.2 范围**
  - 另统计到 9 处硬编码数值违规（应移入 `Assets/Data/Rules/ExpeditionRules.json`）。

## 渲染

- [ ] **`ShowPlane` 是水平地板，不是竖直背板**
  - `/inspector/ShowPlane` 的内置 Plane 网格 `rotation = (0,0,0)`，法线朝上，只作为受光底板使用。若要当作立牌背板需要旋转。

- [ ] **`/inspector/IconPivot/Icon3D` 的 `localPosition.y` 仍为 −1**
  - 这是旋转偏心 78 px 的直接原因。归零即可（`y: -1 → 0`，`z` 保持 3.02）。
