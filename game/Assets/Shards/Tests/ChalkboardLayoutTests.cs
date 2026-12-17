using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Shards.Core.Data;
using Shards.Game.Rooms;
using UnityEngine;

namespace Shards.Tests
{
    /// <summary>黑板粉笔世界的数据级校验:共享表登记、中文键、×5 缩放后的尺寸与高度保持、三图战术签名互异。</summary>
    public sealed class ChalkboardLayoutTests
    {
        private const string WorldId = "world.chalkboard";

        private static readonly (string TemplateId, string RoomId, string NameKey, float BaseWidth, float BaseDepth)[] Maps =
        {
            ("chalkboard.ots.combat.classroom", "room.chalkboard.combat.a", "room.chalkboard.combat.a.name", 44f, 34f),
            ("chalkboard.ots.combat.corridor", "room.chalkboard.combat.b", "room.chalkboard.combat.b.name", 56f, 26f),
            ("chalkboard.ots.combat.playground", "room.chalkboard.combat.c", "room.chalkboard.combat.c.name", 48f, 36f),
        };

        private static string DataDirectory => Path.Combine(Application.streamingAssetsPath, "Data");

        private static string ReadData(string relative) => File.ReadAllText(Path.Combine(DataDirectory, relative));

        [Test]
        public void SharedData_RegistersChalkboardWorldTemplatesAndChineseCopy()
        {
            var worlds = JArray.Parse(ReadData("worlds.json"));
            var world = worlds.Single(item => (string)item["id"] == WorldId);
            Assert.That((string)world["nameKey"], Is.EqualTo("world.chalkboard.name"));
            Assert.That((string)world["ruleNameKey"], Is.EqualTo("world.chalkboard.rule.name"));
            Assert.That((string)world["ruleDescKey"], Is.EqualTo("world.chalkboard.rule.desc"));
            Assert.That(((JArray)world["viewModes"]).Select(mode => (string)mode).ToList(),
                Is.EqualTo(new[] { "overShoulder" }));

            var templates = JArray.Parse(ReadData("room_templates.json"));
            foreach (var map in Maps)
            {
                var def = templates.Single(item => (string)item["id"] == map.RoomId);
                Assert.That((string)def["nameKey"], Is.EqualTo(map.NameKey));
                Assert.That((string)def["world"], Is.EqualTo(WorldId));
                Assert.That((string)def["viewMode"], Is.EqualTo("overShoulder"));
                var functions = ((JArray)def["functions"]).Select(f => (string)f).ToList();
                Assert.That(functions, Is.EquivalentTo(new[] { "combat", "elite", "hard" }));
            }

            var run = JObject.Parse(ReadData("run.json"));
            var categories = ((JArray)run["layers"]).SelectMany(layer => (JArray)layer["roomCategories"]).ToList();
            Assert.That(categories.Any(category => (string)category["world"] == WorldId
                && (string)category["viewMode"] == "overShoulder"), Is.False,
                "黑板粉笔按 D01 属于发售后储备世界,不进入首发五层路线池。");

            var index = ((JArray)JObject.Parse(ReadData("rooms/index.json"))["templates"]).Select(t => (string)t).ToList();
            foreach (var map in Maps)
            {
                Assert.That(index, Does.Contain(map.TemplateId), map.TemplateId);
                foreach (var file in new[] { "localization/zh-Hans.json" })
                {
                    Assert.That(File.Exists(Path.Combine(DataDirectory, "rooms", map.TemplateId + ".json")), Is.True, map.TemplateId);
                }
            }

            var loc = JObject.Parse(ReadData("localization/zh-Hans.json"));
            foreach (var key in new[]
                     {
                         "world.chalkboard.name", "world.chalkboard.rule.name", "world.chalkboard.rule.desc",
                         "room.chalkboard.combat.a.name", "room.chalkboard.combat.b.name", "room.chalkboard.combat.c.name",
                     })
            {
                var text = (string)loc[key];
                Assert.That(text, Is.Not.Null.And.Not.Empty, key);
                Assert.That(loc[key].Type, Is.EqualTo(JTokenType.String), key);
                Assert.That(text, Does.Not.Contain("⟦"), key);
                Assert.That(text, Does.Not.Contain(key), key + " 不应还是键名");
            }
            Assert.That((string)loc["world.chalkboard.name"], Is.EqualTo("黑板粉笔"));
            Assert.That((string)loc["world.chalkboard.rule.name"], Is.EqualTo("粉灰"));
            Assert.That((string)loc["room.chalkboard.combat.a.name"], Is.EqualTo("粉笔教室"));
            Assert.That((string)loc["room.chalkboard.combat.b.name"], Is.EqualTo("储物柜长廊"));
            Assert.That((string)loc["room.chalkboard.combat.c.name"], Is.EqualTo("白线操场"));
        }

