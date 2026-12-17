# Proposal

## Why

田园打完稻草人就结算。全程规划给出了世界、层数和首领候选，却还没回答一个关卡问题：如果玩家每次都选最稳的门，进入下一世界的首领房前，有没有亲手练过救命的那一步？

## What Changes

- 提议给每层关键遭遇配一段**必经练习和可选变招**。例如水墨先让玩家在砚台后停手，看见墨色消退，再让他在第一人称下判断何时该离开掩体反击。走精英路可以提早面对组合招，走普通路也能学全。
- 用[逐门样局](route.md)展示田园六战如何接二层六战，以及交易开放后如何替换其中一格。沿用同一件贯穿五层的线索，让放弃奖励、拒绝事件和换角色的玩家也能拼出故事。
- 明确[房间与首领设计](design.md)中可复用的预警、空间动作、对手、反例和建模件。用[评审与实施清单](tasks.md)把可先验证的两层、交易成长、后三层和扩池拆开。

## Capabilities

### New Capabilities

- `fragment-encounter-sequence` — [遭遇教学与首领回应](specs/fragment-encounter-sequence/spec.md)。在不同分支中保留可操作的预演，让首领沿用学过的信号与反制，支线只改变练习方式和回报。

### Modified Capabilities

无。主规格目录为空。沿用 [P1 旅程](../establish-game-baseline/specs/run-structure/spec.md)、[世界](../establish-game-baseline/specs/shard-worlds/spec.md)与[视角](../establish-game-baseline/specs/view-modes/spec.md)的各阶段边界。对照本机 Git `6020ac5:openspec/changes/plan-full-game/` 的 design.md、worlds.md 及 J02–J04、W01–W05、E05–E09、C01–C05。该在途规划由 `457268c` 引入，当前独立工作树基点 `d9d4834` 未含它，可用 `git show 6020ac5:openspec/changes/plan-full-game/worlds.md` 查阅。两份上游变更均未归档。

## Impact

仅新增本变更内的规划。将来涉及路线生成、遭遇与布局数据、角色和场景表现、局内经济、存取及叙事记录。教学需要跟随路线和恢复节点，不能用图鉴已见替代。既有系统的实施与验收仍归上游，本提案只补它们组合成具体关卡时的行为。

**状态：本变更提案仍待评审；D01–D08 已于 2026-12-18 由所有者授权 Bunny 裁定，不再未决**（详见 [plan-full-game 范围裁定与规格落档](../plan-full-game/scope-decisions.md)）。首发范围按 D01 锁定为首发 6 世界（含浮世绘）与 14 个发售后储备世界。世界顺序、人名、数值、档位投放、故事细节及模型仍为本变更内的试案，仅在其纳入对应已裁定范围（D02 类别表、D05 开放条件、D07 提纲）后受约束。下述增量仅在本提案获批后约束对应内容，不改变单层入口或旧验收结论，不授权制作、导入、同步或归档。
