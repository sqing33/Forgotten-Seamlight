using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Data;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;

namespace Shards.Tests
{
    /// <summary>
    /// 油画厚涂世界(world.impasto)的数据级验收:模板登记、基础与 ×5 布局校验、核心层统一缩放口径,
    /// 以及"数量按面积 / 周长推导"的生成口径。不搭房间,不碰导航网格。
    /// </summary>
    public sealed class ImpastoLayoutTests
    {
        private const string WorldId = "world.impasto";
        private const float Factor = 5f;
        private const int MaxAddedMidfieldSpawns = 8;

        private static readonly string[] Expected =
        {
            "impasto.ots.combat.garden-court",
            "impasto.ots.combat.harbor-quay",
            "impasto.ots.combat.wheat-slope",
        };

        private static string Signature(RoomLayout layout) => string.Join("|",
            layout.Arena.Size.ToString(),
            "walls" + layout.Walls.Count,
            "cover" + layout.Cover.Count,
            "platforms" + string.Join(",", layout.Platforms.Select(p => p.Center + "@" + p.Top)),
            "ramps" + layout.Ramps.Count,
            "spawns" + layout.EnemySpawns.Count,
            "doors" + string.Join(",", layout.Doors.Select(d => d.Position.ToString())));

        [Test]
        public void Catalog_HasThreeDistinctOverTheShoulderCombatTemplates()
        {
            var issues = new List<ContentIssue>();
            var source = LayoutRoomTemplateSource.Load(RoomTestSupport.DataSource, new RoomBuildConfig(), issues);
            Assert.That(issues, Is.Empty, RoomTestSupport.Describe(issues));

            var templates = source.Templates.Where(t => t.World == WorldId).ToList();
            Assert.That(templates.Select(t => t.Id).OrderBy(id => id), Is.EqualTo(Expected.OrderBy(id => id)),
                "主目录应登记三张油画厚涂战斗房");
            foreach (var template in templates)
            {
                Assert.That(template.Function, Is.EqualTo(RoomFunction.Combat), template.Id);
                Assert.That(template.ViewMode, Is.EqualTo(ViewModeId.OverTheShoulder), template.Id);
            }

            var signatures = templates.Select(t => Signature(((LayoutRoomTemplate)t).Layout)).ToList();
            Assert.That(signatures.Distinct().Count(), Is.EqualTo(signatures.Count), "三张战斗房的战术布局必须两两不同");
        }

