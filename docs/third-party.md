# 第三方资产与许可

本文记录仓库里每一份不是我们自己写的资产:名称、来源、许可、用在哪里。
新增第三方资产(字体、模型、音效、音乐、贴图)时在这里加一行,并把许可文件放在资产旁边。

## 字体

| 名称 | 文件 | 来源 | 许可 | 用途 |
|---|---|---|---|---|
| Noto Sans SC(思源黑体的 Google 发行名),版本 2.004,常规体与粗体 | `game/Assets/Authored/Fonts/NotoSansSC/NotoSansSC-Regular.otf`、`NotoSansSC-Bold.otf` | Noto CJK 官方仓库的简体中文子集:<https://github.com/notofonts/noto-cjk/tree/main/Sans/SubsetOTF/SC>(2026-12-12 下载) | SIL Open Font License 1.1(OFL-1.1),许可全文在同目录的 `LICENSE.txt`(取自 <https://github.com/notofonts/noto-cjk/blob/main/Sans/LICENSE>)。字体内的版权声明:© 2014-2021 Adobe (http://www.adobe.com/) | 游戏内全部界面文字(design.md D17):常规体用于正文,粗体用于标题。由 `game/Assets/Shards/Game/UI/Theme/ShardsTheme.uss` 引用,运行时动态生成字形图集 |

OFL 允许随软件一起分发和嵌入字体;不允许单独出售字体文件,分发时要带上许可全文(构建产物里字体是嵌入的,许可随本仓库与发行说明提供)。
