using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Core.Randomness;
using Shards.Core.Run;
using Shards.Core.Stats;
using Shards.Game.Combat;
using Shards.Game.Enemies;
using Shards.Game.Rendering.Readability;
using Shards.Game.Rooms;
using UnityEngine;
using UnityEngine.TestTools;
using Function = Shards.Core.Difficulty.RoomFunction;

namespace Shards.Tests
{
    /// <summary>正式门计划、布局、导航、生成和命中管线;只手动推进受缩放的波次时钟。</summary>
    public sealed class EncounterWavesTests : SimulatedInputTestBase
    {
        private EnemyCombatDirector Director => Bootstrap.Enemies;
        private CombatWorld Combat => Bootstrap.Combat;
        private Room _room;
        private EncounterWaves _waves;
        private ReadabilityGroundMark[] Marks => _room.Root.GetComponentsInChildren<ReadabilityGroundMark>();
        private EnemyActor[] Living => Director.Enemies.Where(e => e && !e.IsDead).ToArray();

        protected override IEnumerator OnSceneReady()
        {
            Combat.AttachPlayer(new GameObject("Wave test player"), "player", 100f, Vector3.up);
            yield break;
        }

        [TearDown]
        public void ReleaseRoom()
        {
            _waves?.Dispose();
            Director.Clear();
            _room?.Dispose();
        }

        // 不改敌人池或手工构造编组。按固定顺序找满足场景前提的门,不假定首房必定多波。
        private RoomPlan Enter(Func<RoomPlan, bool> matches, int startBelow = 1)
        {
            for (ulong seed = 1; seed <= 128; seed++)
            {
                var random = new RunRandom(seed);
                var current = RunPlanner.PlanStart(Combat.Content, random, 1, 0, 100f);
                while (current.Function != Function.Boss)
                {
                    var doors = RunPlanner.PlanDoors(Combat.Content, random, Combat.Build,
                        new DoorContext { Current = current, PlayerPower = 100f });
                    var plan = doors.FirstOrDefault(d => d.HasEnemies && matches(d));
                    if (plan == null)
                    {
                        current = doors[0];
                        continue;
                    }

                    Debug.Log($"[Shards] Wave fixture seed={seed} plan={plan}");
                    _room = Bootstrap.Layouts.Resolve(plan).Build(new RoomBuildContext { Config = Bootstrap.Tuning.Rooms });
                    Combat.Player.transform.position = _room.PlayerSpawn;
                    Director.BindRoom(_room);
                    _waves = new EncounterWaves(Bootstrap, _room, plan, startBelow);
                    return plan;
                }
            }

            throw new AssertionException("正式计划中找不到满足本用例前提的门。");
        }

        private void Defeat(EnemyActor actor)
        {
            Combat.ResolveHit(new HitRequest
            {
                Attacker = Combat.Player.Unit, Target = actor.Unit, BaseDamage = actor.Unit.MaxHealth * 3f,
                Kind = AttackKind.Melee, AttackId = Combat.Context.NextAttackId(),
            }, actor.Center, -actor.Actor.Facing);
            Assert.That(actor.IsDead, Is.True);
        }

        private static bool TwoWaves(RoomPlan plan) => plan.Encounter.Waves.Count >= 2 && plan.Encounter.EliteCount == 0
            && plan.Encounter.Waves[0].Enemies.Count >= 2;