        [Test]
        public void Layouts_PassDataValidation_AtBaseSize_AndAtScaleFive()
        {
            var single = new RoomBuildConfig { Scale = new RoomScaleConfig { Factor = 1f } };
            foreach (var id in Expected)
            {
                var raw = RoomTestSupport.LoadLayout(id);
                Assert.That(raw.ScaleFactor, Is.EqualTo(1f), id + " 磁盘布局是未放大的基础尺寸");
                var baseIssues = RoomTestSupport.ValidateLayout(raw, single);
                Assert.That(baseIssues, Is.Empty, id + " 基础尺寸数据校验: " + RoomTestSupport.Describe(baseIssues));
            }

            var issues = new List<ContentIssue>();
            var source = LayoutRoomTemplateSource.Load(RoomTestSupport.DataSource, new RoomBuildConfig(), issues);
            Assert.That(issues, Is.Empty, RoomTestSupport.Describe(issues));
            var config = new RoomBuildConfig();
            foreach (var id in Expected)
            {
                var raw = RoomTestSupport.LoadLayout(id);
                var layout = ((LayoutRoomTemplate)source.Find(id)).Layout;
                Assert.That(layout.ScaleFactor, Is.EqualTo(Factor), id + " 核心层统一按 ×5 放大(无白名单)");
                Assert.That(layout.Arena.Size.x, Is.EqualTo(raw.Arena.Size.x * Factor), id);
                Assert.That(layout.Arena.Size.y, Is.EqualTo(raw.Arena.Size.y * Factor), id);
                Assert.That(layout.Arena.WallHeight, Is.EqualTo(raw.Arena.WallHeight), id + " 墙高不随水平比例放大");
                Assert.That(layout.PlayerSpawn.Position,
                    Is.EqualTo(new Vector3(raw.PlayerSpawn.Position.x * Factor, raw.PlayerSpawn.Position.y, raw.PlayerSpawn.Position.z * Factor)), id);
                Assert.That(layout.Doors.Select(door => door.Position), Is.EqualTo(raw.Doors.Select(door => door.Position * Factor)), id + " 门位水平坐标 ×5");

                // 核心层口径:战斗房放大后按面积补中场掩体簇、补中场落点簇,原有出现点与新增点都在。
                Assert.That(layout.Cover.Count, Is.GreaterThan(raw.Cover.Count), id + " 战斗房应按面积补掩体，数量不减少");
                Assert.That(layout.MidfieldClusters.Count, Is.GreaterThanOrEqualTo(3), id + " 放大后中场应按面积生成若干簇");
                foreach (var cluster in layout.MidfieldClusters)
                {
                    Assert.That(layout.Cover.Any(c => Vector2.Distance(c.Center, cluster) < 7f), Is.True,
                        id + $" 中场簇 {cluster} 周围应有掩体");
                }

                // 战斗房出现点只增不减且最多补 8 个;非战斗房保持原值(本世界三张均为战斗房)。
                Assert.That(layout.EnemySpawns.Count, Is.GreaterThanOrEqualTo(raw.EnemySpawns.Count), id + " 出现点数量不减少");
                Assert.That(layout.EnemySpawns.Count, Is.LessThanOrEqualTo(raw.EnemySpawns.Count + MaxAddedMidfieldSpawns),
                    id + " 战斗房最多补 8 个中场落点");
                for (var i = 0; i < raw.EnemySpawns.Count; i++)
                {
                    var expected = raw.EnemySpawns[i].Position;
                    Assert.That(layout.EnemySpawns[i].Position,
                        Is.EqualTo(new Vector3(expected.x * Factor, expected.y, expected.z * Factor)), id + $" enemySpawns[{i}] 原落点水平坐标 ×5");
                }

                var player = new Vector2(layout.PlayerSpawn.Position.x, layout.PlayerSpawn.Position.z);
                var maxDistance = config.Rules.EnemySpawnMaxDistanceFromPlayer;
                for (var i = raw.EnemySpawns.Count; i < layout.EnemySpawns.Count; i++)
                {
                    var added = layout.EnemySpawns[i];
                    Assert.That(added.Tags.Contains(RoomSpawnTags.Ground), Is.True, id + $" 新增 enemySpawns[{i}] 应在地面");
                    Assert.That(added.Position.y, Is.EqualTo(0f).Within(0.001f), id + $" 新增 enemySpawns[{i}] 高度");
                    var distance = Vector2.Distance(new Vector2(added.Position.x, added.Position.z), player);
                    Assert.That(distance, Is.GreaterThanOrEqualTo(9f).And.LessThanOrEqualTo(maxDistance),
                        id + $" 新增 enemySpawns[{i}] 应在玩家半场落点带内");
                }

                // 坡道坡度补偿:宽度 ×5、跑长与升高保持原值,坡度回到放大前。
                for (var i = 0; i < raw.Ramps.Count; i++)
                {
                    var rawRamp = raw.Ramps[i];
                    var ramp = layout.Ramps[i];
                    var rawSlope = Mathf.Atan2(rawRamp.Rise, rawRamp.Size.y) * Mathf.Rad2Deg;
                    Assert.That(ramp.SlopeDegrees, Is.EqualTo(rawSlope).Within(0.5f), id + $" ramps[{i}] 坡度应补偿回放大前");
                    Assert.That(ramp.Size.y, Is.EqualTo(rawRamp.Size.y).Within(0.001f), id + $" ramps[{i}] 跑长不随比例放大");
                    Assert.That(ramp.Size.x, Is.EqualTo(rawRamp.Size.x * Factor).Within(0.001f), id + $" ramps[{i}] 宽度 ×5");
                    Assert.That(ramp.Rise, Is.EqualTo(rawRamp.Rise).Within(0.001f), id + $" ramps[{i}] 升高不变");
                }

                var scaledIssues = RoomTestSupport.ValidateLayout(layout, config);
                Assert.That(scaledIssues, Is.Empty, id + " ×5 数据校验: " + RoomTestSupport.Describe(scaledIssues));

                // 实测(只记日志,不做硬断言):核心层补的中场簇/补采样掩体离出生点多远。
                var originCovers = layout.Cover.Take(raw.Cover.Count).ToList();
                var addedCovers = layout.Cover.Skip(raw.Cover.Count).ToList();
                float Nearest(IEnumerable<RoomBox> covers) =>
                    covers.Select(c => Vector2.Distance(c.Center, player)).DefaultIfEmpty(999f).Min();
                float NearestFront(IEnumerable<RoomBox> covers) =>
                    covers.Where(c => c.Center.y > player.y && Mathf.Abs(c.Center.x - player.x) <= c.Center.y - player.y)
                        .Select(c => Vector2.Distance(c.Center, player)).DefaultIfEmpty(999f).Min();
                var nearestOrigin = Nearest(originCovers);
                var nearestAdded = Nearest(addedCovers);
                var nearestAll = Nearest(layout.Cover);
                var frontOrigin = NearestFront(originCovers);
                var frontAll = NearestFront(layout.Cover);
                var addedWithin25 = addedCovers.Count(c => Vector2.Distance(c.Center, player) <= 25f);
                var addedWithin40 = addedCovers.Count(c => Vector2.Distance(c.Center, player) <= 40f);
                Debug.Log($"[Shards][Impasto] scaled-layout template={id} bounds={layout.Arena.Size.x:0}x{layout.Arena.Size.y:0} " +
                          $"cover={raw.Cover.Count}->{layout.Cover.Count} spawns={raw.EnemySpawns.Count}->{layout.EnemySpawns.Count} " +
                          $"clusters={layout.MidfieldClusters.Count} nearestOrigin={nearestOrigin:0.0}m nearestAdded={nearestAdded:0.0}m " +
                          $"nearestAll={nearestAll:0.0}m frontOrigin45={frontOrigin:0.0}m frontAll45={frontAll:0.0}m " +
                          $"addedWithin25={addedWithin25} addedWithin40={addedWithin40}");
            }
        }

