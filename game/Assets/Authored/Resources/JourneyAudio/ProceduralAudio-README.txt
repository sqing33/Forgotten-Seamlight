《遗忘：隙光》程序化音频资产说明（完整版 WP-20）

本目录新增的以下文件由本仓库脚本 tools/audio/generate-journey-audio.mjs 本地程序化合成,
不含任何第三方采样、录音、旋律引用或付费外部生成服务调用;版权归本项目所有,可随游戏任意分发。
重新生成:在仓库根运行 node tools/audio/generate-journey-audio.mjs。

文件清单:
- world_music_pastoral.wav     田园音乐     D 大调五声,96 BPM,拨弦琶音+暖垫+轻笛+木鱼
- world_ambience_pastoral.wav  田园环境声   慢风 + 鸟鸣
- world_music_ink.wav          水墨音乐     A 羽五声,66 BPM,稀疏古筝拨弦+低吟+偶发钵
- world_ambience_ink.wav       水墨环境声   水滴 + 墨池暗流 + 远处磬
- world_music_papercut.wav     剪纸音乐     G 大调五声,120 BPM,明亮木琴 16 分连奏+纸片沙锤+手鼓
- world_ambience_papercut.wav  剪纸环境声   翻纸 + 剪刀开合 + 轻敲
- world_music_stainedglass.wav 彩色玻璃音乐 D 多利亚,60 BPM,管风琴长和弦+高音钟琴+人声垫
- world_ambience_stainedglass.wav 彩色玻璃环境声 教堂空气+管风琴共鸣+高音闪烁+远钟
- world_music_pixel.wav        像素音乐     E 大调,150 BPM,方波主旋律+三角波低音+噪声鼓
- world_ambience_pixel.wav     像素环境声   CRT 嗡鸣 + 8-bit 提示音碎片 + 数字静电
- world_music_ukiyo.wav        浮世绘音乐   E 都节音阶,84 BPM,筝拨弦+太鼓+尺八
- world_ambience_ukiyo.wav     浮世绘环境声 海浪涌退 + 梆子 + 海风
- world_preview.wav            世界预告     1.25 秒上行钟声动机(世界规则预告专用,独立于敌方预警)

格式:世界音乐与环境声为单声道 16 位 PCM WAV、22050 Hz、首尾等功率交叉淡化的无缝循环;
世界预告为单声道 16 位 PCM WAV、44100 Hz。所有文件由脚本归一化峰值并去除直流偏移。

事件音沿用同目录既有 CC0 素材(见 docs/third-party.md):命中 chop、受击 impactMetal_004、
技能 knifeSlice2、预警 error_002/error_003、清房 confirmation_002、界面 click_004。
