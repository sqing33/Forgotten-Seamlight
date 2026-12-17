using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Shards.Core.Data;
using Shards.Game.Combat;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;

namespace Shards.Tests
{
    /// <summary>刺绣织锦世界的数据级校验:模板、世界表、运行表、房间计划与中文本地化键。不搭房间,不碰导航网格。</summary>
    public sealed class EmbroideryLayoutTests
    {
        private const string World = "world.embroidery";

        private static readonly string[] Templates =
        {
            "embroidery.ots.combat.embroidery-court",
            "embroidery.ots.combat.loom-workshop",
            "embroidery.ots.combat.drying-yard",
        };

        private static readonly string[] RoomDefs =
        {
            "room.embroidery.combat.a",
            "room.embroidery.combat.b",
            "room.embroidery.combat.c",
        };

        private static string DataDir => GameContent.DefaultDataDirectory;

        private static IRoomTemplateSource LoadCatalog(RoomScaleConfig scale) =>
            LayoutRoomTemplateSource.LoadOrThrow(new DirectoryContentSource(DataDir), new RoomBuildConfig { Scale = scale });

        [Test]
        public void Registry_DeclaresEmbroideryWorld_AcrossSharedTables()
        {
            var worlds = JArray.Parse(File.ReadAllText(Path.Combine(DataDir, "worlds.json")));
            var world = worlds.SingleOrDefault(w => (string)w["id"] == World);
            Assert.That(world, Is.Not.Null, "worlds.json 要登记 world.embroidery");
            Assert.That((string)world["nameKey"], Is.EqualTo("world.embroidery.name"));
            Assert.That((string)world["ruleNameKey"], Is.EqualTo("world.embroidery.rule.name"));
            Assert.That((string)world["ruleDescKey"], Is.EqualTo("world.embroidery.rule.desc"));
            Assert.That(((JArray)world["viewModes"]).Select(m => (string)m), Is.EqualTo(new[] { "overShoulder" }));

            var run = JObject.Parse(File.ReadAllText(Path.Combine(DataDir, "run.json")));
            var categories = ((JArray)run["layers"])
                .SelectMany(layer => (JArray)layer["roomCategories"])
                .Select(c => (string)c["world"] + "×" + (string)c["viewMode"]).ToList();
            Assert.That(categories, Does.Not.Contain("world.embroidery×overShoulder"), "刺绣织锦按 D01 属于发售后储备世界,不进入首发五层路线池");

            var plans = JArray.Parse(File.ReadAllText(Path.Combine(DataDir, "room_templates.json")));
            var defs = plans.Where(p => (string)p["world"] == World).ToList();
            Assert.That(defs, Has.Count.EqualTo(Templates.Length), "room_templates.json 要登记三张战斗房计划");
            Assert.That(defs.Select(d => (string)d["id"]).ToArray(), Is.EquivalentTo(RoomDefs));
            foreach (var def in defs)
            {
                Assert.That((string)def["viewMode"], Is.EqualTo("overShoulder"));
                Assert.That(((JArray)def["functions"]).Select(f => (string)f), Is.EquivalentTo(new[] { "combat", "elite", "hard" }));
                var id = (string)def["id"];
                Assert.That(PlanLayouts.Bindings().ContainsKey(id), Is.True, "PlanLayouts 要绑定 " + id);
            }
            Assert.That(PlanLayouts.Bindings().Values, Is.SupersetOf(Templates));

            var index = JObject.Parse(File.ReadAllText(Path.Combine(DataDir, "rooms", "index.json")));
            var ids = ((JArray)index["templates"]).Select(t => (string)t).ToList();
            foreach (var id in Templates)
            {
                Assert.That(ids, Contains.Item(id), "rooms/index.json 要列出 " + id);
            }
        }

        [Test]
        public void Localization_HasAllEmbroideryKeys_NoMissingFallback()
        {
            var loc = JObject.Parse(File.ReadAllText(Path.Combine(DataDir, "localization", "zh-Hans.json")));
            var keys = new[]
            {
                "world.embroidery.name",
                "world.embroidery.rule.name",
                "world.embroidery.rule.desc",
                "room.embroidery.combat.a.name",
                "room.embroidery.combat.b.name",
                "room.embroidery.combat.c.name",
            };
            foreach (var key in keys)
            {
                var value = (string)loc[key];
                Assert.That(value, Is.Not.Null.And.Not.Empty, "zh-Hans.json 缺键 " + key);
                Assert.That(value, Does.Not.Contain("⟦"), key + " 不应是缺键占位");
            }
            Assert.That((string)loc["world.embroidery.name"], Is.EqualTo("刺绣织锦"));
            Assert.That((string)loc["world.embroidery.rule.name"], Is.EqualTo("静织"));
            Assert.That((string)loc["world.embroidery.rule.desc"], Does.Contain("0.8"));
        }

