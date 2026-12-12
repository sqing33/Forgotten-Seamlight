using System;
using System.Collections;
using Shards.Game.Screenshots;
using UnityEngine;

namespace Shards.Game.Rendering.Capture
{
    /// <summary>
    /// 渲染任务的截图场景点(design.md D21):
    /// <list type="bullet">
    /// <item><c>style-pastoral-threequarter</c>:田园验收场景,按参考图的四分之三俯视构图;</item>
    /// <item><c>style-pastoral-shoulder</c>:同一场景,越肩镜头;</item>
    /// <item><c>style-pastoral-topdown</c>:同一场景,正上方正交镜头(2D 俯视档位);</item>
    /// <item><c>readability-bright</c> / <c>readability-dark</c>:同一组可读性元素在亮背景和暗背景上。</item>
    /// </list>
    /// </summary>
    public static class RenderingScreenshotPoints
    {
        public const string PastoralThreeQuarter = "style-pastoral-threequarter";
        public const string PastoralShoulder = "style-pastoral-shoulder";
        public const string PastoralTopDown = "style-pastoral-topdown";
        public const string ReadabilityBright = "readability-bright";
        public const string ReadabilityDark = "readability-dark";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            ScreenshotPoints.Register(new ShowcasePoint(PastoralThreeQuarter,
                "田园验收场景:按参考图的四分之三俯视构图(赛璐璐角色、替身敌人、水彩场景、可读性元素)。", FrameThreeQuarter));
            ScreenshotPoints.Register(new ShowcasePoint(PastoralShoulder,
                "田园验收场景:越肩镜头。", FrameShoulder));
            ScreenshotPoints.Register(new ShowcasePoint(PastoralTopDown,
                "田园验收场景:正上方正交镜头(2D 俯视)。", FrameTopDown));
            ScreenshotPoints.Register(new ReadabilityPoint(ReadabilityBright, "可读性元素在亮背景上(日光下的浅色地面)。", true));
            ScreenshotPoints.Register(new ReadabilityPoint(ReadabilityDark, "可读性元素在暗背景上(无主光、浓雾里的深色地面)。", false));
        }

        /// <summary>参考图的构图:镜头在角色前方、略高,俯角约 16 度,地平线落在画面上方。</summary>
        public static void FrameThreeQuarter(Camera camera, StyleShowcase showcase)
        {
            camera.orthographic = false;
            camera.fieldOfView = 46f;
            camera.nearClipPlane = 0.3f;
            camera.farClipPlane = 1200f;
            camera.transform.position = new Vector3(0.5f, 3.35f, -7.6f);
            camera.transform.LookAt(new Vector3(0.2f, 1.2f, 0.2f));
        }

        /// <summary>越肩镜头:在角色右后方、略高于肩,看向角色面朝的方向。</summary>
        public static void FrameShoulder(Camera camera, StyleShowcase showcase)
        {
            var forward = showcase.CharacterForward;
            var right = Vector3.Cross(Vector3.up, forward);
            camera.orthographic = false;
            camera.fieldOfView = 60f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 1200f;
            var origin = showcase.Character.position;
            camera.transform.position = origin - forward * 3.1f + right * 0.75f + Vector3.up * 2.05f;
            camera.transform.LookAt(origin + forward * 6f + Vector3.up * 1.0f);
        }

        /// <summary>2D 俯视:正上方的正交镜头。</summary>
        public static void FrameTopDown(Camera camera, StyleShowcase showcase)
        {
            camera.orthographic = true;
            camera.orthographicSize = 7.5f;
            camera.nearClipPlane = 0.3f;
            camera.farClipPlane = 100f;
            camera.transform.position = new Vector3(0f, 40f, 0.6f);
            camera.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        }

        private sealed class ShowcasePoint : IScreenshotPoint
        {
            private readonly Action<Camera, StyleShowcase> _frame;

            public ShowcasePoint(string id, string description, Action<Camera, StyleShowcase> frame)
            {
                Id = id;
                Description = description;
                _frame = frame;
            }

            public string Id { get; }

            public string Description { get; }

            public IEnumerator Setup(ScreenshotContext context)
            {
                var rendering = context.Bootstrap.Rendering;
                var showcase = StyleShowcase.Build(rendering, context.Seed);
                _frame(context.Camera, showcase);
                rendering.Style.ConfigureCamera(context.Camera);
                yield return null;
            }
        }

        private sealed class ReadabilityPoint : IScreenshotPoint
        {
            private readonly bool _bright;

            public ReadabilityPoint(string id, string description, bool bright)
            {
                Id = id;
                Description = description;
                _bright = bright;
            }

            public string Id { get; }

            public string Description { get; }

            public IEnumerator Setup(ScreenshotContext context)
            {
                ReadabilityComparisonScene.Build(context.Bootstrap.Rendering, context.Camera, _bright);
                yield return null;
            }
        }
    }
}
