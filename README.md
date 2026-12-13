# 《遗忘：隙光》

**Forgotten: Seamlight**

多画风、多视角的 3D 肉鸽动作游戏：世界是一本画册，一层一页、一页一种画风；视角从第一人称到 2D 俯视连续切换。玩家剑与枪并用，通过武器、模组、遗物与共鸣组合出每一局的打法。

> 内部技术代号仍为 `Shards`：程序集、命名空间、目录、构建产物与 Unity 工程设置沿用 `Shards.*` / `Shards.exe` 等名称，属于技术标识，不随正式名变更。

## 当前状态

仓库包含可运行的 Unity P1 单层垂直切片：开局、战斗、换房、奖励与 Boss 流程；规则核心可在 Unity 之外用 .NET 编译和测试。验收记录见 [`docs/p1-acceptance.md`](docs/p1-acceptance.md)。

## 仓库结构

| 目录 | 内容 |
|---|---|
| `game/` | Unity 6000.7.0f1 工程 |
| `game/Packages/com.shards.core/` | 规则核心（嵌入式包，不依赖引擎） |
| `game/Assets/Shards/` | 运行时代码、编辑器脚本与 PlayMode 测试 |
| `tools/core-dotnet/` | 在 Unity 之外编译与测试规则核心的工程 |
| `docs/` | 开发文档、验收记录与第三方资产许可 |
| `openspec/` | 规格与变更记录 |

## 开发与测试

- Unity 批处理：`pwsh tools/unity.ps1 compile` / `editmode` / `playmode` / `build`，详见 [`docs/unity-workflow.md`](docs/unity-workflow.md)。
- 规则核心：`dotnet test tools/core-dotnet`，详见 [`docs/dev-setup.md`](docs/dev-setup.md)。

## 文档

- [`docs/dev-setup.md`](docs/dev-setup.md)：开发环境与规则核心
- [`docs/unity-workflow.md`](docs/unity-workflow.md)：Unity 工程与批处理用法
- [`docs/room-layout-format.md`](docs/room-layout-format.md)：房间模板布局数据格式
- [`docs/third-party.md`](docs/third-party.md)：第三方资产与许可
- [`docs/p1-acceptance.md`](docs/p1-acceptance.md)：P1 单层验收记录
