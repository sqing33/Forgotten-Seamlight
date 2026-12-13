# 开发环境与规则核心

本文说明仓库的目录布局、如何在 Unity 之外编译和测试规则核心(`Shards.Core`),以及内容数据表放在哪里、怎么校验。Unity 工程的搭建与批处理用法见 `docs/unity-workflow.md`。

## 需要安装的东西

| 工具 | 版本 | 用途 |
|---|---|---|
| .NET SDK | 8.0.x(本机为 8.0.428) | 编译和测试规则核心 |
| Git 与 Git LFS | 2.x / 3.x | 版本管理;模型、贴图、音频、字体走 LFS |
| Unity | 6000.7.0f1 | 游戏工程(任务组 5 起才需要) |

检查 SDK 是否就绪:

```powershell
dotnet --list-sdks
```

输出里应当有一行 `8.0.x`。规则核心的测试第一次运行时要从 nuget.org 下载依赖(Newtonsoft.Json、NUnit 等),需要联网;之后走本机缓存。

## 目录布局

```
roguelike-game/
├─ openspec/                              规格与变更
├─ 2026-12-12-游戏开发-设计资料落地/        历史资料,只读
├─ game/                                  Unity 工程根目录
│  ├─ Assets/
│  │  ├─ Shards/                          运行时代码、编辑器脚本、PlayMode 测试(依赖引擎)
│  │  └─ StreamingAssets/Data/            内容数值表与本地化文本(JSON)
│  │     └─ localization/                 每种语言一个文本表,例如 zh-Hans.json
│  └─ Packages/com.shards.core/           规则核心(嵌入式包,不依赖引擎)
│     ├─ package.json
│     ├─ Runtime/                         源码;Shards.Core.asmdef 关闭了引擎引用
│     └─ Tests/                           单元测试;Shards.Core.Tests.asmdef 仅编辑器
├─ tools/
│  └─ core-dotnet/                        让规则核心在 Unity 之外编译和测试的工程
│     ├─ Shards.Core.sln
│     ├─ Directory.Build.props            C# 9、关闭隐式 using 与可空注解
│     ├─ Shards.Core/                     类库,netstandard2.1
│     ├─ Shards.Core.Tests/               NUnit 测试,net8.0
│     └─ Shards.Core.Tests.UnityCompat/   只编译不运行,按 Unity 的条件再编译一遍测试
└─ docs/                                  开发文档、验收记录、第三方资产许可清单
```

`tools/core-dotnet/` 下的三个工程**不存放源码**:它们用相对路径直接编译 `game/Packages/com.shards.core/` 里的同一批 `.cs` 文件。新增源文件只要放进包的 `Runtime/` 或 `Tests/`(子目录随意),两边都会自动包含,不需要改 csproj。

## 规则核心的边界

`Shards.Core` 只依赖 Newtonsoft.Json,不引用 UnityEngine。它不知道"帧"和"位置":接收"经过了 dt""这次命中的参数是什么",返回结果并发出事件,由游戏层把事件变成画面、声音和场景物体。

因为同一批代码还要在 Unity 6 里编译,写规则核心和它的测试时遵守这些限制:

- 只用 C# 9 的语法;不用 `record` 类型和 `init` 访问器。
- 只用 .NET Standard 2.1 里有的接口;不用 `System.Text.Json`。
- 随机一律用 `Shards.Core.Randomness.Rng`,不用 `System.Random`。
- 测试只用 NUnit 的基础接口:`[Test]`、`[TestCase]`、`[SetUp]`、`Assert.That` / `AreEqual` / `IsTrue` / `Throws` 等;不用 `Assert.Multiple`,不写异步测试。Unity 自带的 NUnit 基于 3.5。

`Shards.Core.Tests.UnityCompat` 工程就是为了提前发现违反最后两条的情况:它把测试源文件按 `netstandard2.1` + NUnit 3.5.0 再编译一遍,用了 Unity 侧没有的接口时会在编译阶段报错。它不能替代在 Unity 的 EditMode 里实际跑一遍(见 `docs/unity-workflow.md`)。

