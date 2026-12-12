using System.Collections.Generic;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Core.Stats;

namespace Shards.Core.Tests.Combat
{
    /// <summary>
    /// 任务 2.5:韧性、硬直累计、硬直后的免疫时间、击退量、无敌标记。
    /// 场景出自 combat-core 规格"硬直与击退"与"无敌状态"。
    /// </summary>
    public class PoiseAndInvincibilityTests
    {
        private const float Frame = 1f / 60f;

        private sealed class FakeAttack : IInterruptibleAction
        {
            public readonly List<InterruptReason> Interrupts = new List<InterruptReason>();

            public void Interrupt(InterruptReason reason)
            {
                Interrupts.Add(reason);
            }
        }

        private CombatContext _combat;
        private CombatUnit _player;

        [SetUp]
        public void SetUp()
        {
            _combat = TestData.NewCombat(505UL);
            _player = _combat.CreatePlayer("player", 100f);
            _player.Stats.SetBase(StatIds.CritChance, 0f);
        }

        // 测试用的敌人参数(正式的敌人数据由任务 4.3 录入)。
        private static PoiseDef NormalPoise()
        {
            return new PoiseDef { Toughness = 20f, StaggerDuration = 0.5f, StaggerImmunity = 0f, RecoveryDelay = 1f, RecoveryPerSecond = 20f };
        }

        private static PoiseDef BossPoise()
        {
            return new PoiseDef { Toughness = 120f, StaggerDuration = 1f, StaggerImmunity = 4f, RecoveryDelay = 2f, RecoveryPerSecond = 30f };
        }

        private static void Advance(CombatUnit unit, float seconds)
        {
            int frames = (int)System.Math.Round(seconds / Frame);
            for (int i = 0; i < frames; i++)
            {
                unit.Tick(Frame);
            }
        }

        private HitRequest PlayerHit(CombatUnit target, float stagger, float knockback)
        {
            return new HitRequest
            {
                Attacker = _player,
                Target = target,
                BaseDamage = 10f,
                Kind = AttackKind.Melee,
                Action = AttackAction.Normal,
                AttackId = _combat.NextAttackId(),
                Stagger = stagger,
                Knockback = knockback,
            };
        }

        private HitRequest EnemyBullet(CombatUnit shooter, CombatUnit target)
        {
            return new HitRequest
            {
                Attacker = shooter,
                Target = target,
                BaseDamage = 15f,
                Kind = AttackKind.Ranged,
                AttackId = _combat.NextAttackId(),
                Stagger = 100f,
                Knockback = 2f,
                OnHitStatuses = new List<StatusApplication> { new StatusApplication(StatusIds.Burn, 1) },
            };
        }

        [Test]
        public void 场景_普通敌人被打断_重击命中正在出招的普通敌人()
        {
            CombatUnit enemy = _combat.CreateUnit("追击者", Faction.Enemy, 200f, NormalPoise());
            var attack = new FakeAttack();
            enemy.CurrentAction = attack;
            var staggered = new List<UnitStaggeredEvent>();
            var recovered = new List<UnitRecoveredEvent>();
            _combat.Bus.Subscribe<UnitStaggeredEvent>(staggered.Add);
            _combat.Bus.Subscribe<UnitRecoveredEvent>(recovered.Add);

            // 重击:硬直值超过普通敌人的韧性。
            HitResult result = _combat.Hits.Resolve(PlayerHit(enemy, 30f, 0f));

            Assert.IsTrue(result.Staggered);
            CollectionAssert.AreEqual(new[] { InterruptReason.Stagger }, attack.Interrupts, "出招被打断");
            Assert.IsNull(enemy.CurrentAction);
            Assert.IsTrue(enemy.IsStaggered, "进入硬直");
            Assert.IsFalse(enemy.CanAct, "硬直期间不能行动");
            Assert.AreEqual(1, staggered.Count);
            Assert.AreSame(_player, staggered[0].Attacker);
            Assert.AreEqual(0.5f, staggered[0].Duration, 1e-5f);

            // 硬直是短暂的:时间到了恢复行动。
            Advance(enemy, 0.4f);
            Assert.IsTrue(enemy.IsStaggered);
            Advance(enemy, 0.2f);
            Assert.IsFalse(enemy.IsStaggered);
            Assert.IsTrue(enemy.CanAct);
            Assert.AreEqual(1, recovered.Count);
        }

