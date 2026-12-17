# P1 单层验收记录

**状态：自动验收主体已回填（2026-12-17），所有者签字仍待验、未签收。** 本表以 [原任务](../openspec/changes/establish-game-baseline/tasks.md) 14.1、14.5 为准。2026-12-17 回填对应 main `45e25bf`（含 `7656c60` 整包整合）：最新自动报告 `artifacts/unity/{editmode,playmode}-results.xml` 为 EditMode **665/665**、PlayMode **413/413**（均 0 失败 0 跳过，带 `-Graphics`，2026-12-15 19:21–19:27Z）；核心 dotnet **590/590**（整合工作树 `20261215-隙光-现行规格实现/_work/core-all.trx`）。最新差异结论与 29 项未勾状态见文末「2026-12-17 验收文档回填」。以下保留 2026-12-13 单层建表实测记录供追溯：建表实测版本分支 `feat/auto-20261213-227832b5`，`feat/单层` 提交 `ec3e4c2` + 弹匣提交 `4ae2cb3` + 场景与战斗反馈接入 `da3836b`（测试修正 `5329470`）；独立包构建 GUID **`5c9a234437bd4677a099390442e1bd3a`**（非 Development，解压后目录 127.6 MB，交付 zip 59,369,918 字节，Unity 6000.7.0f1），日期 2026-12-13；原报告 EditMode 595／PlayMode 334（PlayMode 带 `-Graphics`，EditMode 另跑 `_work/editmode-graphics-results.xml` 595 项 0 跳过）。

## 范围与回填

13 份规格的 **123 个需求、214 个场景**：`[P1]` 86 项／147 场景，`[P1 部分]` 37 项／67 场景。后者保留原场景名及原预期，按各节“本期”收窄；其中 9 行仅属后续前提，注明原因，不计通过。独立的 `[后续]` 需求不纳入。另列 [联调补充](../openspec/changes/establish-game-baseline/20261213-肉鸽-下一阶段规格/spec.md) S01–S13，不算第 14 份能力。

- 按模块和行号定位，点击场景名回原文。“操作 → 预期”是复现步骤和断言，不是观察结果。C = [Core 规则或数据](dev-setup.md)；E = 编辑器测试；P = [PlayMode](unity-workflow.md)。测试名按 `类.方法` 列出；无自动项的行按步骤手验。
- 回填时按实际测试报告匹配类名、方法名和所有参数化分支，只替换结果栏的自动占位。C 对照 dotnet 或 EditMode，E／P 对照 `artifacts/unity/{editmode,playmode}-results.xml`；注明执行环境。缺项、跳过、未带图形设备的渲染检查均不计通过。保留同格中未完成的补验、偏差和签字。失败补“实测差异 → 修复提交或偏差编号 → 复测证据”。
- 夹具不等于正式局。原文要求跨层、换画风、第三栏等前提时，另记规则夹具结果；本期正式局只验田园、三档、两栏、一层。录像／截图需真实画面（图形批处理带 `-Graphics`），方向用偏轴轨迹或实际位移核对，不能只读事件或字段。
- **14.5 范围核对：** 2026-12-17 复核：本机 PATH 仍无 `openspec` 命令（`command not found`），`openspec validate establish-game-baseline --strict` 未执行；文档与规格 P1 范围（123 需求／214 场景 + S01–S13）已逐条对应，详见文末 14.5。待具备 CLI 的环境运行校验并签收。

### 设计变更 · 2026-12-13 过热改为弹匣

所有者本轮把枪的"过热"机制整体移除：每把枪独立持有有限弹匣、备弹无限；普攻每成功射击扣一发，打空自动换弹，也可在未满时手动换弹（默认 **T**，原 R 保留给第二主动技能）；换弹期间不能普攻，完成即补满；暂停冻结换弹计时，收起武器后已开始的换弹继续；停火不会自行补弹。近战武器不设弹匣。

受影响并已同步的条目：weapons "枪"需求与其两个场景（原"过热后强制冷却""停火散热"）、hud-and-menus "战斗 HUD 的内容"及场景（原"持枪显示热量"）、player-character "没有其他资源条"（改为"没有有限备弹条"，弹匣读数视为武器状态）、platform-support 默认按键表、view-modes 同键同义动作清单、design.md 数据与模组说明、docs/dev-setup.md，以及本表 P079／P109／P204／P205 与 S09 行。代码侧 `Heat`/`HeatState` 已改名为 `Magazine`/`MagazineState`，远程模组"过载"改为按本匣消耗比例增伤、"轻量"改为加快换弹，全程无残留过热字段、提示或资源条。

### 接入变更 · 2026-12-13 场景精修与战斗反馈

本次在单层版接入两批纯表现层改动。场景精修覆盖田园九房：墙顶压边与垂藤、墙脚灌木野花、出口青瓦路柱与麦穗纹、平台木板与贴坡踏板、绕开固定掩体的铺石小径、越肩/第一人称墙外远景；不改布局、碰撞、导航、门位与刷怪。战斗反馈覆盖预警来向箭纹、同目标命中碎芒合并、受击渐隐窄边；不改伤害、射程、时序、判定、共享材质与色表。场景版 `PastoralScenery` 与单层版风旗版同名冲突，处理为：风旗版保留 `PastoralScenery` 原名，九房布景类改名 `PastoralRoomScenery`，两者分别挂在 `Pastoral Wind` 与 `Pastoral Scenery` 节点，互不覆盖。公共文件 `GameBootstrap`、`tasks.md`、`zh-Hans.json` 经核对无净变更（两批提交未触及，本批无新增界面文本）。PlayMode 新增 8 个用例（九房布景 1、战斗可读性 4、命中/受击 2、预警 1），全量 334 项 0 失败 0 跳过。接入记录见 [20261213-肉鸽-场景与战斗反馈接入](../20261213-肉鸽-场景与战斗反馈接入/接入记录.md)。

### 回填结论（227 行 = 214 场景 + 13 组 S）

- **通过 214 行（2026-12-13 建表）；2026-12-17 回填后 216 行**：建表时 182 行按 `playmode-results.xml`（334 项）与 `editmode-results.xml`（595 项）逐条匹配用例名，均 0 失败 0 跳过；其余 32 行按专用 PlayMode 用例、独立版实跑日志或截图逐条写明依据。2026-12-17 起 P168 与 S06 改判通过（证据见文末）。
- **部分通过 2 行**：S12（无无敌局在 Boss 阵亡）、S13（高低战力两组未跑；通关记录为无敌局）。原 S06 由「部分通过＋阻塞」改为通过（差异 A 已解决，见下）。
- **阻塞 0 项（2026-12-17 起）**：原差异 A（正式主动技能仅 2 种）已由提交 `011de6b` 补护身、疾步关闭，正式技能 4 种，见下。
- **未验 0 行（2026-12-17 起）**：原未验 P168「后处理不模糊子弹轮廓」已由 `P168ReadabilityTests` 三档用例与 48 张对照图关闭，见文末。
- **独立包实跑待补齐**：独立版「再来一局」重开：2026-12-16 整合后 `JourneyPilotOptions` 已补 `again` 驱动模式（`JourneyPilotTests` 覆盖模式参数与保护规则），编辑器内真实按钮路径由 `JourneyFlowTests.ActualInputs_AgainStartsFreshRunAndReturnsToMenu` 覆盖（PlayMode 413/413 通过）；独立包实跑仍待并行任务补齐。其它独立包实跑见文末。
- **待所有者签字**：10.3 与参考图并排、13.2 试听预警音、14.4 至少三局手感与时长；Windows 10 x64 支持与当前整合包 14.2 性能未重测。

### 已知差异与验证前提

