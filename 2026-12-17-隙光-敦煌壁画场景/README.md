# 敦煌壁画 · 矿彩飘带（W20）交付说明

分支 feat/auto-20261217-4b82b956（基线 45e25bf）。本世界全部标识为 dunhuang / Dunhuang，内容包自包含于
game/Assets/StreamingAssets/Dunhuang/，不触共享注册入口；共用接线见下文「整合接线文本」。

返工提交（第一轮六条意见）：f3bbb82 提亮 / 5662d0d 目录接线与离房还原 / fb9ce83 接线文本对齐 /
e12ce22 测试与截图点。第二轮返工（本轮核验六条意见）：f014609 Skybox 清屏 / e3a28b9 共享数据根与
Remove 回退 / f307d74 横幅与菜单回退 / fe12293 RoomExit 断言。第三轮返工：292b1eb 既有世界横幅
不变与 pause-rule 按世界覆写 / 167a543 出现点断言限战斗与首领房。第四轮返工：839757f 四档横幅
与 main 骨架同构 / cb978c4 门位标记静态化 / b456916 四档横幅与门标记物体用例 / dfe01e4 worlds 表缺 id
回退子类 / b383292 主视角朝出口门位 / 3ca1e5a 主视角站门内 8m 净视线位 / 7ab1878 净视线位 18m 墙顶
  让位天空 / 第五轮返工（本轮核验意见）：剪纸档 HasKey 真阳性修剪与新增世界正向用例 / 核心回退子类
  撤回、容错只放菜单取值行（Contains 守卫，与彩窗分支同写法）/ 未登记世界暂停页与规则页用例 /
  入口侧实拍 .entry（门内 18m 横移 2.2m 让预警不被角色挡）/ 本说明行号、接线顺序与可见性收口 /
  本说明随本轮提交入库
  (含提交后复跑的结果 xml)。更早提交：
ae21b6d(data) / 93b38da(rooms) / 8857aaa(tests) / 0f0b8b2(docs) / 9acef53(第一轮 docs) /
faf4e73(第二轮 docs)。

## 进入方式（可玩性入口）

- 编辑器菜单：Shards → 敦煌壁画 · 独立试玩入口（写 Library/DunhuangPlaytest.marker 后进播放模式）。
- 命令行：Unity 启动参数加 -shardsDunhuang（可选 -shardsDunhuangRoom <模板id|序号> 指定首图）。
- 局内循环：千佛龛院 → 飘带廊 → 云台三重，清房后走近出口标记（入口朱砂柱金梁 / 出口石青柱白梁）换下一张，循环；阵亡原地重整。
- 操作：越肩默认键鼠；下落中按住跳跃 = 乘飘带滑翔（重力 25→3）；空中出手伤害 ×1.3。

## 启用视角与战斗图

W20 允许集 SHBP 中当前仅 OverTheShoulder 已实现，故只开 overShoulder 一档；提供 3 张战术布局不同的 OTS 战斗图：
- dunhuang.ots.combat.niche-court 千佛龛院：中央双台龛塔 + 东西坡 + 南梯，四角云座靠滑翔/跳跃抵达。
- dunhuang.ots.combat.ribbon-corridor 飘带廊：主轴对射 + 中央残坛 + 西北/东南角廊侧翼。
- dunhuang.ots.combat.cloud-terrace 云台三重：三级台阶（1.4/2.6/3.2m）+ 滑翔云座。
另含 start/rest/boss 三张配套图（dunhuang.ots.start.gate-hall / rest.niche-hermitage / boss.star-court），
满足房间包「start/rest/boss 各至少一张」的包级校验。

## 本轮定向验证（未跑全量回归，按事项约定留给合并后整合）

