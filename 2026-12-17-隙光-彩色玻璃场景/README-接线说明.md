# 彩色玻璃世界接线说明（world.stainedglass）

分支：`feat/auto-20261217-2579b747`（提交链见 `git log`，本说明随收口提交更新）。

## 1. 内容数据（包内专属根，运行时注入）

目录 `game/Assets/StreamingAssets/StainedGlass/`：

- `data/worlds.json`：`world.stainedglass`（`viewModes`：`firstPerson` / `overShoulder` / `topDown2D`）。
- `data/enemies.json`：`enemy.prism_sentinel`（`worlds: ["world.stainedglass"]`，三视角 `viewModes`）。
- `fixtures/glass.*.json` 六份：`beamHeight`、`emitters`（`position` / `direction` / `color` / `rose`）、`mirrors`（`position` / `yaw`）。
- `rooms/glass.*.json` 六份：房间布局（`world` / `viewMode` / `function` / `arena` / `walls` / `cover` / `platforms` / `ramps` / `playerSpawn` / `enemySpawns` / `doors` / `rewardSpot` 等）；`rooms/index.json` 登记六条模板。

注入入口：`Shards.Game.Rooms.StainedGlassContent.EnsureInstalled(GameBootstrap)`，对主库 `boot.ContentDatabase` 与样局库 `boot.CrossingContent` 各注入一次（`HashSet<ContentDatabase>` 幂等）。调用点：

1. `GameBootstrap` crossing 块内、`BindCrossing` 之前（样局库；`GameBootstrap.cs:185`）；
2. `_content = content` 之后、紧接 `Combat = CreateCombat(content)` 之前（主库；`GameBootstrap.cs:197`）。

共享数据不静态携带玻璃条目：`Data/crossing/worlds.json`、`Data/crossing/enemies.json` 保持 main 原形；**共享房间根 `StreamingAssets/Crossing/rooms/` 与其 `index.json` 也不携带玻璃布局/登记条目**（只含九张田园/水墨布局）。玻璃六图只保留包内专属根 `StreamingAssets/StainedGlass/rooms/` 这一份：`PlanLayouts.BindCrossing` 的玻璃校验从 `StainedGlassLayouts.Source` 读取，`CrossingLayouts.Resolve` 也回退到该专属源；`StainedGlassLayoutTests.SharedCrossingRoot_DoesNotCarryGlassLayouts` 与 `PlanLayoutTests.BindCrossing_RegistersGlassRooms_FromPackageRoot` 守护这一点。整合若需在 `Data/crossing` 静态登记世界/敌人，按共享表格式另行补；运行时注入已覆盖两库。

## 2. 布局 id 与夹具

| 布局 id | 视角档 | 功能 |
| --- | --- | --- |
| `glass.ots.combat.rose-nave` | OverShoulder | Combat |
| `glass.ots.combat.triforium` | OverShoulder | Combat |
| `glass.fp.combat.choir` | FirstPerson | Combat |
| `glass.fp.combat.lantern` | FirstPerson | Combat |
| `glass.td2d.combat.lattice` | TopDown2D | Combat |
| `glass.td2d.combat.fountain` | TopDown2D | Combat |

夹具 id 与布局 id 同名（`StainedGlass/fixtures/glass.*.json`）；布局只在 `StainedGlass/rooms/glass.*.json`。

## 3. 计划定义（CrossingRoute 门位，`RunState.GlassRoomsEnabled` 门控）

默认关 = 田园→水墨基线组成逐字不变；开启后：

- `(2,1)` 门1：RoseNave（关时为 Bay）
- `(2,2)` 门2：Lattice（关时为 Yard）；开门时追加门3 Fountain
- `(2,3)` 门1：Choir（关时为 Gallery）
- `(2,5)` 门1：Triforium（关时为 Bay）
- `(2,6)` 门1：Lantern（关时为 Ferry）

类别 switch：RoseNave/Triforium → `(Glass, OverShoulder)`；Choir/Lantern → `(Glass, FirstPerson)`；Lattice/Fountain → `(Glass, TopDown2D)`。
`CrossingRoute.Validate` 与 `PlanLayouts.BindCrossing` 的玻璃校验同口径：`Worlds.Contains("world.stainedglass")` 命中才校验/登记；缺条目时基线样局照常打开（`PlanLayoutTests.MissingGlassEntries_KeepsBaselineCrossingComposition` 断言组成不变）。

## 4. 本地化键与整合清单（zh-Hans.json）