### 模块一览

| 命名空间 | 内容 |
|---|---|
| `Shards.Core.Randomness` | 伪随机数生成器 `Rng`、子种子派生 `SeedDeriver`、一局的随机源 `RunRandom` |
| `Shards.Core.Data` | 内容定义 `ContentDef` 及各表的定义类、`ContentDatabase`、加载 `ContentLoader`、校验 `ContentValidator`、行为注册表 `BehaviorRegistry` |
| `Shards.Core.Localization` | 文本表 `LocalizationTable`、查表 `Localizer`、带分段信息的文本 `LocalizedText` |
| `Shards.Core.Stats` | 属性表 `StatSheet`、带来源的修正器 `StatModifier`、属性标识 `StatIds` |
| `Shards.Core.Weapons` | 武器实例 `WeaponInstance`、武器库存 `WeaponInventory`(携带、切换、拾取与替换)、武器比较 `WeaponComparer` |
| `Shards.Core.Build` | 一局的全部携带物 `PlayerBuild`:模组 `ModLoadout`、遗物、加成、主动技能槽、标签与共鸣 `ResonanceTracker`;"获得—待决定—替换或放弃"流程 `AcquireResult` / `PendingAcquisition`;物品卡片 `ItemCards`;请求事件 `SpawnProjectileRequest` / `AreaEffectRequest`;各物品的行为类 |
| `Shards.Core.Events` | 战斗事件总线 `CombatEventBus`、来源的生效范围 `EffectScope` |
| `Shards.Core.Combat` | 战斗环境 `CombatContext`、战斗单位 `CombatUnit`、命中结算 `HitResolver`、伤害管线 `DamagePipeline`、冷却、状态效果与附魔、韧性与硬直、无敌标记、格挡与弹反、闪避、攻击时间轴 `AttackTimelineDef` / `AttackRunner`、连击 `ComboController`、弹匣 `MagazineState` |
| `Shards.Core.Enemies` | 敌人与 Boss 的定义 `EnemyDef`、词缀定义 `AffixDef` 与词缀规则(护盾量、分裂产生的个体)、敌人实际生效的数值 `EnemyRules.Resolve` / `EnemyStats`、敌人数据的跨表校验 `EnemyDataRules` |
| `Shards.Core.Difficulty` | 难度参数 `DifficultyConfig`、战力评分 `PowerScore`、难度倍率与房间预算与高难门概率 `DifficultyCalculator`、预算式编组器 `EncounterBuilder` 与编组结果 `EncounterPlan`、一站式入口 `EncounterPlanner`、敌人池 `EnemyPool`,以及房间功能类型 `RoomFunction`、难度档 `DifficultyTier`、视角档位 `ViewMode`、房间位置 `RoomPosition` |
| `Shards.Core.Run` | 局编排参数 `RunConfig`、碎片世界 `WorldDef`、房间模板登记 `RoomTemplateDef`、房间类别 `RoomCategory`;局编排器 `RunPlanner` 与门携带的房间计划 `RoomPlan`;奖励候选 `RewardGenerator` 与领取进度 `RewardOffer`;一局的状态 `RunState`、结算数据 `RunResult`、种子的文字形式 `RunSeeds`;局编排数据的跨表校验 `RunDataRules` |

武器与构筑的用法:一局建一个 `PlayerBuild(context, player)`,每帧在 `player.Tick(dt)` 之后调用 `build.Tick(dt)`。武器通过 `build.Weapons` 拾取、切换和出招;物品通过 `build.Acquire(def)` 获得,返回 `NeedsDecision` 时把 `Pending.Candidates` 交给替换确认界面,由玩家选择 `Replace` 或 `Abandon`。敌人出现和清房时设置 `build.EnemiesAlive`(为 true 时不能拆装模组),清房时往总线上发一个 `RoomClearedEvent`,离开房间时调用 `build.LeaveRoom()`。需要在场景里生成东西的效果(子弹、蓄能弹、剑气、分裂弹、飞刃、冲击波、爆炸)都以 `SpawnProjectileRequest` 或 `AreaEffectRequest` 发到总线上,游戏层按缺省优先级订阅并实现,不需要知道是哪件物品引起的。