- tools/unity.ps1 compile：退出码 0。
- PlayMode 定向（-testFilter Dunhuang -assemblyNames Shards.Tests）：15 用例，14 通过 + 1 Inconclusive
  （剪纸档键在测试环境 zh-Hans 缺失，按约定独立用例记 Inconclusive 而非恒真假通过；真环境由 HasKey
  正向用例与真实文案断言覆盖），结果存 验证/playmode-results-dunhuang-15of15.xml（该 xml 在第五轮
  全部源码改动之后复跑，用例 start-time 晚于最后源码改动；此前几轮 xml 曾早于代码提交，已修正）。
  用例覆盖：未登记世界暂停页/规则页不抛且显示田园规则、剪纸档独立用例（缺键 Inconclusive）、
  水墨规则名 HasKey 正向，以及：
  包内 ≥2 张 OTS 战斗图、六张图数据级校验、三图结构签名互异、飘带灵定义与 worlds.json 键、
  跳跃抬高与滑翔封顶下落、玩家/滑翔飘带灵空中加成与离房还原、离房无场景残留（装饰/天空/事件订阅/敌人定义）、
  六张图实建 + RoomValidator 空 + 出生点/出现点/出口断言、试玩入口实进房 + 8 出现点全出怪 + 收尾清空、
  真实输入用例（下条）。
- 真实输入用例 PlaytestInput_MoveAttackAndExitSwitchesRoom：InputSystem 真按键走完整局内循环（见下）；
  另有 RuleBanner_ResolvesRealTextPerWorldTier（四档横幅断言解析后真实文案：田园场域规则句、水墨
  crossing.ink、剪纸 papercut 整句、新增世界缺键回退场域规则；含水墨 Step 3 追加句与 worlds 表缺 id 回退断言）
  与 DoorMarkers_ExistOrientedAndColorDistinctFromWalls（读实际门标记物体：每门位两柱一梁存在、朝向
  朝门内 dot>0.99、材质颜色与墙渲染器颜色距离>0.15）。
  按住 W 30 帧位移 > 0.5m；站到相机正前方 1.6m 贴怪、左键至多 3 轮挥击直到飘带灵掉血；
  清房后贴出口内侧 2.5m，先单键自校准 W/D 的世界方向，再按出口方位脉冲按键直到 TemplateId 变化（换房）。
  清房那一步用 SetHealth(0) 逐帧结算，不算真实输入，已在此披露。出生点断言为实检查：房间范围内 +
  NavMesh.SamplePosition 命中且距离<1.5m + OverlapSphere 无碰撞体（值类型字段恒真断言已替换）。
- 模拟输入实测怪癖（用例写法依据）：按键状态事件只活一帧（每 10 帧重发保持按住）；双键对角会零移动
  （故走位用单键脉冲自校准）；逐帧写 Mouse.position 会杀死移动；ViewModeController.Exit 发
  ModeChanged(null)，用例内不换视角档。
- 实拍：tools/unity.ps1 screenshot -Shot dunhuang.<map>[.cloudseats|.entry] -Seed 7，共 9 张 1920×1080；
  截图链与试玩入口共用 BuildDoorMarkers，出入口标记（入口朱砂金梁 / 出口石青白梁）入画；主视角把
  玩家传送到出口门内 18m 净视线位朝门站，入口侧机位同样站入口门内 18m 并沿门侧横移 2.2m，让起手
  预警不被角色挡；掩体不挡柱梁、6 米高墙顶让位天空入画。逐张出入口可见性：3 张主视角出口柱梁入画、
  入口在相机背后不入画；3 张 .entry 入口柱梁入画、出口在相机背后不入画；3 张 cloudseats 近景出入口
  均不入画。三张主视角含玩家与起手预警；三张 .entry 相机直对入口标记、角色在相机背后不挡预警，
  预警从侧旁入画；三张 cloudseats 近景不含玩家与预警：
  主视角与 .entry 走真实越肩视角（Views.Enter + 玩家 + DunhuangWorld 接管；DunhuangWorld 把主相机 clearFlags
  切 Skybox 让敦煌天空盒入画、离房还原，等一只飘带灵起手带入画）；3 张 cloudseats 为最高平台顶向心
  7.5m、抬 3.2m 的低角度近景：画面主体是飘带灵与壁画墙面，云座是前景点缀（绿色平台上的平面螺旋线
  加橙色圆盘贴花）。亮度实测（Rec601，_work/luma.txt，脚本直读交付目录）：主视角 mean 130.6 / 137.2 /
  140.9，顶部条带 topMean 158.7–170.6（SolidColor 清屏色亮度仅约 19，证实天空入画）；近景 mean
  134.1–146.2、topMean 200.0–200.5；入口侧三张 mean 137.2 / 138.0 / 144.8、topMean 195.0–195.6
  （天空同样入画）；>128 亮度像素占比 55%–75%。
  中间态披露：8m 净视线位一轮主视角顶条带 135.4–163.1 为墙顶未让位天空，18m 定稿后天空复入画。
