using System.Collections.Generic;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Localization;
using Shards.Core.Stats;

namespace Shards.Core.Tests.Combat
{
    /// <summary>任务 2.4:状态效果框架与燃烧、冰冻、失衡,以及附魔。场景出自 combat-core 规格"状态效果"与"附魔"。</summary>
    public class StatusEffectTests
    {
        private const float Frame = 1f / 60f;

        private CombatContext _combat;
        private CombatUnit _player;
        private CombatUnit _enemy;
        private StatusDef _burn;
        private StatusDef _freeze;
        private StatusDef _offBalance;

        [SetUp]
        public void SetUp()
        {
            _combat = TestData.NewCombat(404UL);
            _player = _combat.CreatePlayer("player", 100f);
            _player.Stats.SetBase(StatIds.CritChance, 0f);
            _enemy = _combat.CreateUnit("enemy", Faction.Enemy, 1000f);
            _enemy.Stats.SetBase(StatIds.MoveSpeed, 4f);
            _burn = _combat.Content.Statuses.Get(StatusIds.Burn);
            _freeze = _combat.Content.Statuses.Get(StatusIds.Freeze);
            _offBalance = _combat.Content.Statuses.Get(StatusIds.OffBalance);
        }

        private void Advance(CombatUnit unit, float seconds)
        {
            int frames = (int)System.Math.Round(seconds / Frame);
            for (int i = 0; i < frames; i++)
            {
                unit.Tick(Frame);
            }
        }

        private HitRequest WeaponHit(AttackKind kind, CombatUnit target)
        {
            return new HitRequest
            {
                Attacker = _player,
                Target = target,
                BaseDamage = 10f,
                Kind = kind,
                Action = AttackAction.Normal,
                AttackId = _combat.NextAttackId(),
            };
        }

        [Test]
        public void 场景_燃烧造成持续伤害_持续时间内周期性受到伤害并带有燃烧标识()
        {
            var applied = new List<StatusAppliedEvent>();
            var ticks = new List<AfterHitEvent>();
            _combat.Bus.Subscribe<StatusAppliedEvent>(applied.Add);
            _combat.Bus.Subscribe<AfterHitEvent>(e =>
            {
                if (e.Hit.Kind == AttackKind.Status)
                {
                    ticks.Add(e);
                }
            });

            _enemy.Statuses.Apply(StatusIds.Burn, 1, _player);

            // 身上显示燃烧标识:状态在活动列表里,并发出了供界面显示图标的事件。
            Assert.IsTrue(_enemy.Statuses.Has(StatusIds.Burn));
            Assert.AreEqual(1, applied.Count);
            Assert.AreEqual(StatusIds.Burn, applied[0].Status.Id);
            Assert.IsTrue(applied[0].IsNew);

            float interval = _burn.GetValue(BurnBehavior.TickInterval);
            float perTick = _burn.GetValue(BurnBehavior.DamagePerTick);

            // 过一个间隔:恰好一跳。
            Advance(_enemy, interval);
            Assert.AreEqual(1, ticks.Count);
            Assert.AreEqual(perTick, ticks[0].Result.Damage, 1e-4f);
            Assert.AreEqual(DamageNumberKind.Status, ticks[0].Result.NumberKind, "状态伤害用自己的数字样式");
            Assert.AreEqual(StatusIds.Burn, ticks[0].Hit.StatusId);
            Assert.IsFalse(ticks[0].Result.IsCrit);

            // 走完整个持续时间:周期性受到伤害,总跳数 = 持续时间 / 间隔。
            Advance(_enemy, _burn.Duration - interval + 0.1f);
            int expectedTicks = (int)System.Math.Round(_burn.Duration / interval);
            Assert.AreEqual(expectedTicks, ticks.Count);
            Assert.AreEqual(1000f - perTick * expectedTicks, _enemy.Health, 1e-3f);

            // 持续时间结束后标识消失,不再受到伤害。
            Assert.IsFalse(_enemy.Statuses.Has(StatusIds.Burn));
            Advance(_enemy, 2f);
            Assert.AreEqual(expectedTicks, ticks.Count);
        }

