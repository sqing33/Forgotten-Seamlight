using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 彩色玻璃六张战斗布局的目录验收:数据校验、每个启用视角两张战术不同的图、
    /// 2D 档单一水平面、3D 档有够得着的高低差,以及光路夹具与布局几何自洽。
    /// </summary>
    public sealed class StainedGlassLayoutTests : GameplayTestBase
    {
        public static readonly IEnumerable<string> AllIds = new[]
        {
            "glass.ots.combat.rose-nave",
            "glass.ots.combat.triforium",
            "glass.fp.combat.choir",
            "glass.fp.combat.lantern",
            "glass.td2d.combat.lattice",
            "glass.td2d.combat.fountain",
        };

        [Test]
        public void SixCombatLayouts_LoadAndValidate()
        {
            var source = StainedGlassLayouts.Source;
            Assert.That(source.Templates, Has.Count.EqualTo(6));
            foreach (var id in AllIds)
            {
                Assert.That(source.Find(id), Is.Not.Null, id);
                var template = (LayoutRoomTemplate)source.Find(id);
                Assert.That(template.World, Is.EqualTo(StainedGlassLayouts.WorldId), id);
                Assert.That(template.Function, Is.EqualTo(RoomFunction.Combat), id);
                Assert.That(template.Layout.ScaleFactor, Is.EqualTo(5f), id + " 按核心层统一比例 ×5 放大");
                Assert.That(template.Layout.Arena.Size.x, Is.GreaterThanOrEqualTo(12f * template.Layout.ScaleFactor), id + " 场地宽按比例放大");
                Assert.That(template.Layout.Arena.WallHeight, Is.GreaterThanOrEqualTo(3f), id);
                Assert.That(template.Layout.Doors.Count(d => d.Role == RoomDoorRole.Exit), Is.EqualTo(3), id + " 出口数量");
                Assert.That(template.Layout.EnemySpawns, Has.Count.GreaterThanOrEqualTo(8), id + " 刷怪点数量");
                Assert.That(template.Layout.PlayerSpawn, Is.Not.Null, id);
            }
        }

        /// <summary>玻璃六图只保留包内专属根一份:共享 Crossing/rooms 与它的清单都不携带玻璃条目。</summary>
        [Test]
        public void SharedCrossingRoot_DoesNotCarryGlassLayouts()
        {
            var shared = Path.Combine(Application.streamingAssetsPath, "Crossing", "rooms");
            var index = JObject.Parse(File.ReadAllText(Path.Combine(shared, "index.json")));
            var ids = ((JArray)index["templates"]).Select(token => (string)token).ToArray();
            Assert.That(ids.Any(id => id.StartsWith("glass.")), Is.False, "共享 Crossing/rooms 清单不得登记玻璃布局。");
            Assert.That(Directory.GetFiles(shared, "glass.*.json"), Is.Empty, "共享 Crossing/rooms 不得携带玻璃布局副本。");
            var own = Path.Combine(Application.streamingAssetsPath, "StainedGlass", "rooms");
            Assert.That(Directory.GetFiles(own, "glass.*.json"), Has.Length.EqualTo(6), "玻璃六图只保留包内专属根这一份。");
        }

        [TestCase(ViewModeId.OverTheShoulder, "glass.ots.combat.rose-nave", "glass.ots.combat.triforium")]
        [TestCase(ViewModeId.FirstPerson, "glass.fp.combat.choir", "glass.fp.combat.lantern")]
        [TestCase(ViewModeId.TopDown2D, "glass.td2d.combat.lattice", "glass.td2d.combat.fountain")]
        public void PairsPerViewMode_AreTacticallyDifferent(ViewModeId mode, string first, string second)
        {
            Assert.That(StainedGlassLayouts.Resolve(first).ViewMode, Is.EqualTo(mode));
            Assert.That(StainedGlassLayouts.Resolve(second).ViewMode, Is.EqualTo(mode));
            var a = Signature(StainedGlassLayouts.LayoutOf(first));
            var b = Signature(StainedGlassLayouts.LayoutOf(second));
            Assert.That(a, Is.Not.EqualTo(b), "同一档位的两张图必须有可辨的战术差异(掩体/平台/刷怪点)。");
            Assert.That(StainedGlassLayouts.FixtureOf(first).Emitters.Count, Is.GreaterThan(0));
            Assert.That(StainedGlassLayouts.FixtureOf(second).Emitters.Count, Is.GreaterThan(0));
        }

        [TestCase("glass.ots.combat.rose-nave")]
        [TestCase("glass.ots.combat.triforium")]
        [TestCase("glass.fp.combat.choir")]
        [TestCase("glass.fp.combat.lantern")]
        public void ThreeDLayouts_HavePlatformAndCover(string id)
        {
            var layout = StainedGlassLayouts.LayoutOf(id);
            Assert.That(layout.Platforms, Is.Not.Empty, id);
            Assert.That(layout.Cover.Count + layout.Walls.Count, Is.GreaterThanOrEqualTo(3), id);
            foreach (var platform in layout.Platforms)
            {
                Assert.That(platform.Height, Is.GreaterThanOrEqualTo(0.5f), id);
            }
        }

        [TestCase("glass.td2d.combat.lattice")]
        [TestCase("glass.td2d.combat.fountain")]
        public void TopDown2DLayouts_AreSinglePlane(string id)
        {
            var layout = StainedGlassLayouts.LayoutOf(id);
            Assert.That(layout.Platforms, Is.Empty, id + " 2D 档不放平台");
            Assert.That(layout.Ramps, Is.Empty, id + " 2D 档不放坡道");
            foreach (var box in layout.Cover.Concat(layout.Walls))
            {
                Assert.That(box.Height, Is.GreaterThanOrEqualTo(2f), id + " 2D 档障碍要够高才读得出");
            }
        }

        [Test]
        public void FixturesStayInsideArena_AndKeepClearOfGeometry()
        {
            foreach (var id in AllIds)
            {
                var layout = StainedGlassLayouts.LayoutOf(id);
                var fixture = StainedGlassLayouts.FixtureOf(id);
                Assert.That(fixture.Emitters.Count, Is.GreaterThan(0), id);
                Assert.That(fixture.Mirrors.Count, Is.GreaterThan(0), id);
                var halfX = layout.Arena.Size.x * 0.5f;
                var halfZ = layout.Arena.Size.y * 0.5f;
                var edge = 0.5f * layout.ScaleFactor;
                var mirrorClearance = StainedGlassLightPath.MirrorRadius * 0.5f;
                foreach (var emitter in fixture.Emitters)
                {
                    Assert.That(Mathf.Abs(emitter.From.x), Is.LessThanOrEqualTo(halfX), id + " 窗在场地内");
                    Assert.That(Mathf.Abs(emitter.From.y), Is.LessThanOrEqualTo(halfZ), id + " 窗在场地内");
                }

                var boxes = layout.Walls.Concat(layout.Cover).Concat(layout.Platforms).ToList();
                foreach (var mirror in fixture.Mirrors)
                {
                    Assert.That(Mathf.Abs(mirror.Position.x), Is.LessThan(halfX - edge), id + " 棱镜在场地内");
                    Assert.That(Mathf.Abs(mirror.Position.y), Is.LessThan(halfZ - edge), id + " 棱镜在场地内");
                    foreach (var box in boxes)
                    {
                        Assert.That(
                            RoomGeometry.DistanceToFootprint(box.Center, box.Size, box.Yaw, mirror.Position),
                            Is.GreaterThan(mirrorClearance), id + $" 棱镜 {mirror.Position} 不该埋在几何体里");
                    }
                }
            }
        }

        [UnityTest]
        public IEnumerator EveryLayout_Builds_AndPassesRoomValidator()
        {
            foreach (var id in AllIds)
            {
                using var room = StainedGlassLayouts.Resolve(id).Build(new RoomBuildContext
                {
                    Config = TestScenes.FindBootstrap().Tuning.Rooms,
                    Style = slot => BootstrapLikeMaterial(),
                });
                var issues = RoomValidator.Validate(room, TestScenes.FindBootstrap().Tuning.Rooms);
                Assert.That(issues, Is.Empty, RoomTestSupport.Describe(issues) + " @" + id);
                yield return null;
            }
        }

        private static Material BootstrapLikeMaterial() => new Material(Shader.Find("Shards/Cel")) { name = "test" };

        private static string Signature(RoomLayout layout)
        {
            var builder = new StringBuilder();
            builder.Append(layout.Arena.Size.x).Append('x').Append(layout.Arena.Size.y).Append(';');
            foreach (var box in layout.Cover.OrderBy(b => b.Center.x).ThenBy(b => b.Center.y))
            {
                builder.Append('c').Append(box.Center.x).Append(',').Append(box.Center.y).Append(',').Append(box.Size.x).Append(',').Append(box.Size.y).Append(',').Append(box.Height).Append(';');
            }

            foreach (var box in layout.Walls)
            {
                builder.Append('w').Append(box.Center.x).Append(',').Append(box.Center.y).Append(';');
            }

            foreach (var platform in layout.Platforms)
            {
                builder.Append('p').Append(platform.Center.x).Append(',').Append(platform.Center.y).Append(',').Append(platform.Height).Append(';');
            }

            foreach (var ramp in layout.Ramps)
            {
                builder.Append('r').Append(ramp.Center.x).Append(',').Append(ramp.Center.y).Append(';');
            }

            foreach (var spawn in layout.EnemySpawns)
            {
                builder.Append('s').Append(spawn.Position.x).Append(',').Append(spawn.Position.z).Append(';');
            }

            return builder.ToString();
        }

        [Test]
        public void FixtureDirections_KeepHorizontalComponents()
        {
            // 走真实 JSON 解析路径:对角方向必须保住 Z 分量(落到 Vector2.y),纯 ±Z 不能被隐式转换清零。
            var triforium = StainedGlassLayouts.FixtureOf("glass.ots.combat.triforium");
            Assert.That(triforium.Emitters, Has.Count.EqualTo(4));
            foreach (var emitter in triforium.Emitters)
            {
                Assert.That(Mathf.Abs(emitter.Direction.x), Is.GreaterThan(0.5f), "对角光路保留 X 分量");
                Assert.That(Mathf.Abs(emitter.Direction.y), Is.GreaterThan(0.5f), "Z 分量被隐式转换丢掉就会退化成纯 ±X");
            }

            var lantern = StainedGlassLayouts.FixtureOf("glass.fp.combat.lantern");
            Assert.That(lantern.Emitters, Has.Count.EqualTo(4));
            var pureZ = 0;
            foreach (var emitter in lantern.Emitters)
            {
                Assert.That(emitter.Direction.sqrMagnitude, Is.GreaterThan(0.9f), "方向被清零的窗会被静默跳过");
                if (Mathf.Abs(emitter.Direction.y) > 0.9f)
                {
                    pureZ++;
                }
            }

            Assert.That(pureZ, Is.EqualTo(2), "lantern 有两扇纯 ±Z 的窗");
        }
    }
}
