using NUnit.Framework;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Game.Combat;
using Shards.Game.Rooms;
using Shards.Game.Views;
using Function = Shards.Core.Difficulty.RoomFunction;

namespace Shards.Tests
{
    /// <summary>
    /// 剪纸世界的数据侧验收:内容表加载、世界与原生敌人登记、四个战斗模板的布局校验、
    /// 计划绑定与层划分数据。不需要场景,跑在 EditMode。
    /// </summary>
    public sealed class PaperCutContentTests
    {
        public static readonly string[] PapercutTemplates =
        {
            "papercut.ots.combat.foldgate",
            "papercut.ots.combat.kitemarsh",
            "papercut.td2d.combat.scissors",
            "papercut.td2d.combat.kitefield",
        };

        private static ContentDatabase LoadDatabase()
        {
            try
            {
                return GameContent.Load(GameContent.DefaultDataDirectory).Database;
            }
            catch (ContentValidationException exception)
            {
                Assert.Fail("内容数据校验不通过:\n" + exception.Message);
                return null;
            }
        }

        [Test]
        public void ContentDirectory_Loads_WithPapercutWorld()
        {
            var database = LoadDatabase();
            Assert.That(database.Worlds.Contains("world.papercut"), Is.True, "worlds.json 里要有剪纸世界");
            Assert.That(database.Enemies.Get("enemy.paper_shuttle"), Is.Not.Null, "enemies.json 里要有纸梭");
            Assert.That(database.RoomTemplates.Contains("room.papercut.shoulder.a"), Is.True);
            Assert.That(database.RoomTemplates.Contains("room.papercut.shoulder.b"), Is.True);
            Assert.That(database.RoomTemplates.Contains("room.papercut.top2d.a"), Is.True);
            Assert.That(database.RoomTemplates.Contains("room.papercut.top2d.b"), Is.True);
        }

        [Test]
        public void PapercutWorld_AllowsExactlyTheTwoImplementedViewModes()
        {
            var database = LoadDatabase();
            Assert.That(database.Worlds.TryGet("world.papercut", out var world), Is.True);
            Assert.That(world.Allows(ViewMode.OverShoulder), Is.True);
            Assert.That(world.Allows(ViewMode.TopDown2D), Is.True);
            // 规格允许集是 SHBT;H/B 两档的镜头装置还没有实现,先不开放。
            Assert.That(world.Allows(ViewMode.FirstPerson), Is.False);
            Assert.That(world.ViewModes.Count, Is.EqualTo(2));
        }

        [Test]
        public void PaperShuttle_IsNativeToPapercut_AndSpawnsInBothEnabledModes()
        {
            var database = LoadDatabase();
            var enemy = database.Enemies.Get("enemy.paper_shuttle");
            Assert.That(enemy, Is.Not.Null);
            Assert.That(enemy.IsNative, Is.True, "纸梭必须是剪纸世界独占的原生敌人");
            Assert.That(enemy.AppearsIn("world.papercut", ViewMode.OverShoulder), Is.True);
            Assert.That(enemy.AppearsIn("world.papercut", ViewMode.TopDown2D), Is.True);
            Assert.That(enemy.AppearsIn("world.pastoral", ViewMode.OverShoulder), Is.False, "纸梭不应混进田园的波次");
        }

        [Test]
        public void PapercutTemplates_PassLayoutValidation()
        {
            foreach (var id in PapercutTemplates)
            {
                var layout = RoomTestSupport.LoadLayout(id);
                var issues = RoomTestSupport.ValidateLayout(layout, new RoomBuildConfig());
                Assert.That(issues, Is.Empty, $"{id} 布局校验不通过:\n{RoomTestSupport.Describe(issues)}");
            }
        }

        [Test]
        public void PapercutTemplates_MeetCombatCategoryPromises()
        {
            // 每个启用类别至少两张战术布局不同的战斗模板(room-system/穿行规格)。
            var shoulder = 0;
            var topDown = 0;
            foreach (var id in PapercutTemplates)
            {
                var layout = RoomTestSupport.LoadLayout(id);
                Assert.That(layout.World, Is.EqualTo("world.papercut"));
                Assert.That(layout.Function, Is.EqualTo(Shards.Game.Rooms.RoomFunction.Combat));
                var exits = 0;
                foreach (var door in layout.Doors)
                {
                    if (door.Role == RoomDoorRole.Exit)
                    {
                        exits++;
                    }
                }

                Assert.That(exits, Is.GreaterThanOrEqualTo(3), $"{id} 战斗模板至少 3 个出口");
                Assert.That(layout.EnemySpawns.Count, Is.GreaterThanOrEqualTo(8), $"{id} 战斗模板至少 8 个出现点");
                if (layout.ViewMode == ViewModeId.OverTheShoulder)
                {
                    shoulder++;
                }
                else if (layout.ViewMode == ViewModeId.TopDown2D)
                {
                    topDown++;
                }
            }

            Assert.That(shoulder, Is.EqualTo(2));
            Assert.That(topDown, Is.EqualTo(2));
        }

