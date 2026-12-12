using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Game.Combat;
using Shards.Game.Flow;
using Shards.Game.Player;
using UnityEngine;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    /// <summary>
    /// 任务 6.5:玩家生命、受伤、受击保护、死亡事件接到规则核心,生命不随时间恢复。
    /// 对应 player-character 规格"生命与死亡""生命恢复"(不会自动回血)"受击保护"。
    /// 伤害都经规则核心的命中结算进来;受击保护的时长取自 combat.json。
    /// </summary>
    public sealed class PlayerHealthTests : GameplayTestBase
    {
        private const float CameraYaw = 35f;

        /// <summary>player-character"生命与死亡"/场景"生命归零死亡":受到的伤害使生命值降到零,角色死亡,一局结束。</summary>
        [UnityTest]
        public IEnumerator Health_DamageBringingHealthToZero_KillsTheCharacterAndEndsTheRun()
        {
            SpawnPlayerWithFixedCamera(CameraYaw);
            yield return WaitUntilGrounded();
            EnterARoomInProgress();
            var enemy = CreateEnemyUnit();
            var maxHealth = Player.MaxHealth;
            Assert.That(Player.Health, Is.EqualTo(maxHealth), "开始时是满生命。");
            Assert.That(maxHealth, Is.EqualTo(Bootstrap.Tuning.Player.Vitals.MaxHealth));

            var deaths = 0;
            var playerDeaths = 0;
            Player.Combat.Died += _ => deaths++;
            Combat.PlayerDied += _ => playerDeaths++;

            // 受到伤害时生命值减少。
            var first = Strike(enemy, Player.Unit, 40f);
            Assert.That(first.Outcome, Is.EqualTo(HitOutcome.Damaged));
            Assert.That(Player.Health, Is.EqualTo(maxHealth - 40f));
            Assert.That(Player.IsDead, Is.False);
            Assert.That(Bootstrap.Flow.Current, Is.EqualTo(FlowStateId.RoomWaves));

            // 等受击保护过去,再挨一下超过剩余生命的伤害:生命归零,角色死亡。
            yield return WaitGameSeconds(Combat.Config.Player.HurtProtection + FrameSeconds * 2f);
            var fatal = Strike(enemy, Player.Unit, 500f);
            Assert.That(fatal.Killed, Is.True);
            Assert.That(Player.Health, Is.Zero);
            Assert.That(Player.IsDead, Is.True);
            Assert.That(deaths, Is.EqualTo(1));
            Assert.That(playerDeaths, Is.EqualTo(1), "死亡事件发出一次。");

            // 一局结束:流程进入结算。
            Assert.That(Bootstrap.Flow.Current, Is.EqualTo(FlowStateId.Results));

            // 死亡之后不再受控制,也不会再受伤或再死一次。
            var diedAt = Player.Position;
            Press(Keyboard.wKey);
            yield return WaitGameSeconds(0.3f);
            yield return Tap(Keyboard.leftShiftKey);
            yield return Tap(Keyboard.spaceKey);
            yield return WaitGameSeconds(0.3f);
            Release(Keyboard.wKey);
            Assert.That(Planar(Player.Position - diedAt).magnitude, Is.LessThan(1e-3f), "死亡的角色不应该再移动。");
            Assert.That(Player.Controller.IsDodging, Is.False);
            Assert.That(Strike(enemy, Player.Unit, 10f).Outcome, Is.EqualTo(HitOutcome.NoEffect));
            Assert.That(playerDeaths, Is.EqualTo(1));
        }

        /// <summary>
        /// player-character"生命与死亡"/场景"没有其他资源条"在规则这一侧:角色自身只有生命这一种资源,
        /// 闪避只受它自己动作的前后摇限制,不消耗任何东西。(界面上只有生命条由 HUD 的任务验收。)
        /// </summary>
        [UnityTest]
        public IEnumerator Health_IsTheCharactersOnlyResource_DodgingConsumesNothing()
        {
            SpawnPlayerWithFixedCamera(CameraYaw);
            yield return WaitUntilGrounded();
            var health = Player.Health;
            var dodges = 0;
            Player.Controller.Dodged += _ => dodges++;

            // 连续闪避许多次:每次只等上一次的动作结束,不会因为"用光了什么"而闪不出来,生命也不变。
            for (var i = 0; i < 6; i++)
            {
                yield return Tap(Keyboard.leftShiftKey);
                Assert.That(dodges, Is.EqualTo(i + 1), $"第 {i + 1} 次闪避应该在上一次的动作结束后立即可用。");
                yield return WaitGameSeconds(Combat.Config.Dodge.TotalDuration + FrameSeconds * 2f);
            }

            Assert.That(Player.Health, Is.EqualTo(health));

            // 角色和它的战斗单位上没有耐力、法力、弹药之类的量。
            var forbidden = new[] { "stamina", "mana", "ammo", "energy" };
            var members = typeof(PlayerCharacter).GetMembers(BindingFlags.Instance | BindingFlags.Public)
                .Concat(typeof(CombatUnit).GetMembers(BindingFlags.Instance | BindingFlags.Public))
                .Concat(typeof(PlayerConfig).GetMembers(BindingFlags.Instance | BindingFlags.Public))
                .Select(member => member.Name.ToLowerInvariant())
                .Where(name => forbidden.Any(name.Contains))
                .ToArray();
            Assert.That(members, Is.Empty);
        }

        /// <summary>player-character"生命恢复"/场景"不会自动回血":受伤的角色站立一分钟,生命值不变。</summary>
        [UnityTest]
        public IEnumerator Health_WoundedCharacterStandingForAMinute_DoesNotRegenerate()
        {
            SpawnPlayerWithFixedCamera(CameraYaw);
            yield return WaitUntilGrounded();
            var enemy = CreateEnemyUnit();
            Strike(enemy, Player.Unit, 35f);
            var wounded = Player.Health;
            Assert.That(wounded, Is.EqualTo(Player.MaxHealth - 35f));

            var startedAt = Time.time;
            var ticked = Combat.Elapsed;
            while (Time.time - startedAt < 60f)
            {
                yield return null;
                Assert.That(Player.Health, Is.EqualTo(wounded), "生命不应该随时间变化。");
            }

            Assert.That(Combat.Elapsed - ticked, Is.GreaterThanOrEqualTo(60f - FrameSeconds), "这一分钟里规则状态确实在按游戏时间推进。");
            Assert.That(Player.Health, Is.EqualTo(wounded));

            // 恢复只来自明确的途径:直接调用规则核心的治疗才会变。
            Assert.That(Player.Unit.Heal(10f), Is.EqualTo(10f));
            Assert.That(Player.Health, Is.EqualTo(wounded + 10f));
        }

        /// <summary>player-character"受击保护"/场景"不会被一瞬间多次命中":两发敌方子弹在 0.1 秒内先后命中,只受到第一发的伤害。</summary>
        [UnityTest]
        public IEnumerator HurtProtection_TwoEnemyShotsLandingWithinATenthOfASecond_OnlyTheFirstDealsDamage()
        {
            SpawnPlayerWithFixedCamera(CameraYaw);
            yield return WaitUntilGrounded();
            var enemy = CreateEnemyUnit();
            var protection = Combat.Config.Player.HurtProtection;
            var maxHealth = Player.MaxHealth;
            var damaged = 0;
            Player.Combat.Damaged += _ => damaged++;

            var hitAt = Time.time;
            var first = Strike(enemy, Player.Unit, 12f, AttackKind.Ranged);
            Assert.That(first.Outcome, Is.EqualTo(HitOutcome.Damaged));
            Assert.That(Player.Unit.Invincibility.Has(InvincibilitySources.HurtProtection), Is.True, "受到一次伤害后获得受击无敌。");

            yield return WaitGameSeconds(0.1f - FrameSeconds);
            Assert.That(Time.time - hitAt, Is.LessThanOrEqualTo(0.1f + 1e-4f));
            var second = Strike(enemy, Player.Unit, 12f, AttackKind.Ranged);
            Assert.That(second.Outcome, Is.EqualTo(HitOutcome.PassedThrough));
            Assert.That(Player.Health, Is.EqualTo(maxHealth - 12f), "只受到第一发的伤害。");
            Assert.That(damaged, Is.EqualTo(1));

            // 保护的时长取自数据表:快到时仍然有效,过了之后新的伤害照常生效。
            while (Time.time - hitAt < protection - FrameSeconds * 2f)
            {
                yield return null;
            }

            Assert.That(Strike(enemy, Player.Unit, 12f, AttackKind.Ranged).Outcome, Is.EqualTo(HitOutcome.PassedThrough));
            yield return WaitGameSeconds(FrameSeconds * 4f);
            Assert.That(Player.Unit.IsInvincible, Is.False);
            Assert.That(Strike(enemy, Player.Unit, 12f, AttackKind.Ranged).Outcome, Is.EqualTo(HitOutcome.Damaged));
            Assert.That(Player.Health, Is.EqualTo(maxHealth - 24f));
            Assert.That(damaged, Is.EqualTo(2));
        }

        /// <summary>
        /// player-character"受击保护":角色不会因连续受击而完全失去控制超过 1 秒——硬直期间不能移动,
        /// 按数据表里的硬直时长恢复,远短于上限。
        /// </summary>
        [UnityTest]
        public IEnumerator Stagger_TakesControlAwayBriefly_AndGivesItBackWellWithinTheLimit()
        {
            SpawnPlayerWithFixedCamera(CameraYaw);
            yield return WaitUntilGrounded();
            var enemy = CreateEnemyUnit();
            var player = Combat.Config.Player;
            Assert.That(player.Poise.StaggerDuration, Is.LessThanOrEqualTo(player.MaxControlLoss));
            Assert.That(player.MaxControlLoss, Is.LessThanOrEqualTo(1f), "数据表里的连续失控上限不超过规格的 1 秒。");

            Press(Keyboard.wKey);
            yield return WaitGameSeconds(0.3f);
            Assert.That(PlanarSpeed, Is.GreaterThan(1f));

            var result = Combat.ResolveHit(
                new HitRequest
                {
                    Attacker = enemy,
                    Target = Player.Unit,
                    BaseDamage = 5f,
                    Kind = AttackKind.Melee,
                    Stagger = player.Poise.Toughness + 1f,
                    AttackId = Combat.Context.NextAttackId(),
                },
                Player.Combat.Center,
                -Player.Facing);
            Assert.That(result.Staggered, Is.True);
            Assert.That(Player.Unit.CanAct, Is.False);
            var staggeredAt = Time.time;

            // 硬直期间按着前进键也停下来。
            yield return WaitGameSeconds(player.Poise.StaggerDuration * 0.6f);
            Assert.That(PlanarSpeed, Is.LessThan(0.5f), "硬直期间不能移动。");

            while (!Player.Unit.CanAct)
            {
                yield return null;
                Assert.That(Time.time - staggeredAt, Is.LessThanOrEqualTo(player.MaxControlLoss + FrameSeconds), "失去控制的时间不能超过上限。");
            }

            Assert.That(Time.time - staggeredAt, Is.EqualTo(player.Poise.StaggerDuration).Within(FrameSeconds * 2f));
            yield return WaitGameSeconds(0.3f);
            Assert.That(PlanarSpeed, Is.EqualTo(Player.Config.Movement.MoveSpeed).Within(0.05f), "硬直结束后恢复控制。");
            Release(Keyboard.wKey);
        }

        /// <summary>任务 6.5:受伤时的击退——命中结算给出的击退距离由角色沿攻击方向走完,位移经过位移入口。</summary>
        [UnityTest]
        public IEnumerator Damage_WithKnockback_PushesTheCharacterAlongTheAttackDirection()
        {
            SpawnPlayerWithFixedCamera(0f);
            yield return WaitUntilGrounded();
            yield return WaitFrames(10);
            var enemy = CreateEnemyUnit();
            var start = Player.Position;
            var push = new Vector3(1f, 0f, 0f);

            var result = Combat.ResolveHit(
                new HitRequest
                {
                    Attacker = enemy,
                    Target = Player.Unit,
                    BaseDamage = 5f,
                    Kind = AttackKind.Melee,
                    Knockback = 2f,
                    AttackId = Combat.Context.NextAttackId(),
                },
                Player.Combat.Center,
                push);
            Assert.That(result.Knockback, Is.EqualTo(2f));

            yield return WaitGameSeconds(Player.Config.Knockback.Duration + FrameSeconds * 4f);
            var moved = Planar(Player.Position - start);
            Assert.That(Vector3.Angle(moved, push), Is.LessThan(1f));
            Assert.That(moved.magnitude, Is.EqualTo(2f).Within(0.02f));

            // 无敌时(这里是受击保护)不会被击退。
            var before = Player.Position;
            Combat.ResolveHit(
                new HitRequest { Attacker = enemy, Target = Player.Unit, BaseDamage = 5f, Knockback = 2f, AttackId = Combat.Context.NextAttackId() },
                Player.Combat.Center,
                push);
            yield return WaitGameSeconds(Player.Config.Knockback.Duration + FrameSeconds * 4f);
            Assert.That(Planar(Player.Position - before).magnitude, Is.LessThan(1e-3f));
        }

        /// <summary>任务 6.5:死亡事件是给流程用的——不在一局当中(例如停在主菜单)时死亡不会把流程带到别处,也不报错。</summary>
        [UnityTest]
        public IEnumerator Death_OutsideARun_RaisesTheEventWithoutMovingTheFlow()
        {
            SpawnPlayerWithFixedCamera(CameraYaw);
            yield return WaitUntilGrounded();
            Assert.That(Bootstrap.Flow.Current, Is.EqualTo(FlowStateId.MainMenu));
            CombatActor dead = null;
            Combat.PlayerDied += actor => dead = actor;

            Strike(CreateEnemyUnit(), Player.Unit, 1000f);
            yield return null;
            Assert.That(dead, Is.SameAs(Player.Combat));
            Assert.That(Bootstrap.Flow.Current, Is.EqualTo(FlowStateId.MainMenu));
        }

        /// <summary>把流程走到"波次进行中",模拟一局当中。各状态目前是空壳,转移不依赖别的系统。</summary>
        private void EnterARoomInProgress()
        {
            var flow = Bootstrap.Flow;
            foreach (var state in new[]
                     {
                         FlowStateId.RunIntro, FlowStateId.RoomEnter, FlowStateId.RoomTransition,
                         FlowStateId.RoomRulePrompt, FlowStateId.RoomSealEntrance, FlowStateId.RoomWaves,
                     })
            {
                flow.TransitionTo(state);
            }

            Assert.That(flow.Current, Is.EqualTo(FlowStateId.RoomWaves));
        }
    }
}
