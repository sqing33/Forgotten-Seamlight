# 《遗忘：隙光》

**Forgotten: Seamlight**

《遗忘：隙光》是一款多画风、多视角的 3D 肉鸽动作游戏。项目当前处于 P1 单层垂直切片阶段：代码已具备从起始房间经战斗房、休整到 Boss 与结算的完整单层流程；P1 验收记录仍为“待验，未签收”，唯一全程通关样本使用了无敌模式，无无敌通关与所有者试玩尚待补验。

> 内部技术代号仍为 `Shards`：程序集、命名空间、目录、构建产物与 Unity 工程设置沿用 `Shards.*` / `Shards.exe` 等名称，属于技术标识，不随正式名变更。

## 世界与设定

游戏的世界是**碎片世界**：许多世界相撞后碎裂成一块块房间，每块碎片保留原世界的样貌和空间法则。房间之间的门是碎片之间的裂隙，主角是穿行其间的修补者，目标是穿过碎片前往“裂源”。

- 每个房间固定一种视角、维度和画风，房间内不能主动切换维度。
- 每个碎片世界有自己的一条专属玩法规则和少量原生敌人。
- 规格共列出 22 个碎片世界。P1 只实现**田园世界**：水彩感背景、赛璐璐平涂角色、偏蓝紫阴影和深棕描边；专属规则是**风场**——顺风移动和投射物更快，逆风更慢，风向会周期改变并提前预告。剪纸、水墨、像素、彩色玻璃、美漫、低多边形、黏土、浮世绘、油画、铅笔淡彩、手绘奇幻、写实、赛博朋克、暗黑哥特、橡皮管动画、体素、末日废土、蒸汽朋克、敦煌壁画、玩具、皮影戏等世界均为后续规划。

## 核心玩法

- **视角**：完整规格有六个档位——第一人称、越肩第三人称、俯视 3D、2.5D 横版、2D 横版、2D 俯视。P1 实现第一人称、越肩第三人称、2D 俯视三个档位；其余三个是规划内容。
- **战斗**：武器以剑与枪为主，每把武器有普攻、专属动作和武器技能，手动切换。P1 有铁刃、细剑、步枪、手炮四把武器；不设额外战斗资源条，技能全部走冷却。防御手段是闪避、剑的格挡与弹反。
- **构筑**：武器模组槽、被动遗物、三选一被动加成、角色主动技能和标签共鸣。P1 的携带上限为武器 2 把（配置预留到 4）、模组储备 4、遗物 8 件、主动技能 1 个（配置预留到 2）；加成可重复选择升级到 3 级，P1 只到一级共鸣。
- **单局结构**：完整游戏规划约 5 层、30–45 分钟。P1 是单层垂直切片：起始房间 → 6 个战斗类房间 → 休整房间 → Boss，验收目标是 8–12 分钟一局；清房后从 2–3 扇门中选择下一扇，门上标明奖励。
- **动态难度**：敌人强度部分跟随玩家装备战力，战力领先时可能出现带额外回报的高难门；普通门始终保留，玩家可以不选高难门。
- **敌人**：P1 有 4 种普通敌人（追击者、射手、冲锋者、絮团）、3 种精英词缀（护盾、分裂、爆裂）和 Boss 裂隙稻草人；后续世界会增加各自的原生敌人。
- **局外内容**：多角色、内容解锁、永久天赋和存档续玩属于完整游戏的后续规划，P1 未实现。

## 当前实现状态

依据 [`docs/p1-acceptance.md`](docs/p1-acceptance.md)（2026-12-13，状态：**待验，未签收**）：

- 自动测试记录：EditMode 595 项、PlayMode 334 项，均 0 失败 0 跳过；PlayMode 带 `-Graphics` 跑过渲染项。
- P1 验收回填共 227 行：214 行通过、3 行部分通过、1 项阻塞（差异 A：正式主动技能只有 2 种，三选一可能不足三个互异候选）、1 行未验（P168“后处理不模糊子弹轮廓”）。
- 现有代码已覆盖 P1 的主要链路：规则核心的随机与数据校验、属性/伤害/冷却/状态/硬直/弹反/闪避、武器库存与构筑、战力与动态难度、局编排与奖励；Unity 侧的玩家角色、三个 P1 视角、武器运行时与投射物、敌人与预警、9 个田园房间模板、房间搭建与导航、裂隙门/休整、HUD/菜单/设置/音频以及主菜单到结算的流程状态。
- `openspec/changes/establish-game-baseline/tasks.md` 仍有 33 项未勾选，主要分布在 9.6–9.9、10.3–10.10、11.1–11.6、12.2–12.9/12.11、13.2、14.1–14.5；其中部分功能已有 P1 验收记录中的通过证据，但原任务要求的截图、实机或所有者签字仍待补，不能把未勾项当作已完成验收。
- 明确未实现或只有规划的内容：其余 21 个碎片世界、俯视 3D/2.5D 横版/2D 横版三个视角、棍棒与法杖等其他武器类型、多角色、局外成长、存档续玩、手柄支持，以及最终性能压力/Windows 10 兼容/所有者试玩验收。

## 技术栈

- **引擎**：Unity 6000.7.0f1（Unity 6.7 LTS），Universal Render Pipeline（URP）。
- **Unity 包**：Input System、Cinemachine、AI Navigation、Newtonsoft.Json、Test Framework。
- **规则核心**：C# 9、.NET Standard 2.1，可在 .NET 8 SDK 下用 NUnit 单独测试；不依赖 UnityEngine。
- **界面与渲染**：UI Toolkit（UXML/USS）、手写 HLSL 着色器；场景、预制体和设置资产尽量由代码或 Editor 脚本生成。
- **数据与版本管理**：JSON 内容表与本地化表放在 `game/Assets/StreamingAssets/Data/`；模型、贴图、音频和字体使用 Git LFS。
- **目标平台**：Windows PC，64 位；构建产物输出到 `game/Build/Win64/`（该目录不入库）。

