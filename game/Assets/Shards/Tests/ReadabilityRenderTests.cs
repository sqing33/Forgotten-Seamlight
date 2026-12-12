using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Shards.Game.Boot;
using Shards.Game.Rendering;
using Shards.Game.Rendering.Capture;
using Shards.Game.Rendering.Readability;
using Shards.Game.Rendering.Style;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 任务 9.1:可读性着色器与全局色表(design.md D16;规格 shard-worlds"跨画风的可读性颜色语言")。
    /// 渲染测试读回像素,证明同一个预警在亮背景和暗背景上颜色逐像素相同、轮廓清晰,
    /// 并且不受光照、雾和世界风格档案影响。
    /// </summary>
    public sealed class ReadabilityRenderTests
    {
        // 渲染目标是 HDR 中间纹理(各通道 5 到 6 位尾数)再转 8 位 sRGB,所以与色表的理论值之间允许小的量化误差;
        // 亮暗两张图之间不允许任何误差。
        private const int PaletteTolerance = 6;

        [UnityTest]
        public IEnumerator Telegraph_HasTheSameColoursOnBrightAndDarkBackgrounds()
        {
            RenderProbe.RequireGraphics();
            yield return TestScenes.LoadMain();
            var bootstrap = TestScenes.FindBootstrap();
            var camera = bootstrap.MainCamera;

            RenderProbe.Frame bright = null;
            var brightScene = ReadabilityComparisonScene.Build(bootstrap.Rendering, camera, true);
            yield return RenderProbe.Capture(camera, frame => bright = frame);
            Object.Destroy(brightScene.Root.gameObject);
            yield return null;

            RenderProbe.Frame dark = null;
            ReadabilityComparisonScene.Build(bootstrap.Rendering, camera, false);
            yield return RenderProbe.Capture(camera, frame => dark = frame);

            // 两张图的背景确实一亮一暗。
            var backgroundPoint = new Vector3(0f, 0f, 5.5f);
            var brightBackground = bright.AtWorld(backgroundPoint);
            var darkBackground = dark.AtWorld(backgroundPoint);
            Assert.That(RenderProbe.Luminance(brightBackground), Is.GreaterThan(0.5f), $"亮背景不够亮:{RenderProbe.Describe(brightBackground)}");
            Assert.That(RenderProbe.Luminance(darkBackground), Is.LessThan(0.05f), $"暗背景不够暗:{RenderProbe.Describe(darkBackground)}");

            // 圆形预警的描边、色带、已推进区:两张图逐像素相同,并且就是色表里的颜色。
            var danger = ReadabilityPalette.Get(ReadabilityRole.HostileDanger);
            var expected = new Dictionary<string, Color32>
            {
                ["edge"] = danger.Edge,
                ["band"] = danger.Fill,
                ["filled"] = danger.Fill,
            };
            foreach (var pair in ReadabilityComparisonScene.CircleSamplePoints())
            {
                AssertSamePixel(bright, dark, pair.Value, expected[pair.Key], $"圆形预警的 {pair.Key}");
            }

            // 投射物与拾取物的中心是各自的高亮芯色。
            AssertSamePixel(bright, dark, ReadabilityComparisonScene.HostileShotPosition,
                ReadabilityPalette.Get(ReadabilityRole.HostileProjectile).Core, "敌方投射物的中心");
            AssertSamePixel(bright, dark, ReadabilityComparisonScene.FriendlyShotPosition,
                ReadabilityPalette.Get(ReadabilityRole.FriendlyProjectile).Core, "己方投射物的中心");
            AssertSamePixel(bright, dark, ReadabilityComparisonScene.PickupPosition,
                ReadabilityPalette.Get(ReadabilityRole.Pickup).Core, "拾取物的中心");

            // 整张图:每种主色占的像素数在两张图里相同(形状与颜色都没变)。
            foreach (var role in ReadabilityPalette.Roles)
            {
                Color32 fill = ReadabilityPalette.Get(role).Fill;
                var inBright = bright.Count(pixel => RenderProbe.Near(pixel, fill, PaletteTolerance));
                var inDark = dark.Count(pixel => RenderProbe.Near(pixel, fill, PaletteTolerance));
                if (role == ReadabilityRole.FriendlyProjectile || role == ReadabilityRole.HostileProjectile)
                {
                    // 小球上的主色只是一圈过渡带,像素少,只要求两边一致。
                    Assert.That(inDark, Is.EqualTo(inBright).Within(Mathf.Max(8, inBright / 50)), $"{role} 主色的像素数");
                    continue;
                }

                Assert.That(inBright, Is.GreaterThan(400), $"亮背景图里应该有 {role} 的主色 {RenderProbe.Describe(fill)}");
                Assert.That(inDark, Is.EqualTo(inBright).Within(inBright / 33 + 4), $"{role} 主色的像素数在亮暗两张图里应该相同");
            }
        }

        [UnityTest]
        public IEnumerator Telegraph_OutlineSeparatesItFromBothBackgrounds()
        {
            RenderProbe.RequireGraphics();
            yield return TestScenes.LoadMain();
            var bootstrap = TestScenes.FindBootstrap();
            var camera = bootstrap.MainCamera;
            var danger = ReadabilityPalette.Get(ReadabilityRole.HostileDanger);

            foreach (var brightBackground in new[] { true, false })
            {
                RenderProbe.Frame frame = null;
                var scene = ReadabilityComparisonScene.Build(bootstrap.Rendering, camera, brightBackground);
                yield return RenderProbe.Capture(camera, captured => frame = captured);

                // 从圆外沿 +X 往圆心扫:背景 → 对比描边 → 主色色带,顺序固定,描边至少两个像素宽。
                var center = ReadabilityComparisonScene.CirclePosition;
                var outside = frame.PixelOf(center + new Vector3(ReadabilityComparisonScene.CircleRadius + 0.3f, 0f, 0f));
                var inside = frame.PixelOf(center + new Vector3(ReadabilityComparisonScene.CircleRadius - 0.3f, 0f, 0f));
                Assert.That(outside.x, Is.GreaterThan(inside.x));

                var edgePixels = 0;
                var bandPixels = 0;
                var sawBandBeforeEdge = false;
                for (var x = outside.x; x >= inside.x; x--)
                {
                    var pixel = frame.At(x, outside.y);
                    if (RenderProbe.Near(pixel, danger.Edge, PaletteTolerance))
                    {
                        edgePixels++;
                        sawBandBeforeEdge |= bandPixels > 0;
                    }
                    else if (RenderProbe.Near(pixel, danger.Fill, PaletteTolerance))
                    {
                        bandPixels++;
                    }
                }

                var label = brightBackground ? "亮背景" : "暗背景";
                Assert.That(edgePixels, Is.GreaterThanOrEqualTo(2), $"{label}:预警外缘应该有一圈对比描边");
                Assert.That(bandPixels, Is.GreaterThanOrEqualTo(3), $"{label}:描边里面应该是主色色带");
                Assert.That(sawBandBeforeEdge, Is.False, $"{label}:描边应该在色带的外侧");

                // 轮廓清晰:背景与描边之间、或描边与色带之间,至少有一处对比度不低于 3。
                var background = frame.At(outside.x, outside.y);
                var strongest = Mathf.Max(
                    RenderProbe.ContrastRatio(background, danger.Edge),
                    RenderProbe.ContrastRatio(danger.Edge, danger.Fill));
                Assert.That(strongest, Is.GreaterThanOrEqualTo(3f), $"{label}:背景 {RenderProbe.Describe(background)} 上的轮廓对比度不够");

                Object.Destroy(scene.Root.gameObject);
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator Readability_IgnoresTheWorldStyleProfile_WhileAStyledEnemyIsReskinned()
        {
            RenderProbe.RequireGraphics();
            yield return TestScenes.LoadMain();
            var bootstrap = TestScenes.FindBootstrap();
            var camera = bootstrap.MainCamera;
            var rendering = bootstrap.Rendering;

            var scene = ReadabilityComparisonScene.Build(rendering, camera, true);

            // 场景里再放一个走风格档案的替身敌人。
            var enemyPosition = new Vector3(0f, 0.8f, -4.2f);
            var enemy = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.Destroy(enemy.GetComponent<Collider>());
            enemy.transform.SetParent(scene.Root, false);
            enemy.transform.position = enemyPosition;
            enemy.transform.localScale = Vector3.one * 1.6f;
            rendering.Style.Bind(enemy.GetComponent<Renderer>(), StyleSlot.EnemyBody);

            RenderProbe.Frame pastoral = null;
            yield return RenderProbe.Capture(camera, frame => pastoral = frame);

            // 换成另一个世界的风格:主光变成洋红色、换了方向,敌人和天空都换了。
            rendering.Style.SetProfile(RenderProbe.CreateThrowawayProfile());
            RenderProbe.Frame neon = null;
            yield return RenderProbe.Capture(camera, frame => neon = frame);

            foreach (var pair in ReadabilityComparisonScene.CircleSamplePoints())
            {
                var before = pastoral.AtWorld(pair.Value);
                var after = neon.AtWorld(pair.Value);
                Assert.That(RenderProbe.MaxChannelDifference(before, after), Is.Zero,
                    $"换画风后预警的 {pair.Key} 变了:{RenderProbe.Describe(before)} → {RenderProbe.Describe(after)}");
            }

            foreach (var point in new[]
                     {
                         ReadabilityComparisonScene.HostileShotPosition,
                         ReadabilityComparisonScene.FriendlyShotPosition,
                         ReadabilityComparisonScene.PickupPosition,
                     })
            {
                Assert.That(RenderProbe.MaxChannelDifference(pastoral.AtWorld(point), neon.AtWorld(point)), Is.Zero,
                    "换画风后投射物或拾取物的颜色变了。");
            }

            // 同一个敌人确实换了肤:田园下是深色,换画风后是亮绿色。
            var enemyBefore = pastoral.AtWorld(enemyPosition);
            var enemyAfter = neon.AtWorld(enemyPosition);
            Assert.That(RenderProbe.MaxChannelDifference(enemyBefore, enemyAfter), Is.GreaterThan(60),
                $"敌人没有换肤:{RenderProbe.Describe(enemyBefore)} → {RenderProbe.Describe(enemyAfter)}");
            Assert.That(enemyAfter.g, Is.GreaterThan(enemyAfter.r).And.GreaterThan(enemyAfter.b), "换画风后的敌人应该是绿色的。");
        }

        private static void AssertSamePixel(RenderProbe.Frame bright, RenderProbe.Frame dark, Vector3 world, Color32 expected, string what)
        {
            // 对比描边只有三四个像素宽,取样点两侧就是抗锯齿的过渡。所以在取样点左右三个像素里,
            // 找亮背景图上最接近色表颜色的那个像素,再去暗背景图的同一个像素位置比较。
            var center = bright.PixelOf(world);
            var best = center;
            var bestDifference = int.MaxValue;
            for (var dx = -3; dx <= 3; dx++)
            {
                var difference = RenderProbe.MaxChannelDifference(bright.At(center.x + dx, center.y), expected);
                if (difference < bestDifference)
                {
                    bestDifference = difference;
                    best = new Vector2Int(center.x + dx, center.y);
                }
            }

            var onBright = bright.At(best.x, best.y);
            var onDark = dark.At(best.x, best.y);
            Assert.That(RenderProbe.Near(onBright, expected, PaletteTolerance), Is.True,
                $"{what}:画出来是 {RenderProbe.Describe(onBright)},色表里是 {RenderProbe.Describe(expected)}。");
            Assert.That(RenderProbe.MaxChannelDifference(onBright, onDark), Is.Zero,
                $"{what}:亮背景上是 {RenderProbe.Describe(onBright)},暗背景上是 {RenderProbe.Describe(onDark)}。");
        }
    }
}
