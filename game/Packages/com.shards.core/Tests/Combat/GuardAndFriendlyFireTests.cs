using System.Collections.Generic;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Stats;

namespace Shards.Core.Tests.Combat
{
    /// <summary>
    /// 任务 2.6:格挡与弹反、不可弹反的攻击、友伤规则。
    /// 场景出自 combat-core 规格"格挡与弹反""不可弹反的攻击""友伤规则"。
    /// </summary>
    public class GuardAndFriendlyFireTests
    {
        private const float Frame = 1f / 60f;

        private CombatContext _combat;
        private GuardConfig _guard;
        private CombatUnit _player;
        private CombatUnit _enemy;
        private CombatUnit _otherEnemy;

        [SetUp]
        public void SetUp()
        {
            _combat = TestData.NewCombat(606UL);
            _guard = _combat.Config.Guard;
            _player = _combat.CreatePlayer("player", 100f);
            _player.Stats.SetBase(StatIds.CritChance, 0f);
            _enemy = _combat.CreateUnit("追击者", Faction.Enemy, 1000f);
            _otherEnemy = _combat.CreateUnit("射手", Faction.Enemy, 1000f);
        }

        private void Advance(float seconds)
        {
            int frames = (int)System.Math.Round(seconds / Frame);
            for (int i = 0; i < frames; i++)
            {
                _player.Tick(Frame);
                _enemy.Tick(Frame);
                _otherEnemy.Tick(Frame);
            }
        }

        private HitRequest EnemyMelee(CombatUnit attacker)
        {
            return new HitRequest
            {
                Attacker = attacker,
                Target = _player,
                BaseDamage = 20f,
                Kind = AttackKind.Melee,
                AttackId = _combat.NextAttackId(),
                Stagger = 5f,
                Knockback = 1f,
            };
        }

        private HitRequest PlayerSlash(CombatUnit target)
        {
            return new HitRequest
            {
                Attacker = _player,
                Target = target,
                BaseDamage = 10f,
                Kind = AttackKind.Melee,
                Action = AttackAction.Normal,
                AttackId = _combat.NextAttackId(),
            };
        }

        private ProjectileState EnemyBullet(CombatUnit shooter)
        {
            return new ProjectileState(shooter, _combat.NextAttackId()) { BaseDamage = 12f };
        }

        [Test]
        public void 起始默认值_弹反窗口为零点二秒()
        {
            Assert.AreEqual(0.2f, _guard.ParryWindow, 1e-6f);
        }

        [Test]
        public void 场景_弹反成功_在敌人近战命中前零点一秒按下格挡()
        {
            var parries = new List<ParrySucceededEvent>();
            _combat.Bus.Subscribe<ParrySucceededEvent>(parries.Add);

            Assert.IsTrue(_player.Guard.TryPress());
            Advance(0.1f);
            HitResult result = _combat.Hits.Resolve(EnemyMelee(_enemy));

            // 玩家不受伤害。
            Assert.AreEqual(HitOutcome.Parried, result.Outcome);
            Assert.AreEqual(100f, _player.Health);
            Assert.IsFalse(result.Staggered);
            Assert.AreEqual(0f, result.Knockback);
            Assert.AreEqual(0f, _player.Poise.Accumulated);
            Assert.AreEqual(1, parries.Count);
            Assert.AreSame(_enemy, parries[0].Attacker);

            // 该敌人进入失衡。
            Assert.IsTrue(_enemy.Statuses.Has(StatusIds.OffBalance));
            Assert.IsFalse(_otherEnemy.Statuses.Has(StatusIds.OffBalance));

            // 玩家的下一次攻击伤害提高(打在没有失衡的另一个敌人身上,只看加成本身)。
            Assert.IsTrue(_player.NextAttackBonus.IsActive);
            HitResult empowered = _combat.Hits.Resolve(PlayerSlash(_otherEnemy));
            Assert.IsTrue(empowered.EmpoweredByParry);
            Assert.AreEqual(10f * (1f + _guard.ParryBonus), empowered.Damage, 1e-4f);

            // 加成只管一次攻击。
            HitResult normal = _combat.Hits.Resolve(PlayerSlash(_otherEnemy));
            Assert.IsFalse(normal.EmpoweredByParry);
            Assert.AreEqual(10f, normal.Damage, 1e-4f);
            Assert.IsFalse(_player.NextAttackBonus.IsActive);
        }

