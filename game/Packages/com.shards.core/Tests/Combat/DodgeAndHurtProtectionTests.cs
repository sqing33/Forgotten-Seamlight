using System.Collections.Generic;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Stats;

namespace Shards.Core.Tests.Combat
{
    /// <summary>
    /// 任务 2.7:玩家受击保护与闪避的规则部分。场景出自 player-character 规格"闪避"与"受击保护"。
    /// </summary>
    public class DodgeAndHurtProtectionTests
    {
        private const float Frame = 1f / 60f;

        /// <summary>一次普攻的替身:只有收招阶段可以被闪避取消。真正的攻击时间轴见任务 2.8 的测试。</summary>
        private sealed class FakeNormalAttack : ICancelableAction
        {
            public bool InRecovery;
            public readonly List<ActionCancelKind> Cancels = new List<ActionCancelKind>();
            public readonly List<InterruptReason> Interrupts = new List<InterruptReason>();

            public bool CanCancel(ActionCancelKind kind)
            {
                return kind == ActionCancelKind.Dodge && InRecovery;
            }

            public void Cancel(ActionCancelKind kind)
            {
                Cancels.Add(kind);
            }

            public void Interrupt(InterruptReason reason)
            {
                Interrupts.Add(reason);
            }
        }

        private CombatContext _combat;
        private DodgeConfig _dodge;
        private CombatUnit _player;
        private CombatUnit _enemy;

        [SetUp]
        public void SetUp()
        {
            _combat = TestData.NewCombat(707UL);
            _dodge = _combat.Config.Dodge;
            _player = _combat.CreatePlayer("player", 100f);
            _enemy = _combat.CreateUnit("射手", Faction.Enemy, 500f);
        }

        private void Advance(float seconds)
        {
            int frames = (int)System.Math.Round(seconds / Frame);
            for (int i = 0; i < frames; i++)
            {
                _player.Tick(Frame);
            }
        }

        private HitRequest EnemyAttack()
        {
            return new HitRequest
            {
                Attacker = _enemy,
                Target = _player,
                BaseDamage = 10f,
                Kind = AttackKind.Ranged,
                AttackId = _combat.NextAttackId(),
            };
        }

        [Test]
        public void 起始默认值_闪避无敌零点三秒_冷却零点八秒_受击保护零点五秒()
        {
            Assert.AreEqual(0.3f, _dodge.InvincibleDuration, 1e-6f);
            Assert.AreEqual(0.8f, _dodge.Cooldown, 1e-6f);
            Assert.AreEqual(0.5f, _combat.Config.Player.HurtProtection, 1e-6f);
            Assert.AreEqual(0.5f, _player.HurtProtectionDuration, 1e-6f);
        }

        [Test]
        public void 场景_闪避穿过攻击_敌人的攻击在闪避的无敌时间内命中角色()
        {
            var evaded = new List<AttackEvadedEvent>();
            var started = new List<DodgeStartedEvent>();
            _combat.Bus.Subscribe<AttackEvadedEvent>(evaded.Add);
            _combat.Bus.Subscribe<DodgeStartedEvent>(started.Add);

            Assert.AreEqual(DodgeResult.Started, _player.Dodge.TryStart());
            Assert.AreEqual(1, started.Count);
            Assert.IsTrue(_player.Dodge.IsDodging);

            // 无敌时间内被命中:不受伤害。
            Advance(_dodge.InvincibleDuration * 0.5f);
            HitResult result = _combat.Hits.Resolve(EnemyAttack());

            Assert.AreEqual(HitOutcome.PassedThrough, result.Outcome);
            Assert.AreEqual(100f, _player.Health, "角色不受伤害");
            Assert.IsTrue(result.AttackContinues);
            Assert.AreEqual(1, evaded.Count, "发出了\"闪避躲开攻击\"的事件");
            Assert.AreSame(_player, evaded[0].Unit);
        }

