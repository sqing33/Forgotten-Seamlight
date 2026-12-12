using System;
using System.IO;
using Shards.Editor.Generation;
using Shards.Game.Boot;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Shards.Editor.Build
{
    /// <summary>
    /// 64 位 Windows 独立构建。<c>tools/unity.ps1 build</c> 通过 <c>-executeMethod</c> 调用。
    /// 命令行参数:<c>-shardsBuildOutput &lt;exe 路径&gt;</c>、<c>-shardsDevelopmentBuild</c>。
    /// </summary>
    public static class BuildScript
    {
        public const string OutputArgument = "-shardsBuildOutput";
        public const string DevelopmentArgument = "-shardsDevelopmentBuild";
        public const string DefaultOutput = "Build/Win64/Shards.exe";

        public static void BuildWindows64()
        {
            var arguments = Environment.GetCommandLineArgs();
            var output = LaunchOptions.GetValue(arguments, OutputArgument) ?? DefaultOutput;
            var development = LaunchOptions.HasFlag(arguments, DevelopmentArgument);

            var report = BuildWindows64(output, development);
            var summary = report.summary;
            Debug.Log($"[Shards][Build] result={summary.result} output={summary.outputPath} bytes={summary.totalSize} errors={summary.totalErrors} warnings={summary.totalWarnings} seconds={summary.totalTime.TotalSeconds:F0}");

            if (summary.result != BuildResult.Succeeded)
            {
                if (Application.isBatchMode)
                {
                    EditorApplication.Exit(1);
                }

                throw new InvalidOperationException($"构建失败:{summary.result}");
            }
        }

        public static BuildReport BuildWindows64(string outputExePath, bool development)
        {
            if (!File.Exists(MainSceneGenerator.ScenePath))
            {
                throw new FileNotFoundException($"找不到 {MainSceneGenerator.ScenePath},请先运行资产生成(tools/unity.ps1 generate)。");
            }

            var outputDirectory = Path.GetDirectoryName(Path.GetFullPath(outputExePath));
            CleanOutputDirectory(outputDirectory);
            Directory.CreateDirectory(outputDirectory);

            var options = new BuildPlayerOptions
            {
                scenes = new[] { MainSceneGenerator.ScenePath },
                locationPathName = outputExePath,
                target = BuildTarget.StandaloneWindows64,
                subtarget = (int)StandaloneBuildSubtarget.Player,
                options = development ? BuildOptions.Development : BuildOptions.None,
            };
            return BuildPipeline.BuildPlayer(options);
        }

        private static void CleanOutputDirectory(string outputDirectory)
        {
            // 只清理工程 Build/ 目录之内的旧产物,避免误删别处的文件夹。
            var buildRoot = Path.GetFullPath("Build") + Path.DirectorySeparatorChar;
            var inside = (outputDirectory + Path.DirectorySeparatorChar).StartsWith(buildRoot, StringComparison.OrdinalIgnoreCase);
            if (inside && Directory.Exists(outputDirectory))
            {
                Directory.Delete(outputDirectory, true);
            }
        }
    }
}
