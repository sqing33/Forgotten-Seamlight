# 房间模板的布局数据格式

房间模板是布局数据(design.md D12):每个模板一份 JSON,运行时由 `RoomBuilder` 用基础几何体搭出来并烘焙导航网格。
本文是这份数据的字段说明,以及搭好的房间向后续系统提供什么。代码在 `game/Assets/Shards/Game/Rooms/`。

## 文件位置

| 文件 | 内容 |
|---|---|
| `game/Assets/StreamingAssets/Data/rooms/index.json` | 模板清单:`{ "templates": ["<id>", …] }`。**全部模板 id 只写在这一个地方** |
| `game/Assets/StreamingAssets/Data/rooms/<id>.json` | 一个模板的布局。文件名必须等于文件里的 `id` |

启动时 `GameBootstrap` 读出清单里的全部模板并做数据校验,不通过就把所有问题写进日志并结束进程(与其余内容数据表相同,design.md D4)。
每条问题都写明文件、模板 id 和字段,例如:

```
[InvalidValue] rooms/pastoral.ots.combat.orchard.json / pastoral.ots.combat.orchard . enemySpawns[5].position:位置在掩体 cover[0] 里面,或离它不到 0.6 米。
```

## 第一阶段的九个模板

模板 id 只登记在 `rooms/index.json` 里;下表是给读者看的说明,以清单为准。

| 模板 id | 类别(世界 × 档位) | 功能类型 | 场地(米) | 布局 |
|---|---|---|---|---|
| `pastoral.ots.start.meadow` | 田园 × 越肩 | 起始 | 22 × 20 | 草甸:一座带坡道的矮亭加三件掩体,从南进、向北出 |
| `pastoral.ots.combat.orchard` | 田园 × 越肩 | 战斗 | 36 × 28 | 果园:中央一块两侧带坡道的矮台,台下是矮石墙,两角各一根粗树桩 |
| `pastoral.ots.combat.terrace` | 田园 × 越肩 | 战斗 | 40 × 26 | 梯田:北墙下一整条高 1.5 米的田埂(两端坡道、中间一级矮台阶),南半场是斜放的矮墙和石柱 |
| `pastoral.fp.combat.lanes` | 田园 × 第一人称 | 战斗 | 30 × 34 | 谷仓巷道:两排高墙分成三条南北向的巷子,东北角是带坡道的草料台,西南角是矮台 |
| `pastoral.fp.combat.courtyard` | 田园 × 第一人称 | 战斗 | 32 × 32 | 院落:正中一座四角立柱、南北各有坡道的矮亭,西南与东北角是 L 形矮墙 |
| `pastoral.td2d.combat.hedges` | 田园 × 2D 俯视 | 战斗 | 30 × 18 | 树篱:正好一屏大的横向场地,从西进、向东打,竖着的树篱把场地切成几段 |
| `pastoral.td2d.combat.pillars` | 田园 × 2D 俯视 | 战斗 | 40 × 26 | 晒场:比一屏大、镜头跟着走的开阔场地,正中是草垛,四周散着斜放的石墩 |
| `pastoral.ots.rest.well` | 田园 × 越肩 | 休整 | 24 × 20 | 井边:恢复点在正中,东北角是一块带坡道的矮木台,周围几条石凳 |
| `pastoral.ots.boss.threshing-floor` | 田园 × 越肩 | Boss | 48 × 44 | 打谷场:中间大片空地,四根粗石柱可以躲直线阵风和种子弹幕,东西两侧各有一条带坡道的矮田埂 |

同一类别的两个战斗模板在场地尺寸、门的方位、平台的位置和障碍的摆法上都不同。

## 单位与坐标系

- 长度的单位是**米**,角度的单位是**度**。
- 坐标系是房间自己的:**原点在场地地面的中心**,`+X` 向东,`+Z` 向北,`+Y` 向上,**地面的上表面在 `y = 0`**。
  2D 俯视下画面上方是 `+Z`、右方是 `+X`。