**分支不携带共享 `Data/localization/zh-Hans.json` 的修改**：该文件已还原为合并基线形态（与 merge-base 无差异）。main 已把这张表压成单行；**整合会话禁止整表覆盖或重新格式化整表**，只能在 main 的单行表里按键插入下面六条玻璃键（并保持其余键原样）。

要加的六个玻璃键（键与值逐字照抄）：

- `crossing.glass`：`彩色玻璃　·　暗处减伤，光中恢复。转动棱镜改写光路，哨兵会抢着转。`
- `world.stainedglass.name`：`彩色玻璃`
- `world.stainedglass.rule.name`：`光路`
- `world.stainedglass.rule.desc`：`光束照不到的暗处里,你与棱镜哨兵受到的伤害降低 45%;回到光里即恢复全额。房间里的棱镜可以被你和哨兵转动,每转一次,光路就改写一次。`
- `world.stainedglass.mirror.prompt`：`转动棱镜`
- `enemy.prism_sentinel.name`：`棱镜哨兵`

剪纸四键（`journey.field.rule.papercut` / `world.papercut.name` / `world.papercut.rule.name` / `world.papercut.rule.desc`）在分支与 main 里都已存在，无需补（旧版 §4「整合需补剪纸四键」与 §7 对应条目不成立，已删）。既有横幅/暂停页键（`journey.field.rule`、`crossing.ink`、`crossing.line`、`crossing.retrace`、`journey.rules.tip`、`journey.world`、`journey.pause.rules`）也已在场。

整合顺序：先把上述六键并入 main 的 zh-Hans.json，再按 §1 注入/登记；分支的 `JourneyCrossingTests.GlassLocalization` 只在共享表缺键时于测试内存文本表里补这六键（存在则不覆盖），用于在分支阶段验证生产取值；整合补键后可保留该兜底或删除。合并前生产局内会缺玻璃规则名/提示文案（`WorldRuleBanner` 缺 `.rule.name` 时回退旧文案；`crossing.glass` 追加句在缺键时显示键名标记或空）。

## 5. 开启方式、接线锚点与实拍

- 开关：命令行 `-shardsGlassRoute`（`LaunchOptions.GlassRoute`）；或外部设 `RunState.GlassRoomsEnabled = true`（public static）。`GameBootstrap` 在 `Options` 赋值后与 `ConfigureReplay` 重解析后各写一次。默认 false。
- 独立试玩入口：`Shards.exe -shardsStainedGlass [-shardsStainedGlassLayout <布局id>] [-shardsStainedGlassShots <目录>] [-shardsSeed n]`（默认布局 `glass.ots.combat.rose-nave`）。截图帧：150（`01-lightpath.png`）、200（`03-entry.png`）、205（还原朝向）、330（`02-mirror-turned.png`）、365（`04-restored.png`，先 `Dispose` 世界）、380 退出。
- **`03-entry.png` 的真实取景**：第 200 帧保存朝向、调用 `SnapFacing(-forward)` 后截图，205 帧还原朝向；第一人称机位由视角 rig 的视线决定，因此 fp-lantern 的 01 与 03 取景一致，画面差异来自入口标记/提示特效，不是「转身 180° 后的新机位」。六种布局现已全部补拍 `03-entry.png`（实拍目录各含 01/02/03/04 四帧）。
- `JourneyController` 锚点（均为 main 锚点上的纯增量）：字段 `_glass`；Enter `else if (plan.WorldId == "world.stainedglass") _glass = new StainedGlassWorld(_boot, Room, plan.Seed);`；`_glass?.Tick(dt)`；ReleaseRoom `_glass?.Dispose(); _glass = null;`。
- **横幅解析只有一处（分支内）**：`JourneyController.WorldRuleBanner(RoomPlan)`（`JourneyController.cs:855`，public 供测试走生产路径），`GrantControl`（`:877`）直接调用它写横幅，不再有内联重复分支或镜像方法。分支方法用局部 `rule` 变量统一产出：田园/水墨/剪纸三档按 main 专门取值一字不变；其余新增世界取 `WorldId + ".rule.name"` 并带 `HasKey` 兜底（缺键回退旧文案）；水墨 Step 3/6 追加 `crossing.line` / `crossing.retrace`；玻璃世界追加 `crossing.glass`。
- **合并时必须二选一（merge-base `fbf8cba` 没有 `WorldRuleBanner`）**：`fbf8cba` 的 `JourneyController` 只有 `GrantControl` 内联取值，没有 `WorldRuleBanner`；main（`fda5c51`）与分支是**各自独立新增**了同名 `WorldRuleBanner(RoomPlan)`，git 合并不会自动只剩一处。实测 main 的 `WorldRuleBanner(RoomPlan)` 是 `private`、每条路径直接 `return`、方法体内没有 `rule` 变量；main 的 Step 3/6 水墨追加在 `GrantControl` 里（`var rule = WorldRuleBanner(plan);` 之后追加 `crossing.line` / `crossing.retrace`），同文件还有 `OnUkiyoWarning()`（浮世绘 `ukiyo.warning` 横幅及 Enter/ReleaseRoom 处的订阅/退订）。**不要**往 main 的早返回方法里插 `rule += ...`（无法编译）。整合时二选一：
  - **建议：采用分支的方法体并改为 `public`**（保留局部 `rule`、三档原值、缺键回退、水墨 Step 3/6 与玻璃 `crossing.glass` 追加），合并 `JourneyController` 时保留 main 的 `OnUkiyoWarning()` 及其订阅/退订和 main 其它世界分支；随后删掉 main `GrantControl` 中原有的 Step 3/6 追加块（`if (_ink != null && (plan.Step == 3 || plan.Step == 6)) rule += ...`），避免与分支方法体内的追加重复（三档文案字面值与最终 Step 3/6 追加结果保持不变）。分支用例 `JourneyCrossingTests.cs:583/601/605/612/634/637` 直接调用 `journey.WorldRuleBanner(...)`，要求该方法为 `public`。
  - **备选：保留 main 的早返回实现**，则同步修改分支用例（不能再直接调用 `journey.WorldRuleBanner` 并期待它返回水墨 Step 3 追加句，改为验证真实 `GrantControl` 写出的 HUD 横幅或相应 API），并把玻璃 `crossing.glass` 追加放到 main 的 `GrantControl`（`_menus.Banner(rule, 3.5f)` 之前）或 main 方法的新增世界分支里；三档原有文案保持不变。
