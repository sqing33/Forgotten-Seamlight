using System;
using System.Collections.Generic;
using System.Globalization;

namespace Shards.Game.Boot
{
    /// <summary>
    /// 从命令行读出的启动参数。编辑器批处理模式和独立构建用同一套参数名。
    /// </summary>
    public sealed class LaunchOptions
    {
        public const string SeedArgument = "-shardsSeed";
        public const string ScreenshotArgument = "-shardsScreenshot";
        public const string ScreenshotDirectoryArgument = "-shardsScreenshotDir";
        public const string DataDirectoryArgument = "-shardsDataDir";
        public const string DebugAttacksArgument = "-shardsDebugAttacks";

        /// <summary>命令行指定的随机种子;未指定时为空。</summary>
        public int? Seed { get; private set; }

        /// <summary>要截图的场景点 id;为空表示不是截图运行。</summary>
        public string ScreenshotPoint { get; private set; }

        /// <summary>截图的输出目录。</summary>
        public string ScreenshotDirectory { get; private set; }

        /// <summary>内容数据表的目录;未指定时用 StreamingAssets 下的缺省位置。</summary>
        public string DataDirectory { get; private set; }

        /// <summary>启动时就打开判定调试显示(design.md D8)。</summary>
        public bool DebugAttacks { get; private set; }

        public bool IsScreenshotRun => !string.IsNullOrEmpty(ScreenshotPoint);

        public static LaunchOptions FromCommandLine() => Parse(Environment.GetCommandLineArgs());

        public static LaunchOptions Parse(IReadOnlyList<string> arguments)
        {
            var options = new LaunchOptions
            {
                ScreenshotPoint = GetValue(arguments, ScreenshotArgument),
                ScreenshotDirectory = GetValue(arguments, ScreenshotDirectoryArgument),
                DataDirectory = GetValue(arguments, DataDirectoryArgument),
                DebugAttacks = HasFlag(arguments, DebugAttacksArgument),
            };

            var seedText = GetValue(arguments, SeedArgument);
            if (seedText != null)
            {
                if (!int.TryParse(seedText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seed))
                {
                    throw new FormatException($"{SeedArgument} 需要一个整数,收到的是 \"{seedText}\"。");
                }

                options.Seed = seed;
            }

            return options;
        }

        /// <summary>取 <paramref name="name"/> 之后的那个参数;没有这个参数或它是最后一个时返回 null。</summary>
        public static string GetValue(IReadOnlyList<string> arguments, string name)
        {
            for (var i = 0; i < arguments.Count - 1; i++)
            {
                if (string.Equals(arguments[i], name, StringComparison.OrdinalIgnoreCase))
                {
                    return arguments[i + 1];
                }
            }

            return null;
        }

        public static bool HasFlag(IReadOnlyList<string> arguments, string name)
        {
            for (var i = 0; i < arguments.Count; i++)
            {
                if (string.Equals(arguments[i], name, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