        // 运行期难度被面积 ×25 口径调到 4–5 波后，正式计划里不再自然出现两波编组；
        // 这里用两份单人的两波编组单独覆盖“波间空档不是清房”的原场景（核心编组构造器为 internal，用反射按公开属性组）。
        [UnityTest]
        public IEnumerator TwoWaveEncounter_EmptyGapStillNotVictory()
        {
            var template = (LayoutRoomTemplate)Bootstrap.RoomTemplates.Templates.First(t => t.Function == RoomFunction.Combat);
            _room = template.Build(new RoomBuildContext { Config = Bootstrap.Tuning.Rooms });
            Combat.Player.transform.position = _room.PlayerSpawn;
            Director.BindRoom(_room);
            var enemyCtor = typeof(Shards.Core.Difficulty.EncounterEnemy)
                .GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic).Single(c => c.GetParameters().Length == 6);
            var waveCtor = typeof(Shards.Core.Difficulty.EncounterWave)
                .GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic).Single(c => c.GetParameters().Length == 1);
            var encounterCtor = typeof(Shards.Core.Difficulty.EncounterPlan)
                .GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic).Single(c => c.GetParameters().Length == 7);
            Shards.Core.Difficulty.EncounterEnemy Enemy(string id) =>
                (Shards.Core.Difficulty.EncounterEnemy)enemyCtor.Invoke(new object[] { id, false, new string[0], 1f, 1f, -1 });
            Shards.Core.Difficulty.EncounterWave Wave(string id) =>
                (Shards.Core.Difficulty.EncounterWave)waveCtor.Invoke(new object[]
                {
                    new List<Shards.Core.Difficulty.EncounterEnemy> { Enemy(id) },
                });
            var encounter = (Shards.Core.Difficulty.EncounterPlan)encounterCtor.Invoke(new object[]
            {
                Function.Combat, 10f, 10f, 10f, 1f, 1f,
                new List<Shards.Core.Difficulty.EncounterWave> { Wave("enemy.chaser"), Wave("enemy.chaser") },
            });
            var coreView = template.ViewMode switch
            {
                Shards.Game.Views.ViewModeId.OverTheShoulder => Shards.Core.Difficulty.ViewMode.OverShoulder,
                Shards.Game.Views.ViewModeId.FirstPerson => Shards.Core.Difficulty.ViewMode.FirstPerson,
                _ => Shards.Core.Difficulty.ViewMode.TopDown2D,
            };
            var planCtor = typeof(RoomPlan).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic)
                .Single(c => c.GetParameters().Length == 13);
            var plan = (RoomPlan)planCtor.Invoke(new object[]
            {
                1, 1, 1, 0, Function.Combat, new RoomCategory(template.Layout.World, coreView), template.Id,
                RewardCategory.None, HardRewardBonus.None, 100f, 100f, encounter, 7UL,
            });
            _waves = new EncounterWaves(Bootstrap, _room, plan);
            _waves.Tick(FrameSeconds);
            _waves.Tick(1f);
            Assert.That(_waves.WaveIndex, Is.EqualTo(0));
            Assert.That(Living.Length, Is.EqualTo(1));
            Defeat(Living[0]);
            _waves.Tick(FrameSeconds);
            Assert.That(_waves.Complete, Is.False, "第一波清空后的波间空档不是清房。");
            Assert.That(_waves.WaveIndex, Is.EqualTo(1), "空档后开始预告第二波。");
            _waves.Tick(1f);
            Assert.That(Living.Length, Is.EqualTo(1));
            Defeat(Living[0]);
            _waves.Tick(FrameSeconds);
            Assert.That(_waves.Complete, Is.True, "第二波也清空后才算清房。");
            Assert.That(Director.Enemies.Count, Is.EqualTo(2));
            yield return null;
        }

        [UnityTest]
        public IEnumerator PlannedPacks_PreviewThenSpawnOnce_EmptyGapIsNotVictory()
        {
            var plan = Enter(p => TwoWaves(p) && p.Encounter.Waves.Any(w => w.Enemies.Any(e => e.PackId >= 0)));
            Assert.That(plan.Encounter.Waves.Count, Is.InRange(4, 5), "面积 ×25 后每房应按 24–32 只分 4–5 波编组。");
            Assert.That(plan.Encounter.EnemyCount, Is.InRange(24, 32));
            _waves.Tick(0f);
            Assert.That(Marks, Is.Empty);
            Assert.That(_waves.Complete, Is.False);
            for (var w = 0; w < plan.Encounter.Waves.Count; w++)
            {
                var expected = plan.Encounter.Waves[w].Enemies;
                _waves.Tick(FrameSeconds);
                var marks = Marks;
                Assert.That(_waves.WaveIndex, Is.EqualTo(w));
                Assert.That(marks, Has.Length.EqualTo(expected.Count));
                Assert.That(marks.All(m => m.GetComponent<MeshRenderer>().enabled && m.GetComponent<MeshFilter>().sharedMesh), Is.True);
                var positions = marks.Select(m => m.transform.position - Vector3.up * ReadabilityKit.GroundLift).ToArray();
                _waves.Tick(0.2f);
                var progress = marks[0].Progress;
                Assert.That(progress, Is.GreaterThan(0f).And.LessThan(1f));
                yield return null;
                _waves.Tick(0f);
                Assert.That(marks[0].Progress, Is.EqualTo(progress));
                Assert.That(Director.AliveCount, Is.Zero);
                Assert.That(_waves.Complete, Is.False, "波间无活敌不等于清房");

                _waves.Tick(1f);
                Assert.That(Marks, Is.Empty);
                var actual = Living;
                Assert.That(actual, Has.Length.EqualTo(expected.Count));
                Assert.That(Combat.Build.Mods.CanEdit, Is.False);
                for (var i = 0; i < actual.Length; i++)
                {
                    AssertMember(actual[i], expected[i]);
                    Assert.That(Vector3.Distance(positions[i], actual[i].Position), Is.LessThan(0.05f));
                    Assert.That(_room.IsReachable(_room.PlayerSpawn, actual[i].Position), Is.True);
                    Assert.That(actual[i].DistanceToPlayer, Is.GreaterThanOrEqualTo(Bootstrap.Tuning.Rooms.Rules.EnemySpawnMinDistanceFromPlayer));
                    for (var j = 0; j < i; j++)
                        Assert.That(Vector3.Distance(positions[i], positions[j]), Is.GreaterThanOrEqualTo(1.2f));
                }

                foreach (var pack in actual.Where(e => e.PackId >= 0).GroupBy(e => e.PackId))
                    Assert.That(_room.EnemySpawns.Any(s => pack.All(e => Vector3.Distance(s.Position, e.Position) < 2f)), Is.True);
                _waves.Tick(2f);
                Assert.That(Marks, Is.Empty, "默认整波清空前不预告下一波");
                foreach (var enemy in actual) Defeat(enemy);
                Assert.That(Combat.Build.EnemiesAlive, Is.False);
                Assert.That(_waves.Complete, Is.False, "死亡通知不直接结算");
            }

            _waves.Tick(FrameSeconds);
            Assert.That(_waves.Complete, Is.True);
            _waves.Tick(10f);
            Assert.That(Director.Enemies.Count, Is.EqualTo(plan.Encounter.EnemyCount));
        }

        private void AssertMember(EnemyActor actor, Shards.Core.Difficulty.EncounterEnemy entry)
        {
            var stats = entry.Resolve(Combat.Content);
            Assert.That(actor.Def.Id, Is.EqualTo(entry.EnemyId));
            Assert.That(actor.PackId, Is.EqualTo(entry.PackId));
            Assert.That(actor.IsElite, Is.EqualTo(entry.IsElite));
            Assert.That(actor.Affixes, Is.EqualTo(entry.Affixes));
            Assert.That(actor.Unit.MaxHealth, Is.EqualTo(stats.MaxHealth).Within(0.001f));
            Assert.That(actor.Unit.Stats.GetBase(StatIds.DamageDealt), Is.EqualTo(stats.DamageMultiplier).Within(0.001f));
        }

        [UnityTest]
        public IEnumerator Overlap_LastMemberOfPreviousWaveStillCounts()
        {
            var plan = Enter(TwoWaves, startBelow: 2);
            _waves.Tick(FrameSeconds);
            _waves.Tick(1f);
            var survivor = Living.First();
            foreach (var enemy in Living.Skip(1)) Defeat(enemy);
            _waves.Tick(FrameSeconds);
            Assert.That(Marks, Has.Length.EqualTo(plan.Encounter.Waves[1].Enemies.Count));
            _waves.Tick(1f);
            Assert.That(Director.AliveCount, Is.EqualTo(1 + plan.Encounter.Waves[1].Enemies.Count));
            foreach (var enemy in Living.Where(e => e != survivor)) Defeat(enemy);
            _waves.Tick(1f);
            Assert.That(_waves.Complete, Is.False);
            Assert.That(Combat.Build.EnemiesAlive, Is.True);
            // 看门狗反复重放仍失败时移除,不是一次新的击杀。
            for (var i = 0; i < 4; i++)
            {
                survivor.transform.position = _room.PlayerSpawn + Vector3.down * 100f;
                survivor.Tick(FrameSeconds);
            }
            Assert.That(survivor.WasRemoved, Is.True);
            // 放大后房间有 4–5 波；补完后续各波，确认最后以全灭收尾。
            _waves.Tick(FrameSeconds);
            for (var guard = 0; guard < 10 && !_waves.Complete; guard++)
            {
                _waves.Tick(1f);
                foreach (var enemy in Living) Defeat(enemy);
                _waves.Tick(FrameSeconds);
            }
            Assert.That(_waves.Complete, Is.True);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Split_LastDeathWaitsForBothChildren()
        {
            var plan = Enter(p => p.Encounter.AffixCount == 1 && p.Encounter.Waves.Last().Enemies.Any(e => e.Affixes.Contains("affix.split")));
            foreach (var wave in plan.Encounter.Waves)
            {
                _waves.Tick(FrameSeconds);
                _waves.Tick(1f);
                var actual = Living;
                Assert.That(actual, Has.Length.EqualTo(wave.Enemies.Count));
                for (var i = 0; i < actual.Length; i++) AssertMember(actual[i], wave.Enemies[i]);
                foreach (var enemy in actual) Defeat(enemy);
            }

            Assert.That(Director.AliveCount, Is.Zero);
            Assert.That(Director.PendingEffects, Is.EqualTo(2));
            _waves.Tick(2f);
            Assert.That(_waves.Complete, Is.False);
            for (var i = 0; i < 120 && Director.PendingEffects > 0; i++) ((ICombatTickable)Director).CombatTick(FrameSeconds);
            Assert.That(Director.PendingEffects, Is.Zero);
            Assert.That(Director.AliveCount, Is.EqualTo(2));
            _waves.Tick(FrameSeconds);
            Assert.That(_waves.Complete, Is.False);
            foreach (var child in Living) Defeat(child);
            _waves.Tick(FrameSeconds);
            Assert.That(_waves.Complete, Is.True);
            yield return null;
        }

        [UnityTest]
        public IEnumerator UnexpectedDestruction_IsNotADefeat()
        {
            Enter(p => p.Function == Function.Boss);
            _waves.Tick(FrameSeconds);
            _waves.Tick(1f);
            UnityEngine.Object.Destroy(Living.Single().gameObject);
            yield return null;
            Assert.That(Director.AliveCount, Is.Zero);
            Assert.Throws<InvalidOperationException>(() => _waves.Tick(FrameSeconds));
            Assert.That(_waves.Complete, Is.False);
        }

        [UnityTest]
        public IEnumerator Boss_BlockedAfterPreviewMustWarnAgain_ExternalClearNeverWins()
        {
            var plan = Enter(p => p.Function == Function.Boss);
            var bossPoint = _room.EnemySpawns.Single(s => s.HasTag(RoomSpawnTags.Boss)).Position;
            _waves.Tick(FrameSeconds);
            Assert.That(Marks.Single().transform.position, Is.EqualTo(bossPoint + Vector3.up * ReadabilityKit.GroundLift));
            Combat.Player.transform.position = bossPoint;
            _waves.Tick(1f);
            Assert.That(Director.AliveCount, Is.Zero);
            Assert.That(_waves.Complete, Is.False);
            Combat.Player.transform.position = _room.PlayerSpawn;
            _waves.Tick(1f);
            Assert.That(Marks, Has.Length.EqualTo(1));
            Assert.That(Director.AliveCount, Is.Zero);
            _waves.Tick(1f);
            AssertMember(Living.Single(), plan.Encounter.Waves.Single().Enemies.Single());
            Director.Clear();
            _waves.Tick(5f);
            Assert.That(_waves.Complete, Is.False);
            Assert.That(Combat.Build.EnemiesAlive, Is.False);
            Assert.That(Director.Enemies, Is.Empty);
            yield return null;
        }
    }
}