- 两个数的位置是 `[x, z]`(贴着地面或边界的东西:盒体的底面中心、门位)。三个数的位置是 `[x, y, z]`(要站东西的点:`y` 是脚底的高度,地面上是 0,平台上是平台的顶面高度)。
- 朝向 `yaw` 是从上往下看**顺时针**的角度,`0` 表示朝 `+Z`,`90` 表示朝 `+X`(与 Unity 的 `Quaternion.Euler(0, yaw, 0)` 相同)。
- 房间搭进场景时整体平移到 `RoomBuildContext.Origin`,不转动。

## 字段

```jsonc
{
  "id": "pastoral.ots.combat.orchard",   // 稳定 id:小写字母、数字,段之间用 . _ - 分隔
  "description": "……",                    // 可选。给开发者看的一句话,不会显示给玩家
  "world": "world.pastoral",             // 所属碎片世界的 id
  "viewMode": "overTheShoulder",         // 为哪个视角档位设计:firstPerson / overTheShoulder / topDown2D(其余档位还没有实现)
  "function": "combat",                  // 功能类型:start / combat / rest / boss(精英与高难房间用 combat 模板)
  "arena": { "size": [36, 28], "wallHeight": 6 },   // 围墙内侧的范围 [x 向, z 向] 与墙高;四面围墙自动生成
  "walls":     [ <盒体>, … ],              // 可省略。场地内部的墙:挡路、挡视线
  "cover":     [ <盒体>, … ],              // 可省略。掩体:挡路、挡子弹
  "platforms": [ <盒体>, … ],              // 可省略。平台:顶面可以站立
  "ramps":     [ <坡道>, … ],              // 可省略。把地面与平台连起来的斜面
  "playerSpawn": { "position": [0, 0, -11], "yaw": 0 },          // yaw 可省略(0)
  "enemySpawns": [ { "position": [-14, 0, 10], "tags": ["ground"] }, … ],   // 没有敌人的房间写 []
  "doors": [ { "role": "entry", "position": [0, -14] }, { "role": "exit", "position": [18, 4] }, … ],
  "props": {
    "windFlags": [ [-16, 0, -12], … ],                               // 旗帜的位置(杆底)
    "grassPatches": [ { "position": [-12, 0, -9], "radius": 2.5 }, … ]  // 草丛的中心与半径
  },
  "rewardSpot": [0, 0, -7]
}
```

盒体(`walls`、`cover`、`platforms` 共用):

| 字段 | 必填 | 含义 |
|---|---|---|
| `center` | 是 | 底面中心 `[x, z]` |
| `size` | 是 | 底面尺寸 `[x 向, z 向]`(转动之前) |
| `height` | 是 | 高度 |
| `base` | 否(0) | 底面离地面的高度。放在平台上的掩体写平台的顶面高度 |
| `yaw` | 否(0) | 绕竖直轴的转角 |

坡道(楔形体):

| 字段 | 必填 | 含义 |
|---|---|---|
| `center` | 是 | 底面中心 `[x, z]` |
| `size` | 是 | `[宽度, 水平长度]` |
| `rise` | 是 | 从低端到高端升高多少 |
| `base` | 否(0) | 低端的高度 |
| `yaw` | 否(0) | 朝哪个方向升高:`0` 朝 `+Z`,`90` 朝 `+X`,`180` 朝 `-Z`,`270` 朝 `-X` |

其余字段:

- `enemySpawns[].tags`:与波次无关的标签。`ground`(在地面上)和 `elevated`(在平台上)必须恰好带一个;`boss` 是 Boss 的出现位置,只有 Boss 模板可以有,并且恰好一个。
- `doors[].position`:门位在边界上的位置 `[x, z]`,即 `x = ±size.x/2` 或 `z = ±size.z/2`。恰好一个 `entry`;`exit` 在战斗模板里是 3 个,其余模板 1 到 3 个。门是裂隙,围墙上不开洞。
- `rewardSpot`:战斗与 Boss 房间清房后奖励出现的位置;休整房间里是恢复点的位置;起始房间里留给开局要放的东西。
- `props`:只是位置。旗帜与草丛本身由世界规则摆放(design.md D15,任务 10.8),挂在 `Room.PropRoot` 下,材质用 `Room.ResolveStyle("prop")`。

