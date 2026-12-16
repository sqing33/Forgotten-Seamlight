# 环境修复记录(本次验证前遇到)
# 1) Unity 许可证失效:Hub(MSIX)未运行 + auth broker 管道缺失 + 许可证未激活。
#    修:启动 Unity Hub(MSIX) -> unity-cli auth broker ensure -> unity-cli license activate
#    (unity-cli 从 Hub 包内拷出:WindowsApps/.../app/unity.exe,本机副本 artifacts/unity/unity-cli.exe)
# 2) Shards.Tests.asmdef 无 includePlatforms:[Editor] -> 被归为 PlayMode 程序集;
#    跑本模块定向测试必须用 playmode -TestFilter StainedGlass,editmode 跑不到。
# 3) 全量 EditMode 的 479 败根因=zh-Hans 缺 4 个键(MissingLocalizationKey),补键后样板类 16/16 过。