- 暂停页/规则页：`JourneyMenus` 保持 main 形态（`WorldNames(WorldDef)` / `Rules(WorldDef)`、`Pause` 四参签名、世界从 `_boot.Journey?.Run?.CurrentRoom?.WorldId ?? "world.pastoral"` 取并按世界追加提示行、`journey.rules.tip` 仅田园追加）；容错并入取值处：世界表未命中（`Worlds.Contains` 为假）回退田园，不抛异常也不显示键名。
- 实拍：`实拍/<ots-rose-nave|ots-triforium|fp-choir|fp-lantern|td2d-lattice|td2d-fountain>/` 各四帧。唱诗席提亮由 `StainedGlassScenery.BuildChoirLight()`（地面光斑、左右/后墙洗光、玫瑰大窗、六扇侧墙高窗、出生点掩体洗光）与 `glass.fp.combat.choir.json` 加高围墙（`arena.wallHeight` 14，内部墙 6/5m）承担；另把 `StainedGlassStyle` 环境光/主光整体小幅抬高（`AmbientSky` 82/78/132、`AmbientEquator` 72/68/98、`AmbientGround` 50/46/64、`SunIntensity` 0.78），六布局均以当前构建重拍。

唱诗席（fp-choir）亮度前后对比（像素统计：0.2126R+0.7152G+0.0722B，全帧 1600×900）：

| 帧 | 修前 mean / dark<16 / p50 / p95 | 修后 mean / dark<16 / p50 / p95 |
| --- | --- | --- |
| 01-lightpath.png | 23.1 / 30.1% / 20.0 / 67.7 | 64.9 / 15.1% / 82.7 / 223.6 |
| 02-mirror-turned.png | 24.2 / 29.7% / 20.0 / 78.1 | 65.4 / 14.7% / 82.7 / 223.6 |
| 03-entry.png | 无（旧版未拍） | 64.7 / 15.2% / 82.7 / 223.6 |
| 04-restored.png（Dispose 后无布景的材质还原对照帧） | 18.4 / 33.4% / 20.0 / 31.1 | 18.4 / 51.7% / 15.4 / 38.3 |

其余五布局重拍后 01 平均亮度（修前→修后）：fp-lantern 49.4→50.2、ots-rose-nave 35.9→38.0、ots-triforium 28.1→30.8、td2d-lattice 35.7→38.9、td2d-fountain 30.8→34.0。