## 工程结构

| 路径 | 内容 |
|---|---|
| `game/` | Unity 工程根目录，固定使用 6000.7.0f1 打开 |
| `game/Assets/Shards/Game/` | 运行时代码：启动与流程、玩家、视角、武器、战斗、敌人、房间、UI、渲染、音频、设置 |
| `game/Assets/Shards/Editor/` | 资产生成、构建、截图等编辑器脚本 |
| `game/Assets/Shards/Tests/` | PlayMode 测试与测试夹具 |
| `game/Assets/StreamingAssets/Data/` | 武器、模组、遗物、加成、敌人、房间、难度、局配置与本地化 JSON |
| `game/Assets/Authored/` | 导入的第三方角色、字体、音效等资产 |
| `game/Packages/com.shards.core/` | 规则核心嵌入式包（不依赖引擎），含单元测试 |
| `tools/core-dotnet/` | 在 Unity 之外编译和测试规则核心的 csproj 与 NUnit 测试工程 |
| `tools/unity.ps1` | Unity 批处理入口：compile / editmode / playmode / generate / build / smoke / screenshot |
| `docs/` | 开发文档、P1 验收记录与第三方资产许可清单 |
| `openspec/` | 规格、任务与变更记录，当前主变更在 `openspec/changes/establish-game-baseline/` |
| `art/` | 角色来源文件、参考图与渲染结果 |
| `2026-12-12-游戏开发-设计资料落地/` | 历史设计资料，只读；其中旧设定仅供追溯，和当前规格冲突处按 OpenSpec 规格执行 |

## 运行、构建与测试

### Unity 工程

用 Unity Hub 安装并登录 **Unity 6000.7.0f1**，然后用该版本打开 `game/`。工程首次导入会重建 `game/Library/`，不要用其他 Unity 版本打开。

### 批处理命令

在仓库根目录执行（需要 PowerShell 7）：

```powershell
pwsh tools/unity.ps1 compile     # 导入与脚本编译检查
pwsh tools/unity.ps1 editmode    # EditMode 测试
pwsh tools/unity.ps1 playmode    # PlayMode 测试
pwsh tools/unity.ps1 playmode -Graphics   # 带图形设备的 PlayMode 测试/截图依赖
pwsh tools/unity.ps1 generate    # 重建生成资产与应用工程设置
pwsh tools/unity.ps1 build       # 构建 64 位 Windows 独立版本
pwsh tools/unity.ps1 smoke       # 启动构建产物并检查到主菜单
pwsh tools/unity.ps1 screenshot -Shot <场景点> -Seed <种子>
```

日志和测试结果在 `artifacts/unity/`；截图在 `artifacts/screenshots/`。详细参数、退出码和常见问题见 [`docs/unity-workflow.md`](docs/unity-workflow.md)。

### 规则核心测试

```powershell
dotnet test tools/core-dotnet
```

要求 .NET 8 SDK；数据表位置、目录布局和数值调节方法见 [`docs/dev-setup.md`](docs/dev-setup.md)。

## 文档索引

- [`docs/dev-setup.md`](docs/dev-setup.md)：开发环境、目录布局、规则核心测试与数据表说明。
- [`docs/unity-workflow.md`](docs/unity-workflow.md)：Unity 工程搭建、批处理命令、构建、截图与排查。
- [`docs/room-layout-format.md`](docs/room-layout-format.md)：房间模板布局 JSON 的字段、校验规则与截图场景点。
- [`docs/third-party.md`](docs/third-party.md)：第三方资产来源、许可和导入说明。
- [`docs/p1-acceptance.md`](docs/p1-acceptance.md)：P1 单层验收记录、已验证项、差异与遗留项。
- [`openspec/changes/establish-game-baseline/proposal.md`](openspec/changes/establish-game-baseline/proposal.md)：当前产品方向、第一阶段范围和被推翻的旧设定。
- [`openspec/changes/establish-game-baseline/design.md`](openspec/changes/establish-game-baseline/design.md)：技术决策 D1–D21。
- [`openspec/changes/establish-game-baseline/tasks.md`](openspec/changes/establish-game-baseline/tasks.md)：P1 任务清单与验证要求。
- [`openspec/changes/establish-game-baseline/specs/shard-worlds/spec.md`](openspec/changes/establish-game-baseline/specs/shard-worlds/spec.md)：碎片世界观与各世界规格。
- [`2026-12-12-游戏开发-设计资料落地/00-主文档.md`](2026-12-12-游戏开发-设计资料落地/00-主文档.md)：历史设计资料，只读；其中的旧世界观和旧操作设定已被当前规格取代，不是当前设定。

## 第三方资产与许可

第三方资产的来源、版本、许可和用处在 [`docs/third-party.md`](docs/third-party.md) 中逐项登记：

- **Noto Sans SC**：SIL Open Font License 1.1，用于游戏界面中文显示，许可原文在 `game/Assets/Authored/Fonts/NotoSansSC/LICENSE.txt`。
- **KayKit : Adventurers Character Pack 1.0**：CC0 1.0，当前用于占位玩家角色与武器模型。
- **JourneyAudio 音频**：Kenney 的 CC0 音效与 Emma_MA 的 CC0 背景音乐，见 `game/Assets/Authored/Resources/JourneyAudio/`。

新增第三方资产时，应把许可原文放在资产旁边，并在 `docs/third-party.md` 补登记，避免只引用来源而不保留许可。
