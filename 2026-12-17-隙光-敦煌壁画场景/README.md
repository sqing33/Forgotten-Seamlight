# 敦煌壁画 · 矿彩飘带（W20）交付说明

分支 `feat/auto-20261217-4b82b956`（基线 `45e25bf`）。本世界标识为 `dunhuang / Dunhuang`，内容包自包含于
`game/Assets/StreamingAssets/Dunhuang/`，不触共享注册入口。本分支相对基线只修改两个既有代码文件：
`game/Assets/Shards/Game/Flow/JourneyController.cs`（+14/−1）与 `game/Assets/Shards/Game/UI/Screens/JourneyMenus.cs`
（+26/−10）；核心层 `game/Packages/com.shards.core` 与共享数据根 `game/Assets/StreamingAssets/Data` 均为零改动。
其余新增文件为敦煌内容包、世界/敌人/场景/试玩入口代码、定向测试与本目录交付物。

## 进入方式（可玩性入口）

- 编辑器菜单：Shards → 敦煌壁画 · 独立试玩入口（写 `Library/DunhuangPlaytest.marker` 后进播放模式）。
- 命令行：Unity 启动参数加 `-shardsDunhuang`，可用 `-shardsDunhuangRoom <模板 id|序号>` 指定首图。
- 局内循环：试玩入口按包内战斗模板顺序循环千佛龛院 → 飘带廊 → 云台三重；清房后靠近出口站立点
  （`DunhuangPlaytest` 判定距离 < 1.5m）换下一张；阵亡原地重整。start/rest/boss 三张布局在包内但不在
  试玩循环里。
- 操作：越肩默认键鼠；进敦煌房后角色重力 25→11、跳跃高度 1.2→2.6；下落中按住跳跃滑翔时重力降为 3；
  空中出手伤害 ×1.3（玩家与滑翔中的飘带灵）。

## 启用视角与战斗图

- 本世界 `worlds.json` 只声明 `viewModes: ["overShoulder"]`，包内六张模板的 `viewMode` 均为 overShoulder；
  其它视角档位未做。
- 三张战斗图（`overShoulder`）：
  - `dunhuang.ots.combat.niche-court` 千佛龛院：中央双台龛塔 + 东西坡 + 南梯，四角云座。
  - `dunhuang.ots.combat.ribbon-corridor` 飘带廊：主轴对射 + 中央残坛 + 两侧角廊。
  - `dunhuang.ots.combat.cloud-terrace` 云台三重：三级台座（1.4/2.6/3.2m）+ 云座。
- 另含配套图 `dunhuang.ots.start.gate-hall`（start）、`dunhuang.ots.rest.niche-hermitage`（rest）、
  `dunhuang.ots.boss.star-court`（boss，留在内容包内，共享登记不拷不登记，理由见接线第 1 条）。

## 本轮定向验证（未跑全量回归，按事项约定留给合并后整合）

- `tools/unity.ps1 compile`：退出码 0。
- PlayMode 定向（`-testFilter Dunhuang -assemblyNames Shards.Tests`）：**16 用例，15 Passed + 1 Inconclusive，0 Failed**。
  结果文件 `验证/playmode-results-dunhuang-16of16.xml`，`start-time="2026-12-17 03:30:39Z"`
  （本地 11:30:39，晚于最后一次源码改动 11:30:11；旧 `15of15.xml` 已删除）。原有 15 条之外，本轮补了 1 条
  可选整房可达用例，见下。
- 剪纸档 Inconclusive 的准确原因：本分支基线 `45e25bf` 的共享 `zh-Hans.json` 缺 `journey.field.rule.papercut`
  键（**该键合并 main 后才有**）；缺键时 `EqualTo(loc.Get(key))` 两侧同取占位符会恒真，所以
  `RuleBanner_PapercutTier_HitsKeyOrIsInconclusiveWhenMissing` 记 Inconclusive，不冒充通过。合并 main 补齐键后
  该用例会按真实文案断言。此前说明里“由 HasKey 正向用例覆盖”指的是 `world.ink.rule.name`，而 `world.ink`
  在 `WorldRuleBanner` 里属特殊档（固定 `crossing.ink`），并不走新增世界 `.rule.name` 分支；现已在用例中
  改为扫描 `Worlds.Items`：分支世界表只有 `world.pastoral`，没有可正向验证的新增世界，合并 main 后出现
  非特殊世界且键齐全时自动断言。
