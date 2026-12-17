using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Randomness;
using Shards.Core.Run;
using Shards.Game.Boot;
using Shards.Game.Combat;
using Shards.Game.Enemies;
using Shards.Game.Input;
using Shards.Game.Rendering.Readability;
using Shards.Game.Rooms;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;
using CoreViewMode = Shards.Core.Difficulty.ViewMode;
using RoomFunc = Shards.Core.Difficulty.RoomFunction;
using RoomFunction = Shards.Game.Rooms.RoomFunction;

namespace Shards.Tests
{
    /// <summary>
    /// 水墨世界在房间比例 ×5（面积 ×25）下的定向验证：
    /// 本世界 6 张模板与 Crossing 样局 9 张模板的构建 / 校验 / 进入 / 清房 / 非战斗房门控；
    /// 地面墨渍按面积、沿岸墨痕按周长生成且复用核心中场簇；宣纸地面贴图的世界空间尺度不随放大变粗。
    /// </summary>
    public sealed class InkScaleTests : GameplayTestBase
    {
        private const float Factor = 5f;
        private static readonly string[] InkIds =
        {
            "ink.ots.combat.bay", "ink.ots.combat.bridge", "ink.fp.combat.gallery",
            "ink.fp.combat.ferry", "ink.fp.boss.pool", "ink.ots.event.inkstall",
        };
        private static readonly string[] CrossingIds =
        {
            "pastoral.td2d.start.yard", "pastoral.td2d.rest.well", "pastoral.td2d.shop.market",
            "ink.ots.combat.bay", "ink.ots.combat.bridge", "ink.ots.event.inkstall",
            "ink.fp.combat.gallery", "ink.fp.combat.ferry", "ink.fp.boss.pool",
        };

        protected override IEnumerator OnSceneReady()
        {
            Bootstrap.MainCamera.aspect = 16f / 9f;
            GameInput.SetMode(InputMode.Gameplay);
            var crossing = GameContent.LoadCrossing(GameContent.DefaultDataDirectory).Database;
            foreach (var enemy in crossing.Enemies.Items)
            {
                if (!Bootstrap.Combat.Content.Enemies.Contains(enemy.Id))
                {
                    Bootstrap.Combat.Content.Enemies.Add(enemy);
                }
            }

            SpawnPlayer(Views, Vector3.zero, 0f);
            yield return null;
        }

        private static LayoutRoomTemplate Scaled(string id) => (LayoutRoomTemplate)CrossingLayouts.Resolve(id);

        private static RoomLayout Raw(string id)
        {
            var source = new DirectoryContentSource(Path.Combine(Application.streamingAssetsPath, "Crossing"));
            var issues = new List<ContentIssue>();
            var layout = RoomLayoutReader.Read(id, source.ReadText(RoomLayoutFiles.FileOf(id)), issues);
            Assert.That(issues, Is.Empty, id + ": " + RoomTestSupport.Describe(issues));
            return layout;
        }

        private Room Build(RoomLayout layout, float originX = 0f) =>
            RoomBuilder.Build(layout, new RoomBuildContext
            {
                Config = Bootstrap.Tuning.Rooms,
                Origin = Vector3.right * originX,
            });