        [Test]
        public void ScaledCatalog_AppliesFactorFive_AndPassesDataValidation()
        {
            var config = new RoomBuildConfig();
            Assert.That(config.Scale.Factor, Is.EqualTo(5f));
            foreach (var id in Templates)
            {
                Assert.That(config.Scale.FactorFor(id), Is.EqualTo(5f), id + " 应按统一比例 ×5 放大");
            }
            Assert.That(config.Scale.FactorFor("pastoral.ots.combat.orchard"), Is.EqualTo(5f),
                "核心层不再维护白名单，任何模板都按同一比例放大");

            var source = LoadCatalog(config.Scale);
            var layouts = new Dictionary<string, RoomLayout>();
            foreach (var id in Templates)
            {
                var template = source.Find(id) as LayoutRoomTemplate;
                Assert.That(template, Is.Not.Null, "共享模板池里要有 " + id);
                var layout = template.Layout;
                layouts.Add(id, layout);
                Assert.That(layout.World, Is.EqualTo(World));
                Assert.That(layout.ViewMode, Is.EqualTo(ViewModeId.OverTheShoulder));
                Assert.That(layout.Function, Is.EqualTo(RoomFunction.Combat));
                Assert.That(layout.ScaleFactor, Is.EqualTo(5f), id + " 应放大 5 倍");
                var raw = RoomTestSupport.LoadLayout(id);
                Assert.That(layout.Arena.Size, Is.EqualTo(raw.Arena.Size * 5f), id + " 长宽应各 ×5");
                Assert.That(layout.Arena.WallHeight, Is.EqualTo(raw.Arena.WallHeight), "墙高不随平面放大");
                Assert.That(layout.EnemySpawns.Count, Is.GreaterThanOrEqualTo(8), id + " 战斗房至少 8 个出现点");
                Assert.That(layout.Doors.Count(d => d.Role == RoomDoorRole.Exit), Is.EqualTo(3));

                var issues = new List<ContentIssue>();
                RoomLayoutValidator.Validate(layout, config, issues);
                Assert.That(issues, Is.Empty, $"{id}(×5): " + RoomTestSupport.Describe(issues));
            }

            Assert.That(layouts[Templates[0]].Arena.Size, Is.EqualTo(new Vector2(200f, 160f)));
            Assert.That(layouts[Templates[1]].Arena.Size, Is.EqualTo(new Vector2(220f, 160f)));
            Assert.That(layouts[Templates[2]].Arena.Size, Is.EqualTo(new Vector2(210f, 150f)));
        }

        [Test]
        public void UnscaledCatalog_BaseLayoutsAlsoPassDataValidation()
        {
            var config = new RoomBuildConfig { Scale = new RoomScaleConfig { Factor = 1f } };
            var source = LoadCatalog(config.Scale);
            foreach (var id in Templates)
            {
                var layout = ((LayoutRoomTemplate)source.Find(id)).Layout;
                Assert.That(layout.ScaleFactor, Is.EqualTo(1f), id + " 比例因子为 1 时保持基础尺寸");
                var issues = new List<ContentIssue>();
                RoomLayoutValidator.Validate(layout, config, issues);
                Assert.That(issues, Is.Empty, $"{id}(×1): " + RoomTestSupport.Describe(issues));
            }
        }

        [Test]
        public void Templates_HaveDistinctTacticalSignatures()
        {
            var config = new RoomBuildConfig();
            var source = LoadCatalog(config.Scale);
            var signatures = Templates.Select(id => Signature(((LayoutRoomTemplate)source.Find(id)).Layout)).ToList();
            for (var i = 0; i < signatures.Count; i++)
            {
                for (var j = i + 1; j < signatures.Count; j++)
                {
                    Assert.That(signatures[i], Is.Not.EqualTo(signatures[j]), "两张图的战术布局不能相同");
                }
            }
        }

        private static string Signature(RoomLayout layout) => string.Join("|",
            layout.Arena.Size.ToString(),
            "walls" + layout.Walls.Count,
            "cover" + layout.Cover.Count,
            "platforms" + string.Join(",", layout.Platforms.Select(p => p.Center + "@" + p.Top)),
            "ramps" + layout.Ramps.Count,
            "spawns" + layout.EnemySpawns.Count,
            "doors" + string.Join(",", layout.Doors.Select(d => d.Position.ToString())));
    }
}