        [Test]
        public void 闪避的无敌只有无敌时间那么长_之后被命中照常受伤()
        {
            _player.Dodge.TryStart();

            Advance(_dodge.InvincibleDuration - 2f * Frame);
            Assert.IsTrue(_player.IsInvincible);

            Advance(4f * Frame);
            Assert.IsFalse(_player.IsInvincible, "无敌时间结束");

            HitResult result = _combat.Hits.Resolve(EnemyAttack());
            Assert.AreEqual(HitOutcome.Damaged, result.Outcome);
            Assert.AreEqual(90f, _player.Health, 1e-4f);
        }

        [Test]
        public void 场景_闪避有冷却_闪避结束后立即再按冷却结束前不会再次闪避()
        {
            var rejected = new List<CooldownRejectedEvent>();
            _combat.Bus.Subscribe<CooldownRejectedEvent>(rejected.Add);
            int dodges = 0;

            if (_player.Dodge.TryStart() == DodgeResult.Started)
            {
                dodges++;
            }

            // 等闪避动作结束。
            Advance(_dodge.Duration + Frame);
            Assert.IsFalse(_player.Dodge.IsDodging, "闪避动作已经结束");

            // 立即再次按闪避键:还在冷却,不会再次闪避。
            DodgeResult second = _player.Dodge.TryStart();
            if (second == DodgeResult.Started)
            {
                dodges++;
            }

            Assert.AreEqual(DodgeResult.OnCooldown, second);
            Assert.AreEqual(1, dodges);
            Assert.IsFalse(_player.Dodge.IsDodging);
            Assert.IsFalse(_player.IsInvincible, "被拒绝的闪避不给无敌");
            Assert.AreEqual(1, rejected.Count);
            Assert.AreEqual(CooldownKeys.Dodge, rejected[0].Cooldown.Key);

            // 冷却结束前一直按都没用。
            while (!_player.Dodge.Cooldown.IsReady)
            {
                Assert.AreNotEqual(DodgeResult.Started, _player.Dodge.Check());
                _player.Tick(Frame);
            }

            // 冷却结束后可以再次闪避。
            Assert.AreEqual(DodgeResult.Started, _player.Dodge.TryStart());
        }

        [Test]
        public void 闪避的冷却从闪避释放时开始计时_时长受闪避冷却属性影响()
        {
            _player.Dodge.TryStart();
            Assert.AreEqual(_dodge.Cooldown, _player.Dodge.Cooldown.Remaining, 1e-5f, "按统一的冷却规则,从释放的那一刻开始计时");

            Advance(_dodge.Cooldown + 0.05f);
            Assert.IsTrue(_player.Dodge.Cooldown.IsReady);

            _player.Stats.Add(StatIds.DodgeCooldown, ModifierKind.Multiply, 0.75f, "加成:闪避冷却");
            _player.Dodge.TryStart();
            Assert.AreEqual(_dodge.Cooldown * 0.75f, _player.Dodge.Cooldown.Remaining, 1e-5f);
        }

        [Test]
        public void 场景_闪避取消收招_普攻收招阶段按闪避立即闪避()
        {
            // 普攻已经命中,进入收招阶段。
            var attack = new FakeNormalAttack { InRecovery = true };
            _player.CurrentAction = attack;

            DodgeResult result = _player.Dodge.TryStart();

            Assert.AreEqual(DodgeResult.Started, result, "不必等收招结束");
            Assert.IsTrue(_player.Dodge.IsDodging, "角色立即闪避");
            CollectionAssert.AreEqual(new[] { ActionCancelKind.Dodge }, attack.Cancels, "收招被闪避取消");
            Assert.AreEqual(0, attack.Interrupts.Count);
            Assert.IsNull(_player.CurrentAction);
            Assert.IsTrue(_player.IsInvincible);
        }

        [Test]
        public void 攻击的不可取消阶段不能用闪避打断()
        {
            // 起手或生效窗口内:时间轴没有把这一段标成可被闪避取消。
            var attack = new FakeNormalAttack { InRecovery = false };
            _player.CurrentAction = attack;

            Assert.AreEqual(DodgeResult.ActionNotCancelable, _player.Dodge.Check());
            Assert.AreEqual(DodgeResult.ActionNotCancelable, _player.Dodge.TryStart());
            Assert.IsFalse(_player.Dodge.IsDodging);
            Assert.AreEqual(0, attack.Cancels.Count);
            Assert.AreSame(attack, _player.CurrentAction);
            Assert.IsTrue(_player.Dodge.Cooldown.IsReady, "没有闪出去就不进冷却");

            // 进入收招后就可以了。
            attack.InRecovery = true;
            Assert.AreEqual(DodgeResult.Started, _player.Dodge.TryStart());
        }