作用范围的约定:模组的效果加在它所在武器的属性表上(武器的属性表挂在角色的属性表下),所以只影响这一把武器;加成和遗物的效果加在角色这一层,对携带的所有武器生效;共鸣的效果随标签件数生灭。每件物品的修正器、订阅和附魔都记在它自己的 `ItemEffects` 名下,物品被卸下、替换或失效时一并撤销。写新的行为类时只通过行为环境里的 `Effects` 添加效果,不要自己记账。

一局的用法(游戏层的流程控制器):

1. 开局:`var random = new RunRandom(种子)`,用 `random.Combat` 建 `CombatContext`,创建玩家和一份**全新的** `PlayerBuild`,然后 `RunState.Start(content, random, build)`。它按 `run.json` 的 `startingWeapons` 发开局武器,玩家出现在起始房间(`run.CurrentRoom`),`run.Doors` 里是通向第一个房间的那扇门。
2. 门:`run.Doors` 的每一项就是那扇门通向的房间的 `RoomPlan`——功能类型、奖励类别、碎片世界、视角档位、难度档、高难门的额外回报都在上面,门的界面直接读它(名称的本地化键用 `RoomFunctions.NameKey`、`RewardCategories.NameKey`、`ViewModes.NameKey`、`DifficultyTiers.NameKey`、`HardRewardBonuses.NameKey`,世界的名称与规则说明在 `content.Worlds.Get(plan.WorldId)` 上)。
3. 进门:`run.EnterDoor(序号)` 返回要搭建的房间的 `RoomPlan`:按 `TemplateId` 取布局,按 `Encounter.Waves` 出怪,房间内需要可复现的随机时用 `Seed` 建自己的流。没领完的奖励在进门时作废(界面在此之前读 `run.Reward.HasUnclaimed` 提醒一次)。
4. 清房:最后一波敌人被击败后调用 `run.CompleteRoom()`。此时 `run.Reward` 是这个房间的清房奖励,`run.Doors` 是下一次的门。休整房间没有敌人,进门后直接处于"已清空";恢复点用 `run.UseRestPoint()`(只能用一次)。
5. 领奖:三选一的类别用 `run.Reward.Candidates` 展示(`CreateCard(build)` 得到卡片),`Take(序号)` 选择;返回 `NeedsDecision` 时展示替换确认,再调用 `ResolveReplace` / `ResolvePlaceInSlot` / `CancelPending`;`Skip()` 放弃。治疗用 `ClaimHeal()`。
6. 结束:Boss 房间 `CompleteRoom()` 后通关;玩家被击杀时自动以死亡结束(生命因别的原因归零时调用 `run.PlayerDied()`);放弃本局调用 `run.Abandon()`。之后 `run.Result` 是结算数据(到达房间数、用时、击败数、武器与构筑、种子)。"再来一局":新建战斗环境、玩家和构筑,调用 `run.PlayAgain(新种子, 新构筑)`。
7. 每帧(受缩放的游戏时间)调用 `run.Tick(dt)` 累计用时。敌人存活标记 `build.EnemiesAlive` 和清房事件 `RoomClearedEvent` 仍由房间流程维护,`RunState` 不代管。

门是在清房的那一刻按当时的战力生成的,生成之后才领取的奖励不会改变已经生成的门;所以流程里必须在清房时调用 `CompleteRoom()`,不要拖到玩家领完奖之后。

游戏层的基本用法:启动时 `ContentLoader.LoadFromDirectory(数据目录).ThrowIfInvalid()` 得到内容数据;每场战斗建一个 `CombatContext`,从它创建 `CombatUnit`;每帧对每个单位调用 `Tick(受缩放的 dt)`;物理检测确认"这次攻击碰到了这个单位"之后填一份 `HitRequest` 交给 `context.Hits.Resolve`,按返回的 `HitResult` 和总线上的事件做表现。

