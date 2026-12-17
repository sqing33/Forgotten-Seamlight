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

                // 出现点数量 = 面积 / 100(至少 10),其中高台点取自平台体量;
                // 掩体数量至少达到 面积 / 120;出口固定 3 扇。数量都随场地面积走,不是写死的常数表。
                Assert.That(layout.EnemySpawns.Count, Is.EqualTo(Mathf.Max(10, Mathf.RoundToInt(area / 100f))), id);
                Assert.That(layout.EnemySpawns.Count(s => s.Tags.Contains(RoomSpawnTags.Elevated)), Is.GreaterThanOrEqualTo(4), id);
                Assert.That(layout.Cover.Count, Is.GreaterThanOrEqualTo(Mathf.RoundToInt(area / 120f)), id);
                Assert.That(layout.Cover.Count(c => c.Height >= 1f), Is.GreaterThanOrEqualTo(3), id);
                Assert.That(layout.Platforms.Count, Is.GreaterThanOrEqualTo(1), id);
                Assert.That(layout.Ramps.Count, Is.GreaterThanOrEqualTo(layout.Platforms.Count), id, "每块平台至少一条坡道可达");
                Assert.That(layout.Doors.Count(d => d.Role == RoomDoorRole.Exit), Is.EqualTo(3), id);
                Assert.That(perimeter, Is.GreaterThan(0f));
                Debug.Log($"[Shards][Impasto] template={id} base={width}x{depth} area={area:0} perimeter={perimeter:0} " +
                          $"cover={layout.Cover.Count} platforms={layout.Platforms.Count} ramps={layout.Ramps.Count} " +
                          $"spawns={layout.EnemySpawns.Count} doors={layout.Doors.Count}");
            }
        }
    }
}