        [UnityTest]
        public IEnumerator CrossingTemplates_X5_ValidateBuildEnter_AndNonCombatKeepsLayout()
        {
            // 先核对 9 张样局模板（水墨 6 + 田园 3）：×5 布局本身通过数据校验，构建后通过导航校验。
            foreach (var id in CrossingIds)
            {
                var raw = Raw(id);
                var template = Scaled(id);
                var layout = template.Layout;
                Assert.That(layout.ScaleFactor, Is.EqualTo(Factor), id);
                Assert.That(layout.Arena.Size, Is.EqualTo(raw.Arena.Size * Factor), id + " 场地应 ×5");
                Assert.That(layout.Arena.WallHeight, Is.EqualTo(raw.Arena.WallHeight), id + " 墙高不变");
                Assert.That(layout.PlayerSpawn.Position,
                    Is.EqualTo(new Vector3(raw.PlayerSpawn.Position.x * Factor, raw.PlayerSpawn.Position.y, raw.PlayerSpawn.Position.z * Factor)),
                    id + " 出生点水平按比例");
                Assert.That(layout.Doors.Select(d => d.Position), Is.EqualTo(raw.Doors.Select(d => d.Position * Factor)), id + " 门位按比例");
                var layoutIssues = new List<ContentIssue>();
                RoomLayoutValidator.Validate(layout, Bootstrap.Tuning.Rooms, layoutIssues);
                Assert.That(layoutIssues, Is.Empty, id + " ×5 布局校验:\n" + RoomTestSupport.Describe(layoutIssues));

                for (var i = 0; i < raw.Ramps.Count; i++)
                {
                    var rawSlope = Mathf.Atan2(raw.Ramps[i].Rise, raw.Ramps[i].Size.y) * Mathf.Rad2Deg;
                    Assert.That(layout.Ramps[i].SlopeDegrees, Is.EqualTo(rawSlope).Within(0.5f), id + $" ramps[{i}] 坡度应补偿回放大前");
                    Assert.That(layout.Ramps[i].Size.y, Is.EqualTo(raw.Ramps[i].Size.y).Within(0.001f), id + $" ramps[{i}] 跑长不变");
                    Assert.That(layout.Ramps[i].Size.x, Is.EqualTo(raw.Ramps[i].Size.x * Factor).Within(0.001f), id + $" ramps[{i}] 宽度 ×5");
                }

                if (layout.Function == RoomFunction.Combat)
                {
                    Assert.That(layout.Cover.Count, Is.GreaterThan(raw.Cover.Count), id + " 战斗房按面积补中场掩体");
                    Assert.That(layout.MidfieldClusters.Count, Is.GreaterThan(0), id + " 战斗房应有中场簇");
                    Assert.That(layout.EnemySpawns.Count, Is.InRange(raw.EnemySpawns.Count, raw.EnemySpawns.Count + 8),
                        id + " 战斗房最多补 8 个中场落点");
                }
                else
                {
                    // 首领 / 事件 / 起始 / 休整 / 商店：只随房间缩放原模板几何，不按面积加掩体或中场簇。
                    Assert.That(layout.Cover.Count, Is.EqualTo(raw.Cover.Count), id + " 非战斗房不得增加掩体");
                    Assert.That(layout.EnemySpawns.Count, Is.EqualTo(raw.EnemySpawns.Count), id + " 非战斗房不得增加出现点");
                    Assert.That(layout.MidfieldClusters.Count, Is.Zero, id + " 非战斗房不得生成中场掩体簇");
                }

                using var room = template.Build(new RoomBuildContext { Config = Bootstrap.Tuning.Rooms });
                Assert.That(room.ScaleFactor, Is.EqualTo(Factor), id);
                Assert.That(room.Bounds.size.x, Is.EqualTo(raw.Arena.Size.x * Factor).Within(0.1f), id);
                Assert.That(room.Bounds.size.z, Is.EqualTo(raw.Arena.Size.y * Factor).Within(0.1f), id);
                var issues = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
                Assert.That(issues, Is.Empty, id + " 放大后房间校验不应拒绝:\n" + RoomTestSupport.Describe(issues));

                Player.Motor.Teleport(room.PlayerSpawn);
                Player.transform.rotation = Quaternion.Euler(0f, room.PlayerSpawnYaw, 0f);
                Views.Enter(room.ViewMode, room.CreateViewContext(Player));
                if (room.ViewMode != ViewModeId.TopDown2D) Views.SetLook(room.PlayerSpawnYaw, 10f);
                yield return WaitUntilGrounded();
                Assert.That(Views.Current.Id, Is.EqualTo(room.ViewMode), id + " 应能进入对应视角");
                foreach (var spawn in room.EnemySpawns)
                {
                    Assert.That(room.IsReachable(room.PlayerSpawn, spawn.Position), Is.True, id + " 出现点不可达 " + spawn.Position);
                }

                foreach (var door in room.Doors)
                {
                    Assert.That(room.IsReachable(room.PlayerSpawn, door.StandPosition), Is.True, id + " 门不可达 " + door.Position);
                }

                // 水墨布景在本世界房间 ×5 下可构建、可释放，且不增加碰撞体。
                if (room.World == "world.ink")
                {
                    var colliders = room.Root.GetComponentsInChildren<Collider>();
                    using (new InkWorld(Bootstrap, room))
                    {
                        Assert.That(room.Root.GetComponentsInChildren<Collider>(), Is.EquivalentTo(colliders), id + " 水墨布景不应带碰撞体");
                    }
                }

                Debug.Log($"[Shards][InkScale][Room] template={id} world={room.World} view={room.ViewMode} function={room.Function} " +
                          $"bounds={room.Bounds.size.x:0}x{room.Bounds.size.z:0} cover={raw.Cover.Count}->{layout.Cover.Count} " +
                          $"spawns={raw.EnemySpawns.Count}->{layout.EnemySpawns.Count} clusters={layout.MidfieldClusters.Count} doors={room.Doors.Count} issues=0");
                Views.Exit();
                yield return null;
            }
        }

