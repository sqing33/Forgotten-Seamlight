# 第三方资产

本工程用到的、不是自己制作也不随 Unity 分发的素材。每一项都要求有明确的许可;许可原文随素材一起放在 `game/Assets/Authored/` 下。

| 名称 | 作者 | 来源 | 许可 | 用在哪里 | 下载日期 |
|---|---|---|---|---|---|
| KayKit : Adventurers Character Pack 1.0 | Kay Lousberg(www.kaylousberg.com) | https://github.com/KayKit-Game-Assets/KayKit-Character-Pack-Adventures-1.0(`main` 分支) | CC0 1.0(http://creativecommons.org/publicdomain/zero/1.0/) | 第一阶段的占位玩家角色:骑士模型和它的动作,以及手里的剑、弩和两张调色板贴图。任务 6.7 | 2026-12-12 |

## KayKit : Adventurers Character Pack 1.0

只从上面的仓库里取了用到的文件,放在 `game/Assets/Authored/Characters/KayKitAdventurers/`:

| 文件 | 仓库里的位置 | 用途 |
|---|---|---|
| `Knight.fbx` | `addons/kaykit_character_pack_adventures/Characters/fbx/Knight.fbx` | 玩家角色模型,带 76 段动画;导入时只切出动作表里用到的 27 段 |
| `knight_texture.png` | `addons/kaykit_character_pack_adventures/Characters/fbx/knight_texture.png` | 骑士身体的调色板贴图 |
| `sword_1handed.fbx` | `addons/kaykit_character_pack_adventures/Assets/fbx/sword_1handed.fbx` | 持剑时的剑 |
| `crossbow_2handed.fbx` | `addons/kaykit_character_pack_adventures/Assets/fbx/crossbow_2handed.fbx` | 持枪时的枪(用弩代替) |
| `rogue_texture.png` | 仓库根目录 `rogue_texture.png` | 弩的调色板贴图 |
| `LICENSE.txt` | `addons/kaykit_character_pack_adventures/LICENSE.txt` | 许可原文 |

- 许可:CC0 1.0,作者在 `LICENSE.txt` 里写明可免费用于个人、教育和商业项目;署名不是必须的。
- 导入设置(缩放、骨架类型、剪辑切分、循环标记、抹平位移)不由手工改 `.meta`,全部来自 `Shards.Editor.Characters.CharacterAssetPostprocessor` 和 `KayKitAdventurers` 里的动作表;改了这张表要把 `CharacterAssetPostprocessor.Version` 加一,Unity 才会重新导入。
- 这是占位角色。游戏自己的角色美术到位后,换一份动作表和模型文件即可,玩法代码不需要改。
