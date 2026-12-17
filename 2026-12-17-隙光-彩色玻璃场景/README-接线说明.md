# 彩色玻璃世界接线说明（world.stainedglass）

分支：`feat/auto-20261217-2579b747`；提交链 `f0a0398 → 7e71579 → 1d62148 → 072c851 → c0b08db → e08308c → (本轮收口提交)`。

## 1. 内容数据（包内专属根，运行时注入）

目录 `game/Assets/StreamingAssets/StainedGlass/`：

- `data/worlds.json`：`world.stainedglass`（viewModes：`firstPerson` / `overShoulder` / `topDown2D`）。
- `data/enemies.json`：`enemy.prism_sentinel`（`worlds: ["world.stainedglass"]`，三视角 `AppearsIn`）。
- `fixtures/glass.*.json` 六份：`beamHeight`、`emitters`（位置/方向/颜色）、`mirrors`（位置/yaw）。
- `rooms/glass.*.json` 六份：房间布局（world / viewMode / function / arena / walls / cover / platforms / ramps / playerSpawn / enemySpawns / doors / rewardSpot）。

注入入口：`Shards.Game.Rooms.StainedGlassContent.EnsureInstalled(GameBootstrap)`，对主库 `boot.ContentDatabase` 与样局库 `boot.CrossingContent` 各注入一次（`HashSet<ContentDatabase>` 幂等）。调用点：

1. `GameBootstrap` crossing 块内、`BindCrossing` 之前（样局库）；
2. `_content = content` 之后（主库）。

共享根 `Data/crossing/worlds.json`、`enemies.json` 保持 main 原形，不静态携带玻璃条目；整合若需静态登记，按 §4 清单补 `Data/crossing/` 两处（可选，注入已覆盖运行时）。

## 2. 布局 id 与夹具

| 布局 id | 视角档 | 功能 |
| --- | --- | --- |
| `glass.ots.combat.rose-nave` | OverShoulder | Combat |
| `glass.ots.combat.triforium` | OverShoulder | Combat |
| `glass.fp.combat.choir` | FirstPerson | Combat |
| `glass.fp.combat.lantern` | FirstPerson | Combat |
| `glass.td2d.combat.lattice` | TopDown2D | Combat |
| `glass.td2d.combat.fountain` | TopDown2D | Combat |

夹具 id 与布局 id 同名（`fixtures/` 下同名文件）。

## 3. 计划定义（CrossingRoute 门位，`RunState.GlassRoomsEnabled` 门控）

默认关 = 田园→水墨基线组成逐字不变；开启后：

- `(2,1)` 门1：RoseNave（关时为 Bay）
- `(2,2)` 门2：Lattice（关时为 Yard）；开门时追加门3 Fountain
- `(2,3)` 门1：Choir（关时为 Gallery）
- `(2,5)` 门1：Triforium（关时为 Bay）
- `(2,6)` 门1：Lantern（关时为 Ferry）

类别 switch：RoseNave/Triforium → `(Glass, OverShoulder)`；Choir/Lantern → `(Glass, FirstPerson)`；Lattice/Fountain → `(Glass, TopDown2D)`。
`CrossingRoute.Validate` 与 `PlanLayouts.BindCrossing` 的玻璃校验同口径：`Worlds.Contains("world.stainedglass")` 命中才校验/登记；缺条目时基线样局照常打开（有 `PlanLayoutTests.MissingGlassEntries_KeepsBaselineCrossingComposition` 断言组成不变）。

## 4. 键名（zh-Hans.json）——接线顺序：先补键，再往 worlds.json 登记

分支已带（`1d62148` 起在场）：

- `crossing.glass`：`彩色玻璃　·　暗处减伤，光中恢复。转动棱镜改写光路，哨兵会抢着转。`
- `world.stainedglass.name`：`彩色玻璃`
- `world.stainedglass.rule.name`：`光路`
- `world.stainedglass.rule.desc`：`光束照不到的暗处里,你与棱镜哨兵受到的伤害降低 45%;回到光里即恢复全额。房间里的棱镜可以被你和哨兵转动,每转一次,光路就改写一次。`
- `world.stainedglass.mirror.prompt`：`转动棱镜`
- `enemy.prism_sentinel.name`：`棱镜哨兵`

