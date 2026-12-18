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

## 单层旅程音频（任务 13.2）

2026-12-13 从作者在 OpenGameArt 的发布页下载，选用文件放在 `game/Assets/Authored/Resources/JourneyAudio/`。四个发布页均标注 [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/)，可商用、修改和再分发，无须署名。同目录的 `CC0-1.0.txt` 为 [Creative Commons 许可全文](https://creativecommons.org/publicdomain/zero/1.0/legalcode.txt)。

| 作者与发布页 | 原始下载 | 使用文件与用途 | 授权记录 |
|---|---|---|---|
| Kenney Vleugels · [50 RPG sound effects](https://opengameart.org/content/50-rpg-sound-effects) | [RPGsounds_Kenney.zip](https://opengameart.org/sites/default/files/RPGsounds_Kenney.zip) 的 `OGG/` | `chop.ogg` 命中、`knifeSlice2.ogg` 主动与武器技能、`cloth1.ogg` 旧版风向布料声（WP-20 起世界预告改用专用合成音 `world_preview.wav`，该文件保留备用） | 包内 `license.txt` → `License-rpg.txt` |
| Kenney · [Sci-Fi Sounds](https://opengameart.org/content/sci-fi-sounds) | [sci-fi_sounds.zip](https://opengameart.org/sites/default/files/sci-fi_sounds.zip) 的 `Audio/` | `impactMetal_004.ogg` 玩家受击 | 包内 `License.txt` → `License-scifi.txt` |
| Kenney · [Interface Sounds](https://opengameart.org/content/interface-sounds) | [kenney_interfaceSounds.zip](https://opengameart.org/sites/default/files/kenney_interfaceSounds.zip) 的 `Audio/` | `error_002.ogg` 可弹反预警、`error_003.ogg` 不可弹反预警、`confirmation_002.ogg` 清房、`click_004.ogg` 界面操作 | 包内 `License.txt` → `License-interface.txt` |
| Emma_MA · [Determined Pursuit (epic orchestra loop)](https://opengameart.org/content/determined-pursuit-epic-orchestra-loop) | [determined_pursuit_loop.wav](https://opengameart.org/sites/default/files/determined_pursuit_loop.wav) | `determined_pursuit_loop.ogg` 局内循环背景乐 | 发布页 License(s): CC0；作者原文：“This track is in the public domain as of January 2017. No attribution necessary.” |

Kenney 音效原样提取，未转码。背景乐用 FFmpeg `-c:a libvorbis -q:a 5` 转码，保留完整 108 秒、44.1 kHz 双声道；原 WAV 的 SHA-256 为 `e4f3be098b50213b56a60aefe60fffae79cd9f7c9008088f93c187ef1bbc856b`。

## 完整版听觉资产（WP-20）

首发六世界(田园、水墨、剪纸、彩色玻璃、像素、浮世绘)各自的循环音乐与环境声，以及世界预告音，全部由本仓库脚本 `tools/audio/generate-journey-audio.mjs` 本地程序化合成(加法/减法/方波/三角波/环形噪声与交叉淡化循环)，**不是第三方素材、没有调用任何付费外部生成服务**；版权归本项目，随游戏分发不附加限制。同目录 `ProceduralAudio-README.txt` 为来源与文件清单说明，`world_preview.wav` 为世界规则预告专用音色。

| 世界 id | 音乐片段(用途) | 环境声片段(用途) | 听感区分参数 |
|---|---|---|---|
| `world.pastoral` | `world_music_pastoral.wav` 田园循环音乐 | `world_ambience_pastoral.wav` 微风与鸟鸣 | D 大调五声，96 BPM，拨弦琶音+暖垫+轻笛+木鱼 |
| `world.ink` | `world_music_ink.wav` 水墨循环音乐 | `world_ambience_ink.wav` 水滴、暗流与远磬 | A 羽五声，66 BPM，稀疏古筝拨弦+低吟+偶发钵 |
| `world.papercut` | `world_music_papercut.wav` 剪纸循环音乐 | `world_ambience_papercut.wav` 翻纸、剪刀与轻敲 | G 大调五声，120 BPM，明亮木琴 16 分连奏+纸片沙锤+手鼓 |
| `world.stainedglass` | `world_music_stainedglass.wav` 彩色玻璃循环音乐 | `world_ambience_stainedglass.wav` 教堂空气、高音闪烁与远钟 | D 多利亚，60 BPM，管风琴长和弦+高音钟琴+人声垫 |
| `world.pixel` | `world_music_pixel.wav` 像素循环音乐 | `world_ambience_pixel.wav` CRT 嗡鸣与 8-bit 提示碎片 | E 大调，150 BPM，方波主旋律+三角波低音+噪声鼓 |
| `world.ukiyo` | `world_music_ukiyo.wav` 浮世绘循环音乐 | `world_ambience_ukiyo.wav` 海浪、梆子与海风 | E 都节音阶，84 BPM，筝拨弦+太鼓+尺八 |
| (通用) | — | `world_preview.wav` 世界规则预告(1.25 秒上行钟声动机) | 独立于敌方预警 `error_002/003`，走音效池不占预留预警声道 |

- 格式:世界音乐与环境声为单声道 16 位 PCM WAV、22050 Hz，长度 12.55–23.75 秒(音乐)与 15.5 秒(环境声)，首尾 0.25/0.5 秒等功率交叉淡化保证无缝循环；世界预告为 44100 Hz、1.25 秒。全部由脚本归一化到峰值 0.86–0.88 并去除直流偏移。
- 七类事件音映射(代码 `WorldAudioCatalog`):命中 `chop`、受击 `impactMetal_004`、技能 `knifeSlice2`、预警 `error_002`(不可弹反 `error_003`)、清房 `confirmation_002`、界面 `click_004`、世界预告 `world_preview`；七类片段互不相同，预警与不可弹反走预留预警声道。
- 混音:总音量 × 音乐音量作用于音乐与环境声，总音量 × 音效音量作用于音效与预警；所有音源 `bypassReverbZones = true`、`reverbZoneMix = 0`，换世界/离房/结算/暂停不留残响。
- 资产清单与位置:`game/Assets/Authored/Resources/JourneyAudio/` 下的 13 个 `world_*.wav` 文件与 `ProceduralAudio-README.txt`；生成脚本 `tools/audio/generate-journey-audio.mjs`。

## 完整版首领模型（WP-12a）

两位第 1–2 层新首领的模型与贴图由本仓库 Blender 5.2.2 LTS 脚本程序化生成，**不是第三方素材**，无外部许可依赖，版权归本项目：

| 首领 | 文件 | 生成脚本 | 拆件/许可记录 |
|---|---|---|---|
| 牧钟 `enemy.boss.mu_zhong`（第 1 层 田园 S） | `game/Assets/Authored/Resources/Bosses/MuZhong.fbx`、`MuZhong_Pigment.png` | `2026-12-18-隙光-WP-12a/_work/build_boss_muzhong.py` | `2026-12-18-隙光-WP-12a/拆件表.json`（12 个刚性分件、Armature Rig、单段 89 帧动作、1024 图集） |
| 留白 `enemy.boss.liu_bai`（第 2 层 水墨 F） | `game/Assets/Authored/Resources/Bosses/LiuBai.fbx`、`LiuBai_Pigment.png` | `2026-12-18-隙光-WP-12a/_work/build_boss_liubai.py` | `2026-12-18-隙光-WP-12a/拆件表.json`（9 个刚性分件、Armature Rig、单段 89 帧动作、1024 图集） |

## 完整版首领模型（WP-12b）

六位第 3–5 层新首领的模型与贴图由本仓库 Blender 5.2.2 LTS 脚本程序化生成，**不是第三方素材**，无外部许可依赖，版权归本项目：

| 首领 | 文件 | 生成脚本 | 拆件/许可记录 |
|---|---|---|---|
| 折城 `enemy.boss.zhe_cheng`（第 3 层 剪纸 H） | `game/Assets/Authored/Resources/Bosses/ZheCheng.fbx`、`ZheCheng_Pigment.png` | `2026-12-18-隙光-WP-12b/_work/build_boss_zhecheng.py` | `2026-12-18-隙光-WP-12b/新首领逐件清单.json`（12 个刚性分件、Armature Rig、单段 89 帧动作、1024 图集） |
| 剪影 `enemy.boss.jian_ying`（第 3 层 剪纸 H） | `game/Assets/Authored/Resources/Bosses/JianYing.fbx`、`JianYing_Pigment.png` | `2026-12-18-隙光-WP-12b/_work/build_boss_jianying.py` | `2026-12-18-隙光-WP-12b/新首领逐件清单.json`（10 个刚性分件、Armature Rig、单段 89 帧动作、1024 图集） |
| 叠桥 `enemy.boss.die_qiao`（第 4 层 剪纸 B） | `game/Assets/Authored/Resources/Bosses/DieQiao.fbx`、`DieQiao_Pigment.png` | `2026-12-18-隙光-WP-12b/_work/build_boss_dieqiao.py` | `2026-12-18-隙光-WP-12b/新首领逐件清单.json`（11 个刚性分件、Armature Rig、单段 89 帧动作、1024 图集） |
| 纸鸢 `enemy.boss.zhi_yuan`（第 4 层 剪纸 B） | `game/Assets/Authored/Resources/Bosses/ZhiYuan.fbx`、`ZhiYuan_Pigment.png` | `2026-12-18-隙光-WP-12b/_work/build_boss_zhiyuan.py` | `2026-12-18-隙光-WP-12b/新首领逐件清单.json`（11 个刚性分件、Armature Rig、单段 89 帧动作、1024 图集） |
| 断格 `enemy.boss.duan_ge`（第 5 层 像素 P，裂源终局） | `game/Assets/Authored/Resources/Bosses/DuanGe.fbx`、`DuanGe_Pigment.png` | `2026-12-18-隙光-WP-12b/_work/build_boss_duange.py` | `2026-12-18-隙光-WP-12b/新首领逐件清单.json`（12 个刚性分件、Armature Rig、单段 89 帧动作、1024 图集） |
| 缺帧 `enemy.boss.que_zhen`（第 5 层 像素 P） | `game/Assets/Authored/Resources/Bosses/QueZhen.fbx`、`QueZhen_Pigment.png` | `2026-12-18-隙光-WP-12b/_work/build_boss_quezhen.py` | `2026-12-18-隙光-WP-12b/新首领逐件清单.json`（10 个刚性分件、Armature Rig、单段 89 帧动作、1024 图集） |

