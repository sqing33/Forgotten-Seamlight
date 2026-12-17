using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Data;
using Shards.Game.Boot;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 敦煌壁画世界在房间比例面积 ×25（长宽 ×5）下的定向验证：
    /// 六张模板逐张按放大后的布局校验、实建、导航与可达；战斗房补中场掩体簇与落点、非战斗房不加；
    /// 试玩入口逐张进入、清房、换房；布景按面积/宽度/中场簇生成且地面噪声按世界米不随缩放变粗。
    /// 运行：pwsh tools/unity.ps1 playmode -TestFilter Dunhuang -Assembly Shards.Tests
    /// </summary>
    public sealed class DunhuangScaleTests : GameplayTestBase
    {
        private const float Factor = 5f;
        private const string NicheCourt = "dunhuang.ots.combat.niche-court";

        private static List<LayoutRoomTemplate> PackTemplates() =>
            DunhuangLayouts.Source.Templates.Cast<LayoutRoomTemplate>().ToList();

        [UnityTest]
        public IEnumerator AllPackTemplates_ScaledLayoutBuildsAndPassesValidation()
        {
            var config = Bootstrap.Tuning.Rooms;
            var originX = 300f;
            var checkedCount = 0;
            foreach (var template in PackTemplates())
            {
                var layout = template.Layout;
                var raw = DunhuangLayouts.LoadUnscaled(template.Id);
                Assert.That(layout.ScaleFactor, Is.EqualTo(Factor), template.Id + " 应按 ×5 放大");
                Assert.That(layout.Arena.Size.x, Is.EqualTo(raw.Arena.Size.x * Factor).Within(0.01f), template.Id + " 场地宽应 ×5");
                Assert.That(layout.Arena.Size.y, Is.EqualTo(raw.Arena.Size.y * Factor).Within(0.01f), template.Id + " 场地深应 ×5");
                Assert.That(layout.Arena.WallHeight, Is.EqualTo(raw.Arena.WallHeight).Within(0.01f), template.Id + " 墙高不随水平比例放大");

                var dataIssues = new List<ContentIssue>();
                RoomLayoutValidator.Validate(layout, config, dataIssues);
                Assert.That(dataIssues, Is.Empty, template.Id + " 放大后数据校验:\n" + RoomTestSupport.Describe(dataIssues));

                var room = template.Build(new RoomBuildContext { Config = config, Origin = Vector3.right * originX });
                try
                {
                    Assert.That(room.ScaleFactor, Is.EqualTo(Factor), template.Id);
                    Assert.That(room.Bounds.size.x, Is.EqualTo(raw.Arena.Size.x * Factor).Within(0.05f), template.Id);
                    Assert.That(room.Bounds.size.z, Is.EqualTo(raw.Arena.Size.y * Factor).Within(0.05f), template.Id);
                    var issues = RoomValidator.Validate(room, config);
                    Assert.That(issues, Is.Empty, template.Id + " 放大后房间校验不得拒绝:\n" + RoomTestSupport.Describe(issues));
                    Assert.That(room.IsReachable(room.PlayerSpawn, room.PlayerSpawn), Is.True, template.Id + " 出生点应落在导航网格上");
                    Assert.That(room.Exits.Count, Is.GreaterThan(0), template.Id + " 应有出口");
                    foreach (var exit in room.Exits)
                    {
                        Assert.That(room.IsReachable(room.PlayerSpawn, exit.StandPosition), Is.True,
                            template.Id + " 出生点到出口应可达");
                    }

                    foreach (var spawn in room.EnemySpawns)
                    {
                        Assert.That(room.IsReachable(room.PlayerSpawn, spawn.Position), Is.True,
                            template.Id + " 出生点到出现点应可达");
                    }

                    originX += room.Bounds.size.x + 30f;
                    checkedCount++;
                }
                finally
                {
                    room.Dispose();
                }

                yield return null;
            }

            Assert.That(checkedCount, Is.EqualTo(PackTemplates().Count), "应逐张覆盖包内全部模板");
            Assert.That(checkedCount, Is.GreaterThanOrEqualTo(6), "敦煌包应至少含起始/休整/首领与三张战斗图");
        }

        [Test]
        public void CombatTemplates_GainAreaCoverAndMidfieldSpawns_NonCombatKeepRaw()
        {
            var combatChecked = 0;
            var nonCombatChecked = 0;
            foreach (var template in PackTemplates())
            {
                var layout = template.Layout;
                var raw = DunhuangLayouts.LoadUnscaled(template.Id);
                if (layout.Function == RoomFunction.Combat)
                {
                    Assert.That(layout.Cover.Count, Is.GreaterThan(raw.Cover.Count), template.Id + " 战斗房应按面积补中场掩体簇");
                    Assert.That(layout.EnemySpawns.Count, Is.GreaterThanOrEqualTo(raw.EnemySpawns.Count), template.Id + " 战斗房出现点不应减少");
                    Assert.That(layout.EnemySpawns.Count, Is.LessThanOrEqualTo(raw.EnemySpawns.Count + 8), template.Id + " 最多补 8 个中场落点");
                    Assert.That(layout.MidfieldClusters, Is.Not.Empty, template.Id + " 战斗房应生成中场簇");
                    combatChecked++;
                }
                else
                {
                    Assert.That(layout.Cover.Count, Is.EqualTo(raw.Cover.Count), template.Id + " 非战斗房不应被加掩体簇");
                    Assert.That(layout.EnemySpawns.Count, Is.EqualTo(raw.EnemySpawns.Count), template.Id + " 非战斗房出现点保持原数量");
                    Assert.That(layout.MidfieldClusters, Is.Empty, template.Id + " 非战斗房不应有中场簇");
                    nonCombatChecked++;
                }
            }

            Assert.That(combatChecked, Is.EqualTo(3), "三张战斗模板都应补中场簇");
            Assert.That(nonCombatChecked, Is.EqualTo(3), "起始/休整/首领三张非战斗模板都应保持原掩体");
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator AllPackTemplates_PlaytestEnterClearAndSwitch()
        {
            var issues = DunhuangContent.LoadEnemiesInto(Bootstrap.Combat.Content);
            Assert.That(issues, Is.Empty, RoomTestSupport.Describe(issues));
            var harness = DunhuangPlaytest.Install(Bootstrap);
            var frames = 0;
            while (!harness.Entered && frames++ < 900) yield return null;
            Assert.That(harness.Entered, Is.True, "试玩入口应能实际进入首张图");

            var ids = PackTemplates().Select(t => t.Id).ToList();
            Assert.That(ids.Count, Is.GreaterThanOrEqualTo(6));
            Room previous = null;
            try
            {
                foreach (var id in ids)
                {
                    harness.EnterRoom(id);
                    var room = harness.Room;
                    Assert.That(harness.Entered, Is.True, id);
                    Assert.That(harness.TemplateId, Is.EqualTo(id), id);
                    Assert.That(room, Is.Not.Null, id);
                    if (previous != null)
                    {
                        Assert.That(previous.IsDisposed, Is.True, id + " 换房应拆掉上一间房");
                        previous = null;
                    }

                    var layout = DunhuangLayouts.Resolve(id).Layout;
                    Assert.That(room.ScaleFactor, Is.EqualTo(Factor), id);
                    var navIssues = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
                    Assert.That(navIssues, Is.Empty, id + " 进入后房间校验不得拒绝:\n" + RoomTestSupport.Describe(navIssues));
                    Assert.That(room.EnemySpawns.Count, Is.EqualTo(layout.EnemySpawns.Count), id + " 实建出现点数应与放大布局一致");
                    Assert.That(Bootstrap.Enemies.AliveCount, Is.EqualTo(room.EnemySpawns.Count), id + " 全部出现点应放出飘带灵");
                    Assert.That(harness.World, Is.Not.Null, id + " 应挂上敦煌世界规则与布景");
                    Assert.That(harness.Player.Motor.Settings.Gravity, Is.EqualTo(DunhuangWorld.WorldGravity).Within(0.01f), id);
                    Assert.That(room.PropRoot.Find("Dunhuang Scenery"), Is.Not.Null, id + " 应生成敦煌布景");
                    Debug.Log($"[Shards][Dunhuang][Scale] enter id={id} bounds={room.Bounds.size.x:0}x{room.Bounds.size.z:0} " +
                              $"spawns={room.EnemySpawns.Count} cover={layout.Cover.Count} clusters={layout.MidfieldClusters.Count}");

                    foreach (var actor in Bootstrap.Enemies.Enemies.Where(e => e != null && e.Unit != null && e.Unit.Health > 0f).ToList())
                    {
                        actor.Unit.SetHealth(0f);
                        yield return null;
                    }

                    for (var i = 0; i < 30 && Bootstrap.Enemies.AliveCount > 0; i++) yield return null;
                    Time.timeScale = 1f;
                    Assert.That(Bootstrap.Enemies.AliveCount, Is.Zero, id + " 清房后不应剩敌人");
                    previous = room;
                    yield return null;
                }
            }
            finally
            {
                harness.Shutdown();
            }

            yield return null;
            Assert.That(Bootstrap.Enemies.AliveCount, Is.Zero, "收尾应清空敌人");
            if (previous != null)
            {
                Assert.That(previous.IsDisposed, Is.True, "收尾应拆房");
            }
        }

        [UnityTest]
        public IEnumerator Scenery_DressesByAreaWallWidthAndMidfieldClusters()
        {
            SpawnPlayer(Views, Vector3.zero, 0f);
            yield return WaitUntilGrounded();

            var rawLayout = DunhuangLayouts.LoadUnscaled(NicheCourt);
            var scaledLayout = DunhuangLayouts.Resolve(NicheCourt).Layout;
            var rawRoom = RoomBuilder.Build(rawLayout, new RoomBuildContext { Config = Bootstrap.Tuning.Rooms, Origin = Vector3.right * 300f });
            var scaledRoom = RoomBuilder.Build(scaledLayout, new RoomBuildContext { Config = Bootstrap.Tuning.Rooms, Origin = Vector3.right * 800f });
            try
            {
                Assert.That(RoomValidator.Validate(rawRoom, Bootstrap.Tuning.Rooms), Is.Empty);
                Assert.That(RoomValidator.Validate(scaledRoom, Bootstrap.Tuning.Rooms), Is.Empty);

                int rawRings, rawNiches, rawPanels, rawHalos, rawTriangles;
                using (var rawWorld = new DunhuangWorld(Bootstrap, rawRoom, Player, rawLayout))
                {
                    rawRings = rawWorld.GroundRingCount;
                    rawNiches = rawWorld.WallNicheCount;
                    rawPanels = rawWorld.WallRegisterPanelCount;
                    rawHalos = rawWorld.WallHaloCount;
                    rawTriangles = rawWorld.DecorTriangleCount;
                    Assert.That(rawWorld.MidfieldClustersUsed, Is.Zero, "未放大的原始布局没有中场簇");
                    Assert.That(rawWorld.MidfieldDecorCount, Is.Zero);
                }

                using var scaledWorld = new DunhuangWorld(Bootstrap, scaledRoom, Player, scaledLayout);
                Assert.That(scaledWorld.GroundRingCount, Is.EqualTo(rawRings * 25), "地面莲座环应按面积 ×25 生成");
                Assert.That(scaledWorld.GroundRingCount, Is.EqualTo(RoomScaleDensity.AreaCount(2, Factor)));
                Assert.That(scaledWorld.WallNicheCount, Is.GreaterThan(rawNiches), "壁龛应按墙面宽度随放大增加");
                Assert.That(scaledWorld.WallNicheCount, Is.GreaterThanOrEqualTo(rawNiches * 2), "长墙不应仍只留一座龛");
                Assert.That(scaledWorld.WallRegisterPanelCount, Is.GreaterThan(rawPanels));
                Assert.That(scaledWorld.WallHaloCount, Is.GreaterThan(rawHalos));
                Assert.That(scaledWorld.DecorTriangleCount, Is.GreaterThan(rawTriangles * 4), "放大后壁画总布景密度应随面积/周长显著增长");
                Assert.That(scaledWorld.MidfieldClustersUsed, Is.EqualTo(scaledLayout.MidfieldClusters.Count), "应复用全部战斗房中场簇");
                Assert.That(scaledWorld.MidfieldClustersUsed, Is.GreaterThan(0), "战斗房放大后应有中场簇布景");
                Assert.That(scaledWorld.MidfieldDecorCount, Is.EqualTo(scaledWorld.MidfieldClustersUsed * 2));
                Debug.Log($"[Shards][Dunhuang][Scale] scenery rings={rawRings}->{scaledWorld.GroundRingCount} " +
                          $"niches={rawNiches}->{scaledWorld.WallNicheCount} panels={rawPanels}->{scaledWorld.WallRegisterPanelCount} " +
                          $"halos={rawHalos}->{scaledWorld.WallHaloCount} triangles={rawTriangles}->{scaledWorld.DecorTriangleCount} " +
                          $"clusters={scaledWorld.MidfieldClustersUsed} decor={scaledWorld.MidfieldDecorCount}");

                // 敦煌地面用的是按世界米取样的水彩噪声（三向投影世界坐标，无 UV 拉伸），放大后颗粒尺度不变粗。
                var ground = scaledRoom.Root.Find(RoomBuilder.GroundName);
                var renderer = ground != null ? ground.GetComponent<MeshRenderer>() : null;
                Assert.That(renderer, Is.Not.Null, "应找到地面渲染器");
                Assert.That(renderer.sharedMaterial.shader.name, Is.EqualTo("Shards/Watercolor"));
                Assert.That(renderer.sharedMaterial.GetFloat("_WashScale"), Is.EqualTo(5f).Within(0.001f),
                    "地面噪声周期按世界米计，不随房间放大而拉粗");
            }
            finally
            {
                rawRoom.Dispose();
                scaledRoom.Dispose();
            }

            yield return null;
        }
    }
}
