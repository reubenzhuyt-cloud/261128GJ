# Nested Layout

> last-verified: be64573 @ 2026-12-01

## 职责范围
The git repository root and the Unity project root are two different directories. Every path crossing between docs, scripts, and CI must account for the extra `261128GJ/` segment.

## 关键路径
- `E:\261128GJ` — git root (contains `.gitignore`, `docs/`, `_audio_backup/`, and the Unity folder)
- `E:\261128GJ\261128GJ` — Unity project root (`Assets/`, `ProjectSettings/`, `Packages/`)
- `261128GJ/Assets/Game/Scripts/Expedition/Expedition.Core.asmdef` — `Expedition.Core`, root namespace `ExpeditionAnew`, zero references
- `261128GJ/Assets/Game/Scripts/UI/Expedition.Navigation.asmdef` — `Expedition.Navigation`, references `Unity.ugui` and `Expedition.Core`
- `261128GJ/Assets/Tests/EditMode/Expedition.Navigation.EditModeTests.asmdef` — Editor-only, `optionalUnityReferences: ["TestAssemblies"]`
- `261128GJ/Assets/Tests/PlayMode/Expedition.Navigation.PlayModeTests.asmdef` — no platform restriction

## 核心符号
- Assembly graph is a strict two-layer chain: `Expedition.Core` ← `Expedition.Navigation` ← test assemblies. `Expedition.Core` must stay free of UnityEngine types.
- Both runtime assemblies share root namespace `ExpeditionAnew`.

## 依赖关系
- 上游: none.
- 下游: everything — this layout decides how every doc and command writes a path.

## 数据与配置
- No config file; the layout is enforced by Unity's folder conventions.

## 已知约束 / 坑
- Git-root-relative paths need the `261128GJ/` prefix; Unity-project-relative paths (build settings, asmdef refs, scene GUIDs) do not.
- Do not add a reference from `Expedition.Core` to `UnityEngine`; that breaks the assembly boundary the tests rely on.
- A new runtime file must land inside one of the two asmdef folders or Unity will compile it into the default assembly and the references will fail.

## Links
- Parent: INDEX.md