## 6. 验证与测试清单

- `StainedGlassLayoutTests`：`SixCombatLayouts_LoadAndValidate`、`SharedCrossingRoot_DoesNotCarryGlassLayouts`（共享 Crossing 根无玻璃副本/清单条目）、三档配对战术差异、2D 单平面与 3D 高低差、夹具场地自洽与方向分量；`EveryLayout_Builds_AndPassesRoomValidator` 用 `TestScenes.FindBootstrap().Tuning.Rooms` 做正式构建校验（不是 `Bootstrap.Tuning.Rooms`）。
- `StainedGlassWorldTests`：暗×0.55 / 光全额（rose-nave 与 lattice）、`SentinelNearMirror_GrabTurnsIt`、`RotateLitMirror_RewritesSegmentsAndFiresEvent`、`InteractKeyPath_RotatesExactlyOneMirror`（直接调交互体 `Interact`）、`InjectedFixture_DrivesBeamGeometry`、`Dispose_UnsubscribesRulesAndClearsBeams`。
- `StainedGlassReadabilityTests.FirstPersonLantern_PlayerAndWarning_AreVisibleInFrame`：读真实渲染（`RenderProbe`）：灯楼第一人称里玩家手臂/武器与棱镜哨兵贴地预警都在相机视锥内，同帧隐藏对应渲染器做去色差计数；实测玩家 94052 px、预警 3415 px（断言阈值 ≥800 / ≥400）。证据图 `evidence/glass-fp-lantern-render-test.png`。需图形设备（`-Graphics`）。
- `JourneyCrossingTests`：`RuleBanner_FourWorlds_ResolveToFullSentences` 先点 `main-crossing` 进起始房，读生产 `GrantControl` 写出的 HUD `journey-banner` 标签并与 `WorldRuleBanner(当前房计划)` 核对；再用真实 `RoomPlan`（田园/水墨 Step1 与 Step3/剪纸/玻璃/缺键未知世界）核对 `WorldRuleBanner`。`FocusLost_InInkRoom_ShowsInkRuleOnPauseAndDetails` 与 `GlassRoute_JourneyController_EntersGlassRoomAndCompletesRoomRule` 分别在真实组局流程中核对水墨/玻璃 HUD 横幅；玻璃路线还验证进入 `glass.ots.combat.rose-nave` 并挂载玻璃布景。
- `CrossingLayoutTests`：六玻璃房构建/世界/视角/出口 + `FirstPerson_SeesOpeningTargetAndCanSidestep("glass.fp.combat.lantern")`（只验几何视线与导航可达，玩家/预警可辨由上面的渲染用例负责）。
- `PlanLayoutTests`：`MissingGlassEntries_KeepsBaselineCrossingComposition`（缺玻璃条目时基线样局组成/类别/视角不变）、`BindCrossing_RegistersGlassRooms_FromPackageRoot`（共享根无玻璃文件时仍从包内专属根登记六房）。
- `CrossingRouteTests`（Shards.Core.Tests）：`AllTenForks_KeepPracticeRoomsAndDeliverEveryPromisedReward` 以 12 位掩码（含位 11 玻璃开关）遍历基线/玻璃路由、视角档位、门窗位与哨兵波次。
- 本轮结果文件：`_work/editmode-results.xml`（EditMode `Shards.Core.Tests` 603/603 通过）、`_work/playmode-results.xml`（PlayMode `-Graphics` 定向过滤 `CrossingLayoutTests|PlanLayoutTests|JourneyCrossingTests|StainedGlass` 65/65 通过，0 跳过）；结果时间晚于最后一次源码修改。

## 7. 未验项与挂起

- 正式局全流程真人跑（含手操 `-shardsGlassRoute` 进入玻璃房）、整包通关、全量 EditMode/PlayMode 回归（合并后由整合会话一次性执行）。
- 共享 `zh-Hans.json` 六键尚未写入；分支测试用内存补键验证，整合按 §4 补键后生产文案才齐全。
- 转镜的实际按键输入路径未专项实测（`InteractKeyPath_RotatesExactlyOneMirror` 只验证已登记交互体的 `Interact` 恰好转一面镜 45°；键盘/重绑映射与手柄不做）。
- `04-restored` 是 `Dispose` 世界后的无布景材质还原对照帧（其余布局同类帧平均亮度 20-31），不用于判定彩窗/洗光可辨。
- 真人试玩、画风、音频、时长与所有者签字继续挂起，不代签；手柄不做。
