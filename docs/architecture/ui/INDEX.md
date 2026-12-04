# ui

> Router only. uGUI 表现层；依赖 Core/Data/Gameplay，禁止反向引用与直接文件 I/O。

| Module | Covers | Doc |
|--------|--------|-----|
| 导航 | P1/P2/P3 页面切换与拖拽轴裁决 | navigation.md |
| P1 远征 | 顶栏、关卡进度块、策略侧栏、背包/仓库页签与撤离入口 | p1-expedition.md |
| P2 角色 | 装备槽、属性加点、藏身处设施与滚动复位 | p2-character.md |
| P3 设置 | 设置行与偏好持久化路径 | p3-settings.md |
| 弹层 | 物品详情检视（RenderTexture + 拖拽旋转）、对比、结算 | sheets.md |
| 存储网格 | 背包/仓库格、几何推导列数、滚动与虚拟化 | storage-grid.md |
| 世界层 | 页面状态驱动的世界场景表现（精灵、相机、战斗槽位与血条） | world.md |
| 帧动画 | Aseprite 图集逐帧播放（Sprite3D + `_MainTex_ST`、帧内 `_FlipU`） | world-frame-animation.md |
| 跳字与掉落 | 伤害/掉落跳字时间轴、2D 避让、掉落物抛射与池化 | floating-text.md |
| 音频 | BGM 状态机、SFX 门面与 mixer 音量 | audio.md |
| 调试探针 | 布局占位块与编辑器开关 | debug-probes.md |
| 预制体 | 仓库格/物品详情/对比/结算等预制体契约 | prefabs.md |
| 视觉适配 | 安全区锚定、主题令牌与贴图目录 | visuals.md |
| 屏幕留黑 | 运行时 1280×2772 等比 contain 取景（Camera.rect + UI 根节点锚点） | screen-letterbox.md |