整合需补（main 有、分支缺；剪纸横幅/暂停页真实文案依赖）：

- `journey.field.rule.papercut`：`剪纸 · 分层:异层挥砍落空,远程穿层可中;找折线上的纸门近身。`
- `world.papercut.name`：`剪纸`
- `world.papercut.rule.name`：`分层`
- `world.papercut.rule.desc`：`场地由前、中、后几张纸景叠成:近战只能命中与攻击者同一张纸上的目标,远程可以穿层命中;沿折线上的镂空纸门进出换层。`

横幅/暂停页既有键（分支已在场，勿改）：`journey.field.rule`、`crossing.ink`、`crossing.line`、`crossing.retrace`、`journey.rules.tip`、`journey.world`、`journey.pause.rules`。

## 5. 开启方式与接线锚点

- 开关：命令行 `-shardsGlassRoute`（`LaunchOptions.GlassRoute`）；或外部设 `RunState.GlassRoomsEnabled = true`（public static）。`GameBootstrap` 在 `Options` 赋值后与 `ConfigureReplay` 重解析后各写一次。默认 false。
- 独立试玩入口：`Shards.exe -shardsStainedGlass [-shardsStainedGlassLayout <布局id>] [-shardsStainedGlassShots <目录>] [-shardsSeed n]`；截图帧 150（01 光路）、200（03 出入口，转身 180°）、330（02 转镜）、365（04 离房材质还原，先 Dispose 世界）。
- `JourneyController` 锚点（均为 main 锚点上的纯增量）：字段 `_glass`；Enter `else if (plan.WorldId == "world.stainedglass")`；`_glass?.Tick(dt)`；ReleaseRoom `_glass?.Dispose(); _glass = null;`；GrantControl 新增世界分支（`WorldId + ".rule.name"` + `HasKey` 兜底，玻璃追加 `crossing.glass`）。
- 横幅解析单一实现镜像：`JourneyController.ResolveRuleText(worldId, step)`（与 GrantControl 内联分支同口径，供测试断言）。
- 暂停页/规则页：`JourneyMenus` 保持 main 形态（`WorldNames(WorldDef)` / `Rules(WorldDef)`、`journey.rules.tip` 仅田园追加）；世界取值处 `Worlds.Contains` 未命中回退田园。

## 6. 验证与测试清单

- `StainedGlassLayoutTests`：六布局构建 + 正式校验（`Bootstrap.Tuning.Rooms`）+ 三档配对战术差异 + 夹具方向分量。
- `StainedGlassWorldTests`：暗×0.55/光全额（rose-nave 与 lattice 两布局）、哨兵抢转、交互键恰一转、注入夹具驱动、Dispose 退订与材质还原。
- `JourneyCrossingTests`：开关开启经 JourneyController 实际进入玻璃房并完成房间规则；四档+未知世界横幅文案断言。
- `CrossingLayoutTests`：六玻璃房构建/世界/视角/出口 + `FirstPerson_SeesOpeningTargetAndCanSidestep` 含玻璃 fp 房。
- `PlanLayoutTests`：缺玻璃条目时基线样局组成/类别/视角不变。
- `CrossingRouteTests`：mask 位 11 作开关位，关位遍跑基线断言、开位遍跑玻璃断言（哨兵波次、视角档位、三门窗位）。

## 7. 未验项

- 正式局全流程真人跑（含 `-shardsGlassRoute` 手操进入玻璃房）；整包通关；全量 EditMode/PlayMode 回归（合并后整合会话一次性执行）。
- 剪纸横幅/暂停页真实文案：分支 zh-Hans 缺 §4 四键时回落键名标记，整合补键后生效。
- 手柄/键鼠重绑对转镜交互键的适配未专项验证（键盘 E 路径已覆盖）。