        [Test]
        public void ScaleConfig_AppliesToAllTemplates_AndFactorOneDisables()
        {
            var scale = new RoomScaleConfig();
            Assert.That(scale.Factor, Is.EqualTo(Factor));
            foreach (var id in Expected)
            {
                Assert.That(scale.FactorFor(id), Is.EqualTo(Factor), id);
            }

            // 核心层已取消白名单:比例因子 ×5 对全部模板生效,只有 Factor=1 才关闭放大。
            Assert.That(scale.FactorFor("pastoral.ots.combat.orchard"), Is.EqualTo(Factor), "田园果园同样按 ×5");
            Assert.That(scale.FactorFor("dunhuang.ots.combat.cloud-terrace"), Is.EqualTo(Factor), "其他世界模板同样按 ×5");
            Assert.That(scale.FactorFor("clay.ots.combat.kiln"), Is.EqualTo(Factor), "黏土模板同样按 ×5");
            Assert.That(new RoomScaleConfig { Factor = 1f }.FactorFor(Expected[0]), Is.EqualTo(1f), "Factor=1 时关闭放大");
        }

        [Test]
        public void Layouts_FollowAreaAndPerimeterCounts()
        {
            foreach (var id in Expected)
            {
                var layout = RoomTestSupport.LoadLayout(id);
                var width = layout.Arena.Size.x;
                var depth = layout.Arena.Size.y;
                var area = width * depth;
                var perimeter = 2f * (width + depth);
                var hx = width * 0.5f;
                var hz = depth * 0.5f;
                var spawn = layout.PlayerSpawn.Position;
                var spawnXZ = new Vector2(spawn.x, spawn.z);

                // 出现点数量 = 面积 / 100(至少 10),其中高台点取自平台体量;出口固定 3 扇。
                Assert.That(layout.EnemySpawns.Count, Is.EqualTo(Mathf.Max(10, Mathf.RoundToInt(area / 100f))), id + " 出现点按面积");
                Assert.That(layout.EnemySpawns.Count(s => s.Tags.Contains(RoomSpawnTags.Elevated)), Is.GreaterThanOrEqualTo(4), id);

                // 掩体目标数 = max(10, 面积 / 48, 周长 / 7 向上取整):面积与周长两条口径都成立。
                var coverAreaBound = Mathf.Max(10, Mathf.RoundToInt(area / 48f));
                var coverPerimeterBound = Mathf.CeilToInt(perimeter / 7f);
                Assert.That(layout.Cover.Count, Is.GreaterThanOrEqualTo(coverAreaBound), id + " 掩体数量至少达到面积口径下界");
                Assert.That(layout.Cover.Count, Is.GreaterThanOrEqualTo(coverPerimeterBound), id + " 掩体数量至少达到周长口径下界");
                Assert.That(layout.Cover.Count, Is.GreaterThanOrEqualTo(Mathf.Max(10, coverAreaBound, coverPerimeterBound)), id);
                Assert.That(layout.Cover.Count(c => c.Height >= 1f), Is.GreaterThanOrEqualTo(3), id);

                // 掩体不是只贴墙和角落:离四面墙都超过 5m(基础;×5 后 25m)的中场掩体至少 周长 / 12 件;
                // 玩家出生点 8m(基础;×5 后 40m)内至少 4 件,其中位于出生点前方半场(z > 出生点)的至少 2 件。
                var interior = layout.Cover.Count(c => Mathf.Abs(c.Center.x) < hx - 5f && Mathf.Abs(c.Center.y) < hz - 5f);
                Assert.That(interior, Is.GreaterThanOrEqualTo(Mathf.RoundToInt(perimeter / 12f)), id + " 中场掩体按周长");
                var near = layout.Cover.Count(c => Vector2.Distance(c.Center, spawnXZ) <= 8f);
                Assert.That(near, Is.GreaterThanOrEqualTo(4), id + " 出生点 8m(×5 后 40m)内应有掩体");
                var frontNear = layout.Cover.Count(c => c.Center.y > spawn.z && Vector2.Distance(c.Center, spawnXZ) <= 8f);
                Assert.That(frontNear, Is.GreaterThanOrEqualTo(2), id + " 出生点前方半场(z > 出生点)8m(×5 后 40m)内应有掩体");

                // 周长口径的独立结构:港口码头的吊臂塔数量 = max(2, 周长 / 41 四舍五入)。
                if (id.EndsWith("harbor-quay"))
                {
                    Assert.That(layout.Walls.Count, Is.EqualTo(Mathf.Max(2, Mathf.RoundToInt(perimeter / 41f))), id + " 吊臂塔按周长");
                }

                Assert.That(layout.Platforms.Count, Is.GreaterThanOrEqualTo(1), id);
                Assert.That(layout.Ramps.Count, Is.GreaterThanOrEqualTo(layout.Platforms.Count), id, "每块平台至少一条坡道可达");
                Assert.That(layout.Doors.Count(d => d.Role == RoomDoorRole.Exit), Is.EqualTo(3), id);
                Debug.Log($"[Shards][Impasto] template={id} base={width}x{depth} area={area:0} perimeter={perimeter:0} " +
                          $"cover={layout.Cover.Count}(areaBound={coverAreaBound},perimBound={coverPerimeterBound},interior={interior},near8m={near},frontNear8m={frontNear}) " +
                          $"platforms={layout.Platforms.Count} ramps={layout.Ramps.Count} spawns={layout.EnemySpawns.Count} doors={layout.Doors.Count}");
            }
        }
    }
}
