# PlayMode Tests

> last-verified: f5b892f @ 2026-12-02

## 职责范围
对真实 `ExpeditionPreview` 场景做端到端覆盖：按钮、指针拖拽、偏好持久化、装备与日循环流程。驱动真实 uGUI 事件处理器，不直接调方法。

## 关键路径
- `261128GJ/Assets/Tests/PlayMode/ExpeditionPreviewTests.cs`
- `261128GJ/Assets/Tests/PlayMode/Expedition.Navigation.PlayModeTests.asmdef`

## 核心符号
- `Expedition.Navigation.PlayModeTests` asmdef (`Expedition.Navigation.PlayModeTests.asmdef:2`) — 名称沿用旧值、无平台限制，引用已更新为 Core/Data/Gameplay/UI/Unity.ugui。
- `LoadIsolatedPreview` / `UnloadPreview` — 按精确路径加载/卸载 `Assets/Scenes/ExpeditionPreview.unity`。
- `ExpeditionPreviewRoutesButtonsAndPointerDrags` — 页签与 `PageScrollRect` 轴裁决。
- `EnterLeaveAndAcknowledgeThroughSceneButtons` — 进入→撤离→确认往返。
- `ResumeTheSameFightThenBeatBossAndUpgrade` — 重载确定性、Boss 奖励与升级购买。
- `BackpackTabScrollsLongLootListBackToTop` — 80 物品、格数统计、页签回到顶部。
- `CompareEquipAndRemoveWithPlayerButtons` — 对比覆盖层与穿戴/卸下。
- `SettingsStoreVolumeAndBothPreferences` — 音量与音效/震动开关持久化。

## 依赖关系
- 上游: bootstrap/Scene（场景路径）、bootstrap/CompositionRoot、ui/*、gameplay/*。
- 下游: 无。

## 数据与配置
- 使用 `Application.persistentDataPath/ExpeditionAnew`，用例间删档隔离。
- 按生成的按钮文本定位控件（如「雾行头盔  120」「穿戴」），文案变更会打断测试。

## 已知约束 / 坑
- 使用 `[UnityTest]` 协程，需要真实帧循环，不能放进 Editor-only 的 EditMode 程序集。
- 场景按精确路径加载；改名或移动会打断全部用例。
- CJK 字体覆盖依赖宿主 OS；`PortraitSafeArea` 断言字体含「远」。
- **PlayMode 测试正按新 UI 迁移，尚未通过**；上述用例按 legacy UI 编写，断言的按钮文本/页签与新视图未必一致。不得声称 PlayMode 全绿。
- delta #2 / #4 报告的 6 / 7 项通过是迁移前结果，已被本轮迁移取代。

## Links
- Parent: INDEX.md
