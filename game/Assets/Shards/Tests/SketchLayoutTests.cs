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
            // 核心层口径:白名单已取消,所有模板统一按 FactorFor 放大;战斗房按面积补掩体与中场簇、补最多 8 个中场落点。
            var config = new RoomBuildConfig();
            Assert.That(config.Scale.Factor, Is.EqualTo(Factor));
            foreach (var id in LayoutIds) Assert.That(config.Scale.FactorFor(id), Is.EqualTo(Factor), id + " 应与全部模板一样按 ×5 放大");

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

                // 门位:数量不变,位置与朝向落在放大后的边界上。
                Assert.That(scaled.Doors.Count, Is.EqualTo(raw.Doors.Count), id);
                for (var i = 0; i < raw.Doors.Count; i++)
                {
                    Assert.That(scaled.Doors[i].Position, Is.EqualTo(raw.Doors[i].Position * Factor), id + $" door[{i}]");
                    Assert.That(scaled.Doors[i].Role, Is.EqualTo(raw.Doors[i].Role), id + $" door[{i}]");
                }

                // 出现点:原出现点水平坐标 ×5、高度不变;战斗房按核心层口径另补最多 8 个中场落点,原落点不减少。
                Assert.That(scaled.EnemySpawns.Count, Is.GreaterThanOrEqualTo(raw.EnemySpawns.Count), id + " 原出现点不应减少");
                Assert.That(scaled.EnemySpawns.Count, Is.LessThanOrEqualTo(raw.EnemySpawns.Count + 8), id + " 战斗房最多补 8 个中场落点");
                Assert.That(scaled.EnemySpawns.Count, Is.GreaterThan(raw.EnemySpawns.Count), id + " ×5 战斗房应按核心层口径补中场落点");
                for (var i = 0; i < raw.EnemySpawns.Count; i++)
                {
                    Assert.That(scaled.EnemySpawns[i].Position.y, Is.EqualTo(raw.EnemySpawns[i].Position.y).Within(0.001f), id + " 出现点高度保持原样");
                    Assert.That(scaled.EnemySpawns[i].Position.x, Is.EqualTo(raw.EnemySpawns[i].Position.x * Factor).Within(0.001f), id);
                    Assert.That(scaled.EnemySpawns[i].Position.z, Is.EqualTo(raw.EnemySpawns[i].Position.z * Factor).Within(0.001f), id);
                }

                // 掩体:原掩体高度不放大、平面尺寸 ×5;战斗房另按面积补中场掩体与中场簇。
                Assert.That(scaled.Cover.Count, Is.GreaterThan(raw.Cover.Count), id + " ×5 战斗房应按面积补掩体");
                for (var i = 0; i < raw.Cover.Count; i++)
                {
                    Assert.That(scaled.Cover[i].Height, Is.EqualTo(raw.Cover[i].Height), id + $" cover[{i}] 高度不应放大");
                    Assert.That(scaled.Cover[i].Size, Is.EqualTo(raw.Cover[i].Size * Factor), id + $" cover[{i}] 平面尺寸应 ×5");
                }
                Assert.That(scaled.MidfieldClusters.Count, Is.GreaterThanOrEqualTo(3), id + " 战斗房应按面积生成中场簇");
                foreach (var cluster in scaled.MidfieldClusters)
                    Assert.That(scaled.Cover.Any(c => Vector2.Distance(c.Center, cluster) < 7f), Is.True, id + $" 中场簇 {cluster} 周围应有掩体");

                // 坡道:核心层做坡度补偿——宽度 ×5,跑长与坡高不变,坡度回到放大前。
                for (var i = 0; i < raw.Ramps.Count; i++)
                {
                    var rawSlope = Mathf.Atan2(raw.Ramps[i].Rise, raw.Ramps[i].Size.y) * Mathf.Rad2Deg;
                    Assert.That(scaled.Ramps[i].SlopeDegrees, Is.EqualTo(rawSlope).Within(0.5f), id + $" ramps[{i}] 坡度应补偿回放大前");
                    Assert.That(scaled.Ramps[i].Size.x, Is.EqualTo(raw.Ramps[i].Size.x * Factor).Within(0.001f), id + $" ramps[{i}] 宽度应 ×5");
                    Assert.That(scaled.Ramps[i].Size.y, Is.EqualTo(raw.Ramps[i].Size.y).Within(0.001f), id + $" ramps[{i}] 跑长不放大");
                    Assert.That(scaled.Ramps[i].Rise, Is.EqualTo(raw.Ramps[i].Rise).Within(0.001f), id + $" ramps[{i}] 坡高不变");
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