- 横幅用例走生产路径：`RuleBanner_ResolvesRealTextPerWorldTier` 直接调用
  `Bootstrap.Journey.WorldRuleBanner(RoomPlan)`——`GrantControl` 唯一调用的横幅解析入口。断言田园
  `journey.field.rule`、水墨 `crossing.ink`（按 `plan.WorldId == "world.ink"` 判定）、未登记
  `world.not_registered` 与缺键 `world.dunhuang` 都回退田园真实文案且不含 ⟦；并断言 `crossing.line` /
  `crossing.retrace` 键存在。Step 3/6 的追加句仍留在 `GrantControl`（`_ink != null && Step 3/6` 时追加
  `crossing.line`/`crossing.retrace`），与 main 同形，诊断分支基线无水墨实跑，未由定向用例实跑验证。
- 未登记世界暂停页/规则页用例真正处在未登记 id 下：`Pause_And_Rules_WithUnregisteredWorld_FallBackToPastoralWithoutThrowing`
  先用反射调用 `JourneyController.Start(false)` 开一局真实局，再经反射把 `Run.CurrentRoom` 换成
  `WorldId = "world.not_registered"` 的 `RoomPlan`（`RoomPlan` 构造器 internal、`CurrentRoom` 私有 setter，
  故用反射；其余字段沿用原房间），调用 `JourneyMenus.Pause` 并点击 `pause-rules`。断言暂停页
  `pause-world` 含田园世界名、`pause-rule` 等于 `world.pastoral.rule.desc` 的真实文案；规则页含田园世界名、
  田园规则说明与 `journey.rules.tip`；全程不抛异常、不出现 `not_registered` 或 ⟦；结束时还原
  `CurrentRoom`。用例不再依赖直接调用 `ResolveCurrentWorld("world.not_registered")`。
- 整房可达用例（本轮可选补强）：`EveryPackTemplate_SpawnReachesEveryExitAndEnemySpawn` 对包内六张模板逐张
  Build + 校验，用 `Room.IsReachable` 断言出生点自身在导航网格上、出生点到每个出口 `StandPosition` 有完整
  路径、出生点到每个敌人出现点有完整路径（此前只测了出生点 `NavMesh.SamplePosition` 与出口内侧 2.5m 的真实输入）。
- 其余用例覆盖：包内 ≥2 张 OTS 战斗图、六张布局数据校验、三图结构签名互异、飘带灵定义与 worlds.json 键、
  跳跃抬高与滑翔封顶下落、玩家/滑翔飘带灵空中加成与离房还原、离房无场景残留（装饰/天空/事件订阅/敌人定义）、
  六张图实建 + RoomValidator 空 + 出生点/出现点/出口断言、试玩入口实进房 + 8 出现点全出怪 + 收尾清空、
  真实输入用例（下条）、门标记物体断言（每门位两柱一梁、朝门内、颜色与墙可区分）。
- 真实输入用例 `PlaytestInput_MoveAttackAndExitSwitchesRoom`：按住 W 30 帧位移 > 0.5m；贴怪按左键最多 3 轮
  穿击直到飘带灵掉血；清房后贴出口内侧 2.5m，先单键自校准 W/D 世界方向，再脉冲按键直到 TemplateId 变化。
  清房那一步用 `SetHealth(0)` 逐帧结算，不算真实输入，已在此披露。模拟输入怪癖：按键状态事件只活一帧
  （每 10 帧重发保持按住）；双键对角会零移动（故单键脉冲自校准）；逐帧写 `Mouse.position` 会杀死移动；
  `ViewModeController.Exit` 发 `ModeChanged(null)`，用例内不换视角档。