出现未知字段、缺必填字段、类型不对都是错误。文件里可以写 `//` 注释。

## 校验规则

数值上限下限都在 `GameTuning.Rooms`(`RoomBuildConfig`)里,下面括号中是当前值。

**数据校验**(`RoomLayoutValidator`,启动时对每个模板执行,不需要场景):

- 场地每条边 12 到 80 米(Boss 模板至少 36 米),墙高至少 3 米;所有盒体与坡道的底面都在场地内,顶面不高过围墙。
- 出生点、出现点、奖励点:在场地内且离围墙至少 0.6 米;`y` 等于脚下表面的高度(不悬空、不埋进几何体);周围 0.6 米内、上方 2 米内没有墙、掩体和平台的侧面;不在坡道上。Boss 出现点周围要空出 3 米。
- 敌人出现点离玩家出生点至少 6 米。战斗模板至少 8 个出现点,Boss 模板至少 6 个(含 Boss 的),起始与休整模板不能有出现点。
- 门位在边界上,离拐角至少 2.5 米,彼此至少隔 5 米;门前 1.8 米处的站立点是空的平地。
- 坡道倾角不超过 30°,宽度至少 2 米,低端落在地面或一块平台的顶面上。
- **单一水平面的档位(2D 俯视)**:不能有平台和坡道;所有位置的 `y` 都是 0;盒体都立在地面上,并且至少高 2 米(从正上方看不出高矮,障碍必须确实挡得住子弹)。
- **完整三维的档位(越肩、第一人称)**:至少 3 个高度不低于 1 米的掩体;至少 1 块顶面不低于 0.5 米的平台,并且每块平台都够得着——有坡道通上去,或者从地面、相邻的平台跳得上去(高度差不超过 1 米)。
- `world.pastoral` 的模板至少 2 面旗帜、2 片草丛。
- 整个模板集合(`RoomCatalogRules`):每个房间类别(世界 × 档位)的战斗模板至少 2 个;起始、战斗、休整、Boss 各至少有一个模板。

**导航校验**(`RoomValidator`,在搭好并烘焙了导航网格的房间上执行;PlayMode 测试对每个模板执行,截图场景点在截图前执行):

- 玩家出生点、每个敌人出现点、每个门前的站立点、奖励点都在导航网格上,一个导航代理大小的胶囊体放得下。
- 玩家出生点与每个敌人出现点互相可达;每个门、奖励点从玩家出生点可达(导航网格上有完整路径,两个方向都查)。
- 门位在可活动范围的边界上;旗帜与草丛的位置不在几何体里面。
- 2D 俯视的房间里,以上所有位置都在地面这一个高度上。

## 搭好的房间(`Room`)

```csharp
var template = bootstrap.RoomTemplates.Find(plan.TemplateId);      // IRoomTemplate;没有这个 id 时为空
var room = template.Build(new RoomBuildContext {
    Config = bootstrap.Tuning.Rooms,
    Style  = styleProfile.Resolve,     // 材质槽名 → 材质;留空用平涂占位
    Origin = Vector3.zero,
});
bootstrap.Views.Enter(room.ViewMode, room.CreateViewContext(player));
…
room.Dispose();                        // 离开房间时:移除根物体、导航网格数据、房间自己创建的材质与网格
```