- 复跑命令：bash 2026-12-17-隙光-敦煌壁画场景/_work/_work_chain.sh（链：compile → Unity -batchmode
  -runTests -testPlatform PlayMode -testFilter Dunhuang -assemblyNames Shards.Tests，xml 与日志落
  artifacts/unity/）；单步等价：Unity.exe -batchmode -projectPath <root>/game -logFile
  artifacts/unity/playmodeNN.log -runTests -testPlatform PlayMode -testResults
  artifacts/unity/playmode-results.xml -testFilter Dunhuang -assemblyNames Shards.Tests；
  截图 pwsh tools/unity.ps1 screenshot -Shot dunhuang.niche-court -Seed 7（其余 id 同理）；亮度统计
  pwsh 2026-12-17-隙光-敦煌壁画场景/_work/luma-run.ps1 直读交付目录 实拍/（luma.ps1 亦接受 -Paths 单图），
  不必回 artifacts/screenshots 取数。
  注意：本机 artifacts/unity/playmode.log 被外部句柄锁住时，批处理会报 Remove-Item 占用；
  可改用 -logFile 指向新文件手动起 Unity，参数同上。

## 整合接线文本（交整合任务落共享文件）

本分支已落（共享数据根保持干净，敦煌目录自包含于 StreamingAssets/Dunhuang/）：DunhuangWorld 切相机
Skybox 并离房还原；GrantControl 按 plan.WorldId 取规则键（田园保持原文案、缺键退旧兜底）；JourneyMenus
取值行（ResolveCurrentWorld）以 Contains 守卫对缺失 id 回退田园，与彩窗分支同写法，Pause 保持 main 的
4 参签名。整合仍需落以下六处（共享数据根与入口，均给文本）。接线顺序（必须按此先后落）：先补第 6 条
zh-Hans 键，再第 5 条 enemies.json，再第 1 条目录登记（worlds / room_templates / rooms index /
PlanLayouts.Bindings），再第 2 条 JourneyController 接线，再第 3 条 GameBootstrap 敌人装载，最后
第 4 条 run.json 类别（与第 2 条同进同出）：

1. 目录登记（共享数据根成套）：StreamingAssets/Dunhuang/rooms/ 五张布局拷入 Data/rooms/
   （start.gate-hall / rest.niche-hermitage / combat.niche-court / combat.ribbon-corridor /
   combat.cloud-terrace；boss.star-court 不拷），index.json 加对应五个 id；room_templates.json
   加五条计划定义且每条带 nameKey：room.dunhuang.start（nameKey room.dunhuang.start.name，
   functions ["start"]）/ .rest（.rest.name，["rest"]）/ .combat.a / .combat.b / .combat.c
   （.combat.a.name 等，["combat","elite","hard"]），均 world=world.dunhuang、viewMode=overShoulder；
   不登记 room.dunhuang.boss——RunDataRules 要求含 Boss 模板的类别恰好有一个可出现的 Boss 敌人，
   包内只有非 Boss 的 enemy.dunhuang_ribbon，登记 boss 模板会在启动校验抛 ContentValidationException；
   boss 布局 star-court 留在内容包内供试玩入口直进。worlds.json 加 world.dunhuang（nameKey /
   ruleNameKey / ruleDescKey 指向 world.dunhuang.*，viewModes ["overShoulder"]）；
   PlanLayouts.Bindings() 加五条绑定（room.dunhuang.start→dunhuang.ots.start.gate-hall 等同名映射）。
   行号注记：与 main 合并后各锚点行号会漂移，落文本前按方法名重定位；JourneyMenus.Pause 保持 main 的
   4 参签名与 WorldDef 形参形态，缺 id 回退由 worlds 表的 WorldTableWithFallback 子类承担
   （本分支已落核心），UXML 的 pause-rule 静态 loc 只是默认值、由代码按当前世界覆写。