        [Test]
        public void 燃烧再次施加时刷新持续时间_移除时发出事件()
        {
            var removed = new List<StatusRemovedEvent>();
            _combat.Bus.Subscribe<StatusRemovedEvent>(removed.Add);

            _enemy.Statuses.Apply(StatusIds.Burn, 1, _player);
            Advance(_enemy, _burn.Duration - 1f);
            _enemy.Statuses.Apply(StatusIds.Burn, 1, _player);
            Assert.AreEqual(_burn.Duration, _enemy.Statuses.Get(StatusIds.Burn).Remaining, 1e-4f);
            Assert.AreEqual(1, _enemy.Statuses.GetStacks(StatusIds.Burn), "燃烧的层数上限是 " + _burn.MaxStacks);

            Advance(_enemy, 2f);
            Assert.IsTrue(_enemy.Statuses.Has(StatusIds.Burn), "刷新之后还没到期");
            Assert.AreEqual(0, removed.Count);

            Advance(_enemy, _burn.Duration);
            Assert.AreEqual(1, removed.Count);
            Assert.AreEqual(StatusRemoveReason.Expired, removed[0].Reason);
        }

        [Test]
        public void 燃烧伤害受施加者的状态伤害倍率影响_并能烧死目标()
        {
            _player.Stats.Add(StatIds.StatusDamageDealt, ModifierKind.Multiply, 2f, "共鸣:火焰");
            CombatUnit weak = _combat.CreateUnit("絮团", Faction.Enemy, 10f);
            var killed = new List<UnitKilledEvent>();
            _combat.Bus.Subscribe<UnitKilledEvent>(e =>
            {
                killed.Add(e);
                Assert.IsTrue(e.Unit.Statuses.Has(StatusIds.Burn), "击杀事件发出时还能看到目标正在燃烧");
            });

            weak.Statuses.Apply(StatusIds.Burn, 1, _player);
            Advance(weak, _burn.GetValue(BurnBehavior.TickInterval));
            Assert.AreEqual(10f - _burn.GetValue(BurnBehavior.DamagePerTick) * 2f, weak.Health, 1e-3f);

            Advance(weak, _burn.Duration);
            Assert.IsTrue(weak.IsDead);
            Assert.AreEqual(1, killed.Count);
            Assert.AreSame(_player, killed[0].Killer);
            Assert.AreEqual(0, weak.Statuses.Active.Count, "死亡后身上的状态被清掉");
        }

        [Test]
        public void 冰冻每层降低移动速度()
        {
            float slow = _freeze.GetValue(FreezeBehavior.SlowPerStack);

            _enemy.Statuses.Apply(StatusIds.Freeze, 1, _player);
            Assert.AreEqual(4f * (1f - slow), _enemy.Stats.Get(StatIds.MoveSpeed), 1e-4f);

            _enemy.Statuses.Apply(StatusIds.Freeze, 2, _player);
            Assert.AreEqual(3, _enemy.Statuses.GetStacks(StatusIds.Freeze));
            Assert.AreEqual(4f * (1f - slow * 3f), _enemy.Stats.Get(StatIds.MoveSpeed), 1e-4f);
            Assert.IsFalse(_enemy.IsFrozen);
            Assert.IsTrue(_enemy.CanAct);

            // 没叠满就到期:层数清空,速度恢复。
            Advance(_enemy, _freeze.Duration + 0.1f);
            Assert.AreEqual(0, _enemy.Statuses.GetStacks(StatusIds.Freeze));
            Assert.AreEqual(4f, _enemy.Stats.Get(StatIds.MoveSpeed), 1e-4f);
        }

