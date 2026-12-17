# 蓝图制图 · 蓝底白线工程图（world.blueprint）交付说明

- 工作树：`C:\Codes\roguelike-game\.worktrees\feat-auto-20261217-6182ed2c`（分支 `feat/auto-20261217-6182ed2c`）
- 基线 `04d31f6`（已含面积 ×25 原型与敦煌/彩窗接线，本分支在工作树内 fast-forward 接入，未动 main）
- 本分支本地提交：`1933b7f`（世界实现与三张布局）、`e2d974c`（共享接线与试玩入口）、`97f4363`（定向测试与交付物）、其后本地修订提交（README 如实补注、断言修正与复跑结果）。**未推送，未改 main，未动其他分支/工作树。**
- 交付目录（绝对路径）：`C:\Codes\roguelike-game\.worktrees\feat-auto-20261217-6182ed2c\2026-12-17-隙光-蓝图制图世界\`

## 结论

- 世界 `world.blueprint` 已按正式发行标准接入：worlds / room_templates / rooms index / PlanLayouts 绑定 / run.json 首层类别 / zh-Hans 六个键齐全；规则横幅解析 `world.blueprint.rule.name`（放样），暂停页显示 `蓝图制图 / 放样` 与规则说明，规则页显示同一世界名与规则说明（不追加仅田园用的 `journey.rules.tip`），没有缺键回退。口径说明：暂停页与规则页用例是通过反射把 `RunState.CurrentRoom` 临时替换为伪造的蓝图 `RoomPlan` 后打开菜单读取 UI 文案，用于验证世界解析与缺键兜底，不是真实旅程走进蓝图房。
- 三个战斗房模板（仅战斗房，无 start/boss，不改共享敌人池）：
  - `blueprint.ots.combat.machine-shop`（计划 id `room.blueprint.combat.a`，蓝图车间）：基础 44×34 → ×5 **220×170**，墙高 6.5。
  - `blueprint.ots.combat.assembly-line`（`room.blueprint.combat.b`，装配线平台）：基础 46×30 → ×5 **230×150**，墙高 6.0。
  - `blueprint.ots.combat.rack-aisle`（`room.blueprint.combat.c`，货架巷道）：基础 42×36 → ×5 **210×180**，墙高 7.0。
  - 三张在 ×5 下构建 + `RoomValidator.Validate` 均返回空问题；出生点自身在导航网格上，出生点到全部出口（各 1 入 3 出）与全部出现点均 `IsReachable`。
- 试玩入口 `BlueprintPlaytest` 在用例中走通「进入 → 清房 → 到出口 → 换下一张 → 收尾」：车间→装配线平台→货架巷道→车间，换房后出现点重新放满敌人、网格地面与布景随房重建，收尾后敌人清空、画风档案还原。口径说明：清房由测试脚本对每个敌人调用 `Combat.ResolveHit`（伤害 3×最大生命）直接击杀，不是玩家打完整波；到出口由 `Player.Teleport` 把玩家放到出口站立点，触发试玩入口自身的换房判定；进入、生成敌人、换房与收尾均为 `BlueprintPlaytest` 真实逻辑。
- 布景/装饰按周长与面积生成且**无数量上限**：×5 后布景块数 784 / 642 / 876（>240；相对基础尺寸的 4.17–5.41 倍），中场布景组数 48 / 19 / 60；×5 出生点最近可碰撞掩体 10.3 / 15.0 / 15.5 m，40 m 内掩体 4 / 3 / 2 个，最近中场布景 13.5 / 26.5 / 11.9 m。
- 本场景定向用例 **12/12 通过**（结果文件 `验证/playmode-results-blueprint-12of12.xml`，XML start `2026-12-17 12:41:20Z` / end `2026-12-17 12:41:31Z`，即本地 20:41:20–20:41:31，晚于本轮最后一次源码改动 20:39:13）。
- 未跑完整游戏测试/全量回归（按约定留给合并后）；未做真人试玩、不代签、不做手柄。

## 进入方式（可玩性入口）

- 命令行：Unity 启动参数加 `-shardsBlueprint`，可选 `-shardsBlueprintRoom <模板 id|序号>`（序号 1/2/3 对应车间/装配线/货架）。也可在脚本或测试里调用 `BlueprintPlaytest.Install(Bootstrap, roomHint)`。
- 编辑器触发：在 `Library/BlueprintPlaytest.marker` 放一个占位文件后进入播放模式（**未新增 Editor 菜单项**，这点与敦煌不同）。
- 循环：按 `BlueprintContent.TemplateIds` 顺序循环三张；清房后靠近任一出口站立点（<1.5 m）自动换下一张；阵亡原地重整。离房/换房走完整清理-还原-重建：销毁布景与地面网格材质、还原地面材质与通用草丛节点、还原田园画风、清空敌人与投射物。
- 普通局：`Data/run.json` 首层 `roomCategories` 追加 `{"world":"world.blueprint","viewMode":"overShoulder"}`；`PlanLayouts.Bindings` 绑定三条计划 id→布局 id；`RunPlanner` 可抽到蓝图房（实测种子 1 抽到 `room.blueprint.combat.a`）。
- 试玩入口使用的敌人是共享池里的 `enemy.chaser` / `enemy.shooter` / `enemy.charger`（按出现点循环），未新增或修改任何敌人定义。

## 三张战斗房（基础尺寸 → ×5）

| 模板 id | 计划 id | 中文名 | 基础尺寸 → 放大后 | 墙高 | 掩体数（基础布局） | 平台 / 坡道 | 敌出现点 | 门 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| `blueprint.ots.combat.machine-shop` | `room.blueprint.combat.a` | 蓝图车间 | 44×34 → 220×170 | 6.5 | 11（原 8 + 中场 3） | 3 / 4 | 21（9 elevated + 12 ground） | 1 入 3 出 |
| `blueprint.ots.combat.assembly-line` | `room.blueprint.combat.b` | 装配线平台 | 46×30 → 230×150 | 6.0 | 9（原 8 + 中场 1） | 4 / 5 | 24（13 elevated + 11 ground） | 1 入 3 出 |
| `blueprint.ots.combat.rack-aisle` | `room.blueprint.combat.c` | 货架巷道 | 42×36 → 210×180 | 7.0 | 12（原 11 + 中场 1） | 2 / 2 | 19（6 elevated + 13 ground） | 1 入 3 出 |

- 出生点：车间基础 (0,0,-13.5)→(0,0,-67.5)；装配线 (-12,0,-12)→(-60,0,-60)；货架 (8,0,-15)→(40,0,-75)。
- 中场新增掩体（布局 JSON 按基础尺寸写入，仍由核心 ×5 放大）：车间 (2.6,-10.4) 4.2×2.2 h1.4、( -6,-6) 3×2.6 h1.6、(7.5,-6.5) 3×2.4 h1.7；装配线 (-12,-3) 3.5×2.4 h1.7；货架 (7.2,-10.8) 4×2.2 h1.6。均按 ≥1 m 盒体间距、≥1.5 m 出现点间距、门位≥2 m 校核后加入，放大后通过模板加载校验。
- 说明：布局 JSON 是房间定义（坐标为基础尺寸数据，与项目全部既有模板同构）；程序化布景代码（`BlueprintScenery`）不写固定数量表或固定坐标表，数量全部由房间尺寸、周长与布局盒体推导。

## 画风、地面网格与布景

- `BlueprintStyles`（`ProfileId = "blueprint"`）：16 个材质槽。墙/平台/道具/岩石等用蓝底水彩配方并把顶边提亮成白线；角色/敌人用赛璐璐保持可读性；天空、环境光、主光与远景洗色为蓝图档案。**未新增 `StyleMaterialRecipe` 子类**（避免破坏 `RenderingAssetsTests` 对配方子类集合的断言）。
- 地面：`BlueprintGrid.shader`（Shader 名 `Shards/BlueprintGrid`，URP UniversalForward），按世界坐标 `positionWS.xz` 绘制 1 m 细网格、5 m 粗网格与 45° 剖面线，`fwidth` 抗锯齿；线宽以米为单位（细 0.045 m、粗 0.11 m），所以长宽 ×5 只是每平方米内网格线数量变多，线条本身**不变粗**（见放大前/后总览对照）。资源位于 `Rooms/Blueprint/Resources/BlueprintShaders/`，由 `BlueprintStyles.CreateGroundMaterial()` 用 `Resources.Load<Shader>` 加载并校验名称；`BlueprintWorld` 把 `RoomBuilder.GroundName` 地面 MeshRenderer 的材质换成网格材质，Dispose 时还原原材质并销毁自建材质。**未并入 `ShardsShaders.All` 的 7 项自检**，未改共享着色器清单。
- `BlueprintScenery`（无碰撞 cube 装饰，挂在 `room.PropRoot/Blueprint Scenery`，材质共享、Dispose 全清并恢复被隐藏的通用草丛节点）：
  - 周长与通用工程图元素：四边尺寸线与每 5 m 刻度（数量=边长/5）、四角十字、墙顶压线与踢脚线、墙面 45° 剖面线（每 3 m 一枚，数量=墙长/3）、平台/掩体/内墙盒体顶边白描线、地面每 50 m 定位十字。
  - 周墙主题布景：车间机床/工作台交替；装配线控制柜/料架交替；货架托盘堆；通用制图桌（间距 26/30/32/28 m）。
  - **中场按面积布景** `PlaceInteriorClusters`：在场地内部按固定间距网格（车间 18 m、装配线 20 m、货架 17 m、通用 18 m）铺主题布景组，网格单元数由场地尺寸决定、**不做数量封顶**；车间为机床/工作台/料车，装配线为短传送带岛/控制台/料架，货架为托盘堆/独立货架，通用为制图桌。避开既有盒体、门洞前通道、出生点、出现点与奖励点；离房随根节点销毁。
  - 所有计数来自布局尺寸/周长，不含固定数量上限；`DecorCount` 与 `InteriorCount` 只增不截断。
- 放大：布局按基础尺寸书写，模板池加载时 `RoomLayoutScale.Apply` 按 `RoomScaleConfig.FactorFor(id)` 放大水平坐标/尺寸（高度、坡高、墙高不变），随后统一校验与搭建。本分支白名单 `RoomScaleConfig.Templates` = 果园 + 三个蓝图模板（**仅本分支验证用**，合入时由核心层比例化统一处理）。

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
7. `Game/Flow/JourneyController.cs`：建房前 `plan.WorldId == "world.blueprint"` 时 `SetProfile(BlueprintStyles.Profile)`；建房后 `_blueprint = new BlueprintWorld(_boot, Room, layout, plan.Seed)`；`ReleaseRoom` 里 Dispose 并还原田园档案。横幅与暂停/规则页沿用 main 的通用逻辑（`WorldRuleBanner` 的 `WorldId + ".rule.name"` + HasKey 兜底；`JourneyMenus` 的 `WorldNames(WorldDef)/Rules(WorldDef)` 形态不变，未改田园/水墨/剪纸三档文案（`BlueprintLayoutTests` 已用硬编码原文断言 `journey.field.rule`、`crossing.ink`、`journey.field.rule.papercut`、`journey.rules.tip` 四个键与 main 一字不差）。
8. `Game/Rooms/RoomScaleConfig.cs` 白名单追加三个模板 id（注释标明仅本分支验证）。
9. 既有测试适配：`RoomTemplateCatalogTests` ExpectedIds +3；`CrossingLayoutTests` / `PlanLayoutTests` 模板数 41→44；`RunPlannerTests` 模板数 41→44、类别数 15→16、modes 加 OverShoulder；`RoomScalePrototypeTests` 缩放判断改为按 `FactorFor(id) > 1` 通用判断，并把「种子 4 首门果园」改为「种子 35 首门果园」（新增房间类别改变了种子 4 的抽取序列；实测 35/44/56/73/125/153 均可，选用 35）。

## 定向验证（实际执行与结果）

未跑完整游戏测试/全量回归（按约定留给合并后）。以下均为本工作树实跑：

1. 编译：`pwsh -NoProfile -File tools/unity.ps1 compile` 退出码 0，最后一次在本轮源码改动（20:39:13 修正 `BlueprintWorldTests` 断言）之后；日志副本 `验证/compile-blueprint.log`。
2. **蓝图定向 PlayMode（带图形，含实拍）**：`pwsh -NoProfile -File tools/unity.ps1 playmode -Graphics -TestFilter Blueprint -Assembly Shards.Tests -TimeoutSeconds 1800`
   - **12 用例：12 Passed / 0 Failed / 0 Skipped**；结果文件 `验证/playmode-results-blueprint-12of12.xml`（XML `start=2026-12-17 12:41:20Z`、`end=2026-12-17 12:41:31Z`，本地 20:41:20–20:41:31，晚于本轮最后源码改动 20:39:13）。
   - 12 条用例：`BlueprintLayoutTests` 3 条（模板/仅战斗房/布局互异/登记；`EveryLayout_ScaledLayoutValidates_WithExpectedSizes` 只校验 ×5 布局并用未放大布局作坐标/数量对照；世界/类别/本地化键与三档既有文案硬编码比对）；`BlueprintSceneShotTests` 3 条（三张模板放大前后总览+室内透视+越肩实拍）；`BlueprintWorldTests` 6 条（三模板 ×5 构建与导航/掩体与中场布景近距、规则横幅与本地化、编组规划与清空、暂停页与规则页（反射替换伪造蓝图计划）、试玩入口进入/清房/换房/收尾（`ResolveHit` 击杀与 `Teleport` 到出口）、`SceneryDensity_ScaledDecorGrows_AndInteriorFillsAreaGrid` 布景密度与面积网格断言）。
   - 实测日志（`artifacts/unity/playmode.log` 的 `[Shards][Blueprint]` 行，最终 20:41 轮）：
     - `scaled template=blueprint.ots.combat.machine-shop bounds=220x170 wall=6.5 scale=5 build_ms=21.2 decor=784 interior=48 nearest_interior=13.5 nearest_cover=10.3 covers_within_40m=4 spawns=21 exits=3`
     - `scaled template=blueprint.ots.combat.assembly-line bounds=230x150 wall=6.0 scale=5 build_ms=15.6 decor=642 interior=19 nearest_interior=26.5 nearest_cover=15.0 covers_within_40m=3 spawns=24 exits=3`
     - `scaled template=blueprint.ots.combat.rack-aisle bounds=210x180 wall=7.0 scale=5 build_ms=16.5 decor=876 interior=60 nearest_interior=11.9 nearest_cover=15.5 covers_within_40m=2 spawns=19 exits=3`
     - `density template=...machine-shop raw_decor=145 scaled_decor=784 ratio=5.41 raw_interior=0 scaled_interior=48 raw_cells=4 scaled_cells=108 raw_perimeter=88.0 scaled_perimeter=440.0`；assembly `154→642 ratio=4.17 interior 0→19 raw_cells=4 scaled_cells=77`；rack `208→876 ratio=4.21 interior 0→60 raw_cells=4 scaled_cells=120`。
     - `encounter seed=1 template=room.blueprint.combat.a waves=2 enemies=5 spawns=21`（见遗留问题：共享难度上限未改，未宣称每房 24–32 只）。
     - 试玩入口换房：`Enter blueprint.ots.combat.machine-shop ... spawns=21 decor=784` → `assembly-line ... spawns=24 decor=642` → `rack-aisle ... spawns=19 decor=877`（入口 seed 为 `_roomIndex+1`（BlueprintPlaytest.cs:167）即首张 1、后续 2/3/1，与测试 seed=7 的 Rng 差 1 块托盘）→ 回到 `machine-shop ... spawns=21 decor=784`。
3. **既有受影响定向 PlayMode**：`-TestFilter "RoomTemplateCatalogTests|PlanLayoutTests|CrossingLayoutTests|RoomScalePrototypeTests" -Assembly Shards.Tests -Graphics`
   - **33 用例：33 Passed / 0 Failed / 0 Skipped**；结果文件 `验证/playmode-results-related-33of33.xml`（XML `start=2026-12-17 12:40:05Z`、`end=2026-12-17 12:40:31Z`）。含 `ScaledOrchard_RealJourney_FirstRoomEntersClearsAndTransitions`（改用种子 35 后通过）。
4. **核心规划器 EditMode**：`pwsh -NoProfile -File tools/unity.ps1 editmode -TestFilter RunPlannerTests -Assembly Shards.Core.Tests`
   - **51 用例：51 Passed / 0 Failed**；结果文件 `验证/editmode-results-runplanner-51of51.xml`（XML `start=2026-12-17 12:40:41Z`、`end=2026-12-17 12:40:54Z`）。
5. **编辑器渲染资产 EditMode**：`editmode -TestFilter RenderingAssetsTests -Assembly Shards.Editor.Tests`
   - **23 用例：23 Passed / 0 Failed**；结果文件 `验证/editmode-results-renderingassets-23of23.xml`（XML `start=2026-12-17 12:41:02Z`、`end=2026-12-17 12:41:04Z`）。
6. 关于基础尺寸校验的说明：布局 JSON 是未放大的基础尺寸定义；`RoomLayoutValidator` 在模板池加载时于 `RoomLayoutScale.Apply` **之后**执行，所以三张模板实际校验的都是 ×5 布局且全部通过。原始基础尺寸本身不单独过校验：例如车间基础出现点 `enemySpawns[19]` 距基础出生点 4.92 m（<6 m 规则），放大后该距离为 24.6 m。测试也按同一顺序只校验放大后布局，不 pretend 基础尺寸单独通过。

## 收尾自查（对应油画厚涂反馈）

1. **×5 越肩实拍里玩家周围 30–40 m 内的掩体与布景**（数据取自上方最终测试日志，1920×1080 图见 `实拍/放大后/`）：
   - 车间：最近可碰撞掩体边缘 10.3 m、40 m 内 4 个；最近中场布景 13.5 m（48 组中场布景）。`blueprint-blueprint.ots.combat.machine-shop-after-gameplay.png` 中正前偏右约 10 m 有新掩体，左侧约 20–30 m 有布景（料车/工作台），中距离可见敌人。
   - 装配线平台：最近掩体 15.0 m、40 m 内 3 个；最近中场布景 26.5 m（19 组）；另有出生点正前 7.5 m 的南侧平台（高 1.2 m，平台上站着敌人）。`...assembly-line-after-gameplay.png` 中近处平台与平台上敌人清晰，左侧 15 m 有掩体，前方 39 m 有新增掩体（部分被平台遮挡）。
   - 货架巷道：最近掩体 15.5 m、40 m 内 2 个；最近中场布景 11.9 m（60 组）。`...rack-aisle-after-gameplay.png` 中正前约 15.5 m 为新掩体，中场可见独立货架/托盘布景，敌人位于 15–40 m 的掩体与货架间。
   - 另外三张 `-after-scene.png` 为室内透视场景实拍，可看到平台、货架、独立货架/料车等布景与墙面刻度/描线；三张 `-before-overview.png`/`-after-overview.png` 为 ×1 与 ×5 的正交俯视布局总览。
2. **装饰数量上限**：`BlueprintScenery` 的 `DecorCount` 与 `InteriorCount` 均为累加，没有 240 或其他数量上限；三张 ×5 实测布景块数 784 / 642 / 876，全部大于 240（相对基础尺寸 145/154/208 为 5.41/4.17/4.21 倍），中场布景组 48 / 19 / 60。测试实际断言：`scaled_decor > 240`、`scaled_decor > raw_decor * 2`、面积网格容量 `scaled_cells >= raw_cells * 15`（独立按「边缘 8 m + 网格间距 18/20/17 m」重算：未放大 4 格 → 放大后 108/77/120 格）、`scaled_interior >= ceil(scaled_cells * 0.2)`（实测 48/19/60 ≥ 22/16/24 组）、`scaled_interior <= scaled_cells`。基础尺寸下中场组数为 0（42–46 m 的场地扣掉 8 m 边缘后网格单元很少且被掩体/平台/预留区占满），故不宣称基础尺寸有中场组；中场布景按面积铺开由面积网格容量与放大后组数断言佐证。
3. **文档数字与证据一致**：本说明所有用例数、时间、尺寸、掩体/布景距离、数量、耗时均来自 `验证/` 下结果 XML 与对应 `[Shards][Blueprint]` 日志行；构建耗时按最终 20:41 轮实测记录为 21.2 / 15.6 / 16.5 ms（同一构建受机器负载影响有几毫秒波动，本轮复跑前几轮为 13.6–19.4 ms）。没有把「每房 24–32 只、4–5 波」写成已达成。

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
pwsh -NoProfile -File tools/unity.ps1 playmode -Graphics -TestFilter "RoomTemplateCatalogTests|PlanLayoutTests|CrossingLayoutTests|RoomScalePrototypeTests" -Assembly Shards.Tests -TimeoutSeconds 1500
pwsh -NoProfile -File tools/unity.ps1 editmode -TestFilter RunPlannerTests -Assembly Shards.Core.Tests
pwsh -NoProfile -File tools/unity.ps1 editmode -TestFilter RenderingAssetsTests -Assembly Shards.Editor.Tests
```

