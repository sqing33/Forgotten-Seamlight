# 蓝图制图 · 蓝底白线工程图（world.blueprint）交付说明

- 工作树：`C:\Codes\roguelike-game\.worktrees\feat-auto-20261217-6182ed2c`（分支 `feat/auto-20261217-6182ed2c`）
- 当前基线：已合入本机 main `d52df5f`（核心层面积 ×25 比例化合入版本，合入源码提交 `c0166d3`）；本分支未改主目录 main、未推送、未删工作树。
- 本分支本地提交：`1933b7f`（世界实现与三张布局）、`e2d974c`（共享接线与试玩入口）、`97f4363`（定向测试与交付物）、`1fb0d8d`（README 补注与断言修正）、`ab7f35b`（合入 main 核心层比例化并移除缩放白名单）、其后对齐提交（按核心层口径重写测试、布景改用 RoomScaleDensity / MidfieldClusters 与复跑结果）。
- 交付目录（绝对路径）：`C:\Codes\roguelike-game\.worktrees\feat-auto-20261217-6182ed2c\2026-12-17-隙光-蓝图制图世界\`

## 合并与核心层对齐（相对旧 main 04d31f6）

- 将 main `d52df5f` 合入本分支，冲突文件两个，均已按核心层口径解决：
  - `game/Assets/Shards/Game/Rooms/RoomScaleConfig.cs`：采用 main 版本——**取消 RoomScaleConfig 白名单**，删掉本分支旧提交里添加的三个蓝图模板 `Templates` 条目；`FactorFor` 对全部模板生效（默认 Factor=5）。
  - `game/Assets/Shards/Tests/RoomScalePrototypeTests.cs`：采用 main 版本——通用缩放/掩体/中场簇/出现点规则断言与自适应真实旅程用例，删掉本分支基于白名单的旧判断与「固定种子 35」改写。随后把共享池模板数断言从写死 41 改为与 `RoomTemplateCatalogTests.ExpectedIds.Length` 一致（本分支共享池 44 个，含蓝图 3 个）。
- 既有测试按核心层口径重写：
  - `RoomScalePrototypeTests.cs`：共享池 44 模板逐个在 ×5 下真实构建 + 导航校验断言改为相对目录清单；main 的「战斗房出现点/掩体不减少」「非战斗房保持原值、无中场簇」「坡道坡度补偿」「玩家半场近场落点」等断言全部保留。
  - `RoomTemplateCatalogTests.cs`：`ExpectedIds` 含蓝图 3 个布局（共 44）；其余目录/类别断言由合并后的实际目录驱动。
  - `CrossingLayoutTests.cs`：共享池模板计数由写死 44 改为等于 `RoomTemplateCatalogTests.ExpectedIds.Length`；不再有「出现点数不变」的冲突断言。
  - `PlanLayoutTests.cs`：登记计划数改为等于 `RoomTemplateCatalogTests.ExpectedIds.Length`。
  - `RoomScaleCoverageTests.cs`（main 新增）：全部战斗模板数 42 → **45**（共享池新增蓝图 3 个战斗房），其余断言未放宽。
  - `BlueprintLayoutTests.cs` / `BlueprintWorldTests.cs`：按核心层口径重写（见下）。

## 结论

- 世界 `world.blueprint` 已按正式发行标准接入：worlds / room_templates / rooms index / PlanLayouts 绑定 / run.json 首层类别 / zh-Hans 六个键齐全；规则横幅解析 `world.blueprint.rule.name`（放样），暂停页显示 `蓝图制图 / 放样` 与规则说明，规则页显示同一世界名与规则说明（不追加仅田园用的 `journey.rules.tip`），没有缺键回退。口径说明：暂停页与规则页用例是通过反射把 `RunState.CurrentRoom` 临时替换为伪造的蓝图 `RoomPlan` 后打开菜单读取 UI 文案，用于验证世界解析与缺键兜底，不是真实旅程走进蓝图房。
- 三个战斗房模板（仅战斗房，无 start/boss，不改共享敌人池），在核心层 ×5 下（包括核心层按面积补的中场掩体簇与中场出现点）重新确认通过：
  - `blueprint.ots.combat.machine-shop`（计划 id `room.blueprint.combat.a`，蓝图车间）：基础 44×34 → ×5 **220×170**，墙高 6.5；×5 掩体 49（原布局 11 块放大 + 核心层按面积补 38）、中场簇 7、出现点 29（原 21 + 核心层补 8）。
  - `blueprint.ots.combat.assembly-line`（`room.blueprint.combat.b`，装配线平台）：基础 46×30 → ×5 **230×150**，墙高 6.0；×5 掩体 57（原 9 + 核心层 48）、中场簇 10、出现点 26（原 24 + 核心层 2）。
  - `blueprint.ots.combat.rack-aisle`（`room.blueprint.combat.c`，货架巷道）：基础 42×36 → ×5 **210×180**，墙高 7.0；×5 掩体 63（原 12 + 核心层 51）、中场簇 15、出现点 27（原 19 + 核心层 8）。
  - 三张在 ×5 下构建 + `RoomValidator.Validate` 均返回空问题；出生点自身在导航网格上，出生点到全部出口（各 1 入 3 出，门位坐标随 ×5 缩放不变）与全部出现点（含核心层补的中场出现点）均 `IsReachable`。
- 试玩入口 `BlueprintPlaytest` 在用例中走通「进入 → 清房 → 到出口 → 换下一张 → 收尾」：车间→装配线平台→货架巷道→车间，换房后出现点重新放满敌人、网格地面与布景随房重建，收尾后敌人清空、画风档案还原。口径说明：清房由测试脚本对每个敌人调用 `Combat.ResolveHit`（伤害 3×最大生命）直接击杀，不是玩家打完整波；到出口由 `Player.Teleport` 把玩家放到出口站立点，触发试玩入口自身的换房判定；进入、生成敌人、换房与收尾均为 `BlueprintPlaytest` 真实逻辑。
- 布景/装饰按周长与面积生成且**无数量上限**：中场目标数量改用核心层无上限的 `RoomScaleDensity.FromArea(1/900, 场地面积)` 换算（×5 目标 42 / 38 / 42 组），并优先复用核心层 `RoomLayout.MidfieldClusters`（按面积生成的中场簇中心）摆放主题布景，再用主题间距网格补足余量。×5 后布景块数 **908 / 932 / 979**（>240；相对放大前 154 / 167 / 219 的 5.90 / 5.58 / 4.47 倍），中场布景组数 **42 / 24 / 42**；×5 出生点最近可碰撞掩体 10.3 / 15.0 / 15.5 m，40 m 内掩体 4 / 3 / 2 个，最近中场布景 29.4 / 12.0 / 11.9 m。
- 敌人编组按核心层运行期难度口径（面积 ×25 时 MinEnemies=24、MaxWaves=5、TargetEnemiesPerWave=6、MaxTotalEnemies=32、预算 ×4）实测：普通局种子 1 抽到 `room.blueprint.combat.a`，编组 **4 波 24 只**，全部波次按计划生成、可达并可清空完成（见定向验证日志）。
- 本场景定向用例 **12/12 通过**（结果文件 `验证/playmode-results-blueprint-12of12.xml`，XML start `2026-12-17 16:03:53Z` / end `2026-12-17 16:04:05Z`，即本地 12-18 00:03:53–00:04:05，晚于本轮最后一次源码改动 12-17 23:56:26）。
- 未跑完整游戏测试/全量回归（按约定等十个世界都合入 main 后统一跑）；未做真人试玩、不代签、不做手柄。

## 进入方式（可玩性入口）

- 命令行：Unity 启动参数加 `-shardsBlueprint`，可选 `-shardsBlueprintRoom <模板 id|序号>`（序号 1/2/3 对应车间/装配线/货架）。也可在脚本或测试里调用 `BlueprintPlaytest.Install(Bootstrap, roomHint)`。
- 编辑器触发：在 `Library/BlueprintPlaytest.marker` 放一个占位文件后进入播放模式（**未新增 Editor 菜单项**，这点与敦煌不同）。
- 循环：按 `BlueprintContent.TemplateIds` 顺序循环三张；清房后靠近任一出口站立点（<1.5 m）自动换下一张；阵亡原地重整。离房/换房走完整清理-还原-重建：销毁布景与地面网格材质、还原地面材质与通用草丛节点、还原田园画风、清空敌人与投射物。
- 普通局：`Data/run.json` 首层 `roomCategories` 追加 `{"world":"world.blueprint","viewMode":"overShoulder"}`；`PlanLayouts.Bindings` 绑定三条计划 id→布局 id；`RunPlanner` 可抽到蓝图房（实测种子 1 抽到 `room.blueprint.combat.a`）。
- 试玩入口使用的敌人是共享池里的 `enemy.chaser` / `enemy.shooter` / `enemy.charger`（按出现点循环），未新增或修改任何敌人定义。

## 三张战斗房（基础尺寸 → ×5）

| 模板 id | 计划 id | 中文名 | 基础尺寸 → 放大后 | 墙高 | 基础布局掩体 | ×5 掩体（含核心层按面积补） | 中场簇 | 平台 / 坡道 | 出现点（基础 → ×5） | 门 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| `blueprint.ots.combat.machine-shop` | `room.blueprint.combat.a` | 蓝图车间 | 44×34 → 220×170 | 6.5 | 11（原 8 + 中场 3） | 49（11 + 38） | 7 | 3 / 4 | 21 → 29 | 1 入 3 出 |
| `blueprint.ots.combat.assembly-line` | `room.blueprint.combat.b` | 装配线平台 | 46×30 → 230×150 | 6.0 | 9（原 8 + 中场 1） | 57（9 + 48） | 10 | 4 / 5 | 24 → 26 | 1 入 3 出 |
| `blueprint.ots.combat.rack-aisle` | `room.blueprint.combat.c` | 货架巷道 | 42×36 → 210×180 | 7.0 | 12（原 11 + 中场 1） | 63（12 + 51） | 15 | 2 / 2 | 19 → 27 | 1 入 3 出 |

- 出生点：车间基础 (0,0,-13.5)→(0,0,-67.5)；装配线 (-12,0,-12)→(-60,0,-60)；货架 (8,0,-15)→(40,0,-75)。
- 基础布局里的中场掩体（布局 JSON 按基础尺寸写入，仍由核心 ×5 放大）：车间 (2.6,-10.4) 4.2×2.2 h1.4、(-6,-6) 3×2.6 h1.6、(7.5,-6.5) 3×2.4 h1.7；装配线 (-12,-3) 3.5×2.4 h1.7；货架 (7.2,-10.8) 4×2.2 h1.6。核心层 `RoomLayoutScale.Apply` 之后又按面积每约 550 m² 补一块角色尺度掩体并把簇中心记入 `RoomLayout.MidfieldClusters`（战斗房才补；本世界的模板均为战斗房）。
- 说明：布局 JSON 是房间定义（坐标为基础尺寸数据，与项目全部既有模板同构）；程序化布景代码（`BlueprintScenery`）不写固定数量表或固定坐标表，数量全部由房间尺寸、周长、核心层 `RoomScaleDensity` 与 `MidfieldClusters` 推导。

## 画风、地面网格与布景

- `BlueprintStyles`（`ProfileId = "blueprint"`）：16 个材质槽。墙/平台/道具/岩石等用蓝底水彩配方并把顶边提亮成白线；角色/敌人用赛璐璐保持可读性；天空、环境光、主光与远景洗色为蓝图档案。**未新增 `StyleMaterialRecipe` 子类**（避免破坏 `RenderingAssetsTests` 对配方子类集合的断言）。
- 地面：`BlueprintGrid.shader`（Shader 名 `Shards/BlueprintGrid`，URP UniversalForward），按世界坐标 `positionWS.xz` 绘制 1 m 细网格、5 m 粗网格与 45° 剖面线，`fwidth` 抗锯齿；线宽以米为单位（细 0.045 m、粗 0.11 m），所以长宽 ×5 只是每平方米内网格线数量变多，线条本身**不变粗**（见放大前/后总览对照）。资源位于 `Rooms/Blueprint/Resources/BlueprintShaders/`，由 `BlueprintStyles.CreateGroundMaterial()` 用 `Resources.Load<Shader>` 加载并校验名称；`BlueprintWorld` 把 `RoomBuilder.GroundName` 地面 MeshRenderer 的材质换成网格材质，Dispose 时还原原材质并销毁自建材质。**未并入 `ShardsShaders.All` 的 7 项自检**，未改共享着色器清单。
- `BlueprintScenery`（无碰撞 cube 装饰，挂在 `room.PropRoot/Blueprint Scenery`，材质共享、Dispose 全清并恢复被隐藏的通用草丛节点）：
  - 周长与通用工程图元素：四边尺寸线与每 5 m 刻度（数量=边长/5）、四角十字、墙顶压线与踢脚线、墙面 45° 剖面线（每 3 m 一枚，数量=墙长/3）、平台/掩体/内墙盒体顶边白描线、地面每 50 m 定位十字。
  - 周墙主题布景：车间机床/工作台交替；装配线控制柜/料架交替；货架托盘堆；通用制图桌（间距 26/30/32/28 m）。
  - **中场按面积布景** `PlaceInteriorClusters`：目标数量由核心层 **`RoomScaleDensity.FromArea(1/900, 场地面积)`** 换算且**不设固定上限**；优先复用核心层 **`RoomLayout.MidfieldClusters`** 的簇中心（尝试中心与周边 5.2 m 候选位）摆放主题布景组，余量按主题间距网格（车间 18 m、装配线 20 m、货架 17 m、通用 18 m）补足；若面积目标仍有余量且出生点附近近点被核心层按面积补的掩体占掉，再沿出生点 12–30 m 环带补位。车间为机床/工作台/料车，装配线为短传送带岛/控制台/料架，货架为托盘堆/独立货架，通用为制图桌。所有候选避开既有盒体、门洞前通道、出生点、出现点与奖励点；离房随根节点销毁。
  - 所有计数来自布局尺寸/周长/面积换算，不含固定数量上限；`DecorCount` 与 `InteriorCount` 只增不截断。
- 放大：布局按基础尺寸书写，模板池加载时 `RoomLayoutScale.Apply` 按 `RoomScaleConfig.FactorFor(id)` 放大水平坐标/尺寸（高度、坡高、墙高不变），随后统一校验与搭建。**核心层已取消白名单**：`RoomScaleConfig.Templates` 字段不存在，本分支旧白名单条目已随合并删除，比例因子 ×5 对全部模板生效。

## 共享接线（本分支已落，便于合入阶段核对）

1. `Data/localization/zh-Hans.json`（单行 JSON，末尾追加，未重排；先补键再登记）：
   - `world.blueprint.name = 蓝图制图`
   - `world.blueprint.rule.name = 放样`
   - `world.blueprint.rule.desc = 整间房摊开成一张工程图：蓝底白线按网格铺开，尺寸标注、剖面线与盒体描线随场地放大；机床、传送带与货架按场地面积与周长布置。`
   - `room.blueprint.combat.a.name = 蓝图车间`、`room.blueprint.combat.b.name = 装配线平台`、`room.blueprint.combat.c.name = 货架巷道`
2. `Data/worlds.json` 追加：`{"id":"world.blueprint","nameKey":"world.blueprint.name","ruleNameKey":"world.blueprint.rule.name","ruleDescKey":"world.blueprint.rule.desc","viewModes":["overShoulder"]}`。
3. `Data/room_templates.json` 追加三条：`room.blueprint.combat.a/b/c`（`nameKey` 对应三个房间名键，`world:"world.blueprint"`，`viewMode:"overShoulder"`，`functions:["combat","elite","hard"]`）。
4. `Data/rooms/index.json` 追加三个布局 id；`Data/rooms/` 新增三份布局 JSON 与手写 `.json.meta`（DefaultImporter + 32 位 hex guid）。
5. `Data/run.json` `layers[0].roomCategories` 追加 `{"world":"world.blueprint","viewMode":"overShoulder"}`。
6. `Game/Rooms/PlanLayouts.cs` 绑定：`room.blueprint.combat.a→blueprint.ots.combat.machine-shop`、`.b→blueprint.ots.combat.assembly-line`、`.c→blueprint.ots.combat.rack-aisle`。
7. `Game/Flow/JourneyController.cs`：建房前 `plan.WorldId == "world.blueprint"` 时 `SetProfile(BlueprintStyles.Profile)`；建房后 `_blueprint = new BlueprintWorld(_boot, Room, layout, plan.Seed)`；`ReleaseRoom` 里 Dispose 并还原田园档案。横幅与暂停/规则页沿用 main 的通用逻辑（`WorldRuleBanner` 的 `WorldId + ".rule.name"` + HasKey 兜底；`JourneyMenus` 的 `WorldNames(WorldDef)/Rules(WorldDef)` 形态不变，未改田园/水墨/剪纸三档文案；`BlueprintLayoutTests` 已用硬编码原文断言 `journey.field.rule`、`crossing.ink`、`journey.field.rule.papercut`、`journey.rules.tip` 四个键与 main 一字不差）。
8. `Game/Rooms/RoomScaleConfig.cs`：合并时采用 main 版，**不再追加白名单**。
9. 既有测试适配汇总：`RoomTemplateCatalogTests` ExpectedIds +3（共 44）；`CrossingLayoutTests`/`PlanLayoutTests` 模板计数改为等于 `RoomTemplateCatalogTests.ExpectedIds.Length`；`RunPlannerTests` 模板数 44、类别数 16、modes 加 OverShoulder；`RoomScalePrototypeTests` 采用 main 通用口径并将共享池计数改为目录清单长度（44）；`RoomScaleCoverageTests` 战斗模板计数 42→45。`BlueprintLayoutTests` 不再断言白名单字段，改为断言白名单已取消、原掩体/门位 ×5、核心层补掩体与中场簇、出现点位于 [原值, 原值+8]。

## 定向验证（实际执行与结果）

未跑完整游戏测试/全量回归（按约定等十个世界都合入 main 后统一跑）。以下均为本工作树实跑，结果文件均晚于本轮最后源码改动（`BlueprintScenery.cs` 23:56:26；测试文件 23:53–23:54）：

1. 编译：`pwsh -NoProfile -File tools/unity.ps1 compile` 退出码 0；日志副本 `验证/compile-blueprint.log`。
2. **蓝图定向 PlayMode（带图形，含实拍）**：`pwsh -NoProfile -File tools/unity.ps1 playmode -Graphics -TestFilter Blueprint -Assembly Shards.Tests -TimeoutSeconds 1800`
   - **12 用例：12 Passed / 0 Failed / 0 Skipped**；结果文件 `验证/playmode-results-blueprint-12of12.xml`（XML `start=2026-12-17 16:03:53Z`、`end=2026-12-17 16:04:05Z`，本地 00:03:53–00:04:05）。
   - 12 条用例：`BlueprintLayoutTests` 3 条（模板/仅战斗房/布局互异/登记；`EveryLayout_ScaledLayoutValidates_WithExpectedSizes` 只校验 ×5 布局并用未放大布局作对照，覆盖白名单已取消、门位 ×5、核心层补掩体与中场簇、出现点 ∈ [原值, 原值+8]；世界/类别/本地化键与三档既有文案硬编码比对）；`BlueprintSceneShotTests` 3 条（三张模板放大前后总览+室内透视+越肩实拍）；`BlueprintWorldTests` 6 条（三模板 ×5 构建与导航/掩体与中场布景近距、规则横幅与本地化、编组规划与清空（断言 4–5 波、24–32 只）、暂停页与规则页（反射替换伪造蓝图计划）、试玩入口进入/清房/换房/收尾（`ResolveHit` 击杀与 `Teleport` 到出口）、`SceneryDensity_ScaledDecorGrows_AndInteriorFillsAreaGrid` 布景密度与 RoomScaleDensity 面积目标断言）。
   - 实测日志（`artifacts/unity/playmode.log` 的 `[Shards][Blueprint]` 行，最终 16:03Z 轮）：
     - `scaled template=blueprint.ots.combat.machine-shop bounds=220x170 wall=6.5 scale=5 build_ms=23.0 decor=908 interior=42 midfield=7 covers=49 nearest_interior=29.4 nearest_cover=10.3 covers_within_40m=4 spawns=29 exits=3`
     - `scaled template=blueprint.ots.combat.assembly-line bounds=230x150 wall=6.0 scale=5 build_ms=21.9 decor=932 interior=24 midfield=10 covers=57 nearest_interior=12.0 nearest_cover=15.0 covers_within_40m=3 spawns=26 exits=3`
     - `scaled template=blueprint.ots.combat.rack-aisle bounds=210x180 wall=7.0 scale=5 build_ms=18.4 decor=979 interior=42 midfield=15 covers=63 nearest_interior=11.9 nearest_cover=15.5 covers_within_40m=2 spawns=27 exits=3`
     - `density template=...machine-shop raw_decor=154 scaled_decor=908 ratio=5.90 raw_interior=2 scaled_interior=42 raw_target=2 scaled_target=42 raw_perimeter=88.0 scaled_perimeter=440.0`；assembly `167→932 ratio=5.58 interior 2→24 raw_target=2 scaled_target=38`；rack `219→979 ratio=4.47 interior 2→42 raw_target=2 scaled_target=42`。
     - `encounter seed=1 template=room.blueprint.combat.a waves=4 enemies=24 spawns=29`（核心层运行期难度口径下满足 24–32 只、4–5 波；实际每波人数由预算决定，不保证每波 6–7 只）。
     - 试玩入口换房：`Enter blueprint.ots.combat.machine-shop ... spawns=29 decor=908` → `assembly-line ... spawns=26 decor=932` → `rack-aisle ... spawns=27 decor=981`（入口 seed 为 `_roomIndex+1`（BlueprintPlaytest.cs:167）即首张 1、后续 2/3/1，与测试 seed=7 的 Rng 差 1 块托盘）→ 回到 `machine-shop ... spawns=29 decor=908`。
3. **核心层全模板生命周期 PlayMode（含本世界 3 房）**：`-TestFilter RoomScaleCoverageTests -Assembly Shards.Tests -Graphics`
   - **2 用例：2 Passed / 0 Failed**；结果文件 `验证/playmode-results-coverage-2of2.xml`（XML `start=2026-12-17 16:03:24Z`、`end=2026-12-17 16:03:30Z`）。覆盖 45 个战斗模板（含蓝图 3 个）逐个构建/进入/编组 24–32 只 4–5 波/击杀清房，4 个首领房门控。
4. **既有受影响 PlayMode（拆分三组各跑，合计 37/37）**：
   - `RoomScalePrototypeTests`：**8/8**，`验证/playmode-results-roomsaleprototype.xml`（XML `start=2026-12-17 16:08:50Z`、`end=2026-12-17 16:09:19Z`）；含共享池 44 模板逐一真实构建 + 导航校验（日志含 blueprint 3 房 issues=0）、main 自适应真实旅程用例。
   - `RoomTemplateCatalogTests`：**5/5**，`验证/playmode-results-roomtemplatecatalog.xml`（XML `16:09:46Z–16:10:03Z`）。
   - `PlanLayoutTests|CrossingLayoutTests`：**24/24**，`验证/playmode-results-planlayout-crossing.xml`（XML `16:10:30Z–16:10:58Z`）。
   - 说明：单进程一次跑 37 项时，测试在场景重载边界遇到 Unity 内存管理器原生崩溃（非断言失败；其余工作树同时有 Unity 实例）；拆分三组后全部通过并归档。拆分前同一代码已完整跑出一次 37/37（结果文件被后续运行覆盖，未保留）。
5. **核心规划器 EditMode**：`pwsh -NoProfile -File tools/unity.ps1 editmode -TestFilter RunPlannerTests -Assembly Shards.Core.Tests`
   - **51 用例：51 Passed / 0 Failed**；结果文件 `验证/editmode-results-runplanner-51of51.xml`（XML `start=2026-12-17 16:04:42Z`、`end=2026-12-17 16:04:56Z`）。
6. **编辑器渲染资产 EditMode**：`editmode -TestFilter RenderingAssetsTests -Assembly Shards.Editor.Tests`
   - **23 用例：23 Passed / 0 Failed**；结果文件 `验证/editmode-results-renderingassets-23of23.xml`（XML `start=2026-12-17 16:05:04Z`、`end=2026-12-17 16:05:05Z`）。
7. 关于基础尺寸校验的说明：布局 JSON 是未放大的基础尺寸定义；`RoomLayoutValidator` 在模板池加载时于 `RoomLayoutScale.Apply` **之后**执行，所以三张模板实际校验的都是 ×5 布局且全部通过。原始基础尺寸本身不单独过校验：例如车间基础出现点 `enemySpawns[19]` 距基础出生点 4.92 m（<6 m 规则），放大后该距离为 24.6 m。测试也按同一顺序只校验放大后布局，不 pretend 基础尺寸单独通过。

## 收尾自查（对应油画厚涂反馈与新核心层口径）

1. **×5 越肩实拍里玩家周围 30–40 m 内的掩体与布景**（数据取自上方最终测试日志，1920×1080 图见 `实拍/放大后/`）：
   - 车间：最近可碰撞掩体边缘 10.3 m、40 m 内 4 个；最近中场布景 29.4 m（42 组）；×5 掩体 49、出现点 29。`blueprint-blueprint.ots.combat.machine-shop-after-gameplay.png` 中正前偏右约 10 m 有新掩体，左侧约 20–30 m 有布景（料车/工作台），中距离可见敌人。
   - 装配线平台：最近掩体 15.0 m、40 m 内 3 个；最近中场布景 12.0 m（24 组）；×5 掩体 57、出现点 26；另有出生点正前 7.5 m 的南侧平台（高 1.2 m，平台上站着敌人）。`...assembly-line-after-gameplay.png` 中近处平台与平台上敌人清晰，左侧 15 m 有掩体，出生点 12 m 处有中场布景。
   - 货架巷道：最近掩体 15.5 m、40 m 内 2 个；最近中场布景 11.9 m（42 组）；×5 掩体 63、出现点 27。`...rack-aisle-after-gameplay.png` 中正前约 15.5 m 为新掩体，中场可见独立货架/托盘布景，敌人位于 15–40 m 的掩体与货架间。
   - 另外三张 `-after-scene.png` 为室内透视场景实拍，可看到平台、货架、独立货架/料车等布景与墙面刻度/描线；三张 `-before-overview.png`/`-after-overview.png` 为 ×1 与 ×5 的正交俯视布局总览（本轮已按核心层补掩体后的布局重拍）。
2. **布景数量无上限口径**：`BlueprintScenery` 的 `DecorCount` 与 `InteriorCount` 均为累加，没有 240 或其他数量上限；中场目标由 `RoomScaleDensity.FromArea(1/900, 场地面积)` 换算（放大前目标 2、放大后 42/38/42，已随面积 ×25 线性增长），并复用核心层 `MidfieldClusters`。三张 ×5 实测布景块数 908 / 932 / 979，全部大于 240（相对放大前 154/167/219 为 5.90/5.58/4.47 倍），中场布景组 42 / 24 / 42。测试实际断言：`scaled_decor > 240`、`scaled_decor > raw_decor * 2`、`scaled_target >= max(1, raw_target) * 15`（2 → 42/38/42）、`scaled_interior >= ceil(scaled_target * 0.5)`（42/24/42 ≥ 21/19/21）、`scaled_interior <= scaled_target`。
3. **文档数字与证据一致**：本说明所有用例数、时间、尺寸、掩体/布景距离、数量、耗时均来自 `验证/` 下结果 XML 与对应 `[Shards][Blueprint]` / `[Shards][RoomScale]` 日志行；构建耗时按最终 16:03Z 轮实测记录为 23.0 / 21.9 / 18.4 ms（同一构建受机器负载影响有几毫秒波动）。已把敌人编组改为按核心层运行期难度实测的 4 波 24 只（种子 1），未声称每波固定 6–7 只。

## 实拍与布局总览（12 张，1920×1080，全部由 PlayMode 实拍测试输出）

绝对路径前缀：`C:\Codes\roguelike-game\.worktrees\feat-auto-20261217-6182ed2c\2026-12-17-隙光-蓝图制图世界\实拍\`

- 放大前总览（原始布局 Factor=1，正交俯视）：
  - `放大前\blueprint-blueprint.ots.combat.machine-shop-before-overview.png`
  - `放大前\blueprint-blueprint.ots.combat.assembly-line-before-overview.png`
  - `放大前\blueprint-blueprint.ots.combat.rack-aisle-before-overview.png`
- 放大后总览（模板池 ×5，正交俯视）：
  - `放大后\blueprint-blueprint.ots.combat.machine-shop-after-overview.png`
  - `放大后\blueprint-blueprint.ots.combat.assembly-line-after-overview.png`
  - `放大后\blueprint-blueprint.ots.combat.rack-aisle-after-overview.png`
- 放大后室内透视（真实相机、蓝图档案天空盒）：
  - `放大后\blueprint-blueprint.ots.combat.machine-shop-after-scene.png`
  - `放大后\blueprint-blueprint.ots.combat.assembly-line-after-scene.png`
  - `放大后\blueprint-blueprint.ots.combat.rack-aisle-after-scene.png`
- 放大后越肩实拍（真实 OverTheShoulder 视角，玩家在出生点，5 个离出生点最近的敌人出现点放通用敌人）：
  - `放大后\blueprint-blueprint.ots.combat.machine-shop-after-gameplay.png`
  - `放大后\blueprint-blueprint.ots.combat.assembly-line-after-gameplay.png`
  - `放大后\blueprint-blueprint.ots.combat.rack-aisle-after-gameplay.png`

拍摄口径：总览与室内透视临时关闭了远景洗色（`_ShardsDistanceWashColor.w=0`）后在拍摄结束时还原；越肩实拍前调用 `Style.ApplyEnvironment(MainCamera)` 让蓝图天空盒入画。越肩实拍中敌人只取了最近 5 个出现点（不是完整波次），用于展示敌我距离与中场可读性。

## 复跑命令

```bash
cd "C:/Codes/roguelike-game/.worktrees/feat-auto-20261217-6182ed2c"
pwsh -NoProfile -File tools/unity.ps1 compile
pwsh -NoProfile -File tools/unity.ps1 playmode -Graphics -TestFilter Blueprint -Assembly Shards.Tests -TimeoutSeconds 1800
pwsh -NoProfile -File tools/unity.ps1 playmode -Graphics -TestFilter RoomScaleCoverageTests -Assembly Shards.Tests -TimeoutSeconds 1500
pwsh -NoProfile -File tools/unity.ps1 playmode -Graphics -TestFilter RoomScalePrototypeTests -Assembly Shards.Tests -TimeoutSeconds 1500
pwsh -NoProfile -File tools/unity.ps1 playmode -Graphics -TestFilter RoomTemplateCatalogTests -Assembly Shards.Tests -TimeoutSeconds 1500
pwsh -NoProfile -File tools/unity.ps1 playmode -Graphics -TestFilter "PlanLayoutTests|CrossingLayoutTests" -Assembly Shards.Tests -TimeoutSeconds 1500
pwsh -NoProfile -File tools/unity.ps1 editmode -TestFilter RunPlannerTests -Assembly Shards.Core.Tests
pwsh -NoProfile -File tools/unity.ps1 editmode -TestFilter RenderingAssetsTests -Assembly Shards.Editor.Tests
```

实拍输出默认落 `artifacts/screenshots/Blueprint/放大前|放大后/`（`SHARDS_BLUEPRINT_DIR` 环境变量可改根目录）；本交付目录中的 `实拍/` 是最终 16:03Z 轮（本地 00:03–00:04）从该输出目录复制归档的版本。

## 遗留问题

1. **未跑全量回归**：只跑了本世界定向用例与受影响既有定向用例；全量 EditMode / PlayMode（-Graphics）按约定等十个新画风世界都合入 main 后统一在 main 上跑。
2. **核心层其他世界的合并冲突**：本分支只解决了自己涉及的冲突；其他九个世界各自合入时仍需按核心层口径处理 `RoomScaleConfig` 白名单删除、`RoomScalePrototypeTests` 出现点/掩体断言、模板计数等同类冲突。
3. **测试稳定性观察**：在多工作树同时跑 Unity 的机器负载下，单进程一次跑 37 项既有受影响用例曾在场景重载边界遇到 Unity 内存管理器原生崩溃（崩溃点 `UnityEngine.TestTools` 场景切换，非断言失败）；拆分三组分别运行后全部通过并归档。合并后用单实例全量回归时应关注是否复现。
4. **基础尺寸不单独过校验**：见定向验证第 7 条（车间基础出现点距出生点 4.92 m < 6 m，×5 后 24.6 m）；模板加载顺序是 Apply→Validate，三张 ×5 实际校验通过。
5. **远景装饰尺寸**：墙面刻度、剖面线与天车/轨道等仍按人尺度（2–3 m 道具、5 m 刻度）生成，×5 房间远处墙饰在越肩视角里仍偏小；本次补强了掩体中场簇与按面积的中场布景，使出生点 12–30 m 内有可读布景与掩体，但未按 Factor 放大主题道具尺寸（会影响与角色的比例）。
6. **每波人数不是硬保证**：核心层 `TargetEnemiesPerWave=6` 是目标值，实跑种子 1 为 4 波 24 只（平均 6/波）；不同种子/房间实际每波人数由预算决定，不保证每波恒为 6–7 只。
7. **未新增编辑器菜单项**、未做真人试玩、不代签、不做手柄；未推送、未改 main；无 OpenSpec 变更与归档。