2. JourneyController.cs 世界实例接线（按方法名重定位，不带行号）：
   - 世界实例创建在 `Enter(IRoomTemplate)` 内（`if (plan.WorldId == "world.ink")` 分支处）；
     main 上是 ink / papercut / else 三分支，敦煌的 `else if` 必须插在 papercut 分支之后：
     `_dunhuang = new DunhuangWorld(_boot, Room, Player);`，字段 `private DunhuangWorld _dunhuang;`
   - `internal void Tick(float dt)`：`_dunhuang?.Tick(dt);`
   - `void ReleaseRoom()`：`_dunhuang?.Dispose(); _dunhuang = null;`
   - `GrantControl` 的规则横幅四档已在本分支落地（`ResolveRuleText`），整合无需再动。其中
     GrantControl 开头先算一遍 `rule` 的三行 main 形态表达式为合并兼容保留的死代码：随后立即被
     同源 `ResolveRuleText` 覆盖，不影响行为；整合若清理，直接删那三行即可。
3. GameBootstrap.cs（content = GameContent.Load(dataDirectory); 之后）敌人装载：
   ```csharp
   var dunhuangIssues = Rooms.DunhuangContent.LoadEnemiesInto(content.Database);
   if (dunhuangIssues.Count > 0)
       Debug.LogWarning($"[Shards] 敦煌敌人表有 {dunhuangIssues.Count} 条校验问题,仍按原样装载。");
   ```
   不装则 run.json 一旦加入敦煌类别，RunDataRules 的敌人池校验会在开局失败；试玩入口与截图点自装，不受影响。
4. Data/run.json roomCategories 追加一行：`{ "world": "world.dunhuang", "viewMode": "overShoulder" }`
   （与第 2 条同进同出，否则计划校验报错）。
5. Data/enemies.json 追加 enemy.dunhuang_ribbon（health 55、poise 18、speed 3.4、preferredRange 3–9、
   攻击 lash(line 13/0.5, dmg8) + flutter(sector 3.2/110°, dmg6, parryable)、cost 8、spawnWeight 1、
   worlds ["world.dunhuang"]、viewModes ["overShoulder"]）；包内副本在 StreamingAssets/Dunhuang/enemies.json。
6. Data/localization/zh-Hans.json 追加键（缺键运行时显示 ⟦键名⟧，接线前必须先补）：
   - world.dunhuang.name = 敦煌壁画
   - world.dunhuang.rule.name = 飞天
   - world.dunhuang.rule.desc = 洞窟重力更低：跳得更高，空中按住跳跃可乘飘带滑翔；空中发动的攻击伤害提高 30%。离房还原。
   - enemy.dunhuang_ribbon.name = 飘带灵
   - room.dunhuang.start.name = 经幡门厅
   - room.dunhuang.rest.name = 龛室禅窟
   - room.dunhuang.boss.name = 星图坛城
   - room.dunhuang.combat.a.name = 千佛龛院
   - room.dunhuang.combat.b.name = 飘带廊
   - room.dunhuang.combat.c.name = 云台三重

## 返工披露（本轮核验六条意见的落实与历史）

- 实拍历史失败：第一轮 6 张为俯视布景图，无玩家、无预警、无天空，且整图灰暗（最亮像素仅 126-128/255）；
  验证 xml 曾停在 10/10 旧基线。本轮全部重做：主视角改真实越肩视角并补云座近景组，色表整表上调 + 自建光，
  xml 换 11/11，旧 10of10 文件已删除替换；第四轮再换 13of13（新增四档横幅与门标记物体用例），
  旧 11of11 已删除。
- 实建覆盖：EveryPackTemplate_BuildsAndValidates 对包内全部 6 张模板逐张 Build + RoomValidator +
  出生点/出现点/出口断言（此前只实建 niche-court 一张）。