- 实拍（9 张 1920×1080，`-Seed 7`）：
  - 机位实现：主视角走真实越肩视角（`Views.Enter` + 玩家 + `DunhuangWorld` 接管镜头 `clearFlags = Skybox`
    让敦煌天空入画）；机位在出口门内候选中按视线检测选择（`MainStandDistances` 18→10m、`MainLaterals`
    0/±1/±1.5/±2m；要求玩家躯干/头部与出口双柱/白梁对理想肩后机位无遮挡、机位不嵌几何），实际选中位置见
    `_work/shot-positions.log`。入口侧 `.entry` 不挂越肩 rig，用门内候选距离（6 / 5.5 / 5 / 6.5 / 7 / 4.5 / 8 / 10 / 12m）、侧移
    （0/±1.2/±2.2/±3m）、高度（2.8/3.2/2.4/3.6m）逐项试出能同时看见入口双柱与金梁的机位，玩家放在相机背后
    约 5m 处。cloudseats 为最高平台顶向心 7.5m、抬 3.2m 的低角度近景。`DunhuangWorld` 已在三组实拍里接管
    天空（主视角顶部可见天空；入口近机位正对门墙，画面里无天空）。
  - 实际站位/机位（`_work/shot-positions.log`）：
    - `dunhuang.niche-court` 主视角：门 (19,0,6)，玩家站 (1,0.1,7)（距门约 18.03m、横向侧移 1m），
      相机稳定位置 (-2.13,2.19,6.40)，warning_found=True。
    - `dunhuang.ribbon-corridor` 主视角：门 (21,0,5)，玩家站 (4,0.1,7)（距门约 17.12m、侧移 2m），
      相机 (2.20,1.96,6.40)，warning_found=True。
    - `dunhuang.cloud-terrace` 主视角：门 (18,0,-6)，玩家站 (0,0.1,-6)（距门 18m），相机
      (-3.13,2.19,-6.60)，warning_found=True。
    - `dunhuang.niche-court.entry`：门 (-19,0,0)，相机 (-13,2.80,0)（门内 6m、居中），玩家 (-8,0.1,0)。
    - `dunhuang.ribbon-corridor.entry`：门 (-21,0,0)，相机 (-15,2.80,0)（门内 6m、居中），玩家 (-10,0.1,0)。
    - `dunhuang.cloud-terrace.entry`：门 (-18,0,0)，相机 (-13,2.80,1.20)（门内 5m、侧移 1.2m），
      玩家 (-8,0.1,1.20)。
  - 逐张可见内容（已逐张看图核对）：
    - `dunhuang.niche-court-seed7.png`：玩家背影在画面中下；红色起手预警带横贯画面并另有斜向红色预警带；
      出口石青双柱与白梁在中央背景（门位 (19,6)）；右侧绿色云台、顶部天空与墙顶彩带入画。
    - `dunhuang.ribbon-corridor-seed7.png`：玩家背影在画面左下；前方飘带灵脚下有一条竖向红色起手预警带
      指向玩家；出口石青双柱与白梁在正前方中景（门位 (21,5)）；右侧石青掩体与朱砂飘带、墙顶彩带、顶部天空入画。
    - `dunhuang.cloud-terrace-seed7.png`：玩家背影在画面中下；左上角飘带灵起手，红色线形预警带横贯画面上方；
      出口石青双柱与白梁在正前方中景（门位 (18,-6)）；左侧是墙土色坡面，大块绿色平台在画面中下偏右，
      前方偏右有石青掩体，顶部天空入画。
    - `dunhuang.niche-court.entry-seed7.png`：入口朱砂双柱与金梁居中完整可见，正对门墙与墙顶彩带；
      左下区域是地面与土色墙面，没有掩体遮挡柱梁；画面无玩家、无起手预警、无天空。
    - `dunhuang.ribbon-corridor.entry-seed7.png`：入口朱砂双柱与金梁居中完整可见，前景无遮挡；门墙彩带
      与风化墙；画面无玩家、无起手预警、无天空。
    - `dunhuang.cloud-terrace.entry-seed7.png`：入口朱砂双柱与金梁居中完整可见；左侧前景有一块中性灰
      （约 130,137,138，非石青）掩体贴近画面左缘、不遮双柱与金梁；画面无玩家、无起手预警、无天空。
    - `dunhuang.niche-court.cloudseats-seed7.png` / `ribbon-corridor.cloudseats` / `cloud-terrace.cloudseats`：
      三张均为低角度近景，主体是绿色云台座、飘带装饰/彩绘墙面与一到两只飘带灵；看不到玩家、起手预警与
      出入口门标记（三张 cloudseats 预警像素计数为 0）。
  - 亮度实测（Rec601，`_work/luma.txt`，脚本直读交付目录 实拍/）：主视角 mean 129.2（ribbon）/ 133.5（cloud）/
    137.5（niche），topMean 154.1–170.8，>128 亮度像素占比 53.9%–67.9%；
    cloudseats mean 134.1–146.2、topMean 200.0–200.5、brightPct 60.3%–75.1%；入口三张 mean 131.0–146.8、
    topMean 141.8–164.4、brightPct 57.4%–74.7%。全组 >128 亮像素占比 53.9%–75.1%。
  - 逐张像素核对（本轮对实拍目录逐张采样统计）：主视角三张起手预警色（229,38,31 附近）像素均 > 2 万，出口石青柱
    渲染色（36,57,94 附近）均约 9000–10070 像素；入口三张入口朱砂柱渲染色（116,54,47 附近）分别约
    11.2 万 / 12.3 万 / 11.2 万像素（niche / cloud / ribbon）、金梁渲染色（140,116,70 附近）均 > 10 万像素；
    三张 entry 预警像素均为 0（画面不含起手预警）。