        [Test]
        public void 场景_冰冻叠满冻结_冻结一小段时间期间不能行动之后层数清空()
        {
            var frozen = new List<UnitFrozenEvent>();
            var thawed = new List<UnitThawedEvent>();
            _combat.Bus.Subscribe<UnitFrozenEvent>(frozen.Add);
            _combat.Bus.Subscribe<UnitThawedEvent>(thawed.Add);
            float freezeDuration = _freeze.GetValue(FreezeBehavior.FreezeDuration);

            // 一层一层叠到上限。
            for (int i = 0; i < _freeze.MaxStacks - 1; i++)
            {
                _enemy.Statuses.Apply(StatusIds.Freeze, 1, _player);
                Assert.IsFalse(_enemy.IsFrozen, "叠满之前只是减速");
            }

            _enemy.Statuses.Apply(StatusIds.Freeze, 1, _player);

            Assert.AreEqual(_freeze.MaxStacks, _enemy.Statuses.GetStacks(StatusIds.Freeze));
            Assert.IsTrue(_enemy.IsFrozen, "层数叠到上限时被冻结");
            Assert.IsFalse(_enemy.CanAct, "冻结期间不能行动");
            Assert.AreEqual(1, frozen.Count);
            Assert.AreEqual(freezeDuration, frozen[0].Duration, 1e-5f);

            // 冻结期间再施加冰冻不会延长冻结。
            _enemy.Statuses.Apply(StatusIds.Freeze, 3, _player);
            Advance(_enemy, freezeDuration - 0.1f);
            Assert.IsTrue(_enemy.IsFrozen);
            Assert.IsFalse(_enemy.CanAct);

            // 冻结结束:恢复行动,层数清空。
            Advance(_enemy, 0.2f);
            Assert.IsFalse(_enemy.IsFrozen);
            Assert.IsTrue(_enemy.CanAct);
            Assert.AreEqual(0, _enemy.Statuses.GetStacks(StatusIds.Freeze), "冻结之后层数清空");
            Assert.IsFalse(_enemy.Statuses.Has(StatusIds.Freeze));
            Assert.AreEqual(4f, _enemy.Stats.Get(StatIds.MoveSpeed), 1e-4f);
            Assert.AreEqual(1, thawed.Count);

            // 解冻后可以重新开始叠层。
            _enemy.Statuses.Apply(StatusIds.Freeze, 1, _player);
            Assert.AreEqual(1, _enemy.Statuses.GetStacks(StatusIds.Freeze));
            Assert.IsFalse(_enemy.IsFrozen);
        }

        [Test]
        public void 冻结时长受施加者的冻结持续时间倍率影响()
        {
            _player.Stats.Add(StatIds.FreezeDurationDealt, ModifierKind.Multiply, 1.5f, "共鸣:冰霜");
            float freezeDuration = _freeze.GetValue(FreezeBehavior.FreezeDuration) * 1.5f;

            _enemy.Statuses.Apply(StatusIds.Freeze, _freeze.MaxStacks, _player);
            Assert.IsTrue(_enemy.IsFrozen);

            Advance(_enemy, freezeDuration - 0.1f);
            Assert.IsTrue(_enemy.IsFrozen);
            Advance(_enemy, 0.2f);
            Assert.IsFalse(_enemy.IsFrozen);
        }

        [Test]
        public void 失衡期间受到的伤害提高_结束后恢复()
        {
            float multiplier = _offBalance.GetValue(OffBalanceBehavior.DamageTakenMultiplier);
            float normal = _combat.Hits.Resolve(WeaponHit(AttackKind.Melee, _enemy)).Damage;

            _enemy.Statuses.Apply(StatusIds.OffBalance, 1, _player);
            Assert.AreEqual(normal * multiplier, _combat.Hits.Resolve(WeaponHit(AttackKind.Melee, _enemy)).Damage, 1e-4f);

            // 重复施加只刷新时间,不会叠成更高的倍率。
            _enemy.Statuses.Apply(StatusIds.OffBalance, 1, _player);
            Assert.AreEqual(normal * multiplier, _combat.Hits.Resolve(WeaponHit(AttackKind.Melee, _enemy)).Damage, 1e-4f);

            Advance(_enemy, _offBalance.Duration + 0.1f);
            Assert.IsFalse(_enemy.Statuses.Has(StatusIds.OffBalance));
            Assert.AreEqual(normal, _combat.Hits.Resolve(WeaponHit(AttackKind.Melee, _enemy)).Damage, 1e-4f);
        }