        [Test]
        public void 硬直值累计超过韧性才进入硬直_长时间不受击后累计消退()
        {
            CombatUnit enemy = _combat.CreateUnit("追击者", Faction.Enemy, 500f, NormalPoise());

            // 轻击三次:8 + 8 = 16 不超过 20,第三次 24 超过。
            Assert.IsFalse(_combat.Hits.Resolve(PlayerHit(enemy, 8f, 0f)).Staggered);
            Assert.IsFalse(_combat.Hits.Resolve(PlayerHit(enemy, 8f, 0f)).Staggered);
            Assert.AreEqual(16f, enemy.Poise.Accumulated, 1e-4f);
            Assert.IsTrue(_combat.Hits.Resolve(PlayerHit(enemy, 8f, 0f)).Staggered);
            Assert.AreEqual(0f, enemy.Poise.Accumulated, 1e-6f, "进入硬直后累计清零");

            // 硬直中受到的硬直值不累计。
            Assert.IsFalse(_combat.Hits.Resolve(PlayerHit(enemy, 50f, 0f)).Staggered);
            Assert.AreEqual(0f, enemy.Poise.Accumulated, 1e-6f);
            Advance(enemy, 0.6f);

            // 恰好等于韧性不算超过。
            Assert.IsFalse(_combat.Hits.Resolve(PlayerHit(enemy, 20f, 0f)).Staggered);

            // 过了消退延迟之后累计值逐渐归零,同样的轻击不再触发硬直。
            Advance(enemy, 1f + 1.1f);
            Assert.AreEqual(0f, enemy.Poise.Accumulated, 1e-3f);
            Assert.IsFalse(_combat.Hits.Resolve(PlayerHit(enemy, 8f, 0f)).Staggered);
        }

        [Test]
        public void 场景_Boss不会被连续硬直_刚从硬直中恢复时再次打出足以硬直的攻击()
        {
            CombatUnit boss = _combat.CreateUnit("裂隙稻草人", Faction.Enemy, 5000f, BossPoise());
            CombatUnit grunt = _combat.CreateUnit("追击者", Faction.Enemy, 200f, NormalPoise());

            // Boss 的韧性明显高于普通敌人:能打断普通敌人的重击打不动 Boss。
            Assert.IsTrue(_combat.Hits.Resolve(PlayerHit(grunt, 30f, 0f)).Staggered);
            Assert.IsFalse(_combat.Hits.Resolve(PlayerHit(boss, 30f, 0f)).Staggered);
            Assert.IsTrue(boss.Poise.Toughness > grunt.Poise.Toughness * 3f);

            // 累计到超过韧性:Boss 进入第一次硬直。
            Assert.IsTrue(_combat.Hits.Resolve(PlayerHit(boss, 200f, 0f)).Staggered);
            Advance(boss, 1.05f);
            Assert.IsFalse(boss.IsStaggered, "刚从硬直中恢复");
            Assert.IsTrue(boss.Poise.IsImmune);

            // 立即再次打出足以造成硬直的攻击:不会立即再次硬直。
            HitResult again = _combat.Hits.Resolve(PlayerHit(boss, 200f, 0f));
            Assert.IsFalse(again.Staggered);
            Assert.IsFalse(boss.IsStaggered);
            Assert.IsTrue(boss.CanAct);
            Assert.IsTrue(again.DealtDamage, "免疫的只是硬直,伤害照常");
            Assert.AreEqual(0f, boss.Poise.Accumulated, 1e-6f, "免疫期间不累计硬直值");

            // 免疫时间过后可以再次被硬直。
            Advance(boss, 4f);
            Assert.IsFalse(boss.Poise.IsImmune);
            Assert.IsTrue(_combat.Hits.Resolve(PlayerHit(boss, 200f, 0f)).Staggered);
        }

