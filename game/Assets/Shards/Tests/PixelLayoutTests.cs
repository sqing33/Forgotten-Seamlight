using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Shards.Game.Rooms;
using Shards.Game.Views;

namespace Shards.Tests
{
    /// <summary>共享数据目录(Data)的像素登记完整性:世界注册、原生敌人、本地化键与布局模板。</summary>
    public sealed class PixelLayoutTests
    {
        [Test]
        public void 像素数据目录_含世界注册_原生敌人与本地化键()
        {
            var dir = PixelLayouts.DefaultDirectory;
            Assert.That(Directory.Exists(dir), Is.True, "共享 Data 目录应存在。");

            var worlds = JArray.Parse(File.ReadAllText(Path.Combine(dir, "worlds.json")));
            var pixel = worlds.Children<JObject>().FirstOrDefault(w => (string)w["id"] == PixelLayouts.WorldId);
            Assert.That(pixel, Is.Not.Null, "worlds.json 应注册 world.pixel。");
            Assert.That(pixel["viewModes"].Values<string>(), Is.EquivalentTo(new[] { "topDown2D" }));

            var enemies = JArray.Parse(File.ReadAllText(Path.Combine(dir, "enemies.json")));
            var hopper = enemies.Children<JObject>().FirstOrDefault(e => (string)e["id"] == "enemy.pixel_gridhopper");
            Assert.That(hopper, Is.Not.Null, "enemies.json 应有格跳虫。");
            Assert.That((string)hopper["attacks"][0]["delivery"], Is.EqualTo("charge"), "格跳虫应是突进敌人。");
            Assert.That((float)hopper["attacks"][0]["timeline"]["lunge"],
                Is.EqualTo(PixelWorld.ChargeCells * PixelWorld.GridSize).Within(0.001f), "突进距离应固定在两格上。");
            Assert.That(hopper["worlds"].Values<string>(), Is.EquivalentTo(new[] { PixelLayouts.WorldId }));

            var loc = JObject.Parse(File.ReadAllText(Path.Combine(dir, "localization", "zh-Hans.json")));
            foreach (var key in new[] { "world.pixel.name", "world.pixel.rule.name", "world.pixel.rule.desc", "enemy.pixel_gridhopper.name" })
            {
                Assert.That(loc[key], Is.Not.Null, $"本地化键 {key} 应在共享 Data 的像素登记里。");
            }
        }

        [Test]
        public void 像素布局_通过校验_战斗图战术互异()
        {
            var source = PixelLayouts.LoadSource();
            var templates = source.Templates.Where(t => t.Id.StartsWith("pixel.", StringComparison.Ordinal)).ToList();
            Assert.That(templates.Count, Is.GreaterThanOrEqualTo(3), "至少两张战斗图加一张功能图。");

            var combat = templates.Where(t => t.Function == RoomFunction.Combat).ToList();
            Assert.That(combat.Count, Is.GreaterThanOrEqualTo(2), "每个启用视角组合至少两张战斗图。");

            // 战术互异:墙与掩体的几何签名不得相同(不同颜色不能充当第二张图)。
            var signatures = combat.Select(SignatureOf).ToList();
            Assert.That(signatures.Distinct().Count(), Is.EqualTo(signatures.Count), "两张战斗图的掩体/墙体布局必须不同。");

            foreach (var template in templates)
            {
                Assert.That(template.World, Is.EqualTo(PixelLayouts.WorldId));
                Assert.That(template.ViewMode, Is.EqualTo(ViewModeId.TopDown2D), "像素世界当前只启用 2D 俯视档。");
            }

            foreach (var template in combat)
            {
                Assert.That(LayoutOf(template).EnemySpawns.Count, Is.GreaterThanOrEqualTo(8), "战斗模板至少 8 个敌人出现点。");
            }

            foreach (var template in templates.Where(t => t.Function != RoomFunction.Combat))
            {
                Assert.That(LayoutOf(template).EnemySpawns.Count, Is.Zero, "非战斗模板不应有敌人出现点。");
            }
        }

        private static RoomLayout LayoutOf(IRoomTemplate template) => ((LayoutRoomTemplate)template).Layout;

        private static string SignatureOf(IRoomTemplate template)
        {
            var layout = LayoutOf(template);
            return string.Join("|", layout.Walls.Concat(layout.Cover)
                .Select(box => $"{box.Center.x},{box.Center.y},{box.Size.x},{box.Size.y},{box.Yaw}")
                .OrderBy(s => s, StringComparer.Ordinal));
        }
    }
}