        [Test]
        public void 场景_火焰附魔施加燃烧_带火焰附魔的剑命中敌人()
        {
            object boon = new object();
            _player.Enchants.Add(new Enchant(Elements.Fire, StatusIds.Burn, 1, 1f, boon));

            HitResult result = _combat.Hits.Resolve(WeaponHit(AttackKind.Melee, _enemy));

            Assert.IsTrue(_enemy.Statuses.Has(StatusIds.Burn), "敌人被施加燃烧");
            CollectionAssert.AreEqual(new[] { StatusIds.Burn }, result.AppliedStatuses);
            Assert.AreSame(_player, _enemy.Statuses.Get(StatusIds.Burn).Source);

            // 挥砍轨迹呈现火焰外观:表现层从附魔集合读到当前元素。
            Assert.IsTrue(_player.Enchants.HasElement(Elements.Fire));
            CollectionAssert.AreEqual(new[] { Elements.Fire }, _player.Enchants.GetElements());
        }

        [Test]
        public void 场景_附魔对枪同样生效_带冰霜附魔的枪命中敌人获得冰冻层数()
        {
            object boon = new object();
            _player.Enchants.Add(new Enchant(Elements.Frost, StatusIds.Freeze, 1, 1f, boon));

            _combat.Hits.Resolve(WeaponHit(AttackKind.Ranged, _enemy));
            Assert.AreEqual(1, _enemy.Statuses.GetStacks(StatusIds.Freeze), "敌人获得冰冻层数");

            _combat.Hits.Resolve(WeaponHit(AttackKind.Ranged, _enemy));
            Assert.AreEqual(2, _enemy.Statuses.GetStacks(StatusIds.Freeze));

            // 同一个附魔对近战也生效。
            _combat.Hits.Resolve(WeaponHit(AttackKind.Melee, _enemy));
            Assert.AreEqual(3, _enemy.Statuses.GetStacks(StatusIds.Freeze));
            Assert.IsTrue(_player.Enchants.HasElement(Elements.Frost));
        }

        [Test]
        public void 附魔随来源撤销_只对武器攻击生效_燃烧的持续伤害不会再触发附魔()
        {
            object fireBoon = new object();
            object frostBoon = new object();
            int changes = 0;
            _player.Enchants.Changed += () => changes++;
            _player.Enchants.Add(new Enchant(Elements.Fire, StatusIds.Burn, 1, 1f, fireBoon));
            _player.Enchants.Add(new Enchant(Elements.Frost, StatusIds.Freeze, 1, 1f, frostBoon));

            // 主动技能不是武器攻击,不带附魔。
            CombatUnit other = _combat.CreateUnit("other", Faction.Enemy, 1000f);
            HitRequest skill = WeaponHit(AttackKind.Skill, other);
            skill.Action = AttackAction.ActiveSkill;
            _combat.Hits.Resolve(skill);
            Assert.AreEqual(0, other.Statuses.Active.Count);

            // 武器命中:两种附魔都生效。之后燃烧的每一跳是状态伤害,不会再叠冰冻。
            _combat.Hits.Resolve(WeaponHit(AttackKind.Melee, _enemy));
            Assert.AreEqual(1, _enemy.Statuses.GetStacks(StatusIds.Freeze));
            Advance(_enemy, 1.1f);
            Assert.AreEqual(1, _enemy.Statuses.GetStacks(StatusIds.Freeze));

            // 失去火焰附魔的来源后,新的命中不再施加燃烧。
            Assert.AreEqual(1, _player.Enchants.RemoveSource(fireBoon));
            Assert.IsFalse(_player.Enchants.HasElement(Elements.Fire));
            Assert.AreEqual(3, changes);
            _combat.Hits.Resolve(WeaponHit(AttackKind.Melee, other));
            Assert.IsFalse(other.Statuses.Has(StatusIds.Burn));
            Assert.IsTrue(other.Statuses.Has(StatusIds.Freeze));
        }