- 复跑命令：`bash 2026-12-17-隙光-敦煌壁画场景/_work/_work_chain.sh`。脚本自动定位工作树根，顺序执行：
  compile → Unity `-batchmode -runTests -testPlatform PlayMode -testFilter Dunhuang -assemblyNames Shards.Tests`
  （结果复制为 `验证/playmode-results-dunhuang-16of16.xml`）→ 9 个截图点全部重拍并复制到 `实拍/` →
  `_work/luma-run.ps1` 写 `_work/luma.txt` → 打印每个截图门的机位到 `_work/shot-positions.log`，末行汇总
  `CASES / FAILED / INCONCLUSIVE / SHOTS`。注意 Unity 测试运行器遇到 1 条 Inconclusive 返回退出码 2，
  脚本以 XML 中 `CASES>0 且 FAILED=0` 判成功（输出 `UNITY_TEST_EXIT=2` 属预期），本机实跑末行：
  `CASES=16 FAILED=0 INCONCLUSIVE=1 SHOTS=9`。
- 单步等价：`pwsh tools/unity.ps1 screenshot -Shot dunhuang.<id> -Seed 7`，9 个 id 为
  `niche-court / ribbon-corridor / cloud-terrace / niche-court.cloudseats / ribbon-corridor.cloudseats /
  cloud-terrace.cloudseats / niche-court.entry / ribbon-corridor.entry / cloud-terrace.entry`；
  亮度统计 `pwsh 2026-12-17-隙光-敦煌壁画场景/_work/luma-run.ps1`；测试单步等价：
  `Unity.exe -batchmode -projectPath <root>/game -logFile artifacts/unity/playmode-dunhuang.log -runTests
  -testPlatform PlayMode -testResults artifacts/unity/playmode-results.xml -testFilter Dunhuang
  -assemblyNames Shards.Tests`。

## 整合接线文本（交整合任务落共享文件）

本分支已落（共享数据根保持干净）：`DunhuangWorld` 切相机 Skybox 并离房还原；`JourneyController` 的横幅解析
只留一处 `public string WorldRuleBanner(RoomPlan plan)`，`GrantControl` 只调用它一次（Step 3/6 追加句与 main
同形），已删除旧 `ResolveRuleText` 与先算后覆盖的三行死代码；`JourneyMenus` 取值行为
`ResolveCurrentWorld()`：`worlds.Contains(worldId) ? worlds.Get(worldId) : worlds.Get("world.pastoral")`
（当前 main 用 `TryGet` + `if (world == null) return;`），`Pause` 保持 main 的 4 参签名。整合仍需落以下六处
（共享数据根与入口，均给文本）。接线顺序（必须按此先后落）：先补第 6 条 zh-Hans 键，再第 5 条 enemies.json，
再第 1 条目录登记（worlds / room_templates / rooms index / PlanLayouts.Bindings），再第 2 条 JourneyController
接线，再第 3 条 GameBootstrap 敌人装载，最后第 4 条 run.json 类别（与第 2 条同进同出）：

