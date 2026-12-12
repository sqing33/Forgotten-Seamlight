using System;
using System.Collections;
using System.Collections.Generic;
using Shards.Game.Boot;
using Shards.Game.Screenshots;
using UnityEngine;

namespace Shards.Game.Rendering.Capture
{
    /// <summary>
    /// 帧时间测量(design.md D21 的"性能"一栏在渲染任务里的用法):独立构建带
    /// <c>-shardsFrameTime &lt;场景点&gt;</c> 启动时,摆好该截图场景点,关掉垂直同步,
    /// 预热之后记录一段连续帧的帧间隔,把统计结果写进日志然后退出。
    /// 编辑器的批处理模式没有逐帧渲染,这个测量只在独立构建里有意义。
    /// </summary>
    /// <example>
    /// <c>Shards.exe -screen-fullscreen 0 -screen-width 1920 -screen-height 1080 -shardsFrameTime style-pastoral-threequarter -logFile frametime.log</c>
    /// </example>
    public sealed class FrameTimeProbe : MonoBehaviour
    {
        public const string Argument = "-shardsFrameTime";

        /// <summary>写在日志里的行首标记。</summary>
        public const string LogPrefix = "[Shards][FrameTime]";

        private const int WarmupFrames = 180;
        private const int SampleFrames = 900;
        private const float WatchdogSeconds = 90f;

        private float _startedAt;
        private bool _finished;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            var pointId = LaunchOptions.GetValue(Environment.GetCommandLineArgs(), Argument);
            if (string.IsNullOrEmpty(pointId))
            {
                return;
            }

            var bootstrap = FindAnyObjectByType<GameBootstrap>();
            if (bootstrap == null || bootstrap.StartupFailed)
            {
                Debug.LogError($"{LogPrefix} 失败:启动对象不可用。");
                AppExit.Quit(1);
                return;
            }

            bootstrap.gameObject.AddComponent<FrameTimeProbe>().Begin(bootstrap, pointId);
        }

        private void Begin(GameBootstrap bootstrap, string pointId)
        {
            _startedAt = Time.realtimeSinceStartup;
            StartCoroutine(Run(bootstrap, pointId));
        }

        private void Update()
        {
            if (!_finished && Time.realtimeSinceStartup - _startedAt > WatchdogSeconds)
            {
                _finished = true;
                Debug.LogError($"{LogPrefix} 失败:{WatchdogSeconds} 秒内没有测完。");
                AppExit.Quit(1);
            }
        }

        private IEnumerator Run(GameBootstrap bootstrap, string pointId)
        {
            var point = ScreenshotPoints.Find(pointId);
            if (point == null)
            {
                _finished = true;
                Debug.LogError($"{LogPrefix} 失败:没有名为 \"{pointId}\" 的场景点。");
                AppExit.Quit(1);
                yield break;
            }

            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;

            yield return point.Setup(new ScreenshotContext(bootstrap, bootstrap.Options.Seed ?? 1));

            for (var i = 0; i < WarmupFrames; i++)
            {
                yield return null;
            }

            var samples = new List<float>(SampleFrames);
            for (var i = 0; i < SampleFrames; i++)
            {
                yield return null;
                samples.Add(Time.unscaledDeltaTime * 1000f);
            }

            samples.Sort();
            var sum = 0f;
            foreach (var sample in samples)
            {
                sum += sample;
            }

            var average = sum / samples.Count;
            Debug.Log(FormattableString.Invariant(
                $"{LogPrefix} point={pointId} frames={samples.Count} resolution={Screen.width}x{Screen.height} avgMs={average:F3} medianMs={Percentile(samples, 0.5f):F3} p95Ms={Percentile(samples, 0.95f):F3} p99Ms={Percentile(samples, 0.99f):F3} maxMs={samples[samples.Count - 1]:F3} avgFps={1000f / average:F0} gpu=\"{SystemInfo.graphicsDeviceName}\" api={SystemInfo.graphicsDeviceType}"));

            _finished = true;
            AppExit.Quit(0);
        }

        private static float Percentile(List<float> sorted, float fraction)
        {
            var index = Mathf.Clamp(Mathf.RoundToInt((sorted.Count - 1) * fraction), 0, sorted.Count - 1);
            return sorted[index];
        }
    }
}