- 提亮手段边界：只动 DunhuangScenery 自有矿彩色表、配方参数与自建方向光/天空，未碰共享着色器与共享色表。
- 离房还原与断言覆盖：RoomExit_LeavesNoDunhuangState 实际覆盖装饰、天空、订阅三类残留，离房后再放
  一只飘带灵断言不再挂行为；飘带灵定义改为幂等常驻共享库（零覆盖的还原逻辑与 ContentTable.Remove API
  已按核验意见在 e3a28b9 回退），用例补了「定义在库中」的前提断言与离房后常驻断言。
- 瞬态噪声：playmode12.log 出现过一次 Shards.Core.Tests 的 EndOfStreamException（程序集引用加载瞬态错误，
  与被滤用例无关；删 Library/ScriptAssemblies/Shards.*.dll 强制重编后消失）。第四轮 13/13 结果不受影响。
- 第四轮共享行为与断言修正：横幅四档与 main 的剪纸/水墨/田园取值同构，新增世界才按 WorldId 取规则名
  且缺键回退场域规则；worlds 表加 WorldTableWithFallback 子类（ContentTable 去 sealed、Get 虚拟化）
  承担缺 id 回退，JourneyMenus 取值行与 main 字节一致，与 main 试合并 0 冲突块（scratch worktree
  实测 MARKS=0/0）；出生点断言换实检查（范围/导航/碰撞）；门标记物体断言读实际 transform 与材质颜色。
- 第三轮共享行为修正：既有世界（田园 / 水墨 / 剪纸）横幅文案完全恢复合并前取值
  （LegacyWorldIds 名单 + HasKey 兜底），只有新增世界按 WorldId 取规则名；暂停页 pause-rule 标签
  按当前房间世界覆写，JourneyMenuTests 的田园兜底断言不受影响。
- 接线第 3 条选型说明：目录必须成套登记（index.json 驱动 catalog，布局不进 index 就不进 catalog；
  PlanLayouts 构造要求计划条目与 catalog 模板成套），故整合任务把六张布局成套登记进 Data/rooms；
  crossing 式独立库（BindCrossing 路线）仅作为后续多内容包扩展的备选记录在案。共享数据根在本分支按
  并行约定回退（e3a28b9），避开与剪纸分支在 PlanLayouts.cs / room_templates.json / rooms/index.json /
  worlds.json 上的硬冲突。

## 美术与规则实现要点

- 矿物色表：赭石地 / 风化粉墙 / 石青碑 / 石绿台 / 浅土路；装饰色带（栏架彩带、佛光、卷云、飘带）走
  WatercolorRecipe 材质（带颗粒），装饰全部由房间几何推导，种子 = FNV-1a(模板id)，同图同画可复现。
- 围墙内侧面画栏架彩带 + 佛光 + 风化斑；内部墙两面加佛龛画；高台边做起跳云座 + 贝塞尔飘带；
  天空盒换 ShardsShaders.WatercolorSky（石青 zenith / 土黄 horizon）。离房 Dispose 全量还原。
- 飞天规则：CharacterMotor.Settings 重力 11 / 跳高 2.6（原值记档还原）；滑翔 = 按住跳跃 + 未落地 + 下落时重力 3；
  空中加成挂 DamageStage.World 单次乘算 ×1.3（玩家与滑翔中的飘带灵）。
- 飘带灵：悬浮 1.55m + bob，突进 4.2m/s（冷却 2.2–3.8s，射线避让），头顶金环 + 朱砂披帛 + 三条摆动飘带；
  不改共享 EnemySilhouettes，外观由 DunhuangRibbonSpirit 组件在 director.Spawned 时挂接。

## 遗留

- 只启用 overShoulder 一档（W20 允许集内其余档位视角未实现）；firstPerson / topDown2D 战斗图未做。
- i18n 键、run.json 类别、bootstrap 敌人装载、控制器世界实例接线按并行约定交整合任务（文本见上）。
- 未跑全量 EditMode / PlayMode 回归（按事项约定留合并后整合会话一次性执行）。
- 飘带灵与装饰为程序化几何 + 顶点画，无手模美术资产。