        [TestCase("chalkboard.ots.combat.classroom", "room.chalkboard.combat.a", "room.chalkboard.combat.a.name", 44f, 34f, 12)]
        [TestCase("chalkboard.ots.combat.corridor", "room.chalkboard.combat.b", "room.chalkboard.combat.b.name", 56f, 26f, 12)]
        [TestCase("chalkboard.ots.combat.playground", "room.chalkboard.combat.c", "room.chalkboard.combat.c.name", 48f, 36f, 13)]
        public void Layout_ValidatesAtBaseAndScaled_FiveTimesArea_HeightsUnchanged(
            string templateId, string roomId, string nameKey, float baseWidth, float baseDepth, int expectedEnemySpawns)
        {
            var baseConfig = new RoomBuildConfig { Scale = new RoomScaleConfig { Factor = 1f } };
            Assert.That(baseConfig.Scale.FactorFor(templateId), Is.EqualTo(1f));
            var raw = ReadData(Path.Combine("rooms", templateId + ".json"));
            var issues = new List<ContentIssue>();
            var baseLayout = RoomLayoutReader.Read(templateId, raw, issues);
            Assert.That(baseLayout, Is.Not.Null);
            RoomLayoutScale.Apply(baseLayout, baseConfig);
            RoomLayoutValidator.Validate(baseLayout, baseConfig, issues);
            Assert.That(issues, Is.Empty, templateId + ": " + RoomTestSupport.Describe(issues));
            Assert.That(baseLayout.Arena.Size.x, Is.EqualTo(baseWidth).Within(0.001f));
            Assert.That(baseLayout.Arena.Size.y, Is.EqualTo(baseDepth).Within(0.001f));

            var scaledConfig = new RoomBuildConfig();
            Assert.That(scaledConfig.Scale.FactorFor(templateId), Is.EqualTo(5f), "核心层比例化后默认比例对全部模板生效");
            var scaledIssues = new List<ContentIssue>();
            var scaled = RoomLayoutReader.Read(templateId, raw, scaledIssues);
            RoomLayoutScale.Apply(scaled, scaledConfig);
            RoomLayoutValidator.Validate(scaled, scaledConfig, scaledIssues);
            Assert.That(scaledIssues, Is.Empty, templateId + ": " + RoomTestSupport.Describe(scaledIssues));
            Assert.That(scaled.ScaleFactor, Is.EqualTo(5f));
            Assert.That(scaled.Arena.Size.x, Is.EqualTo(baseWidth * 5f).Within(0.001f));
            Assert.That(scaled.Arena.Size.y, Is.EqualTo(baseDepth * 5f).Within(0.001f));
            Assert.That(scaled.Arena.WallHeight, Is.EqualTo(baseLayout.Arena.WallHeight), "墙高不随水平缩放变化");

            Assert.That(scaled.Walls.Count, Is.EqualTo(baseLayout.Walls.Count));
            for (var i = 0; i < scaled.Walls.Count; i++)
            {
                Assert.That(scaled.Walls[i].Center.x, Is.EqualTo(baseLayout.Walls[i].Center.x * 5f).Within(0.001f));
                Assert.That(scaled.Walls[i].Center.y, Is.EqualTo(baseLayout.Walls[i].Center.y * 5f).Within(0.001f));
                Assert.That(scaled.Walls[i].Size.x, Is.EqualTo(baseLayout.Walls[i].Size.x * 5f).Within(0.001f));
                Assert.That(scaled.Walls[i].Height, Is.EqualTo(baseLayout.Walls[i].Height), "盒体高度不缩放");
                Assert.That(scaled.Walls[i].Base, Is.EqualTo(baseLayout.Walls[i].Base));
            }
            // 核心层缩放口径:原有掩体随场地 ×5 铺开;战斗房按面积追加角色尺度的中场掩体簇。
            Assert.That(scaled.Cover.Count, Is.GreaterThanOrEqualTo(baseLayout.Cover.Count));
            for (var i = 0; i < baseLayout.Cover.Count; i++)
            {
                Assert.That(scaled.Cover[i].Center.x, Is.EqualTo(baseLayout.Cover[i].Center.x * 5f).Within(0.001f));
                Assert.That(scaled.Cover[i].Center.y, Is.EqualTo(baseLayout.Cover[i].Center.y * 5f).Within(0.001f));
                Assert.That(scaled.Cover[i].Height, Is.EqualTo(baseLayout.Cover[i].Height), "掩体高度不缩放");
            }
            Assert.That(baseLayout.MidfieldClusters.Count, Is.Zero, "基础布局不应有按面积追加的中场簇");
            Assert.That(scaled.Cover.Count, Is.GreaterThan(baseLayout.Cover.Count), templateId + " 战斗房放大后应按面积补掩体");
            Assert.That(scaled.MidfieldClusters.Count, Is.GreaterThanOrEqualTo(3), templateId + " 放大后中场应按面积生成若干簇");
            foreach (var cluster in scaled.MidfieldClusters)
            {
                Assert.That(scaled.Cover.Any(c => Vector2.Distance(c.Center, cluster) < 7f), Is.True,
                    templateId + $" 中场簇 {cluster} 周围应有掩体");
            }
            Assert.That(scaled.Platforms.Count, Is.EqualTo(baseLayout.Platforms.Count));
            for (var i = 0; i < scaled.Platforms.Count; i++)
            {
                Assert.That(scaled.Platforms[i].Center.x, Is.EqualTo(baseLayout.Platforms[i].Center.x * 5f).Within(0.001f));
                Assert.That(scaled.Platforms[i].Center.y, Is.EqualTo(baseLayout.Platforms[i].Center.y * 5f).Within(0.001f));
                Assert.That(scaled.Platforms[i].Height, Is.EqualTo(baseLayout.Platforms[i].Height));
                Assert.That(scaled.Platforms[i].Base, Is.EqualTo(baseLayout.Platforms[i].Base));
            }
            // 坡道坡度补偿:宽度 ×5、跑长与升高保持原值,坡度回到放大前(核心层口径)。
            Assert.That(scaled.Ramps.Count, Is.EqualTo(baseLayout.Ramps.Count));
            for (var i = 0; i < scaled.Ramps.Count; i++)
            {
                var rawSlope = Mathf.Atan2(baseLayout.Ramps[i].Rise, baseLayout.Ramps[i].Size.y) * Mathf.Rad2Deg;
                Assert.That(scaled.Ramps[i].SlopeDegrees, Is.EqualTo(rawSlope).Within(0.5f), templateId + $" ramps[{i}] 坡度应补偿回放大前");
                Assert.That(scaled.Ramps[i].Size.y, Is.EqualTo(baseLayout.Ramps[i].Size.y).Within(0.001f), "坡道跑长不随水平比例放大");
                Assert.That(scaled.Ramps[i].Size.x, Is.EqualTo(baseLayout.Ramps[i].Size.x * 5f).Within(0.001f), "坡道宽度随水平比例放大");
                Assert.That(scaled.Ramps[i].Rise, Is.EqualTo(baseLayout.Ramps[i].Rise));
                Assert.That(scaled.Ramps[i].Base, Is.EqualTo(baseLayout.Ramps[i].Base));
            }
            Assert.That(scaled.Doors.Count, Is.EqualTo(baseLayout.Doors.Count));
            for (var i = 0; i < scaled.Doors.Count; i++)
            {
                Assert.That(scaled.Doors[i].Position, Is.EqualTo(baseLayout.Doors[i].Position * 5f), templateId + $" doors[{i}]");
            }
            // 出现点:原锚点按水平比例 ×5(高度不变),战斗房再按核心层口径最多补 8 个中场落点。
            Assert.That(baseLayout.EnemySpawns.Count, Is.EqualTo(expectedEnemySpawns), templateId + " 基础布局的敌人出生锚点数应精确等于预期");
            for (var i = 0; i < baseLayout.EnemySpawns.Count; i++)
            {
                var expected = baseLayout.EnemySpawns[i].Position;
                var actual = scaled.EnemySpawns[i].Position;
                Assert.That(actual.x, Is.EqualTo(expected.x * 5f).Within(0.001f), templateId + $" enemySpawns[{i}].x");
                Assert.That(actual.y, Is.EqualTo(expected.y).Within(0.001f), templateId + $" enemySpawns[{i}].y");
                Assert.That(actual.z, Is.EqualTo(expected.z * 5f).Within(0.001f), templateId + $" enemySpawns[{i}].z");
            }
            Assert.That(scaled.EnemySpawns.Count, Is.InRange(baseLayout.EnemySpawns.Count, baseLayout.EnemySpawns.Count + 8),
                templateId + " 战斗房放大后的出现点应在原值到原值+8 之间");
            foreach (var spawn in scaled.EnemySpawns)
            {
                Assert.That(Mathf.Abs(spawn.Position.x), Is.LessThanOrEqualTo(scaled.Arena.Size.x * 0.5f), templateId + " 出现点应在场地内");
                Assert.That(Mathf.Abs(spawn.Position.z), Is.LessThanOrEqualTo(scaled.Arena.Size.y * 0.5f), templateId + " 出现点应在场地内");
            }
            var playerPoint = new Vector2(scaled.PlayerSpawn.Position.x, scaled.PlayerSpawn.Position.z);
            var maxSpawnDistance = scaledConfig.Rules != null ? scaledConfig.Rules.EnemySpawnMaxDistanceFromPlayer : 40f;
            Assert.That(scaled.EnemySpawns.Count(s =>
                    Vector2.Distance(new Vector2(s.Position.x, s.Position.z), playerPoint) <= maxSpawnDistance),
                Is.GreaterThanOrEqualTo(3), templateId + " 玩家半场内应有足够的近场落点");
            Debug.Log($"[Chalkboard][Scale] template={templateId} arena={scaled.Arena.Size.x:0}x{scaled.Arena.Size.y:0} " +
                      $"cover={baseLayout.Cover.Count}->{scaled.Cover.Count} spawns={baseLayout.EnemySpawns.Count}->{scaled.EnemySpawns.Count} " +
                      $"clusters={scaled.MidfieldClusters.Count} ramps={scaled.Ramps.Count} walls={scaled.Walls.Count} doors={scaled.Doors.Count}");
            Debug.Log("[Chalkboard][ScaleCovers] template=" + templateId + " covers=" +
                      string.Join(";", scaled.Cover.Select(c => $"{c.Center.x:0.##},{c.Center.y:0.##},{c.Size.x:0.##},{c.Size.y:0.##},{c.Yaw:0}")));

            // 共享模板目录按默认配置装载后,这三张图应自动带 ×5 比例。
            var catalogIssues = new List<ContentIssue>();
            var catalog = LayoutRoomTemplateSource.Load(new DirectoryContentSource(DataDirectory), scaledConfig, catalogIssues);
            Assert.That(catalogIssues, Is.Empty, RoomTestSupport.Describe(catalogIssues));
            var template = catalog.FindLayoutTemplate(templateId);
            Assert.That(template, Is.Not.Null, templateId);
            Assert.That(template.Layout.ScaleFactor, Is.EqualTo(5f));
            Assert.That(template.Layout.Arena.Size.x, Is.EqualTo(baseWidth * 5f).Within(0.001f));
            Assert.That(template.Layout.Arena.Size.y, Is.EqualTo(baseDepth * 5f).Within(0.001f));
        }

