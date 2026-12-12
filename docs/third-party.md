# 第三方资产与许可

本文记录仓库里每一份不是我们自己写的资产:名称、来源、许可、用在哪里。
新增第三方资产(字体、模型、音效、音乐、贴图)时在这里加一行,并把许可文件放在资产旁边。
许可原文随素材一起放在 `game/Assets/Authored/` 下。

## 字体

| 名称 | 文件 | 来源 | 许可 | 用途 |
|---|---|---|---|---|
| Noto Sans SC(思源黑体的 Google 发行名),版本 2.004,常规体与粗体 | `game/Assets/Authored/Fonts/NotoSansSC/NotoSansSC-Regular.otf`、`NotoSansSC-Bold.otf` | Noto CJK 官方仓库的简体中文子集:<https://github.com/notofonts/noto-cjk/tree/main/Sans/SubsetOTF/SC>(2026-12-12 下载) | SIL Open Font License 1.1(OFL-1.1),许可全文在同目录的 `LICENSE.txt`(取自 <https://github.com/notofonts/noto-cjk/blob/main/Sans/LICENSE>)。字体内的版权声明:© 2014-2021 Adobe (http://www.adobe.com/) | 游戏内全部界面文字(design.md D17):常规体用于正文,粗体用于标题。由 `game/Assets/Shards/Game/UI/Theme/ShardsTheme.uss` 引用,运行时动态生成字形图集 |

OFL 允许随软件一起分发和嵌入字体;不允许单独出售字体文件,分发时要带上许可全文(构建产物里字体是嵌入的,许可随本仓库与发行说明提供)。

## 角色

| 名称 | 作者 | 来源 | 许可 | 用在哪里 | 下载日期 |
|---|---|---|---|---|---|
| KayKit : Adventurers Character Pack 1.0 | Kay Lousberg(www.kaylousberg.com) | https://github.com/KayKit-Game-Assets/KayKit-Character-Pack-Adventures-1.0(`main` 分支) | CC0 1.0(http://creativecommons.org/publicdomain/zero/1.0/) | 第一阶段的占位玩家角色:骑士模型和它的动作,以及手里的剑、弩和两张调色板贴图。任务 6.7 | 2026-12-12 |

### KayKit : Adventurers Character Pack 1.0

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