        [Test]
        public void 弹反后打失衡中的敌人_加成与失衡的增伤同时生效()
        {
            _player.Guard.TryPress();
            _combat.Hits.Resolve(EnemyMelee(_enemy));
            float offBalance = _combat.Content.Statuses.Get(StatusIds.OffBalance).GetValue(OffBalanceBehavior.DamageTakenMultiplier);

            HitResult counter = _combat.Hits.Resolve(PlayerSlash(_enemy));
            Assert.AreEqual(10f * (1f + _guard.ParryBonus) * offBalance, counter.Damage, 1e-4f);
        }

        [Test]
        public void 弹反窗口的边界_窗口内弹反_窗口外只是格挡()
        {
            _player.Guard.TryPress();
            Advance(_guard.ParryWindow - 0.03f);
            Assert.IsTrue(_player.Guard.IsInParryWindow);
            Assert.AreEqual(HitOutcome.Parried, _combat.Hits.Resolve(EnemyMelee(_enemy)).Outcome);

            Advance(0.08f);
            Assert.IsFalse(_player.Guard.IsInParryWindow);
            HitResult late = _combat.Hits.Resolve(EnemyMelee(_enemy));
            Assert.AreEqual(HitOutcome.Damaged, late.Outcome);
            Assert.IsTrue(late.Blocked);
        }

        [Test]
        public void 场景_弹反投射物_子弹被弹回并可以伤害敌人()
        {
            ProjectileState bullet = EnemyBullet(_otherEnemy);
            Assert.AreEqual(Faction.Enemy, bullet.Faction);

            _player.Guard.TryPress();
            Advance(0.1f);
            HitResult result = _combat.Hits.Resolve(bullet.CreateHit(_player));

            // 子弹被弹回:玩家不受伤害,子弹改变归属和阵营。
            Assert.AreEqual(HitOutcome.Parried, result.Outcome);
            Assert.IsTrue(result.ProjectileReflected);
            Assert.AreEqual(100f, _player.Health);
            Assert.IsTrue(bullet.IsReflected);
            Assert.AreEqual(Faction.Player, bullet.Faction);
            Assert.AreSame(_player, bullet.Owner);
            Assert.AreSame(_otherEnemy, bullet.OriginalOwner);

            // 弹回的子弹可以伤害敌人,包括最初开火的那个。
            HitResult onShooter = _combat.Hits.Resolve(bullet.CreateHit(_otherEnemy));
            Assert.AreEqual(HitOutcome.Damaged, onShooter.Outcome);
            Assert.IsTrue(onShooter.DealtDamage);
            Assert.IsTrue(_otherEnemy.Health < 1000f);

            // 弹回的子弹不会伤到玩家自己,也不占用"下一击加成"。
            Assert.AreEqual(HitOutcome.IgnoredFriendly, _combat.Hits.Resolve(bullet.CreateHit(_player)).Outcome);
            Assert.IsFalse(onShooter.EmpoweredByParry);
            Assert.IsTrue(_player.NextAttackBonus.IsActive);
        }

        [Test]
        public void 场景_普通格挡只减伤_窗口之外按住格挡时被正面攻击命中()
        {
            _player.Guard.TryPress();
            Advance(_guard.ParryWindow + 0.3f);
            Assert.IsTrue(_player.Guard.IsGuarding);
            var blocks = new List<GuardBlockedEvent>();
            _combat.Bus.Subscribe<GuardBlockedEvent>(blocks.Add);

            HitResult result = _combat.Hits.Resolve(EnemyMelee(_enemy));

            // 伤害减少,但不是免伤。
            float expected = 20f * (1f - _guard.BlockDamageReduction);
            Assert.AreEqual(HitOutcome.Damaged, result.Outcome);
            Assert.IsTrue(result.Blocked);
            Assert.AreEqual(expected, result.Damage, 1e-4f);
            Assert.AreEqual(100f - expected, _player.Health, 1e-4f);
            Assert.IsTrue(expected > 0f && expected < 20f);
            Assert.AreEqual(1, blocks.Count);

            // 攻击者不进入失衡,玩家也没有得到下一击加成。
            Assert.IsFalse(_enemy.Statuses.Has(StatusIds.OffBalance));
            Assert.IsFalse(_player.NextAttackBonus.IsActive);
        }

