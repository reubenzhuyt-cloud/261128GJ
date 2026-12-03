# Audio

> last-verified: abaced3 @ 2026-12-04

## 职责范围
UI 表现层的音频服务：BGM 状态机、一次性 SFX 门面与 mixer 音量路由。只映射既有音效/曲目资产并响应组合根命令；不负责玩法规则（Gameplay），不生成音频文件，不做场景摆放（场景/预制体接线归 unitymaster），不运行时构造可见对象。

## 关键路径
- `261128GJ/Assets/Scripts/UI/Audio/*.cs` — `SfxId`/`BgmState`/`AudioMath`/`SfxThrottle`/`CombatSfxMap`/`IBgmSelector`/`RandomBgmSelector`/`AudioLibrary`/`BgmDirector`/`AudioService`
- `261128GJ/Assets/Editor/AudioSetup.cs` — Editor 资产生成工具（`Expedition/Audio/Setup`）
- `261128GJ/Assets/Data/Audio/AudioLibrary.asset` — 3 条 StateEntry、13 条 SfxEntry、9 条 MusicTrack
- `261128GJ/Assets/Audio/AudioMixer.mixer` — Master/Music/SFX，暴露 `MusicVolume`/`SfxVolume`（`:67`/`:69`）
- `261128GJ/Assets/Audio/SFX/` — 13 个已映射 ogg + `pluck_001.ogg`（仅测试夹具）+ `LICENSE-Kenney-CC0.txt`/`SOURCE.md`
- `261128GJ/Assets/Scenes/ExpeditionPreview.unity` — `/Game UI/Pages/Track/P2/Bootstrapper/Audio/{MusicA,MusicB,Sfx}` 三路 AudioSource；`audio: {fileID: 1926291009}` (`:16994`) 指向 `AudioService` (`:17012`)
- `261128GJ/Assets/Scripts/Bootstrap/GameBootstrapper.cs` — `audio` 注入与事件消费

## 核心符号
- `AudioService.ApplyProfile` (`AudioService.cs:144`) — 线性音量钳到 0..1，写 mixer 暴露参数；无 mixer 退化为 `AudioSource.volume`。
- `AudioService.Play` (`AudioService.cs:238`) — 按 id 节流后 `PlayOneShot`；未映射 id 只告警一次。
- `AudioService.RequestBgm` (`AudioService.cs:152`) — 先判 `director.IsSilencing` 走 `BeginSilenceOut` (`:221`)，同曲不重播，双槽交叉淡入。
- `BgmDirector.Request` (`BgmDirector.cs:83`) / `Tick` (`:135`) / `Current` (`:60`) / `IsSilencing` (`:75`) — 纯逻辑状态机，同状态幂等，同曲跨状态保留淡入进度；无曲目时 `BeginSilenceOut` (`:164`) 朝静音淡出。
- `AudioMath.LinearToDecibel` (`AudioMath.cs:19`) / `SfxGate` (`:31`) / `FadeAlpha` (`:39`) — 线性→dB（0→-80）、节流判定、淡入进度；纯函数可直接 EditMode 断言。
- `SfxThrottle.CanPlay` (`SfxThrottle.cs:32`) / `Mark` (`:36`) / `LastPlayed` (`:26`) / `Reset` (`:39`) — 逐 id 时间戳，判定不写状态、放行需显式 `Mark`。
- `CombatSfxMap.For` (`CombatSfxMap.cs:17`) — 战斗事件→(primary, secondary)，击杀同时给 `EnemyKilled`+`Drop`。
- `AudioLibrary.TryGetSfx` (`AudioLibrary.cs:80`) / `ResolveTracks` (`:104`) / `ClipAt` (`:77`) / `TrackAt` (`:73`) — 查表；空映射回退全部曲目，Silence 恒为空。
- `RandomBgmSelector.Pick` (`RandomBgmSelector.cs:9`) — 曲目多于一首时排除当前下标，不连续重复。
- `AudioSetup.Run` (`AudioSetup.cs:63`) / `EnsureAudioLibrary` (`:77`) / `EnsureAudioMixer` (`:174`) / `FindExposed` (`:384`) — 幂等建库与 mixer；反射建 mixer（Unity 无公开 API）。
- `SfxId` (`SfxId.cs:8`) — 13 个语义值（0–12），`UiToggle=4`、`Descend=10`、`Victory=11`、`Defeat=12`。

## 依赖关系
- 上游: core/domain-types.md（`PlayerProfile.musicVolume`/`soundEffects`）、bootstrap/composition-root.md（`GameBootstrapper.audio` 注入与事件消费）、gameplay/combat-events.md、UnityEngine.Audio。
- 下游: tests/editmode.md（`AudioMath`/`BgmDirector`/`CombatSfxMap`/`AudioLibrary`/`SfxThrottle` 用例）、tests/playmode.md（冒烟验证）。

## 数据与配置
- `AudioLibrary.asset`：3 条 StateEntry（Explore/Combat/Result 全曲目）、13 条 SfxEntry、9 条 MusicTrack；mixer 暴露 `MusicVolume`/`SfxVolume`。
- 导入设置：SFX DecompressOnLoad + Vorbis + preload（`.meta:8`/`:11`/`:14`）；BGM Streaming + Vorbis quality 0.7 + 不预载（`.flac.meta:8`/`:11`/`:12`/`:14`）。
- 新档 `musicVolume=0.8`、`soundEffects=true`；旧档 JSON 显式值原样保留。

## 已知约束 / 坑
- 节流按 `SfxId`，同帧不同 id 必须都响；改回全局时间戳会吞掉击杀→掉落与 UI→玩法双音。判定语义只在 `AudioMath.SfxGate`，不要另写一套。
- `AudioMixer.SetFloat` 在 Edit Mode 对暴露参数恒 false；校验只能反射读 `exposedParameters` 的 `FindExposed`（name + binding GUID）。不要恢复旧 `ValidateExposed` 探测写法，它是假阴性。
- 新状态解析不到可播曲目时要淡出到静音而非把旧曲留满音量；`AudioService` 只以 `IsSilencing` 判断淡出方向，不要再比较 `Current == Silence`。
- `CmdGoToPage` (`GameBootstrapper.cs:821`) 置 `suppressNextPageSfx` (`:822`)，`OnPageChanged` (`:727`) 消费 (`:734`–`:738`)，避免圆点跳转双音；拖拽翻页仍播 `UiPage`。
- UI 音效在守卫之后播：`CmdNextFloor` 过 `CanDescend` (`:859`)、`CmdExtract` 过 `AtGate` (`:879`)，非法操作不应发声；但 `CmdSelectBagTab`/`CmdSelectWarehouseTab` 的 UiClick 在 `p1` 空值守卫之前。
- 禁止运行时 `new GameObject`/`AddComponent`/`Resources.Load`；三路 AudioSource 必须场景预置（rules/no-runtime-construction.md）。缺引用只 `Warn` 一次，不补建。
- `PlayOneShot` 不接受 pitch，`SfxEntry.pitch` 仅资产元数据，不写 `AudioSource.pitch`（会串到同帧其它音效）。
- `pluck_001.ogg` 未进 `SfxFileMap`，仅作 `BgmDirectorTests` 的 `NewClip` 夹具（`:43`/`:143`/`:170`/`:245`），不要当死资源删。
- `BgmDirector.cs` 顶部 `using Random = System.Random;` (`:4`) 必须保留，否则 `System`/`UnityEngine` 双 `Random` 引发 CS0104 阻塞全工程。

## Links
- Parent: INDEX.md
