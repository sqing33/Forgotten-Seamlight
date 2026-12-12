using System.Collections.Generic;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Stats;

namespace Shards.Core.Tests.Combat
{
    /// <summary>
    /// 任务 2.7、2.9:玩家受击保护与闪避的规则部分(闪避是前摇、无敌位移、后摇组成的完整动作,没有冷却)。场景出自 player-character 规格"闪避"与"受击保护"。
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

        /// <summary>改用一份单独加载的数据:要改闪避参数的测试用它,不动各测试共用的那一份。</summary>
        private void UseOwnContent()
        {
            ContentDatabase content = ContentLoader.Load(TestData.RealSource()).ThrowIfInvalid().Database;
            _combat = new CombatContext(content, CoreBehaviors.CreateRegistry(), new Shards.Core.Randomness.Rng(707UL), null);
            _dodge = _combat.Config.Dodge;
            _player = _combat.CreatePlayer("player", 100f);
            _enemy = _combat.CreateUnit("射手", Faction.Enemy, 500f);
        }

        private static AttackTimelineDef Jab()
        {
            return new AttackTimelineDef
            {
                Windup = 0.05f,
                Active = 0.05f,
                Recovery = 0.1f,
                DamageScale = 1f,
                Shape = new HitShapeDef { Kind = HitShapeKind.Sphere, Radius = 1f },
            };
        }

