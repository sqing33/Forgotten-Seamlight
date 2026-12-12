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
| `Shards.Core.Combat` | 战斗环境 `CombatContext`、战斗单位 `CombatUnit`、命中结算 `HitResolver`、伤害管线 `DamagePipeline`、冷却、状态效果与附魔、韧性与硬直、无敌标记、格挡与弹反、闪避、攻击时间轴 `AttackTimelineDef` / `AttackRunner`、连击 `ComboController`、热量 `HeatState` |
| `Shards.Core.Enemies` | 敌人与 Boss 的定义 `EnemyDef`、词缀定义 `AffixDef` 与词缀规则(护盾量、分裂产生的个体)、敌人实际生效的数值 `EnemyRules.Resolve` / `EnemyStats`、敌人数据的跨表校验 `EnemyDataRules` |
| `Shards.Core.Difficulty` | 难度参数 `DifficultyConfig`、难度倍率与房间预算 `DifficultyCalculator`、预算式编组器 `EncounterBuilder` 与编组结果 `EncounterPlan`、一站式入口 `EncounterPlanner`、敌人池 `EnemyPool`,以及房间功能类型 `RoomFunction`、难度档 `DifficultyTier`、视角档位 `ViewMode`、房间位置 `RoomPosition` |

武器与构筑的用法:一局建一个 `PlayerBuild(context, player)`,每帧在 `player.Tick(dt)` 之后调用 `build.Tick(dt)`。武器通过 `build.Weapons` 拾取、切换和出招;物品通过 `build.Acquire(def)` 获得,返回 `NeedsDecision` 时把 `Pending.Candidates` 交给替换确认界面,由玩家选择 `Replace` 或 `Abandon`。敌人出现和清房时设置 `build.EnemiesAlive`(为 true 时不能拆装模组),清房时往总线上发一个 `RoomClearedEvent`,离开房间时调用 `build.LeaveRoom()`。需要在场景里生成东西的效果(子弹、蓄能弹、剑气、分裂弹、飞刃、冲击波、爆炸)都以 `SpawnProjectileRequest` 或 `AreaEffectRequest` 发到总线上,游戏层按缺省优先级订阅并实现,不需要知道是哪件物品引起的。

作用范围的约定:模组的效果加在它所在武器的属性表上(武器的属性表挂在角色的属性表下),所以只影响这一把武器;加成和遗物的效果加在角色这一层,对携带的所有武器生效;共鸣的效果随标签件数生灭。每件物品的修正器、订阅和附魔都记在它自己的 `ItemEffects` 名下,物品被卸下、替换或失效时一并撤销。写新的行为类时只通过行为环境里的 `Effects` 添加效果,不要自己记账。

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
| `weapons.json` | 武器(连击、射击与热量、武器技能;品质不写在这里) | `WeaponDef` |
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
| `difficulty.json` | 动态难度参数(单个对象;所有字段必填):跟随系数与倍率范围、各层各房间位置的预期战力与基准预算、数值倍率的折算与上下限、编组器参数、敌方攻击的预警时长下限 | `DifficultyConfig` |
| `localization/zh-Hans.json` | 简体中文文本表 | `LocalizationTable` |

后续任务会继续往这个目录加表(武器、敌人等),本表随之补充。

规格里写明"起始默认值"的战斗数字(暴击倍率、弹反窗口、闪避无敌时间等)都在 `combat.json` 里,武器与构筑的(携带上限 2、换武 0.25 秒、储备上限 4、遗物上限 8 等)都在 `build.json` 里,代码里不写这些数字;调手感改这两个文件即可。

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

- 房间模板、门、奖励候选、敌人编组各自按"种子 + 用途 + 房间位置 + 选择序号"派生独立的子流(`RunRandom.CreateStream`),结果只取决于种子和玩家的选择路径;
- 暴击等战斗内随机走单独的一条流(`RunRandom.Combat`),消耗多少都不影响上面的生成结果。

新写的生成逻辑不要共用一条流,也不要把战斗流用于生成。
