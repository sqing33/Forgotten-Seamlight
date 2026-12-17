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
    /// 面积 ×25 覆盖证据（PlayMode）：全部战斗房模板逐个走真实构建 → 进入视角 → 真实波次编组生成 → 清房 → 拆房换下一间；
    /// 四个首领房单独核对布局门控与首领生成/阶段/击杀；两世界实跑换房仍由 RoomScalePrototypeTests 负责。
    /// </summary>
    public sealed class RoomScaleCoverageTests : GameplayTestBase
    {
        private const float Factor = 5f;

        protected override IEnumerator OnSceneReady()
        {
            Bootstrap.MainCamera.aspect = 16f / 9f;
            GameInput.SetMode(InputMode.Gameplay);
            // 水墨世界的敌人在 Crossing 数据包里，主内容库启动时不合并，按其他水墨用例的做法注入后再编组。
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

        private List<LayoutRoomTemplate> AllTemplates()
        {
            var seen = new HashSet<string>();
            var list = new List<LayoutRoomTemplate>();
            void Add(IRoomTemplate template)
            {
                if (template is LayoutRoomTemplate layout && seen.Add(template.Id))
                {
                    list.Add(layout);
                }
            }

            foreach (var template in Bootstrap.RoomTemplates.Templates) Add(template);
            var streaming = Application.streamingAssetsPath;
            var crossing = LayoutRoomTemplateSource.LoadOrThrow(
                new DirectoryContentSource(Path.Combine(streaming, "Crossing")), Bootstrap.Tuning.Rooms);
            foreach (var template in crossing.Templates) Add(template);
            foreach (var template in ClayLayouts.Source.Templates) Add(template);
            foreach (var template in DunhuangLayouts.Source.Templates) Add(template);
            foreach (var template in StainedGlassLayouts.Source.Templates) Add(template);
            return list;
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

        [UnityTest, Timeout(600000)]
        public IEnumerator AllCombatTemplates_BuildEnterClearAndLeave()
        {
            var templates = AllTemplates().Where(t => t.Layout.Function == RoomFunction.Combat)
                .OrderBy(t => t.Id, StringComparer.Ordinal).ToList();
            // 期望值来自独立数据源，不与 AllTemplates() 同源：
            // 共享池按 room_templates.json 里带 combat 功能的登记数，再加上专属池中未出现在共享 PlanLayouts 绑定里的战斗布局（按 id 去重）。
            var expectedCombatTemplates = Bootstrap.Combat.Content.RoomTemplates.Items
                .Count(p => p.Functions.Contains(RoomFunc.Combat));
            var sharedLayoutIds = new HashSet<string>(PlanLayouts.Bindings().Values);
            var exclusiveCombatIds = new HashSet<string>(StringComparer.Ordinal);
            var crossing = LayoutRoomTemplateSource.LoadOrThrow(
                new DirectoryContentSource(Path.Combine(Application.streamingAssetsPath, "Crossing")), Bootstrap.Tuning.Rooms);
            foreach (var source in new IRoomTemplateSource[] { crossing, ClayLayouts.Source, DunhuangLayouts.Source, StainedGlassLayouts.Source })
            {
                foreach (var candidate in source.Templates)
                {
                    if (!sharedLayoutIds.Contains(candidate.Id)
                        && candidate is LayoutRoomTemplate exclusiveLayout
                        && exclusiveLayout.Layout.Function == RoomFunction.Combat)
                    {
                        exclusiveCombatIds.Add(candidate.Id);
                    }
                }
            }

            expectedCombatTemplates += exclusiveCombatIds.Count;
            Debug.Log($"[Shards][RoomScale][Lifecycle] combat_templates={templates.Count}");
            Assert.That(templates.Count, Is.EqualTo(expectedCombatTemplates), "应覆盖全部战斗房模板（共享池 + 各世界专属池，按 id 去重）。");
            var content = Bootstrap.Combat.Content;
            foreach (var template in templates)
            {
                var layout = template.Layout;
                Assert.That(layout.ScaleFactor, Is.EqualTo(Factor), template.Id);
                using var room = template.Build(new RoomBuildContext { Config = Bootstrap.Tuning.Rooms });
                Assert.That(room.ScaleFactor, Is.EqualTo(Factor), template.Id);
                var pool = EnemyPool.For(content, layout.World, ToCore(layout.ViewMode));
                Assert.That(pool, Is.Not.Empty, template.Id + " 在 " + layout.World + "/" + layout.ViewMode + " 没有可编组的敌人。");
                var encounter = BuildEncounter(template, RoomFunc.Combat, content, out _);
                Assert.That(encounter.EnemyCount, Is.InRange(24, 32), template.Id + " 放大后每房应为 24–32 只。");
                Assert.That(encounter.Waves.Count, Is.InRange(4, 5), template.Id + " 放大后应分 4–5 波。");
                var plan = ConstructPlan(template, RoomFunc.Combat, encounter, (ulong)SeedOf(template.Id));
                Player.Motor.Teleport(room.PlayerSpawn);
                Views.Enter(room.ViewMode, room.CreateViewContext(Player));
                if (room.ViewMode != ViewModeId.TopDown2D)
                {
                    Views.SetLook(room.PlayerSpawnYaw, 12f);
                }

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

                    Assert.That(waves.Complete, Is.True, template.Id + " 清完编组敌人后应结束。");
                    Assert.That(spawned, Is.EqualTo(encounter.EnemyCount), template.Id + " 实际生成敌人数应与定稿编组一致。");
                    Assert.That(killed, Is.EqualTo(encounter.EnemyCount), template.Id + " 实际击杀数应与编组一致。");
                    Debug.Log($"[Shards][RoomScale][Lifecycle] template={template.Id} world={layout.World} view={layout.ViewMode} " +
                              $"bounds={room.Bounds.size.x:0}x{room.Bounds.size.z:0} enemies={encounter.EnemyCount} waves={encounter.Waves.Count} " +
                              $"spawned={spawned} killed={killed} clear_ms={(Time.realtimeSinceStartup - started) * 1000f:0} complete={waves.Complete}");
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

        [UnityTest, Timeout(300000)]
        public IEnumerator AllBossTemplates_KeepLayoutAndDefeatBossAfterScaling()
        {
            var templates = AllTemplates().Where(t => t.Layout.Function == RoomFunction.Boss)
                .OrderBy(t => t.Id, StringComparer.Ordinal).ToList();
            Debug.Log($"[Shards][RoomScale][Boss] boss_templates={templates.Count}");
            Assert.That(templates.Count, Is.EqualTo(4), "应覆盖全部首领房模板。");
            var content = Bootstrap.Combat.Content;
            foreach (var template in templates)
            {
                var layout = template.Layout;
                Assert.That(layout.ScaleFactor, Is.EqualTo(Factor), template.Id);
                var raw = LoadRawLayout(template.Id);
                Assert.That(raw, Is.Not.Null, template.Id);
                // 非战斗房不按面积补掩体/出现点：首领房保持原模板掩体与出现点，只随房间放大。
                Assert.That(layout.Cover.Count, Is.EqualTo(raw.Cover.Count), template.Id + " 首领房不应按面积补掩体。");
                Assert.That(layout.EnemySpawns.Count, Is.EqualTo(raw.EnemySpawns.Count), template.Id + " 首领房出现点数量不变。");
                Assert.That(layout.MidfieldClusters.Count, Is.Zero, template.Id + " 首领房不应生成中场簇。");
                using var room = template.Build(new RoomBuildContext { Config = Bootstrap.Tuning.Rooms });
                var issues = RoomValidator.Validate(room, Bootstrap.Tuning.Rooms);
                Assert.That(issues, Is.Empty, template.Id + " 放大后的首领房应通过导航校验:\n" + RoomTestSupport.Describe(issues));
                Assert.That(room.EnemySpawns.Any(s => s.HasTag(RoomSpawnTags.Boss)), Is.True, template.Id + " 首领房应有 Boss 出现点。");
                var coreView = ToCore(layout.ViewMode);
                var bossDefs = EnemyPool.BossesFor(content, layout.World, coreView);
                if (bossDefs.Count == 0)
                {
                    // 黏土/敦煌的首领敌人定义不在本分支共享内容里（只在各自画风分支/世界数据中），
                    // 这里如实核动画大后的首领房布局、掩体门控、导航与 Boss 出现点；首领机制由有定义的世界实跑。
                    Debug.Log($"[Shards][RoomScale][Boss] template={template.Id} world={layout.World} view={layout.ViewMode} " +
                              $"bounds={room.Bounds.size.x:0}x{room.Bounds.size.z:0} cover={layout.Cover.Count} spawns={layout.EnemySpawns.Count} " +
                              $"boss_defs=0 layout_and_nav_ok=true");
                    Bootstrap.Enemies.Clear();
                    Views.Exit();
                    yield return null;
                    continue;
                }

                var encounter = BuildEncounter(template, RoomFunc.Boss, content, out _);
                Assert.That(encounter.EnemyCount, Is.EqualTo(1), template.Id + " 首领房编组只有首领自己。");
                var bossId = encounter.Waves[0].Enemies[0].EnemyId;
                Assert.That(content.Enemies.Get(bossId).IsBoss, Is.True, template.Id + " 编组应是首领敌人。");
                var plan = ConstructPlan(template, RoomFunc.Boss, encounter, (ulong)SeedOf(template.Id));
                Player.Motor.Teleport(room.PlayerSpawn);
                Views.Enter(room.ViewMode, room.CreateViewContext(Player));
                if (room.ViewMode != ViewModeId.TopDown2D)
                {
                    Views.SetLook(room.PlayerSpawnYaw, 12f);
                }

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
                    var phasesSeen = 1;
                    for (var round = 0; round < 10 && !waves.Complete; round++)
                    {
                        boss = Bootstrap.Enemies.Enemies.FirstOrDefault(e => e && e.IsBoss && !e.IsDead);
                        if (boss != null)
                        {
                            boss.Unit.HurtProtectionDuration = 0f;
                            Hit(boss.Unit, boss.Unit.MaxHealth * 2f + 500f);
                            if (boss != null && !boss.IsDead)
                            {
                                phasesSeen = Mathf.Max(phasesSeen, boss.PhaseIndex + 1);
                                yield return WaitGameSeconds(1.15f);
                            }
                            else if (boss != null)
                            {
                                phasesSeen = Mathf.Max(phasesSeen, boss.PhaseIndex + 1);
                            }
                        }

                        waves.Tick(1f);
                        yield return null;
                    }

                    Assert.That(waves.Complete, Is.True, template.Id + " 击败首领后应清房。");
                    Assert.That(Bootstrap.Enemies.AliveCount, Is.Zero, template.Id);
                    Debug.Log($"[Shards][RoomScale][Boss] template={template.Id} world={layout.World} view={layout.ViewMode} " +
                              $"bounds={room.Bounds.size.x:0}x{room.Bounds.size.z:0} boss={bossId} phases={phasesSeen} cover={layout.Cover.Count} spawns={layout.EnemySpawns.Count} cleared={waves.Complete}");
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

        private static RoomLayout LoadRawLayout(string id)
        {
            foreach (var directory in new[] { "Data", "Crossing", "Clay", "Dunhuang", "StainedGlass" })
            {
                var source = new DirectoryContentSource(Path.Combine(Application.streamingAssetsPath, directory));
                var file = RoomLayoutFiles.FileOf(id);
                if (!source.Exists(file)) continue;
                var issues = new List<ContentIssue>();
                var layout = RoomLayoutReader.Read(id, source.ReadText(file), issues);
                Assert.That(issues, Is.Empty, RoomTestSupport.Describe(issues));
                return layout;
            }

            return null;
        }
    }
}