        [Test]
        public void 普通格挡只对正面有效_背后的攻击照常结算()
        {
            _player.Guard.TryPress();
            Advance(_guard.ParryWindow + 0.3f);

            HitRequest fromBehind = EnemyMelee(_enemy);
            fromBehind.FromFront = false;
            HitResult result = _combat.Hits.Resolve(fromBehind);

            Assert.IsFalse(result.Blocked);
            Assert.AreEqual(20f, result.Damage, 1e-4f);
        }

        [Test]
        public void 格挡减伤比例是属性_加成可以提高它()
        {
            _player.Stats.Add(StatIds.BlockDamageReduction, ModifierKind.Add, 0.2f, "加成:专属动作强化");
            _player.Guard.TryPress();
            Advance(_guard.ParryWindow + 0.3f);

            HitResult result = _combat.Hits.Resolve(EnemyMelee(_enemy));
            Assert.AreEqual(20f * (1f - (_guard.BlockDamageReduction + 0.2f)), result.Damage, 1e-4f);
        }

        [Test]
        public void 格挡落空后有冷却_冷却中不能再次格挡()
        {
            var whiffs = new List<GuardWhiffedEvent>();
            _combat.Bus.Subscribe<GuardWhiffedEvent>(whiffs.Add);

            // 按下又松开,期间没有任何攻击到来:落空。
            Assert.IsTrue(_player.Guard.TryPress());
            Advance(0.15f);
            _player.Guard.Release();

            Assert.AreEqual(1, whiffs.Count);
            Assert.IsFalse(_player.Guard.WhiffCooldown.IsReady);
            Assert.AreEqual(_guard.WhiffCooldown, _player.Guard.WhiffCooldown.Remaining, 1e-5f, "冷却从落空的那一刻开始计时");
            Assert.IsFalse(_player.Guard.TryPress(), "冷却中不能格挡");
            Assert.IsFalse(_player.Guard.IsGuarding);

            // 冷却中被打:没有格挡,全额伤害。
            Assert.AreEqual(20f, _combat.Hits.Resolve(EnemyMelee(_enemy)).Damage, 1e-4f);

            Advance(_guard.WhiffCooldown + 0.05f);
            Assert.IsTrue(_player.Guard.TryPress(), "冷却结束后可以再次格挡");
        }

        [Test]
        public void 弹反或挡下攻击后松开不算落空()
        {
            _player.Guard.TryPress();
            _combat.Hits.Resolve(EnemyMelee(_enemy));
            _player.Guard.Release();
            Assert.IsTrue(_player.Guard.WhiffCooldown.IsReady, "弹反成功不进入落空冷却");

            _player.Guard.TryPress();
            Advance(_guard.ParryWindow + 0.2f);
            _combat.Hits.Resolve(EnemyMelee(_enemy));
            _player.Guard.Release();
            Assert.IsTrue(_player.Guard.WhiffCooldown.IsReady, "挡下攻击不进入落空冷却");
        }

        [Test]
        public void 场景_不可弹反攻击有专门标识_玩家按格挡不会触发弹反()
        {
            // Boss 的砸地:数据上标记为不可弹反。预警系统读的就是这个标记,据此显示专门的标识。
            HitRequest slam = EnemyMelee(_enemy);
            slam.Parryable = false;
            Assert.IsFalse(slam.Parryable);

            var parries = new List<ParrySucceededEvent>();
            _combat.Bus.Subscribe<ParrySucceededEvent>(parries.Add);

            // 玩家在本应弹反成功的时机按下格挡。
            _player.Guard.TryPress();
            Advance(0.1f);
            Assert.IsTrue(_player.Guard.IsInParryWindow);
            HitResult result = _combat.Hits.Resolve(slam);

            Assert.AreNotEqual(HitOutcome.Parried, result.Outcome, "不会触发弹反");
            Assert.AreEqual(0, parries.Count);
            Assert.IsFalse(_enemy.Statuses.Has(StatusIds.OffBalance));
            Assert.IsFalse(_player.NextAttackBonus.IsActive);

            // 按配置,这类攻击只能躲避:格挡的减伤也不生效。
            Assert.IsTrue(_guard.UnparryableIgnoresBlock);
            Assert.IsFalse(result.Blocked);
            Assert.AreEqual(20f, result.Damage, 1e-4f);
            Assert.AreEqual(80f, _player.Health, 1e-4f);

            // 这次格挡什么都没挡到,松开后照样算落空。
            _player.Guard.Release();
            Assert.IsFalse(_player.Guard.WhiffCooldown.IsReady);
        }