        private static bool HasIssue(ContentLoadResult result, string field)
        {
            for (int i = 0; i < result.Issues.Count; i++)
            {
                if (result.Issues[i].ToString().Contains(field))
                {
                    return true;
                }
            }

            return false;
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
        public void 起始默认值_闪避前摇零点零五秒_无敌位移零点三秒_后摇零点二五秒_受击保护零点五秒()
        {
            Assert.AreEqual(0.05f, _dodge.Windup, 1e-6f);
            Assert.AreEqual(0.3f, _dodge.Active, 1e-6f);
            Assert.AreEqual(0.25f, _dodge.Recovery, 1e-6f);
            Assert.AreEqual(0.6f, _dodge.TotalDuration, 1e-6f);
            Assert.IsFalse(_dodge.WindupInvincible, "数据里写明:前摇不无敌");
            Assert.IsFalse(_dodge.RecoveryAllowsAttack, "数据里写明:后摇不能出招");
            Assert.AreEqual(0.5f, _dodge.RecoveryMoveSpeedScale, 1e-6f, "数据里写明:后摇减速移动");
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

            // 走过前摇,进入带无敌的位移;在无敌时间的中段被命中:不受伤害。
            Advance(_dodge.Windup + _dodge.Active * 0.5f);
            Assert.AreEqual(DodgePhase.Active, _player.Dodge.Phase);
            HitResult result = _combat.Hits.Resolve(EnemyAttack());

            Assert.AreEqual(HitOutcome.PassedThrough, result.Outcome);
            Assert.AreEqual(100f, _player.Health, "角色不受伤害");
            Assert.IsTrue(result.AttackContinues);
            Assert.AreEqual(1, evaded.Count, "发出了\"闪避躲开攻击\"的事件");
            Assert.AreSame(_player, evaded[0].Unit);
        }

        [Test]
        public void 闪避依次走过前摇_无敌位移_后摇_各阶段时长取自数据()
        {
            var phases = new List<DodgePhase>();
            var ended = new List<DodgeEndedEvent>();
            _combat.Bus.Subscribe<DodgePhaseChangedEvent>(evt => phases.Add(evt.Current));
            _combat.Bus.Subscribe<DodgeEndedEvent>(ended.Add);

            _player.Dodge.TryStart();
            Assert.AreEqual(DodgePhase.Windup, _player.Dodge.Phase);
            Assert.AreEqual(_dodge.TotalDuration, _player.Dodge.TotalDuration, 1e-6f);

            _player.Tick(_dodge.Windup * 0.5f);
            Assert.AreEqual(DodgePhase.Windup, _player.Dodge.Phase);
            _player.Tick(_dodge.Windup * 0.5f + 0.1f);
            Assert.AreEqual(DodgePhase.Active, _player.Dodge.Phase);
            Assert.IsTrue(_player.Dodge.IsDisplacing);
            Assert.AreEqual(0.1f, _player.Dodge.PhaseTime, 1e-5f);
            Assert.AreEqual(0.1f / _dodge.Active, _player.Dodge.PhaseProgress, 1e-4f);

            _player.Tick(_dodge.Active);
            Assert.AreEqual(DodgePhase.Recovery, _player.Dodge.Phase);
            Assert.IsTrue(_player.Dodge.IsRecovering);
            Assert.IsTrue(_player.Dodge.IsDodging, "后摇也是闪避动作的一部分");

            _player.Tick(_dodge.Recovery);
            Assert.AreEqual(DodgePhase.None, _player.Dodge.Phase);
            Assert.IsFalse(_player.Dodge.IsDodging);
            CollectionAssert.AreEqual(new[] { DodgePhase.Windup, DodgePhase.Active, DodgePhase.Recovery }, phases);
            Assert.AreEqual(1, ended.Count);
            Assert.IsTrue(ended[0].Completed);

            // 一步跨过整个动作,各阶段的事件照样依次发出。
            phases.Clear();
            _player.Dodge.TryStart();
            _player.Tick(_dodge.TotalDuration + 0.01f);
            Assert.IsFalse(_player.Dodge.IsDodging);
            CollectionAssert.AreEqual(new[] { DodgePhase.Windup, DodgePhase.Active, DodgePhase.Recovery }, phases);
        }

        [Test]
        public void 只有位移阶段无敌_前摇是否无敌由数据决定_后摇被命中照常受伤()
        {
            UseOwnContent();

            // 数据里前摇不无敌:前摇中被命中会受伤(这里用不带硬直的攻击,闪避不被打断)。
            _player.Dodge.TryStart();
            Assert.IsFalse(_player.IsInvincible, "前摇不无敌");
            Assert.AreEqual(HitOutcome.Damaged, _combat.Hits.Resolve(EnemyAttack()).Outcome);
            Assert.AreEqual(90f, _player.Health, 1e-4f);

            // 位移阶段从头到尾无敌(受击保护也在,这里单看闪避这个来源)。
            Advance(_dodge.Windup + Frame);
            Assert.IsTrue(_player.Invincibility.Has(InvincibilitySources.Dodge));
            Advance(_dodge.Active - 3f * Frame);
            Assert.IsTrue(_player.Invincibility.Has(InvincibilitySources.Dodge), "位移快结束时仍然无敌");

            // 进入后摇:闪避的无敌结束;等受击保护也过去之后被命中照常受伤。
            Advance(3f * Frame);
            Assert.AreEqual(DodgePhase.Recovery, _player.Dodge.Phase);
            Assert.IsFalse(_player.Invincibility.Has(InvincibilitySources.Dodge), "后摇不无敌");
            Advance(_combat.Config.Player.HurtProtection);
            Assert.IsFalse(_player.IsInvincible);
            Assert.AreEqual(HitOutcome.Damaged, _combat.Hits.Resolve(EnemyAttack()).Outcome);
            Assert.AreEqual(80f, _player.Health, 1e-4f);

            // 把数据改成前摇无敌:按下的那一刻就无敌。
            Advance(1f);
            _dodge.WindupInvincible = true;
            _player.Dodge.TryStart();
            Assert.AreEqual(DodgePhase.Windup, _player.Dodge.Phase);
            Assert.IsTrue(_player.IsInvincible);
            Assert.AreEqual(HitOutcome.PassedThrough, _combat.Hits.Resolve(EnemyAttack()).Outcome);
        }

        [Test]
        public void 场景_后摇结束前不能再次闪避_后摇阶段再按闪避键不会再次闪避()
        {
            var started = new List<DodgeStartedEvent>();
            var rejected = new List<CooldownRejectedEvent>();
            _combat.Bus.Subscribe<DodgeStartedEvent>(started.Add);
            _combat.Bus.Subscribe<CooldownRejectedEvent>(rejected.Add);

            Assert.AreEqual(DodgeResult.Started, _player.Dodge.TryStart());

            // 前摇和位移期间再按:没用。
            Assert.AreEqual(DodgeResult.AlreadyDodging, _player.Dodge.TryStart());
            Advance(_dodge.Windup + _dodge.Active * 0.5f);
            Assert.AreEqual(DodgeResult.AlreadyDodging, _player.Dodge.TryStart());

            // 进入后摇之后一直按到后摇结束前:都不会再次闪避,也不会重新获得无敌。
            Advance(_dodge.Active * 0.5f + Frame);
            Assert.AreEqual(DodgePhase.Recovery, _player.Dodge.Phase);
            int presses = 0;
            while (_player.Dodge.IsRecovering)
            {
                Assert.AreEqual(DodgeResult.AlreadyDodging, _player.Dodge.Check());
                Assert.AreEqual(DodgeResult.AlreadyDodging, _player.Dodge.TryStart(), "后摇结束前不会再次闪避");
                Assert.IsFalse(_player.IsInvincible, "被拒绝的闪避不给无敌");
                presses++;
                _player.Tick(Frame);
            }

            Assert.Greater(presses, 5, "后摇阶段确实按了很多次");
            Assert.AreEqual(1, started.Count);
            Assert.AreEqual(0, rejected.Count, "闪避没有冷却,不会有\"仍在冷却\"的提示");
        }

        [Test]
        public void 场景_动作结束即可再次闪避_后摇刚结束按闪避键立即再次闪避不需要等待任何冷却()
        {
            Assert.AreEqual(DodgeResult.Started, _player.Dodge.TryStart());

            // 一帧一帧走到后摇结束的那一刻。
            float elapsed = 0f;
            while (_player.Dodge.IsDodging)
            {
                _player.Tick(Frame);
                elapsed += Frame;
            }

            Assert.AreEqual(_dodge.TotalDuration, elapsed, Frame + 1e-4f, "整个动作就是前摇加位移加后摇那么长");

            // 动作一结束:立即可以再次闪避,没有任何额外的等待。
            Assert.AreEqual(DodgeResult.Started, _player.Dodge.Check());
            Assert.AreEqual(DodgeResult.Started, _player.Dodge.TryStart());
            Assert.IsTrue(_player.Dodge.IsDodging);
            Assert.AreEqual(DodgePhase.Windup, _player.Dodge.Phase);

            // 连续闪避的间隔就是动作本身的时长:十次闪避用时十个动作。
            _player.Tick(_dodge.TotalDuration);
            int dodges = 0;
            float total = 0f;
            while (dodges < 10)
            {
                if (_player.Dodge.TryStart() == DodgeResult.Started)
                {
                    dodges++;
                }

                _player.Tick(Frame);
                total += Frame;
            }

            Assert.AreEqual(9f * _dodge.TotalDuration, total, 10f * Frame, "第十次闪避开始时正好过去九个动作的时间");
        }

        [Test]
        public void 闪避后摇时长受闪避后摇属性影响_缩短后摇就能更早再次闪避()
        {
            _player.Stats.Add(StatIds.DodgeRecovery, ModifierKind.Multiply, 0.5f, "加成:闪避后摇缩短");
            _player.Dodge.TryStart();
            Assert.AreEqual(_dodge.Recovery * 0.5f, _player.Dodge.RecoveryDuration, 1e-6f);
            Assert.AreEqual(_dodge.Windup + _dodge.Active + _dodge.Recovery * 0.5f, _player.Dodge.TotalDuration, 1e-6f);

            // 前摇和无敌位移的时长不变。
            _player.Tick(_dodge.Windup + _dodge.Active - 0.01f);
            Assert.AreEqual(DodgePhase.Active, _player.Dodge.Phase);
            _player.Tick(0.02f);
            Assert.AreEqual(DodgePhase.Recovery, _player.Dodge.Phase);

            _player.Tick(_dodge.Recovery * 0.5f);
            Assert.IsFalse(_player.Dodge.IsDodging, "缩短后的后摇已经结束");
            Assert.AreEqual(DodgeResult.Started, _player.Dodge.TryStart());
        }

        [Test]
        public void 闪避动作期间不能出招_后摇能否出招由数据决定_后摇的移动速度倍率取自数据()
        {
            UseOwnContent();
            var attack = new AttackRunner(_player);
            AttackTimelineDef timeline = Jab();

            _player.Dodge.TryStart();
            Assert.AreSame(_player.Dodge, _player.CurrentAction, "闪避动作占着\"当前动作\"");
            Assert.IsTrue(_player.Dodge.BlocksAttacks);
            Assert.IsFalse(attack.Start(timeline), "前摇期间不能出招");
            Assert.AreEqual(1f, _player.Dodge.MoveSpeedScale, 1e-6f);

            Advance(_dodge.Windup + _dodge.Active * 0.5f);
            Assert.IsFalse(attack.Start(timeline), "位移期间不能出招");

            Advance(_dodge.Active * 0.5f + Frame);
            Assert.AreEqual(DodgePhase.Recovery, _player.Dodge.Phase);
            Assert.IsFalse(attack.Start(timeline), "数据里后摇不能出招");
            Assert.AreEqual(_dodge.RecoveryMoveSpeedScale, _player.Dodge.MoveSpeedScale, 1e-6f, "后摇期间减速移动");

            Advance(_dodge.Recovery + Frame);
            Assert.IsNull(_player.CurrentAction);
            Assert.AreEqual(1f, _player.Dodge.MoveSpeedScale, 1e-6f);
            Assert.IsTrue(attack.Start(timeline), "动作结束后可以出招");
            attack.Tick(10f);

            // 把数据改成后摇可以出招:进入后摇就放开。
            _dodge.RecoveryAllowsAttack = true;
            _player.Dodge.TryStart();
            Advance(_dodge.Windup + _dodge.Active + Frame);
            Assert.AreEqual(DodgePhase.Recovery, _player.Dodge.Phase);
            Assert.IsFalse(_player.Dodge.BlocksAttacks);
            Assert.IsTrue(attack.Start(timeline), "数据允许时后摇可以出招");
            Assert.AreEqual(DodgeResult.AlreadyDodging, _player.Dodge.TryStart(), "但后摇结束前仍然不能再次闪避");
        }

        [Test]
        public void 闪避被硬直打断_动作立即结束_无敌撤销()
        {
            var ended = new List<DodgeEndedEvent>();
            _combat.Bus.Subscribe<DodgeEndedEvent>(ended.Add);

            // 前摇不无敌:此时挨一下足以硬直的攻击,闪避被打断。
            _player.Dodge.TryStart();
            HitRequest heavy = EnemyAttack();
            heavy.Stagger = _combat.Config.Player.Poise.Toughness + 1f;
            HitResult result = _combat.Hits.Resolve(heavy);

            Assert.IsTrue(result.Staggered);
            Assert.IsFalse(_player.Dodge.IsDodging);
            Assert.IsFalse(_player.Invincibility.Has(InvincibilitySources.Dodge));
            Assert.IsNull(_player.CurrentAction);
            Assert.AreEqual(1, ended.Count);
            Assert.IsFalse(ended[0].Completed);
            Assert.AreEqual(DodgePhase.Windup, ended[0].LastPhase);
            Assert.AreEqual(DodgeResult.CannotAct, _player.Dodge.TryStart());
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
            Assert.AreSame(_player.Dodge, _player.CurrentAction, "闪避动作接替了被取消的普攻");

            // 取消收招的闪避和平时一样:走过前摇就进入带无敌的位移。
            Advance(_dodge.Windup + Frame);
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
        public void 闪避的数据校验_位移时长必须大于零_后摇移动倍率在零到一之间()
        {
            InMemoryContentSource source = TestData.EmptySource();
            string combat = TestData.RealSource().ReadText(CombatConfig.FileName);
            Assert.IsTrue(ContentLoader.Load(source).Ok, "正式数据里的闪避参数通过校验");

            source.Set(CombatConfig.FileName, combat.Replace("\"active\": 0.3", "\"active\": 0"));
            ContentLoadResult noActive = ContentLoader.Load(source);
            Assert.IsTrue(HasIssue(noActive, "dodge.active"));

            source.Set(CombatConfig.FileName, combat.Replace("\"recoveryMoveSpeedScale\": 0.5", "\"recoveryMoveSpeedScale\": 1.5"));
            ContentLoadResult badScale = ContentLoader.Load(source);
            Assert.IsTrue(HasIssue(badScale, "dodge.recoveryMoveSpeedScale"));

            // 旧的冷却字段已经不存在:写了会被当成未知字段报出来。
            source.Set(CombatConfig.FileName, combat.Replace("\"windup\": 0.05,", "\"windup\": 0.05, \"cooldown\": 0.8,"));
            Assert.IsFalse(ContentLoader.Load(source).Ok);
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
        public void 闪避参数不合规则时启动校验只报出那一个字段()
        {
            string combat = TestData.RealSource().ReadText(CombatConfig.FileName).Replace("\"active\": 0.3", "\"active\": 0");
            ContentLoadResult result = ContentLoader.Load(TestData.EmptySource().Set(CombatConfig.FileName, combat));

            Assert.AreEqual(1, result.Issues.Count);
            Assert.AreEqual(ContentIssueCode.InvalidValue, result.Issues[0].Code);
            Assert.AreEqual("dodge.active", result.Issues[0].Field);
        }
    }
}