        private static CoreViewMode ToCore(ViewModeId mode) => mode switch
        {
            ViewModeId.OverTheShoulder => CoreViewMode.OverShoulder,
            ViewModeId.FirstPerson => CoreViewMode.FirstPerson,
            _ => CoreViewMode.TopDown2D,
        };

        private static int SeedOf(string text)
        {
            unchecked
            {
                var hash = 2166136261;
                foreach (var c in text ?? string.Empty) hash = (hash ^ c) * 16777619;
                return (int)hash;
            }
        }

        private static RoomPlan ConstructPlan(LayoutRoomTemplate template, RoomFunc function, EncounterPlan encounter, ulong seed)
        {
            var layout = template.Layout;
            var ctor = typeof(RoomPlan).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic)
                .Single(candidate => candidate.GetParameters().Length == 13);
            return (RoomPlan)ctor.Invoke(new object[]
            {
                1, 1, 1, 0, function, new RoomCategory(layout.World, ToCore(layout.ViewMode)), template.Id,
                RewardCategory.None, HardRewardBonus.None, 100f, 100f, encounter, seed,
            });
        }

        private static EncounterPlan BuildEncounter(LayoutRoomTemplate template, RoomFunc function, ContentDatabase content)
        {
            var layout = template.Layout;
            var coreView = ToCore(layout.ViewMode);
            var request = new EncounterRequest
            {
                PlayerPower = 100f,
                Position = function == RoomFunc.Boss ? RoomPosition.Boss(1) : RoomPosition.Combat(1, 1),
                Function = function,
                WorldId = layout.World,
                ViewMode = coreView,
            };
            if (function == RoomFunc.Boss)
            {
                var boss = EnemyPool.BossesFor(content, layout.World, coreView).FirstOrDefault();
                if (boss != null) request.BossId = boss.Id;
            }

            return EncounterPlanner.Plan(content, request, new Rng((ulong)SeedOf(template.Id)));
        }

        private HitResult Hit(CombatUnit target, float damage)
        {
            var actor = CombatWorld.ActorOf(target);
            var point = actor != null ? actor.Center : Vector3.zero;
            var direction = actor != null ? -actor.Facing : Vector3.forward;
            return Bootstrap.Combat.ResolveHit(new HitRequest
            {
                Attacker = Bootstrap.Combat.Player.Unit,
                Target = target,
                BaseDamage = damage,
                Kind = AttackKind.Melee,
                AttackId = Bootstrap.Combat.Context.NextAttackId(),
            }, point, direction);
        }

