using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Shards.Game.Boot;
using UnityEngine;
using UnityEngine.Rendering;

namespace Shards.Game.Screenshots
{
    /// <summary>
    /// 截图运行(design.md D21):命令行带 <c>-shardsScreenshot &lt;场景点&gt;</c> 启动时由启动对象挂上。
    /// 摆好场景点 → 用主镜头渲染到固定分辨率的离屏纹理 → 写成 PNG → 带退出码结束进程。
    /// 输出文件名固定为 <c>&lt;场景点&gt;-seed&lt;种子&gt;.png</c>。
    /// </summary>
    /// <remarks>
    /// 批处理模式的编辑器没有 Game 视图,所以这里显式提交一次渲染请求,而不是截屏幕。
    /// 屏幕空间的 UI Toolkit 界面通过 <c>UiRoot.BeginCapture</c> 画到同一张离屏纹理上,所以截图里也有界面。
    /// </remarks>
    public sealed class ScreenshotRunner : MonoBehaviour
    {
        public const int Width = 1920;
        public const int Height = 1080;

        /// <summary>写在日志里的行首标记,tools/unity.ps1 按它提取结果。</summary>
        public const string LogPrefix = "[Shards][Screenshot]";

        private const int DefaultSeed = 1;
        private const int SettleFrames = 5;
        private const float WatchdogSeconds = 120f;

        private float _startedAt;
        private bool _finished;

        public void Begin(GameBootstrap bootstrap)
        {
            _startedAt = Time.realtimeSinceStartup;
#if UNITY_EDITOR
            // 编辑器默认异步编译着色器,没编完的物体会先用青蓝色的占位着色器画出来;截图必须等真正的着色器。
            _asyncShaderCompilation = UnityEditor.ShaderUtil.allowAsyncCompilation;
            UnityEditor.ShaderUtil.allowAsyncCompilation = false;
#endif
            StartCoroutine(Run(bootstrap));
        }

#if UNITY_EDITOR
        private bool _asyncShaderCompilation;

        private void OnDestroy()
        {
            UnityEditor.ShaderUtil.allowAsyncCompilation = _asyncShaderCompilation;
        }
#endif

        private void Update()
        {
            if (!_finished && Time.realtimeSinceStartup - _startedAt > WatchdogSeconds)
            {
                Fail($"截图流程 {WatchdogSeconds} 秒内没有完成。");
            }
        }

        private IEnumerator Run(GameBootstrap bootstrap)
        {
            var options = bootstrap.Options;
            var point = ScreenshotPoints.Find(options.ScreenshotPoint);
            if (point == null)
            {
                var known = string.Join(", ", ScreenshotPoints.All.Select(p => p.Id).OrderBy(id => id));
                Fail($"没有名为 \"{options.ScreenshotPoint}\" 的场景点。可用的场景点:{known}");
                yield break;
            }

            var seed = options.Seed ?? DefaultSeed;
            var context = new ScreenshotContext(bootstrap, seed);

            // 手动推进场景点的协程,这样它抛出的异常会变成失败退出,而不是让进程挂到超时。
            IEnumerator setup;
            try
            {
                setup = point.Setup(context);
            }
            catch (Exception exception)
            {
                Fail($"场景点 {point.Id} 搭建失败:{exception}");
                yield break;
            }

            while (true)
            {
                object current;
                try
                {
                    if (setup == null || !setup.MoveNext())
                    {
                        break;
                    }

                    current = setup.Current;
                }
                catch (Exception exception)
                {
                    Fail($"场景点 {point.Id} 搭建失败:{exception}");
                    yield break;
                }

                yield return current;
            }

            // 批处理模式没有 Game 视图在逐帧渲染,所以这里在稳定帧里自己每帧渲染一次,最后读回最后一帧。
            // 只渲染一次是不够的:材质创建后的第一次渲染里,SRP Batcher 的逐材质数据还没更新,
            // 所有物体会被画成同一个材质的颜色(6000.7.0f1 实测)。
            var target = RenderTexture.GetTemporary(new RenderTextureDescriptor(Width, Height, RenderTextureFormat.ARGB32, 24) { sRGB = true });
            try
            {
                // 界面叠在镜头画面之上:镜头在这里(Update 之后)画进目标纹理,UI Toolkit 面板随后在同一帧的
                // 渲染阶段不清屏地画到同一张纹理上。下面的循环每帧先画镜头再让出一帧,读回时面板已经画过了。
                bootstrap.Ui.BeginCapture(target);
                for (var i = 0; i < SettleFrames; i++)
                {
                    try
                    {
                        RenderFrame(context.Camera, target);
                    }
                    catch (Exception exception)
                    {
                        Fail($"渲染失败:{exception}");
                        yield break;
                    }

                    yield return null;
                }

                try
                {
                    var directory = string.IsNullOrEmpty(options.ScreenshotDirectory)
                        ? Path.Combine(Application.persistentDataPath, "screenshots")
                        : options.ScreenshotDirectory;
                    Directory.CreateDirectory(directory);
                    var path = Path.Combine(directory, $"{point.Id}-seed{seed}.png");

                    var image = ReadBack(target);
                    var stats = Analyze(image);
                    File.WriteAllBytes(path, image.EncodeToPNG());
                    Destroy(image);

                    Debug.Log($"{LogPrefix} saved={path} size={Width}x{Height} point={point.Id} seed={seed} distinctColors={stats.DistinctColors} uniform={stats.IsUniform}");
                }
                catch (Exception exception)
                {
                    Fail($"截图失败:{exception}");
                    yield break;
                }
            }
            finally
            {
                if (bootstrap.Ui != null)
                {
                    bootstrap.Ui.EndCapture();
                }

                RenderTexture.ReleaseTemporary(target);
            }

            _finished = true;
            AppExit.Quit(0);
        }

        private void Fail(string message)
        {
            _finished = true;
            Debug.LogError($"{LogPrefix} 失败:{message}");
            AppExit.Quit(1);
        }

        private static void RenderFrame(Camera camera, RenderTexture target)
        {
            camera.aspect = target.width / (float)target.height;
            try
            {
                var request = new RenderPipeline.StandardRequest { destination = target };
                if (!RenderPipeline.SupportsRenderRequest(camera, request))
                {
                    throw new NotSupportedException("当前渲染管线不支持对这台镜头提交 StandardRequest 渲染请求。");
                }

                RenderPipeline.SubmitRenderRequest(camera, request);
            }
            finally
            {
                camera.ResetAspect();
            }
        }

        private static Texture2D ReadBack(RenderTexture source)
        {
            var previousActive = RenderTexture.active;
            try
            {
                RenderTexture.active = source;
                var image = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false);
                image.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
                image.Apply();
                return image;
            }
            finally
            {
                RenderTexture.active = previousActive;
            }
        }

        private static (int DistinctColors, bool IsUniform) Analyze(Texture2D image)
        {
            // 抽样统计颜色数,用来在日志里标出"整张图只有一种颜色"(黑屏或空画面)。
            var pixels = image.GetPixels32();
            var colors = new HashSet<int>();
            const int step = 97;
            const int cap = 4096;
            for (var i = 0; i < pixels.Length && colors.Count < cap; i += step)
            {
                var pixel = pixels[i];
                colors.Add((pixel.r << 16) | (pixel.g << 8) | pixel.b);
            }

            return (colors.Count, colors.Count <= 1);
        }
    }
}
