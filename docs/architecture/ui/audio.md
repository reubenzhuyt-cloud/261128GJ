# Audio

> last-verified: f85dd6c(工作区) @ 2026-12-04

## 职责范围
拥有 BGM 状态机、一次性 SFX、音量曲线与混音器路由的代码侧实现。只映射既有音效/曲目资产并响应组合根命令；不生成音频文件、不承载规则、不运行时构造可见对象。场景接线仍待完成。

## 关键路径
- `261128GJ/Assets/Scripts/UI/Audio/{SfxId,BgmState,AudioMath,CombatSfxMap,IBgmSelector,RandomBgmSelector,AudioLibrary,BgmDirector,AudioService}.cs`
- `261128GJ/Assets/Scripts/Bootstrap/GameBootstrapper.cs` — `audio` 引用与 `Cmd*`/战斗事件循环接入
- `261128GJ/Assets/Scripts/Core/PlayerProfile.cs` — `musicVolume`/`soundEffects`
- `261128GJ/Assets/Editor/AudioSetup.cs` — Editor 资产生成工具（`Expedition/Audio/Setup`）
- `261128GJ/Assets/Audio/SFX/`（16 个 ogg）、`261128GJ/Assets/Audio/AudioMixer.mixer`、`261128GJ/Assets/Data/Audio/AudioLibrary.asset`（9 曲目 / 16 音效 / 3 状态全映射；由工具幂等生成，工作区未跟踪）
- `261128GJ/Assets/Scenes/ExpeditionPreview.unity` — `/Game UI/Pages/Track/P2/Bootstrapper/Audio/{MusicA,MusicB,Sfx}` 三个 AudioSource 与 `AudioService` 组件；`GameBootstrapper.audio` 指向它 (`:61`，场景 `audio: {fileID: 1926291009}`)

## 核心符号
- `AudioMath` (`AudioMath.cs:13`) — 纯函数：线性→dB、音效节流、淡入进度。
- `BgmDirector` (`BgmDirector.cs:21`) — 非 MonoBehaviour 状态机；同状态幂等、1s 淡入、Silence 淡出、同曲跨状态续用进度、无曲目 `WarnAlways` 一次后静音；文件顶部 `using Random = System.Random;` (`:4`) 修 CS0104 歧义。
- `AudioLibrary` (`AudioLibrary.cs:55`) — SO 三表（曲目/音效/状态映射），空映射回退全部曲目。
- `AudioService` (`AudioService.cs:19`) — 两路 AudioSource 交叉淡入 + `PlayOneShot`；把 AudioSource 路由到 mixer 的 Music/SFX 分组，分组名 `musicGroupName`/`sfxGroupName` 序列化可调；mixer 缺省退化为 `AudioSource.volume`。
- `CombatSfxMap` (`CombatSfxMap.cs:10`) 与 `IBgmSelector`/`RandomBgmSelector` — 战斗事件→音效映射与曲目选择。
- `AudioSetup` (`AudioSetup.cs:22`) — `EnsureAudioLibrary()` (`:79`)/`EnsureAudioMixer()` (`:176`)，反射 `UnityEditor.Audio.AudioMixerController`（Unity 无公开 mixer 创建 API），缺成员精确 `LogError` 返回 false。

## 依赖关系
- 上游: gameplay/combat-events.md（战斗事件）、core/domain-types.md（音量偏好）、bootstrap/composition-root.md。
- 下游: tests/editmode.md（AudioMath/BgmDirector/CombatSfxMap/AudioLibrary）、tests/playmode.md（接线缺口白名单）。

## 数据与配置
- `AudioLibrary.asset`（曲目/音效/状态映射）与 `AudioMixer.mixer`（master + Music/SFX 分组与暴露参数）由 Editor 工具生成；SFX 为 `Assets/Audio/SFX/*.ogg`。
- `PlayerProfile.musicVolume` 新档默认 0.8（旧档显式 0 保留），`soundEffects` 默认 true。

## 已知约束 / 坑
- `SfxEntry.pitch` 只作资产元数据：`PlayOneShot` 不接受 pitch，也不改写 `AudioSource.pitch`（会串到同帧其它音效）。
- `AudioService.Awake` 必须先把三路 AudioSource 的 `outputAudioMixerGroup` 指向 Music/SFX，否则 `SetFloat` 无效。
- 场景接线已完成（工作区）：`GameBootstrapper.audio` 指向 `/Game UI/Pages/Track/P2/Bootstrapper/Audio` 的 `AudioService`，三路 AudioSource（MusicA/MusicB→Music 组、Sfx→SFX 组，playOnAwake=false、loop=false、spatialBlend=0）。若 `audio` 为空只 `Warn` 一次，不阻断游戏。
- `AudioSetup.Run()` 内部的 `ValidateExposed` 用 `AudioMixer.SetFloat` 在编辑模式恒返回 false，导致 Run() 报两条 LogError 并返回 false，但资产实际已正确生成（暴露参数写入 .mixer，PlayMode 下 GetFloat/SetFloat 成功）；这是工具校验的假阴性，不影响运行。
- mixer 创建依赖 Unity 未公开 API（反射 `AudioMixerController`），版本升级若改签名会精确报缺并返回 false，不静默降级。BGM 导入为 Streaming + Vorbis q=0.7，SFX 为 DecompressOnLoad + Vorbis + preload。
- `BgmDirector.cs` 同时使用 `System` 与 `UnityEngine`，`Random` 必须保留类型别名，否则 CS0104 阻塞全工程。

## Links
- Parent: INDEX.md