## 运行规则核心的测试

在仓库根目录执行:

```powershell
dotnet test tools/core-dotnet
```

这条命令会还原依赖、编译三个工程并运行全部单元测试,正常结束时最后一行形如:

```
已通过! - 失败:     0，通过:   150，已跳过:     0，总计:   150，持续时间: 285 ms - Shards.Core.Tests.dll (net8.0)
```

常用变体:

```powershell
# 只编译,不跑测试(包含 Unity 兼容性编译检查)
dotnet build tools/core-dotnet

# 只跑名字里含某段文字的测试(类名或方法名,支持中文)
dotnet test tools/core-dotnet --filter "FullyQualifiedName~RngTests"
dotnet test tools/core-dotnet --filter "Name~回退"

# 列出每个测试的名字和结果
dotnet test tools/core-dotnet --logger "console;verbosity=normal"

# 从干净状态重新编译再测
dotnet clean tools/core-dotnet
dotnet test tools/core-dotnet
```

测试方法用中文命名;对应规格场景的测试名里带有"场景_"加场景标题,便于和 `openspec/` 里的规格逐条对照。

编译产物在各工程的 `bin/` 与 `obj/` 下,已被根目录的 `.gitignore` 忽略。

## 内容数据表

数值在 JSON 里,行为在代码里。全部表放在 `game/Assets/StreamingAssets/Data/`,构建后的版本也从这个目录读取,所以改数值不需要重新编译。

| 文件 | 内容 | 定义类 |
|---|---|---|
| `weapons.json` | 武器(连击、射击与弹匣与换弹、武器技能;品质不写在这里) | `WeaponDef` |
| `tags.json` | 标签及各档共鸣 | `TagDef` |
| `mods.json` | 武器模组 | `ModDef` |
| `relics.json` | 被动遗物 | `RelicDef` |
| `boons.json` | 三选一加成 | `BoonDef` |
| `skills.json` | 角色主动技能 | `SkillDef` |
| `build.json` | 武器与构筑的规则参数(单个对象,不是数组):携带上限、换武时长、各品质的槽数与数值倍率、模组储备与遗物上限、主动技能槽数、稀有度的出现权重 | `BuildConfig` |
| `statuses.json` | 状态效果(燃烧、冰冻、失衡) | `StatusDef` |
| `combat.json` | 战斗调优参数(单个对象,不是数组;所有字段必填) | `CombatConfig` |
| `enemies.json` | 敌人与 Boss:生命、韧性、移动、攻击时间轴(起手即预警时长)、弱点、编组成本、可出现的世界与视角档位、成群提示、精英版本、Boss 阶段表 | `EnemyDef` |
| `affixes.json` | 精英词缀:编组成本、各自的数值、自带的攻击(爆裂的爆炸) | `AffixDef` |
| `difficulty.json` | 动态难度参数(单个对象;所有字段必填):跟随系数与倍率范围、各层各房间位置的预期战力与基准预算、高难门出现的概率、战力评分表、数值倍率的折算与上下限、编组器参数、敌方攻击的预警时长下限 | `DifficultyConfig` |
| `worlds.json` | 碎片世界:名称、专属规则的名称与一句话说明、可用视角档位清单 | `WorldDef` |
| `room_templates.json` | 房间模板的登记项:id、所属的房间类别(世界 × 视角档位)、能用于哪些功能类型。布局由游戏层按同一个 id 提供 | `RoomTemplateDef` |
| `run.json` | 局编排参数(单个对象;所有字段必填):开局武器、各层的战斗类房间数与房间类别池、门的规则、奖励的候选数与类别权重与治疗量与高难回报、休整房间的恢复量 | `RunConfig` |
| `localization/zh-Hans.json` | 简体中文文本表 | `LocalizationTable` |

后续任务会继续往这个目录加表(武器、敌人等),本表随之补充。