        [Test]
        public void PlanLayouts_BindPapercutTemplates()
        {
            var database = LoadDatabase();
            var templates = LayoutRoomTemplateSource.LoadOrThrow(
                new DirectoryContentSource(GameContent.DefaultDataDirectory), new RoomBuildConfig());
            PlanLayouts layouts;
            try
            {
                layouts = new PlanLayouts(database, templates);
            }
            catch (ContentValidationException exception)
            {
                Assert.Fail("模板计划绑定校验不通过:\n" + exception.Message);
                return;
            }

            Assert.That(layouts.Resolve("room.papercut.shoulder.a", Function.Combat).Id, Is.EqualTo("papercut.ots.combat.foldgate"));
            Assert.That(layouts.Resolve("room.papercut.shoulder.b", Function.Hard).Id, Is.EqualTo("papercut.ots.combat.kitemarsh"));
            Assert.That(layouts.Resolve("room.papercut.top2d.a", Function.Combat).Id, Is.EqualTo("papercut.td2d.combat.scissors"));
            Assert.That(layouts.Resolve("room.papercut.top2d.b", Function.Elite).Id, Is.EqualTo("papercut.td2d.combat.kitefield"));
        }

        [Test]
        public void PapercutTemplates_ScaledX5_PassValidationAndFollowCoreScale()
        {
            var config = new RoomBuildConfig();
            var factor = config.Scale.Factor;
            Assert.That(factor, Is.GreaterThan(1f), "核心层默认应放大房间（面积 ×25）。");
            // 模板来源读取后立刻校验缩放后的布局；能加载成功且逐项复核通过，说明 ×5 布局没有被校验拒绝。
            var source = LayoutRoomTemplateSource.LoadOrThrow(
                new DirectoryContentSource(GameContent.DefaultDataDirectory), config);
            foreach (var id in PapercutTemplates)
            {
                var raw = RoomTestSupport.LoadLayout(id);
                var template = source.Find(id) as LayoutRoomTemplate;
                Assert.That(template, Is.Not.Null, id + " 应出现在缩放后的模板池里。");
                var layout = template.Layout;
                Assert.That(layout.ScaleFactor, Is.EqualTo(factor), id + " 应按核心层统一比例放大。");
                Assert.That(layout.Function, Is.EqualTo(Shards.Game.Rooms.RoomFunction.Combat), id + " 剪纸模板目前均为战斗房。");
                Assert.That(layout.Arena.Size.x, Is.EqualTo(raw.Arena.Size.x * factor).Within(0.01f), id);
                Assert.That(layout.Arena.Size.y, Is.EqualTo(raw.Arena.Size.y * factor).Within(0.01f), id);
                Assert.That(layout.Arena.WallHeight, Is.EqualTo(raw.Arena.WallHeight), id + " 墙高不随放大变化。");
                Assert.That(layout.Doors.Count, Is.EqualTo(raw.Doors.Count), id);
                for (var i = 0; i < raw.Doors.Count; i++)
                {
                    Assert.That(layout.Doors[i].Position, Is.EqualTo(raw.Doors[i].Position * factor), id + $" doors[{i}]");
                }

                for (var i = 0; i < raw.EnemySpawns.Count; i++)
                {
                    var expected = raw.EnemySpawns[i].Position;
                    Assert.That(layout.EnemySpawns[i].Position,
                        Is.EqualTo(new UnityEngine.Vector3(expected.x * factor, expected.y, expected.z * factor)), id + $" enemySpawns[{i}]");
                }

                Assert.That(layout.Cover.Count, Is.GreaterThanOrEqualTo(raw.Cover.Count), id + " 战斗房按面积补掩体，数量不减少。");
                Assert.That(layout.MidfieldClusters, Is.Not.Empty, id + " 战斗房应生成中场掩体簇。");
                Assert.That(layout.EnemySpawns.Count, Is.InRange(raw.EnemySpawns.Count, raw.EnemySpawns.Count + 8), id + " 战斗房出现点最多 +8。");
                var issues = RoomTestSupport.ValidateLayout(layout, config);
                Assert.That(issues, Is.Empty, id + " 缩放后的布局校验不应拒绝:\n" + RoomTestSupport.Describe(issues));
            }
        }

        [Test]
        public void LayerPlans_CoverEveryPapercutTemplate()
        {
            foreach (var id in PapercutTemplates)
            {
                var plan = PaperCutLayouts.For(id);
                Assert.That(plan.Regions.Count, Is.GreaterThanOrEqualTo(3), id);
                Assert.That(plan.Passages.Count, Is.GreaterThanOrEqualTo(2), id);
                var layers = new System.Collections.Generic.HashSet<int>();
                foreach (var region in plan.Regions)
                {
                    layers.Add(region.Layer);
                }

                Assert.That(layers.Count, Is.GreaterThanOrEqualTo(2), $"{id} 至少要分出两层纸");
            }

            // 未登记的模板退化为单层:规则不拦截,布景照常。
            Assert.That(PaperCutLayouts.For("pastoral.ots.combat.orchard").Regions.Count, Is.EqualTo(1));
            Assert.That(PaperCutLayouts.For(null).Regions.Count, Is.EqualTo(1));
        }
    }
}