        [Test]
        public void 不可弹反的投射物不会被弹回()
        {
            ProjectileState seed = EnemyBullet(_enemy);
            seed.Parryable = false;

            _player.Guard.TryPress();
            HitResult result = _combat.Hits.Resolve(seed.CreateHit(_player));

            Assert.AreEqual(HitOutcome.Damaged, result.Outcome);
            Assert.IsFalse(result.ProjectileReflected);
            Assert.IsFalse(seed.IsReflected);
            Assert.AreEqual(Faction.Enemy, seed.Faction);
        }

        [Test]
        public void 场景_敌人不误伤同伴_范围攻击覆盖了另一个敌人()
        {
            // 一个敌人的范围攻击同时覆盖了玩家和另一个敌人:游戏层对每个被覆盖的单位各结算一次。
            long attackId = _combat.NextAttackId();
            var onAlly = new HitRequest { Attacker = _enemy, Target = _otherEnemy, BaseDamage = 30f, Kind = AttackKind.Melee, AttackId = attackId, Stagger = 50f };
            var onPlayer = new HitRequest { Attacker = _enemy, Target = _player, BaseDamage = 30f, Kind = AttackKind.Melee, AttackId = attackId };

            HitResult ally = _combat.Hits.Resolve(onAlly);
            HitResult player = _combat.Hits.Resolve(onPlayer);

            Assert.AreEqual(HitOutcome.IgnoredFriendly, ally.Outcome);
            Assert.AreEqual(1000f, _otherEnemy.Health, "另一个敌人不受伤害");
            Assert.IsFalse(ally.DealtDamage);
            Assert.IsTrue(ally.AttackContinues, "攻击不因碰到同伴而消失");
            Assert.AreEqual(HitOutcome.Damaged, player.Outcome);
            Assert.AreEqual(70f, _player.Health, 1e-4f);
        }

        [Test]
        public void 场景_弹反的子弹伤害敌人_弹反的敌方子弹命中另一个敌人()
        {
            ProjectileState bullet = EnemyBullet(_otherEnemy);

            // 弹反之前,这发子弹碰到别的敌人不会造成伤害。
            Assert.AreEqual(HitOutcome.IgnoredFriendly, _combat.Hits.Resolve(bullet.CreateHit(_enemy)).Outcome);
            Assert.AreEqual(1000f, _enemy.Health);

            _player.Guard.TryPress();
            Assert.AreEqual(HitOutcome.Parried, _combat.Hits.Resolve(bullet.CreateHit(_player)).Outcome);

            // 弹反之后,命中另一个敌人:该敌人受到伤害。
            HitResult result = _combat.Hits.Resolve(bullet.CreateHit(_enemy));
            Assert.AreEqual(HitOutcome.Damaged, result.Outcome);
            Assert.AreEqual(1000f - 12f, _enemy.Health, 1e-4f);
            Assert.AreSame(_player, result.Hit.Attacker, "这次伤害算在弹反者名下");
        }

        [Test]
        public void 玩家的攻击不伤害玩家自身_除非规则明确规定()
        {
            var selfHit = new HitRequest { Attacker = _player, Target = _player, BaseDamage = 25f, Kind = AttackKind.Skill, Action = AttackAction.ActiveSkill };
            Assert.AreEqual(HitOutcome.IgnoredFriendly, _combat.Hits.Resolve(selfHit).Outcome);
            Assert.AreEqual(100f, _player.Health);

            // 世界规则或物品说明明确规定会伤到自己时,由命中参数声明。
            selfHit.IgnoreFactionRule = true;
            Assert.AreEqual(HitOutcome.Damaged, _combat.Hits.Resolve(selfHit).Outcome);
            Assert.AreEqual(75f, _player.Health, 1e-4f);

            // 敌人之间同理。
            var enemyOnEnemy = new HitRequest { Attacker = _enemy, Target = _otherEnemy, BaseDamage = 25f, Kind = AttackKind.Melee, IgnoreFactionRule = true };
            Assert.AreEqual(HitOutcome.Damaged, _combat.Hits.Resolve(enemyOnEnemy).Outcome);
        }