1. 目录登记（共享数据根成套）：把包内**五张**布局 JSON 拷入 `Data/rooms/`：`dunhuang.ots.start.gate-hall` /
   `dunhuang.ots.rest.niche-hermitage` / `dunhuang.ots.combat.niche-court` / `dunhuang.ots.combat.ribbon-corridor` /
   `dunhuang.ots.combat.cloud-terrace`；**`dunhuang.ots.boss.star-court` 不拷、不登记**（包内六张是“六张模板”，
   共享登记是“五张布局”，两者不矛盾）。`index.json` 加对应五个 id；`room_templates.json` 加五条计划定义且
   每条带 `nameKey`：`room.dunhuang.start`（`room.dunhuang.start.name`，functions `["start"]`）/ `.rest`
   （`.rest.name`，`["rest"]`）/ `.combat.a` / `.combat.b` / `.combat.c`（`.combat.a.name` 等，
   `["combat","elite","hard"]`），均 `world=world.dunhuang`、`viewMode=overShoulder`；不登记
   `room.dunhuang.boss`——RunDataRules 要求含 Boss 模板的类别恰好有一个可出现的 Boss 敌人，包内只有非 Boss 的
   `enemy.dunhuang_ribbon`，登记 boss 模板会在启动校验抛 ContentValidationException；boss 布局留在内容包内。
   `worlds.json` 加 `world.dunhuang`（`nameKey`/`ruleNameKey`/`ruleDescKey` 指向 `world.dunhuang.*`，
   `viewModes ["overShoulder"]`）；`PlanLayouts.Bindings()` 加五条绑定（`room.dunhuang.start→
   dunhuang.ots.start.gate-hall` 等同名映射）。行号注记：与 main 合并后锚点行号会漂移，落文本前按方法名
   重定位；`JourneyMenus.Pause` 以 main 的 `TryGet` + `world == null` 早退为准（见返工披露冲突块 2）；
   UXML 的 `pause-rule` 静态 loc 只是默认值、由代码按当前世界覆写。
   接线第 1 条选型说明（目录登记，旧说明误写为第 3 条）：目录必须成套登记（`index.json` 驱动 catalog，布局
   不进 index 就不进 catalog；`PlanLayouts` 构造要求计划条目与 catalog 模板成套），故整合任务把**五张**
   （start/rest/三张战斗；不含 boss.star-court）布局成套登记进 `Data/rooms`；crossing 式独立库
   （BindCrossing 路线）仅作为后续多内容包扩展的备选记录在案。共享数据根在本分支按并行约定回退
   （e3a28b9），避开与剪纸分支在 `PlanLayouts.cs` / `room_templates.json` / `rooms/index.json` / `worlds.json`
   上的硬冲突。
2. `JourneyController.cs` 世界实例接线（按方法名重定位，不带行号）：
   - 世界实例创建在 `Enter(IRoomTemplate)` 内；main 当前分支顺序为 ink / papercut / pixel / cyberpunk / ukiyo /
     comic / clay / else，敦煌的 `else if (plan.WorldId == "world.dunhuang")` 必须插在 clay 分支之后、else 之前：
     `_dunhuang = new DunhuangWorld(_boot, Room, Player);`，字段 `private DunhuangWorld _dunhuang;`
   - `internal void Tick(float dt)`：`_dunhuang?.Tick(dt);`
   - `void ReleaseRoom()`：`_dunhuang?.Dispose(); _dunhuang = null;`
   - 横幅：`GrantControl` 现在只写 `var rule = WorldRuleBanner(plan);` 后接
     `if (_ink != null && (plan.Step == 3 || plan.Step == 6)) rule += ...`，与 main 完全同形；`WorldRuleBanner(RoomPlan)`
     的 tier 逻辑（papercut→journey.field.rule.papercut、ink→crossing.ink、pastoral→journey.field.rule、
     其余 `WorldId + ".rule.name"` 且 HasKey 兜底、缺键回退 `_ink == null ? journey.field.rule : crossing.ink`）
     与 main 当前实现一致。**整合时保留 main 的 `OnUkiyoWarning()` 方法与 main 的 `WorldRuleBanner` 实现，只把
     `WorldRuleBanner` 设为 `public`**（定向用例 `RuleBanner_*` 直接调用该生产入口；若不想 public，可同时把
     用例改为反射调用，但不要留两份解析方法，也不要恢复被覆盖的三行死代码）。
