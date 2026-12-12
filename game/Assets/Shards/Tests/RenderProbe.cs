using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Shards.Game.Rendering.Style;
using UnityEngine;
using UnityEngine.Rendering;

namespace Shards.Tests
{
    /// <summary>
    /// 渲染测试共用的工具:把镜头渲染到离屏纹理并读回像素(与截图工具同一条路径),以及按世界坐标取像素。
    /// 这类测试需要图形设备:<c>pwsh tools/unity.ps1 playmode -Graphics</c>。不带图形设备时它们被跳过。
    /// </summary>
    internal static class RenderProbe
    {
        public const int Width = 1920;
        public const int Height = 1080;

        // 材质创建后的头几次渲染不可信(见 docs/unity-workflow.md),所以多渲染几帧再读回。
        private const int SettleFrames = 5;

        public static void RequireGraphics()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Assert.Ignore("这个测试要真的渲染,需要图形设备:pwsh tools/unity.ps1 playmode -Graphics");
            }

#if UNITY_EDITOR
            // 编辑器默认异步编译着色器,没编完的物体会先用占位着色器画出来。
            UnityEditor.ShaderUtil.allowAsyncCompilation = false;
#endif
        }

        /// <summary>渲染若干帧后读回最后一帧。</summary>
        public static IEnumerator Capture(Camera camera, Action<Frame> onCaptured)
        {
            camera.aspect = Width / (float)Height;
            var target = RenderTexture.GetTemporary(new RenderTextureDescriptor(Width, Height, RenderTextureFormat.ARGB32, 24) { sRGB = true });
            try
            {
                for (var i = 0; i < SettleFrames; i++)
                {
                    var request = new RenderPipeline.StandardRequest { destination = target };
                    Assert.That(RenderPipeline.SupportsRenderRequest(camera, request), Is.True, "当前渲染管线不支持渲染请求。");
                    RenderPipeline.SubmitRenderRequest(camera, request);
                    yield return null;
                }

                var previous = RenderTexture.active;
                RenderTexture.active = target;
                var image = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
                image.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                image.Apply();
                RenderTexture.active = previous;
                var pixels = image.GetPixels32();
                UnityEngine.Object.Destroy(image);
                onCaptured(new Frame(pixels, camera));
            }
            finally
            {
                RenderTexture.ReleaseTemporary(target);
            }
        }

        /// <summary>只在测试里使用的第二份风格档案:颜色故意和田园完全不同,用来证明换肤确实发生。</summary>
        public static WorldStyleProfile CreateThrowawayProfile()
        {
            var slots = new Dictionary<StyleSlot, StyleMaterialRecipe>
            {
                [StyleSlot.CharacterBody] = new CelRecipe
                {
                    BaseColor = new Color32(40, 220, 200, 255),
                    ShadowTint = new Color32(255, 150, 150, 255),
                    OutlineColor = new Color32(255, 255, 255, 255),
                    ToneSteps = 2,
                    VertexColorAmount = 0f,
                    PaperGrain = 0f,
                },
                [StyleSlot.EnemyBody] = new CelRecipe
                {
                    BaseColor = new Color32(40, 230, 90, 255),
                    ShadowTint = new Color32(255, 160, 160, 255),
                    OutlineColor = new Color32(250, 250, 250, 255),
                    ToneSteps = 2,
                    PaperGrain = 0f,
                },
                [StyleSlot.Ground] = new WatercolorRecipe
                {
                    BaseColor = new Color32(150, 70, 190, 255),
                    WashColor = new Color32(120, 60, 170, 255),
                },
            };
            var environment = new WorldStyleEnvironment
            {
                SkyZenith = new Color32(20, 0, 40, 255),
                SkyHorizon = new Color32(200, 40, 160, 255),
                BackgroundColor = new Color32(60, 0, 80, 255),
                SunColor = new Color32(255, 225, 255, 255),
                SunIntensity = 1.2f,
                SunEuler = new Vector3(35f, 120f, 0f),
            };
            return new WorldStyleProfile("test-neon", slots, environment);
        }

        public static float Luminance(Color32 color)
        {
            var linear = ((Color)color).linear;
            return 0.2126f * linear.r + 0.7152f * linear.g + 0.0722f * linear.b;
        }

        public static float ContrastRatio(Color32 a, Color32 b)
        {
            var la = Luminance(a);
            var lb = Luminance(b);
            return (Mathf.Max(la, lb) + 0.05f) / (Mathf.Min(la, lb) + 0.05f);
        }

        public static int MaxChannelDifference(Color32 a, Color32 b)
        {
            return Mathf.Max(Mathf.Abs(a.r - b.r), Mathf.Max(Mathf.Abs(a.g - b.g), Mathf.Abs(a.b - b.b)));
        }

        public static bool Near(Color32 a, Color32 b, int tolerance) => MaxChannelDifference(a, b) <= tolerance;

        public static string Describe(Color32 color) => $"#{color.r:X2}{color.g:X2}{color.b:X2}";

        /// <summary>读回的一帧。像素按行存放,第 0 行在画面底部。</summary>
        public sealed class Frame
        {
            public Frame(Color32[] pixels, Camera camera)
            {
                Pixels = pixels;
                Camera = camera;
            }

            public Color32[] Pixels { get; }

            public Camera Camera { get; }

            public Color32 At(int x, int y) => Pixels[Mathf.Clamp(y, 0, Height - 1) * Width + Mathf.Clamp(x, 0, Width - 1)];

            /// <summary>世界坐标对应的像素坐标(原点在左下)。</summary>
            public Vector2Int PixelOf(Vector3 world)
            {
                var viewport = Camera.WorldToViewportPoint(world);
                return new Vector2Int(Mathf.FloorToInt(viewport.x * Width), Mathf.FloorToInt(viewport.y * Height));
            }

            public Color32 AtWorld(Vector3 world)
            {
                var pixel = PixelOf(world);
                return At(pixel.x, pixel.y);
            }

            public int Count(Func<Color32, bool> predicate)
            {
                var count = 0;
                for (var i = 0; i < Pixels.Length; i++)
                {
                    if (predicate(Pixels[i]))
                    {
                        count++;
                    }
                }

                return count;
            }
        }
    }
}