        [Test]
        public void 不能行动时不能闪避_闪避时松开格挡()
        {
            int maxStacks = _combat.Content.Statuses.Get(StatusIds.Freeze).MaxStacks;
            _player.Statuses.Apply(StatusIds.Freeze, maxStacks, _enemy);
            Assert.IsTrue(_player.IsFrozen);
            Assert.AreEqual(DodgeResult.CannotAct, _player.Dodge.TryStart());

            Advance(2f);
            Assert.IsTrue(_player.CanAct);
            _player.Guard.TryPress();
            Assert.AreEqual(DodgeResult.Started, _player.Dodge.TryStart());
            Assert.IsFalse(_player.Guard.IsGuarding);
            Assert.AreEqual(DodgeResult.AlreadyDodging, _player.Dodge.TryStart());
        }

        [Test]
        public void 场景_不会被一瞬间多次命中_两发子弹在零点一秒内先后命中只受第一发的伤害()
        {
            HitResult first = _combat.Hits.Resolve(EnemyAttack());
            Advance(0.1f);
            HitResult second = _combat.Hits.Resolve(EnemyAttack());

            Assert.AreEqual(HitOutcome.Damaged, first.Outcome);
            Assert.AreEqual(HitOutcome.PassedThrough, second.Outcome);
            Assert.AreEqual(90f, _player.Health, 1e-4f, "角色只受到第一发的伤害");
            Assert.IsTrue(_player.Invincibility.Has(InvincibilitySources.HurtProtection));
        }

        [Test]
        public void 受击保护持续零点五秒_之后的攻击照常命中()
        {
            float protection = _combat.Config.Player.HurtProtection;
            _combat.Hits.Resolve(EnemyAttack());

            Advance(protection - 0.05f);
            Assert.AreEqual(HitOutcome.PassedThrough, _combat.Hits.Resolve(EnemyAttack()).Outcome);

            Advance(0.1f);
            Assert.IsFalse(_player.IsInvincible);
            Assert.AreEqual(HitOutcome.Damaged, _combat.Hits.Resolve(EnemyAttack()).Outcome);
            Assert.AreEqual(80f, _player.Health, 1e-4f);
        }

        [Test]
        public void 受击保护只属于玩家_不由持续伤害或零伤害的命中触发()
        {
            // 敌人没有受击保护:连续两次命中都生效。
            var slash = new HitRequest { Attacker = _player, Target = _enemy, BaseDamage = 10f, Kind = AttackKind.Melee, CanCrit = false };
            _combat.Hits.Resolve(slash);
            _combat.Hits.Resolve(slash);
            Assert.AreEqual(480f, _enemy.Health, 1e-4f);

            // 燃烧的每一跳不触发受击保护,否则角色会一直无敌。
            _player.Statuses.Apply(StatusIds.Burn, 1, _enemy);
            Advance(0.6f);
            Assert.IsTrue(_player.Health < 100f);
            Assert.IsFalse(_player.IsInvincible);

            // 没有造成伤害的命中也不触发。
            HitRequest harmless = EnemyAttack();
            harmless.BaseDamage = 0f;
            _combat.Hits.Resolve(harmless);
            Assert.IsFalse(_player.IsInvincible);
        }

        [Test]
        public void 闪避参数互相矛盾时启动校验报错()
        {
            string combat = TestData.RealSource().ReadText(CombatConfig.FileName).Replace("\"cooldown\": 0.8", "\"cooldown\": 0.2");
            ContentLoadResult result = ContentLoader.Load(TestData.EmptySource().Set(CombatConfig.FileName, combat));

            Assert.AreEqual(1, result.Issues.Count);
            Assert.AreEqual(ContentIssueCode.InvalidValue, result.Issues[0].Code);
            Assert.AreEqual("dodge.cooldown", result.Issues[0].Field);
        }
    }
}