3. `GameBootstrap.cs`（`content = GameContent.Load(dataDirectory);` 之后）敌人装载：
   ```csharp
   var dunhuangIssues = Rooms.DunhuangContent.LoadEnemiesInto(content.Database);
   if (dunhuangIssues.Count > 0)
       Debug.LogWarning($"[Shards] 敦煌敌人表有 {dunhuangIssues.Count} 条校验问题,仍按原样装载。");
   ```
   不装则 run.json 一旦加入敦煌类别，RunDataRules 的敌人池校验会在开局失败；试玩入口与截图点自装，不受影响。
4. `Data/run.json` 的 `layers[0].roomCategories`（当前 main 为 layers 数组，每层带 roomCategories）追加一行：
   `{ "world": "world.dunhuang", "viewMode": "overShoulder" }`（与第 2 条同进同出，否则计划校验报错）。
5. `Data/enemies.json` 追加 `enemy.dunhuang_ribbon`（health 55、poise 18、speed 3.4、preferredRange 3–9、
   攻击 lash(line 13/0.5, dmg8) + flutter(sector 3.2/110°, dmg6, parryable)、cost 8、spawnWeight 1、
   worlds `["world.dunhuang"]`、viewModes `["overShoulder"]`）；包内副本在 `StreamingAssets/Dunhuang/enemies.json`。
6. `Data/localization/zh-Hans.json` 追加键（缺键运行时显示 ⟦键名⟧，接线前必须先补）：
   - `world.dunhuang.name = 敦煌壁画`
   - `world.dunhuang.rule.name = 飞天`
   - `world.dunhuang.rule.desc = 洞窟重力更低：跳得更高，空中按住跳跃可乘飘带滑翔；空中发动的攻击伤害提高 30%。离房还原。`
   - `enemy.dunhuang_ribbon.name = 飘带灵`
   - `room.dunhuang.start.name = 经幡门厅`
   - `room.dunhuang.rest.name = 龛室禅窟`
   - `room.dunhuang.combat.a.name = 千佛龛院`
   - `room.dunhuang.combat.b.name = 飘带廊`
   - `room.dunhuang.combat.c.name = 云台三重`
   （`room.dunhuang.boss.name` 暂不登记 boss 模板故不列；日后启用 boss 布局再补 `星图坛城`。）

## 返工披露（本轮核验六条意见的落实与历史）

- 对当前 main（本机 `fda5c51`）只读试合并实测：**2 个文件、3 个冲突块**（并非无冲突）：
  1. `JourneyController.cs` 的 `WorldRuleBanner` 声明块（main 在此前新增了 `OnUkiyoWarning()`，且方法为 private；
     分支为 public 且注释不同；方法体逻辑一致）→ 保留 main 的 `OnUkiyoWarning()` 与单份 `WorldRuleBanner`
     （设为 public 供定向用例调用），不要留两份；`GrantControl` 本体的 `var rule = WorldRuleBanner(plan);` 与
     Step 3/6 追加行已与 main 一致，不再是冲突点。
  2. `JourneyMenus.cs` 的 `Pause` 世界解析块：main 为 `TryGet(worldId, out world)`→失败 `TryGet("world.pastoral")`
     →`if (world == null) return;`；分支为 `world = ResolveCurrentWorld()`（内用 `worlds.Contains(worldId) ?
     worlds.Get(worldId) : worlds.Get("world.pastoral")`）。整合必须保留 main 的 `TryGet` 与 `world == null`
     早退，并删掉分支的 `ResolveCurrentWorld` 助手（用例已不直接调用它，改走 `Pause` 生产路径）。
  3. `JourneyMenus.cs` 的 `Rules` 末尾：main 在 papercut 后新增了 `world.ukiyo`（`ukiyo.room.rule`）与
     `world.clay`（`crossing.clay`）两行；分支没有这两行。整合必须保留 main 的 ukiyo 规则行（以及 clay 行）。
