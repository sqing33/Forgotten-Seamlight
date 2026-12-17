using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Data;
using Shards.Game.Combat;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;

namespace Shards.Tests
{
    /// <summary>
    /// 青花瓷世界的数据级校验:世界登记、中文键、房间目录、三张战斗图的基础尺寸与核心层全模板 ×5 缩放口径、
    /// 中场掩体簇/落点与布局差异。不搭房间,不碰导航网格。
    /// </summary>
    public sealed class PorcelainLayoutTests
    {
        public static readonly string[] TemplateIds =
        {
            "porcelain.ots.combat.kiln-court",
            "porcelain.ots.combat.drying-yard",
            "porcelain.ots.combat.gallery-corridor",
        };

        private static readonly Dictionary<string, Vector2> BaseSizes = new Dictionary<string, Vector2>
        {
            ["porcelain.ots.combat.kiln-court"] = new Vector2(40f, 30f),
            ["porcelain.ots.combat.drying-yard"] = new Vector2(46f, 26f),
            ["porcelain.ots.combat.gallery-corridor"] = new Vector2(36f, 36f),
        };

        [Test]
        public void WorldDefinition_IsRegisteredInSharedWorlds_WithRuleKeysAndEnabledView()
        {
            var content = GameContent.Load(GameContent.DefaultDataDirectory).Database;
            Assert.That(content.Worlds.Contains("world.porcelain"), Is.True, "共享 worlds 表应登记青花瓷世界");
            var world = content.Worlds.Get("world.porcelain");
            Assert.That(world.NameKey, Is.EqualTo("world.porcelain.name"));
            Assert.That(world.RuleNameKey, Is.EqualTo("world.porcelain.rule.name"));
            Assert.That(world.RuleDescKey, Is.EqualTo("world.porcelain.rule.desc"));
            Assert.That(world.Allows(Shards.Core.Difficulty.ViewMode.OverShoulder), Is.True, "青花瓷只启用越肩档");
            Assert.That(world.ViewModes.Count, Is.EqualTo(1));
        }

        [Test]
        public void Localization_HasAllSixPorcelainKeys_AndCatalogNameKeysResolve()
        {
            var content = GameContent.Load(GameContent.DefaultDataDirectory);
            var loc = content.Localization;
            var expected = new Dictionary<string, string>
            {
                ["world.porcelain.name"] = "青花瓷",
                ["world.porcelain.rule.name"] = "釉光",
                ["world.porcelain.rule.desc"] = "白釉为底，钴蓝为纹：缠枝莲、云纹与回纹边饰爬满瓷墙，釉面泛着柔和高光。",
                ["room.porcelain.ots.a.name"] = "窑场庭院",
                ["room.porcelain.ots.b.name"] = "晒坯场",
                ["room.porcelain.ots.c.name"] = "展厅回廊",
            };
            var world = content.Database.Worlds.Get("world.porcelain");
            Assert.That(world.NameKey, Is.EqualTo("world.porcelain.name"));
            Assert.That(world.RuleNameKey, Is.EqualTo("world.porcelain.rule.name"));
            Assert.That(world.RuleDescKey, Is.EqualTo("world.porcelain.rule.desc"));
            foreach (var pair in expected)
            {
                Assert.That(loc.Contains(pair.Key), Is.True, "zh-Hans 缺少 " + pair.Key);
                Assert.That(loc.TryGet(pair.Key, out var text), Is.True, pair.Key + " 应能从中文表取到");
                Assert.That(text, Is.EqualTo(pair.Value), pair.Key + " 中文文案不符");
                Assert.That(text, Is.Not.Empty, pair.Key + " 不应为空");
                Assert.That(text, Does.Not.Contain("⟦"), pair.Key + " 不应是缺键占位符");
            }
            // 三个房间模板的 nameKey 必须指向各自的中文名键，并且都能取到值
            foreach (var catalogId in new[] { "room.porcelain.ots.a", "room.porcelain.ots.b", "room.porcelain.ots.c" })
            {
                var def = content.Database.RoomTemplates.Get(catalogId);
                Assert.That(def.NameKey, Is.EqualTo(catalogId + ".name"), catalogId + " 的 nameKey 应指向自身中文名键");
                Assert.That(expected.ContainsKey(def.NameKey), Is.True, catalogId + " 的中文名键应列入青花瓷六键");
                Assert.That(loc.Contains(def.NameKey), Is.True, catalogId + " 的中文名键应存在于 zh-Hans");
                Assert.That(loc.TryGet(def.NameKey, out var name), Is.True, catalogId + " 的中文名应可读");
                Assert.That(name, Is.EqualTo(expected[def.NameKey]));
            }
        }