| 成员 | 含义 |
|---|---|
| `TemplateId`、`World`、`ViewMode`、`Function` | 这个房间是按哪个模板搭的;`World` × `ViewMode` 就是房间类别 |
| `Root`、`PropRoot` | 根物体;世界规则摆的道具挂在 `PropRoot` 下,随房间销毁 |
| `Origin`、`FloorHeight`、`Bounds` | 原点、地面高度、可活动范围(围墙内侧,从地面到墙顶) |
| `CreateViewContext(subject)` | 交给 `ViewModeController.Enter` 的 `ViewModeContext`(`RoomBounds`、`FloorHeight`) |
| `PlayerSpawn`、`PlayerSpawnYaw` | 玩家出生点(脚底)与朝向 |
| `EnemySpawns` | 敌人出现点:`Position`、`Tags`、`HasTag("elevated")` |
| `Doors`、`Entry`、`Exits` | 门位:`Role`、`Index`(出口 0、1、2)、`Position`(边界上)、`Inward`(朝房间内的方向)、`StandPosition`(门前的站立点) |
| `WindFlags`、`GrassPatches` | 旗帜位置;草丛的 `Position` 与 `Radius` |
| `RewardSpot` | 奖励点 / 恢复点 |
| `FallPlaneHeight`、`IsOutOfBounds(position)` | 掉落回收平面;一个位置是否已经掉出或翻出了房间 |
| `NearestValidPosition(point)` | 离某个位置最近的合法位置:在导航网格上、与玩家出生点连通、落在真实表面上。"送回最近的合法位置"用它 |
| `TryProjectToNavMesh(point, out onMesh)`、`IsReachable(from, to)` | 导航查询 |
| `ResolveStyle(slot)` | 这个房间用的风格接缝 |
| `Owns(collider)` | 一个碰撞体是不是这个房间的几何体 |
| `Stats` | 搭建与烘焙各花了多少毫秒 |
| `Dispose()` | 销毁房间;可以重复调用。销毁当帧碰撞体与导航网格就已经退出查询,下一个房间可以在同一帧里搭 |

**风格接缝**:`RoomBuildContext.Style` 是一个 `Func<string, Material>`,材质槽名在 `RoomStyleSlots`:
`ground`(地面)、`wall`(围墙与内部的墙)、`cover`(掩体)、`platform`(平台与坡道)、`prop`(道具,`RoomBuilder` 自己不用)。
传入的材质归调用方所有,房间销毁时不会动它们;某个槽返回空时用平涂占位材质并打一条警告。

**模板来源**:`IRoomTemplateSource`(`Templates`、`Find(id)`)与 `IRoomTemplate`(`Id`、`World`、`ViewMode`、`Function`、`Build(context)`)。
现在唯一的实现是布局数据(`LayoutRoomTemplateSource` / `LayoutRoomTemplate`)。以后手工制作的美术房间用预制体实现同样的两个接口,以同样的 id 进入房间池;
`RoomValidator` 只看 `Room`,对它们同样适用。

**导航**:导航网格按工程自带的 Humanoid 代理类型(id 0:半径 0.5、高 2、可跨 0.75 米的台阶、最大坡度 45°)烘焙,敌人的导航代理要用同一个类型。
墙、掩体、围墙标成不可行走,导航网格不会长到它们的顶面上。跳得上去但没有坡道的平台,顶面是一块与主区域不连通的导航区域:
玩家可以上去,敌人不会;`NearestValidPosition` 永远返回主区域里的位置。

**光照**:房间不带灯光与天空,它们属于世界的风格档案(任务 10.3)。

## 截图

每个模板有一个截图场景点 `room-<模板 id>`:

```powershell
pwsh tools/unity.ps1 screenshot -Shot room-pastoral.ots.combat.orchard
```

画面是从南侧上方斜着俯瞰的整个房间(南面的围墙被藏起来),并画出数据里看不见的位置:

| 标记 | 含义 |
|---|---|
| 蓝色胶囊体(前面的小方块指朝向) | 玩家出生点 |
| 红色圆片加短柱 | 地面上的敌人出现点 |
| 橙色圆片加短柱 | 平台上的敌人出现点 |
| 暗红色大圆片加高柱 | Boss 出现点(圆片半径是要求空出的 3 米) |
| 紫色板 | 入口;旁边的紫色小圆片是门前的站立点 |
| 青色板 | 出口;旁边的青色小圆片是门前的站立点 |
| 白杆红旗 | 旗帜的位置 |
| 深绿色圆片 | 草丛(半径与数据相同) |
| 黄色方块 | 奖励点 / 恢复点 |

标记由 `RoomDebugMarkers` 画出,是开发工具,不是游戏内容。