规格里写明"起始默认值"的战斗数字(暴击倍率、弹反窗口、闪避无敌时间等)都在 `combat.json` 里,武器与构筑的(携带上限 2、换武 0.25 秒、储备上限 4、遗物上限 8 等)都在 `build.json` 里,动态难度的(跟随系数 0.6、倍率范围 0.75–1.5、Boss 跟随系数 0.3、高难倍率 1.6)都在 `difficulty.json` 里,代码里不写这些数字。每个数字具体在哪、改了之后看什么,见下面的"如何调数值"。

### 一条定义长什么样

每张表是一个 JSON 数组,每个元素是一条定义。键名用小驼峰;写错的键名(未知字段)会被当成错误报出来,而不是被悄悄忽略。

```json
{
  "id": "mod.sample",
  "nameKey": "mod.sample.name",
  "meleeDescKey": "mod.sample.melee",
  "rangedDescKey": "mod.sample.ranged",
  "rarity": "rare",
  "tags": ["tag.fire"],
  "behavior": "mod.sample",
  "values": { "burnChance": 0.25, "everyNthShot": 4 }
}
```

- `id`:稳定的字符串标识,全部表共用一个 id 空间,不能重复。
- `nameKey`、`descKey`:名称与说明的本地化键,文字本身写在文本表里。模组的说明按武器类别分开写:`meleeDescKey`(近战)和 `rangedDescKey`(远程)必填,不用 `descKey`。
- `rarity`:`common`、`rare`、`epic`、`legendary` 之一。
- `tags`:引用 `tags.json` 里的标签 id。
- `behavior`:行为标识,对应规则核心里注册的一个行为类(`CoreBehaviors.RegisterAll`)。
- `values`:数值字段,行为类按名字读取。加成另有 `levels`:每一项是一个等级的数值,项数就是最高等级;标签的每一档共鸣有自己的 `values`。

### 文本表

文本表是"键: 文本"的平铺 JSON 对象,每种语言一个文件。简体中文(`zh-Hans.json`)是基准:其他语言缺某条文本时回退显示简体中文。界面和物品上的所有文字都从这里取,代码和界面文件里不写面向玩家的字面文本。

文本里可以用:

- 参数:`{name}` 或带格式的 `{name:0.0}`、`{chance:0%}`;字面的花括号写成 `{{` 和 `}}`。
- 数值标记:`<num>…</num>`;关键词标记:`<kw>…</kw>`。界面层据此用不同的颜色或字重显示。

```json
{
  "relic.ember.desc": "击杀<kw>燃烧</kw>中的敌人时引发爆炸,造成 <num>{damage}</num> 点伤害"
}
```

### 校验方式

数据表有一套启动校验(`ContentLoader.Load`),检查:

- 文件存在且是合法 JSON,没有未知字段,必填字段齐全;
- `id` 在全部表里唯一;
- 引用的定义存在(例如 `tags` 里的每个标签);
- 用到的本地化键在简体中文文本表里存在;
- `behavior` 已在规则核心注册;
- 各类定义自己的取值规则(例如模组和遗物必须带一到两个标签);
- 行为类需要的数值字段齐全(例如燃烧需要 `tickInterval` 和 `damagePerTick`);
- 说明文本里的每个参数占位符都能在这条定义的 `values`(或它的通用字段)里找到,保证说明里的数字始终来自数据。有多段说明的定义(模组的近战与远程、加成的每一级、标签的每一档共鸣、武器的三种操作)每一段都检查。

物品的说明必须写出全部效果和数值:单元测试会检查模组、遗物、加成、主动技能的每一个数值字段都出现在说明里(只影响表现的飞行速度、判定粗细除外,清单在测试的 `RealContent.PresentationOnlyValues` 里)。

游戏启动时会执行这套校验,有问题就列出全部问题并拒绝启动。同一套校验也是一个单元测试,所以**改完数据表后跑一遍测试就是校验**:

```powershell
dotnet test tools/core-dotnet --filter "Name~正式数据"
```

