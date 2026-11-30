# Ignore Rules

> last-verified: be64573 @ 2026-12-01

## 职责范围
One root `.gitignore` (Unity template) that was re-anchored for the nested project. It decides which generated files never enter git and which Unity artifacts (notably `.meta`) must always be committed.

## 关键路径
- `E:\261128GJ\.gitignore` — the only ignore file; `docs/.gitignore` was deleted in favour of it
- `261128GJ/ProjectSettings/` — tracked
- `261128GJ/Library/`, `261128GJ/Temp/`, `261128GJ/Logs/`, `261128GJ/Build/`, `261128GJ/UserSettings/` — ignored

## 核心符号
- Unity-project-root-anchored patterns were prefixed with `261128GJ/` (21 patterns) so `Library/` at the git root does not accidentally match.
- `*.slnx` was added to the generated solution/project ignores alongside `*.csproj`, `*.sln`, `*.user`.
- Non-anchored extension rules (`*.log`, `*.blend1`, `*.apk`, `*.unitypackage`, …) stay as-is and apply repo-wide.

## 依赖关系
- 上游: none.
- 下游: every commit — a wrong pattern either commits build junk or silently drops a Unity asset.

## 数据与配置
- `.meta` files are **not** ignored and must be committed: they carry the GUID that scene and prefab references depend on.
- `_audio_backup/` is tracked (it holds a source FLAC), so deleting it shows up as a normal working-tree change.

## 已知约束 / 坑
- Adding an anchored rule requires the `261128GJ/` prefix; an unprefixed `/Library/` would point at the git root and do nothing.
- Never add `*.meta` to the ignore list — Unity would regenerate GUIDs and break every serialized reference.
- If a new generated directory appears under the Unity project, check whether it needs the prefix before assuming the template covers it.

## Links
- Parent: INDEX.md
