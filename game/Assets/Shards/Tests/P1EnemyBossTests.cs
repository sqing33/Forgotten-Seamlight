using System.Collections;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Core.Difficulty;
using Shards.Game.Combat;
using Shards.Game.Enemies;
using Shards.Game.Enemies.Warnings;
using Shards.Game.Views;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    public sealed class P1EnemyBossTests : EnemyTestBase
    {
        private EnemyActor SpawnBoss(float distance)
        {
            var data = Combat.Content;
            var plan = EncounterBuilder.BuildBoss(data.Difficulty, data.Enemies.Get("enemy.boss.scarecrow"), 1.2f);
            var entry = plan.Waves.Single().Enemies.Single();
            var boss = Enemies.Spawn(entry, Vector3.forward * distance);
            Assert.That(boss.IsBoss && boss.HealthBarVisible, Is.True);
            Assert.That(boss.PhaseIndex, Is.Zero);
            Assert.That(boss.Unit.MaxHealth, Is.EqualTo(entry.Resolve(data).MaxHealth));
            return boss;
        }

        [UnityTest]
        public IEnumerator FirstPhase_CloseSweepThenSlam_HasUnparryableMarkerAndCannotBeParried()
        {
            SpawnPlayerWithFixedCamera(0f, Vector3.zero);
            yield return WaitUntilGrounded();
            MakePlayerInvincible();
            var boss = SpawnBoss(3f);
            yield return WaitGameSeconds(1.1f);
            Assert.That(boss.CurrentAttack.Id, Is.EqualTo("sweep"));
            Assert.That(boss.CurrentWarning.Shape, Is.EqualTo(EnemyWarningShape.Sector));
            Assert.That(boss.CurrentWarning.HasUnparryableMarker, Is.False);
            for (var i = 0; i < 240 && boss.CurrentAttack?.Id != "slam"; i++) yield return null;
            Assert.That(boss.CurrentAttack?.Id, Is.EqualTo("slam"));
            var warning = boss.CurrentWarning;
            Assert.That(warning.Shape, Is.EqualTo(EnemyWarningShape.Circle));
            Assert.That(warning.HasUnparryableMarker, Is.True);
            Assert.That(warning.UnparryableMarker.activeInHierarchy, Is.True);
            Assert.That(warning.Parryable, Is.False);
            Player.Unit.Invincibility.Remove("test");
            Assert.That(Player.Unit.Guard.TryPress(), Is.True);
            Assert.That(Player.Unit.Guard.IsInParryWindow, Is.True);
            HitResult slam = null;
            Combat.HitResolved += hit => { if (hit.Target == Combat.Player) slam = hit.Result; };
            // 同帧跨过起手终点,在格挡刚按下的弹反窗口内结算这一击。
            ((ICombatTickable)Enemies).CombatTick(warning.Duration + 0.01f);
            Assert.That(slam, Is.Not.Null);
            Assert.That(slam.Hit.Parryable, Is.False);
            Assert.That(slam.Outcome, Is.EqualTo(HitOutcome.Damaged));
            Assert.That(slam.HealthLost, Is.GreaterThan(0f));
        }

        [UnityTest]
        public IEnumerator FirstPhase_AtDistance_FiresOneFanOfSevenSeeds()
        {
            SpawnPlayerWithFixedCamera(0f, Vector3.zero);
            yield return WaitUntilGrounded();
            var boss = SpawnBoss(12f);
            var shots = 0;
            var first = Vector3.zero;
            var last = Vector3.zero;
            Bootstrap.Projectiles.Spawned += shot =>
            {
                if (shot.Faction != Faction.Enemy) return;
                if (shots++ == 0) first = shot.Direction;
                last = shot.Direction;
            };
            yield return WaitGameSeconds(1.1f);
            Assert.That(boss.CurrentAttack?.Id, Is.EqualTo("seedBarrage"));
            Assert.That(boss.CurrentWarning.Parryable, Is.True);
            yield return WaitGameSeconds(1.1f);
            Assert.That(shots, Is.EqualTo(7));
            Assert.That(Vector3.Angle(Planar(first), Planar(last)), Is.EqualTo(40f).Within(0.1f));
        }

        [UnityTest]
        public IEnumerator HalfHealth_ProtectsBothThenLocksGustToWind_PreviewsSummonsAndRetiresThemOnDeath()
        {
            yield return SpawnPlayerInView(ViewModeId.OverTheShoulder, Vector3.zero);
            DisablePlayerCrits();
            var wind = Vector3.right;
            var gusts = 0;
            Enemies.WindDirection = () => wind;
            Enemies.GustRequested += () => gusts++;
            var boss = SpawnBoss(3f);
            yield return WaitGameSeconds(1.1f);
            var firstWarning = boss.CurrentWarning;
            Assert.That(firstWarning, Is.Not.Null);
            Strike(Player.Unit, boss.Unit, boss.Unit.MaxHealth * 0.5f);
            Assert.That(boss.IsTransitioning && firstWarning.IsFinished, Is.True);
            Assert.That(boss.PhaseIndex, Is.EqualTo(1));
            Assert.That(Enemies.Tokens.ActiveCount, Is.Zero);
            Assert.That(Player.Unit.Invincibility.Has(InvincibilitySources.PhaseChange), Is.True);
            Assert.That(boss.Unit.Invincibility.Has(InvincibilitySources.PhaseChange), Is.True);
            Assert.That(Strike(Player.Unit, boss.Unit, 20f).Outcome, Is.EqualTo(HitOutcome.PassedThrough));
            Assert.That(Strike(boss.Unit, Player.Unit, 20f).Outcome, Is.EqualTo(HitOutcome.PassedThrough));
            yield return WaitGameSeconds(1f);
            Assert.That(boss.transform.localScale.x, Is.GreaterThan(boss.Stats.SizeScale));
            Assert.That(Enemies.PendingEffects, Is.Zero);
            yield return WaitGameSeconds(1.15f);
            Assert.That(boss.IsTransitioning, Is.False);
            Assert.That(Player.Unit.Invincibility.Has(InvincibilitySources.PhaseChange), Is.False);
            Assert.That(boss.Unit.Invincibility.Has(InvincibilitySources.PhaseChange), Is.False);
            Assert.That(boss.CurrentAttack?.Id, Is.EqualTo("gust"));
            Assert.That(boss.CurrentWarning.Direction, Is.EqualTo(wind));
            Assert.That(boss.CurrentWarning.HasUnparryableMarker, Is.True);
            Assert.That(boss.CurrentWarning.Duration, Is.EqualTo(0.9f * 0.85f).Within(0.001f));
            Assert.That(Enemies.PendingEffects, Is.EqualTo(4));
            Assert.That(Enemies.AliveCount, Is.EqualTo(1));
            wind = Vector3.back;
            Assert.That(gusts, Is.Zero);
            yield return WaitGameSeconds(0.85f);
            Assert.That(gusts, Is.EqualTo(1));
            Assert.That(boss.Actor.Facing.x, Is.GreaterThan(0.99f));
            Assert.That(Player.Unit.Health, Is.EqualTo(Player.Unit.MaxHealth));
            var summons = Enemies.Enemies.Where(e => e.Summoner == boss).ToArray();
            Assert.That(summons.Length, Is.EqualTo(4));
            Assert.That(summons.All(e => e.Def.Id == "enemy.fluff" && !e.IsCommitted), Is.True);
            Assert.That(summons.Select(e => e.PackId).Distinct().Count(), Is.EqualTo(1));
            var kills = 0;
            Combat.ActorDied += _ => kills++;
            Strike(Player.Unit, boss.Unit, boss.Unit.MaxHealth);
            Assert.That(kills, Is.EqualTo(1));
            Assert.That(summons.All(e => e.WasRemoved && e.IsDead), Is.True);
            Assert.That(Enemies.AliveCount, Is.Zero);
            Assert.That(Enemies.PendingEffects, Is.Zero);
            Assert.That(Enemies.Tokens.ActiveCount, Is.Zero);
        }

        [UnityTest]
        public IEnumerator ClearDuringPhaseChange_ReleasesOnlyPhaseProtection()
        {
            SpawnPlayerWithFixedCamera(0f, Vector3.zero);
            yield return WaitUntilGrounded();
            DisablePlayerCrits();
            MakePlayerInvincible();
            var boss = SpawnBoss(4f);
            Strike(Player.Unit, boss.Unit, boss.Unit.MaxHealth * 0.6f);
            Assert.That(boss.IsTransitioning, Is.True);
            Enemies.Clear();
            Assert.That(Player.Unit.Invincibility.Has(InvincibilitySources.PhaseChange), Is.False);
            Assert.That(Player.Unit.Invincibility.Has("test"), Is.True);
            yield return WaitGameSeconds(2.8f);
            Assert.That(Enemies.AliveCount, Is.Zero);
            Assert.That(Enemies.PendingEffects, Is.Zero);
        }
    }
}