        [Test]
        public void Catalog_RegistersThreeCombatEntries_BoundToTheThreeLayouts()
        {
            var content = GameContent.Load(GameContent.DefaultDataDirectory).Database;
            var pairs = new[]
            {
                ("room.porcelain.ots.a", TemplateIds[0]),
                ("room.porcelain.ots.b", TemplateIds[1]),
                ("room.porcelain.ots.c", TemplateIds[2]),
            };
            var bindings = PlanLayouts.Bindings();
            foreach (var (catalogId, layoutId) in pairs)
            {
                Assert.That(content.RoomTemplates.Contains(catalogId), Is.True, catalogId + " 应登记在 room_templates.json");
                var def = content.RoomTemplates.Get(catalogId);
                Assert.That(def.World, Is.EqualTo("world.porcelain"));
                Assert.That(def.ViewMode, Is.EqualTo(Shards.Core.Difficulty.ViewMode.OverShoulder));
                Assert.That(def.Supports(Shards.Core.Difficulty.RoomFunction.Combat), Is.True, catalogId + " 应可用于战斗房");
                Assert.That(bindings.ContainsKey(catalogId), Is.True, catalogId + " 应有 PlanLayouts 绑定");
                Assert.That(bindings[catalogId], Is.EqualTo(layoutId));
            }
            // 层 1 的 roomCategories 里要有青花瓷越肩类别,游戏里才进得去
            var layer = content.Run.FindLayer(1);
            Assert.That(layer.RoomCategories.Any(c => c.World == "world.porcelain" && c.ViewMode == Shards.Core.Difficulty.ViewMode.OverShoulder), Is.True,
                "run.json 层 1 应包含 world.porcelain × overShoulder");
        }