通过即表示 `game/Assets/StreamingAssets/Data/` 下的数据可用;不通过时,失败信息里逐条列出问题所在的表、定义 id、字段和原因,例如:

```
[DanglingReference] mods / mod.sample . tags[0]:引用的 tag.storm 在表 tags 里不存在
[MissingLocalizationKey] mods / mod.sample . descKey:本地化键 mod.sample.desc 在 zh-Hans 文本表里不存在
```

### 加一张新表

1. 在 `Runtime/Data/` 下写定义类,继承 `ContentDef`;有引用其他表的字段时重写 `CollectReferences`,有额外的本地化键时重写 `CollectLocalizationKeys`,有取值规则时重写 `Validate`。
2. 在 `ContentTables` 里加表名常量,在 `ContentDatabase` 里加一个 `ContentTable<T>` 属性并在构造函数里登记。
3. 在 `game/Assets/StreamingAssets/Data/` 下放对应的 JSON 文件。
4. 跑测试。

## 随机与种子

规则核心自带伪随机数生成器(`Rng`,PCG32),同一个种子在任何平台上给出同一个序列。一局的随机通过 `RunRandom` 使用:

- 房间模板、门、奖励候选、敌人编组各自按"种子 + 用途 + 房间位置 + 选择序号"派生独立的子流(`RunRandom.CreateStream`),结果只取决于种子和玩家的选择路径。局编排器的用法:房间位置是"一局里的第几个房间"(起始房间是 0),选择序号是"通向它的是第几扇门";一次提供的门的构成用 `doors` 流(按玩家所在的房间),每扇门的模板用 `template` 流、敌人编组用 `enemies` 流、清房奖励用 `rewards` 流(都按门通向的房间和门的序号),另有一个 `room` 子种子写在 `RoomPlan.Seed` 上留给游戏层;
- 暴击等战斗内随机走单独的一条流(`RunRandom.Combat`),消耗多少都不影响上面的生成结果。

新写的生成逻辑不要共用一条流,也不要把战斗流用于生成。

## 如何调数值

所有数值都在 `game/Assets/StreamingAssets/Data/` 下的 JSON 里,改完不用重新编译。改完之后跑一遍测试:

```powershell
dotnet test tools/core-dotnet
```

测试在这里有三个作用:**校验**(取值不合规时列出是哪张表的哪个字段)、**守住规格**(规格写明的数字被改掉时,对应场景的测试会失败,提醒你这是在偏离规格)、**守住一致性**(几张表之间互相依赖的数字对不上时会失败,例如评分表和预期战力曲线)。

### 想调什么,改哪里