        [Test]
        public void 中立的场景伤害对双方都有效()
        {
            var onPlayer = new HitRequest { Target = _player, BaseDamage = 5f, Kind = AttackKind.Environment };
            var onEnemy = new HitRequest { Target = _enemy, BaseDamage = 5f, Kind = AttackKind.Environment };
            Assert.AreEqual(HitOutcome.Damaged, _combat.Hits.Resolve(onPlayer).Outcome);
            Assert.AreEqual(HitOutcome.Damaged, _combat.Hits.Resolve(onEnemy).Outcome);
        }

        [Test]
        public void 下一击加成对同一次攻击命中的多个目标都生效_超时未用则失效()
        {
            _player.Guard.TryPress();
            _combat.Hits.Resolve(EnemyMelee(_enemy));
            _player.Guard.Release();

            // 一次挥砍同时命中两个敌人(同一个攻击编号)。
            long swing = _combat.NextAttackId();
            CombatUnit third = _combat.CreateUnit("第三个", Faction.Enemy, 1000f);
            HitRequest first = PlayerSlash(_otherEnemy);
            first.AttackId = swing;
            HitRequest second = PlayerSlash(third);
            second.AttackId = swing;
            Assert.IsTrue(_combat.Hits.Resolve(first).EmpoweredByParry);
            Assert.IsTrue(_combat.Hits.Resolve(second).EmpoweredByParry);
            Assert.IsFalse(_combat.Hits.Resolve(PlayerSlash(third)).EmpoweredByParry, "下一次挥砍不再有加成");

            // 再弹反一次,但一直不出手:超过保留时间后失效。
            _player.Guard.TryPress();
            _combat.Hits.Resolve(EnemyMelee(_enemy));
            Assert.IsTrue(_player.NextAttackBonus.IsActive);
            Advance(_guard.ParryBonusDuration + 0.1f);
            Assert.IsFalse(_player.NextAttackBonus.IsActive);
            Assert.IsFalse(_combat.Hits.Resolve(PlayerSlash(third)).EmpoweredByParry);
        }

        [Test]
        public void 弹反加成的幅度可以被属性放大()
        {
            _player.Stats.Add(StatIds.ParryBonusScale, ModifierKind.Multiply, 2f, "遗物:反击徽记");
            _player.Guard.TryPress();
            _combat.Hits.Resolve(EnemyMelee(_enemy));

            HitResult empowered = _combat.Hits.Resolve(PlayerSlash(_otherEnemy));
            Assert.AreEqual(10f * (1f + _guard.ParryBonus * 2f), empowered.Damage, 1e-4f);
        }

        [Test]
        public void 被硬直时格挡中断_不能行动时不能按下格挡()
        {
            _player.Guard.TryPress();
            Advance(_guard.ParryWindow + 0.2f);

            // 背后来的重击不被格挡,打出硬直。
            HitRequest heavy = EnemyMelee(_enemy);
            heavy.FromFront = false;
            heavy.Stagger = 1000f;
            Assert.IsTrue(_combat.Hits.Resolve(heavy).Staggered);
            _player.Tick(Frame);
            Assert.IsFalse(_player.Guard.IsGuarding);
            Assert.IsFalse(_player.Guard.TryPress(), "硬直中不能格挡");
        }

        [Test]
        public void 弹反时施加的状态引用必须存在于状态表()
        {
            string combat = TestData.RealSource().ReadText(CombatConfig.FileName).Replace("\"status.offbalance\"", "\"status.nothing\"");
            ContentLoadResult result = ContentLoader.Load(TestData.EmptySource().Set(CombatConfig.FileName, combat));

            Assert.AreEqual(1, result.Issues.Count);
            Assert.AreEqual(ContentIssueCode.DanglingReference, result.Issues[0].Code);
            Assert.AreEqual("guard.parryAttackerStatus", result.Issues[0].Field);
        }
    }
}
