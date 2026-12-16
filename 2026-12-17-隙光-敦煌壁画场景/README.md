# 敦煌壁画 · 矿彩飘带（W20）交付说明

分支 feat/auto-20261217-4b82b956（基线 45e25bf）。本世界全部标识为 dunhuang / Dunhuang，内容包自包含于
game/Assets/StreamingAssets/Dunhuang/，不触共享注册入口；共用接线见下文「整合接线文本」。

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
- PlayMode 定向（-testFilter Dunhuang -assemblyNames Shards.Tests -Graphics）：10/10 通过，
  结果存 验证/playmode-results-dunhuang-10of10.xml。用例覆盖：
  包内 ≥2 张 OTS 战斗图、六张图数据级校验、三图结构签名互异、飘带灵定义与 worlds.json 键、
  跳跃抬高与滑翔封顶下落、玩家/滑翔飘带灵空中加成与离房还原、离房无场景残留（装饰/天空/事件订阅）、
  三张战斗图实建 + RoomValidator 空、试玩入口实进房 + 8 出现点全出怪 + 收尾清空。
- 实拍：tools/unity.ps1 screenshot -Shot dunhuang.<map> -Seed 7，三张 1920×1080，
  distinctColors 2100+，uniform=False（非纯色），存 实拍/。俯角 35° 取景。
- 复跑命令：pwsh tools/unity.ps1 playmode -Assembly Shards.Tests -TestFilter Dunhuang -Graphics
  （注意：本机 artifacts/unity/playmode.log 被外部句柄锁住时，批处理会报 Remove-Item 占用；
  可改用 -logFile 指向新文件手动起 Unity，参数同上。）

## 整合接线文本（交整合任务落共享文件）

1. JourneyController.cs（约 479 行 world.ink 分支处）：
   - 字段：private DunhuangWorld _dunhuang;
   - 进入：else if (plan.WorldId == "world.dunhuang") _dunhuang = new DunhuangWorld(_boot, Room, Player);
   - Tick（约 875 行）：_dunhuang?.Tick(dt);
   - ReleaseRoom（约 908 行）：_dunhuang?.Dispose(); _dunhuang = null;
   - GrantControl 规则横幅（约 567 行）：读 world.dunhuang.rule.name / rule.desc。
2. Data/worlds.json 追加：
   {"id":"world.dunhuang","nameKey":"world.dunhuang.name","ruleNameKey":"world.dunhuang.rule.name","ruleDescKey":"world.dunhuang.rule.desc","viewModes":["overShoulder"]}
3. Data/rooms/index.json 与 Data/room_templates.json：登记 6 个 dunhuang 模板 id
   （start.gate-hall / rest.niche-hermitage / combat.niche-court / combat.ribbon-corridor / combat.cloud-terrace / boss.star-court，前缀 dunhuang.ots.）。
4. Data/enemies.json 追加 enemy.dunhuang_ribbon（health 55、poise 18、speed 3.4、preferredRange 3–9、
   攻击 lash(line 13/0.5, dmg8) + flutter(sector 3.2/110°, dmg6, parryable)、cost 8、spawnWeight 1、
   worlds ["world.dunhuang"]、viewModes ["overShoulder"]）；包内副本在 StreamingAssets/Dunhuang/enemies.json。
5. Data/run.json roomCategories：为 world.dunhuang × overShoulder 增加 combat 类别绑定（≥2 模板已满足）。
6. Data/localization/zh-Hans.json 追加键：
   - world.dunhuang.name = 敦煌壁画
   - world.dunhuang.rule.name = 飞天
   - world.dunhuang.rule.desc = 洞窟重力更低：跳得更高，空中按住跳跃可乘飘带滑翔；空中发动的攻击伤害提高 30%。离房还原。
   - enemy.dunhuang_ribbon.name = 飘带灵
   - room.dunhuang.ots.start.gate-hall.name = 经幡门厅
   - room.dunhuang.ots.rest.niche-hermitage.name = 龛室禅窟
   - room.dunhuang.ots.combat.niche-court.name = 千佛龛院
   - room.dunhuang.ots.combat.ribbon-corridor.name = 飘带廊
   - room.dunhuang.ots.combat.cloud-terrace.name = 云台三重
   - room.dunhuang.ots.boss.star-court.name = 星图坛城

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
- 共享注册入口与 i18n 未动（按并行约定交整合）；zh-Hans 键缺键时运行时会显示 ⟦键名⟧，接线前必须先补。
- 未跑全量 EditMode / PlayMode 回归（按事项约定留合并后整合会话一次性执行）。
- 飘带灵与装饰为程序化几何 + 顶点画，无手模美术资产。