| 想调的东西 | 文件与字段 | 改完看什么 |
|---|---|---|
| 暴击、弱点、弹反窗口、闪避、受击保护、玩家韧性 | `combat.json` | `Name~场景_` 开头的战斗规则测试;规格数字被改掉时对应场景会失败 |
| 某把武器的伤害、连击时间轴、弹匣与换弹、武器技能 | `weapons.json` | `Name~正式数据`(校验);手感在游戏里试 |
| 某件模组、遗物、加成、主动技能的效果数值 | `mods.json` / `relics.json` / `boons.json` / `skills.json` 的 `values`(加成是 `levels`) | `Name~正式数据`;说明文本里的数字自动跟着变 |
| 共鸣的门槛与效果 | `tags.json` 的 `resonances` | 同上 |
| 武器携带上限、换武时长、各品质的槽数与伤害倍率、模组储备与遗物上限 | `build.json` 的 `weapons` / `mods` / `relics` / `skills` | `Name~武器` / `Name~模组` 等 |
| 稀有度的出现权重(基础、每层增量、精英与高难房间的倍率) | `build.json` 的 `rarityWeights` | `FullyQualifiedName~RarityWeightTests`、`Name~候选的稀有度遵守出现权重` |
| 敌人的生命、韧性、攻击时间轴、编组成本、出现的世界与档位 | `enemies.json`;词缀在 `affixes.json` | `FullyQualifiedName~EnemyDataTests`;预警时长不能低于 `difficulty.json` 的 `enemyRules.minWarning` |
| **难度跟随战力的程度** | `difficulty.json`:`followCoefficient`(普通房间)、`bossFollowCoefficient`(Boss)、`minMultiplier` / `maxMultiplier`(倍率范围)、`hardMultiplier`(高难房间) | `FullyQualifiedName~DifficultyCalculatorTests` |
| **每个房间位置有多难** | `difficulty.json` 的 `layers[].rooms[].baseBudget`(基准预算,按敌人的编组成本花) | `FullyQualifiedName~EncounterBuilderTests` |
| **"正常进度"的战力是多少** | `difficulty.json` 的 `layers[].rooms[].expectedPower` 与 `boss.expectedPower` | `Name~预期战力曲线`(见下一小节) |
| **每件物品值多少战力** | `difficulty.json` 的 `powerScore`:`weapon`(按品质)、`mod`、`relic`、`boonLevel`(每一级)、`skill`、`resonanceTier`(每一档共鸣) | `FullyQualifiedName~PowerScoreTests`、`Name~预期战力曲线` |
| **高难门多容易出现** | `difficulty.json` 的 `hardDoor`:概率 = min(`maxChance`, `baseChance` + `chancePerLead` × 领先幅度),战力不高于预期时为 0 | `Name~高难门` |
| 难度零头折算成生命与伤害的方式和上下限 | `difficulty.json` 的 `statScaling` | `Name~倍率` |
| 一个房间几波、每波几个敌人、精英与词缀的倾向 | `difficulty.json` 的 `encounter` | `FullyQualifiedName~EncounterBuilderTests` |
| 开局带什么武器 | `run.json` 的 `startingWeapons` | `Name~第一阶段直接开始`、`Name~开局携带`(开局战力要等于第一个房间的预期战力) |
| 一层几个战斗类房间、用哪些房间类别 | `run.json` 的 `layers`(`combatRooms` 不能超过难度表里这一层的房间位置数) | `FullyQualifiedName~RunPlannerTests` |
| 每次几扇门、精英门的概率、同一档位最多连续几个房间 | `run.json` 的 `doors` | `FullyQualifiedName~RunPlannerTests` |
| 三选一几个候选、各奖励类别出现在门上的权重、治疗奖励的量、高难房间两种回报的权重与多选件数 | `run.json` 的 `rewards` | `FullyQualifiedName~RewardTests` |
| 休整房间恢复多少生命 | `run.json` 的 `rest.healFraction` | `Name~休整房间恢复生命` |
| 世界可用于哪些视角档位;有哪些房间模板 | `worlds.json`、`room_templates.json` | `Name~模板`、`Name~不允许的组合` |

名称和说明文字在 `localization/zh-Hans.json` 里;说明里的数字用占位符从数据里取,不要把数字直接写进文字。

### 难度参数在哪、是什么意思

动态难度的全部参数都在 `difficulty.json` 一个文件里:

- 难度倍率 = clamp(1 + `followCoefficient` × (战力 ÷ 预期战力 − 1), `minMultiplier`, `maxMultiplier`)。房间预算 = `baseBudget` × 倍率;高难房间固定用 `hardMultiplier`;Boss 用 `bossFollowCoefficient`,只折算成生命与伤害。
- **战力**是 `powerScore` 表里的分值之和:每把携带的武器按品质,每个模组(装着的和储备里的)、每件遗物、加成的每一级、装着的主动技能按稀有度,每个已激活的共鸣按档数。它只读携带的物品,不读生命、属性和战斗过程。
- **预期战力**(`expectedPower`)是"正常推进到这个位置的玩家,在**通向这个房间的门生成的那一刻**的战力"。门在清房时生成,那时刚清完的房间的奖励还没领,所以:
  - 第 1 个房间:开局的携带(两把普通武器 = 2 × `powerScore.weapon.common` = 100);
  - 第 2 个房间:仍然是开局的携带,曲线只比第 1 个略高(校验要求预期战力逐个房间增长);
  - 第 3 个房间起:每个房间比前一个多一件奖励,现在按每件约 20 分;
  - Boss:门在休整房间生成,六件奖励都领了。

  现在的曲线是 100 / 102 / 120 / 140 / 160 / 180,Boss 220。
