# Third Party — XTween

> last-verified: b6f66dd @ 2026-12-02

## 职责范围
记录 XTween 的内置方式、许可约束、场景管理对象与程序集边界。不负责通用程序集清单（见 repo/asmdefs.md），不负责动画实现本身（属 `Assets/Scripts/UI/Common/UiTween.cs`）。

## 关键路径
- `261128GJ/Assets/ThirdParty/XTween/Runtime/` — 85 个 `.cs`，约 78,852 行（由迁移交接提供，未独立行数复核）
- `261128GJ/Assets/ThirdParty/XTween/Editor/` — 9 个 `.cs`
- `261128GJ/Assets/ThirdParty/XTween/LICENSE.txt` — AGPL-3.0
- `261128GJ/Assets/ThirdParty/XTween/Runtime/XTween.Runtime.asmdef`
- `261128GJ/Assets/ThirdParty/XTween/Editor/XTween.Editor.asmdef`
- `261128GJ/Assets/ThirdParty/XTween/Runtime/Core/XTween_Manager.cs` — 场景单例管理对象
- `261128GJ/Assets/SevenStrikeModules/XTween/Resources/Config/XTweenConfigData.json` — 必需配置文件（注意路径在 `Assets/SevenStrikeModules/`，不在 `Assets/ThirdParty/`）

## 核心符号
- `XTween.Runtime` (`XTween.Runtime.asmdef:2`) — 引用 UnityEngine.UI、Unity.TextMeshPro、Unity.RenderPipelines.Universal.Runtime、Unity.RenderPipelines.Core.Runtime；根命名空间 `SevenStrikeModules.XTween`。
- `XTween.Editor` (`XTween.Editor.asmdef:2`) — 引用 `XTween.Runtime`、`UnityEditor.UI`、TextMeshPro，`includePlatforms: ["Editor"]`。
- `XTween_Manager` (`XTween_Manager.cs:50`) — `[DefaultExecutionOrder(-100)]` (`:49`)、`DontDestroyOnLoad` (`:94`)；场景中以 `XTween Manager` 节点存在，所有 UI tween 依赖它。
- `LICENSE.txt` (`261128GJ/Assets/ThirdParty/XTween/LICENSE.txt:1`) — AGPL-3.0 许可全文。

## 依赖关系
- 上游: 无（第三方 vendored 源码）。
- 下游: `Expedition.UI`（asmdef 已引用 `XTween.Runtime`，仅 `Common/UiTween.cs` 直接调用）；场景 `XTween Manager` 为运行时前置条件。

## 数据与配置
- 许可：AGPL-3.0。分发含 XTween 的构建时须遵守其开源义务，这是硬约束。
- 安装方式：源码内置于 `Assets/ThirdParty/XTween/`，**不是 UPM 包**，不在 `manifest.json` 中。
- 升级方式：只能整体重新内置（替换源码 + `.meta` + LICENSE），不能用包管理器更新。
- 内置副本缺少 `Prefabs/` 与配置 JSON，因此另建 `Assets/SevenStrikeModules/XTween/Resources/Config/XTweenConfigData.json` 供 `Resources.Load` 读取；该文件必须随工程提交。

## 已知约束 / 坑
- Core / Data / Gameplay 三层**永不**引用 `XTween.Runtime` 或 `SevenStrikeModules.XTween`；只允许 UI 层引用，Bootstrap 仅做组装。
- `XTween.Runtime` 依赖 URP 运行时与 TextMeshPro；若工程切换渲染管线或移除 TMP，XTween 会编译失败。
- **删除或漏放场景中的 `XTween Manager` → 所有动画静默退化为瞬间完成，不报错**（tween 找不到 manager 时直接完成）。
- **缺少 `XTweenConfigData.json` → `XTween_Manager.Awake` 抛 NRE**：vendored 副本没有 Prefabs/ 与配置 JSON，`XTween_Dashboard.ConfigData` 为 null。
- 内置源码已随工程编译通过；本页 78,852 行等规模数据来自交接说明，未独立复核。
- 不要修改 XTween 内部源码，否则后续重新内置会产生冲突；改动应写在 UI 适配层。
- 已应用三处本地补丁（仅 upstream 兼容修补，re-vendor 必须重新应用，否则 Editor 停止编译）：
  - `Editor/Editor_XTween_Previewer.cs:162` — 静态属性 `PreviewCount` 上移除非法 `[SerializeField]`（静态字段不能被序列化，Editor 编译报错）。
  - `Editor/Editor_XTween_PresetsCentral.cs:2362` — Undo 标签中 obsolete 的 `GetInstanceID()` 改为 `gameObject.name`，避免 API 弃用告警/失效。
  - `Runtime/Utilitys/XTween_Dashboard.cs:159` (`LoadThemes`)、`:317` (`GetXTweenConfigData`)、`:304` (`LoadLiquidStyle`) — 对缺失的 `XTweenConfigData.json` 加空值保护，避免 `null.text` / `FromJson(null)` 抛错。
- 三处补丁的 `file:line` 已与当前磁盘源码核对；最终状态 0 compile error / 0 warning。
- `UiTween.FadeIn` 已实测为渐进动画（alpha 0 → 0.898 over ~2s），不是跳变。

## Links
- Parent: INDEX.md