        [Test]
        public void 击退量按攻击的击退值与目标的受击退倍率计算()
        {
            CombatUnit enemy = _combat.CreateUnit("追击者", Faction.Enemy, 500f, NormalPoise());
            Assert.AreEqual(3f, _combat.Hits.Resolve(PlayerHit(enemy, 0f, 3f)).Knockback, 1e-5f);

            enemy.Stats.Add(StatIds.KnockbackTaken, ModifierKind.Multiply, 0.5f, "精英");
            Assert.AreEqual(1.5f, _combat.Hits.Resolve(PlayerHit(enemy, 0f, 3f)).Knockback, 1e-5f);

            CombatUnit boss = _combat.CreateUnit("Boss", Faction.Enemy, 500f, BossPoise());
            boss.Stats.SetBase(StatIds.KnockbackTaken, 0f);
            Assert.AreEqual(0f, _combat.Hits.Resolve(PlayerHit(boss, 0f, 3f)).Knockback);

            Assert.AreEqual(0f, _combat.Hits.Resolve(PlayerHit(enemy, 0f, 0f)).Knockback, "不带击退值的攻击不击退");
        }

        [Test]
        public void 攻击方的硬直倍率参与硬直结算_没有韧性参数的单位不会被硬直()
        {
            CombatUnit enemy = _combat.CreateUnit("追击者", Faction.Enemy, 500f, NormalPoise());
            _player.Stats.Add(StatIds.StaggerDealt, ModifierKind.Multiply, 2f, "加成");
            Assert.IsTrue(_combat.Hits.Resolve(PlayerHit(enemy, 12f, 0f)).Staggered, "12 × 2 超过 20");

            CombatUnit dummy = _combat.CreateUnit("靶子", Faction.Enemy, 500f);
            Assert.IsNull(dummy.Poise);
            Assert.IsFalse(_combat.Hits.Resolve(PlayerHit(dummy, 999f, 0f)).Staggered);
            Assert.IsTrue(dummy.CanAct);
        }

        [Test]
        public void 场景_无敌时子弹穿过_玩家不受伤害子弹继续飞行()
        {
            CombatUnit shooter = _combat.CreateUnit("射手", Faction.Enemy, 100f, NormalPoise());
            var after = new List<AfterHitEvent>();
            _combat.Bus.Subscribe<AfterHitEvent>(after.Add);

            // 闪避的无敌时间内(这里直接加无敌标记;闪避本身见任务 2.7 的测试)。
            _player.Invincibility.Add(InvincibilitySources.Dodge, 0.3f);
            HitResult result = _combat.Hits.Resolve(EnemyBullet(shooter, _player));

            Assert.AreEqual(HitOutcome.PassedThrough, result.Outcome);
            Assert.AreEqual(100f, _player.Health, "玩家不受伤害");
            Assert.IsTrue(result.AttackContinues, "子弹不因这次接触而消失,继续飞行");
            Assert.IsFalse(result.DealtDamage);
            Assert.AreEqual(1, after.Count, "仍然发出命中后事件,结果种类是穿过");
        }

        [Test]
        public void 无敌状态的判定_不受伤害_不硬直_不击退_不被施加状态()
        {
            CombatUnit shooter = _combat.CreateUnit("射手", Faction.Enemy, 100f, NormalPoise());
            _player.Invincibility.Add(InvincibilitySources.Transition);

            HitResult result = _combat.Hits.Resolve(EnemyBullet(shooter, _player));

            Assert.AreEqual(0f, result.Damage);
            Assert.AreEqual(0f, result.HealthLost);
            Assert.IsFalse(result.Staggered);
            Assert.IsFalse(_player.IsStaggered);
            Assert.AreEqual(0f, _player.Poise.Accumulated, "无敌时不累计硬直值");
            Assert.AreEqual(0f, result.Knockback);
            Assert.AreEqual(0, result.AppliedStatuses.Count);
            Assert.IsFalse(_player.Statuses.Has(StatusIds.Burn));

            // 对照:去掉无敌标记后,同一发子弹全部生效。
            _player.Invincibility.Remove(InvincibilitySources.Transition);
            HitResult landed = _combat.Hits.Resolve(EnemyBullet(shooter, _player));
            Assert.AreEqual(HitOutcome.Damaged, landed.Outcome);
            Assert.IsFalse(landed.AttackContinues);
            Assert.AreEqual(85f, _player.Health, 1e-4f);
            Assert.IsTrue(landed.Staggered);
            Assert.AreEqual(2f, landed.Knockback, 1e-5f);
            Assert.IsTrue(_player.Statuses.Has(StatusIds.Burn));
        }

