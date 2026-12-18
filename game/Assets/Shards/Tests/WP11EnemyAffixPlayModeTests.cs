using System.Collections;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Core.Difficulty;
using Shards.Core.Randomness;
using Shards.Game.Enemies;
using Shards.Game.Enemies.Warnings;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// WP-11 通用敌人补位与词缀的 PlayMode 定向用例:盾卫、投弹手、支援者、飞行者与
    /// 迅捷、吸血、元素、召援逐项对照;以及六档出现与命中。全部在测试场地(EnemyTestBase)完成。
    /// </summary>
    public sealed class WP11EnemyAffixPlayModeTests : EnemyTestBase
    {
        private static readonly string[] NewEnemies =
        {
            "enemy.shield_guard", "enemy.bomber", "enemy.supporter", "enemy.flyer",
        };

        private static readonly ViewModeId[] SixModes =
        {
            ViewModeId.FirstPerson, ViewModeId.OverTheShoulder, ViewModeId.TopDown3D,
            ViewModeId.SideScroll25D, ViewModeId.SideScroll2D, ViewModeId.TopDown2D,
        };

        private EncounterEnemy EliteWith(string enemyId, string affix)
        {
            var data = Combat.Content;
            var plan = EncounterBuilder.Build(data.Difficulty, RoomFunction.Elite, 45f, new Rng(123UL),
                new[] { data.Enemies.Get(enemyId) }, new[] { data.Affixes.Get(affix) });
            return plan.Waves.SelectMany(wave => wave.Enemies).First(entry => entry.IsElite && entry.Affixes.Contains(affix));
        }

        [UnityTest]
        public IEnumerator ShieldGuard_BlocksFront_BackIsWeakPoint_AndWarningAtLeastMinimum()
        {
            SpawnPlayerWithFixedCamera(0f, Vector3.zero);
            yield return WaitUntilGrounded();
            DisablePlayerCrits();
            MakePlayerInvincible();
            var guard = Enemies.Spawn("enemy.shield_guard", Vector3.forward * 4f);
            var health = guard.Unit.Health;

            var front = Strike(Player.Unit, guard.Unit, 10f);
            Assert.That(front.HealthLost, Is.Zero, "正面攻击被盾挡下");
            Assert.That(guard.Unit.Health, Is.EqualTo(health).Within(0.001f));

            // 绕到背后:攻击方向与敌人朝向一致,来自正后方(角度 180°)。
            var back = Combat.ResolveHit(new HitRequest
            {
                Attacker = Player.Unit, Target = guard.Unit, Kind = AttackKind.Melee, BaseDamage = 10f,
                AttackId = Combat.Context.NextAttackId(), CanCrit = false,
            }, guard.Center, guard.Actor.Facing);
            Assert.That(back.HealthLost, Is.GreaterThan(0f), "背后攻击正常造成伤害");
            Assert.That(back.IsWeakPoint, Is.True, "背后是盾卫的弱点");
            Assert.That(back.HealthLost, Is.GreaterThan(front.HealthLost));

            yield return WaitGameSeconds(1.1f);
            Assert.That(guard.State, Is.EqualTo(EnemyState.Windup));
            Assert.That(guard.CurrentWarning.Duration, Is.GreaterThanOrEqualTo(0.4f));
        }

        [UnityTest]
        public IEnumerator Bomber_LobWarningLandsAtPlayerGround_AndWalkingAwayAvoidsIt()
        {
            yield return SpawnPlayerInView(ViewModeId.TopDown2D, Vector3.zero);
            var health = Player.Unit.Health;
            var standingAt = Planar(Player.Position);
            var bomber = Enemies.Spawn("enemy.bomber", Vector3.forward * 5f);

            for (var i = 0; i < 900 && bomber.State != EnemyState.Windup; i++) yield return null;
            Assert.That(bomber.State, Is.EqualTo(EnemyState.Windup));
            Assert.That(bomber.CurrentAttack.Id, Is.EqualTo("lob"), "距离 5 米时选落点抛射");
            var warning = bomber.CurrentWarning;
            Assert.That(warning.Shape, Is.EqualTo(EnemyWarningShape.Circle));
            Assert.That(warning.Duration, Is.GreaterThanOrEqualTo(0.4f));
            Assert.That(Vector3.Distance(Planar(warning.Position), standingAt), Is.LessThan(0.05f), "预警落在起手时玩家的地面点");

            Player.Teleport(Vector3.right * 7f);
            yield return WaitGameSeconds(1.3f);
            Assert.That(Player.Unit.Health, Is.EqualTo(health), "走开后不被落点爆炸命中");
        }

        [UnityTest]
        public IEnumerator Supporter_HealsNearbyAllies_OnInterval()
        {
            SpawnPlayerWithFixedCamera(0f, Vector3.zero);
            yield return WaitUntilGrounded();
            MakePlayerInvincible();
            var supporter = Enemies.Spawn("enemy.supporter", Vector3.forward * 6f);
            var ally = Enemies.Spawn("enemy.supporter", Vector3.forward * 6f + Vector3.right * 1.5f);
            ally.Unit.SetHealth(ally.Unit.MaxHealth * 0.5f);
            var before = ally.Unit.Health;
            yield return WaitGameSeconds(3.2f);
            Assert.That(ally.Unit.Health, Is.GreaterThan(before), "支援者治疗了身边的同伴");
            Assert.That(ally.Unit.Health, Is.EqualTo(Mathf.Min(ally.Unit.MaxHealth, before + ally.Unit.MaxHealth * 0.15f)).Within(0.01f));
            Assert.That(supporter.Unit.Health, Is.EqualTo(supporter.Unit.MaxHealth).Within(0.001f), "支援者不治疗自己以外无伤");
        }

        [UnityTest]
        public IEnumerator Flyer_IsFlying_NoNavMeshAgent_AndStillKillable()
        {
            SpawnPlayerWithFixedCamera(0f, Vector3.zero);
            yield return WaitUntilGrounded();
            DisablePlayerCrits();
            var flyer = Enemies.Spawn("enemy.flyer", Vector3.forward * 5f);
            Assert.That(flyer.Def.Movement.Flying, Is.True);
            Assert.That(flyer.Navigator.UsesNavMesh, Is.False, "飞行者不依赖导航网格,可越过地面障碍");
            var before = flyer.Unit.Health;
            var hit = Strike(Player.Unit, flyer.Unit, 5f);
            Assert.That(hit.HealthLost, Is.GreaterThan(0f));
            Assert.That(flyer.Unit.Health, Is.LessThan(before));
        }

        [UnityTest]
        public IEnumerator SwiftAffix_SpeedAndGapScale_ButWarningNeverBelowMinimum()
        {
            SpawnPlayerWithFixedCamera(0f, Vector3.zero);
            yield return WaitUntilGrounded();
            MakePlayerInvincible();
            var swift = Enemies.Spawn(EliteWith("enemy.chaser", "affix.swift"), Vector3.forward * 6f);
            Assert.That(swift.Affixes, Is.EquivalentTo(new[] { "affix.swift" }));
            Assert.That(swift.SwiftSpeedScale, Is.GreaterThan(1f));
            Assert.That(swift.SwiftGapScale, Is.LessThan(1f));
            Assert.That(swift.Navigator.SpeedScale, Is.EqualTo(swift.SwiftSpeedScale).Within(0.001f));
            for (var i = 0; i < 900 && swift.State != EnemyState.Windup; i++) yield return null;
            Assert.That(swift.State, Is.EqualTo(EnemyState.Windup));
            Assert.That(swift.CurrentWarning.Duration, Is.GreaterThanOrEqualTo(0.4f), "加速后预警仍不少于 0.4 秒");
        }

        [UnityTest]
        public IEnumerator LeechAffix_HealsOnDamageDealt()
        {
            SpawnPlayerWithFixedCamera(0f, Vector3.zero);
            yield return WaitUntilGrounded();
            DisablePlayerCrits();
            var elite = Enemies.Spawn(EliteWith("enemy.chaser", "affix.leech"), Vector3.forward * 5f);
            elite.Unit.SetHealth(elite.Unit.MaxHealth * 0.3f);
            var before = elite.Unit.Health;
            var hit = Strike(elite.Unit, Player.Unit, 10f);
            Assert.That(hit.HealthLost, Is.GreaterThan(0f));
            Assert.That(elite.Unit.Health, Is.EqualTo(before + hit.HealthLost * 0.25f).Within(0.01f));
        }

        [UnityTest]
        public IEnumerator ElementalAffix_AppliesBurnToPlayer()
        {
            SpawnPlayerWithFixedCamera(0f, Vector3.zero);
            yield return WaitUntilGrounded();
            DisablePlayerCrits();
            var elite = Enemies.Spawn(EliteWith("enemy.chaser", "affix.elemental"), Vector3.forward * 5f);
            Assert.That(Player.Unit.Statuses.Has("status.burn"), Is.False);
            Strike(elite.Unit, Player.Unit, 8f);
            Assert.That(Player.Unit.Statuses.Has("status.burn"), Is.True, "元素攻击附带燃烧");
            Assert.That(Player.Unit.Statuses.GetStacks("status.burn"), Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator SummonAffix_LowHealthCallsReinforcements_ThroughPendingQueue()
        {
            SpawnPlayerWithFixedCamera(0f, Vector3.zero);
            yield return WaitUntilGrounded();
            DisablePlayerCrits();
            MakePlayerInvincible();
            var elite = Enemies.Spawn(EliteWith("enemy.chaser", "affix.summon"), Vector3.forward * 5f);
            Assert.That(elite.HasSummonAffix, Is.True);
            Assert.That(Enemies.PendingEffects, Is.Zero);
            Strike(Player.Unit, elite.Unit, elite.Unit.MaxHealth * 0.6f);
            yield return null;
            Assert.That(elite.SummonCalled, Is.True);
            Assert.That(Enemies.PendingEffects, Is.GreaterThan(0), "未落地的增援占着待生效队列,不提前清房");
            yield return WaitGameSeconds(Enemies.Config.ReinforcementWarning + 0.3f);
            Assert.That(Enemies.AliveCount, Is.GreaterThanOrEqualTo(1 + 2));
        }

        [UnityTest]
        public IEnumerator NewEnemies_AppearAndCanBeHit_InAllSixViewModes()
        {
            SpawnPlayer(Views);
            yield return null;
            foreach (var mode in SixModes)
            {
                Player.Teleport(Arena.PlayerSpawn);
                Views.Enter(mode, ArenaContext());
                yield return WaitUntilGrounded();
                yield return WaitFrames(CameraSettleFrames);
                foreach (var id in NewEnemies)
                {
                    var enemy = Enemies.Spawn(id, Player.Position + Vector3.forward * 4f);
                    var before = enemy.Unit.Health;
                    var hit = id == "enemy.shield_guard"
                        ? Combat.ResolveHit(new HitRequest
                        {
                            Attacker = Player.Unit, Target = enemy.Unit, Kind = AttackKind.Melee, BaseDamage = 5f,
                            AttackId = Combat.Context.NextAttackId(), CanCrit = false,
                        }, enemy.Center, enemy.Actor.Facing)
                        : Strike(Player.Unit, enemy.Unit, 5f);
                    Assert.That(hit.HealthLost, Is.GreaterThan(0f), id + " / " + mode);
                    Assert.That(enemy.Unit.Health, Is.LessThan(before), id + " / " + mode);
                    enemy.Despawn();
                }
            }
        }
    }
}