- 战力高于下一个位置的预期战力时才可能出现高难门,概率由 `hardDoor` 决定。

**评分表和预期战力曲线要一起调。** 改了 `powerScore`、稀有度权重、奖励类别权重、候选数或开局武器,"正常进度"的战力就变了。校准测试会模拟几百局(随机领奖的玩家和总是挑稀有度最高的玩家),要求每个位置的预期战力落在这两种玩家的平均战力之间:

```powershell
dotnet test tools/core-dotnet --filter "Name~预期战力曲线" --logger "console;verbosity=detailed"
```

输出里有一张实测表(每个位置上两种玩家的平均战力);失败信息也会写明是哪个位置、实测是多少。把 `expectedPower` 改到两者之间即可。开局战力与第一个房间的预期战力是否相等由 `Name~开局携带两把普通武器` 检查。

### 走一遍:改一个参数,看测试怎么变

下面三个例子都在 2026-12-13 实测过,结果与文中写的一致,可以照着做一遍再改回去。

1. 把 `difficulty.json` 的 `followCoefficient` 从 `0.6` 改成 `0.5`:

   ```powershell
   dotnet test tools/core-dotnet --filter "Name~场景_战力领先时难度上调但不追平"
   ```

   改之前 6 个用例通过;改之后全部失败,`Expected: 1.3 … But was: 1.25`——战力领先 50% 时难度只上调了 25%。这是规格给出的起始默认值,测试在提醒你这个改动偏离了规格。

2. 把 `difficulty.json` 的 `powerScore.weapon.common` 从 `50` 改成 `60`:

   ```powershell
   dotnet test tools/core-dotnet --filter "Name~开局携带两把普通武器时战力等于第一个房间的预期战力"
   ```

   改之后失败,`Expected: 100 … But was: 120`——开局的战力变成了 120,而第一个房间的预期战力还是 100。要么把分值改回去,要么把曲线整体抬高。

3. 把 `difficulty.json` 的 `powerScore.mod` 三档分值都乘 3:

   ```powershell
   dotnet test tools/core-dotnet --filter "Name~预期战力曲线与一个房间一件奖励的正常推进相符"
   ```

   改之后失败,信息形如 `第 3 个房间:随机领奖 127.0,挑最好的 133.6 … But was: 120`——模组变值钱之后,正常进度的战力高于曲线,需要把第 3 个房间的预期战力调到 127 到 134 之间(后面的位置同理)。

另外,取值不合规的改动会被启动校验直接拒绝并指出字段,例如把第 3 个房间的 `expectedPower` 改成 `101`(低于第 2 个房间的 102):

```
[InvalidValue] difficulty.json . layers[0].rooms[2].expectedPower:预期战力必须随房间序号增长(要高于前一个房间)
```

### 几条容易踩到的约束

- 预期战力和基准预算必须逐个房间增长,Boss 的预期战力高于最后一个房间;`hardMultiplier` 必须高于 `maxMultiplier`。
- `powerScore` 里稀有度越高分值必须越高;物品表里用到的每一档稀有度、`build.json` 里配置的每一档武器品质都要有分值。
- `run.json` 的 `doors.minDoors` 至少为 2(高难门出现时要同时有普通门);奖励类别权重里至少两种大于 0,其中至少一种是三选一的类别。
- 每一层的房间类别都要在世界的可用视角档位清单里,并且起始、战斗、精英、高难、休整、Boss 六种功能类型都要有模板;有战斗模板的类别要有能出现的敌人,有 Boss 模板的类别要恰好有一个 Boss。
- 第一阶段 `run.json` 的 `layers` 只能有一层。
