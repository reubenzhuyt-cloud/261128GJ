# SFX 素材来源

全部音效来自 Kenney（https://kenney.nl），许可 **CC0 1.0 Universal**（见同目录 `LICENSE-Kenney-CC0.txt`）。
本目录下的 `LICENSE-Kenney-CC0.txt` 直接复制自同一镜像仓库根目录的 `LICENSE`。

## 获取方式

GitHub 镜像仓库：`https://github.com/zuujis-cc0/opengameart-kenney-sound-effect`
raw 基址：`https://raw.githubusercontent.com/zuujis-cc0/opengameart-kenney-sound-effect/HEAD/`

## 文件与来源

| 本地文件 | 来源路径（相对 raw 基址） | 用途（SfxId） |
|----------|--------------------------|----------------|
| `click_002.ogg` | `interface-sounds/kenney_interfaceSounds/Audio/click_002.ogg` | UiClick |
| `confirmation_001.ogg` | `interface-sounds/kenney_interfaceSounds/Audio/confirmation_001.ogg` | UiConfirm |
| `back_001.ogg` | `interface-sounds/kenney_interfaceSounds/Audio/back_001.ogg` | UiBack |
| `toggle_001.ogg` | `interface-sounds/kenney_interfaceSounds/Audio/toggle_001.ogg` | UiToggle |
| `pluck_001.ogg` | `interface-sounds/kenney_interfaceSounds/Audio/pluck_001.ogg` | 无（测试夹具素材） |
| `bookFlip1.ogg` | `50-rpg-sound-effects/RPGsounds_Kenney/OGG/bookFlip1.ogg` | UiPage |
| `knifeSlice.ogg` | `50-rpg-sound-effects/RPGsounds_Kenney/OGG/knifeSlice.ogg` | Hit |
| `knifeSlice2.ogg` | `50-rpg-sound-effects/RPGsounds_Kenney/OGG/knifeSlice2.ogg` | Crit |
| `chop.ogg` | `50-rpg-sound-effects/RPGsounds_Kenney/OGG/chop.ogg` | HeroHurt |
| `cloth4.ogg` | `50-rpg-sound-effects/RPGsounds_Kenney/OGG/cloth4.ogg` | EnemyKilled |
| `handleCoins.ogg` | `50-rpg-sound-effects/RPGsounds_Kenney/OGG/handleCoins.ogg` | Drop |
| `doorOpen_1.ogg` | `50-rpg-sound-effects/RPGsounds_Kenney/OGG/doorOpen_1.ogg` | Descend |
| `jingles_STEEL00.ogg` | `85-short-music-jingles/jingleSounds_Kenney/OGG/jingles_STEEL/jingles_STEEL00.ogg` | Victory |
| `jingles_SAX00.ogg` | `85-short-music-jingles/jingleSounds_Kenney/OGG/jingles_SAX/jingles_SAX00.ogg` | Defeat |

完整 URL = raw 基址 + 上表「来源路径」。

## 约定

- **文件名保持 Kenney 原始命名**，不要在 Unity 里重命名（会破坏 `.meta` GUID 稳定性）。
- 文件名 → `SfxId` 的映射写在 `261128GJ/Assets/Editor/AudioSetup.cs` 的 `SfxFileMap`，
  重新下载素材不需要重新连线。
- 未手写 `.meta`，导入设置由 Unity 生成（`AudioImporter` 默认值）。
- 目录里其余 `.meta` 是 Unity 导入产物，必须随仓库提交。