实拍输出默认落 `artifacts/screenshots/Blueprint/放大前|放大后/`（`SHARDS_BLUEPRINT_DIR` 环境变量可改根目录）；本交付目录中的 `实拍/` 是最终 20:41 轮从该输出目录复制归档的版本。

## 遗留问题

1. **敌人编组数量未达任务口径（共享难度配置未改）**：任务原话「每房 24–32 只、分 4–5 波、每波 6–7 只」，但共享 `Data/difficulty.json` 的 `encounter` 仍是 `maxWaves=3 / maxEnemiesPerWave=7 / targetEnemiesPerWave=4`，本分支按「不改核心层通用逻辑、不改共享敌人池」未动它。普通局实测（种子 1，`room.blueprint.combat.a`）编组为 **2 波 5 只**。三张蓝图模板提供 21/24/19 个出现点，可在核心层比例化/难度配置按放大面积上调波次与每波上限后支撑 24–32 只口径；这一项需要由负责共享难度/核心比例化的任务在合并阶段统一处理，本交付不宣称已达成。
2. **缩放白名单仅本分支验证**：`RoomScaleConfig.Templates` 现含果园 + 3 个蓝图模板，Factor=5；合入时由核心层比例化任务统一处理（若核心已改全模板生效则移除本白名单改动）。
3. **既有测试种子漂移**：追加 `world.blueprint` 房间类别后，只更新了直接受影响的 `RoomScalePrototypeTests`（种子 4→35）与模板/类别计数断言；其他未跑的既有 PlayMode 用例（如 HUD/旅程流程相关种子）可能同样漂移，按约定留到合并后的全量回归一次性处理。
4. **基础尺寸不单独过校验**：见定向验证第 6 条（车间基础出现点距出生点 4.92 m < 6 m，×5 后 24.6 m）；模板加载顺序是 Apply→Validate，三张 ×5 实际校验通过。
5. **远景装饰尺寸**：本次补强了中场掩体与按面积的中场布景，使 ×5 出生点 40 m 内有掩体/布景；墙面刻度、剖面线与天车/轨道等仍按人尺度（2–3 m 道具、5 m 刻度）生成，×5 房间远处墙饰在越肩视角里仍偏小。若后续独立核对仍嫌远景单薄，可再决定是否按 Factor 放大主题道具尺寸（会影响与角色的比例，本次未做）。
6. **未新增编辑器菜单项**、未做真人试玩、不代签、不做手柄；未推送、未改 main；无 OpenSpec 变更与归档。