        [Test]
        public void 攻击自带的命中状态按概率施加()
        {
            HitRequest always = WeaponHit(AttackKind.Melee, _enemy);
            always.OnHitStatuses = new List<StatusApplication> { new StatusApplication(StatusIds.Burn, 1) };
            _combat.Hits.Resolve(always);
            Assert.IsTrue(_enemy.Statuses.Has(StatusIds.Burn));

            int appliedCount = 0;
            for (int i = 0; i < 400; i++)
            {
                CombatUnit target = _combat.CreateUnit("t" + i, Faction.Enemy, 100f);
                HitRequest sometimes = WeaponHit(AttackKind.Ranged, target);
                sometimes.OnHitStatuses = new List<StatusApplication> { new StatusApplication(StatusIds.Burn, 1, 0.25f) };
                _combat.Hits.Resolve(sometimes);
                if (target.Statuses.Has(StatusIds.Burn))
                {
                    appliedCount++;
                }
            }

            Assert.IsTrue(appliedCount > 60 && appliedCount < 140, "25% 概率下 400 次里施加了 " + appliedCount + " 次");
        }

        [Test]
        public void 订阅者可以阻止或改写状态的施加_状态可以被主动清除()
        {
            object immunity = new object();
            _combat.Bus.Subscribe<StatusApplyingEvent>(e =>
            {
                if (e.Def.Id == StatusIds.Burn)
                {
                    e.Cancel = true;
                }
                else if (e.Def.Id == StatusIds.Freeze)
                {
                    e.Stacks += 1;
                }
            }, immunity);

            Assert.IsNull(_enemy.Statuses.Apply(StatusIds.Burn, 1, _player));
            Assert.IsFalse(_enemy.Statuses.Has(StatusIds.Burn));
            _enemy.Statuses.Apply(StatusIds.Freeze, 1, _player);
            Assert.AreEqual(2, _enemy.Statuses.GetStacks(StatusIds.Freeze));

            Assert.IsTrue(_enemy.Statuses.Remove(StatusIds.Freeze));
            Assert.IsFalse(_enemy.Statuses.Remove(StatusIds.Freeze));
            Assert.AreEqual(4f, _enemy.Stats.Get(StatIds.MoveSpeed), 1e-4f);
        }

        [Test]
        public void 状态说明里的数字来自数据()
        {
            var localizer = new Localizer(TestData.RealContent().Localization);
            string burn = localizer.Get(_burn.DescKey, _burn.CreateLocArgs());
            StringAssert.Contains(_burn.GetValue(BurnBehavior.DamagePerTick).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture), burn);
            Assert.IsFalse(burn.Contains("{"), "没有未代入的占位符:" + burn);

            string freeze = localizer.Get(_freeze.DescKey, _freeze.CreateLocArgs());
            StringAssert.Contains(_freeze.MaxStacks.ToString(System.Globalization.CultureInfo.InvariantCulture), freeze);
            Assert.IsFalse(freeze.Contains("{"), freeze);
        }

        [Test]
        public void 状态定义缺少行为需要的数值或说明引用了不存在的数值时启动校验报错()
        {
            string statuses = TestData.RealSource().ReadText("statuses.json");

            string noTick = statuses.Replace("\"tickInterval\": 0.5, ", string.Empty);
            Assert.AreNotEqual(statuses, noTick, "测试前提:正式数据里燃烧的间隔写法没变");
            ContentLoadResult result = ContentLoader.Load(TestData.EmptySource().Set("statuses.json", noTick));

            var fields = new List<string>();
            foreach (ContentIssue issue in result.Issues)
            {
                Assert.AreEqual(ContentIssueCode.InvalidValue, issue.Code, issue.ToString());
                Assert.AreEqual(StatusIds.Burn, issue.Id);
                fields.Add(issue.Field);
            }

            // 行为类报缺少数值;说明文本的占位符检查报 {tickInterval} 取不到。
            CollectionAssert.AreEquivalent(new[] { "values.tickInterval", "descKey" }, fields);
        }
    }
}
