# UNARCHIVED

> 本文件只暂存「待归档」的架构变更 delta。archivist 归档后必须删除对应条目。
> 不要在这里堆积历史记录——历史应已并入 `INDEX.md` / 模块文档。
>
> 追加 delta 的格式见 `AGENTS.md` 的 `## 架构文档维护格式约定`。

## Delta: P2 升级卡自愈排版 + P1 死按钮接线 + Pager 手势自愈 + UI 验收工具链
- Task/source: 交接稿「四个缺陷」——(1) P2 升级卡重叠、(2) 死按钮、(3) Pager 拖拽卡死、(4) 缺测试/截图工具链
- Affected paths: `261128GJ/Assets/Scripts/UI/P2/UpgradeGridView.cs`, `261128GJ/Assets/Scripts/UI/Navigation/PagePager.cs`, `261128GJ/Assets/Scripts/UI/P1/P1View.cs`, `261128GJ/Assets/Scripts/UI/P1/StageStatusBar.cs`, `261128GJ/Assets/Scripts/Bootstrap/GameBootstrapper.cs`, `261128GJ/Assets/Editor/Expedition.Editor.asmdef`, `261128GJ/Assets/Editor/UiScreenshotRunner.cs`, `261128GJ/Assets/Editor/PlayModeSuiteRunner.cs`, `261128GJ/Assets/Editor/CompileProbe.cs`, `261128GJ/Assets/Tests/EditMode/UpgradeGridLayoutTests.cs`, `261128GJ/Assets/Tests/EditMode/ExpeditionPagerGestureTests.cs`, `tools/ui-check.ps1`, `.gitignore`
- Change: `UpgradeGridView` 改为自驱排版——新增 `OnRectTransformDimensionsChange`、`LateUpdate` 重试预算与只读 `Rows`/`ContentHeight`/`CardCount`/`HasPendingArrange`，容器高度按 `rows*cardHeight+(rows-1)*Gap` 计算并同时写入容器与父级 `LayoutElement`（有布局组时只写 LayoutElement，因为它拥有 anchor/sizeDelta），宽度读不到时退到父级并 `ForceRebuildLayoutImmediate`，永不早退返回。`PagePager` 新增 `IPointerDownHandler`/`IPointerUpHandler`、`CancelGesture()`、`IsDragging`、`OnApplicationFocus(false)` 收尾，`OnEndDrag` 遇到陌生 pointerId 也清手势，轴向阈值统一到 `Threshold` 内部类。`P1View` 新增 `SetStorageTab(int)`/`ActiveTab` + 页签订阅与 `NextFloorRequested`/`ExtractRequested`；`StageStatusBar` 新增 `NextFloorClicked`/`ExtractClicked` 并真正订阅两个按钮。`GameBootstrapper` 把继续深入转发到既有的 `ExpeditionGame.Descend`、撤离转发到既有的 `ExpeditionGame.Extract`（守卫与按钮可见条件一致）。新增 Editor 专用 `Expedition.Editor` 程序集与三个 `-executeMethod` 入口（编译探针、测试套件、截图），及 `tools/ui-check.ps1` 驱动程序。
- Verification: `tools/ui-check.ps1` 全绿——compile exit 0；PlayMode 8/8；EditMode 52/52（原 41 + 新增 `UpgradeGridLayoutTests` 5 项、`ExpeditionPagerGestureTests` 6 项，覆盖行数公式/不重叠/零宽挂起/指针抬起缺失/陌生 pointerId/收尾归位）；capture 生成 `docs/evidence/ui/{p1,p2-top,p2-bottom,p3}.png`（720×1560）。5+5 张升级卡实测 `Rows=3`、`ContentHeight=328 = 3*104+2*8`，滚到底可见全部 6 行无裁切无重叠。
