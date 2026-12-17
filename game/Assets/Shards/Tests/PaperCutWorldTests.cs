using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Core.Stats;
using Shards.Game.Enemies;
using Shards.Game.Input;
using Shards.Game.Player;
using Shards.Game.Rendering.Style;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 剪纸世界「分层」规则与场景的行为验收(PlayMode):
    /// 断言真实命中结果、真实 transform 与真实场景状态,不只断言数据字段。
    /// 不搭 TestArena:房间自带几何,避免夹具墙体混进站立点校验。
    /// </summary>
    public sealed class PaperCutWorldTests : GameplayTestBase
    {
        protected override IEnumerator OnSceneReady()
        {
            Bootstrap.MainCamera.aspect = 16f / 9f;
            GameInput.SetMode(InputMode.Gameplay);
            yield return null;
        }

        private Room BuildRoom(string templateId, float originX)
        {
            var layout = RoomTestSupport.LoadLayout(templateId);
            var room = RoomBuilder.Build(layout, new RoomBuildContext
            {
                Config = Bootstrap.Tuning.Rooms,
                Origin = new Vector3(originX, 0f, 300f),
                Style = slot => Bootstrap.Rendering.Style.GetMaterial(StyleSlot.Ground),
            });
            var issues = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
            Assert.That(issues, Is.Empty, $"房间 {templateId} 搭好后没有通过校验:\n{RoomTestSupport.Describe(issues)}");
            return room;
        }

        [UnityTest]
        public IEnumerator LayerRegions_ScenerySkyAndTags_FollowTheRoomDesign()
        {
            var oldSky = RenderSettings.skybox;
            using var fold = BuildRoom("papercut.ots.combat.foldgate", 0f);
            var world = new PaperCutWorld(Bootstrap, fold);
            try
            {
                // 三条横纸:南黄(0)、中绿(1)、北紫(2),折线在 z=-4 与 z=5。
                Assert.That(world.LayerOf(fold.Origin + new Vector3(0f, 0f, -10f)), Is.EqualTo(0));
                Assert.That(world.LayerOf(fold.Origin + new Vector3(0f, 0f, 0f)), Is.EqualTo(1));
                Assert.That(world.LayerOf(fold.Origin + new Vector3(0f, 0f, 10f)), Is.EqualTo(2));
                Assert.That(world.LayerOf(fold.Origin + new Vector3(0f, 0f, -3.9f)), Is.EqualTo(1), "折线 z=-4 以南一寸仍是中层");
                Assert.That(world.LayerOf(fold.Origin + new Vector3(0f, 0f, 5.1f)), Is.EqualTo(2));

                // 布景真的立起来了:三张纸面、剪纸布景节点、天空被换掉。
                Assert.That(fold.PropRoot.Find("Paper Cut Scenery"), Is.Not.Null);
                Assert.That(world.SheetCount, Is.EqualTo(3));
                Assert.That(RenderSettings.skybox, Is.Not.SameAs(oldSky), "剪纸世界要换上自己的纸天空");
            }
            finally
            {
                world.Dispose();
            }

            yield return null;
            Assert.That(fold.PropRoot.Find("Paper Layer Tags"), Is.Null, "离房后层标节点不应残留");
            Assert.That(RenderSettings.skybox, Is.SameAs(oldSky), "离房后天空应还原");
        }

        [UnityTest]
        public IEnumerator ScaledFoldgate_PlanSceneryAndScatterFollowRoomScale()
        {
            var template = Bootstrap.RoomTemplates.Find("papercut.ots.combat.foldgate");
            Assert.That(template, Is.Not.Null);
            var layout = ((LayoutRoomTemplate)template).Layout;
            Assert.That(layout.ScaleFactor, Is.EqualTo(5f));
            var plan = PaperCutLayouts.For("papercut.ots.combat.foldgate", 5f);
            Assert.That(plan.Passages[0].Position, Is.EqualTo(new Vector2(-8f * 5f, -4f * 5f)));
            Assert.That(plan.Passages[0].Width, Is.EqualTo(2.6f * 5f).Within(0.001f));
            using var fold = template.Build(new RoomBuildContext { Config = Bootstrap.Tuning.Rooms });
            var world = new PaperCutWorld(Bootstrap, fold);
            try
            {
                Assert.That(world.LayerOf(fold.Origin + new Vector3(0f, 0f, -10f * 5f)), Is.EqualTo(0));
                Assert.That(world.LayerOf(fold.Origin + new Vector3(0f, 0f, 0f)), Is.EqualTo(1));
                Assert.That(world.LayerOf(fold.Origin + new Vector3(0f, 0f, 10f * 5f)), Is.EqualTo(2));
                Assert.That(world.LayerOf(fold.Origin + new Vector3(0f, 0f, -3.9f * 5f)), Is.EqualTo(1), "缩放后的折线 z=-20 以南仍是中层");
                Assert.That(world.LayerOf(fold.Origin + new Vector3(0f, 0f, 5.1f * 5f)), Is.EqualTo(2));
                Assert.That(world.SheetCount, Is.EqualTo(3));
                Assert.That(world.ScatterCount, Is.EqualTo(RoomScaleDensity.AreaCount(6, 5f)),
                    "地面纸屑按面积密度生成：基准 6 片 ×5² = 150 片。");
            }
            finally
            {
                world.Dispose();
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator CrossLayerMelee_Misses_RangedPierces_SameLayerMelee_Hits()
        {
            using var room = BuildRoom("papercut.ots.combat.foldgate", 200f);
            var player = SpawnPlayer(view: null, position: room.PlayerSpawn, yawDegrees: room.PlayerSpawnYaw);
            Bootstrap.Enemies.BindRoom(room);
            var far = Bootstrap.Enemies.Spawn("enemy.paper_shuttle", room.Origin + new Vector3(0f, 0f, 10f));
            var near = Bootstrap.Enemies.Spawn("enemy.paper_shuttle", room.Origin + new Vector3(0f, 0f, -10f));
            far.Unit.HurtProtectionDuration = 0f;
            near.Unit.HurtProtectionDuration = 0f;
            // 玩家单位带暴击率,Strike 走完整命中结算含随机暴击;零化暴击让伤害断言确定。
            player.Unit.Stats.SetBase(StatIds.CritChance, 0f);
            var oldSky = RenderSettings.skybox;
            using var world = new PaperCutWorld(Bootstrap, room);

            // 前提:三方真的站在不同纸层上,纸梭真的生成在场。
            Assert.That(far, Is.Not.Null);
            Assert.That(world.LayerOf(player.Unit), Is.EqualTo(0));
            Assert.That(world.LayerOf(far.Unit), Is.EqualTo(2));
            Assert.That(world.LayerOf(near.Unit), Is.EqualTo(0));

            // 异层挥砍落空:没有伤害、没有硬直击退,结果是 NoEffect,并迸出纸屑。
            var cross = Strike(player.Unit, far.Unit, 20f, AttackKind.Melee);
            Assert.That(cross.HealthLost, Is.EqualTo(0f));
            Assert.That(cross.Outcome, Is.EqualTo(HitOutcome.NoEffect));
            Assert.That(world.CrossLayerCancels, Is.EqualTo(1));
            Assert.That(world.ScrapCount, Is.GreaterThan(0), "异层挥砍落空应有纸屑反馈");

            // 远程穿层可中。
            var pierce = Strike(player.Unit, far.Unit, 20f, AttackKind.Ranged);
            Assert.That(pierce.HealthLost, Is.EqualTo(20f).Within(0.001f));
            Assert.That(world.CrossLayerRangedHits, Is.EqualTo(1));

            // 同层挥砍命中。
            var same = Strike(player.Unit, near.Unit, 20f, AttackKind.Melee);
            Assert.That(same.HealthLost, Is.EqualTo(20f).Within(0.001f));

            // 规则对双方对等生效:纸梭的异层挥砍也落空,它的飞镖穿层可中。
            var enemyCross = Strike(far.Unit, player.Unit, 10f, AttackKind.Melee);
            Assert.That(enemyCross.HealthLost, Is.EqualTo(0f));
            Assert.That(enemyCross.Outcome, Is.EqualTo(HitOutcome.NoEffect));
            var enemyPierce = Strike(far.Unit, player.Unit, 10f, AttackKind.Ranged);
            Assert.That(enemyPierce.HealthLost, Is.EqualTo(10f).Within(0.001f));

            // 层标真的挂在每个单位头顶(读实际 transform)。
            world.Tick(0.1f);
            var tags = room.PropRoot.Find("Paper Layer Tags");
            Assert.That(tags, Is.Not.Null);
            var tagCount = 0;
            foreach (Transform child in tags)
            {
                if (child.name != "Layer Tag") continue; // 纸屑也挂在同一节点下,按名字过滤。
                tagCount++;
                Assert.That(child.localPosition.y, Is.GreaterThan(2f), "层标应悬在单位头顶");
            }
            Assert.That(tagCount, Is.EqualTo(3), "玩家与两只纸梭各挂一枚层标");

            // 离房清理:纸屑、层标、天空全部还原,不残留场景状态。
            world.Dispose();
            yield return null;
            Assert.That(world.ScrapCount, Is.Zero);
            Assert.That(world.TagCount, Is.Zero);
            Assert.That(room.PropRoot.Find("Paper Layer Tags"), Is.Null);
            Assert.That(RenderSettings.skybox, Is.SameAs(oldSky));
        }

        [UnityTest]
        public IEnumerator PlaytestEntry_CommandLineParsingAndAutoInstall()
        {
            // 参数解析:带值取模板、无 flag 不挂、有 flag 无值取缺省。
            Assert.That(PaperCutPlaytest.TryResolveTemplate(new[] { "-shardsPapercut", "papercut.td2d.combat.scissors" }, out var explicitId), Is.True);
            Assert.That(explicitId, Is.EqualTo("papercut.td2d.combat.scissors"));
            Assert.That(PaperCutPlaytest.TryResolveTemplate(new[] { "-batchMode" }, out _), Is.False);
            Assert.That(PaperCutPlaytest.TryResolveTemplate(new[] { PaperCutPlaytest.Argument }, out var defaultId), Is.True);
            Assert.That(defaultId, Is.EqualTo(PaperCutPlaytest.DefaultTemplate));

            // 入口挂载:AutoInstall 按注入参数找到场景里的 Bootstrap 并挂上试玩夹具。
            Assert.That(PaperCutPlaytest.AutoInstall(new[] { PaperCutPlaytest.Argument, "papercut.ots.combat.foldgate" }), Is.True);
            var fixture = UnityEngine.Object.FindFirstObjectByType<PaperCutPlaytest>();
            Assert.That(fixture, Is.Not.Null);
            Assert.That(fixture.Cleared, Is.False);
            yield return null;
        }

        [UnityTest]
        public IEnumerator KitemarshAndKitefield_PassNavMeshReachabilityValidation()
        {
            using var marsh = BuildRoom("papercut.ots.combat.kitemarsh", 400f);
            Assert.That(RoomValidator.Validate(marsh, Bootstrap.Tuning.Rooms), Is.Empty, "kitemarsh 搭好后应通过导航校验");
            foreach (var spawn in marsh.EnemySpawns)
            {
                Assert.That(marsh.IsReachable(marsh.PlayerSpawn, spawn.Position), Is.True, $"kitemarsh 走不到 {spawn.Position}");
            }

            using var field = BuildRoom("papercut.td2d.combat.kitefield", 600f);
            Assert.That(RoomValidator.Validate(field, Bootstrap.Tuning.Rooms), Is.Empty, "kitefield 搭好后应通过导航校验");
            foreach (var spawn in field.EnemySpawns)
            {
                Assert.That(field.IsReachable(field.PlayerSpawn, spawn.Position), Is.True, $"kitefield 走不到 {spawn.Position}");
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator PaperShuttle_IsAThinSheet_WithGoldCutoutCore()
        {
            using var room = BuildRoom("papercut.td2d.combat.scissors", 400f);
            Bootstrap.Enemies.BindRoom(room);
            var shuttle = Bootstrap.Enemies.Spawn("enemy.paper_shuttle", room.Origin + new Vector3(0f, 0f, 0f));
            yield return null;

            // 前提:生成的确实是纸梭且活着。
            Assert.That(shuttle, Is.Not.Null);
            Assert.That(shuttle.Def.Id, Is.EqualTo("enemy.paper_shuttle"));
            Assert.That(shuttle.IsDead, Is.False);

            var body = shuttle.transform.Find("Body");
            Assert.That(body, Is.Not.Null, "纸梭应有薄片身体");
            var bounds = body.GetComponent<Renderer>().bounds;
            Assert.That(bounds.size.z, Is.LessThanOrEqualTo(0.25f), "纸梭身体必须是薄片(侧面难以下手)");
            Assert.That(bounds.size.y, Is.GreaterThanOrEqualTo(1.2f), "薄片要立得够高,读得出敌人轮廓");

            var core = shuttle.transform.Find("Core");
            Assert.That(core, Is.Not.Null);
            Assert.That(core.GetComponent<Renderer>().sharedMaterial,
                Is.SameAs(Bootstrap.Rendering.Style.GetMaterial(StyleSlot.EnemyAccent)), "镂空纸芯应使用敌方亮色槽");
        }

        [UnityTest]
        public IEnumerator PapercutPlaytestEntry_BootsRoomPlayerEnemiesAndView()
        {
            var fixture = Bootstrap.gameObject.AddComponent<PaperCutPlaytest>();
            fixture.Setup(Bootstrap, "papercut.td2d.combat.scissors");
            try
            {
                Assert.That(fixture.Room, Is.Not.Null);
                Assert.That(fixture.World, Is.Not.Null);
                Assert.That(fixture.Player, Is.Not.Null);
                Assert.That(fixture.Room.TemplateId, Is.EqualTo("papercut.td2d.combat.scissors"));
                Assert.That(Bootstrap.Views.IsActive, Is.True);
                Assert.That(Bootstrap.Views.Current.Id, Is.EqualTo(ViewModeId.TopDown2D));
                Assert.That(fixture.Room.EnemySpawns.Count, Is.GreaterThanOrEqualTo(8), "剪刀裁模板至少有 8 个出现点（放大后另含中场落点簇）");
                Assert.That(fixture.SpawnedEnemies, Is.EqualTo(System.Math.Min(12, fixture.Room.EnemySpawns.Count)), "试玩入口在每个出现点生成纸梭，最多 12 只");
                Assert.That(Bootstrap.Enemies.AliveCount, Is.EqualTo(fixture.SpawnedEnemies));
                Assert.That(fixture.Player.Controller.enabled, Is.True, "试玩入口要交出操作权");
                Assert.That(fixture.Player.Interactor.enabled, Is.True);

                fixture.Player.Unit.Invincibility.Add("papercut-test");
                foreach (var enemy in new List<EnemyActor>(Bootstrap.Enemies.Enemies))
                {
                    enemy.Unit.HurtProtectionDuration = 0f;
                    Strike(fixture.Player.Unit, enemy.Unit, 9999f, AttackKind.Ranged);
                }

                Assert.That(fixture.Cleared, Is.True, "全部纸梭被击败后试玩入口应报告清房");
            }
            finally
            {
                UnityEngine.Object.Destroy(fixture);
            }

            yield return null;
        }
    }
}
