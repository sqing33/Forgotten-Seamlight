using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Data;
using Shards.Game.Combat;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 第一阶段的九个房间模板(任务 10.2;room-system 规格"房间模板"):全部通过数据校验与导航校验,
    /// 类别与功能类型的分布符合规格,同一类别的两个模板布局真的不同。
    /// </summary>
    public sealed class RoomTemplateCatalogTests : SimulatedInputTestBase
    {
        /// <summary>模板 id 的完整清单(房间流程的模板登记表要按它对照;id 本身只写在 rooms/index.json 里)。</summary>
        public static readonly string[] ExpectedIds =
        {
            "blueprint.ots.combat.assembly-line",
            "blueprint.ots.combat.machine-shop",
            "blueprint.ots.combat.rack-aisle",
            "chalkboard.ots.combat.classroom",
            "chalkboard.ots.combat.corridor",
            "chalkboard.ots.combat.playground",
            "clay.fp.combat.shelf",
            "clay.fp.combat.workshop",
            "clay.ots.combat.kiln",
            "clay.ots.combat.press",
            "clay.ots.rest.soften",
            "comic.fp.combat.grandstreet",
            "comic.fp.combat.printworks",
            "comic.ots.combat.newsstand",
            "comic.ots.combat.rooftop",
            "comic.ots.rest.darkroom",
            "comic.td2d.combat.halftone",
            "comic.td2d.combat.panels",
            "cyberpunk.fp.combat.megastore",
            "cyberpunk.fp.combat.rain-alley",
            "cyberpunk.ots.combat.data-vault",
            "cyberpunk.ots.combat.neon-market",
            "dunhuang.ots.combat.cloud-terrace",
            "dunhuang.ots.combat.niche-court",
            "dunhuang.ots.combat.ribbon-corridor",
            "dunhuang.ots.rest.niche-hermitage",
            "dunhuang.ots.start.gate-hall",
            "embroidery.ots.combat.drying-yard",
            "embroidery.ots.combat.embroidery-court",
            "embroidery.ots.combat.loom-workshop",
            "impasto.ots.combat.garden-court",
            "impasto.ots.combat.harbor-quay",
            "impasto.ots.combat.wheat-slope",
            "origami.ots.combat.bridge-court",
            "origami.ots.combat.crane-forest",
            "origami.ots.combat.folded-valley",
            "papercut.ots.combat.foldgate",
            "papercut.ots.combat.kitemarsh",
            "papercut.td2d.combat.kitefield",
            "papercut.td2d.combat.scissors",
            "pastoral.fp.combat.courtyard",
            "pastoral.fp.combat.lanes",
            "pastoral.ots.boss.threshing-floor",
            "pastoral.ots.combat.orchard",
            "pastoral.ots.combat.terrace",
            "pastoral.ots.rest.well",
            "pastoral.ots.start.meadow",
            "pastoral.td2d.combat.hedges",
            "pastoral.td2d.combat.pillars",
            "pixel.td2d.combat.bitworks",
            "pixel.td2d.combat.spires",
            "pixel.td2d.rest.recharge",
            "porcelain.ots.combat.drying-yard",
            "porcelain.ots.combat.gallery-corridor",
            "porcelain.ots.combat.kiln-court",
            "shadowplay.ots.combat.lantern-corridor",
            "shadowplay.ots.combat.prop-vault",
            "shadowplay.ots.combat.stage-backstage",
            "sketch.ots.combat.bleachers",
            "sketch.ots.combat.classroom",
            "sketch.ots.combat.rooftop",
            "ukiyo.ots.combat.harbor",
            "ukiyo.ots.combat.reefshore",
            "ukiyo.ots.combat.tideterminate",
            "ukiyo.ots.rest.teahouse",
            "watercolor.ots.combat.lotuswalk",
            "watercolor.ots.combat.rainpark",
            "watercolor.ots.combat.teahill",
            "woodcut.ots.combat.barn",
            "woodcut.ots.combat.clearing",
            "woodcut.ots.combat.creek",
        };

        private RoomBuildConfig Config => Bootstrap.Tuning.Rooms;

        [UnityTest]
        public System.Collections.IEnumerator TemplateIndex_ListsExactlyTheRegisteredTemplates()
        {
            var source = RoomTestSupport.DataSource;
            var issues = new List<ContentIssue>();
            var ids = LayoutRoomTemplateSource.ReadIndex(source, issues);

            Assert.That(issues, Is.Empty, RoomTestSupport.Describe(issues));
            Assert.That(ids.OrderBy(id => id), Is.EqualTo(ExpectedIds.OrderBy(id => id)),
                "模板清单变了:房间流程的模板登记表要跟着改。");
            yield return null;
        }

        [UnityTest]
        public System.Collections.IEnumerator EveryTemplate_PassesDataValidation_AndTheCatalogMatchesTheSpec()
        {
            var source = LayoutRoomTemplateSource.Load(RoomTestSupport.DataSource, Config, new List<ContentIssue>());

            // 九个模板全部通过数据校验(读取、字段、位置、门位、档位承诺、集合层面的要求)才能读出来。
            var issues = new List<ContentIssue>();
            LayoutRoomTemplateSource.Load(RoomTestSupport.DataSource, Config, issues);
            Assert.That(issues, Is.Empty, RoomTestSupport.Describe(issues));
            Assert.That(source.Templates.Select(template => template.Id).OrderBy(id => id), Is.EqualTo(ExpectedIds.OrderBy(id => id)));

            // 田园 × 越肩、× 第一人称、× 2D 俯视各 2 个战斗模板;Boss、起始、休整各 1 个。
            var pastoral = source.Templates.Where(template => template.World == "world.pastoral").ToList();
            var combat = pastoral.Where(template => template.Function == RoomFunction.Combat).ToList();
            foreach (var mode in new[] { ViewModeId.OverTheShoulder, ViewModeId.FirstPerson, ViewModeId.TopDown2D })
            {
                Assert.That(
                    combat.Count(template => template.ViewMode == mode), Is.EqualTo(2),
                    Quote(mode) + " 应当有两个战斗模板。");
            }

            foreach (var function in new[] { RoomFunction.Boss, RoomFunction.Start, RoomFunction.Rest })
            {
                var matches = pastoral.Where(template => template.Function == function).ToList();
                Assert.That(matches, Has.Count.EqualTo(1), $"功能类型 {RoomLayoutReader.EnumName(function)} 应当恰好有一个模板。");
                Assert.That(matches[0].ViewMode, Is.EqualTo(ViewModeId.OverTheShoulder), $"{function} 模板按设计是越肩房间。");
            }

            foreach (var template in pastoral)
            {
                Assert.That(template.World, Is.EqualTo("world.pastoral"));
            }

            yield return null;
        }

        [UnityTest]
        public System.Collections.IEnumerator EveryTemplate_BuildsAndPassesNavigationValidation()
        {
            var source = Bootstrap.RoomTemplates;
            Assert.That(source.Templates, Has.Count.EqualTo(ExpectedIds.Length));

            foreach (var template in source.Templates)
            {
                var room = template.Build(new RoomBuildContext { Config = Config });
                try
                {
                    var issues = RoomValidator.Validate(room, Config);
                    Assert.That(issues, Is.Empty, $"模板 {template.Id} 搭出来的房间没有通过导航校验:\n" + RoomTestSupport.Describe(issues));

                    // 房间本身要报出自己的类别与可活动范围;2D 档位的房间必须是一整块可走的平地。
                    Assert.That(room.TemplateId, Is.EqualTo(template.Id));
                    Assert.That(room.World, Is.EqualTo(template.World));
                    Assert.That(room.ViewMode, Is.EqualTo(template.ViewMode));
                    Assert.That(room.Bounds.size.x, Is.GreaterThan(0f));
                    if (template.Function is RoomFunction.Start or RoomFunction.Rest)
                    {
                        Assert.That(room.EnemySpawns, Is.Empty, $"模板 {template.Id} 是 {template.Function} 房间,不能有敌人出现点。");
                    }
                    else
                    {
                        Assert.That(room.EnemySpawns, Is.Not.Empty, $"模板 {template.Id} 是 {template.Function} 房间,要有敌人出现点。");
                    }
                }
                finally
                {
                    room.Dispose();
                }

                yield return null;
            }

            // 全部房间销毁之后,导航系统里不留任何网格。
            Assert.That(UnityEngine.AI.NavMesh.CalculateTriangulation().indices.Length, Is.EqualTo(0));
        }

        /// <summary>
        /// 九个模板各自搭建加烘焙的耗时都要远低于 3 秒的换房时限(platform-support 规格"性能目标")。
        /// 这里对每个模板连搭三次,取最慢的一次;数值写到 <c>artifacts/unity/room-build-times-all.txt</c>。
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator EveryTemplate_BuildPlusBakeStaysFarBelowTheThreeSecondRoomChangeLimit()
        {
            const double limitMilliseconds = 3000.0;
            const double farBelowMilliseconds = limitMilliseconds / 10.0;
            const int repeats = 3;

            var lines = new List<string>();
            foreach (var template in Bootstrap.RoomTemplates.Templates)
            {
                var totals = new List<double>();
                var geometry = 0.0;
                var navMesh = 0.0;
                var objects = 0;
                for (var i = 0; i < repeats; i++)
                {
                    var watch = Stopwatch.StartNew();
                    var room = template.Build(new RoomBuildContext { Config = Config });
                    totals.Add(watch.Elapsed.TotalMilliseconds);
                    geometry += room.Stats.GeometryMilliseconds;
                    navMesh += room.Stats.NavMeshMilliseconds;
                    objects = room.Stats.ObjectCount;
                    room.Dispose();
                    yield return null;
                }

                lines.Add(string.Format(
                    CultureInfo.InvariantCulture,
                    "template={0} objects={1} max_total_ms={2:0.0} avg_total_ms={3:0.0} avg_geometry_ms={4:0.0} avg_navmesh_ms={5:0.0} limit_ms={6:0}",
                    template.Id, objects, totals.Max(), totals.Average(), geometry / repeats, navMesh / repeats, limitMilliseconds));
                Assert.That(totals.Max(), Is.LessThan(farBelowMilliseconds), $"模板 {template.Id} 搭建加烘焙要远低于 3 秒的换房时限。");
            }

            RoomBuilderTests.WriteTimingRecord("room-build-times-all.txt", lines);
        }

        [UnityTest]
        public System.Collections.IEnumerator SameCategoryBattleTemplates_HaveGenuinelyDifferentLayouts()
        {
            var source = Bootstrap.RoomTemplates;
            var categories = source.Templates
                .Where(template => template.Function == RoomFunction.Combat)
                .GroupBy(template => (template.World, template.ViewMode));

            foreach (var category in categories)
            {
                var layouts = category.Select(template => ((LayoutRoomTemplate)template).Layout).ToList();
                Assert.That(layouts, Has.Count.GreaterThanOrEqualTo(2), $"{category.Key} 应当至少有两个战斗模板。");

                var signatures = new HashSet<string>();
                foreach (var layout in layouts)
                {
                    Assert.That(signatures.Add(RoomSignature(layout)), Is.True,
                        $"{category.Key} 的战斗模板布局太相似:同样的场地、门位与障碍数量,重复进入分不出来。");
                }
            }

            yield return null;
        }

        /// <summary>布局的形状指纹:场地尺寸、门的分布、平台/坡道/掩体的数量。用来确认同类别两个模板不是同一张图。</summary>
        private static string RoomSignature(RoomLayout layout)
        {
            var doors = string.Join(",", layout.Doors
                .Select(door => $"{RoomLayoutReader.EnumName(door.Role)}:{door.Position.x:0.#}/{door.Position.y:0.#}")
                .OrderBy(text => text));
            return $"{layout.Arena.Size.x}x{layout.Arena.Size.y}|" +
                $"w{layout.Walls.Count}/c{layout.Cover.Count}/p{layout.Platforms.Count}/r{layout.Ramps.Count}|{doors}";
        }

        private static string Quote(ViewModeId mode) => RoomLayoutReader.EnumName(mode);
    }
}