        [Test]
        public void 限时的无敌标记到时间自动消失_多个来源任何一个还在就无敌()
        {
            _player.Invincibility.Add(InvincibilitySources.Dodge, 0.3f);
            Assert.IsTrue(_player.IsInvincible);

            Advance(_player, 0.25f);
            Assert.IsTrue(_player.IsInvincible);
            Advance(_player, 0.1f);
            Assert.IsFalse(_player.IsInvincible, "0.3 秒后闪避的无敌结束");

            // 两个来源叠在一起:闪避的到期了,过渡的还在。
            _player.Invincibility.Add(InvincibilitySources.Dodge, 0.3f);
            _player.Invincibility.Add(InvincibilitySources.Transition);
            Advance(_player, 0.5f);
            Assert.IsFalse(_player.Invincibility.Has(InvincibilitySources.Dodge));
            Assert.IsTrue(_player.IsInvincible);
            Assert.IsTrue(_player.Invincibility.Remove(InvincibilitySources.Transition));
            Assert.IsFalse(_player.IsInvincible);

            // 同一来源重复添加取较长的剩余时间,不会缩短。
            _player.Invincibility.Add(InvincibilitySources.HurtProtection, 0.5f);
            _player.Invincibility.Add(InvincibilitySources.HurtProtection, 0.1f);
            Assert.AreEqual(0.5f, _player.Invincibility.Remaining(InvincibilitySources.HurtProtection), 1e-6f);
        }

        [Test]
        public void 无敌时状态的持续伤害同样无效()
        {
            _player.Statuses.Apply(StatusIds.Burn, 1, null);
            _player.Invincibility.Add(InvincibilitySources.PhaseChange);
            Advance(_player, 1.1f);
            Assert.AreEqual(100f, _player.Health);

            _player.Invincibility.Remove(InvincibilitySources.PhaseChange);
            Advance(_player, 0.6f);
            Assert.IsTrue(_player.Health < 100f);
        }

        [Test]
        public void 冻结和死亡同样打断当前动作()
        {
            CombatUnit enemy = _combat.CreateUnit("追击者", Faction.Enemy, 30f, NormalPoise());
            var attack = new FakeAttack();
            enemy.CurrentAction = attack;
            int maxStacks = _combat.Content.Statuses.Get(StatusIds.Freeze).MaxStacks;
            enemy.Statuses.Apply(StatusIds.Freeze, maxStacks, _player);
            CollectionAssert.AreEqual(new[] { InterruptReason.Freeze }, attack.Interrupts);

            var second = new FakeAttack();
            enemy.CurrentAction = second;
            HitRequest lethal = PlayerHit(enemy, 0f, 0f);
            lethal.BaseDamage = 999f;
            _combat.Hits.Resolve(lethal);
            CollectionAssert.AreEqual(new[] { InterruptReason.Death }, second.Interrupts);
        }

        [Test]
        public void 玩家连续失去控制的时间不超过上限()
        {
            float cap = _combat.Config.Player.MaxControlLoss;
            Assert.AreEqual(cap, _player.MaxControlLoss, 1e-6f);
            CombatUnit enemy = _combat.CreateUnit("敌人", Faction.Enemy, 100f);

            // 先被硬直,硬直期间又被叠满冰冻(冻结时长本身就超过上限)。
            var heavy = new HitRequest { Attacker = enemy, Target = _player, BaseDamage = 1f, Kind = AttackKind.Melee, Stagger = 1000f };
            Assert.IsTrue(_combat.Hits.Resolve(heavy).Staggered);
            Advance(_player, 0.1f);
            int maxStacks = _combat.Content.Statuses.Get(StatusIds.Freeze).MaxStacks;
            _player.Statuses.Apply(StatusIds.Freeze, maxStacks, enemy);
            Assert.IsTrue(_player.IsFrozen);

            // 从第一次失控算起,连续失控时间不超过上限。
            float lost = 0.1f;
            while (!_player.CanAct && lost < 10f)
            {
                _player.Tick(Frame);
                lost += Frame;
            }

            Assert.IsTrue(lost <= cap + 2f * Frame, "连续失控 " + lost + " 秒,上限 " + cap + " 秒");
            Assert.IsTrue(_player.CanAct);
        }
    }
}
