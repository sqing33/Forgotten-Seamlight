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
using Shards.Game.Rendering;
using Shards.Game.Rendering.Style;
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
    /// 田园世界（world.pastoral）在核心层房间长宽 ×5（面积 ×25）下的本世界定向验证：
    /// 全部模板（共享池 + 样局池）的构建/数据校验/导航校验/进入视角/出口可达，
    /// 战斗房与首领房的清房、非战斗房（起始/休整/商店/首领）不得被加掩体簇，
    /// 布景按面积与周长增长、地面水彩洗色尺度保持世界空间不变（放大后不变粗）。
    /// </summary>
    public sealed class PastoralScaleTests : GameplayTestBase
    {
        private const float Factor = 5f;
        private readonly List<Room> _rooms = new List<Room>();

        [TearDown]
        public void DisposeRooms()
        {
            foreach (var room in _rooms)
            {
                if (room != null) room.Dispose();
            }
            _rooms.Clear();
        }

        private List<LayoutRoomTemplate> AllPastoralTemplates()
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var list = new List<LayoutRoomTemplate>();
            void Add(IRoomTemplate template)
            {
                if (template is LayoutRoomTemplate layout && layout.World == "world.pastoral" && seen.Add(template.Id))
                {
                    list.Add(layout);
                }
            }

            foreach (var template in Bootstrap.RoomTemplates.Templates) Add(template);
            var crossing = LayoutRoomTemplateSource.LoadOrThrow(
                new DirectoryContentSource(Path.Combine(Application.streamingAssetsPath, "Crossing")), Bootstrap.Tuning.Rooms);
            foreach (var template in crossing.Templates) Add(template);
            return list.OrderBy(template => template.Id, StringComparer.Ordinal).ToList();
        }

        private HashSet<string> ExpectedPastoralIds()
        {
            var expected = new HashSet<string>(StringComparer.Ordinal);
            foreach (var directory in new[] { "Data", "Crossing" })
            {
                var issues = new List<ContentIssue>();
                var ids = LayoutRoomTemplateSource.ReadIndex(
                    new DirectoryContentSource(Path.Combine(Application.streamingAssetsPath, directory)), issues);
                Assert.That(issues, Is.Empty, directory + " 房间索引应可读:\n" + RoomTestSupport.Describe(issues));
                foreach (var id in ids.Where(id => id.StartsWith("pastoral.", StringComparison.Ordinal)))
                {
                    expected.Add(id);
                }
            }

            return expected;
        }

        private RoomLayout LoadRawTemplate(string templateId)
        {
            foreach (var directory in new[] { "Data", "Crossing", "Clay", "Dunhuang", "StainedGlass" })
            {
                var source = new DirectoryContentSource(Path.Combine(Application.streamingAssetsPath, directory));
                var file = RoomLayoutFiles.FileOf(templateId);
                if (!source.Exists(file)) continue;
                var issues = new List<ContentIssue>();
                var layout = RoomLayoutReader.Read(templateId, source.ReadText(file), issues);
                Assert.That(issues, Is.Empty, templateId + " 原始布局应可读:\n" + RoomTestSupport.Describe(issues));
                return layout;
            }

            return null;
        }

        private Material ResolveStyle(string slot) => Bootstrap.Rendering.Style.GetMaterial(slot switch
        {
            RoomStyleSlots.Ground => StyleSlot.Ground,
            RoomStyleSlots.Wall => StyleSlot.Wall,
            RoomStyleSlots.Cover => StyleSlot.Wood,
            RoomStyleSlots.Platform => StyleSlot.Platform,
            _ => StyleSlot.Prop,
        });

        [UnityTest, Timeout(300000)]
        public IEnumerator AllPastoralTemplates_AtFactorFive_BuildValidateEnter_AndRespectCoverGate()
        {
            var templates = AllPastoralTemplates();
            var expected = ExpectedPastoralIds();
            Assert.That(templates.Select(template => template.Id).ToHashSet(), Is.EquivalentTo(expected),
                "田园模板清单应覆盖共享池与样局池的全部 world.pastoral 模板。");
            Assert.That(templates.Count, Is.EqualTo(expected.Count), "田园模板数应从实际索引推导，不写死。");
            Assert.That(templates.Any(template => template.Function == RoomFunction.Combat), Is.True, "应有战斗房。");
            Assert.That(templates.Any(template => template.Function == RoomFunction.Start), Is.True, "应有起始房。");
            Assert.That(templates.Any(template => template.Function == RoomFunction.Rest), Is.True, "应有休整房。");
            Assert.That(templates.Any(template => template.Function == RoomFunction.Boss), Is.True, "应有稻草人首领房。");

            var originX = 200f;
            foreach (var template in templates)
            {
                var id = template.Id;
                var layout = template.Layout;
                var raw = LoadRawTemplate(id);
                Assert.That(raw, Is.Not.Null, id + " 应有原始布局。");
                Assert.That(layout.ScaleFactor, Is.EqualTo(Factor), id + " 应被核心层放大到 ×5。");
                Assert.That(layout.Arena.Size, Is.EqualTo(raw.Arena.Size * Factor), id + " 场地长宽应 ×5。");
                Assert.That(layout.Arena.WallHeight, Is.EqualTo(raw.Arena.WallHeight), id + " 墙高不变。");
                Assert.That(layout.PlayerSpawn.Position,
                    Is.EqualTo(new Vector3(raw.PlayerSpawn.Position.x * Factor, raw.PlayerSpawn.Position.y, raw.PlayerSpawn.Position.z * Factor)),
                    id + " 出生点水平坐标 ×5。");
                Assert.That(layout.Doors.Count, Is.EqualTo(raw.Doors.Count), id + " 门位数量不变。");
                Assert.That(layout.Doors.Select(door => door.Position), Is.EqualTo(raw.Doors.Select(door => door.Position * Factor)),
                    id + " 门位水平坐标 ×5。");
                Assert.That(layout.RewardSpot,
                    Is.EqualTo(new Vector3(raw.RewardSpot.x * Factor, raw.RewardSpot.y, raw.RewardSpot.z * Factor)), id + " 奖励点水平坐标 ×5。");
                Assert.That(layout.Props.WindFlags.Count, Is.EqualTo(raw.Props.WindFlags.Count), id + " 风旗数量不变。");
                for (var i = 0; i < raw.Props.GrassPatches.Count; i++)
                {
                    Assert.That(layout.Props.GrassPatches[i].Radius,
                        Is.EqualTo(raw.Props.GrassPatches[i].Radius * Factor).Within(0.001f), id + $" grassPatches[{i}] 半径 ×5。");
                }

                for (var i = 0; i < raw.Ramps.Count; i++)
                {
                    var rawSlope = Mathf.Atan2(raw.Ramps[i].Rise, raw.Ramps[i].Size.y) * Mathf.Rad2Deg;
                    Assert.That(layout.Ramps[i].SlopeDegrees, Is.EqualTo(rawSlope).Within(0.5f), id + $" ramps[{i}] 坡度应补偿回放大前。");
                    Assert.That(layout.Ramps[i].Size.x, Is.EqualTo(raw.Ramps[i].Size.x * Factor).Within(0.001f), id + $" ramps[{i}] 宽度 ×5。");
                    Assert.That(layout.Ramps[i].Size.y, Is.EqualTo(raw.Ramps[i].Size.y).Within(0.001f), id + $" ramps[{i}] 跑长不放大。");
                }

                if (layout.Function == RoomFunction.Combat)
                {
                    Assert.That(layout.Cover.Count, Is.GreaterThan(raw.Cover.Count), id + " 战斗房应按面积补掩体。");
                    Assert.That(layout.MidfieldClusters.Count, Is.GreaterThan(0), id + " 战斗房应有按面积生成的中场掩体簇。");
                    Assert.That(layout.EnemySpawns.Count, Is.InRange(raw.EnemySpawns.Count, raw.EnemySpawns.Count + 8),
                        id + " 战斗房最多补 8 个中场落点。");
                }
                else
                {
                    Assert.That(layout.Cover.Count, Is.EqualTo(raw.Cover.Count), id + " 非战斗房不按面积加掩体（只随房间缩放原掩体）。");
                    Assert.That(layout.MidfieldClusters.Count, Is.Zero, id + " 非战斗房不加中场掩体簇。");
                    Assert.That(layout.EnemySpawns.Count, Is.EqualTo(raw.EnemySpawns.Count), id + " 非战斗房保持原出现点数量。");
                }

                var layoutIssues = new List<ContentIssue>();
                RoomLayoutValidator.Validate(layout, Bootstrap.Tuning.Rooms, layoutIssues);
                Assert.That(layoutIssues, Is.Empty, id + " ×5 数据校验不应拒绝:\n" + RoomTestSupport.Describe(layoutIssues));

                var room = template.Build(new RoomBuildContext
                {
                    Config = Bootstrap.Tuning.Rooms,
                    Origin = Vector3.right * originX,
                    Style = ResolveStyle,
                });
                _rooms.Add(room);
                originX += 500f;
                Assert.That(room.ScaleFactor, Is.EqualTo(Factor), id);
                Assert.That(room.Bounds.size.x, Is.EqualTo(raw.Arena.Size.x * Factor).Within(0.05f), id + " 建成房间宽 ×5。");
                Assert.That(room.Bounds.size.z, Is.EqualTo(raw.Arena.Size.y * Factor).Within(0.05f), id + " 建成房间长 ×5。");
                Assert.That(room.EnemySpawns.Count, Is.EqualTo(layout.EnemySpawns.Count), id + " 房间落点数与缩放布局一致。");
                var navIssues = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
                Assert.That(navIssues, Is.Empty, id + " ×5 导航校验不应拒绝:\n" + RoomTestSupport.Describe(navIssues));
                foreach (var exit in room.Exits)
                {
                    Assert.That(room.IsReachable(room.PlayerSpawn, exit.StandPosition), Is.True, id + " 换房出口应可达。");
                }
                Assert.That(room.IsReachable(room.PlayerSpawn, room.RewardSpot), Is.True, id + " 奖励点应可达。");

                Bootstrap.Enemies.Clear();
                SpawnPlayer(Views, room.PlayerSpawn, room.PlayerSpawnYaw);
                Views.Enter(room.ViewMode, room.CreateViewContext(Player));
                yield return WaitUntilGrounded();
                Assert.That(Views.Current.Id, Is.EqualTo(room.ViewMode), id + " 应能进入本房视角。");
                Assert.That(room.Bounds.Contains(new Vector3(Player.Position.x, room.Bounds.center.y, Player.Position.z)), Is.True,
                    id + " 玩家应站在房间范围内。");
                Views.Exit();
                if (Player != null && Player.gameObject != null) UnityEngine.Object.Destroy(Player.gameObject);
                yield return null;

                Debug.Log($"[Shards][Pastoral][Scale] template={id} world={layout.World} view={layout.ViewMode} function={layout.Function} " +
                          $"bounds={room.Bounds.size.x:0}x{room.Bounds.size.z:0} cover={raw.Cover.Count}->{layout.Cover.Count} " +
                          $"clusters={layout.MidfieldClusters.Count} spawns={raw.EnemySpawns.Count}->{layout.EnemySpawns.Count} " +
                          $"doors={room.Doors.Count} total_ms={room.Stats.TotalMilliseconds:0.0} geometry_ms={room.Stats.GeometryMilliseconds:0.0} " +
                          $"navmesh_ms={room.Stats.NavMeshMilliseconds:0.0} issues=0");
                room.Dispose();
                _rooms.Remove(room);
                yield return null;
            }
        }

        private static int SeedOf(string text)
        {
            unchecked
            {
                var hash = 2166136261;
                foreach (var c in text ?? string.Empty) hash = (hash ^ c) * 16777619;
                return (int)hash;
            }
        }

        private static CoreViewMode ToCore(ViewModeId mode) => mode switch
        {
            ViewModeId.OverTheShoulder => CoreViewMode.OverShoulder,
            ViewModeId.FirstPerson => CoreViewMode.FirstPerson,
            _ => CoreViewMode.TopDown2D,
        };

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

        private static EncounterPlan BuildEncounter(LayoutRoomTemplate template, RoomFunc function, ContentDatabase content, out CoreViewMode coreView)
        {
            var layout = template.Layout;
            coreView = ToCore(layout.ViewMode);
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
        public IEnumerator CombatAndBossTemplates_AtFactorFive_ClearEncounters()
        {
            var content = Bootstrap.Combat.Content;
            var templates = AllPastoralTemplates();
            var clearedCombat = 0;
            var clearedBoss = 0;
            foreach (var template in templates.Where(t => t.Function == RoomFunction.Combat).OrderBy(t => t.Id, StringComparer.Ordinal))
            {
                var layout = template.Layout;
                var room = template.Build(new RoomBuildContext { Config = Bootstrap.Tuning.Rooms, Origin = Vector3.right * 100f });
                _rooms.Add(room);
                Assert.That(room.ScaleFactor, Is.EqualTo(Factor), template.Id);
                var pool = EnemyPool.For(content, layout.World, ToCore(layout.ViewMode));
                Assert.That(pool, Is.Not.Empty, template.Id + " 应有可编组的田园敌人。");
                var encounter = BuildEncounter(template, RoomFunc.Combat, content, out _);
                Assert.That(encounter.EnemyCount, Is.InRange(24, 32), template.Id + " 放大后每房应为 24–32 只。");
                Assert.That(encounter.Waves.Count, Is.InRange(4, 5), template.Id + " 放大后应分 4–5 波。");
                var plan = ConstructPlan(template, RoomFunc.Combat, encounter, (ulong)SeedOf(template.Id));
                Bootstrap.Enemies.Clear();
                SpawnPlayer(Views, room.PlayerSpawn, room.PlayerSpawnYaw);
                Views.Enter(room.ViewMode, room.CreateViewContext(Player));
                if (room.ViewMode != ViewModeId.TopDown2D) Views.SetLook(room.PlayerSpawnYaw, 12f);
                Bootstrap.Enemies.BindRoom(room);
                yield return null;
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

                    Assert.That(waves.Complete, Is.True, template.Id + " 清完编组后应清房。");
                    Assert.That(spawned, Is.EqualTo(encounter.EnemyCount), template.Id + " 实际生成数应与编组一致。");
                    Assert.That(killed, Is.EqualTo(encounter.EnemyCount), template.Id + " 实际击杀数应与编组一致。");
                    clearedCombat++;
                    Debug.Log($"[Shards][Pastoral][Clear] template={template.Id} world={layout.World} view={layout.ViewMode} " +
                              $"bounds={room.Bounds.size.x:0}x{room.Bounds.size.z:0} enemies={encounter.EnemyCount} waves={encounter.Waves.Count} " +
                              $"spawned={spawned} killed={killed} complete={waves.Complete}");
                }
                finally
                {
                    waves.Dispose();
                    Bootstrap.Enemies.Clear();
                    Views.Exit();
                    if (Player != null && Player.gameObject != null) UnityEngine.Object.Destroy(Player.gameObject);
                }

                room.Dispose();
                _rooms.Remove(room);
                yield return null;
            }

            foreach (var template in templates.Where(t => t.Function == RoomFunction.Boss).OrderBy(t => t.Id, StringComparer.Ordinal))
            {
                var layout = template.Layout;
                var raw = LoadRawTemplate(template.Id);
                var room = template.Build(new RoomBuildContext { Config = Bootstrap.Tuning.Rooms, Origin = Vector3.right * 1000f });
                _rooms.Add(room);
                Assert.That(room.ScaleFactor, Is.EqualTo(Factor), template.Id);
                Assert.That(layout.Cover.Count, Is.EqualTo(raw.Cover.Count), template.Id + " 首领房不应按面积补掩体。");
                Assert.That(layout.MidfieldClusters.Count, Is.Zero, template.Id + " 首领房不应生成中场掩体簇。");
                Assert.That(layout.EnemySpawns.Count, Is.EqualTo(raw.EnemySpawns.Count), template.Id + " 首领房出现点数量不变。");
                var navIssues = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
                Assert.That(navIssues, Is.Empty, template.Id + " 首领房 ×5 导航校验不应拒绝:\n" + RoomTestSupport.Describe(navIssues));
                Assert.That(room.EnemySpawns.Any(s => s.HasTag(RoomSpawnTags.Boss)), Is.True, template.Id + " 应有首领出现点。");
                var encounter = BuildEncounter(template, RoomFunc.Boss, content, out _);
                Assert.That(encounter.EnemyCount, Is.EqualTo(1), template.Id + " 首领房编组只有首领自己。");
                var bossId = encounter.Waves[0].Enemies[0].EnemyId;
                Assert.That(content.Enemies.Get(bossId).IsBoss, Is.True, template.Id + " 编组应是首领敌人。");
                var plan = ConstructPlan(template, RoomFunc.Boss, encounter, (ulong)SeedOf(template.Id));
                Bootstrap.Enemies.Clear();
                SpawnPlayer(Views, room.PlayerSpawn, room.PlayerSpawnYaw);
                Views.Enter(room.ViewMode, room.CreateViewContext(Player));
                if (room.ViewMode != ViewModeId.TopDown2D) Views.SetLook(room.PlayerSpawnYaw, 12f);
                Bootstrap.Enemies.BindRoom(room);
                yield return null;
                var waves = new EncounterWaves(Bootstrap, room, plan);
                try
                {
                    for (var step = 0; step < 4; step++) waves.Tick(2f);
                    var boss = Bootstrap.Enemies.Enemies.FirstOrDefault(e => e && e.IsBoss && !e.IsDead);
                    Assert.That(boss, Is.Not.Null, template.Id + " 首领应经真实波次生成。");
                    Assert.That(boss.Def.Id, Is.EqualTo(bossId), template.Id);
                    Assert.That(boss.Navigator.UsesNavMesh, Is.True, template.Id + " 放大的首领房首领应站在导航网格上。");
                    for (var round = 0; round < 10 && !waves.Complete; round++)
                    {
                        boss = Bootstrap.Enemies.Enemies.FirstOrDefault(e => e && e.IsBoss && !e.IsDead);
                        if (boss != null)
                        {
                            boss.Unit.HurtProtectionDuration = 0f;
                            Hit(boss.Unit, boss.Unit.MaxHealth * 2f + 500f);
                            yield return WaitGameSeconds(1.15f);
                        }

                        waves.Tick(1f);
                        yield return null;
                    }

                    Assert.That(waves.Complete, Is.True, template.Id + " 击败首领后应清房。");
                    Assert.That(Bootstrap.Enemies.AliveCount, Is.Zero, template.Id);
                    clearedBoss++;
                    Debug.Log($"[Shards][Pastoral][Clear] template={template.Id} world={layout.World} view={layout.ViewMode} " +
                              $"bounds={room.Bounds.size.x:0}x{room.Bounds.size.z:0} boss={bossId} cover={layout.Cover.Count} " +
                              $"spawns={layout.EnemySpawns.Count} cleared={waves.Complete}");
                }
                finally
                {
                    waves.Dispose();
                    Bootstrap.Enemies.Clear();
                    Views.Exit();
                    if (Player != null && Player.gameObject != null) UnityEngine.Object.Destroy(Player.gameObject);
                }

                room.Dispose();
                _rooms.Remove(room);
                yield return null;
            }

            Assert.That(clearedCombat, Is.EqualTo(templates.Count(template => template.Function == RoomFunction.Combat)),
                "应实跑清空全部田园战斗房模板。");
            Assert.That(clearedBoss, Is.EqualTo(templates.Count(template => template.Function == RoomFunction.Boss)),
                "应实跑击败全部田园首领房模板。");
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator Scenery_GrowsByAreaAndPerimeter_AndGroundWashStaysWorldSpace()
        {
            // 放大前后对比：果园（越肩）、树篱（俯视）、井边（休整）三种代表房。
            foreach (var id in new[] { "pastoral.ots.combat.orchard", "pastoral.td2d.combat.hedges", "pastoral.ots.rest.well" })
            {
                var template = Bootstrap.RoomTemplates.Find(id) as LayoutRoomTemplate;
                Assert.That(template, Is.Not.Null, id);
                var rawRoom = RoomBuilder.Build(RoomTestSupport.LoadLayout(id), new RoomBuildContext
                {
                    Config = Bootstrap.Tuning.Rooms,
                    Origin = Vector3.right * 200f,
                    Style = ResolveStyle,
                });
                _rooms.Add(rawRoom);
                var scaledRoom = template.Build(new RoomBuildContext
                {
                    Config = Bootstrap.Tuning.Rooms,
                    Origin = Vector3.right * 900f,
                    Style = ResolveStyle,
                });
                _rooms.Add(scaledRoom);
                using var rawWind = new PastoralWind(Bootstrap, rawRoom, 7UL);
                using var scaledWind = new PastoralWind(Bootstrap, scaledRoom, 7UL);
                yield return null;

                var rawLayer = rawRoom.Root.Find(RoomBuilder.SceneryName);
                var scaledLayer = scaledRoom.Root.Find(RoomBuilder.SceneryName);
                Assert.That(rawLayer, Is.Not.Null, id);
                Assert.That(scaledLayer, Is.Not.Null, id);
                var rawVerts = rawLayer.GetComponent<MeshFilter>().sharedMesh.vertexCount;
                var scaledVerts = scaledLayer.GetComponent<MeshFilter>().sharedMesh.vertexCount;
                Assert.That(rawVerts, Is.Positive, id + " 放大前也应有房间布景。");
                Assert.That(scaledVerts, Is.GreaterThan(rawVerts * 4),
                    id + $" 布景应按面积/周长增长:×1 {rawVerts} 顶点,×5 仅 {scaledVerts} 顶点。");

                int GrassVertices(Room room)
                {
                    var root = room.PropRoot.Find("Pastoral Wind");
                    Assert.That(root, Is.Not.Null, room.TemplateId + " 应有田园风场布景。");
                    var total = 0;
                    foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
                    {
                        if (filter.name == "Wind Grass") total += filter.sharedMesh.vertexCount;
                    }
                    return total;
                }

                var rawGrass = GrassVertices(rawRoom);
                var scaledGrass = GrassVertices(scaledRoom);
                Assert.That(rawGrass, Is.Positive, id);
                Assert.That(scaledGrass, Is.GreaterThan(rawGrass * 10),
                    id + $" 草丛按半径面积增长:×1 {rawGrass} 顶点,×5 {scaledGrass} 顶点。");
                Assert.That(scaledRoom.WindFlags.Count, Is.EqualTo(rawRoom.WindFlags.Count), id + " 风旗数量不随比例改变。");

                var rawKit = rawLayer.Find("Room Kit");
                var scaledKit = scaledLayer.Find("Room Kit");
                Assert.That(rawKit, Is.Not.Null, id);
                Assert.That(scaledKit, Is.Not.Null, id);
                Assert.That(scaledKit.Cast<Transform>().Count(), Is.GreaterThan(rawKit.Cast<Transform>().Count()), id + " 套件布景件数应增长。");
                var rawDaisies = rawKit.GetComponentsInChildren<MeshFilter>().Count(filter => filter.name == "Daisies");
                var scaledDaisies = scaledKit.GetComponentsInChildren<MeshFilter>().Count(filter => filter.name == "Daisies");
                Assert.That(scaledDaisies, Is.GreaterThanOrEqualTo(rawDaisies), id + " 花点不应减少。");
                if (template.Layout.Function == RoomFunction.Combat)
                {
                    Assert.That(scaledDaisies, Is.GreaterThan(rawDaisies), id + " 战斗房按面积生成的花点/中场簇装饰应随比例增加。");
                    Assert.That(template.Layout.MidfieldClusters.Count, Is.GreaterThan(0), id);
                    Assert.That(scaledDaisies, Is.GreaterThanOrEqualTo(template.Layout.MidfieldClusters.Count), id + " 每个中场簇旁应落花点。");
                }

                var rawGroundNode = rawRoom.Root.Find(RoomBuilder.GroundName);
                var scaledGroundNode = scaledRoom.Root.Find(RoomBuilder.GroundName);
                Assert.That(rawGroundNode, Is.Not.Null, id);
                Assert.That(scaledGroundNode, Is.Not.Null, id);
                var rawGround = rawGroundNode.GetComponent<MeshRenderer>().sharedMaterial;
                var scaledGround = scaledGroundNode.GetComponent<MeshRenderer>().sharedMaterial;
                Assert.That(rawGround.shader.name, Is.EqualTo(ShardsShaders.WatercolorName), id + " 田园地面应使用水彩着色器。");
                Assert.That(scaledGround.shader.name, Is.EqualTo(ShardsShaders.WatercolorName), id);
                Assert.That(rawGround.GetFloat("_WashScale"), Is.EqualTo(12f).Within(0.001f), "田园地面洗色尺度为 12 米。");
                Assert.That(scaledGround.GetFloat("_WashScale"), Is.EqualTo(rawGround.GetFloat("_WashScale")).Within(0.001f),
                    id + " 地面水彩着色器按世界空间三向投影取样，放大前后洗色米数不变（贴图不明显变粗）。");
                Assert.That(scaledGround.GetFloat("_WashScale"), Is.LessThan(30f), id + " 洗色尺度按米写，不随比例放大。");

                Debug.Log($"[Shards][Pastoral][Scenery] template={id} scale={scaledRoom.ScaleFactor} bounds={scaledRoom.Bounds.size.x:0}x{scaledRoom.Bounds.size.z:0} " +
                          $"verts x1={rawVerts} x5={scaledVerts} grass x1={rawGrass} x5={scaledGrass} " +
                          $"kit x1={rawKit.Cast<Transform>().Count()} x5={scaledKit.Cast<Transform>().Count()} " +
                          $"daisies x1={rawDaisies} x5={scaledDaisies} clusters={template.Layout.MidfieldClusters.Count} " +
                          $"wash_scale x1={rawGround.GetFloat("_WashScale"):0.##} x5={scaledGround.GetFloat("_WashScale"):0.##}");

                rawWind.Dispose();
                scaledWind.Dispose();
                rawRoom.Dispose();
                scaledRoom.Dispose();
                _rooms.Remove(rawRoom);
                _rooms.Remove(scaledRoom);
                yield return null;
            }
        }
    }
}