        [Test]
        public void Layouts_AreBaseSizeOnDisk_AndScaleByFiveThroughCoreScaling()
        {
            // 核心层已取消白名单:比例对所有模板生效,Factor=1 关闭放大,无效比例/空 id 回退 1。
            var scaledConfig = new RoomBuildConfig();
            Assert.That(scaledConfig.Scale.Factor, Is.EqualTo(5f));
            Assert.That(scaledConfig.Scale.FactorFor("pastoral.ots.combat.orchard"), Is.EqualTo(5f), "原型果园照常放大");
            Assert.That(scaledConfig.Scale.FactorFor("dunhuang.ots.combat.niche-court"), Is.EqualTo(5f), "其他世界模板同样放大");
            Assert.That(scaledConfig.Scale.FactorFor("pastoral.ots.combat.terrace"), Is.EqualTo(5f), "田园其他模板同样放大");
            var offConfig = new RoomBuildConfig { Scale = new RoomScaleConfig { Factor = 1f } };
            Assert.That(offConfig.Scale.FactorFor("porcelain.ots.combat.kiln-court"), Is.EqualTo(1f), "Factor=1 时不放大");
            var invalidConfig = new RoomBuildConfig { Scale = new RoomScaleConfig { Factor = 0f } };
            Assert.That(invalidConfig.Scale.FactorFor("porcelain.ots.combat.kiln-court"), Is.EqualTo(1f), "比例无效时回退 1");
            Assert.That(scaledConfig.Scale.FactorFor(""), Is.EqualTo(1f), "空模板 id 回退 1");

            foreach (var id in TemplateIds)
            {
                Assert.That(scaledConfig.Scale.FactorFor(id), Is.EqualTo(5f), id + " 走核心层统一比例 ×5");

                var raw = RoomTestSupport.LoadLayout(id);
                Assert.That(raw.Arena.Size, Is.EqualTo(BaseSizes[id]), id + " 磁盘布局应写未放大的基础尺寸");
                Assert.That(raw.World, Is.EqualTo("world.porcelain"));
                Assert.That(raw.ViewMode, Is.EqualTo(ViewModeId.OverTheShoulder));
                Assert.That(raw.Function, Is.EqualTo(RoomFunction.Combat));
                Assert.That(raw.EnemySpawns.Count, Is.GreaterThanOrEqualTo(8), "战斗模板至少 8 个敌人出现点");

                // 基础尺寸本身也要过数据校验(不靠放大兜底)
                var baseConfig = new RoomBuildConfig { Scale = new RoomScaleConfig { Factor = 1f } };
                var baseIssues = RoomTestSupport.ValidateLayout(raw, baseConfig);
                Assert.That(baseIssues, Is.Empty, id + " 基础尺寸校验:\n" + RoomTestSupport.Describe(baseIssues));

                // 按核心层口径放大:长宽各 ×5、墙高/坡高不变、坡道跑长保持原值并做坡度补偿
                var scaled = RoomTestSupport.LoadLayout(id);
                var applied = RoomLayoutScale.Apply(scaled, scaledConfig);
                Assert.That(applied, Is.EqualTo(5f), id);
                Assert.That(scaled.Arena.Size, Is.EqualTo(raw.Arena.Size * 5f), id + " ×5 后长宽各乘 5");
                Assert.That(scaled.Arena.WallHeight, Is.EqualTo(raw.Arena.WallHeight), id + " 只放长宽,墙高不变");
                Assert.That(scaled.PlayerSpawn.Position, Is.EqualTo(new Vector3(raw.PlayerSpawn.Position.x * 5f, raw.PlayerSpawn.Position.y, raw.PlayerSpawn.Position.z * 5f)), id + " 出生点水平 ×5");
                Assert.That(scaled.RewardSpot, Is.EqualTo(new Vector3(raw.RewardSpot.x * 5f, raw.RewardSpot.y, raw.RewardSpot.z * 5f)), id + " 奖励点水平 ×5");
                Assert.That(scaled.Doors.Count, Is.EqualTo(raw.Doors.Count), id + " 门位数量不变");
                Assert.That(scaled.Doors.Select(d => d.Position), Is.EqualTo(raw.Doors.Select(d => d.Position * 5f)), id + " 门位水平 ×5");
                Assert.That(scaled.Ramps.Count, Is.EqualTo(raw.Ramps.Count), id);
                for (var i = 0; i < raw.Ramps.Count; i++)
                {
                    var rawRamp = raw.Ramps[i];
                    var ramp = scaled.Ramps[i];
                    var rawSlope = Mathf.Atan2(rawRamp.Rise, rawRamp.Size.y) * Mathf.Rad2Deg;
                    Assert.That(ramp.SlopeDegrees, Is.EqualTo(rawSlope).Within(0.5f), id + $" ramps[{i}] 坡度补偿回放大前");
                    Assert.That(ramp.Size.y, Is.EqualTo(rawRamp.Size.y).Within(0.001f), id + $" ramps[{i}] 跑长不随水平比例放大");
                    Assert.That(ramp.Size.x, Is.EqualTo(rawRamp.Size.x * 5f).Within(0.001f), id + $" ramps[{i}] 宽度随水平比例放大");
                    Assert.That(ramp.Rise, Is.EqualTo(rawRamp.Rise).Within(0.001f), id + $" ramps[{i}] 坡高不变");
                }

                // 核心层对战斗房按面积补中场掩体簇与地面落点;原模板前 N 个出现点水平 ×5、高度不变
                Assert.That(scaled.Cover.Count, Is.GreaterThanOrEqualTo(raw.Cover.Count), id + " 战斗房按面积补掩体,数量不减少");
                Assert.That(scaled.MidfieldClusters.Count, Is.GreaterThan(0), id + " 放大后的战斗房应生成中场掩体簇");
                foreach (var cluster in scaled.MidfieldClusters)
                {
                    Assert.That(scaled.Cover.Any(c => Vector2.Distance(c.Center, cluster) < 7f), Is.True, id + $" 中场簇 {cluster} 周围应有掩体");
                }
                Assert.That(scaled.EnemySpawns.Count, Is.GreaterThan(raw.EnemySpawns.Count), id + " 战斗房应补中场落点");
                Assert.That(scaled.EnemySpawns.Count, Is.LessThanOrEqualTo(raw.EnemySpawns.Count + 8), id + " 中场落点最多补 8 个");
                for (var i = 0; i < raw.EnemySpawns.Count; i++)
                {
                    var expected = raw.EnemySpawns[i].Position;
                    Assert.That(scaled.EnemySpawns[i].Position,
                        Is.EqualTo(new Vector3(expected.x * 5f, expected.y, expected.z * 5f)), id + $" enemySpawns[{i}]");
                }
                for (var i = raw.EnemySpawns.Count; i < scaled.EnemySpawns.Count; i++)
                {
                    Assert.That(scaled.EnemySpawns[i].Tags.Contains(RoomSpawnTags.Ground), Is.True, id + $" 补充落点[{i}] 应为地面档");
                }

                var scaledIssues = RoomTestSupport.ValidateLayout(scaled, scaledConfig);
                Assert.That(scaledIssues, Is.Empty, id + " ×5 校验:\n" + RoomTestSupport.Describe(scaledIssues));
            }
        }

        [Test]
        public void Layouts_HaveDistinctTacticalSignatures_AndEnoughCoverAndPlatforms()
        {
            var signatures = TemplateIds.Select(id =>
            {
                var layout = RoomTestSupport.LoadLayout(id);
                Assert.That(layout.Cover.Count(c => c.Height >= 1f), Is.GreaterThanOrEqualTo(3), id + " 三维档位至少 3 个掩体");
                Assert.That(layout.Platforms.Count, Is.GreaterThanOrEqualTo(1), id + " 至少 1 块平台");
                return string.Join("|",
                    layout.Arena.Size,
                    "walls" + layout.Walls.Count,
                    "cover" + layout.Cover.Count,
                    "platforms" + string.Join(",", layout.Platforms.Select(p => p.Center + "@" + p.Top)),
                    "ramps" + layout.Ramps.Count,
                    "spawns" + layout.EnemySpawns.Count,
                    "doors" + string.Join(",", layout.Doors.Select(d => d.Position)));
            }).ToList();
            for (var i = 0; i < signatures.Count; i++)
            {
                for (var j = i + 1; j < signatures.Count; j++)
                {
                    Assert.That(signatures[i], Is.Not.EqualTo(signatures[j]), "两张图的战术布局不能相同");
                }
            }
        }
    }
}
