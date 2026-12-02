# World Layer

> last-verified: 5dbaf0c @ 2026-12-02

## 职责范围
拥有 UI 背后的世界画面：按当前页切换背景精灵与相机底色。不负责页面内控件，不负责物品图标（见 ui/sheets.md、ui/storage-grid.md）。

## 关键路径
- `261128GJ/Assets/Scripts/UI/World/WorldSceneState.cs` — 世界状态枚举与页号映射
- `261128GJ/Assets/Scripts/UI/World/WorldScenePresenter.cs` — 状态 → 精灵/相机的表现器
- `261128GJ/Assets/Scenes/ExpeditionPreview.unity` — `Background Camera`、`/Game/Battle` 等世界节点
- `261128GJ/Assets/Textures/Icon/` — 世界精灵来源（Sprite 导入）

## 核心符号
- `WorldSceneState` (`WorldSceneState.cs:10`) — `Battle=0`（P1）、`Camp=1`（P2）、`Settings=2`（P3），语义命名取代散落的 `SetActive`。
- `WorldSceneStateMap.FromPage(int)` (`WorldSceneState.cs:20`) — 页号 → 世界状态；越界落到 `Battle`，与 pager 钳制一致。
- `WorldScenePresenter` (`WorldScenePresenter.cs:22`) — 序列化 `entries[]`（`WorldEntry{ state; root; artwork; backgroundCamera; cameraBackground }`）、`crossFade`、`initialState`；`ApplyPage(int)` (`:75`)、`ApplyState(WorldSceneState,bool)` (`:81`)、`Current` (`:63`)、`HasEntry(...)` (`:159`)。
- `WorldScenePresenter.CrossFadeSeconds` (`:45`) — 默认 0.15s 交叉淡入。

## 依赖关系
- 上游: UnityEngine（SpriteRenderer / Camera / CanvasGroup）、bootstrap/scene.md。
- 下游: bootstrap/composition-root.md（按页驱动）、ui/navigation.md（页号来源）。

## 数据与配置
- 世界精灵在 `Assets/Textures/Icon/` 下按 Sprite（Single、PPU 100、无 mipmap）导入。
- 相机底色由 `backgroundCamera` 的 `clearFlags/backgroundColor` 与 `WorldEntry.cameraBackground` 决定。

## 已知约束 / 坑
- 相机若未设 `tag=MainCamera` / `cullingMask=Everything`，世界精灵不可见；改相机会影响所有页。
- P2/P3 页根 `Image` 已 `enabled=false`（组件保留），否则不透明整页底色会挡住世界层。
- 3D 光照图标管线（`Assets/Materials/IconLit3D.mat`、`Assets/Shaders/IconLit3D.shader`、`Assets/Meshes/IconQuad.asset`）仍在途，场景接线以当前序列化为准，不要据文档假设已启用。

## Links
- Parent: INDEX.md