- 本轮已修正的说明不符：核心层已恢复基线原样（无子类/无虚拟化，容错只在 `JourneyMenus.ResolveCurrentWorld`
  的 Contains 守卫），旧表述已删除；冲突块数按只读试合并实测改写为 3 块；共享登记统一为“包内六张模板、
  目录登记五张布局（不含 boss.star-court）”；目录登记选型说明编号改为第 1 条（旧稿误标第 3 条，而第 3 条
  实际是 GameBootstrap 敌人装载）；入口机位按实际写入（niche/ribbon 相机在门内 6m、玩家在 11m；cloud 相机
  门内 5m 侧移 1.2m、玩家 10m）；亮度数字与 `_work/luma.txt` 对齐；剪纸 Inconclusive 原因、合并 main 后才
  有该键、以及新增世界 HasKey 正例的适用对象均已更正；未验项补列“正式局经门进入敦煌房”。
- 旧实拍问题与本轮重拍：旧主视角 cloud-terrace 看不到出口门标记（石青柱像素约 60）、ribbon-corridor 看不到
  玩家、三张 `.entry` 预警像素为 0 且 ribbon-corridor 的 `.entry` 入口柱被前景掩盖；本轮改为带房间几何
  视线检测的机位选择（主视角要求玩家/预警/出口双柱白梁无遮挡；入口要求双柱金梁均无遮挡），9 张全部重拍，
  逐张实际可见内容见上节。
- 历史提交与迭代记录见 `git log --oneline 45e25bf..HEAD`；本说明随本轮提交入库。共享行为与断言修正：横幅四档与 main 的剪纸/水墨/田园取值
  同构（新增世界才按 WorldId 取规则名且缺键回退）；出生点断言为实检查（范围/导航/碰撞）；门标记物体断言读
  实际 transform 与材质颜色；离房还原覆盖装饰/天空/事件订阅，飘带灵定义改为幂等常驻共享库（零覆盖还原逻辑与
  ContentTable.Remove API 已按核验意见在 e3a28b9 回退）。

## 美术与规则实现要点

- 矿物色表：赭石地 / 风化粉墙 / 石青碑 / 石绿台 / 浅土路；装饰色带（栏架彩带、佛光、卷云、飘带）走
  WatercolorRecipe 材质（带颗粒），装饰全部由房间几何推导，种子 = FNV-1a(模板 id)，同图同画可复现。
- 围墙内侧面画栏架彩带 + 佛光 + 风化斑；墙两面加佛龛画；高台边做起跳云座 + 贝塞尔飘带；天空盒换
  ShardsShaders.WatercolorSky（石青 zenith / 土黄 horizon），另加暖向自建补光；离房 Dispose 全量还原。
- 飞天规则：CharacterMotor.Settings 重力 11 / 跳高 2.6（原值 25 / 1.2 记档还原）；滑翔 = 按住跳跃 + 未落地 +
  下落时重力 3；空中加成挂 DamageStage.World 单次乘算 ×1.3（玩家与滑翔中的飘带灵）。
- 飘带灵：悬浮 1.55m + bob 0.18，突进 4.2m/s（冷却 2.2–3.8s，射线避让），头顶金环 + 朱砂披帛 + 三条摆动
  飘带；不改共享 EnemySilhouettes，外观由 DunhuangRibbonSpirit 组件在 director.Spawned 时挂接。

## 未验项 / 遗留

- **正式局经门进入敦煌房：未验**（共享数据根未改，敦煌未登记 worlds/room_templates/run/layouts/zh-Hans；目前只能
  通过试玩入口、截图点和定向用例进入，整合后需在正式局验证经门进入、清房、换房与暂停/规则页）。
- 未跑全量 EditMode / PlayMode 回归（按事项约定留合并后整合会话一次性执行）。
- 水墨 Step 3/6 的 `crossing.line` / `crossing.retrace` 追加句保留在 `GrantControl` 且与 main 同形，
  分支基线无水墨实跑房，未由定向用例实跑验证；新增世界 `.rule.name` 正例在分支世界表没有非特殊世界，
  合并 main 后由同一用例自动启用。
- i18n 键、run.json 类别、bootstrap 敌人装载、控制器世界实例接线按并行约定交整合任务（文本见上），
  合并时须手工处理上列 3 个冲突块。
- 只启用 overShoulder 一档；firstPerson / topDown2D 等战斗图未做。
- 飘带灵与装饰为程序化几何 + 顶点画，无手模美术资产。
- 真人试玩、画风、音频、时长与所有者签字继续挂起；手柄不做。