        [Test]
        public void ThreeLayouts_HaveDistinctTacticalSignatures()
        {
            var baseConfig = new RoomBuildConfig { Scale = new RoomScaleConfig { Factor = 1f } };
            var signatures = new List<string>();
            foreach (var map in Maps)
            {
                var issues = new List<ContentIssue>();
                var layout = RoomLayoutReader.Read(map.TemplateId, ReadData(Path.Combine("rooms", map.TemplateId + ".json")), issues);
                Assert.That(layout, Is.Not.Null);
                RoomLayoutScale.Apply(layout, baseConfig);
                RoomLayoutValidator.Validate(layout, baseConfig, issues);
                Assert.That(issues, Is.Empty, map.TemplateId + ": " + RoomTestSupport.Describe(issues));
                signatures.Add(string.Join("|",
                    layout.Arena.Size.ToString(),
                    "walls" + layout.Walls.Count,
                    "cover" + layout.Cover.Count,
                    "platforms" + string.Join(",", layout.Platforms.Select(p => p.Center + "@" + p.Top)),
                    "ramps" + string.Join(",", layout.Ramps.Select(r => r.Center + "@" + r.Yaw + "@" + r.Rise)),
                    "spawns" + layout.EnemySpawns.Count,
                    "doors" + string.Join(",", layout.Doors.Select(d => d.Role + "@" + d.Position))));
            }
            Assert.That(signatures.Distinct().Count(), Is.EqualTo(signatures.Count), "三张图的战术布局不能相同");
        }

        [Test]
        public void TemplateCatalog_IncludesThreeChalkboardCombatTemplates()
        {
            var issues = new List<ContentIssue>();
            var source = LayoutRoomTemplateSource.Load(new DirectoryContentSource(DataDirectory), new RoomBuildConfig(), issues);
            Assert.That(issues, Is.Empty, RoomTestSupport.Describe(issues));
            var mine = source.Templates.Where(t => t.World == WorldId).ToList();
            Assert.That(mine.Count, Is.EqualTo(3));
            foreach (var template in mine)
            {
                Assert.That(template.Function, Is.EqualTo(RoomFunction.Combat));
                Assert.That(template.ViewMode.ToString(), Is.EqualTo("OverTheShoulder"));
            }
        }
    }
}
