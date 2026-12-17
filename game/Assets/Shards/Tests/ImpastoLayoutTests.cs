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
    /// 油画厚涂世界(world.impasto)的数据级验收:模板登记、基础与 ×5 布局校验、白名单,
    /// 以及"数量按面积 / 周长推导"的生成口径。不搭房间,不碰导航网格。
    /// </summary>
    public sealed class ImpastoLayoutTests
    {
        private const string WorldId = "world.impasto";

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
            foreach (var id in Expected)
            {
                var raw = RoomTestSupport.LoadLayout(id);
                var layout = ((LayoutRoomTemplate)source.Find(id)).Layout;
                Assert.That(layout.ScaleFactor, Is.EqualTo(5f), id + " 应在白名单下按 ×5 放大");
                Assert.That(layout.Arena.Size.x, Is.EqualTo(raw.Arena.Size.x * 5f), id);
                Assert.That(layout.Arena.Size.y, Is.EqualTo(raw.Arena.Size.y * 5f), id);
                Assert.That(layout.Arena.WallHeight, Is.EqualTo(raw.Arena.WallHeight), id + " 墙高不随水平比例放大");
                Assert.That(layout.PlayerSpawn.Position,
                    Is.EqualTo(new Vector3(raw.PlayerSpawn.Position.x * 5f, raw.PlayerSpawn.Position.y, raw.PlayerSpawn.Position.z * 5f)), id);
                Assert.That(layout.EnemySpawns.Count, Is.EqualTo(raw.EnemySpawns.Count), id);
                Assert.That(layout.Doors.Count, Is.EqualTo(raw.Doors.Count), id);
                var scaledIssues = RoomTestSupport.ValidateLayout(layout, new RoomBuildConfig());
                Assert.That(scaledIssues, Is.Empty, id + " ×5 数据校验: " + RoomTestSupport.Describe(scaledIssues));
            }
        }

        [Test]
        public void ScaleWhitelist_AppliesToImpasto_AndLeavesOtherWorldsAlone()
        {
            var scale = new RoomScaleConfig();
            Assert.That(scale.Factor, Is.EqualTo(5f));
            foreach (var id in Expected)
            {
                Assert.That(scale.FactorFor(id), Is.EqualTo(5f), id);
            }

            Assert.That(scale.FactorFor("pastoral.ots.combat.orchard"), Is.EqualTo(5f), "果园原型仍按 ×5");
            Assert.That(scale.FactorFor("dunhuang.ots.combat.cloud-terrace"), Is.EqualTo(1f), "其他世界模板不应被本分支白名单放大");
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
