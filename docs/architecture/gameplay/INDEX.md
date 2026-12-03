# gameplay

> Router only. 游戏规则执行层；只依赖 Core/Data，禁止引用 UI 与 Bootstrap。

| Module | Covers | Doc |
|--------|--------|-----|
| 单趟模拟 | 进入/战斗/下层/撤离、成长与存档无关逻辑 | run-simulation.md |
| 战斗事件流 | CombatEvent 九类事件、序号与增量读取 | combat-events.md |
| 正式日循环 | 08:00–18:00、离线补算、预设与结算 | daily-loop.md |
| 本地存档 | 单文件原子写、备份与损坏隔离 | profile-store.md |
