using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Core.Enemies;
using Shards.Game.Combat;
using Shards.Game.Enemies;
using Shards.Game.Enemies.Warnings;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 任务 9.3:敌人基类——生命、韧性与硬直、受伤后显示生命条的事件、接在位移入口上的移动、
    /// 状态机骨架(出现后 1 秒保护与出招后间隙)、被击败的表现。
    /// 对应 enemies 规格"敌人行为的基本构成"的两个场景。
    /// </summary>
    public sealed class EnemyBehaviourTests : EnemyTestBase
    {
        private float Floor => Arena.FloorHeight;

        /// <summary>enemies"出现后不立即攻击":刚出现的敌人至少 1 秒后才发动第一次攻击。</summary>
        [UnityTest]
        public IEnumerator Enemy_JustSpawned_DoesNotAttackForOneSecond()
        {
            SpawnPlayerWithFixedCamera(0f, Vector3.up * Floor);
            yield return WaitUntilGrounded();
            MakePlayerInvincible();

            var spawnTime = Time.time;
            var enemy = Enemies.Spawn("enemy.chaser", new Vector3(0f, Floor, -3.6f));
            var begins = new List<float>();
            enemy.AttackBegan += (_, __) => begins.Add(Time.time);

            yield return WaitGameSeconds(4f);
            Assert.That(begins, Is.Not.Empty, "前提:距离足够近,追击者最终会出手。");
            Assert.That(begins[0] - spawnTime, Is.GreaterThanOrEqualTo(1f - FrameSeconds * 2f),
                $"出现后 1 秒内不发动攻击(第一次出手在 {begins[0] - spawnTime:F2} 秒)。");
        }

        /// <summary>enemies"出招后有间隙":一次攻击结束到下一次起手之间至少有数据里的间隙。</summary>
        [UnityTest]
        public IEnumerator Enemy_AfterCompletingAnAttack_LeavesAGapBeforeTheNext()
        {
            SpawnPlayerWithFixedCamera(0f, Vector3.up * Floor);
            yield return WaitUntilGrounded();
            MakePlayerInvincible();

            var enemy = Enemies.Spawn("enemy.chaser", new Vector3(0f, Floor, -4.2f));
            var begins = new List<float>();
            var ends = new List<float>();
            var gapEnds = new List<float>();
            var attacks = new List<EnemyAttackDef>();
            enemy.AttackBegan += (_, attack) =>
            {
                begins.Add(Time.time);
                attacks.Add(attack);
            };
            enemy.AttackFinished += (_, attack) =>
            {
                ends.Add(Time.time);
                gapEnds.Add(attack.Gap);
            };

            yield return WaitGameSeconds(7f);
            Assert.That(begins, Has.Count.GreaterThanOrEqualTo(2), "前提:追击者至少出手两次。");
            Assert.That(ends, Is.Not.Empty);
            Assert.That(attacks[0].Gap, Is.GreaterThan(0f), "数据里的出招间隙大于 0。");

            var observed = begins[1] - ends[0];
            Assert.That(observed, Is.GreaterThanOrEqualTo(attacks[0].Gap - FrameSeconds * 2f),
                $"出招后留有可被攻击的间隙(实测 {observed:F2} 秒,数据 {attacks[0].Gap:F2} 秒)。");
        }

        /// <summary>
        /// 任务 9.3 的其余部分:受伤后发出生命条事件并保持可见、生命比例跟着变;
        /// 被击败时发出事件、关掉碰撞体并倒下。用规则核心的命中结算,与玩家的攻击走同一条路径。
        /// </summary>
        [UnityTest]
        public IEnumerator Enemy_TakingDamage_ShowsTheHealthBar_AndFallsWhenDefeated()
        {
            SpawnPlayerWithFixedCamera(0f, Vector3.up * Floor);
            yield return WaitUntilGrounded();
            DisablePlayerCrits();
            MakePlayerInvincible();

            var enemy = Enemies.Spawn("enemy.chaser", new Vector3(0f, Floor, 2f));
            var shown = new List<float>();
            enemy.HealthChanged += (_, fraction) => shown.Add(fraction);
            var defeated = 0;
            enemy.Defeated += _ => defeated++;
            Assert.That(enemy.HealthBarVisible, Is.False, "没受伤时不显示生命条。");

            var maxHealth = enemy.Unit.MaxHealth;
            var result = Strike(enemy.Unit, 10f);
            Assert.That(result.Outcome, Is.EqualTo(HitOutcome.Damaged));
            Assert.That(enemy.HealthBarVisible, Is.True, "受过伤之后显示生命条。");
            Assert.That(shown, Has.Count.EqualTo(1));
            Assert.That(shown[0], Is.EqualTo((maxHealth - 10f) / maxHealth).Within(1e-3f), "事件里的生命比例是当前值。");
            Assert.That(enemy.Unit.Health, Is.EqualTo(maxHealth - 10f).Within(1e-3f));

            Strike(enemy.Unit, maxHealth * 2f);
            Assert.That(enemy.IsDead, Is.True);
            Assert.That(defeated, Is.EqualTo(1), "被击败的事件只发一次。");
            Assert.That(enemy.Actor.GetComponentInChildren<Collider>().enabled, Is.False, "倒下的敌人不再挡路。");

            // 倒下的表现会把它移除。
            yield return WaitGameSeconds(1.5f);
            Assert.That(enemy == null, Is.True, "倒下的敌人过一会儿被移除。");
        }

        /// <summary>任务 9.2 与 9.3 的交界:敌人实际使用的起手时长与预警显示的是同一个值,而且不短于下限。</summary>
        [UnityTest]
        public IEnumerator Enemy_WarningDuration_MatchesItsWindupAndIsNeverShorterThanTheMinimum()
        {
            SpawnPlayerWithFixedCamera(0f, Vector3.up * Floor);
            yield return WaitUntilGrounded();
            MakePlayerInvincible();
            var minimum = Combat.Content.Difficulty.EnemyRules.MinWarning;

            var enemy = Enemies.Spawn("enemy.chaser", new Vector3(0f, Floor, -3.6f));
            EnemyWarning warning = null;
            var attacks = new List<EnemyAttackDef>();
            enemy.AttackBegan += (_, attack) =>
            {
                warning = enemy.CurrentWarning;
                attacks.Add(attack);
            };

            yield return WaitGameSeconds(3f);
            Assert.That(attacks, Is.Not.Empty, "前提:追击者会出手。");
            Assert.That(warning, Is.Not.Null, "起手时显示预警。");
            Assert.That(warning.Shape, Is.EqualTo(EnemyWarningShape.Sector), "近战横扫是扇形预警。");
            Assert.That(warning.Duration, Is.GreaterThanOrEqualTo(minimum - 1e-4f));
            Assert.That(warning.Duration, Is.EqualTo(Mathf.Max(attacks[0].Timeline.Windup, minimum)).Within(1e-4f),
                "预警时长就是实际起手时长。");
        }

        private HitResult Strike(CombatUnit target, float damage)
        {
            var actor = CombatWorld.ActorOf(target);
            return Combat.ResolveHit(
                new HitRequest
                {
                    Attacker = Player.Unit,
                    Target = target,
                    BaseDamage = damage,
                    Kind = AttackKind.Melee,
                    AttackId = Combat.Context.NextAttackId(),
                },
                actor.Center,
                -actor.Facing);
        }
    }
}