        private int KillAllLiving()
        {
            var killed = 0;
            foreach (var enemy in Bootstrap.Enemies.Enemies.Where(e => e && !e.IsDead).ToList())
            {
                enemy.Unit.HurtProtectionDuration = 0f;
                Hit(enemy.Unit, enemy.Unit.MaxHealth * 4f + 1000f);
                if (enemy.IsDead) killed++;
            }

            return killed;
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator InkCombatAndBossTemplates_X5_ClearWithRealEncounterWaves()
        {
            var content = Bootstrap.Combat.Content;
            var templates = InkIds.Where(id => Scaled(id).Layout.Function == RoomFunction.Combat || id == "ink.fp.boss.pool")
                .Select(Scaled).OrderBy(t => t.Id, StringComparer.Ordinal).ToList();
            Assert.That(templates.Count, Is.EqualTo(5), "水墨 4 张战斗房 + 1 张首领房");
            foreach (var template in templates)
            {
                var layout = template.Layout;
                Assert.That(layout.ScaleFactor, Is.EqualTo(Factor), template.Id);
                var function = layout.Function == RoomFunction.Boss ? RoomFunc.Boss : RoomFunc.Combat;
                using var room = template.Build(new RoomBuildContext { Config = Bootstrap.Tuning.Rooms });
                var issues = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
                Assert.That(issues, Is.Empty, template.Id + " 房间校验:\n" + RoomTestSupport.Describe(issues));
                var pool = EnemyPool.For(content, layout.World, ToCore(layout.ViewMode));
                Assert.That(pool, Is.Not.Empty, template.Id + " 没有可编组的敌人");
                var encounter = BuildEncounter(template, function, content);
                if (function == RoomFunc.Boss)
                {
                    Assert.That(encounter.EnemyCount, Is.EqualTo(1), template.Id + " 首领房编组只有首领");
                    Assert.That(encounter.Waves[0].Enemies[0].EnemyId, Is.EqualTo("enemy.boss.ink_tide"), template.Id);
                }
                else
                {
                    Assert.That(encounter.EnemyCount, Is.InRange(24, 32), template.Id + " ×5 战斗房应为 24–32 只");
                    Assert.That(encounter.Waves.Count, Is.InRange(4, 5), template.Id + " ×5 战斗房应为 4–5 波");
                }

                var plan = ConstructPlan(template, function, encounter, (ulong)SeedOf(template.Id));
                Player.Motor.Teleport(room.PlayerSpawn);
                Views.Enter(room.ViewMode, room.CreateViewContext(Player));
                if (room.ViewMode != ViewModeId.TopDown2D) Views.SetLook(room.PlayerSpawnYaw, 12f);
                Bootstrap.Enemies.BindRoom(room);
                yield return null;
                var started = Time.realtimeSinceStartup;
                var waves = new EncounterWaves(Bootstrap, room, plan);
                try
                {
                    var killed = 0;
                    var spawned = 0;
                    for (var step = 0; step < 80 && !waves.Complete; step++)
                    {
                        var before = Bootstrap.Enemies.Enemies.Count(e => e && !e.IsDead);
                        waves.Tick(2f);
                        var alive = Bootstrap.Enemies.Enemies.Count(e => e && !e.IsDead);
                        if (alive > before) spawned += alive - before;
                        killed += KillAllLiving();
                        yield return null;
                    }

                    Assert.That(waves.Complete, Is.True, template.Id + " 清完编组敌人后应清房");
                    Assert.That(spawned, Is.EqualTo(encounter.EnemyCount), template.Id + " 生成数应与编组一致");
                    Assert.That(killed, Is.EqualTo(encounter.EnemyCount), template.Id + " 击杀数应与编组一致");
                    Debug.Log($"[Shards][InkScale][Clear] template={template.Id} function={layout.Function} bounds={room.Bounds.size.x:0}x{room.Bounds.size.z:0} " +
                              $"enemies={encounter.EnemyCount} waves={encounter.Waves.Count} spawned={spawned} killed={killed} " +
                              $"clear_ms={(Time.realtimeSinceStartup - started) * 1000f:0} complete={waves.Complete}");
                }
                finally
                {
                    waves.Dispose();
                    Bootstrap.Enemies.Clear();
                    Views.Exit();
                }

                yield return null;
            }
        }

        private static float Horizontal(Vector3 a, Vector3 b)
        {
            var dx = a.x - b.x;
            var dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator InkScenery_AreaAndPerimeterDensity_AndGroundTextureKeepsWorldScale()
        {
            foreach (var id in InkIds)
            {
                var template = Scaled(id);
                var layout = template.Layout;
                var scale = layout.ScaleFactor;
                using (var rawRoom = Build(Raw(id)))
                using (var inkX1 = new InkWorld(Bootstrap, rawRoom))
                {
                    Assert.That(inkX1.WashCount, Is.EqualTo(InkSceneryRules.WashPatchCount(1f)), id + " ×1 地面墨渍基准数量");
                    Assert.That(inkX1.ShoreInkCount, Is.EqualTo(InkSceneryRules.ShoreInkCount(1f)), id + " ×1 沿岸墨痕基准数量");
                    Assert.That(inkX1.MidfieldWashCount, Is.Zero, id + " ×1 未放大房间没有核心中场簇");
                    var rawGround = rawRoom.Root.Find(RoomBuilder.GroundName).GetComponent<MeshRenderer>().sharedMaterial;
                    Assert.That(rawGround.shader.name, Does.Contain("Watercolor"), id + " ×1 地面应走水彩着色器");
                    Assert.That(rawGround.GetFloat("_WashScale"), Is.EqualTo(InkSceneryRules.GroundWashMeters).Within(0.001f), id);

                    using (var scaledRoom = Build(layout, 600f))
                    using (var inkX5 = new InkWorld(Bootstrap, scaledRoom))
                    {
                        var expectedWashes = RoomScaleDensity.AreaCount(InkSceneryRules.BaseWashPatches, Factor);
                        var expectedShore = RoomScaleDensity.PerimeterCount(InkSceneryRules.BaseShoreInk, Factor);
                        Assert.That(expectedWashes, Is.EqualTo(InkSceneryRules.BaseWashPatches * 25), "面积 ×25");
                        Assert.That(inkX5.WashCount, Is.EqualTo(expectedWashes), id + " ×5 地面墨渍应按面积生成且不被上限截断");
                        Assert.That(inkX5.ShoreInkCount, Is.EqualTo(expectedShore), id + " ×5 沿岸墨痕应按周长生成且不被上限截断");
                        Assert.That(inkX5.WashCount, Is.GreaterThan(inkX1.WashCount * 20), id);
                        Assert.That(inkX5.ShoreInkCount, Is.EqualTo(inkX1.ShoreInkCount * 5), id);

                        var layer = scaledRoom.PropRoot.Find("Ink Landscape");
                        var washNode = layer.Find("Ink Washes");
                        var shoreNode = layer.Find("Shore Ink");
                        Assert.That(washNode, Is.Not.Null, id + " ×5 应生成 Ink Washes");
                        Assert.That(shoreNode, Is.Not.Null, id + " ×5 应生成 Shore Ink");
                        var washMesh = washNode.GetComponent<MeshFilter>().sharedMesh;
                        var shoreMesh = shoreNode.GetComponent<MeshFilter>().sharedMesh;
                        Assert.That(washMesh.vertexCount, Is.GreaterThanOrEqualTo(inkX5.WashCount * 13), id);
                        Assert.That(shoreMesh.vertexCount, Is.GreaterThanOrEqualTo(inkX5.ShoreInkCount * 13), id);
                        foreach (var node in new[] { washNode, shoreNode })
                        {
                            var bounds = node.GetComponent<MeshRenderer>().bounds;
                            Assert.That(bounds.max.y, Is.LessThan(scaledRoom.FloorHeight + ReadabilityKit.GroundLift),
                                id + " " + node.name + " 应低于贴地预警净空");
                            var roomBounds = new Bounds(scaledRoom.Bounds.center, scaledRoom.Bounds.size);
                            roomBounds.Expand(2f);
                            Assert.That(roomBounds.Contains(bounds.center), Is.True, id + " " + node.name + " 应落在房间内");
                        }

                        var clusters = layout.MidfieldClusters;
                        if (layout.Function == RoomFunction.Combat)
                        {
                            Assert.That(clusters.Count, Is.GreaterThan(0), id + " 战斗房应有核心中场簇");
                            Assert.That(inkX5.MidfieldWashCount, Is.EqualTo(clusters.Count), id + " 每个核心中场簇都应落一处墨渍");
                            foreach (var cluster in clusters)
                            {
                                var point = scaledRoom.Origin + new Vector3(cluster.x, scaledRoom.FloorHeight, cluster.y);
                                Assert.That(inkX5.WashCenters.Any(center => Horizontal(center, point) <= 2.5f), Is.True,
                                    id + $" 中场簇 {cluster} 2.5 米内应有墨渍");
                            }
                        }
                        else
                        {
                            Assert.That(clusters.Count, Is.Zero, id + " 非战斗房不应有中场簇");
                            Assert.That(inkX5.MidfieldWashCount, Is.Zero, id);
                            Assert.That(inkX5.WashCount, Is.EqualTo(expectedWashes), id + " 非战斗房布景仍按面积铺满");
                        }

                        var nearestWash = inkX5.WashCenters.Min(center => Horizontal(center, scaledRoom.PlayerSpawn));
                        var withinForty = inkX5.WashCenters.Count(center => Horizontal(center, scaledRoom.PlayerSpawn) <= 40f);
                        Assert.That(nearestWash, Is.LessThanOrEqualTo(30f), id + $" 最近地面墨渍应在 30 米内，现在 {nearestWash:0.0} 米");
                        Assert.That(withinForty, Is.GreaterThanOrEqualTo(12), id + $" 出生点 40 米内应有成片墨渍，现在 {withinForty} 处");
                        var rawArea = rawRoom.Bounds.size.x * rawRoom.Bounds.size.z;
                        var scaledArea = scaledRoom.Bounds.size.x * scaledRoom.Bounds.size.z;
                        var rawDensity = inkX1.WashCount / rawArea;
                        var scaledDensity = inkX5.WashCount / scaledArea;
                        Assert.That(scaledDensity, Is.EqualTo(rawDensity).Within(rawDensity * 0.12f), id + " 放大后单位面积墨渍密度不应下降");

                        var scaledGround = scaledRoom.Root.Find(RoomBuilder.GroundName).GetComponent<MeshRenderer>().sharedMaterial;
                        Assert.That(scaledGround.shader.name, Is.EqualTo(rawGround.shader.name), id);
                        Assert.That(scaledGround.HasProperty("_WashScale"), Is.True, id);
                        Assert.That(scaledGround.GetFloat("_WashScale"), Is.EqualTo(rawGround.GetFloat("_WashScale")).Within(0.001f),
                            id + " 放大前后地面洗色尺度（米）一致：世界空间三向投影不随 UV 拉伸");
                        Assert.That(scaledGround.GetFloat("_WashScale"), Is.EqualTo(InkSceneryRules.GroundWashMeters).Within(0.001f),
                            id + " 地面洗色尺度固定为 9 米一周期，放大后不变粗");
                        Assert.That(scaledGround.GetFloat("_PaperGrain"), Is.EqualTo(rawGround.GetFloat("_PaperGrain")).Within(0.001f),
                            id + " 纸纹颗粒是屏幕空间常量，放大前后一致");
                        Assert.That(scaledRoom.Bounds.size.x / scaledGround.GetFloat("_WashScale"),
                            Is.EqualTo(rawRoom.Bounds.size.x * Factor / rawGround.GetFloat("_WashScale")).Within(0.01f),
                            id + " 地面每米纹理周期在放大后保持不变");

                        Debug.Log($"[Shards][InkScale][Scenery] template={id} function={layout.Function} scale={scale} " +
                                  $"washes x1={inkX1.WashCount} x5={inkX5.WashCount} shore x1={inkX1.ShoreInkCount} x5={inkX5.ShoreInkCount} " +
                                  $"clusters={clusters.Count} cluster_wash={inkX5.MidfieldWashCount} nearest={nearestWash:0.0}m within40={withinForty} " +
                                  $"wash_verts={washMesh.vertexCount} shore_verts={shoreMesh.vertexCount} ground_wash_meters={scaledGround.GetFloat("_WashScale"):0.##}");
                    }
                }

                yield return null;
            }
        }
    }
}