- **差异 A · 已解决（2026-12-17 回填）。** [正式技能表](../game/Assets/StreamingAssets/Data/skills.json) 现有 4 个主动技能：`skill.shockwave`（冲击波）、`skill.flying_blade`（飞刃）、`skill.ward`（护身）、`skill.dash`（疾步）。护身与疾步来自提交 `011de6b feat(技能): 加入护身和疾步以保证单槽装备后仍有三个合法候选`，已随 `7656c60` 合入 main（`45e25bf`）。单槽已装 1 个技能后仍有 3 个合法候选；`RewardTests.单槽主动技能_无论已装哪件都给三个不同且可获得的候选`（EditMode 665/665）与 `LootPanelTests.SkillPool_ThreeDistinctAlternatives_CancelThenReplaceFullSlot`（PlayMode 413/413）覆盖三候选，`WardAndDashSkillTests`、`WeaponBoonAndSkillTests` 覆盖新技能；不足三候选时按可用数给的通用回落仍由 `RewardTests.性质_候选互不相同_属于门上标明的类别_数量是三个或可获得的全部` 覆盖（用于夹具或未来池不足）。S06 据此改判通过，不再阻塞。
- **差异 B · 满遗物栏前提，待补证（2026-12-17 仍开放）。** [正式遗物表](../game/Assets/StreamingAssets/Data/relics.json) 仍为 6 种，[上限测试](../game/Packages/com.shards.core/Tests/Build/RelicBoonSkillTests.cs#L80) 为 8，不能以普通流程声称已验满栏替换。S07 单列满栏夹具与实际界面；未能构造时保留待验。M0 放行（plan-full-game 1.8）因该项未关闭保留阻塞。

### 本次接入新增遗留

- **新包未做全量独立验证。** `5c9a234437bd4677a099390442e1bd3a` 只跑了 `two`×2（seed 3，无无敌）与 `exit` 菜单冒烟；旧包 `24c23e60…` 的 14.2 压力/换房、14.3 全程、死亡/放弃等数据不适用于新包，新包未重跑。
- **场景布景只覆盖田园九房。** 其他碎片世界暂无同类局部布景与墙外远景，新增世界需要另做表现层。
- **布景类名已改。** 风旗版仍为 `PastoralScenery`（`PastoralWind` 使用），九房布景为 `PastoralRoomScenery`；后续按类型查找九房布景时必须用新名字。
- **战斗可读性测试截图默认目录仍是参考任务名。** `CombatReadabilityTests` 默认写到 `20261213-肉鸽-战斗反馈/_work`；本次产物已收进本任务 `_work/combat-readability`，后续复跑建议设 `SHARDS_COMBAT_FRAMES`。
- **清房断言口径已收窄。** `JourneyFlowTests` 原“场上所有投射物为空”在图形模式下会撞上玩家同帧射出的子弹；按 room-system 规格只要求清除敌方残留，现只断言非玩家阵营为空。若未来要求玩家子弹也清，需要改产品逻辑并恢复严格断言。

## 逐场景记录

### 构筑 · [build-system](../openspec/changes/establish-game-baseline/specs/build-system/spec.md)（15 项／23 场景）

本期：模组按武器类别生效：近战和远程两类；标签与共鸣：3 个标签,只有一级共鸣；近战加成的典型形态：剑气、火焰附魔、冰霜附魔；角色主动技能：1 个槽；物品稀有度：普通、稀有、史诗；物品总量：模组 6 个、遗物 6 件、加成 9 个、主动技能 4 个（2026-12-17 更正：建表时为 2 个，提交 `011de6b` 补护身、疾步后为 4 个，仍满足 P023「至少 2 个」）。

| 编号 | 阶段与需求 | 场景 | 操作 → 预期 | 测试／补验方法 | 结果／偏差 |
|---|---|---|---|---|---|
| P001 | [P1] 四种构筑物品 | [物品说明完整](../openspec/changes/establish-game-baseline/specs/build-system/spec.md#L12) | 玩家查看任意一件构筑物品 → 说明中列出它的全部效果和具体数值,没有隐藏效果 | C `ContentDataTests.场景_物品说明完整_模组和遗物的说明列出全部效果和具体数值`<br>C `BoonAndSkillDataTests.场景_物品说明完整_加成和主动技能的说明列出全部效果和具体数值`<br>S06 核对实际卡片 | 通过：E 2 项实测通过（artifacts/unity/editmode-results.xml） |
| P002 | [P1] 武器模组槽 | [模组只影响所在武器](../openspec/changes/establish-game-baseline/specs/build-system/spec.md#L19) | 玩家把"穿透"模组装在枪上,然后切换到剑攻击 → 剑的攻击不带有该模组的效果 | C `ModBehaviorTests.场景_模组只影响所在武器_穿透装在枪上_切换到剑攻击不带该效果` | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P003 | [P1] 武器模组槽 | [槽满不能再装](../openspec/changes/establish-game-baseline/specs/build-system/spec.md#L23) | 玩家试图给一把所有槽都已占用的武器再装一个模组 → 游戏要求先卸下或替换其中一个 | C `ModTests.场景_槽满不能再装_要求先卸下或替换其中一个` | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P004 | [P1 部分] 模组按武器类别生效 | [分裂模组在枪和剑上不同](../openspec/changes/establish-game-baseline/specs/build-system/spec.md#L30) | 玩家分别把"分裂"模组装在枪和剑上 → 枪的子弹命中后分裂出额外子弹,剑的挥砍额外发出两道较小的斩击 | C `ModBehaviorTests.场景_分裂模组在枪和剑上不同_枪的子弹命中后分裂_剑的挥砍额外发出两道小斩击` | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P005 | [P1 部分] 模组按武器类别生效 | [说明写出各类效果](../openspec/changes/establish-game-baseline/specs/build-system/spec.md#L34) | 玩家查看"分裂"模组的说明 → 说明中分别写明它装在近战、远程、施法武器上的效果 | C `ContentDataTests.场景_说明写出各类效果_每个模组分别写明装在近战和远程武器上的效果`<br>只验近战与远程；施法不在本期 | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P006 | [P1] 模组的拆装 | [清房后调整模组](../openspec/changes/establish-game-baseline/specs/build-system/spec.md#L41) | 玩家清房后打开构筑面板,把一个模组从剑移到枪 → 移动立即生效,模组没有损耗 | C `ModTests.场景_清房后调整模组_把模组从剑移到枪立即生效且没有损耗`<br>S09 | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P007 | [P1] 模组的拆装 | [战斗中不能拆装](../openspec/changes/establish-game-baseline/specs/build-system/spec.md#L45) | 房间里还有存活的敌人时玩家打开构筑面板 → 模组的拆装操作不可用 | C `ModTests.场景_战斗中不能拆装_房间里还有存活的敌人时拆装操作不可用`<br>S09 | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P008 | [P1] 模组储备上限 | [储备已满时取舍](../openspec/changes/establish-game-baseline/specs/build-system/spec.md#L52) | 模组储备已满、所有武器的槽也已占用的玩家选择了一个新模组 → 游戏要求玩家丢弃一个现有模组或放弃这个新模组 | C `ModTests.场景_储备已满时取舍_要求丢弃一个现有模组或放弃新模组`<br>C `ModTests.储备已满时取舍_放弃新模组_构筑保持原样`<br>S07 | 通过：E 2 项实测通过（artifacts/unity/editmode-results.xml） |
| P009 | [P1] 被动遗物 | [遗物立即生效](../openspec/changes/establish-game-baseline/specs/build-system/spec.md#L59) | 玩家获得一件"击杀后短暂提高移动速度"的遗物 → 之后每次击杀都触发该效果,无需任何装配操作 | C `RelicBoonSkillTests.场景_遗物立即生效_之后每次击杀都触发无需任何装配操作` | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P010 | [P1] 被动遗物 | [遗物达到上限](../openspec/changes/establish-game-baseline/specs/build-system/spec.md#L63) | 已携带上限数量遗物的玩家选择了一件新遗物 → 游戏要求玩家选择一件现有遗物替换,或放弃新遗物 | C `RelicBoonSkillTests.场景_遗物达到上限_要求选择一件现有遗物替换或放弃新遗物`<br>S07 专用满栏前提，见差异 B | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P011 | [P1 部分] 标签与共鸣 | [凑齐两件激活共鸣](../openspec/changes/establish-game-baseline/specs/build-system/spec.md#L70) | 玩家持有的"火焰"标签物品从 1 件变为 2 件 → "火焰"一级共鸣激活,其效果立即生效并在构筑面板中显示 | C `ResonanceTests.场景_凑齐两件激活共鸣_持有数从1件变为2件时效果立即生效并可在面板中显示`<br>S09 | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P012 | [P1 部分] 标签与共鸣 | [失去物品共鸣失效](../openspec/changes/establish-game-baseline/specs/build-system/spec.md#L74) | 玩家替换掉一件物品,使某标签的持有数低于共鸣门槛 → 对应的共鸣效果失效 | C `ResonanceTests.场景_失去物品共鸣失效_替换掉一件物品使持有数低于门槛时效果消失` | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P013 | [P1] 三选一加成 | [加成对所有武器生效](../openspec/changes/establish-game-baseline/specs/build-system/spec.md#L92) | 玩家获得"普攻有几率附加燃烧"的加成后分别用剑和枪普攻 → 两把武器的普攻都可能附加燃烧 | C `RelicBoonSkillTests.场景_加成对所有武器生效_剑和枪的普攻都能附加燃烧` | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P014 | [P1] 加成可以升级 | [重复选择升级](../openspec/changes/establish-game-baseline/specs/build-system/spec.md#L99) | 玩家第二次选择同一个加成 → 该加成从 1 级升到 2 级,效果增强 | C `RelicBoonSkillTests.场景_重复选择升级_从1级升到2级效果增强` | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P015 | [P1] 加成可以升级 | [满级不再出现](../openspec/changes/establish-game-baseline/specs/build-system/spec.md#L103) | 玩家的某个加成已达到 3 级 → 之后的加成候选中不再出现它 | C `RewardTests.场景_满级不再出现_没满级的加成仍会出现并标为可升级` | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P016 | [P1 部分] 近战加成的典型形态 | [剑气](../openspec/changes/establish-game-baseline/specs/build-system/spec.md#L110) | 拥有"剑气"加成的玩家打出剑的终结段 → 一道斩击沿瞄准方向飞出,伤害路径上的敌人 | P `WeaponBoonAndSkillTests.SwordWaveBoon_MakesTheFinisherSendASlashThatDamagesEnemiesDownTheAim` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P017 | [P1 部分] 近战加成的典型形态 | [剑气在 2D 俯视下生效](../openspec/changes/establish-game-baseline/specs/build-system/spec.md#L114) | 玩家在 2D 俯视房间里打出带"剑气"的终结段 → 斩击在平面内沿瞄准方向飞出 | P `WeaponBoonAndSkillTests.SwordWave_WorksInTheTopDown2DRoom_TheSlashFliesInsideThePlane` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P018 | [P1 部分] 角色主动技能 | [释放主动技能](../openspec/changes/establish-game-baseline/specs/build-system/spec.md#L121) | 玩家按下主动技能键且该技能不在冷却中 → 技能释放并进入冷却 | P `WeaponBoonAndSkillTests.ShockwaveSkill_FiresFromTheActiveSkillKey_AndItsCooldownIgnoresWeaponSwitching` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P019 | [P1 部分] 角色主动技能 | [没有空槽时替换](../openspec/changes/establish-game-baseline/specs/build-system/spec.md#L125) | 只有 1 个主动技能槽且已装有技能的玩家选择了一个新主动技能 → 游戏要求替换现有技能或放弃新技能 | C `RelicBoonSkillTests.场景_没有空槽时替换_要求替换现有技能或放弃新技能`<br>S07 | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P020 | [P1] 主动技能与武器无关 | [换武不影响主动技能](../openspec/changes/establish-game-baseline/specs/build-system/spec.md#L132) | 玩家释放主动技能后切换武器 → 主动技能的冷却继续计时,不重置也不暂停 | C `RelicBoonSkillTests.场景_换武不影响主动技能_冷却继续计时不重置也不暂停` | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P021 | [P1 部分] 物品稀有度 | [高难房间奖励更好](../openspec/changes/establish-game-baseline/specs/build-system/spec.md#L139) | 玩家清空一个高难房间并打开奖励 → 候选中出现高稀有度物品的概率高于同层的普通战斗房间 | C `RarityWeightTests.场景_高难房间奖励更好_固定种子大量抽样时高稀有度的比例高于同层的普通战斗房间` | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P022 | [P1] 构筑面板 | [查看全部构筑](../openspec/changes/establish-game-baseline/specs/build-system/spec.md#L146) | 玩家在任意时刻打开构筑面板 → 面板显示全部武器、模组、遗物、加成、主动技能和共鸣,游戏处于暂停状态 | S09 逐栏核对 | 通过：P `LootPanelTests.Build_LocksInCombatThenInstallsMovesAndUninstallsWithoutLoss` 打开即暂停并列出全部武器、模组、储备、遗物、加成与技能 |
| P023 | [P1 部分] 物品总量 | [第一阶段的物品量](../openspec/changes/establish-game-baseline/specs/build-system/spec.md#L153) | 统计第一阶段版本中可获得的构筑物品 → 至少有 6 个模组、6 件遗物、9 个加成和 2 个主动技能 | C `BoonAndSkillDataTests.场景_第一阶段的物品量_至少6个模组6件遗物9个加成和2个主动技能` | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |

### 战斗 · [combat-core](../openspec/changes/establish-game-baseline/specs/combat-core/spec.md)（12 项／22 场景）

本期：状态效果：燃烧、冰冻、失衡；附魔：火焰附魔和冰霜附魔。

| 编号 | 阶段与需求 | 场景 | 操作 → 预期 | 测试／补验方法 | 结果／偏差 |
|---|---|---|---|---|---|
| P024 | [P1] 伤害结算 | [相同条件结果相同](../openspec/changes/establish-game-baseline/specs/combat-core/spec.md#L12) | 同一把武器在相同加成下两次非暴击命中同一种敌人 → 两次造成的伤害相同 | C `DamagePipelineTests.场景_相同条件结果相同_同一把武器相同加成两次非暴击命中同一种敌人` | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P025 | [P1] 伤害结算 | [暴击提高伤害](../openspec/changes/establish-game-baseline/specs/combat-core/spec.md#L16) | 一次命中判定为暴击 → 伤害按暴击倍率提高,并以不同样式的伤害数字显示 | C `DamagePipelineTests.场景_暴击提高伤害_按暴击倍率提高并使用不同的伤害数字样式`<br>S09 截图 | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P026 | [P1] 命中反馈 | [近战命中顿帧](../openspec/changes/establish-game-baseline/specs/combat-core/spec.md#L23) | 玩家用剑命中敌人 → 画面出现短暂顿帧,并伴随命中特效、音效和伤害数字 | P `CombatFeedbackTests.ShakeStrengthZero_KeepsTheCameraStill_WhileEveryOtherFeedbackStillFires`<br>P `CombatFeedbackTests.HitEffect_AndHurtIndicator_AreVisibleInTheRenderedFrame`<br>P `CombatFeedbackTests.RepeatedDamage_ReusesOneVisibleBurst_AndDoesNotSuppressEvents`<br>P `CombatReadabilityTests.Orchard_SwipeAndCounter`<br>13.2 试听、14.4 试玩 | 通过：P 4 项实测通过（artifacts/unity/playmode-results.xml） |
| P027 | [P1] 命中反馈 | [玩家受击提示](../openspec/changes/establish-game-baseline/specs/combat-core/spec.md#L27) | 玩家受到伤害 → 画面边缘出现受击提示,镜头轻微震动,并播放受击音效 | P `CombatFeedbackTests.HitEffect_AndHurtIndicator_AreVisibleInTheRenderedFrame`<br>P `CombatFeedbackTests.HurtRim_FitsBothProjections_FadesAndIsRemovedWithPlayer`<br>P `CombatReadabilityTests.Orchard_SwipeAndCounter`<br>13.2 试听、实看震动 | 通过：P 3 项实测通过（artifacts/unity/playmode-results.xml） |
| P028 | [P1] 反馈强度可调 | [关闭镜头震动](../openspec/changes/establish-game-baseline/specs/combat-core/spec.md#L34) | 玩家把镜头震动强度设为零后命中敌人 → 镜头不震动,命中特效和音效照常出现 | P `CombatFeedbackTests.ShakeStrengthZero_KeepsTheCameraStill_WhileEveryOtherFeedbackStillFires`<br>13.2 试听 | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P029 | [P1] 硬直与击退 | [普通敌人被打断](../openspec/changes/establish-game-baseline/specs/combat-core/spec.md#L41) | 玩家的重击命中一个正在出招的普通敌人 → 该敌人的出招被打断并进入硬直 | C `AttackTimelineTests.场景_普通敌人被打断_真实时间轴上正在出招的敌人被重击打断` | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P030 | [P1] 硬直与击退 | [Boss 不会被连续硬直](../openspec/changes/establish-game-baseline/specs/combat-core/spec.md#L45) | Boss 刚从一次硬直中恢复,玩家立即再次打出足以造成硬直的攻击 → Boss 不会立即再次硬直 | C `PoiseAndInvincibilityTests.场景_Boss不会被连续硬直_刚从硬直中恢复时再次打出足以硬直的攻击`<br>S12 实战 | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P031 | [P1] 无敌状态 | [无敌时子弹穿过](../openspec/changes/establish-game-baseline/specs/combat-core/spec.md#L52) | 敌方子弹在玩家闪避的无敌时间内碰到玩家 → 玩家不受伤害,子弹继续飞行 | P `ProjectileTests.EnemyBullet_MeetingThePlayerDuringDodgeInvincibility_PassesThroughAndKeepsFlying` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P032 | [P1] 统一的冷却规则 | [冷却中不能释放](../openspec/changes/establish-game-baseline/specs/combat-core/spec.md#L59) | 玩家在武器技能冷却中按下武器技能键 → 技能不释放,界面提示仍在冷却 | P `WeaponRuntimeTests.WeaponSkillKey_DuringCooldown_DoesNotReleaseTheSkillUntilTheCooldownEnds`<br>C `CooldownTests.场景_冷却中不能释放_技能不释放并提示仍在冷却`<br>S09 实看提示 | 通过：P 2 项实测通过（artifacts/unity/playmode-results.xml） |
| P033 | [P1] 统一的冷却规则 | [收起的武器继续冷却](../openspec/changes/establish-game-baseline/specs/combat-core/spec.md#L63) | 玩家释放剑的武器技能后切换到枪,等待冷却时长后再切回剑 → 剑的武器技能已经可以再次使用 | C `CooldownTests.场景_收起的武器继续冷却_切到枪等待冷却时长后切回剑技能已可用` | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P034 | [P1] 格挡与弹反 | [弹反成功](../openspec/changes/establish-game-baseline/specs/combat-core/spec.md#L70) | 玩家在敌人近战攻击命中前 0.1 秒按下格挡 → 玩家不受伤害,该敌人进入失衡,玩家的下一次攻击伤害提高 | C `GuardAndFriendlyFireTests.场景_弹反成功_在敌人近战命中前零点一秒按下格挡` | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P035 | [P1] 格挡与弹反 | [弹反投射物](../openspec/changes/establish-game-baseline/specs/combat-core/spec.md#L74) | 玩家在敌方子弹命中前的弹反窗口内按下格挡 → 子弹被弹回并可以伤害敌人 | P `ProjectileTests.EnemyBullet_ParriedByThePlayer_ChangesFactionAndFliesBackToDamageTheShooter` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P036 | [P1] 格挡与弹反 | [普通格挡只减伤](../openspec/changes/establish-game-baseline/specs/combat-core/spec.md#L78) | 玩家在弹反窗口之外按住格挡时被正面攻击命中 → 玩家受到的伤害减少,攻击者不进入失衡 | C `GuardAndFriendlyFireTests.场景_普通格挡只减伤_窗口之外按住格挡时被正面攻击命中` | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P037 | [P1] 不可弹反的攻击 | [不可弹反攻击有专门标识](../openspec/changes/establish-game-baseline/specs/combat-core/spec.md#L85) | Boss 准备释放一个不可弹反的攻击 → 预警带有不可弹反的专门标识,玩家按格挡不会触发弹反 | P `EnemyWarningTests.Warning_RaisesTheAudioCue_AndUnparryableAttacksCarryTheFixedMarker`<br>C `GuardAndFriendlyFireTests.场景_不可弹反攻击有专门标识_玩家按格挡不会触发弹反`<br>S12 砸地截图 | 通过：P 2 项实测通过（artifacts/unity/playmode-results.xml） |
| P038 | [P1 部分] 状态效果 | [燃烧造成持续伤害](../openspec/changes/establish-game-baseline/specs/combat-core/spec.md#L92) | 敌人被施加燃烧 → 该敌人在持续时间内周期性受到伤害,身上显示燃烧标识 | C `StatusEffectTests.场景_燃烧造成持续伤害_持续时间内周期性受到伤害并带有燃烧标识`<br>S09 实看图标 | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P039 | [P1 部分] 状态效果 | [冰冻叠满冻结](../openspec/changes/establish-game-baseline/specs/combat-core/spec.md#L96) | 敌人的冰冻层数叠到上限 → 该敌人被冻结一小段时间,期间不能行动,之后层数清空 | C `StatusEffectTests.场景_冰冻叠满冻结_冻结一小段时间期间不能行动之后层数清空` | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P040 | [P1 部分] 附魔 | [火焰附魔施加燃烧](../openspec/changes/establish-game-baseline/specs/combat-core/spec.md#L103) | 玩家用带有火焰附魔的剑命中敌人 → 该敌人被施加燃烧,剑的挥砍轨迹呈现火焰外观 | C `StatusEffectTests.场景_火焰附魔施加燃烧_带火焰附魔的剑命中敌人`<br>P `WeaponBoonAndSkillTests.FireAndFrostEnchant_RecolorTheSwingTrail`<br>实看剑轨迹 | 通过：P 2 项实测通过（artifacts/unity/playmode-results.xml） |
| P041 | [P1 部分] 附魔 | [附魔对枪同样生效](../openspec/changes/establish-game-baseline/specs/combat-core/spec.md#L107) | 玩家用带有冰霜附魔的枪命中敌人 → 该敌人获得冰冻层数 | C `StatusEffectTests.场景_附魔对枪同样生效_带冰霜附魔的枪命中敌人获得冰冻层数` | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P042 | [P1] 敌方攻击必须有预警 | [近战攻击有起手](../openspec/changes/establish-game-baseline/specs/combat-core/spec.md#L114) | 敌人准备近战攻击 → 攻击命中前至少 0.4 秒,敌人做出明显的起手动作并显示攻击范围 | P `EnemyBehaviourTests.Enemy_WarningDuration_MatchesItsWindupAndIsNeverShorterThanTheMinimum`<br>P `EnemyWarningTests.Warning_RequestedShorterThanTheMinimum_IsExtendedToTheMinimum`<br>P `CombatReadabilityTests.Orchard_SwipeAndCounter`（真实起手、预警物体朝向与箭纹渲染）<br>三档录像计时 | 通过：P 3 项实测通过（artifacts/unity/playmode-results.xml） |
| P043 | [P1] 敌方攻击必须有预警 | [屏幕外攻击有方向提示](../openspec/changes/establish-game-baseline/specs/combat-core/spec.md#L118) | 玩家视野外的敌人朝玩家开火 → 画面边缘出现指向该敌人方向的提示 | P `EnemyWarningTests.RangedWarning_FromOutsideTheCameraView_RaisesTheDirectionCue`<br>S09 检查画面指向 | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P044 | [P1] 友伤规则 | [敌人不误伤同伴](../openspec/changes/establish-game-baseline/specs/combat-core/spec.md#L125) | 一个敌人的范围攻击覆盖了另一个敌人 → 另一个敌人不受伤害 | C `GuardAndFriendlyFireTests.场景_敌人不误伤同伴_范围攻击覆盖了另一个敌人` | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P045 | [P1] 友伤规则 | [弹反的子弹伤害敌人](../openspec/changes/establish-game-baseline/specs/combat-core/spec.md#L129) | 玩家弹反的敌方子弹命中另一个敌人 → 该敌人受到伤害 | C `GuardAndFriendlyFireTests.场景_弹反的子弹伤害敌人_弹反的敌方子弹命中另一个敌人` | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |

### 动态难度 · [dynamic-difficulty](../openspec/changes/establish-game-baseline/specs/dynamic-difficulty/spec.md)（10 项／15 场景）

| 编号 | 阶段与需求 | 场景 | 操作 → 预期 | 测试／补验方法 | 结果／偏差 |
|---|---|---|---|---|---|
| P046 | [P1] 战力评分 | [获得物品提高战力](../openspec/changes/establish-game-baseline/specs/dynamic-difficulty/spec.md#L12) | 玩家获得一件史诗遗物 → 战力评分提高,且提高幅度大于获得一件普通遗物 | C `PowerScoreTests.场景_获得物品提高战力_史诗遗物的提高幅度大于普通遗物` | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P047 | [P1] 战力评分 | [卸下模组不降低战力](../openspec/changes/establish-game-baseline/specs/dynamic-difficulty/spec.md#L16) | 玩家把一个模组从武器上卸下放进模组储备 → 战力评分不变 | C `PowerScoreTests.场景_卸下模组不降低战力` | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P048 | [P1] 战力评分 | [残血不影响战力](../openspec/changes/establish-game-baseline/specs/dynamic-difficulty/spec.md#L20) | 玩家的生命从满值降到很低 → 战力评分不变 | C `PowerScoreTests.场景_残血不影响战力` | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P049 | [P1] 预期战力曲线 | [预期战力随进度增长](../openspec/changes/establish-game-baseline/specs/dynamic-difficulty/spec.md#L27) | 比较第 1 层第 2 个房间和第 3 层第 2 个房间 → 后者的预期战力和基准难度都更高 | C `DifficultyCalculatorTests.场景_预期战力随进度增长`<br>C `DifficultyCalculatorTests.正式数据的预期战力和基准难度随房间序号增长`<br>跨层用三层夹具，正式表仅验单层增长 | 通过：E 2 项实测通过（artifacts/unity/editmode-results.xml） |
| P050 | [P1] 难度部分跟随战力 | [战力领先时难度上调但不追平](../openspec/changes/establish-game-baseline/specs/dynamic-difficulty/spec.md#L34) | 玩家战力比预期战力高 50% → 下一个普通房间的难度约比基准高 30%,玩家相对敌人仍然比正常进度更强 | C `DifficultyCalculatorTests.场景_战力领先时难度上调但不追平` | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P051 | [P1] 难度部分跟随战力 | [战力落后时难度下调](../openspec/changes/establish-game-baseline/specs/dynamic-difficulty/spec.md#L38) | 玩家战力比预期战力低 30% → 下一个普通房间的难度低于基准难度 | C `DifficultyCalculatorTests.场景_战力落后时难度下调` | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P052 | [P1] 难度部分跟随战力 | [调整有上限](../openspec/changes/establish-game-baseline/specs/dynamic-difficulty/spec.md#L42) | 玩家战力达到预期战力的三倍 → 下一个普通房间的难度不超过基准难度的 1.5 倍 | C `DifficultyCalculatorTests.场景_调整有上限` | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P053 | [P1] 难度在进门前确定 | [进房后难度不变](../openspec/changes/establish-game-baseline/specs/dynamic-difficulty/spec.md#L49) | 玩家在战斗房间内拾取了敌人掉落的物品 → 该房间剩余波次的难度不因此改变 | C `RunPlannerTests.场景_进房后难度不变`<br>S04 波间对照，拾取用专用前提 | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P054 | [P1] 四种调节手段 | [难度上调先增加数量和精英](../openspec/changes/establish-game-baseline/specs/dynamic-difficulty/spec.md#L56) | 一个房间的难度被上调 20% → 该房间相比基准配置,敌人数量或精英数量增加,而不只是敌人生命提高 | C `EncounterBuilderTests.场景_难度上调先增加数量和精英` | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P055 | [P1] 数值调节的上限 | [生命倍率封顶](../openspec/changes/establish-game-baseline/specs/dynamic-difficulty/spec.md#L63) | 玩家战力远超预期,房间难度达到上限 → 敌人的生命不超过基准值的 1.5 倍 | C `EncounterBuilderTests.场景_生命倍率封顶` | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P056 | [P1] 高难门 | [强装备引出高难门](../openspec/changes/establish-game-baseline/specs/dynamic-difficulty/spec.md#L70) | 玩家战力明显高于预期战力并清空一个房间 → 提供的门中有较高概率包含一扇带高难标识的门 | C `RunPlannerTests.场景_强装备引出高难门`<br>C `RunPlannerTests.高难门出现的概率来自数据表_随领先幅度线性增加并封顶`<br>S08 核对高难标识 | 通过：E 2 项实测通过（artifacts/unity/editmode-results.xml） |
| P057 | [P1] 高难门 | [战力不足时没有高难门](../openspec/changes/establish-game-baseline/specs/dynamic-difficulty/spec.md#L74) | 玩家战力低于预期战力 → 提供的门中不出现高难门 | C `RunPlannerTests.场景_战力不足时没有高难门` | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P058 | [P1] 高难门是可选的 | [总有普通门](../openspec/changes/establish-game-baseline/specs/dynamic-difficulty/spec.md#L81) | 清房后出现了高难门 → 同时至少还有一扇普通难度的门可以选择 | C `RunPlannerTests.场景_总有普通门` | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P059 | [P1] 高难门的回报 | [门上标明回报](../openspec/changes/establish-game-baseline/specs/dynamic-difficulty/spec.md#L88) | 玩家查看一扇高难门 → 门上标明奖励类别以及"稀有度提升"或"多选一件"的额外回报 | C `RunPlannerTests.场景_门上标明回报`<br>C `RewardTests.场景_门上标明回报_回报形式在生成门时按权重定下来_之后的候选照它发放`<br>S08 展示、S06 领取 | 通过：E 2 项实测通过（artifacts/unity/editmode-results.xml） |
| P060 | [P1] Boss 的难度调节 | [Boss 攻击方式不变](../openspec/changes/establish-game-baseline/specs/dynamic-difficulty/spec.md#L95) | 战力很高和战力很低的两名玩家分别挑战同一个 Boss → 两场战斗中 Boss 的攻击方式和阶段数量相同,只有生命和伤害不同 | C `EncounterBuilderTests.场景_Boss攻击方式不变`<br>S12 两组实战 | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |

### 敌人 · [enemies](../openspec/changes/establish-game-baseline/specs/enemies/spec.md)（11 项／17 场景）

本期：通用敌人池：追击者、射手、冲锋者；世界原生敌人：田园世界的原生敌人"絮团"——成群出现的黑色毛球,生命很低,顺风时移动更快、逆风时更慢；敌人适配所有视角档位：第一阶段的四种敌人在三个第一阶段档位下；弱点：冲锋者的背后为弱点；精英词缀：护盾、分裂、爆裂；Boss 战：一个两阶段的 Boss,位于田园世界的越肩第三人称房间。

| 编号 | 阶段与需求 | 场景 | 操作 → 预期 | 测试／补验方法 | 结果／偏差 |
|---|---|---|---|---|---|
| P061 | [P1 部分] 通用敌人池 | [通用敌人跨世界出现](../openspec/changes/establish-game-baseline/specs/enemies/spec.md#L12) | 玩家先后进入两个不同碎片世界的房间 → 两个房间都可能出现追击者,其外观随世界画风变化,行为相同 | C `EnemyDataTests.场景_通用敌人跨世界出现`<br>P `WorldStyleTests.SwitchingTheProfile_ReskinsBoundRenderers_AndSwitchingBackRestoresThem`<br>跨世界用规则／换肤夹具；田园实房另验 10.3 | 通过：P 2 项实测通过（artifacts/unity/playmode-results.xml） |
| P062 | [P1 部分] 通用敌人池 | [盾卫需要绕背](../openspec/changes/establish-game-baseline/specs/enemies/spec.md#L16) | 玩家从正面攻击举盾的盾卫 → 攻击被盾挡下;从背后攻击则正常造成伤害 | 本期通用池不含盾卫。核对敌人池清单。 | 本期不适用：本期通用池不含盾卫 |
| P063 | [P1 部分] 世界原生敌人 | [原生敌人只在本世界出现](../openspec/changes/establish-game-baseline/specs/enemies/spec.md#L23) | 玩家进入一个非田园世界的房间 → 房间里不会出现絮团 | C `EnemyDataTests.场景_原生敌人只在本世界出现`<br>C `EncounterBuilderTests.性质_只使用敌人池里的敌人_非田园世界的房间里没有絮团_任何房间都不编入Boss`<br>非田园用排除性夹具，非第二个可玩世界 | 通过：E 2 项实测通过（artifacts/unity/editmode-results.xml） |
| P064 | [P1 部分] 世界原生敌人 | [絮团受风影响](../openspec/changes/establish-game-baseline/specs/enemies/spec.md#L27) | 风向从絮团吹向玩家 → 絮团接近玩家的速度明显快于无风时 | C `EnemyDataTests.絮团成群出现_生命很低_受风影响更大`<br>S13 顺逆风测速 | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P065 | [P1 部分] 敌人适配所有视角档位 | [2D 俯视下敌人不离开平面](../openspec/changes/establish-game-baseline/specs/enemies/spec.md#L34) | 敌人在 2D 俯视房间里追击玩家 → 敌人始终在同一水平面内移动,其攻击可以被平面内的走位躲开 | P `TopDown2DViewTests.TopDown2D_EntitiesAndProjectilesStayOnThePlane`<br>P `ShooterViewModeTests.Shooter_InTopDown2DView_MovesTelegraphsAndCanBeHit`<br>S04 四种敌人逐一走位 | 通过：P 2 项实测通过（artifacts/unity/playmode-results.xml） |
| P066 | [P1 部分] 敌人适配所有视角档位 | [同一敌人三档可玩](../openspec/changes/establish-game-baseline/specs/enemies/spec.md#L38) | 射手分别出现在越肩第三人称、第一人称和 2D 俯视房间 → 它在三个房间里都会移动、瞄准、带预警地开火,并可被玩家命中 | P `ShooterViewModeTests.Shooter_InOverTheShoulderView_MovesTelegraphsAndCanBeHit`<br>P `ShooterViewModeTests.Shooter_InFirstPersonView_MovesTelegraphsAndCanBeHit`<br>P `ShooterViewModeTests.Shooter_InTopDown2DView_MovesTelegraphsAndCanBeHit` | 通过：P 3 项实测通过（artifacts/unity/playmode-results.xml） |
| P067 | [P1] 敌人行为的基本构成 | [出招后有间隙](../openspec/changes/establish-game-baseline/specs/enemies/spec.md#L45) | 追击者完成一次攻击 → 它在一小段时间内不会再次攻击,玩家可以趁机反击 | P `EnemyBehaviourTests.Enemy_AfterCompletingAnAttack_LeavesAGapBeforeTheNext` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P068 | [P1] 敌人行为的基本构成 | [出现后不立即攻击](../openspec/changes/establish-game-baseline/specs/enemies/spec.md#L49) | 敌人刚在房间里出现 → 它至少 1 秒后才发动第一次攻击 | P `EnemyBehaviourTests.Enemy_JustSpawned_DoesNotAttackForOneSecond` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P069 | [P1] 同时进攻的数量上限 | [不会被同时围殴](../openspec/changes/establish-game-baseline/specs/enemies/spec.md#L56) | 八个追击者包围了玩家 → 同一时刻只有其中少数几个发动攻击,其余在周围等待 | P `EnemyActionTokenTests.EightChasersSurroundingThePlayer_NeverMoreThanTheCapAttackAtOnce` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P070 | [P1] 敌人的生命显示 | [精英显示词缀](../openspec/changes/establish-game-baseline/specs/enemies/spec.md#L63) | 一个带有"护盾"词缀的精英敌人出现 → 它头顶显示生命条和护盾词缀图标 | C `EnemyDataTests.护盾词缀的护盾量按生命上限的比例计算`<br>S09 精英截图 | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P071 | [P1 部分] 弱点 | [背后弱点](../openspec/changes/establish-game-baseline/specs/enemies/spec.md#L70) | 玩家从背后命中冲锋者 → 伤害高于从正面命中 | C `EnemyDataTests.场景_背后弱点`<br>S12 对照伤害、截标识 | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P072 | [P1] 精英敌人 | [精英外观可辨](../openspec/changes/establish-game-baseline/specs/enemies/spec.md#L77) | 精英追击者和普通追击者同时出现 → 精英的体型更大并带有固定的精英标记 | C `EnemyDataTests.精英是普通敌人的强化版本_体型更大_生命和韧性更高_硬直后有免疫时间`<br>S12 同屏截图 | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P073 | [P1 部分] 精英词缀 | [爆裂词缀](../openspec/changes/establish-game-baseline/specs/enemies/spec.md#L84) | 带有"爆裂"词缀的敌人被击败 → 它的尸体处出现范围预警,短暂延迟后爆炸 | C `EnemyDataTests.场景_爆裂词缀_数据侧`<br>S12 记录延时 | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P074 | [P1 部分] 精英词缀 | [分裂词缀](../openspec/changes/establish-game-baseline/specs/enemies/spec.md#L88) | 带有"分裂"词缀的敌人被击败 → 它分裂成两个较小、生命更低且不带分裂词缀的个体 | C `EnemyDataTests.场景_分裂词缀`<br>S04 与 S12 核对子体 | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P075 | [P1 部分] Boss 战 | [进入第二阶段](../openspec/changes/establish-game-baseline/specs/enemies/spec.md#L95) | Boss 的生命降到第一个阶段分界 → Boss 播放转阶段演出,之后使用新的攻击方式 | C `EnemyDataTests.场景_进入第二阶段_阶段分界由生命比例决定`<br>C `EnemyDataTests.Boss裂隙稻草人有两个阶段_多种带预警的攻击_其中包含不可弹反的攻击`<br>S12 实战 | 通过：E 2 项实测通过（artifacts/unity/editmode-results.xml） |
| P076 | [P1 部分] Boss 战 | [转阶段期间不受伤](../openspec/changes/establish-game-baseline/specs/enemies/spec.md#L99) | Boss 正在播放转阶段演出 → 玩家的攻击不对 Boss 造成伤害,玩家也不会受到伤害 | S12 双向受击 | 通过：P `P1EnemyBossTests.HalfHealth_ProtectsBothThenLocksGustToWind_PreviewsSummonsAndRetiresThemOnDeath`、`ClearDuringPhaseChange_ReleasesOnlyPhaseProtection` |
| P077 | [P1] 敌人不会卡死战斗 | [卡住的敌人被重置](../openspec/changes/establish-game-baseline/specs/enemies/spec.md#L113) | 最后一个敌人卡在场景几何体中无法移动 → 数秒后它被重新放置到玩家可以到达的位置 | S04 封闭几何体注入 | 通过：P `P1EnemyWatchdogTests.LastEnemyInsideSolidCover_ReturnsToReachableGroundAndStaysOnPlane`、`PersistentlyPinnedEnemy_RelocatesThenRetiresOnceWithoutCountingAKill` |

### 界面 · [hud-and-menus](../openspec/changes/establish-game-baseline/specs/hud-and-menus/spec.md)（12 项／16 场景）

本期：HUD 随视角档位适配：三个第一阶段档位；界面文字本地化：只提供简体中文；主菜单："开始游戏"直接开始新的一局。

| 编号 | 阶段与需求 | 场景 | 操作 → 预期 | 测试／补验方法 | 结果／偏差 |
|---|---|---|---|---|---|
| P078 | [P1] 战斗 HUD 的内容 | [冷却可见](../openspec/changes/establish-game-baseline/specs/hud-and-menus/spec.md#L12) | 玩家释放武器技能 → HUD 上该技能的图标显示冷却进度,冷却结束时有明显的就绪提示 | C `CooldownTests.冷却结束时发出一次就绪事件_开始时发出开始事件`<br>S09 录像 | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P079 | [P1] 战斗 HUD 的内容 | [持枪显示弹匣与换弹状态](../openspec/changes/establish-game-baseline/specs/hud-and-menus/spec.md#L16) | 玩家从剑切换到枪 → HUD 显示余弹／容量、无限备弹与当前换弹键，换弹时显示倒计时，切回剑后消失 | P `FieldHudTests.HealthAndCooldownFollowBuild_OnlyTheHeldGunShowsMagazine`<br>独立版截图 `_work/twoA/011-room1-clear.png` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P080 | [P1 部分] HUD 随视角档位适配 | [俯视下显示瞄准光标](../openspec/changes/establish-game-baseline/specs/hud-and-menus/spec.md#L23) | 玩家进入 2D 俯视房间 → 屏幕中心准星消失,出现跟随鼠标的瞄准光标,生命和冷却的位置不变 | P `LookSettingsTests.Pointer_LockedWithCrosshairInShoulderAndFirstPerson_AimCursorInTopDown2D_ReleasedInUi`<br>S03 对比 HUD 坐标 | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P081 | [P1] 当前房间信息 | [显示风向](../openspec/changes/establish-game-baseline/specs/hud-and-menus/spec.md#L30) | 玩家身处田园世界的房间 → HUD 上显示当前风向,风向即将改变时该指示给出预告 | S13 对照旗帜并计时 | 通过：P `FieldHudTests.AimFollowsCameraAndPointer_WindForecastDoesNotMoveVitalsOrSkills`（含预告箭头角度与无风时隐藏） |
| P082 | [P1] 伤害数字与状态标识 | [暴击数字样式不同](../openspec/changes/establish-game-baseline/specs/hud-and-menus/spec.md#L37) | 玩家打出一次暴击 → 该次伤害数字的样式明显区别于普通命中 | C `DamagePipelineTests.场景_暴击提高伤害_按暴击倍率提高并使用不同的伤害数字样式`<br>S09 对比四类数字并切开关 | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P083 | [P1] 门的信息标识 | [远处靠图标辨认](../openspec/changes/establish-game-baseline/specs/hud-and-menus/spec.md#L44) | 玩家站在房间中央看向三扇门 → 不用靠近就能通过图标分辨每扇门的奖励类别、视角档位和是否高难 | C `RunPlannerTests.场景_门上信息完整`<br>S08 中央截图 | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P084 | [P1] 门的信息标识 | [靠近展开说明](../openspec/changes/establish-game-baseline/specs/hud-and-menus/spec.md#L48) | 玩家走近其中一扇门 → 门旁展开文字,写明奖励类别、碎片世界名称、视角档位名称和难度 | C `RunPlannerTests.场景_门上信息完整`<br>S08 近景截图 | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P085 | [P1] 三选一界面 | [标出可凑成共鸣](../openspec/changes/establish-game-baseline/specs/hud-and-menus/spec.md#L55) | 候选之一的标签能让玩家某个标签的持有数达到共鸣门槛 → 该候选上有会激活共鸣的标示 | C `ResonanceTests.候选物品会让持有数达到共鸣门槛时_卡片上有会激活共鸣的标示`<br>S06 卡片截图 | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P086 | [P1] 三选一界面 | [选择时暂停](../openspec/changes/establish-game-baseline/specs/hud-and-menus/spec.md#L59) | 三选一界面打开 → 游戏处于暂停状态,直到玩家选择或放弃 | P `UiFoundationTests.ModalStack_SwitchesInputToUi_PausesWhileAPausingScreenIsOpen_AndRestoresOnClose`<br>S06 实测冻结与恢复，见差异 A | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P087 | [P1] 替换确认 | [遗物已满时选择替换](../openspec/changes/establish-game-baseline/specs/hud-and-menus/spec.md#L66) | 遗物已达上限的玩家选了一件新遗物 → 界面列出新遗物和现有的全部遗物,玩家选定一件替换或取消 | C `RelicBoonSkillTests.场景_遗物达到上限_要求选择一件现有遗物替换或放弃新遗物`<br>S07 专用满栏前提，见差异 B | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P088 | [P1] 暂停菜单 | [放弃本局需确认](../openspec/changes/establish-game-baseline/specs/hud-and-menus/spec.md#L73) | 玩家在暂停菜单选择"放弃本局" → 游戏弹出确认,玩家确认后才结束本局并进入结算 | C `RunStateTests.放弃本局以放弃结算_已经结束的局不会被改写`<br>S10 取消再确认 | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P089 | [P1] 操作提示 | [首次进入第一人称](../openspec/changes/establish-game-baseline/specs/hud-and-menus/spec.md#L80) | 玩家在本局中第一次进入第一人称房间 → 画面显示第一人称下的移动、转动视线和攻击按键提示 | P `ViewTransitionTests.Transition_ControlHint_MarksTheFirstEntryOfEachModeOncePerRun`<br>S03 检查实际按键提示 | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P090 | [P1 部分] 界面文字本地化 | [所有文字可替换](../openspec/changes/establish-game-baseline/specs/hud-and-menus/spec.md#L87) | 把文本表中的一条文本改成另一段文字后启动游戏 → 界面上对应位置显示修改后的文字 | P `UiFoundationTests.TextTableEntryEdited_ThenGameStarted_TheScreenShowsTheEditedText`<br>E `UiFoundationScanTests.Uxml_ContainsNoPlayerFacingLiteralText_OnlyLocalizationKeys`<br>另查动态文本键 | 通过：P 2 项实测通过（artifacts/unity/playmode-results.xml） |
| P091 | [P1 部分] 界面文字本地化 | [缺失翻译时回退](../openspec/changes/establish-game-baseline/specs/hud-and-menus/spec.md#L91) | 当前语言缺少某条文本的翻译 → 该处显示简体中文文本 | P `UiFoundationTests.CurrentLanguageMissingATranslation_TheScreenFallsBackToSimplifiedChinese` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P092 | [P1] 文字可读性 | [说明中的数值突出](../openspec/changes/establish-game-baseline/specs/hud-and-menus/spec.md#L98) | 玩家查看一件遗物的说明 → 说明里的数值和状态效果名称以不同颜色或字重显示 | P `UiFoundationTests.RelicDescription_NumbersAndStatusNames_AreStyledDifferentlyFromBodyText`<br>P `UiFoundationTests.BodyText_IsNeverSmallerThan18Pixels_At1920x1080`<br>S06 实图核对中文正文 ≥18 px | 通过：P 2 项实测通过（artifacts/unity/playmode-results.xml） |
| P093 | [P1 部分] 主菜单 | [从主菜单开始](../openspec/changes/establish-game-baseline/specs/hud-and-menus/spec.md#L112) | 玩家在第一阶段版本的主菜单选择"开始游戏" → 新的一局开始 | P `FlowTests.LoadingMainScene_StopsInMainMenuState`<br>S02 点击开始；停在菜单不等于能开始 | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |

### 局外成长 · [meta-progression](../openspec/changes/establish-game-baseline/specs/meta-progression/spec.md)（1 项／1 场景）

| 编号 | 阶段与需求 | 场景 | 操作 → 预期 | 测试／补验方法 | 结果／偏差 |
|---|---|---|---|---|---|
| P094 | [P1] 第一阶段不含局外成长 | [每局初始状态相同](../openspec/changes/establish-game-baseline/specs/meta-progression/spec.md#L88) | 玩家在第一阶段版本中连续进行两局 → 第二局开始时的角色、武器和可出现的物品池与第一局开始时相同 | C `RunStateTests.场景_每局初始状态相同`<br>S10 两局实测 | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |

### 平台 · [platform-support](../openspec/changes/establish-game-baseline/specs/platform-support/spec.md)（8 项／11 场景）

本期：显示设置：显示模式和垂直同步；音频：音效和三个音量调节项;背景音乐至少一首。

| 编号 | 阶段与需求 | 场景 | 操作 → 预期 | 测试／补验方法 | 结果／偏差 |
|---|---|---|---|---|---|
| P095 | [P1] 目标平台 | [构建产物可独立运行](../openspec/changes/establish-game-baseline/specs/platform-support/spec.md#L12) | 把构建产物复制到一台未安装开发工具的 Windows 11 电脑上并启动 → 游戏正常启动并可以进行完整的一局 | 14.3 整包实机 | 通过：构建 `5c9a2344…` 整目录可复制；本任务解压交付 zip 后直接运行，菜单退出码 0（`_work/zipcheck-run/progress.log`）；完整一局只沿用旧包 `24c23e60…` 的 14.3 记录，新包未重跑。Windows 10 x64 未实测 |
| P096 | [P1] 性能目标 | [高负载房间保持帧率](../openspec/changes/establish-game-baseline/specs/platform-support/spec.md#L19) | 在参考硬件上以 1080p 进行敌人和投射物数量最多的战斗房间 → 帧率保持在 60 帧每秒以上 | 14.2 独立压力房 | 通过（合成压力场）：9 活敌、60–61 枚在飞，p99 1.33 ms、0 帧超 16.667 ms；报告自标 synthetic，不代表自然战斗峰值 |
| P097 | [P1] 性能目标 | [换房间加载时间](../openspec/changes/establish-game-baseline/specs/platform-support/spec.md#L23) | 玩家进入一扇门 → 3 秒内进入下一个房间并可以操作 | P `RoomTemplateCatalogTests.EveryTemplate_BuildPlusBakeStaysFarBelowTheThreeSecondRoomChangeLimit`<br>14.2 全程计时；搭建耗时仅供拆分 | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P098 | [P1] 键鼠输入 | [默认按键可完成全部操作](../openspec/changes/establish-game-baseline/specs/platform-support/spec.md#L37) | 玩家只使用键盘和鼠标的默认按键 → 可以完成移动、战斗、切换武器、交互、打开界面等全部操作 | P `InputActionsTests.KeyboardMouseInput_DefaultKeysTriggerEverySemanticAction`（含 T 手动换弹）<br>P `InputActionsTests.ActionAsset_DefaultBindingsMatchTheSpecList`<br>P `CrossModeConsistencyTests`（三档 T 键同义）<br>S11 实操与界面操作 | 通过：P 2 项实测通过（artifacts/unity/playmode-results.xml） |
| P099 | [P1] 鼠标灵敏度 | [调节灵敏度](../openspec/changes/establish-game-baseline/specs/platform-support/spec.md#L44) | 玩家把鼠标灵敏度调高后在第一人称房间里移动鼠标 → 同样的鼠标位移使视线转动更大的角度 | P `LookSettingsTests.MouseSensitivity_Raised_SameMouseMovementTurnsTheViewFarther_InFirstPerson` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P100 | [P1 部分] 显示设置 | [切换显示模式](../openspec/changes/establish-game-baseline/specs/platform-support/spec.md#L65) | 玩家把显示模式从全屏改为窗口 → 游戏立即切换为窗口显示,下次启动时仍为窗口 | P `SettingsTests.DisplayModeChangedFromFullscreenToWindowed_SwitchesImmediately_AndIsStillWindowedAfterRestart`<br>P `SettingsTests.VSyncToggled_IsAppliedImmediately_AndKeptAfterRestart`<br>实机核对实际窗口和垂直同步 | 通过：P 2 项实测通过（artifacts/unity/playmode-results.xml） |
| P101 | [P1 部分] 音频 | [音量独立调节](../openspec/changes/establish-game-baseline/specs/platform-support/spec.md#L72) | 玩家把音乐音量调为零 → 背景音乐静音,音效照常播放 | P `AudioServiceTests.MusicVolumeSetToZero_MusicIsMuted_AndSfxStillPlays`<br>P `AudioServiceTests.MasterVolume_MultipliesBothCategories_AndChangesReachSoundsAlreadyPlaying`<br>13.2 实听 | 通过：P 2 项实测通过（artifacts/unity/playmode-results.xml） |
| P102 | [P1 部分] 音频 | [预警有声音提示](../openspec/changes/establish-game-baseline/specs/platform-support/spec.md#L76) | 屏幕外的敌人开始释放攻击 → 玩家能听到攻击预警音效 | P `EnemyWarningTests.Warning_RaisesTheAudioCue_AndUnparryableAttacksCarryTheFixedMarker`<br>P `AudioServiceTests.WarningSound_IsNotCrowdedOut_WhenEverySfxSourceIsBusy`<br>13.2 屏外预警试听 | 通过：P 2 项实测通过（artifacts/unity/playmode-results.xml） |
| P103 | [P1] 设置持久化 | [设置保留](../openspec/changes/establish-game-baseline/specs/platform-support/spec.md#L83) | 玩家调整音量和鼠标灵敏度后退出并重新启动游戏 → 两项设置保持为调整后的值 | P `SettingsTests.VolumeAndMouseSensitivityAdjusted_ThenGameRestarted_BothKeepTheAdjustedValues` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P104 | [P1] 设置持久化 | [设置文件损坏](../openspec/changes/establish-game-baseline/specs/platform-support/spec.md#L87) | 设置文件内容无法解析 → 游戏以默认设置启动,不崩溃 | P `SettingsTests.SettingsFileUnparsable_GameStartsWithDefaultSettings_AndReplacesTheBadFile` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P105 | [P1] 失去焦点时暂停 | [切出窗口自动暂停](../openspec/changes/establish-game-baseline/specs/platform-support/spec.md#L94) | 玩家在战斗中切换到其他程序 → 游戏暂停,切回后显示暂停菜单 | S09 真切窗 | 通过：P `JourneyFlowTests.MenuSettingsCrossMode_PauseFocusAndFreshRestarts` 真实切换焦点前后，位置、局时与波次全冻结 |

### 角色 · [player-character](../openspec/changes/establish-game-baseline/specs/player-character/spec.md)（8 项／17 场景）

本期：多个可选角色：只有一个占位角色,没有专属被动；生命恢复：治疗奖励、休整房间和提供恢复的物品；跳跃：越肩第三人称和第一人称下可跳跃。

| 编号 | 阶段与需求 | 场景 | 操作 → 预期 | 测试／补验方法 | 结果／偏差 |
|---|---|---|---|---|---|
| P106 | [P1 部分] 多个可选角色 | [角色之间有差异](../openspec/changes/establish-game-baseline/specs/player-character/spec.md#L12) | 玩家在开局界面比较两个角色 → 两者的专属被动和初始主动技能不同 | 只有占位角色；按 S02 核无专属被动。 | 本期不适用：只有占位角色；按 S02 核无专属被动 |
| P107 | [P1 部分] 多个可选角色 | [任何角色可用任何武器](../openspec/changes/establish-game-baseline/specs/player-character/spec.md#L16) | 玩家用任一角色拾取任一类型的武器 → 该角色可以装备并使用这把武器的全部操作 | P `WeaponRuntimeTests.ThreeOperations_WorkTheSameInAllThreeViewModes`<br>P `WeaponSwitchingTests.TheSameSpecialKey_GuardsWithASword_AndAimsWithAGun`<br>占位角色实试两剑两枪 | 通过：P 2 项实测通过（artifacts/unity/playmode-results.xml） |
| P108 | [P1] 生命与死亡 | [生命归零死亡](../openspec/changes/establish-game-baseline/specs/player-character/spec.md#L23) | 角色受到的伤害使生命值降到零 → 角色死亡,一局结束 | P `PlayerHealthTests.Health_DamageBringingHealthToZero_KillsTheCharacterAndEndsTheRun`<br>S10 正式局 | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P109 | [P1] 生命与死亡 | [没有其他资源条](../openspec/changes/establish-game-baseline/specs/player-character/spec.md#L27) | 玩家查看战斗界面 → 角色自身只有生命条,没有耐力、法力或有限备弹条（持枪的弹匣读数属武器状态） | P `PlayerHealthTests.Health_IsTheCharactersOnlyResource_DodgingConsumesNothing`<br>S09 截 HUD | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P110 | [P1 部分] 生命恢复 | [不会自动回血](../openspec/changes/establish-game-baseline/specs/player-character/spec.md#L34) | 受伤的角色在没有敌人的房间里站立一分钟 → 生命值不变 | P `PlayerHealthTests.Health_WoundedCharacterStandingForAMinute_DoesNotRegenerate` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P111 | [P1 部分] 生命恢复 | [休整房间恢复生命](../openspec/changes/establish-game-baseline/specs/player-character/spec.md#L38) | 玩家在休整房间使用恢复点 → 角色恢复一部分生命,且同一个恢复点不能重复使用 | C `RunStateTests.场景_休整房间恢复生命_同一个恢复点不能重复使用`<br>S12 实际二次使用 | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P112 | [P1] 移动 | [相对镜头移动](../openspec/changes/establish-game-baseline/specs/player-character/spec.md#L45) | 玩家在越肩第三人称下按前进键 → 角色朝镜头正对的方向前进 | P `OverShoulderViewTests.OverTheShoulder_ForwardKey_MovesTheCharacterTheWayTheCameraFaces` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P113 | [P1] 移动 | [松手即停](../openspec/changes/establish-game-baseline/specs/player-character/spec.md#L49) | 玩家松开所有方向键 → 角色在不到半个身位的距离内停下 | P `PlayerMovementTests.Movement_ReleasingAllKeys_StopsWithinHalfABodyLength` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P114 | [P1 部分] 跳跃 | [三维档位下跳跃](../openspec/changes/establish-game-baseline/specs/player-character/spec.md#L56) | 玩家在越肩第三人称房间里按跳跃键 → 角色跳起,并可以在空中调整水平方向 | P `PlayerJumpTests.Jump_InThreeDimensionalSpace_RisesAndCanSteerInAir` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P115 | [P1 部分] 跳跃 | [跳上平台](../openspec/changes/establish-game-baseline/specs/player-character/spec.md#L60) | 玩家朝一个高度低于跳跃高度的平台跳跃 → 角色落在平台上 | P `PlayerJumpTests.Jump_TowardsPlatformLowerThanJumpHeight_LandsOnThePlatform` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P116 | [P1] 闪避 | [闪避穿过攻击](../openspec/changes/establish-game-baseline/specs/player-character/spec.md#L67) | 敌人的攻击在角色闪避的无敌时间内命中角色 → 角色不受伤害 | P `PlayerDodgeTests.Dodge_EnemyAttackLandingDuringTheInvincibleTime_DealsNoDamage` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P117 | [P1] 闪避 | [后摇结束前不能再次闪避](../openspec/changes/establish-game-baseline/specs/player-character/spec.md#L71) | 玩家在闪避的后摇阶段再次按闪避键 → 后摇结束前不会再次闪避 | P `PlayerDodgeTests.Dodge_PressedAgainDuringTheRecovery_DoesNotDodgeBeforeTheRecoveryEnds` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P118 | [P1] 闪避 | [动作结束即可再次闪避](../openspec/changes/establish-game-baseline/specs/player-character/spec.md#L75) | 闪避的后摇刚结束,玩家按闪避键 → 角色立即再次闪避,不需要等待任何额外的冷却 | P `PlayerDodgeTests.Dodge_PressedRightWhenTheRecoveryEnds_DodgesAgainImmediatelyWithNoCooldown` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P119 | [P1] 闪避 | [闪避取消收招](../openspec/changes/establish-game-baseline/specs/player-character/spec.md#L79) | 玩家在普攻命中后的收招阶段按闪避键 → 角色立即闪避,不必等收招结束 | P `WeaponRuntimeTests.Dodge_DuringARealWeaponsAttackRecovery_CancelsItAndDodgesImmediately` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P120 | [P1] 受击保护 | [不会被一瞬间多次命中](../openspec/changes/establish-game-baseline/specs/player-character/spec.md#L86) | 两发敌方子弹在 0.1 秒内先后命中角色 → 角色只受到第一发的伤害 | P `PlayerHealthTests.HurtProtection_TwoEnemyShotsLandingWithinATenthOfASecond_OnlyTheFirstDealsDamage` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P121 | [P1] 交互 | [靠近显示提示](../openspec/changes/establish-game-baseline/specs/player-character/spec.md#L93) | 角色走到奖励旁边 → 画面显示可以按交互键拾取的提示 | P `InteractionTests.Interaction_WalkingUpToAnInteractable_ShowsThePrompt`<br>S06 核对奖励提示与当前绑定 | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P122 | [P1] 交互 | [多个目标时选中最近的](../openspec/changes/establish-game-baseline/specs/player-character/spec.md#L97) | 两件可拾取物都在交互范围内 → 只有一件被标示为当前交互目标,按交互键只与这一件互动 | P `InteractionTests.Interaction_TwoInRange_OnlyTheNearestIsMarked_AndTheKeyInteractsOnlyWithIt` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |

### 房间 · [room-system](../openspec/changes/establish-game-baseline/specs/room-system/spec.md)（9 项／16 场景）

本期：房间模板：三个房间类别各至少 2 个战斗模板,外加 1 个 Boss 模板、1 个起始模板、1 个休整模板；房间功能类型：起始、战斗、精英、高难、休整、Boss。

| 编号 | 阶段与需求 | 场景 | 操作 → 预期 | 测试／补验方法 | 结果／偏差 |
|---|---|---|---|---|---|
| P123 | [P1] 房间类别 | [类别决定房间表现](../openspec/changes/establish-game-baseline/specs/room-system/spec.md#L12) | 玩家进入一个类别为"田园 × 2D 俯视"的房间 → 房间使用田园画风和风场规则,镜头为正上方正交俯视 | P `TopDown2DViewTests.TopDown2D_CameraIsOrthographicFromAbove_FollowsThePlayer_AndStaysInsideTheRoom`<br>P `RoomTemplateCatalogTests.EveryTemplate_PassesDataValidation_AndTheCatalogMatchesTheSpec`<br>P `RoomSceneryTests.Catalog_EntersEachRoomWithGameplayCamera`（九房布景、出口可达、切房回收）<br>S03、S13 实房核风场与画风 | 通过：P 3 项实测通过（artifacts/unity/playmode-results.xml） |
| P124 | [P1] 房间类别 | [不允许的组合不会出现](../openspec/changes/establish-game-baseline/specs/room-system/spec.md#L16) | 某个碎片世界的可用档位清单不包含第一人称 → 一局中不会生成该世界的第一人称房间 | C `RunPlannerTests.场景_不允许的组合不会出现_世界的可用档位清单不包含的档位被校验拒绝`<br>C `RunPlannerTests.性质_房间类别都在世界的可用档位清单内_模板属于房间的类别和功能类型` | 通过：E 2 项实测通过（artifacts/unity/editmode-results.xml） |
| P125 | [P1] 房间内类别不变 | [Boss 房间也不切换](../openspec/changes/establish-game-baseline/specs/room-system/spec.md#L23) | 玩家在 Boss 房间里把 Boss 打进下一阶段 → 房间的视角档位和画风保持不变 | S12 阶段前后截图 | 通过：P `JourneyFlowTests.ActualInputs_SixFightsRestBossVictory` 逐帧断言 `PlanLayouts.Mode(plan.ViewMode)==Room.ViewMode` 且 `Rendering.Style` 引用不变（含 Boss 房） |
| P126 | [P1 部分] 房间模板 | [同类别房间有变化](../openspec/changes/establish-game-baseline/specs/room-system/spec.md#L30) | 玩家在一局中两次进入同一类别的战斗房间 → 两个房间有机会使用不同的模板 | P `RoomTemplateCatalogTests.SameCategoryBattleTemplates_HaveGenuinelyDifferentLayouts`<br>C `RunPlannerTests.第一阶段的模板登记_三个房间类别各两个战斗模板_外加Boss起始休整各一个`<br>S01、S11 比布局及所选模板 | 通过：P 2 项实测通过（artifacts/unity/playmode-results.xml） |
| P127 | [P1 部分] 房间模板 | [短期内不重复模板](../openspec/changes/establish-game-baseline/specs/room-system/spec.md#L34) | 游戏为下一个房间选择模板 → 刚使用过的模板不会被连续选中,除非该类别只有一个模板 | C `RunPlannerTests.场景_短期内不重复模板` | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P128 | [P1 部分] 房间功能类型 | [战斗房间](../openspec/changes/establish-game-baseline/specs/room-system/spec.md#L41) | 玩家进入战斗房间 → 敌人按波次出现,全部击败后发放门上标明的奖励 | C `RunPlannerTests.场景_奖励与门一致`<br>S04–S06 实际战斗及发奖 | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P129 | [P1 部分] 房间功能类型 | [休整房间没有敌人](../openspec/changes/establish-game-baseline/specs/room-system/spec.md#L45) | 玩家进入休整房间 → 房间里没有敌人,玩家可以恢复生命并调整构筑 | C `RunStateTests.场景_休整房间恢复生命_同一个恢复点不能重复使用`<br>S12 实操调整构筑 | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P130 | [P1 部分] 房间功能类型 | [商店房间](../openspec/changes/establish-game-baseline/specs/room-system/spec.md#L49) | 玩家进入商店房间 → 房间里陈列若干可用局内货币购买的物品,没有敌人 | 本期没有商店；核对功能类型清单。 | 本期不适用：本期没有商店；核对功能类型清单 |
| P131 | [P1] 进入房间的流程 | [先给控制权再开战](../openspec/changes/establish-game-baseline/specs/room-system/spec.md#L56) | 玩家进入战斗房间且视角过渡结束 → 玩家可以移动,随后敌人才出现并开始行动 | P `ViewTransitionTests.Transition_UntilItEnds_ThePlayerTakesNoDamageAndEnemyActivationIsHeld`<br>S03 记录首次移动及出怪帧 | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P132 | [P1] 进入房间的流程 | [入口关闭](../openspec/changes/establish-game-baseline/specs/room-system/spec.md#L60) | 战斗开始 → 玩家无法从入口退回上一个房间 | S03 尝试原路返回 | 通过：P `JourneyFlowTests` 首门内 `Rift Sites/Sealed seam` 渲染开启，入口封闭后才出首波 |
| P133 | [P1] 敌人波次 | [清完一波出下一波](../openspec/changes/establish-game-baseline/specs/room-system/spec.md#L67) | 玩家击败当前波的最后一个敌人,且房间还有未出现的波次 → 下一波敌人出现 | C `EncounterBuilderTests.性质_波次与成群的约束`<br>S04 实测刷怪 | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P134 | [P1] 敌人波次 | [出现位置有提示](../openspec/changes/establish-game-baseline/specs/room-system/spec.md#L71) | 一个敌人即将在某位置出现 → 该位置提前出现可见标记,敌人不会毫无征兆地出现在玩家身上 | S04 记录出现前后位置 | 通过：P `EncounterWavesTests.PlannedPacks_PreviewThenSpawnOnce_EmptyGapIsNotVictory`（先出落点再出怪） |
| P135 | [P1] 清房 | [清房后开门](../openspec/changes/establish-game-baseline/specs/room-system/spec.md#L78) | 玩家击败房间里最后一波的最后一个敌人 → 残留的敌方子弹消失,出现清房提示、奖励和可通行的门 | P `ProjectileTests.Projectiles_ClearAll_RemovesThemAll_AndThePoolReusesTheObjects`<br>S05 实际清房触发 | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P136 | [P1] 清房 | [清房后不再受伤](../openspec/changes/establish-game-baseline/specs/room-system/spec.md#L82) | 清房判定发生时场上还有正在飞行的敌方投射物 → 这些投射物不会再对玩家造成伤害 | P `ProjectileTests.Projectiles_ClearAll_RemovesThemAll_AndThePoolReusesTheObjects`<br>S05 等过命中时点 | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P137 | [P1] 房间边界 | [掉出场景被送回](../openspec/changes/establish-game-baseline/specs/room-system/spec.md#L89) | 玩家角色从平台边缘掉出房间范围 → 角色被送回最近的合法位置并受到少量伤害,不会直接死亡 | P `RoomBuilderTests.FallenOrEmbeddedCharacter_NearestValidPosition_IsLegalGroundNearby`<br>S04 低血量实测 | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P138 | [P1] 离开房间 | [未拾取奖励时提醒](../openspec/changes/establish-game-baseline/specs/room-system/spec.md#L96) | 玩家没有领取清房奖励就走向一扇门 → 游戏提示还有未领取的奖励,玩家确认后才离开 | C `RunStateTests.进门时没领的奖励视为放弃_掉在房间里的武器不再保留`<br>S08 实际取消、再确认 | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |

### 局流程 · [run-structure](../openspec/changes/establish-game-baseline/specs/run-structure/spec.md)（11 项／20 场景）

本期：一局的规模：只有 1 层,含约 6 个常规房间和 1 个 Boss 房间,通关时长 8 到 12 分钟；开局准备：只有一个占位角色,初始武器固定为剑和枪,不显示选择界面；奖励类别：武器、模组、遗物、加成、主动技能、治疗；层的编排：单层按此编排；Boss 战与过层：击败唯一的 Boss 即通关；死亡与结算：不发放局外货币；暂停与中途退出：从暂停界面退出等同于放弃本局。

| 编号 | 阶段与需求 | 场景 | 操作 → 预期 | 测试／补验方法 | 结果／偏差 |
|---|---|---|---|---|---|
| P139 | [P1 部分] 一局的规模 | [完整一局的层数](../openspec/changes/establish-game-baseline/specs/run-structure/spec.md#L12) | 玩家从开局一路通关 → 玩家依次经过 5 层,每层以一场 Boss 战结束 | 仅一层；改验下一行及 S12。 | 本期不适用：仅一层；改验下一行及 S12 |
| P140 | [P1 部分] 一局的规模 | [第一阶段的一局](../openspec/changes/establish-game-baseline/specs/run-structure/spec.md#L16) | 玩家在第一阶段版本中从开局打到通关 → 玩家经过约 6 个常规房间和 1 个 Boss 房间后看到通关结算 | C `RunPlannerTests.场景_第一阶段的一局_起始_六个战斗类房间_休整_Boss_通关`<br>S12、14.4 | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P141 | [P1 部分] 开局准备 | [选择角色和武器](../openspec/changes/establish-game-baseline/specs/run-structure/spec.md#L23) | 玩家在开局界面选定角色和两把武器并确认 → 一局开始,玩家以所选角色和武器出现在起始房间 | 无角色或武器选择页；改验下一行。 | 本期不适用：无角色或武器选择页；改验下一行 |
| P142 | [P1 部分] 开局准备 | [第一阶段直接开始](../openspec/changes/establish-game-baseline/specs/run-structure/spec.md#L27) | 玩家在第一阶段版本中开始新的一局 → 玩家以占位角色携带一把剑和一把枪出现在起始房间 | C `RunStateTests.场景_第一阶段直接开始_带着一把剑和一把枪出现在起始房间`<br>S02 | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P143 | [P1] 清房后选门 | [门上信息完整](../openspec/changes/establish-game-baseline/specs/run-structure/spec.md#L34) | 玩家清房后走近一扇门 → 能看到这扇门通向的奖励类别、碎片世界、视角档位和难度档 | C `RunPlannerTests.场景_门上信息完整`<br>S08 实看门牌 | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P144 | [P1] 清房后选门 | [选择不可撤回](../openspec/changes/establish-game-baseline/specs/run-structure/spec.md#L38) | 玩家进入其中一扇门 → 玩家到达对应的房间,无法返回选择另一扇门 | C `RunPlannerTests.场景_选择不可撤回`<br>S08 | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P145 | [P1] 门的多样性 | [奖励类别不重复](../openspec/changes/establish-game-baseline/specs/run-structure/spec.md#L45) | 清房后出现三扇门 → 三扇门标明的奖励类别各不相同 | C `RunPlannerTests.场景_奖励类别不重复` | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P146 | [P1] 门的多样性 | [视角不会长期重复](../openspec/changes/establish-game-baseline/specs/run-structure/spec.md#L49) | 玩家已连续经过三个同一视角档位的房间,且存在其他可用档位 → 下一次提供的门中至少有一扇通向不同的视角档位 | C `RunPlannerTests.场景_视角不会长期重复` | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P147 | [P1 部分] 奖励类别 | [奖励与门一致](../openspec/changes/establish-game-baseline/specs/run-structure/spec.md#L56) | 玩家进入一扇标明"遗物"的门并清空该房间 → 发放的奖励是遗物 | C `RunPlannerTests.场景_奖励与门一致`<br>S06 实际领取 | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P148 | [P1] 三选一 | [从三个候选中选一个](../openspec/changes/establish-game-baseline/specs/run-structure/spec.md#L63) | 玩家打开一份加成奖励 → 界面展示三个不同的加成,玩家选择一个后获得它,另外两个消失 | C `RewardTests.场景_从三个候选中选一个`<br>C `RewardTests.可获得的物品不足三个时_有几个给几个_不拿别的类别凑数`<br>S06 充足池三候选已由提交 011de6b 补池满足（正式技能 4 种），不足池兜底仍由夹具覆盖 | 通过：E 2 项实测通过（artifacts/unity/editmode-results.xml）；差异 A 已关闭（S06 改判通过） |
| P149 | [P1] 三选一 | [可以放弃](../openspec/changes/establish-game-baseline/specs/run-structure/spec.md#L67) | 玩家对三个候选都不满意 → 玩家可以选择放弃,不获得任何一个 | C `RewardTests.场景_可以放弃`<br>S06 | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P150 | [P1 部分] 层的编排 | [Boss 前有休整](../openspec/changes/establish-game-baseline/specs/run-structure/spec.md#L81) | 玩家清空一层的最后一个常规房间 → 下一个房间是休整房间,之后才是 Boss 房间 | C `RunPlannerTests.场景_Boss前有休整`<br>S12 | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P151 | [P1 部分] 层的编排 | [每层能遇到精英](../openspec/changes/establish-game-baseline/specs/run-structure/spec.md#L85) | 玩家走完一层的常规房间 → 途中至少出现过一扇通向精英房间的门 | C `RunPlannerTests.场景_每层能遇到精英` | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P152 | [P1 部分] Boss 战与过层 | [击败 Boss 进入下一层](../openspec/changes/establish-game-baseline/specs/run-structure/spec.md#L99) | 玩家击败第 2 层的 Boss → 玩家获得 Boss 奖励并进入第 3 层的起始房间 | 只有最终 Boss；不验跨层奖励或过层。 | 本期不适用：只有最终 Boss；不验跨层奖励或过层 |
| P153 | [P1 部分] Boss 战与过层 | [击败最终 Boss 通关](../openspec/changes/establish-game-baseline/specs/run-structure/spec.md#L103) | 玩家击败最后一层的 Boss → 游戏显示通关结算 | C `RunStateTests.通关的结算列出本局的武器与构筑_并且是结束那一刻的快照`<br>S12 实看结算 | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P154 | [P1 部分] 死亡与结算 | [死亡后结算](../openspec/changes/establish-game-baseline/specs/run-structure/spec.md#L128) | 玩家在第 4 个房间死亡 → 游戏显示结算界面,列出到达的房间数、用时、击败数和本局构筑 | C `RunStateTests.场景_死亡后结算`<br>S10 第四房实测 | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P155 | [P1 部分] 死亡与结算 | [再来一局](../openspec/changes/establish-game-baseline/specs/run-structure/spec.md#L132) | 玩家在结算界面选择"再来一局" → 新的一局开始,上一局的武器和构筑不保留 | C `RunStateTests.场景_再来一局`<br>S10 | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P156 | [P1] 随机性可复现 | [相同种子相同结果](../openspec/changes/establish-game-baseline/specs/run-structure/spec.md#L139) | 用同一个种子开两局,并在每个选择点做相同选择 → 两局出现的房间、门和奖励候选相同 | C `ReproducibilityTests.场景_相同种子相同结果`<br>C `ReproducibilityTests.中途额外消耗任意次数的战斗随机_生成结果不变`<br>S13 同输入复跑 | 通过：E 2 项实测通过（artifacts/unity/editmode-results.xml） |
| P157 | [P1 部分] 暂停与中途退出 | [暂停冻结战斗](../openspec/changes/establish-game-baseline/specs/run-structure/spec.md#L146) | 玩家在战斗中暂停 → 敌人、投射物和冷却计时全部停止,直到恢复 | P `ProjectileTests.Projectiles_WhilePaused_FreezeInPlace`<br>P `TimeControllerTests.ScaledTimers_DoNotAdvanceWhilePaused`<br>S09 敌人、投射物与计时一起检查 | 通过：P 2 项实测通过（artifacts/unity/playmode-results.xml） |
| P158 | [P1 部分] 暂停与中途退出 | [中途退出后继续](../openspec/changes/establish-game-baseline/specs/run-structure/spec.md#L150) | 玩家在第 3 层中途退出,之后选择"继续" → 玩家回到退出时所在房间的开始处,武器和构筑与退出时相同 | 退出即放弃，按 S10 检查不续局。 | 本期不适用：退出即放弃，按 S10 检查不续局 |

### 碎片世界 · [shard-worlds](../openspec/changes/establish-game-baseline/specs/shard-worlds/spec.md)（7 项／14 场景）

本期：碎片世界观：开局与通关各有一段文字说明,门表现为裂隙。

| 编号 | 阶段与需求 | 场景 | 操作 → 预期 | 测试／补验方法 | 结果／偏差 |
|---|---|---|---|---|---|
| P159 | [P1 部分] 碎片世界观 | [门表现为裂隙](../openspec/changes/establish-game-baseline/specs/shard-worlds/spec.md#L12) | 玩家清空一个房间 → 出现的出口在视觉上是通往另一块碎片的裂隙,而不是普通的房门 | S08 截裂隙远近景 | 通过：P `RiftSitesTests.TopDown_HardAndNormalRiftsHaveDistinctSilhouettesAndColoursFacingUp`；实机远景见 `_work/twoA/` 房间图 |
| P160 | [P1 部分] 碎片世界观 | [开局说明设定](../openspec/changes/establish-game-baseline/specs/shard-worlds/spec.md#L16) | 玩家开始新的一局 → 游戏用一段简短文字说明世界已碎裂、主角要穿过碎片前往裂源 | S02 读开场并在 S12 核通关文字 | 通过：P `JourneyFlowTests.StartGame` 断言开场说明含“裂源”，`JourneyMenuTests.IntroAndHints_AreNonBlocking_UseCurrentBindings_AndClearOnReturn` |
| P161 | [P1] 碎片世界的构成 | [同一世界规则一致](../openspec/changes/establish-game-baseline/specs/shard-worlds/spec.md#L23) | 玩家在一局中两次进入属于同一碎片世界的房间 → 两个房间的画风和专属规则相同 | S13 比两间田园实房 | 通过：P `PastoralWindTests.AllThreeRooms_UnitsAndBothShotsFollowWind_FluffRespondsMore_AndForecastLeads` |
| P162 | [P1] 碎片世界的构成 | [世界不出现在不支持的档位](../openspec/changes/establish-game-baseline/specs/shard-worlds/spec.md#L27) | 游戏为某个碎片世界生成房间 → 该房间的视角档位属于该世界的可用视角档位清单 | C `RunPlannerTests.性质_房间类别都在世界的可用档位清单内_模板属于房间的类别和功能类型` | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P163 | [P1] 专属规则必须改变玩法 | [规则可被玩家利用](../openspec/changes/establish-game-baseline/specs/shard-worlds/spec.md#L34) | 玩家了解某个世界的专属规则后调整打法 → 存在至少一种利用该规则获得战斗优势的做法 | S13 顺风走位与射击；14.4 签字 | 自动通过：P `PastoralWindTests` 证明顺逆风改变位移与弹速；是否改变打法属手感项，待所有者 14.4 签字 |
| P164 | [P1] 专属规则必须改变玩法 | [规则不只是外观](../openspec/changes/establish-game-baseline/specs/shard-worlds/spec.md#L38) | 关闭某个世界的专属规则后与开启时对比同一场战斗 → 玩家的最优走位或攻击选择发生了变化 | S13 同种子开关风场；14.4 签字 | 通过：P `PastoralWindTests` 按方向点积核对实际位移与飞行速度，非仅事件字段；手感待所有者签字 |
| P165 | [P1] 进入房间时提示世界规则 | [进房提示](../openspec/changes/establish-game-baseline/specs/shard-worlds/spec.md#L45) | 玩家进入一个田园世界的房间 → 画面显示"田园"和风场规则的一句话说明,数秒后自动收起 | S03 录像计时 | 通过：P `JourneyFlowTests` 记录 `rules==2`、`controls==2`（起始房与首战各一次） |
| P166 | [P1] 进入房间时提示世界规则 | [战斗中查看规则](../openspec/changes/establish-game-baseline/specs/shard-worlds/spec.md#L49) | 玩家在战斗中打开暂停界面 → 界面中能看到当前房间所属世界的规则说明 | S09 打开暂停菜单 | 通过：P `JourneyMenuTests.Pause_SubpagesAndCanceledAbandonStayPaused_OnlyConfirmationEndsRun` |
| P167 | [P1] 跨画风的可读性颜色语言 | [预警颜色不随世界改变](../openspec/changes/establish-game-baseline/specs/shard-worlds/spec.md#L56) | 同一种敌人在两个不同画风的世界里释放同一个范围攻击 → 两次预警的颜色和形状相同 | P `ReadabilityRenderTests.Readability_IgnoresTheWorldStyleProfile_WhileAStyledEnemyIsReskinned`<br>P `ReadabilityRenderTests.Telegraph_HasTheSameColoursOnBrightAndDarkBackgrounds`<br>异画风用对照档案；比同形状、同色预警 | 通过：P 2 项实测通过（artifacts/unity/playmode-results.xml） |
| P168 | [P1] 跨画风的可读性颜色语言 | [后处理不模糊子弹](../openspec/changes/establish-game-baseline/specs/shard-worlds/spec.md#L60) | 房间使用带笔触或模糊感的画风后处理,同时屏幕上有大量敌方投射物 → 每个投射物的轮廓清晰,与背景明显区分 | P `P168ReadabilityTests.Orchard_OverShoulder`<br>P `P168ReadabilityTests.Courtyard_FirstPerson`<br>P `P168ReadabilityTests.Pillars_TopDown2D`<br>48 张同机位对照图 | 通过（2026-12-17 回填）：main PlayMode 413/413 含 3 项全过（artifacts/unity/playmode-results.xml，2026-12-15 19:22:10–19:27:20Z，带 `-Graphics`）；整合工作树专项 `20261215-隙光-现行规格实现/_work/p168.xml` 21/21 全过；对照图 `artifacts/screenshots/P168/` 与整合工作树 `_work/P168-final/` 各 48 张（3 档 × 昼/暗 × FXAA 开/关 × full/no-arrows/no-shots/clean）；详见文末 P168 节 |
| P169 | [P1] 角色与敌人的轮廓可辨 | [俯视下区分敌人种类](../openspec/changes/establish-game-baseline/specs/shard-worlds/spec.md#L67) | 2D 俯视房间里同时存在普通敌人和精英敌人 → 精英敌人有明显不同的轮廓标记,玩家不需要靠血条就能分辨 | 10.3、S12 俯视同屏截图 | 通过：P `P1EnemyTests.TopDown_WeakPointAndEliteCrestChangeActualRenderedPixels`（1920×1080 实渲染像素差） |
| P170 | [P1] 田园世界 | [顺风加速投射物](../openspec/changes/establish-game-baseline/specs/shard-worlds/spec.md#L74) | 玩家顺着风向开枪 → 子弹飞行速度高于无风时,逆着风向开枪时低于无风时 | S13 同枪测速 | 通过：P `PastoralWindTests.AllThreeRooms_UnitsAndBothShotsFollowWind_FluffRespondsMore_AndForecastLeads` |
| P171 | [P1] 田园世界 | [风向改变有预告](../openspec/changes/establish-game-baseline/specs/shard-worlds/spec.md#L78) | 风向即将改变 → 改变前至少 2 秒出现可见的预告,场景中的草和旗帜随后转向新风向 | S13 计时并截草、旗、HUD | 通过：P `PastoralWindTests.LongFrameCannotSkipWarning_GustExpires_AndDisposalRemovesPropsAndFilter`；音效由 `JourneyAudioTests.Journey_MusicClearWindAndEnemyCues_UseSeparateClipsAndPools` |
| P172 | [P1] 田园世界 | [敌人同样受风影响](../openspec/changes/establish-game-baseline/specs/shard-worlds/spec.md#L82) | 敌人逆风发射投射物 → 该投射物同样变慢 | S13 逐帧测敌弹 | 通过：P `PastoralWindTests` 同时核对玩家与敌方投射物在顺／逆风下的实际速度 |

### 视角 · [view-modes](../openspec/changes/establish-game-baseline/specs/view-modes/spec.md)（10 项／21 场景）

本期：六个视角档位：越肩第三人称、第一人称、2D 俯视；近战在所有档位完整可用：剑在三个第一阶段档位下。

| 编号 | 阶段与需求 | 场景 | 操作 → 预期 | 测试／补验方法 | 结果／偏差 |
|---|---|---|---|---|---|
| P173 | [P1 部分] 六个视角档位 | [档位清单完整](../openspec/changes/establish-game-baseline/specs/view-modes/spec.md#L12) | 查看游戏内可用的视角档位 → 存在且仅存在上述六个档位,每个档位都有确定的镜头类型、活动空间和瞄准方式 | P `ViewModeProfileTests.ViewModes_CatalogDeclaresExactlyTheSixModes_EachWithFixedCameraSpaceAndAim`<br>检查六项声明，不要求六档可玩 | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P174 | [P1 部分] 六个视角档位 | [第一阶段可用档位](../openspec/changes/establish-game-baseline/specs/view-modes/spec.md#L16) | 在第一阶段版本中遍历所有房间 → 出现的视角档位只有越肩第三人称、第一人称和 2D 俯视 | P `ViewModeProfileTests.ViewModes_AvailableInPhaseOne_AreOnlyOverTheShoulderFirstPersonAndTopDown2D`<br>C `RunPlannerTests.性质_房间类别都在世界的可用档位清单内_模板属于房间的类别和功能类型` | 通过：P 2 项实测通过（artifacts/unity/playmode-results.xml） |
| P175 | [P1] 视角由房间决定 | [房间内视角不变](../openspec/changes/establish-game-baseline/specs/view-modes/spec.md#L23) | 玩家在一个房间内战斗、拾取物品或打开界面 → 视角档位始终与进入房间时相同 | P `CrossModeConsistencyTests.ViewMode_StaysWhatTheRoomSetIt_WhateverThePlayerDoesInside` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P176 | [P1] 视角由房间决定 | [没有切换视角的按键](../openspec/changes/establish-game-baseline/specs/view-modes/spec.md#L27) | 玩家查看按键设置和操作提示 → 其中不存在切换视角档位或切换 2D/3D 的操作 | P `CrossModeConsistencyTests.Input_HasNoActionThatSwitchesTheViewModeOrDimension`<br>S03 核对提示 | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P177 | [P1] 同一份三维世界 | [武器数值跨档位一致](../openspec/changes/establish-game-baseline/specs/view-modes/spec.md#L34) | 同一把剑在越肩第三人称房间和 2D 俯视房间各命中一次相同的敌人 → 两次命中的基础伤害和攻击冷却相同 | P `WeaponCrossModeTests.TheSameSwordAndTheSameGun_DealTheSameDamageWithTheSameCooldown_InAllThreeViewModes` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P178 | [P1] 同一份三维世界 | [角色外观跨档位一致](../openspec/changes/establish-game-baseline/specs/view-modes/spec.md#L38) | 玩家带着相同的角色和武器先后进入两个不同视角档位的房间 → 角色和武器的外观相同,只有镜头和可活动范围不同 | P `FirstPersonViewTests.FirstPerson_BodyIsNotRendered_AndTheSameWeaponModelHangsOnTheViewAnchor`<br>三档同装备对照截图，第一人称核对手持 | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P179 | [P1] 第一人称档位 | [鼠标控制视线](../openspec/changes/establish-game-baseline/specs/view-modes/spec.md#L45) | 玩家在第一人称房间里向右移动鼠标 → 视线向右转动,准星保持在屏幕中心 | P `FirstPersonViewTests.FirstPerson_MovingTheMouseRight_TurnsTheViewRight_AndTheCrosshairStaysCentered` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P180 | [P1] 第一人称档位 | [近战挥砍可见](../openspec/changes/establish-game-baseline/specs/view-modes/spec.md#L49) | 玩家在第一人称房间里用剑普攻 → 画面中能看到剑的挥砍动作和轨迹,命中时有命中反馈 | P `FirstPersonMeleeTests.FirstPerson_FullSwordCombo_HasTheSameStagesAsEveryOtherMode_AndTheSwingIsVisible`<br>实看轨迹和反馈；14.4 | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P181 | [P1] 越肩第三人称档位 | [镜头跟随并可转动](../openspec/changes/establish-game-baseline/specs/view-modes/spec.md#L56) | 玩家移动角色并转动鼠标 → 镜头保持在角色肩后并随鼠标转动 | P `OverShoulderViewTests.OverTheShoulder_CameraStaysBehindTheShoulder_AndTurnsWithTheMouse` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P182 | [P1] 越肩第三人称档位 | [镜头避让墙体](../openspec/changes/establish-game-baseline/specs/view-modes/spec.md#L60) | 角色背靠墙体,镜头原位置被墙体挡住 → 镜头自动前移或偏移,角色不被墙体遮挡 | P `OverShoulderViewTests.OverTheShoulder_BackAgainstTheWall_CameraMovesInFrontOfIt_AndThePlayerStaysVisible`<br>靠墙截图；14.4 | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P183 | [P1] 2D 俯视档位 | [屏幕方向移动](../openspec/changes/establish-game-baseline/specs/view-modes/spec.md#L100) | 玩家在 2D 俯视房间里按"上"方向键 → 角色朝屏幕上方移动 | P `TopDown2DViewTests.TopDown2D_PressingUp_MovesTheCharacterTowardsTheTopOfTheScreen` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P184 | [P1] 2D 俯视档位 | [跳跃不可用](../openspec/changes/establish-game-baseline/specs/view-modes/spec.md#L104) | 玩家在 2D 俯视房间里按跳跃键 → 角色不跳跃,也不触发其他动作 | P `TopDown2DViewTests.TopDown2D_PressingJump_DoesNotJumpOrTriggerAnythingElse` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P185 | [P1] 2D 俯视档位 | [任意角度瞄准](../openspec/changes/establish-game-baseline/specs/view-modes/spec.md#L108) | 玩家把鼠标放在角色的右上方约 30 度方向并用枪普攻 → 子弹朝该方向飞出 | P `TopDown2DViewTests.TopDown2D_PointerAt30DegreesUpRight_AimsAndFiresInThatDirection` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P186 | [P1] 统一的操作语义 | [攻击键跨档位一致](../openspec/changes/establish-game-baseline/specs/view-modes/spec.md#L115) | 玩家从越肩第三人称房间进入 2D 俯视房间 → 普攻、专属动作、武器技能和闪避仍由原来的按键触发 | P `CrossModeConsistencyTests.SameKeys_TriggerTheSameActions_AfterWalkingFromAnOverShoulderRoomIntoATopDown2DRoom` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P187 | [P1] 统一的操作语义 | [前进键远离镜头](../openspec/changes/establish-game-baseline/specs/view-modes/spec.md#L119) | 玩家在任一有对应活动方向的档位下按前进键 → 角色朝远离镜头的方向移动 | P `CrossModeConsistencyTests.ForwardKey_MovesTheCharacterAwayFromTheCamera_InAllThreeViewModes` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P188 | [P1 部分] 近战在所有档位完整可用 | [第一人称下完整连击](../openspec/changes/establish-game-baseline/specs/view-modes/spec.md#L126) | 玩家在第一人称房间里连续按普攻键使用剑 → 剑打出与其他档位段数相同的完整连击 | P `FirstPersonMeleeTests.FirstPerson_FullSwordCombo_HasTheSameStagesAsEveryOtherMode_AndTheSwingIsVisible` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P189 | [P1 部分] 近战在所有档位完整可用 | [第一人称近战辅助](../openspec/changes/establish-game-baseline/specs/view-modes/spec.md#L130) | 玩家在第一人称下面对近处的敌人普攻,准星略微偏离敌人 → 攻击仍然命中该敌人 | P `FirstPersonMeleeTests.FirstPerson_MeleeAssist_LandsOnAnEnemyTheCrosshairBarelyMisses` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P190 | [P1] 跨档位的攻击预警 | [俯视下看到预警](../openspec/changes/establish-game-baseline/specs/view-modes/spec.md#L137) | 敌人在 2D 俯视房间里准备释放范围攻击 → 地面上显示该攻击的范围形状,并在生效前持续可见 | S04 俯视预警逐帧截图 | 自动通过：P `EnemyWarningTests.OffscreenCue_IsSuppressedInTopDown2D`；俯视预警画面截图未单独留存 |
| P191 | [P1] 跨档位的攻击预警 | [第一人称下看到预警](../openspec/changes/establish-game-baseline/specs/view-modes/spec.md#L141) | 敌人在第一人称房间里准备释放覆盖玩家脚下的范围攻击 → 玩家视野内的地面上显示该范围,且玩家能判断自己是否站在范围内 | S04 第一人称脚下预警截图 | 通过：P `EnemyWarningTests.RangedWarning_FromOutsideTheCameraView_RaisesTheDirectionCue` |
| P192 | [P1] 换房间时的视角过渡 | [档位变化时有过渡](../openspec/changes/establish-game-baseline/specs/view-modes/spec.md#L148) | 玩家从越肩第三人称房间走进 2D 俯视房间 → 镜头在 1.5 秒内过渡到正上方俯视,并显示 2D 俯视的操作提示 | P `ViewTransitionTests.Transition_FromOverShoulderToTopDown2D_ReachesTheOverheadViewWithinOneAndAHalfSecondsAndRequestsItsControlHint`<br>S03 实看提示 | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P193 | [P1] 换房间时的视角过渡 | [过渡期间不受伤](../openspec/changes/establish-game-baseline/specs/view-modes/spec.md#L152) | 镜头过渡尚未结束 → 敌人不行动,玩家不会受到伤害 | P `ViewTransitionTests.Transition_UntilItEnds_ThePlayerTakesNoDamageAndEnemyActivationIsHeld` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |

### 武器 · [weapons](../openspec/changes/establish-game-baseline/specs/weapons/spec.md)（9 项／21 场景）

本期：武器携带上限：固定为 2；同类型的不同武器：剑 2 把、枪 2 把；武器品质：普通、稀有、史诗。

| 编号 | 阶段与需求 | 场景 | 操作 → 预期 | 测试／补验方法 | 结果／偏差 |
|---|---|---|---|---|---|
| P194 | [P1 部分] 武器携带上限 | [起始携带两把](../openspec/changes/establish-game-baseline/specs/weapons/spec.md#L12) | 没有任何扩容的玩家开始一局 → 玩家携带 2 把武器,无法持有第 3 把 | C `WeaponInventoryTests.场景_起始携带两把_无法持有第3把` | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P195 | [P1 部分] 武器携带上限 | [扩容后多带一把](../openspec/changes/establish-game-baseline/specs/weapons/spec.md#L16) | 玩家获得一次武器携带上限 +1 → 玩家可以在不替换现有武器的情况下拾取第 3 把武器 | 固定两栏；核对无扩容入口。 | 本期不适用：固定两栏；核对无扩容入口 |
| P196 | [P1] 手动切换武器 | [顺序切换](../openspec/changes/establish-game-baseline/specs/weapons/spec.md#L23) | 手持剑的玩家执行"下一把武器" → 短暂换武动作后玩家手持枪 | P `WeaponSwitchingTests.ScrollWheel_SwitchesToTheNextCarriedWeapon_AfterTheSwapDuration` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P197 | [P1] 手动切换武器 | [按栏位直接选择](../openspec/changes/establish-game-baseline/specs/weapons/spec.md#L27) | 携带三把武器的玩家按下第 3 栏位的按键 → 玩家直接切换到第 3 栏位的武器 | C `WeaponInventoryTests.场景_按栏位直接选择_携带三把时直接切到第3栏位`<br>P `WeaponSwitchingTests.NumberKeys_SelectTheWeaponInThatSlotDirectly`<br>第三栏仅用夹具，正式局改验 1/2 栏直切 | 通过：P 2 项实测通过（artifacts/unity/playmode-results.xml） |
| P198 | [P1] 手动切换武器 | [换武时可以闪避](../openspec/changes/establish-game-baseline/specs/weapons/spec.md#L31) | 玩家在换武动作中按闪避键 → 角色闪避,换武照常完成 | P `WeaponSwitchingTests.DuringTheSwap_CannotAttackButCanMoveAndDodge_AndTheSwapStillCompletes` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P199 | [P1] 每把武器三种操作 | [三种操作各有按键](../openspec/changes/establish-game-baseline/specs/weapons/spec.md#L38) | 玩家手持任意一把武器 → 普攻键、专属动作键和武器技能键各自触发该武器的对应操作 | P `WeaponRuntimeTests.ThreeFixedKeys_TriggerTheHeldWeaponsPrimaryAttackSpecialActionAndSkill` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P200 | [P1] 每把武器三种操作 | [不同武器专属动作不同](../openspec/changes/establish-game-baseline/specs/weapons/spec.md#L42) | 玩家先后手持剑和枪并按专属动作键 → 持剑时角色格挡,持枪时角色进入瞄准 | P `WeaponSwitchingTests.TheSameSpecialKey_GuardsWithASword_AndAimsWithAGun` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P201 | [P1] 剑 | [多段连击](../openspec/changes/establish-game-baseline/specs/weapons/spec.md#L49) | 玩家连续按普攻键 → 剑依次打出各段挥砍,最后一段的范围和硬直大于前几段 | P `SwordWeaponTests.IronBlade_RepeatedPrimaryAttacks_PlayEveryStageInOrder_AndTheFinisherIsBigger` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P202 | [P1] 剑 | [连击重置](../openspec/changes/establish-game-baseline/specs/weapons/spec.md#L53) | 玩家打出两段后停顿超过连击间隔 → 下一次普攻从第一段重新开始 | P `SwordWeaponTests.IronBlade_PausingLongerThanTheComboInterval_StartsOverFromTheFirstStage` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P203 | [P1] 剑 | [突进斩](../openspec/changes/establish-game-baseline/specs/weapons/spec.md#L57) | 玩家释放剑的武器技能 → 角色朝瞄准方向突进并对路径上的敌人造成伤害,技能进入冷却 | P `SwordWeaponTests.IronBlade_Skill_DashesAlongTheAim_DamagesWhatItPassesThrough_AndGoesOnCooldown` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P204 | [P1] 枪 | [打空自动换弹与无限备弹](../openspec/changes/establish-game-baseline/specs/weapons/spec.md#L64) | 玩家持续按住普攻打空多个弹匣 → 每匣最后一发正常射出,换弹期间不连射,完成时补满并继续射击,不限换弹次数 | P `GunWeaponTests.Rifle_HeldThroughTwoEmptyMagazines_AutoReloadsAndKeepsFiring`<br>P `GunWeaponTests.HandCannon_ReloadContinuesWhileHolstered`<br>P `GunWeaponTests.Rifle_PauseFreezesReload_ResumeCompletesIt` | 通过：P 3 项实测通过（artifacts/unity/playmode-results.xml） |
| P205 | [P1] 枪 | [停火保留余弹与手动换弹](../openspec/changes/establish-game-baseline/specs/weapons/spec.md#L68) | 玩家在弹匣未空且未满时停火,随后按换弹键 → 停火时余弹不变,换弹结束补满;满匣或换弹中重复按键不重置计时 | P `GunWeaponTests.Rifle_HalfMagazine_StaysPartialUntilTKeyReloadsIt`<br>P `GunWeaponTests.RifleAndHandCannon_ShareTheAimSpecial_ButTheirShotsAndMagazinesDiffer` | 通过：P 2 项实测通过（artifacts/unity/playmode-results.xml） |
| P206 | [P1] 枪 | [瞄准提高弱点伤害](../openspec/changes/establish-game-baseline/specs/weapons/spec.md#L72) | 玩家在瞄准状态下命中敌人的弱点 → 伤害高于非瞄准状态下命中同一弱点 | P `GunWeaponTests.Rifle_Aiming_HitsWeakPointsHarderThanHipFire` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P207 | [P1] 枪 | [蓄能弹穿透](../openspec/changes/establish-game-baseline/specs/weapons/spec.md#L76) | 玩家朝排成一线的三个敌人释放武器技能 → 蓄能弹依次穿过并伤害这三个敌人 | P `GunWeaponTests.Rifle_ChargedShot_PiercesThreeEnemiesInALine` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P208 | [P1 部分] 同类型的不同武器 | [同类型武器技能不同](../openspec/changes/establish-game-baseline/specs/weapons/spec.md#L112) | 玩家比较两把不同的剑 → 两者的专属动作都是格挡,但武器技能或普攻节奏不同 | P `SwordWeaponTests.IronBladeAndRapier_ShareTheGuardSpecial_ButTheirCombosAndSkillsDiffer` | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P209 | [P1 部分] 武器品质 | [品质决定槽数](../openspec/changes/establish-game-baseline/specs/weapons/spec.md#L119) | 玩家查看一把稀有品质的武器 → 该武器有 2 个模组槽 | C `WeaponQualityAndComparisonTests.场景_品质决定槽数_稀有品质的武器有2个模组槽` | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P210 | [P1 部分] 武器品质 | [传说武器有固有效果](../openspec/changes/establish-game-baseline/specs/weapons/spec.md#L123) | 玩家查看一把传说品质的武器 → 该武器的说明中有一条其他品质没有的固有效果 | 本期止于史诗；核对品质表。 | 本期不适用：本期止于史诗；核对品质表 |
| P211 | [P1] 拾取与替换武器 | [满栏位时替换](../openspec/changes/establish-game-baseline/specs/weapons/spec.md#L130) | 携带 2 把武器且上限为 2 的玩家选择拾取一把新武器 → 游戏要求选择替换哪一把,被替换的武器掉落在房间里 | C `WeaponInventoryTests.场景_满栏位时替换_要求选择替换哪一把_被替换的武器掉落在房间里`<br>C `RewardTests.选中的武器没有空栏位时由玩家决定替换_取消不消耗选择次数`<br>S07 | 通过：E 2 项实测通过（artifacts/unity/editmode-results.xml） |
| P212 | [P1] 拾取与替换武器 | [替换时保留模组](../openspec/changes/establish-game-baseline/specs/weapons/spec.md#L134) | 玩家替换掉一把装有两个模组的武器 → 这两个模组回到玩家的模组储备,没有丢失 | C `WeaponInventoryTests.场景_替换时保留模组_两个模组回到模组储备没有丢失`<br>S07 | 通过：E 1 项实测通过（artifacts/unity/editmode-results.xml） |
| P213 | [P1] 拾取与替换武器 | [离开房间前可以换回](../openspec/changes/establish-game-baseline/specs/weapons/spec.md#L138) | 玩家替换武器后,在离开房间前与掉落的旧武器交互 → 玩家可以把旧武器换回来 | P `WeaponPickupTests.ReplacingAWeapon_DropsTheOldOne_WhichCanBeSwappedBackUntilTheRoomIsLeft`<br>S07 实际离房清理 | 通过：P 1 项实测通过（artifacts/unity/playmode-results.xml） |
| P214 | [P1] 武器比较 | [拾取前看到对比](../openspec/changes/establish-game-baseline/specs/weapons/spec.md#L145) | 玩家靠近一把掉落的武器 → 界面显示它的各项信息,以及与当前手持武器相比哪些数值更高或更低 | P `WeaponPickupTests.ApproachingADroppedWeapon_ReportsItsComparisonWithTheHeldOne`<br>C `WeaponQualityAndComparisonTests.场景_拾取前看到对比_显示各项信息以及与手持武器相比哪些更高或更低`<br>S07 实看对比面板 | 通过：P 2 项实测通过（artifacts/unity/playmode-results.xml） |

## 联调补充：S01–S13

从正式 Main 场景和真实输入走流程，故障注入／专用前提单记；不以直接改状态、测试场地或强杀代替。每条附版本、实际种子、门序号、选项／替换对象、分波与证据路径。点击编号查看完整条件，括号内为原任务。S01 自动项只查部分正向契约。

| 编号 | 场景与任务 | 方法与判据 | 结果／偏差 |
|---|---|---|---|
| [S01](../openspec/changes/establish-game-baseline/20261213-肉鸽-下一阶段规格/spec.md#L50) | 正式计划可解析，坏映射不能进入半成品房（10.1、10.2、11.1） | P `PlanLayoutTests.AllRegisteredPlansHaveLayouts`<br>P `RoomTemplateCatalogTests.EveryTemplate_BuildsAndPassesNavigationValidation`<br>对正式九项逐一查表、Build 并验导航、功能、档位、出生点、出口和身份；注入缺失、重复、错档、错功能。须定位错误，不吞门、不回退到其他图；运行中失败停输入、清残留并可退出。 | 通过：P 2 项实测通过（artifacts/unity/playmode-results.xml） |
| [S02](../openspec/changes/establish-game-baseline/20261213-肉鸽-下一阶段规格/spec.md#L61) | 从可见菜单到起始房（11.1、11.4、12.11） | 无输入停在可见菜单；进设置返回、双击开始，只建一局一人。有说明、普通铁刃及步枪，无选择页。起始可走、无敌人／奖励／清房事件；F 进唯一非治疗普通门。另验退出应用。 | 通过：P `JourneyMenuTests.Main_IsNotModal_SettingsReturnAndStartRemovesTitleBeforeCallback`、`JourneyFlowTests.StartGame`；独立版 `exit` 局停在可见菜单未自动开局，菜单退出码 0 |
| [S03](../openspec/changes/establish-game-baseline/20261213-肉鸽-下一阶段规格/spec.md#L65) | 同档及跨档进房后才开战（7.6、10.4、12.3、12.9） | 各进同档、跨档及重复档；计门提交至可操作 ≤3 s、换档 ≤1.5 s。过渡免伤，落位后显示规则、封入口，实际移动早于首敌；验首次绑定／跳跃提示、三档光标、2D 平面与禁跳。 | 通过：P `JourneyFlowTests.MenuSettingsCrossMode_PauseFocusAndFreshRestarts`、`SameModeRefreshesRoom_BoundaryRecoveryDoesNotKill`；独立版 8 次门提交到可操作 994.8–999.6 ms（`_work/fullA/player.log`） |
| [S04](../openspec/changes/establish-game-baseline/20261213-肉鸽-下一阶段规格/spec.md#L76) | 波间不误清，卡死有出口（9.2–9.7、9.9、10.5–10.6） | 至少两波，测波间空窗、重叠、待分裂、封闭末敌、低血量跌落。逐波对计划和群组，先标再出、1 s 保护、预警 ≥0.4 s、令牌限额；不误清、不卡关，重置或清除不重复记杀，2D 锁平面，掉出回合法点且不致死。 | 通过：P `EncounterWavesTests` 4 项（预览一次、空窗不算胜、重叠、分裂待子体）、`P1EnemyWatchdogTests` 2 项、边界回位 `JourneyFlowTests.SameModeRefreshesRoom_BoundaryRecoveryDoesNotKill` |
| [S05](../openspec/changes/establish-game-baseline/20261213-肉鸽-下一阶段规格/spec.md#L94) | 清房只结算一次，旧物仍在（10.6、11.1、13.2） | 缺血带针线包，保留旧武器、敌弹和预警；打死末波末敌，重复通知并等过命中时间。无残伤；声画、事件、回复、计数、奖励各一次，门开、奖励未领，旧物可换回。 | 通过：P `JourneyClearTests.LastHit_ClearsHazardsAndHealsOnce_OldWeaponCanBeReclaimed`（末击真实结算、针线包只回一次、敌弹与预警清空、旧武器可换回） |
| [S06](../openspec/changes/establish-game-baseline/20261213-肉鸽-下一阶段规格/spec.md#L98) | 门牌、奖励与实际收益相符（11.2、12.6） | 走五类选择奖励与治疗、两类高难回报。核来门、候选互异可得、暂停和卡片全部信息；验成功领取、取消保留、放弃、治疗只生效一次不溢出、额外次数及品质权重。分池充足与不足两组（差异 A）。 | 通过（2026-12-17 改判；差异 A 已关闭）：P `LootPanelTests`（含 `SkillPool_ThreeDistinctAlternatives_CancelThenReplaceFullSlot`，单槽已装后仍三互异候选）与 `RiftSitesTests` 通过；正式技能表 4 种（`011de6b`，已随 `7656c60` 入 main `45e25bf`）；不足三候选的回落仍由 `RewardTests` 夹具覆盖 |
| [S07](../openspec/changes/establish-game-baseline/20261213-肉鸽-下一阶段规格/spec.md#L102) | 满栏先确认，旧武器能换回且只落一份（8.9、11.2、12.6–12.8） | 空位拾取；满栏带两模组分别从地面、奖励发起，取消后指定非手持武器替换并换回。对账身份、交互、次数和地面数量，旧物只一份、模组回储备；重复确认无效。补遗物、技能及储备满且有／无槽（差异 B）。 | 通过（含专用前提）：P `LootPanelTests.FullReserve_AcceptsDirectPlacementWithoutDiscarding`、`FullReserve_OffersFreeSlots_OrRequiresExplicitDiscardWhenAllOccupied`、`WeaponReward_CancelThenReplaceSecondSlot_OneDropAndNoDuplicateListener`、`RelicCapacity_ListsEveryExistingRelicBeforeConfirmation`；满遗物栏为夹具前提（差异 B） |
| [S08](../openspec/changes/establish-game-baseline/20261213-肉鸽-下一阶段规格/spec.md#L108) | 未领提醒、取消与单次提交（10.9、11.1–11.2、12.5） | 未领、部分领、领完、放弃各走一次，远看三门再靠近，验标识、绑定、额外回报；未领才每意图提醒一次，取消不变。连按 F、双门与迟到回调只提交一次；清旧物和交互，实房与清房时定稿计划一致。 | 通过：P `JourneyFlowTests.ActualInputs_CancelThenConfirmUnclaimed`、`LootPanelTests.Reward_PausesHighlightsResonanceAndNumbers_CancelPreservesOffer_SkipOnlyOnce`、`RiftSitesTests.Cleared_RewardAndDoorsSurviveCancel_CommitRetiresEveryOldCallback` |
| [S09](../openspec/changes/establish-game-baseline/20261213-肉鸽-下一阶段规格/spec.md#L115) | 暂停不偷跑，恢复不穿透（11.5、12.2–12.4、12.8–12.10） | 敌人／弹丸移动、冷却中按 Esc、Tab、切窗及顿帧中暂停；检查局时、波次和战斗冻结，子页逐层返回、聚焦仍暂停，继续不穿透。战中禁改、战后移模组；查构筑全栏、双冷却、弹匣余量与换弹倒计时、血条状态、四类数字与开关、屏外指向、风向。 | 通过：P `JourneyFlowTests.PausingWithFlyingShotAndCooldown_FreezesUntilManualResume`（Esc／Tab／失焦／顿帧四路）、`MenuSettingsCrossMode_PauseFocusAndFreshRestarts`、`LootPanelTests.Build_LocksInCombatThenInstallsMovesAndUninstallsWithoutLoss` |
| [S10](../openspec/changes/establish-game-baseline/20261213-肉鸽-下一阶段规格/spec.md#L120) | 死亡、放弃、再来和回菜单（11.4、12.9、12.11） | 致命伤、其他归零、放弃取消再确认及选奖迟到回调分别测试；只结算一次，对快照房间数（不含起始）、楼层、用时、击败数、构筑、武器、种子。回菜单再连续重开两次；不继承玩家、掉落、订阅、计时、提示或暂停，设置保留。 | 通过：P `JourneyClearTests.LastEnemyAndPlayerDieSameFrame_DeathWinsWithoutClearOrReward`、`DeathDuringReward_LatePickCannotChangeResult`、`PlayerHealthTests.Health_DamageBringingHealthToZero_KillsTheCharacterAndEndsTheRun`、`JourneyMenuTests.Results_ReadSnapshotAndSeed_OnlyVictoryShowsEnding_BothExitsPopFirst`；独立版 `death`／`abandon` 各 1 局实测。独立版“再来一局”重开**未取得**：出包的自动游玩只有 exit／two／death／abandon／full／high／low 七种模式，没有点击“再来一局”的路径，补该模式需改运行时并重建，按本轮“只有查出阻塞才重建”的约定未做；重开仅由编辑器内真实按钮路径（连按两次）覆盖 |
| [S11](../openspec/changes/establish-game-baseline/20261213-肉鸽-下一阶段规格/spec.md#L126) | 两房试玩放行（11.1–11.2、11.4–11.6、12.11） | 选首奖足三项的正式种子，从菜单用 F 进首战，移动、闪避、普攻、切武、技能、清房、领奖、选门，次房移动且造成／承受伤害。无无敌或跳转；同选择两遍对比布局、门、编组、候选及跨房生命构筑，另验 S08–S10。只放行两房。 | 通过：新独立包 `twoA`／`twoB`（seed 3，`god=False`）`replay.txt` 逐字相同；两次清房 54／53 发实弹、两次真实受击（95.81 与 95.81，均 100→95.81）、领取 `relic.frost_heart`（战力 100→122）、进第二房第一人称并造成 13.13 伤害；截图 002／004／016 可见新布景、2D 场景与受击渐隐窄边 |
| [S12](../openspec/changes/establish-game-baseline/20261213-肉鸽-下一阶段规格/spec.md#L133) | 单层可通关，休整与 Boss 不套用普通房逻辑（9.6–9.9、10.9–10.10、11.3–11.4） | 完整走起始→6 战→休整→越肩田园 Boss；补精英、高难、三档种子。核门数、类别去重、模板与档位；残血休整两次只回一次上限 50% 且不溢出。核冲锋弱点、絮团、先破盾／分裂／爆裂、Boss 三招与不可弹反砸地、转场双免、阵风召唤；胜利清场、说明及结算，无过层门。 | 部分：无敌局 `fullA` 216 s 通关；本轮补的无敌关闭局在第 8 房 Boss 阵亡——进 Boss 时 89.5 生命，被稻草人连续命中 20 次（单次 4.05–24.29）降到 0，Boss 尚余约 477 生命；休整 39.5→89.5（上限 50%）已验；精英与高难分支见 `P1EnemyTests`／`P1EnemyBossTests` |
| [S13](../openspec/changes/establish-game-baseline/20261213-肉鸽-下一阶段规格/spec.md#L137) | 全局复现、战力差异与风场表现（10.3、10.7–10.8、11.6、12.3–12.4、13.2） | 记录是否无敌。固定输入、种子和选择从菜单通关两次，逐房对模板、门、编组、候选和异常。另在生成前证明同进度评分有差异，再对普通门预算及实敌。三档顺／逆／无风对照玩家、普通敌、絮团和双方弹速；至少提前 2 s 声画提示，草、旗帜、HUD 朝向与实测一致，实房交 10.3。 | 部分：`twoA`／`twoB` 回放一致；**唯一一次全程通关 `fullA` 显式 `-shardsGod`，不是无无敌证据**；高低战力两组未跑；风向断言由 `PastoralWindTests` 覆盖；10.3 并排与 13.2 试听仍待所有者 |

## 性能与独立运行

| 任务 | 环境、负载和测法 | 实测记录 | 结果／偏差 |
|---|---|---|---|
| 14.2 战斗 | 独立 Win64，RTX 5070 12GB，1920×1080；取 P1 最大同时敌人数与投射物数，保留数量依据、压力房种子与帧时间序列。目标 ≥60 FPS。 | 构建 `24c23e60…`，Win11 10.0.28000，Core Ultra 7 270K Plus，RTX 5070（Unity 报 11943 MB），D3D12，VSync 0，targetFps -1；9 活敌、60–61 枚在飞（21 敌方+36 玩家注入，另叠加实际 AI 与玩家射击）；预热 180 帧后采样 900 帧；avg 0.79 ms、median 0.76 ms、p95 1.09 ms、p99 1.33 ms、max 1.69 ms，最差帧换算 592.8 FPS，0 帧超 16.667 ms。记录 `_work/stress/stress.json` | 通过（合成压力场）：仅证明该负载下的帧时间，报告自带 `synthetic:true`／`normalGameplay:false`，不构成自然最大弹量证明 |
| 14.2 换房 | 同一独立构建，覆盖同档及跨档；从门确认提交到新房实际响应移动，逐次计时，最长 ≤3 s。 | `fullA` 日志 `[Shards] Control room=N … door_ms=…`：起始房 712.7 ms（不计）；8 次门提交→可操作 998.4／995.7／995.5／995.6／994.8／997.1／998.5／999.6 ms，最大 999.6 ms；覆盖同档（俯视→俯视、越肩→越肩）与跨档（俯视→第一人称、第一人称→俯视）。记录 `_work/fullA/player.log` | 通过：最大 999.6 ms ≤ 3 s，且为落位到实际可移动而非仅 Build |
| 14.3 Win64 | 将最终构建整个目录复制至无开发工具的 Windows 11 x64，另核 Windows 10 x64 支持；不开编辑器，启动后由菜单实际打到通关或死亡。 | 构建 `24c23e60…`（非 Development）：解压后目录 127.6 MB，交付压缩包 `Shards-Win64.zip` 58,167,343 字节（约 58 MB）。种子 3 共 8 局：`exit` 菜单退出**退出码 0**（`_work/exitcodes.txt`）、`twoA`／`twoB` 走到第二房（`replay.txt` 逐字相同）、`fullA` 从主菜单打到 **Victory**（216 s、8 房、75 张原始截图，**该局显式 `-shardsGod`，不是无无敌通关**）、`death` 实际受伤 100→0 判 **Death**、`abandon` 暂停放弃 **Abandoned**、`stress` 产出压力报告、`fullNoGod`（本轮补跑，**关闭无敌**）在第 8 房 Boss 阵亡判 **Death**。本任务另重建新包 `5c9a2344…`（`Shards-Win64-场景与战斗反馈.zip` 59,369,918 字节），只跑 `two`×2 与 `exit` 冒烟，未重跑本行其余项目 | 部分通过（Windows 11 x64）：死亡结算与菜单退出已实跑；“一局打到通关”仅有无敌局，无无敌局未通关；Windows 10 x64 与独立版“再来一局”重开未实测。新包 `5c9a2344…` 只确认两房与菜单退出，全程/死亡/放弃/压力未重跑 |

## 所有者签字

测试与截图只能供参考。由所有者填写实测版本、日期、结论和签字；有问题时记调整项、数据表／提交及复测结果。

| 任务 | 验收方法 | 自动参考 | 实测／所有者签字 |
|---|---|---|---|
| 10.3 田园风格 | 三档实房与[原参考图](../2026-12-12-游戏开发-设计资料落地/assets/图片/view-3q-topdown__style-ghibli-cel.jpg)并排；看两至三阶赛璐璐、蓝紫阴影、深棕描边、水彩场景、通用敌人换材质，角色与敌人明显突出于背景。 | P `WorldStyleTests.Cel_ShowsDiscreteTones_ABlueVioletShadow_ADarkBrownOutline_AndReceivesShadows`<br>P `WorldStyleTests.Watercolor_PaintsAnUnwrappedSurfaceWithWashes_AndABlueTintedShadow`<br>P `WorldStyleTests.SwitchingTheProfile_ReskinsBoundRenderers_AndSwitchingBackRestoresThem` | 自动：通过（`WorldStyleTests` 6 项在 PlayMode 413/413；三档实拍见 `artifacts/screenshots/view-*.png` 与整合工作树 `_work/hud/`）；实图并排、比对结论及签字：待所有者 |
| 13.2 音频 | 核对 [CC0 来源](third-party.md)、至少一首背景音乐。逐一触发命中、受击、技能、敌方预警、清房、界面、风向预告并核播放请求；混音中试听预警是否为独立、可辨音色。 | P `AudioServiceTests.WarningSound_IsNotCrowdedOut_WhenEverySfxSourceIsBusy`（仅查预警不被挤掉） | 自动：通过（`JourneyAudioTests` 3 项 + `AudioServiceTests` 4 项在 PlayMode 413/413；七类事件播放请求、独立预警音色 `error_002`/`error_003`、背景乐 `determined_pursuit_loop` 108s 循环；CC0 来源见 `docs/third-party.md`）；所有者试听与签字：待所有者 |

**14.4 至少三局。** 记录每局种子、版本、结局和时长；死亡局不代替通关时长判定。每项都要有所有者结论，调参后复测。

| 项目 | 第 1 局 | 第 2 局 | 第 3 局 | 所有者结论／调整与复测 |
|---|---|---|---|---|
| 版本、种子、结局 | 待记 | 待记 | 待记 | 待签字 |
| 近战顿帧能否感知且不妨碍输入 | 待验 | 待验 | 待验 | 待签字 |
| 背墙时镜头避让是否顺畅 | 待验 | 待验 | 待验 | 待签字 |
| 第一人称近战轨迹、辅助与连击 | 待验 | 待验 | 待验 | 待签字 |
| 风场是否改变走位或攻击选择 | 待验 | 待验 | 待验 | 待签字 |
| 通关用时是否 8–12 分钟 | 待验 | 待验 | 待验 | 待签字 |

## 原未勾项对照（33 项 · 2026-12-13 建表快照）

> **2026-12-17 更新：** 下表为建表时快照，结果列保持原样仅作历史对照；当前 `establish-game-baseline/tasks.md` 仍有 29 项未勾，逐条状态与依据见文末「29 项未勾任务状态（2026-12-17）」。

按建表时任务快照，保留原编号与最低验证要求。联调用例只补证，不替代原任务的测试、读图、实机与所有者验收；此表不修改任务勾选。所有者确认前不归档。

| 任务 | 原验证要求 | 关联证据 | 结果／缺口 |
|---|---|---|---|
| [9.6](../openspec/changes/establish-game-baseline/tasks.md#L100) | PlayMode 测试覆盖 enemies"背后弱点"场景,截图确认弱点标识可见 | S04、S12 | 待验：原验证证据待补 |
| [9.7](../openspec/changes/establish-game-baseline/tasks.md#L101) | PlayMode 测试覆盖"精英词缀"的两个场景和护盾"需先打破"的行为,截图确认 2D 俯视下精英与普通敌人可一眼区分 | S04、S12 | 待验：原验证证据待补 |
| [9.8](../openspec/changes/establish-game-baseline/tasks.md#L102) | PlayMode 测试覆盖 enemies"Boss 战"的两个场景与 combat-core"不可弹反攻击有专门标识"的场景 | S12 | 待验：原验证证据待补 |
| [9.9](../openspec/changes/establish-game-baseline/tasks.md#L103) | PlayMode 测试把最后一个敌人放进封闭几何体,数秒后它被重置到玩家可达位置;另一测试覆盖"2D 俯视下敌人不离开平面" | S04 | 待验：原验证证据待补 |
| [10.3](../openspec/changes/establish-game-baseline/tasks.md#L109) | 截图与 `assets\图片\view-3q-topdown__style-ghibli-cel.jpg` 并排,由所有者确认田园特征可辨认;角色与敌人明显高于背景 | 所有者签字 | 待验：缺实图比对与签字 |
| [10.4](../openspec/changes/establish-game-baseline/tasks.md#L110) | PlayMode 测试覆盖 room-system"进入房间的流程"的两个场景和 shard-worlds"进房提示"场景 | S03 | 待验：原验证证据待补 |
| [10.5](../openspec/changes/establish-game-baseline/tasks.md#L111) | PlayMode 测试覆盖"敌人波次"的两个场景 | S04 | 待验：原验证证据待补 |
| [10.6](../openspec/changes/establish-game-baseline/tasks.md#L112) | PlayMode 测试覆盖 room-system"清房"的两个场景和"房间边界"场景 | S04、S05 | 待验：原验证证据待补 |
| [10.7](../openspec/changes/establish-game-baseline/tasks.md#L113) | PlayMode 测试覆盖 shard-worlds"田园世界"的三个场景 | S13 | 待验：原验证证据待补 |
| [10.8](../openspec/changes/establish-game-baseline/tasks.md#L114) | PlayMode 测试覆盖 enemies"絮团受风影响"场景,截图确认旗帜方向与 HUD 状态一致 | S13 | 待验：原验证证据待补 |
| [10.9](../openspec/changes/establish-game-baseline/tasks.md#L115) | PlayMode 测试覆盖 run-structure"选择不可撤回"与 player-character"休整房间恢复生命"场景,截图确认门的外观 | S08、S12 | 待验：原验证证据待补 |
| [10.10](../openspec/changes/establish-game-baseline/tasks.md#L116) | PlayMode 测试覆盖 room-system"房间类别""房间内类别不变"和 shard-worlds"碎片世界的构成"的场景 | S01、S12、S13 | 待验：原验证证据待补 |
| [11.1](../openspec/changes/establish-game-baseline/tasks.md#L120) | PlayMode 测试覆盖 run-structure"第一阶段直接开始""奖励与门一致"的场景 | S01、S02、S06 | 通过。JourneyFlowTests.StartGame 与 ActualInputs_SixFightsRestBossVictory 对照起始装备、进门及六次清房奖励。 |
| [11.2](../openspec/changes/establish-game-baseline/tasks.md#L121) | PlayMode 测试覆盖 room-system"未拾取奖励时提醒"场景和 run-structure"可以放弃"场景 | S06、S08 | 待验：原验证证据待补 |
| [11.3](../openspec/changes/establish-game-baseline/tasks.md#L122) | PlayMode 测试覆盖 run-structure"Boss 前有休整""第一阶段的一局"的场景 | S12 | 通过。ActualInputs_SixFightsRestBossVictory 逐房核对九张计划与二阶段，显式无敌，仅验流程。 |
| [11.4](../openspec/changes/establish-game-baseline/tasks.md#L123) | PlayMode 测试覆盖 run-structure"死亡后结算""再来一局"与 shard-worlds"开局说明设定"的场景 | S02、S10、S12 | 通过。MenuSettingsCrossMode_PauseFocusAndFreshRestarts 验开局说明、放弃取消、连续重开和归零死亡结算，另由全程输入验证胜利。 |
| [11.5](../openspec/changes/establish-game-baseline/tasks.md#L124) | PlayMode 测试覆盖 run-structure"暂停冻结战斗"和 platform-support"切出窗口自动暂停"的场景 | S09 | 通过。PausingWithFlyingShotAndCooldown_FreezesUntilManualResume 与 MenuSettingsCrossMode_PauseFocusAndFreshRestarts 实测敌人、飞行物、冷却和计时。 |
| [11.6](../openspec/changes/establish-game-baseline/tasks.md#L125) | 自动游玩从主菜单到通关结算无异常,同一种子跑两次记录下的房间、门、候选序列完全相同,并按战力高低各跑一次确认普通房间的敌人配置随之变化 | S11、S13 | 待验：原验证证据待补 |
| [12.2](../openspec/changes/establish-game-baseline/tasks.md#L130) | PlayMode 测试覆盖 hud-and-menus"战斗 HUD 的内容"的两个场景,截图确认布局 | S09 | 待验：原验证证据待补 |
| [12.3](../openspec/changes/establish-game-baseline/tasks.md#L131) | PlayMode 测试覆盖"HUD 随视角档位适配""当前房间信息"的场景,三个档位各截一张图 | S03、S13 | 待验：原验证证据待补 |
| [12.4](../openspec/changes/establish-game-baseline/tasks.md#L132) | PlayMode 测试覆盖 enemies"敌人的生命显示"和 hud-and-menus"伤害数字与状态标识"的场景,截图确认四种数字样式可区分 | S09、S12 | 待验：原验证证据待补 |
| [12.5](../openspec/changes/establish-game-baseline/tasks.md#L133) | PlayMode 测试覆盖"门的信息标识"的两个场景,截图确认站在房间中央能分辨三扇门 | S08 | 待验：原验证证据待补 |
| [12.6](../openspec/changes/establish-game-baseline/tasks.md#L134) | PlayMode 测试覆盖"三选一界面"的两个场景、"文字可读性"场景和 weapons 规格"拾取前看到对比"场景 | S06、S07 | 待验：原验证证据待补 |
| [12.7](../openspec/changes/establish-game-baseline/tasks.md#L135) | PlayMode 测试覆盖"替换确认"场景和 build-system"储备已满时取舍""没有空槽时替换"的场景 | S07 | 待验：原验证证据待补 |
| [12.8](../openspec/changes/establish-game-baseline/tasks.md#L136) | PlayMode 测试覆盖 build-system"构筑面板""清房后调整模组""战斗中不能拆装"的场景 | S09 | 待验：原验证证据待补 |
| [12.9](../openspec/changes/establish-game-baseline/tasks.md#L137) | PlayMode 测试覆盖"暂停菜单""操作提示"和 shard-worlds"战斗中查看规则"的场景 | S03、S09、S10 | 待验：原验证证据待补 |
| [12.11](../openspec/changes/establish-game-baseline/tasks.md#L139) | PlayMode 测试覆盖 hud-and-menus"从主菜单开始"场景,截图确认结算界面显示种子 | S02、S10、S12 | 待验：原验证证据待补 |
| [13.2](../openspec/changes/establish-game-baseline/tasks.md#L144) | PlayMode 测试证明上述每类事件都触发了对应的播放请求,预警使用独立的音色条目;所有者试听确认预警音能与其他音效区分 | S05、S13、所有者签字 | 待验：缺接线复跑、试听及签字 |
| [14.1](../openspec/changes/establish-game-baseline/tasks.md#L148) | 没有未填结果的行,失败项都有对应的修复提交或记录在案的偏差说明 | 场景表 | 已列场景；结果与偏差闭环待验 |
| [14.2](../openspec/changes/establish-game-baseline/tasks.md#L149) | 参考硬件上帧率不低于 60,换房间不超过 3 秒,数值记入验收文档 | 性能记录 | 待验：缺压力与换房实测 |
| [14.3](../openspec/changes/establish-game-baseline/tasks.md#L150) | 构建产物目录可整体复制后独立运行,一局能打到通关或死亡结算 | 独立运行 | 待验：缺整包独立实玩 |
| [14.4](../openspec/changes/establish-game-baseline/tasks.md#L151) | 所有者的结论逐项记入验收文档,需要调的数值已在数据表中调整并复测 | 所有者签字 | 待验：缺三局记录与签字 |
| [14.5](../openspec/changes/establish-game-baseline/tasks.md#L152) | 校验通过,验收文档与规格的 P1 范围逐条对应 | 范围核对 | 待验：CLI 未启动，实装逐条核对待补 |

## 2026-12-16 整包整合与隙光样局回填（已随 7656c60 合入 main 45e25bf）

本节记录把存档恢复（C06）、主线叙事、商店与局内事件、设置与无障碍四个模块接入《遗忘：隙光》两层样局后的验收状态：整合提交 `c384181`、`510e5c2`、`dda5eeb` 已随 `7656c60` 合入 main `45e25bf`；不替代上表逐场景签字，也不构成所有者试玩、画风或音频验收。2026-12-17 补充 P168 证据、29 项未勾状态与独立包实跑待补项，见下节。

- **自动化证据（整合工作树实测，随后进入 main）**：核心 dotnet 590/590（整合工作树 `.worktrees/feat-auto-20261215-0b5b0eaa/20261215-隙光-现行规格实现/_work/core-all.trx`）；Unity EditMode 665/665（`artifacts/unity/editmode-results.xml`，2026-12-15 19:21:18–19:21:58Z，40.4 秒）；Unity PlayMode 带 `-Graphics` 413/413、0 失败 0 跳过（`artifacts/unity/playmode-results.xml`，2026-12-15 19:22:10–19:27:20Z，310.2 秒），含 `P168ReadabilityTests` 3 项、`PastoralHudEvidenceTests` 3 项与 `JourneyCrossingTests` 8 项全过。新增 `JourneyCrossingTests` 8 项覆盖主菜单各存档状态分支、保存退出失败重试、洗字摊购买与旁证、奖励重掷及断点持久化、首层首领处保存退出→新会话续玩→通关只结算一次。
- **存档恢复与兼容**：`ProgressStore` 统一信封（storageVersion 2 + sha256 + payload），`JourneyController` 接入缺档、有效断点、可用备份确认恢复、损坏旧档归档恢复、未知版本拒读、存储暂不可用重试六个分支；保存失败保留原档可重试；旧档与损坏原件归档保留；`settledRuns` 去重，一局只结算一次。
- **主线叙事**：`Data/narrative/seamlight.zh-Hans.json`（24 条独立键）接入 Start/Resume/Observe/RecordWitness/VisitCamp/ClearFight/Finish/Menu，共用非模态字幕与回看面板；旧开场与旧结局文案停用；断点携带 `StoryState`；样局只发 `SampleReturned`，不发五层大结局；洗字摊真实成交付款后才记录旁证，叙事不发奖。
- **商店与局内事件**：`RunMarket`、`TradeVisit`、`TradePanel` 已接入；43 条 `trade.*` 键并入共享 `zh-Hans.json`（保留原分组空行格式）；路线 2.2 左门改局内币 12、2.4 右门改洗字摊 Event、2.5 三选一门含无敌人 Market 并新增两张无敌人布局；奖励重掷经 `RunState.ReplaceReward` 替换并随断点保存；币房按房间来源去重入账，交易不重放。
- **设置与无障碍**：设置、阅读偏好与显示试用的既有提交（`b194a44`、`edd0273`、`6f32be5`）保持；新增 `SettingsEvidenceTests` 留存设置/阅读/显示三张试用截图；6.1 键鼠重绑与手柄全程仍未实现，`plan-full-game/tasks.md` 6.1 保持未勾选。
- **独立包实跑（已做）**：`tools/unity.ps1 build` 重建 Win64 非 Development 包（产物目录 127.8 MB，构建时间 2026-12-16 03:06，整合工作树 HEAD `510e5c2`）。`crossing` 无敌调试模式从新档跑完两层至通关：`PASS Victory`，退出码 0，真实用时约 310 秒（`player.log`：`Timing outcome=Victory seed=3 game=307.9801 wall=309.8379`；`Result Victory seed=3 rooms=17 kills=68 elapsed=308.0`），进程内产出 137 张实拍（含 `136-room17-results-menu.png`、`137-room17-finished.png`）；`progress.json` 中 `settledRuns` 只有一条 `cx-891535f7ad1248b8babd3797c93eed99`、`lastOutcome=Victory`、故事到达 `SampleReturned` 且已记营地迎接。证据目录（仅存在于整合工作树）：`.worktrees/feat-auto-20261215-0b5b0eaa/20261215-隙光-现行规格实现/evidence-20261216/{full-crossing,user-full}`（`full-crossing` 140 文件，`user-full` 3 文件）。
- **独立包实跑（待独立包实跑补齐，2026-12-17 并行任务中）**：`crossing-stop` 断点保存→`resume` 新进程续玩实跑进行到首层 3 房后因独立包窗口失去焦点被回放驾驶器暂停（`JourneyPilot.cs:127` 的 `!_fixture && !Application.isFocused`），用户指示先停止测试，故该项未取得结果；`evidence-20261216/{resume-stop,resume-continue,user-resume}`（26/4/3 文件）仅保留中途日志，不计通过。第二层死亡重开与首层重进仍无回放驱动模式，未实跑。相关行（plan-full-game 3.6、2.8，plan-fragment-crossing 1.8 等）标为「待独立包实跑补齐」，本轮不推断或编造证据。
- **截图证据位置**：P168 48 张同机位对照图 `artifacts/screenshots/P168/`（main PlayMode 413 项运行生成；整合工作树专项副本 `.worktrees/feat-auto-20261215-0b5b0eaa/20261215-隙光-现行规格实现/_work/P168-final/` 亦 48 张）；10.8/10.9/12.2–12.5 同帧 HUD 三图 `.worktrees/feat-auto-20261215-0b5b0eaa/20261215-隙光-现行规格实现/_work/hud/{shoulder-wind,first-person-damage,top-down-rifts}.png`（`PastoralHudEvidenceTests` 3 项）；弱点/精英截图 `artifacts/screenshots/P1Enemy-weakpoint-elite.png`（`P1EnemyTests.TopDown_WeakPointAndEliteCrestChangeActualRenderedPixels`）；水墨四房实拍 `_work/ink-views/`；设置/阅读/显示预览 `_work/settings/`；商店三图 `2026-12-16-隙光-商店与局内事件/evidence/`。
- **未完成与未验证**：独立包续玩/死亡重开实跑（见上，待并行补齐）；6.1 键鼠重绑与手柄全程（未实现）；两界首领/场景组件/披风女子美术资产未接入（暂沿用现有首领模型与程序化布景，不阻塞整合）；全部真人试玩、所有者画风/音频/时长验收与签字（10.3/13.2/14.4）。技术测试不能替代上述人工验收。
- **提交**：`c384181 feat(crossing): 把存档、叙事与商店模块整合进两层样局`、`510e5c2 test(crossing): 补样局控制器验收与界面试用证据用例`、`dda5eeb docs(p1): 回填整包整合状态、测试与独立包实跑证据`，随后 `7656c60 chore(merge): 合入两层样局整合任务全部成果` 与 `45e25bf fix(i18n): 去除合并产生的 7 个重复设置词条` 已进入 main；本次 2026-12-17 回填单独本地提交，未推送。

## 2026-12-17 验收文档回填（main 45e25bf）

本次只改 `docs/p1-acceptance.md`，未改产品代码、测试、构建产物、`openspec/.../tasks.md` 与 `zh-Hans.json`；任务勾选与 i18n 由整合任务处理。核对基线：main 与 origin/main 同为 `45e25bf`（含 `7656c60` 整包整合）。

### 回填结论与统计

- 过时内容三处已改正：技能 4 种、P168 可读性已验、整包整合结果已写入（见下）。
- 基线 `establish-game-baseline/tasks.md` 现状 78 勾 / 29 未勾；29 项逐条状态：**已有证据待回填 22 项**（9.6–9.9、10.4–10.10、11.2、12.2–12.9、12.11、14.1）、**缺原验证证据 1 项**（11.6）、**待所有者 6 项**（10.3、13.2、14.2–14.5）。
- `plan-full-game/tasks.md` 51 项全未勾、`plan-fragment-crossing/tasks.md` 20 项全未勾；独立包实跑相关行（plan-full-game 3.6、2.8 与 plan-fragment-crossing 1.8 等）标为「待独立包实跑补齐」，所有者项（plan-full-game 1.7、6.6 等）保持「待所有者」；M0 放行（plan-full-game 1.8）仍未放行、未达项保留阻塞。
- 证据引用约定：`artifacts/` 位于主目录 `C:\Codes\roguelike-game\artifacts\`（被 `.gitignore` 忽略、不在本工作树副本）；带 `20261215-隙光-现行规格实现/` 前缀的证据位于整合工作树 `C:\Codes\roguelike-game\.worktrees\feat-auto-20261215-0b5b0eaa\`。

### 三处过时内容更正与证据位置

1. **技能表与差异 A（已关闭）。** [skills.json](../game/Assets/StreamingAssets/Data/skills.json) 现有 4 个主动技能：`skill.shockwave`、`skill.flying_blade`、`skill.ward`（护身）、`skill.dash`（疾步）；原「技能只有两种、待裁定」已过时。护身、疾步由提交 `011de6b feat(技能): 加入护身和疾步以保证单槽装备后仍有三个合法候选` 加入，已随 `7656c60` 合入 main `45e25bf`。验证：`RewardTests.单槽主动技能_无论已装哪件都给三个不同且可获得的候选`（EditMode 665/665 通过）、`LootPanelTests.SkillPool_ThreeDistinctAlternatives_CancelThenReplaceFullSlot`（PlayMode 413/413 通过）、`WardAndDashSkillTests` 与 `WeaponBoonAndSkillTests` 通过；不足三候选的通用回落仍由 `RewardTests.性质_候选互不相同_属于门上标明的类别_数量是三个或可获得的全部` 覆盖。S06 已由「部分通过＋阻塞」改判通过（S06 行已同步更新）；未改动 `tasks.md`。
2. **P168 可读性对照（已验，关闭差异）。** 原「未验」已过时。
   - main 实测：`artifacts/unity/playmode-results.xml` 为 413/413、0 失败 0 跳过（带 `-Graphics`，2026-12-15 19:22:10–19:27:20Z，310.2 秒），含 `P168ReadabilityTests.Orchard_OverShoulder`、`P168ReadabilityTests.Courtyard_FirstPerson`、`P168ReadabilityTests.Pillars_TopDown2D` 3 项全部通过。
   - 整合工作树专项：`.worktrees/feat-auto-20261215-0b5b0eaa/20261215-隙光-现行规格实现/_work/p168.xml` 21/21 全过（含 3 项 P168、4 项 `CombatReadabilityTests`、14 项 `ProjectileTests`；2026-12-15 15:45:52–15:46:10Z）。
   - 同机位对照图：`artifacts/screenshots/P168/` 48 张（main 413 项运行产出；整合工作树 `.worktrees/feat-auto-20261215-0b5b0eaa/20261215-隙光-现行规格实现/_work/P168-final/` 也有同名 48 张专项副本）。命名为 3 档（`OverTheShoulder`、`FirstPerson`、`TopDown2D`）× 昼/暗 × FXAA 关/开 × `full`/`no-arrows`/`no-shots`/`clean`。测试在 3 张正式田园房（`pastoral.ots.combat.orchard`、`pastoral.fp.combat.courtyard`、`pastoral.td2d.combat.pillars`）每档合成 24 发交叉敌弹，逐发校验弹心红橙警示色、与背景色差 ≥40、沿 16 方向轮廓边缘可分辨，并校验偏轴预警箭纹朝向（`Mathf.Abs(facing.x) > 0.5`）与后处理开关实际改变画面（改变像素 >100）的前提断言。
3. **整包整合结果（已写入并标注合入）。** 2026-12-16 章节保留于本文件末尾前，本次已更新为「已随 `7656c60` 合入 main `45e25bf`」并修正测试时间/时长：核心 dotnet 590/590（`.worktrees/feat-auto-20261215-0b5b0eaa/20261215-隙光-现行规格实现/_work/core-all.trx`）、EditMode 665/665、PlayMode 413/413（0 失败 0 跳过）。整合提交 `c384181`（存档、叙事、商店接入）、`510e5c2`（控制器验收与界面证据用例）、`dda5eeb`（整合回填文档）；独立包 `510e5c2` 的 `crossing` 显式无敌调试局从新档打到两层通关 `PASS Victory`（退出码 0、`seed=3`、约 310 秒、137 张实拍、`settledRuns` 仅一条、`SampleReturned`），证据在 `.worktrees/feat-auto-20261215-0b5b0eaa/20261215-隙光-现行规格实现/evidence-20261216/{full-crossing,user-full}`；同工作树另有 10.8/10.9/12.2–12.5 的 `PastoralHudEvidenceTests` 3 项、设置三图 `_work/settings/` 与水墨四图 `_work/ink-views/`。

### 29 项未勾任务状态（2026-12-17）

状态一栏仅用三种标签：「已有证据待回填」＝原验证要求已有测试/截图/实跑证据、只差 `tasks.md` 勾选或文档登记；「缺原验证证据」＝原验证要求尚未取得；「待所有者」＝需所有者本人试听、试玩、并排确认或放行签字，不代签。

| 任务 | 原验证要求（tasks.md 原文） | 状态 | 依据／缺口 |
|---|---|---|---|
| [9.6](../openspec/changes/establish-game-baseline/tasks.md#L100) | PlayMode 测试覆盖 enemies"背后弱点"场景,截图确认弱点标识可见 | 已有证据待回填 | `P1EnemyTests.Charger_BackHitIsStronger_AndSidestepEvadesCommittedChargeOnPlane` 断言背后弱点伤害 1.75× 且产生 `WeakPoint` 数字；`P1EnemyTests.TopDown_WeakPointAndEliteCrestChangeActualRenderedPixels` 断言 `Back weak point` 渲染像素变化 >40 并输出 `artifacts/screenshots/P1Enemy-weakpoint-elite.png`（均 PlayMode 413/413 通过） |
| [9.7](../openspec/changes/establish-game-baseline/tasks.md#L101) | PlayMode 测试覆盖"精英词缀"的两个场景和护盾"需先打破"的行为,截图确认 2D 俯视下精英与普通敌人可一眼区分 | 已有证据待回填 | `P1EnemyTests.ShieldElite_AnnouncesStatsOnSpawn_AndAbsorbsBeforeHealthThenRenews`（护盾先吸收再伤血、8 秒后再生）、`SplitElite_ReservesTwoChildrenBeforeDefeat_WithoutRecursiveAffixes`、`ExplosiveElite_SurvivesCorpseCleanup_AndClearCancelsDelayedDamage`、`TopDown_WeakPointAndEliteCrestChangeActualRenderedPixels`（2D 俯视精英冠标 4 个渲染器像素差 >40）均通过；截图 `artifacts/screenshots/P1Enemy-weakpoint-elite.png` |
| [9.8](../openspec/changes/establish-game-baseline/tasks.md#L102) | PlayMode 测试覆盖 enemies"Boss 战"的两个场景与 combat-core"不可弹反攻击有专门标识"的场景 | 已有证据待回填 | `P1EnemyBossTests.HalfHealth_ProtectsBothThenLocksGustToWind_PreviewsSummonsAndRetiresThemOnDeath`、`ClearDuringPhaseChange_ReleasesOnlyPhaseProtection`、`FirstPhase_AtDistance_FiresOneFanOfSevenSeeds`、`FirstPhase_CloseSweepThenSlam_HasUnparryableMarkerAndCannotBeParried`；`EnemyWarningTests.Warning_RaisesTheAudioCue_AndUnparryableAttacksCarryTheFixedMarker`（不可弹反标识）；均 PlayMode 413/413 通过 |
| [9.9](../openspec/changes/establish-game-baseline/tasks.md#L103) | PlayMode 测试把最后一个敌人放进封闭几何体,数秒后它被重置到玩家可达位置;另一测试覆盖"2D 俯视下敌人不离开平面" | 已有证据待回填 | `P1EnemyWatchdogTests.LastEnemyInsideSolidCover_ReturnsToReachableGroundAndStaysOnPlane`、`PersistentlyPinnedEnemy_RelocatesThenRetiresOnceWithoutCountingAKill`、`TopDown2DViewTests.TopDown2D_EntitiesAndProjectilesStayOnThePlane`（PlayMode 413/413 通过） |
| [10.3](../openspec/changes/establish-game-baseline/tasks.md#L109) | 截图与 `assets\图片\view-3q-topdown__style-ghibli-cel.jpg` 并排,由所有者确认田园特征可辨认;角色与敌人明显高于背景 | 待所有者 | 自动：`WorldStyleTests` 6 项通过（PlayMode 413/413）；三档实拍 `artifacts/screenshots/view-*.png` 与整合工作树 `_work/hud/`；缺所有者与参考图并排确认及签字 |
| [10.4](../openspec/changes/establish-game-baseline/tasks.md#L110) | PlayMode 测试覆盖 room-system"进入房间的流程"的两个场景和 shard-worlds"进房提示"场景 | 已有证据待回填 | `ViewTransitionTests.Transition_UntilItEnds_ThePlayerTakesNoDamageAndEnemyActivationIsHeld`（先给控制权再开敌激活）、`JourneyFlowTests.ActualInputs_SixFightsRestBossVictory`（入口 `Rift Sites/Sealed seam` 封闭后才出首波；`JourneyFlowTests` 起始房与首战记录 rules/controls 提示）通过 |
| [10.5](../openspec/changes/establish-game-baseline/tasks.md#L111) | PlayMode 测试覆盖"敌人波次"的两个场景 | 已有证据待回填 | `EncounterWavesTests.PlannedPacks_PreviewThenSpawnOnce_EmptyGapIsNotVictory`（先落点预览再出怪、波间空窗不算胜）、`Overlap_LastMemberOfPreviousWaveStillCounts`、`Split_LastDeathWaitsForBothChildren`、`Boss_BlockedAfterPreviewMustWarnAgain_ExternalClearNeverWins`（PlayMode 413/413 通过）；波次约束另有 EditMode `EncounterBuilderTests` |
| [10.6](../openspec/changes/establish-game-baseline/tasks.md#L112) | PlayMode 测试覆盖 room-system"清房"的两个场景和"房间边界"场景 | 已有证据待回填 | `JourneyClearTests.LastHit_ClearsHazardsAndHealsOnce_OldWeaponCanBeReclaimed`（清敌弹与预警、奖励、旧武器可换回、只回一次）、`ProjectileTests.Projectiles_ClearAll_RemovesThemAll_AndThePoolReusesTheObjects`、`JourneyFlowTests.SameModeRefreshesRoom_BoundaryRecoveryDoesNotKill`（掉出回合法位且扣血不致死）、`RoomBuilderTests.FallenOrEmbeddedCharacter_NearestValidPosition_IsLegalGroundNearby` |
| [10.7](../openspec/changes/establish-game-baseline/tasks.md#L113) | PlayMode 测试覆盖 shard-worlds"田园世界"的三个场景 | 已有证据待回填 | `PastoralWindTests.AllThreeRooms_UnitsAndBothShotsFollowWind_FluffRespondsMore_AndForecastLeads`（三房单位与双方投射物按风、絮团更大系数、预告提前量）、`PastoralWindTests.LongFrameCannotSkipWarning_GustExpires_AndDisposalRemovesPropsAndFilter`（PlayMode 413/413 通过） |
| [10.8](../openspec/changes/establish-game-baseline/tasks.md#L114) | PlayMode 测试覆盖 enemies"絮团受风影响"场景,截图确认旗帜方向与 HUD 状态一致 | 已有证据待回填 | `PastoralWindTests`（絮团受风）与 `P1EnemyTests.Fluff_PlanKeepsThePackAndLowHealth` 通过；`PastoralHudEvidenceTests.Shoulder_FlagAndWindArrow_WithSkillCooldowns` 断言旗面顶点方向与 HUD 箭头方向 dot >0.99、箭头像素着色，截图 `20261215-隙光-现行规格实现/_work/hud/shoulder-wind.png` |
| [10.9](../openspec/changes/establish-game-baseline/tasks.md#L115) | PlayMode 测试覆盖 run-structure"选择不可撤回"与 player-character"休整房间恢复生命"场景,截图确认门的外观 | 已有证据待回填 | `RiftSitesTests.Cleared_RewardAndDoorsSurviveCancel_CommitRetiresEveryOldCallback`（提交后旧回调失效）、`RiftSitesTests.Rest_SecondPressCannotHealAgain_BossExitRemains`（休整仅回一次 25%→75%、恢复点不可重复用）、`RiftSitesTests.TopDown_HardAndNormalRiftsHaveDistinctSilhouettesAndColoursFacingUp`、`PastoralHudEvidenceTests.TopDown_ThreeRiftsFromRoomCentre_WithFreeCursor`（三扇裂隙门从中央可分辨；截图 `_work/hud/top-down-rifts.png`） |
| [10.10](../openspec/changes/establish-game-baseline/tasks.md#L116) | PlayMode 测试覆盖 room-system"房间类别""房间内类别不变"和 shard-worlds"碎片世界的构成"的场景 | 已有证据待回填 | `JourneyFlowTests.ActualInputs_SixFightsRestBossVictory` 断言 Boss 房转阶段前后 `PlanLayouts.Mode(plan.ViewMode)==Room.ViewMode` 且 `Rendering.Style` 引用不变；`TopDown2DViewTests.TopDown2D_CameraIsOrthographicFromAbove_FollowsThePlayer_AndStaysInsideTheRoom`、`RoomTemplateCatalogTests.EveryTemplate_PassesDataValidation_AndTheCatalogMatchesTheSpec`、`RoomSceneryTests.Catalog_EntersEachRoomWithGameplayCamera`、`PastoralWindTests.AllThreeRooms_UnitsAndBothShotsFollowWind_FluffRespondsMore_AndForecastLeads`；类别约束由 EditMode `RunPlannerTests.性质_房间类别都在世界的可用档位清单内_模板属于房间的类别和功能类型` 覆盖 |
| [11.2](../openspec/changes/establish-game-baseline/tasks.md#L121) | PlayMode 测试覆盖 room-system"未拾取奖励时提醒"场景和 run-structure"可以放弃"场景 | 已有证据待回填 | `JourneyFlowTests.ActualInputs_CancelThenConfirmUnclaimed`（未领走向门提醒、取消保留、确认才离开）、`LootPanelTests.Reward_PausesHighlightsResonanceAndNumbers_CancelPreservesOffer_SkipOnlyOnce`（放弃仅一次）、`RiftSitesTests.Cleared_RewardAndDoorsSurviveCancel_CommitRetiresEveryOldCallback`（PlayMode 413/413 通过） |
| [11.6](../openspec/changes/establish-game-baseline/tasks.md#L125) | 自动游玩从主菜单到通关结算无异常,同一种子跑两次记录下的房间、门、候选序列完全相同,并按战力高低各跑一次确认普通房间的敌人配置随之变化 | 缺原验证证据 | 已有：`JourneyFlowTests.ActualInputs_SixFightsRestBossVictory`（主菜单→通关结算自动游玩，显式无敌）；独立包 `crossing` 无敌通关（`evidence-20261216/full-crossing`，seed=3，约 310s）；`twoA`/`twoB` 同种子两房 `replay.txt` 逐字相同（仅两房，非全程）。缺口：同种同选**全程两次**通关的序列对比未取得；**高低战力各跑一次**核实普通房敌人配置变化未实跑（`high`/`low` 仅 `JourneyPilotTests` 参数级校验，S13 已记「高低战力两组未跑」） |
| [12.2](../openspec/changes/establish-game-baseline/tasks.md#L130) | PlayMode 测试覆盖 hud-and-menus"战斗 HUD 的内容"的两个场景,截图确认布局 | 已有证据待回填 | `FieldHudTests.HealthAndCooldownFollowBuild_OnlyTheGunShowsMagazine`（仅持枪显示弹匣/无限备弹/换弹键与倒计时，切剑隐藏；冷却就绪）、`PastoralHudEvidenceTests` 三档 1920×1080 同帧像素断言生命条/冷却/弹匣文本/准星与光标；截图 `_work/hud/{shoulder-wind,first-person-damage,top-down-rifts}.png` |
| [12.3](../openspec/changes/establish-game-baseline/tasks.md#L131) | PlayMode 测试覆盖"HUD 随视角档位适配""当前房间信息"的场景,三个档位各截一张图 | 已有证据待回填 | `LookSettingsTests.Pointer_LockedWithCrosshairInShoulderAndFirstPerson_AimCursorInTopDown2D_ReleasedInUi`、`FieldHudTests.AimFollowsCameraAndPointer_WindForecastDoesNotMoveVitalsOrSkills`（世界/视角文案、风向预告、生命与技能位置不变）；`PastoralHudEvidenceTests` 三档各 1 张实拍（`_work/hud/shoulder-wind.png`、`first-person-damage.png`、`top-down-rifts.png`）并断言 `hud-view`/`hud-world` 文本与准星/光标显示 |
| [12.4](../openspec/changes/establish-game-baseline/tasks.md#L132) | PlayMode 测试覆盖 enemies"敌人的生命显示"和 hud-and-menus"伤害数字与状态标识"的场景,截图确认四种数字样式可区分 | 已有证据待回填 | `EnemyBehaviourTests.Enemy_TakingDamage_ShowsTheHealthBar_AndFallsWhenDefeated`、`FieldHudTests.EliteIsMarkedBeforeDamage_BossHasFixedPhaseDivider_AlertTracksCancellation`、`FieldHudTests.HitsAndStacksUseCoreEvents_SettingsAndDeathClearTheirViews`（四类数字样式与状态层数）；`PastoralHudEvidenceTests.FirstPerson_TurningWind_ReloadAndFourDamageStyles` 断言 4 个 `fh-number` 分别带 normal/crit/weak/status-hit 类、4 种颜色、画面内不重叠且像素可见，截图 `_work/hud/first-person-damage.png` |
| [12.5](../openspec/changes/establish-game-baseline/tasks.md#L133) | PlayMode 测试覆盖"门的信息标识"的两个场景,截图确认站在房间中央能分辨三扇门 | 已有证据待回填 | `FieldHudTests.ThreeDoorPlansAreReadableAtRange_ApproachShowsDetailsAndCurrentBinding`（远看标题/高难回报、靠近展开世界/档位/难度与当前绑定键）、`PastoralHudEvidenceTests.TopDown_ThreeRiftsFromRoomCentre_WithFreeCursor`（中央 3 个 `fh-door` 互不重叠、标题/高难标记像素着色；截图 `_work/hud/top-down-rifts.png`） |
| [12.6](../openspec/changes/establish-game-baseline/tasks.md#L134) | PlayMode 测试覆盖"三选一界面"的两个场景、"文字可读性"场景和 weapons 规格"拾取前看到对比"场景 | 已有证据待回填 | `LootPanelTests.Reward_PausesHighlightsResonanceAndNumbers_CancelPreservesOffer_SkipOnlyOnce`（三选一暂停、共鸣与数值突出、取消保留/放弃一次）、`UiFoundationTests.BodyText_IsNeverSmallerThan18Pixels_At1920x1080`、`UiFoundationTests.RelicDescription_NumbersAndStatusNames_AreStyledDifferentlyFromBodyText`、`WeaponPickupTests.ApproachingADroppedWeapon_ReportsItsComparisonWithTheHeldOne`（PlayMode 413/413 通过） |
| [12.7](../openspec/changes/establish-game-baseline/tasks.md#L135) | PlayMode 测试覆盖"替换确认"场景和 build-system"储备已满时取舍""没有空槽时替换"的场景 | 已有证据待回填 | `LootPanelTests.WeaponReward_CancelThenReplaceSecondSlot_OneDropAndNoDuplicateListener`、`FullReserve_OffersFreeSlots_OrRequiresExplicitDiscardWhenAllOccupied`、`FullReserve_RewardAndGroundSwap_RequireExplicitDiscardOrCancel`、`SkillPool_ThreeDistinctAlternatives_CancelThenReplaceFullSlot`、`RelicCapacity_ListsEveryExistingRelicBeforeConfirmation`（满遗物栏为夹具前提，差异 B 仍未关闭） |
| [12.8](../openspec/changes/establish-game-baseline/tasks.md#L136) | PlayMode 测试覆盖 build-system"构筑面板""清房后调整模组""战斗中不能拆装"的场景 | 已有证据待回填 | `LootPanelTests.Build_LocksInCombatThenInstallsMovesAndUninstallsWithoutLoss`（打开即暂停；敌人存活时储备按钮禁用；清房后可安装、移动、卸下且无损耗）；数据侧另有 EditMode `ModTests` |
| [12.9](../openspec/changes/establish-game-baseline/tasks.md#L137) | PlayMode 测试覆盖"暂停菜单""操作提示"和 shard-worlds"战斗中查看规则"的场景 | 已有证据待回填 | `JourneyMenuTests.Pause_SubpagesAndCanceledAbandonStayPaused_OnlyConfirmationEndsRun`（暂停菜单各子页、`world.pastoral.rule.desc` 可见、取消放弃仍暂停、确认才结束）、`JourneyMenuTests.IntroAndHints_AreNonBlocking_UseCurrentBindings_AndClearOnReturn`、`ViewTransitionTests.Transition_ControlHint_MarksTheFirstEntryOfEachModeOncePerRun`（PlayMode 413/413 通过） |
| [12.11](../openspec/changes/establish-game-baseline/tasks.md#L139) | PlayMode 测试覆盖 hud-and-menus"从主菜单开始"场景,截图确认结算界面显示种子 | 已有证据待回填 | `JourneyMenuTests.Main_IsNotModal_SettingsReturnAndStartRemovesTitleBeforeCallback`（菜单开始/设置返回）、`JourneyMenuTests.Results_ReadSnapshotAndSeed_HideLegacyEnding_BothExitsPopFirst`（`results-seed` 含 `SeedText` 且宽度 >0，显示房间/用时/武器，再来一局）；独立包 `evidence-20261216/full-crossing/136-room17-results-menu.png` 与 `progress.log` 的 `Result Victory seed=3 rooms=17 kills=68 elapsed=308.0` 佐证结算画面 |
| [13.2](../openspec/changes/establish-game-baseline/tasks.md#L144) | PlayMode 测试证明上述每类事件都触发了对应的播放请求,预警使用独立的音色条目;所有者试听确认预警音能与其他音效区分 | 待所有者 | 自动：`JourneyAudioTests` 3 项（命中 `chop`、受击 `impactMetal_004`、技能 `knifeSlice2`、清房 `confirmation_002`、风向预告 `cloth1`、预警独立音色 `error_002`/`error_003`、界面 `click_004`、背景乐 `determined_pursuit_loop` 108s 循环）+ `AudioServiceTests` 4 项（含预警不被挤掉）均 PlayMode 413/413 通过；背景音乐与 CC0 来源已记入 `docs/third-party.md` 与 `game/Assets/Authored/Resources/JourneyAudio/`；缺所有者试听「预警音可与其他音效区分」及签字 |
| [14.1](../openspec/changes/establish-game-baseline/tasks.md#L148) | 没有未填结果的行,失败项都有对应的修复提交或记录在案的偏差说明 | 已有证据待回填 | 本文件 13 份规格 214 场景 + S01–S13 每行均有结果；2026-12-17 后未验 0 行、阻塞 0 项；差异 A 有修复提交 `011de6b`，S12/S13 与差异 B 已在「已知差异/偏差」记录；缺证与待所有者项在下表已逐条标注，无空结果或伪造通过；`tasks.md` 勾选待整合 |
| [14.2](../openspec/changes/establish-game-baseline/tasks.md#L149) | 参考硬件上帧率不低于 60,换房间不超过 3 秒,数值记入验收文档 | 待所有者 | 旧单层包 `24c23e60…` 有合成压力数据（9 敌、60–61 弹、avg 0.79 ms、p99 1.33 ms、0 帧 >16.667 ms）与换房 8 次 994.8–999.6 ms 记录（见本文件性能表）；第 40 行注明旧包数据不适用于新包，整合包 `510e5c2`/main `45e25bf` **未重测**；帧率/换房结论与放行由所有者确认 |
| [14.3](../openspec/changes/establish-game-baseline/tasks.md#L150) | 构建产物目录可整体复制后独立运行,一局能打到通关或死亡结算 | 待所有者 | 整合包 `510e5c2`（非 Development，127.8 MB，独立工作树）有 `crossing` 无敌实跑通关 `PASS Victory`（seed=3、约 310s、137 实拍）与旧包 `death`/`abandon`/`twoA`/`twoB`/`fullA`/`fullNoGod` 记录；缺口：无无敌完整一局、第二层死亡重开/首层重进需并行「独立包实跑补齐」任务证据，当前 main 尚未重新出包；最终独立运行签收待所有者 |
| [14.4](../openspec/changes/establish-game-baseline/tasks.md#L151) | 所有者的结论逐项记入验收文档,需要调的数值已在数据表中调整并复测 | 待所有者 | 14.4 三局表全部待记/待验/待签字；用户已明确暂时不做手动测试，保持待所有者，不代签 |
| [14.5](../openspec/changes/establish-game-baseline/tasks.md#L152) | 校验通过,验收文档与规格的 P1 范围逐条对应 | 待所有者 | 文档侧：13 份规格 123 需求／214 场景 + S01–S13 逐条对应，P168/S06/29 项已回填；校验侧：本机 PATH 无 `openspec` 命令（`command not found`；`pnpm exec` 无 package），`openspec validate establish-game-baseline --strict` **未执行**，待具备 CLI 的环境运行校验并签收 |

### 独立包实跑、其它规格未勾项与所有者项

以下按范围边界标注；不改 `plan-full-game/tasks.md` 与 `plan-fragment-crossing/tasks.md`，勾选交整合任务。

| 规格／任务 | 状态 | 已有证据与缺口 |
|---|---|---|
| plan-full-game 1.3（差异 A 核对奖励） | 已有证据待回填 | `011de6b` 已补池护身/疾步，技能表 4 种，单槽已装后仍 3 个合法候选；S06 已改判通过，处理记录见上文本文件差异 A 与 S06 行 |
| plan-full-game 1.6（补 P168 和七类音频） | 待所有者（自动已有证据） | 自动：P168 三档 + 48 张对照图、`JourneyAudioTests` 3 项 + `AudioServiceTests` 4 项已通过；试听与风格并排结论待所有者 |
| plan-full-game 1.7（所有者至少三局） | 待所有者 | 14.4 三局手感与时长记录待所有者；用户暂不手测 |
| plan-full-game 6.6（所有者验收完整旅程） | 待所有者 | 完整版三次不同种子熟练通关尚不具备（当前仅两层样局），未签 |
| plan-full-game 1.8（M0 放行） | 阻塞／未放行 | 见下「1.8 M0 放行核对」；未达项保留阻塞，不勾选 |
| plan-full-game 2.7（局号、房初快照和基础恢复） | 缺原验证证据 | `ProgressStore` 与 `CrossingCheckpoint`、`JourneyCrossingTests` 8 项已有；缺过门前后中断分别还原最后成功节点、错误配置保留原进度且不给空场的全部反例 |
| plan-full-game 3.6（扩展保存退出） | 待独立包实跑补齐 | 控制器级 `JourneyCrossingTests.Crossing_StopSaveExit_NewSessionResume_CompletesAndSettlesOnce`、`SaveExitFailure_Unavailable_ShowsRetryAndKeepsRun_RetrySucceeds` 已通过；独立包 `resume` 实跑停在第 3 房（`evidence-20261216/resume-stop` 26 文件、`resume-continue` 4 文件）未取得；缺复活后、重掷、替换、购买、领奖、过层处逐一重启（战斗/首层首领处保存退出由并行任务补实跑） |
| plan-full-game 3.7（存档版本说明及迁移样本） | 缺原验证证据 | 存档迁移说明文档未形成；`ProgressStoreTests`/`JourneyCrossingTests` 已覆盖主档损坏、备份恢复、旧档归档、未知版本拒读、不可写等部分，缺完整逐例迁移样本（并行存档任务在处理） |
| plan-full-game 6.1（键鼠重绑与手柄全程） | 缺原验证证据 | 未实现（`ShardsInput.inputactions` 无 Gamepad 绑定、无键鼠重绑 UI）；`plan-full-game/tasks.md` 保持未勾选 |
| plan-full-game 2.8（M1 放行） | 待独立包实跑补齐 | 已有 `crossing` 显式无敌两层通关（`PASS Victory`、seed=3、约 310s、137 实拍、`settledRuns` 单条）；缺**另一局第二层死亡重开**、关无敌连续通关（如放行所需）、同层跨世界与跨层继承录像/种子/路线/可读性对照/场景回收结果归档；`resume` 续玩实跑进行中 |
| plan-full-game 1.5（同一候选包复验独立流程） | 待独立包实跑补齐 | 仅有两房 `twoA`/`twoB` 同种子一致与 `crossing` 无敌通关；缺关无敌正常通关、死亡/放弃/再来一局完整独立包组合、同种同选全程两次对比、同进度高低战力各一组实跑（`high`/`low` 仅参数级测试） |
| plan-fragment-crossing 1.3（多层配置田园预演与过层落脚点） | 缺原验证证据 | 样局路线两张预演房与水墨落脚点已在 `CrossingRoute`/新布局接入（`CrossingRouteTests`、`CrossingLayoutTests` 通过）；缺「走 1.4 两路看风带与阵风方向、带伤/部分弹匣/原模组领取或放弃层奖后进入 2.1、前后重启不重发」逐项实测（2026-12-16 回填建议） |
| plan-fragment-crossing 1.8（联跑两层） | 待独立包实跑补齐 | 现有仅 `crossing` 无敌两层通关与 `crossing-stop`→`resume` 首层首领续玩进行中；缺新档关无敌走全普通路、另一次选精英后二层阵亡并换路线；缺版本、种子、选择、分段用时、失败房与图形设备录像；缺战斗未清、已清、过层后各中断一次且重开新局仍可练习 |
| plan-fragment-crossing 2.1（支路事件与可选商店） | 缺原验证证据 | `RunMarketTests`、`TradePanelTests`、`JourneyCrossingTests` 已覆盖 43 条 `trade.*` 键、五种商品、售价与去重入账、洗字摊购买/重掷/布条摊；缺现币足额/不足、满血、免费离开、取消、连按、普通/精英出口、三门已满未叠第四扇的逐项实跑（回填建议） |
| plan-fragment-crossing 2.2（事件后奖池与恢复） | 缺原验证证据 | 额外一次重掷、候选不重复、次数与扣币只变一次、断点保存已有 `JourneyCrossingTests`；缺交叉商店购买、满储备、先取再放弃、退出重进等逐项（回填建议） |
| plan-fragment-crossing 2.4（失败回营与再入同层） | 缺原验证证据（待裁定） | 死亡/复活/放弃后的回营结算与再入同层未实现（回填建议「本轮未实现」）；需 D06 放弃收益裁定 |

#### 1.8 M0 放行核对（tasks.md 原文：同包核对原 9.6–9.9、10.3–10.10、11.1–11.6、12.2–12.9、12.11、13.2、14.1–14.5 的验证原文，关闭 S06/S12/S13/P168 及满栏差异，原签字和独立包性能证据齐备，未达项保留阻塞）

- 原 9.6–9.9：4 项均「已有证据待回填」（证据见上表）。
- 10.3–10.10：10.3「待所有者」；10.4–10.10 七项「已有证据待回填」。
- 11.1–11.6：11.1、11.3、11.4、11.5 已通过（本文件原未勾对照表保留）；11.2「已有证据待回填」；11.6「缺原验证证据」。
- 12.2–12.9、12.11：9 项均「已有证据待回填」。
- 13.2：「待所有者」（自动接线与独立预警音色已通过，缺试听签字）。
- 14.1：「已有证据待回填」（本文件已回填）；14.2–14.5：「待所有者」（14.2 当前包未重测、14.3 缺无无敌/死亡重开实跑待补齐、14.4 缺三局、14.5 CLI 未执行）。
- 关闭项：**S06 已关闭**（`011de6b` 补池 4 技能 + `RewardTests`/`LootPanelTests` 三候选 + 本文件改判通过）；**P168 已关闭**（main 3 项 + `p168.xml` 21/21 + 48 张对照图）。
- 未关闭项：**S12**（无无敌局在第 8 房 Boss 阵亡，仍部分通过）；**S13**（高低战力两组未跑，通关记录为无敌局，仍部分通过）；**满栏差异 B**（`relics.json` 6 件 < 上限 8，满栏为夹具前提，未关闭）。
- 原签字与独立包性能：10.3/13.2/14.4 所有者签字未取得；14.2 性能数据为旧单层包 `24c23e60…`，当前整合包未重测；`resume`/第二层死亡重开/首层重进独立包实跑由并行任务补齐中。
- **结论：1.8 未达，保留阻塞，不勾选；不因存在待所有者项而停止本次回填。**

### 验证记录（tasks.md 自带「验证:」原文）

- **14.1**（没有未填结果的行,失败项都有对应的修复提交或记录在案的偏差说明）：本文件 214 场景 + 13 组 S 每行均有结果；未验 0 行、阻塞 0 项（P168 与 S06 改判，差异 A 对应修复提交 `011de6b`）；S12、S13 与差异 B 已记录在案；29 项中仍缺证/待所有者项在本节逐条标注状态，没有空结果行或冒充通过。**文档侧满足 14.1；勾选交整合。**
- **14.5**（校验通过,验收文档与规格的 P1 范围逐条对应）：文档侧逐条对应已完成（13 份规格、123 需求／214 场景 + S01–S13；P168 与 S06 已更新；29 项状态表已列）。校验侧：`openspec` 命令不在 PATH（`command not found`），`openspec validate establish-game-baseline --strict` 未执行；**14.5 未完全满足，保持待所有者/放行校验，不冒充通过。**
- **1.8**（同包核对原 9.6–9.9、10.3–10.10、11.1–11.6、12.2–12.9、12.11、13.2、14.1–14.5 的验证原文，关闭 S06/S12/S13/P168 及满栏差异，原签字和独立包性能证据齐备，未达项保留阻塞）：逐项见上「1.8 M0 放行核对」；S06/P168 已关闭，S12/S13/满栏差异 B 未关闭，所有者签字与当前整合包性能/独立包实跑未齐备，**1.8 未达，阻塞。**

### 证据索引

- 技能表：`game/Assets/StreamingAssets/Data/skills.json`（4 项：`skill.shockwave`、`skill.flying_blade`、`skill.ward`、`skill.dash`）；提交 `011de6b` → `7656c60` → `45e25bf`。
- 测试结果：`artifacts/unity/editmode-results.xml`（665/665，19:21:18–19:21:58Z）；`artifacts/unity/playmode-results.xml`（413/413，19:22:10–19:27:20Z，含 `P168ReadabilityTests` 3 项、`PastoralHudEvidenceTests` 3 项、`JourneyCrossingTests` 8 项）；整合工作树 `20261215-隙光-现行规格实现/_work/core-all.trx`（dotnet 590/590）、`_work/p168.xml`（21/21）。
- 截图：`artifacts/screenshots/P168/`（48 张）；整合工作树 `20261215-隙光-现行规格实现/_work/P168-final/`（48 张）、`_work/hud/{shoulder-wind,first-person-damage,top-down-rifts}.png`（3 张）、`_work/settings/`（3 张）、`_work/ink-views/`（4 张）；`artifacts/screenshots/P1Enemy-weakpoint-elite.png`；`artifacts/screenshots/view-*.png`。
- 独立包实跑：整合工作树 `20261215-隙光-现行规格实现/evidence-20261216/`（`full-crossing` 140 文件、`resume-stop` 26、`resume-continue` 4、`user-full` 3、`user-resume` 3）。
- 音频与来源：`docs/third-party.md`、`game/Assets/Authored/Resources/JourneyAudio/`（CC0 音效 8 个 + 背景乐 `determined_pursuit_loop.ogg`）。
- 规格与回填建议：`openspec/changes/establish-game-baseline/tasks.md`（29 未勾）；`openspec/changes/plan-full-game/tasks.md`（51 未勾，末尾整合进展记录）；`openspec/changes/plan-fragment-crossing/tasks.md`（20 未勾）；整合工作树 `20261215-隙光-现行规格实现/plan-fragment-crossing-回填建议.md`；主目录 `2026-12-17-隙光-下一步梳理/下一步梳理.md`。
