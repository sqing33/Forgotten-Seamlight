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
    /// <summary>
    /// 铅笔素描世界的数据级校验:共享表登记与本地化键、基础尺寸与 ×5 放大两档布局校验、
    /// 三张战斗图的战术差异。不搭房间,不碰导航网格。
    /// </summary>
    public sealed class SketchLayoutTests
    {
        public static readonly string[] LayoutIds =
        {
            "sketch.ots.combat.classroom",
            "sketch.ots.combat.rooftop",
            "sketch.ots.combat.bleachers",
        };

        public static readonly string[] RoomTemplateIds =
        {
            "room.sketch.combat.a",
            "room.sketch.combat.b",
            "room.sketch.combat.c",
        };

        public const string WorldId = "world.sketch";
        public const float Factor = 5f;

        private static string DataPath(params string[] parts) =>
            Path.Combine(parts.Prepend(GameContent.DefaultDataDirectory).ToArray());

        private static JObject ReadJson(params string[] parts) => JObject.Parse(File.ReadAllText(DataPath(parts)));

        [Test]
        public void Templates_AreRegisteredInSharedCatalog_AsOverTheShoulderCombat()
        {
            var source = RoomTestSupport.DataSource;
            var issues = new List<ContentIssue>();
            var ids = LayoutRoomTemplateSource.ReadIndex(source, issues);
            Assert.That(issues, Is.Empty, RoomTestSupport.Describe(issues));
            foreach (var id in LayoutIds) Assert.That(ids, Contains.Item(id), "模板清单缺 " + id);

            issues.Clear();
            var loaded = LayoutRoomTemplateSource.Load(source, new RoomBuildConfig(), issues);
            Assert.That(issues, Is.Empty, RoomTestSupport.Describe(issues));
            var sketch = loaded.Templates.Where(t => t.World == WorldId).ToList();
            Assert.That(sketch.Count, Is.GreaterThanOrEqualTo(2), "每个启用的世界×档位至少两张战斗图");
            Assert.That(sketch.Select(t => t.Id).OrderBy(id => id), Is.EqualTo(LayoutIds.OrderBy(id => id)));
            foreach (var template in sketch)
            {
                Assert.That(template.ViewMode, Is.EqualTo(ViewModeId.OverTheShoulder), template.Id);
                Assert.That(template.Function, Is.EqualTo(RoomFunction.Combat), template.Id);
                var layout = ((LayoutRoomTemplate)template).Layout;
                Assert.That(layout.Doors.Count(d => d.Role == RoomDoorRole.Entry), Is.EqualTo(1), template.Id);
                Assert.That(layout.Doors.Count(d => d.Role == RoomDoorRole.Exit), Is.EqualTo(3), template.Id);
                Assert.That(layout.EnemySpawns.Count, Is.GreaterThanOrEqualTo(8), template.Id);
            }
        }

        [Test]
        public void RawLayouts_PassDataValidation_AtBaseScale()
        {
            var config = new RoomBuildConfig { Scale = new RoomScaleConfig { Factor = 1f } };
            var sizes = new Dictionary<string, Vector2>
            {
                [LayoutIds[0]] = new Vector2(46f, 18f),
                [LayoutIds[1]] = new Vector2(36f, 30f),
                [LayoutIds[2]] = new Vector2(44f, 34f),
            };
            foreach (var id in LayoutIds)
            {
                var layout = RoomTestSupport.LoadLayout(id);
                Assert.That(layout.ScaleFactor, Is.EqualTo(1f), id);
                Assert.That(layout.Arena.Size, Is.EqualTo(sizes[id]), id + " 基础尺寸");
                Assert.That(layout.Arena.WallHeight, Is.EqualTo(6f), id);
                Assert.That(layout.World, Is.EqualTo(WorldId), id);
                var issues = new List<ContentIssue>();
                RoomLayoutValidator.Validate(layout, config, issues);
                Assert.That(issues, Is.Empty, $"{id}(未放大): " + RoomTestSupport.Describe(issues));
            }
        }

        [Test]
        public void ScaledLayouts_PassDataValidation_AndScaleOnlyHorizontalGeometry()
        {
            // 默认配置:Factor=5,白名单在本分支含本世界三张战斗房。
            var config = new RoomBuildConfig();
            Assert.That(config.Scale.Factor, Is.EqualTo(Factor));
            foreach (var id in LayoutIds) Assert.That(config.Scale.FactorFor(id), Is.EqualTo(Factor), id + " 应在分支白名单里");

            var issues = new List<ContentIssue>();
            var loaded = LayoutRoomTemplateSource.Load(RoomTestSupport.DataSource, config, issues);
            Assert.That(issues, Is.Empty, "×5 放大后三张模板都该通过数据校验(房间校验不再拒绝): " + RoomTestSupport.Describe(issues));

            foreach (var id in LayoutIds)
            {
                var raw = RoomTestSupport.LoadLayout(id);
                var scaled = ((LayoutRoomTemplate)loaded.Find(id)).Layout;
                Assert.That(scaled.ScaleFactor, Is.EqualTo(Factor), id);
                Assert.That(scaled.Arena.Size, Is.EqualTo(raw.Arena.Size * Factor), id + " 长宽各 ×5 即面积 ×25");
                Assert.That(scaled.Arena.WallHeight, Is.EqualTo(raw.Arena.WallHeight), id + " 墙高不应放大");
                Assert.That(scaled.PlayerSpawn.Position.x, Is.EqualTo(raw.PlayerSpawn.Position.x * Factor).Within(0.001f), id);
                Assert.That(scaled.PlayerSpawn.Position.z, Is.EqualTo(raw.PlayerSpawn.Position.z * Factor).Within(0.001f), id);
                Assert.That(scaled.PlayerSpawn.Position.y, Is.EqualTo(0f), id);
                Assert.That(scaled.EnemySpawns.Count, Is.EqualTo(raw.EnemySpawns.Count), id);
                Assert.That(scaled.Doors.Count, Is.EqualTo(raw.Doors.Count), id);
                Assert.That(scaled.Doors.Single(d => d.Role == RoomDoorRole.Entry).Position,
                    Is.EqualTo(raw.Doors.Single(d => d.Role == RoomDoorRole.Entry).Position * Factor), id + " 门位落在放大后的边界上");
                Assert.That(scaled.Cover.Select(c => c.Height), Is.EqualTo(raw.Cover.Select(c => c.Height)), id + " 掩体高度不应放大");
                for (var i = 0; i < raw.Cover.Count; i++)
                    Assert.That(scaled.Cover[i].Size, Is.EqualTo(raw.Cover[i].Size * Factor), id);
                for (var i = 0; i < raw.Ramps.Count; i++)
                {
                    Assert.That(scaled.Ramps[i].Rise, Is.EqualTo(raw.Ramps[i].Rise).Within(0.001f), id + " 坡高不应放大");
                    Assert.That(scaled.Ramps[i].Size, Is.EqualTo(raw.Ramps[i].Size * Factor), id);
                }

                for (var i = 0; i < raw.EnemySpawns.Count; i++)
                {
                    Assert.That(scaled.EnemySpawns[i].Position.y, Is.EqualTo(raw.EnemySpawns[i].Position.y).Within(0.001f), id + " 出现点高度保持原样");
                    Assert.That(scaled.EnemySpawns[i].Position.x, Is.EqualTo(raw.EnemySpawns[i].Position.x * Factor).Within(0.001f), id);
                    Assert.That(scaled.EnemySpawns[i].Position.z, Is.EqualTo(raw.EnemySpawns[i].Position.z * Factor).Within(0.001f), id);
                }
            }
        }

        [Test]
        public void Layouts_HaveDistinctTacticalSignatures()
        {
            var config = new RoomBuildConfig { Scale = new RoomScaleConfig { Factor = 1f } };
            var signatures = LayoutIds
                .Select(id => Signature(RoomTestSupport.LoadLayout(id)))
                .ToList();
            for (var i = 0; i < signatures.Count; i++)
            {
                for (var j = i + 1; j < signatures.Count; j++)
                {
                    Assert.That(signatures[i], Is.Not.EqualTo(signatures[j]), "三张战斗图的场地、墙、掩体、平台与门位布局不能有两张相同");
                }
            }

            // 设计要素都在:走廊有双侧教室隔墙,天台有水箱高台与通风管,看台有三级阶梯平台
            var classroom = RoomTestSupport.LoadLayout(LayoutIds[0]);
            Assert.That(classroom.Walls.Count, Is.GreaterThanOrEqualTo(6), "旧教学楼走廊应有双侧教室隔墙");
            Assert.That(classroom.Cover.Count, Is.GreaterThanOrEqualTo(4));
            var rooftop = RoomTestSupport.LoadLayout(LayoutIds[1]);
            Assert.That(rooftop.Platforms.Count, Is.GreaterThanOrEqualTo(2), "天台应有水箱高台等高低差");
            Assert.That(rooftop.Cover.Count, Is.GreaterThanOrEqualTo(4), "天台应有通风管/机组掩体");
            var bleachers = RoomTestSupport.LoadLayout(LayoutIds[2]);
            Assert.That(bleachers.Platforms.Count(p => p.Height > 0.5f), Is.GreaterThanOrEqualTo(3), "看台应有三级阶梯");
            Assert.That(bleachers.Ramps.Count, Is.GreaterThanOrEqualTo(1));
            var issues = new List<ContentIssue>();
            foreach (var id in LayoutIds)
            {
                RoomLayoutValidator.Validate(RoomTestSupport.LoadLayout(id), config, issues);
            }

            Assert.That(issues, Is.Empty, RoomTestSupport.Describe(issues));
        }

        [Test]
        public void LocalizationKeys_AndSharedTables_AreCompleteWithoutMissingKeyFallback()
        {
            var zh = ReadJson("localization", "zh-Hans.json");
            var worlds = JArray.Parse(File.ReadAllText(DataPath("worlds.json")));
            var world = worlds.OfType<JObject>().SingleOrDefault(w => (string)w["id"] == WorldId);
            Assert.That(world, Is.Not.Null, "worlds.json 应登记 world.sketch");
            Assert.That((string)world["nameKey"], Is.EqualTo("world.sketch.name"));
            Assert.That((string)world["ruleNameKey"], Is.EqualTo("world.sketch.rule.name"));
            Assert.That((string)world["ruleDescKey"], Is.EqualTo("world.sketch.rule.desc"));
            Assert.That(((JArray)world["viewModes"]).Select(v => (string)v), Is.EqualTo(new[] { "overShoulder" }));
            foreach (var field in new[] { "nameKey", "ruleNameKey", "ruleDescKey" })
            {
                var key = (string)world[field];
                Assert.That(zh[key]?.Type, Is.EqualTo(JTokenType.String), "缺键: " + key);
                Assert.That((string)zh[key], Is.Not.Empty, key);
            }

            var templates = JArray.Parse(File.ReadAllText(DataPath("room_templates.json")))
                .OfType<JObject>().Where(t => (string)t["world"] == WorldId).ToList();
            Assert.That(templates.Select(t => (string)t["id"]).OrderBy(id => id), Is.EqualTo(RoomTemplateIds.OrderBy(id => id)));
            foreach (var template in templates)
            {
                Assert.That((string)template["viewMode"], Is.EqualTo("overShoulder"));
                var functions = ((JArray)template["functions"]).Select(f => (string)f).ToList();
                CollectionAssert.Contains(functions, "combat");
                CollectionAssert.Contains(functions, "elite");
                CollectionAssert.Contains(functions, "hard");
                var key = (string)template["nameKey"];
                Assert.That(zh[key]?.Type, Is.EqualTo(JTokenType.String), "缺键: " + key);
            }

            var run = ReadJson("run.json");
            var categories = run["layers"][0]["roomCategories"].OfType<JObject>().ToList();
            Assert.That(categories.Any(c => (string)c["world"] == WorldId && (string)c["viewMode"] == "overShoulder"), Is.True,
                "run.json 第 1 层应含 world.sketch × overShoulder 房间类别");

            var bindings = PlanLayouts.Bindings();
            Assert.That(bindings["room.sketch.combat.a"], Is.EqualTo("sketch.ots.combat.classroom"));
            Assert.That(bindings["room.sketch.combat.b"], Is.EqualTo("sketch.ots.combat.rooftop"));
            Assert.That(bindings["room.sketch.combat.c"], Is.EqualTo("sketch.ots.combat.bleachers"));
            var indexIds = ReadJson("rooms", "index.json")["templates"].Select(t => (string)t).ToList();
            foreach (var id in LayoutIds) Assert.That(indexIds, Contains.Item(id));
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
