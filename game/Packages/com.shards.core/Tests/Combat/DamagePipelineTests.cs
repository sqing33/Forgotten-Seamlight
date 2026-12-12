using System.Collections.Generic;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Randomness;
using Shards.Core.Stats;

namespace Shards.Core.Tests.Combat
{
    /// <summary>任务 2.2:伤害管线。场景出自 combat-core 规格"伤害结算"。</summary>
    public class DamagePipelineTests
    {
        private CombatContext _combat;
        private CombatUnit _player;

        [SetUp]
        public void SetUp()
        {
            _combat = TestData.NewCombat(2026UL);
            _player = _combat.CreatePlayer("player", 100f);
        }

        private CombatUnit NewEnemy(string id)
        {
            return _combat.CreateUnit(id, Faction.Enemy, 1000f);
        }

        private HitRequest SwordHit(CombatUnit target, StatSheet weaponStats)
        {
            return new HitRequest
            {
                Attacker = _player,
                Target = target,
                BaseDamage = 20f,
                Kind = AttackKind.Melee,
                Action = AttackAction.Normal,
                AttackId = _combat.NextAttackId(),
                AttackerStats = weaponStats,
            };
        }

        [Test]
        public void 场景_相同条件结果相同_同一把武器相同加成两次非暴击命中同一种敌人()
        {
            // 同一把武器、相同加成:角色层有一条加成,武器层有一条模组修正。
            var sword = new StatSheet(_player.Stats);
            _player.Stats.Add(StatIds.DamageDealt, ModifierKind.Multiply, 1.2f, "加成");
            sword.Add(StatIds.DamageDealt, ModifierKind.Add, 0.1f, "模组");

            // 暴击是唯一的随机因素;取大量样本,从中挑出非暴击的命中比较。
            var nonCritDamages = new List<float>();
            int crits = 0;
            for (int i = 0; i < 400; i++)
            {
                HitResult result = _combat.Hits.Resolve(SwordHit(NewEnemy("追击者" + i), sword));
                if (result.IsCrit)
                {
                    crits++;
                }
                else
                {
                    nonCritDamages.Add(result.Damage);
                }
            }

            Assert.IsTrue(nonCritDamages.Count >= 2);
            Assert.IsTrue(crits > 0, "样本里应当出现过暴击,否则这个测试没有区分度");
            float expected = 20f * (1f + 0.1f) * 1.2f;
            foreach (float damage in nonCritDamages)
            {
                Assert.AreEqual(nonCritDamages[0], damage, "非暴击命中的伤害必须完全相同");
            }

            Assert.AreEqual(expected, nonCritDamages[0], 1e-4f);
        }

        [Test]
        public void 场景_暴击提高伤害_按暴击倍率提高并使用不同的伤害数字样式()
        {
            float critMultiplier = _combat.Config.Damage.CritMultiplier;
            Assert.IsTrue(critMultiplier > 1f);

            _player.Stats.SetBase(StatIds.CritChance, 0f);
            HitResult normal = _combat.Hits.Resolve(SwordHit(NewEnemy("a"), null));

            _player.Stats.SetBase(StatIds.CritChance, 1f);
            HitResult crit = _combat.Hits.Resolve(SwordHit(NewEnemy("b"), null));

            Assert.IsFalse(normal.IsCrit);
            Assert.IsTrue(crit.IsCrit);
            Assert.AreEqual(normal.Damage * critMultiplier, crit.Damage, 1e-4f);
            Assert.IsTrue(crit.Damage > normal.Damage);
            Assert.AreEqual(DamageNumberKind.Normal, normal.NumberKind);
            Assert.AreEqual(DamageNumberKind.Crit, crit.NumberKind, "暴击的伤害数字用不同的样式");
        }

        [Test]
        public void 关闭暴击时相同输入结果恒定()
        {
            _player.Stats.SetBase(StatIds.CritChance, 0.5f);
            _combat.Damage.CritEnabled = false;
            RngState before = _combat.Rng.State;

            float first = _combat.Hits.Resolve(SwordHit(NewEnemy("first"), null)).Damage;
            for (int i = 0; i < 500; i++)
            {
                HitResult result = _combat.Hits.Resolve(SwordHit(NewEnemy("e" + i), null));
                Assert.IsFalse(result.IsCrit);
                Assert.AreEqual(first, result.Damage);
            }

            Assert.AreEqual(20f, first, 1e-5f);
            Assert.AreEqual(before, _combat.Rng.State, "关闭暴击后结算不消耗随机数");
        }

        [Test]
        public void 暴击率为零时不消耗随机数_标记为不参与暴击的命中不会暴击()
        {
            _player.Stats.SetBase(StatIds.CritChance, 0f);
            RngState before = _combat.Rng.State;
            _combat.Hits.Resolve(SwordHit(NewEnemy("a"), null));
            Assert.AreEqual(before, _combat.Rng.State);

            _player.Stats.SetBase(StatIds.CritChance, 1f);
            HitRequest hit = SwordHit(NewEnemy("b"), null);
            hit.CanCrit = false;
            Assert.IsFalse(_combat.Hits.Resolve(hit).IsCrit);
        }

        [Test]
        public void 管线按固定顺序执行_基础_攻击方_暴击_目标_世界规则()
        {
            CombatUnit enemy = NewEnemy("enemy");
            _player.Stats.SetBase(StatIds.CritChance, 1f);
            _player.Stats.SetBase(StatIds.CritMultiplier, 2f);
            _player.Stats.Add(StatIds.DamageDealt, ModifierKind.Multiply, 1.5f, "攻击方加成");
            enemy.Stats.Add(StatIds.DamageTaken, ModifierKind.Multiply, 0.5f, "目标减免");

            var stages = new List<DamageStage>();
            var amounts = new List<float>();
            _combat.Bus.Subscribe<DamageStageEvent>(e =>
            {
                stages.Add(e.Stage);
                amounts.Add(e.Context.Amount);
                if (e.Stage == DamageStage.World)
                {
                    // 世界规则修正:本阶段没有内置计算,由规则对象订阅介入。
                    e.Context.Amount *= 3f;
                }
            });

            HitResult result = _combat.Hits.Resolve(SwordHit(enemy, null));

            CollectionAssert.AreEqual(
                new[] { DamageStage.Base, DamageStage.Attacker, DamageStage.Crit, DamageStage.Target, DamageStage.World },
                stages);
            Assert.AreEqual(20f, amounts[0], 1e-4f, "基础伤害");
            Assert.AreEqual(30f, amounts[1], 1e-4f, "攻击方修正之后");
            Assert.AreEqual(60f, amounts[2], 1e-4f, "暴击之后");
            Assert.AreEqual(30f, amounts[3], 1e-4f, "目标减免之后");
            Assert.AreEqual(30f, amounts[4], 1e-4f, "世界规则阶段的内置计算不改变数值");
            Assert.AreEqual(90f, result.Damage, 1e-4f, "世界规则的订阅者把伤害乘了 3");
        }

        [Test]
        public void 每一步都可以被订阅者介入_订阅撤销后不再生效()
        {
            _player.Stats.SetBase(StatIds.CritChance, 0f);
            object relic = new object();
            _combat.Bus.Subscribe<DamageStageEvent>(e =>
            {
                if (e.Stage == DamageStage.Attacker && e.Context.Hit.Action == AttackAction.Normal)
                {
                    e.Context.Amount += 5f;
                }
            }, relic);

            Assert.AreEqual(25f, _combat.Hits.Resolve(SwordHit(NewEnemy("a"), null)).Damage, 1e-4f);

            _combat.Bus.UnsubscribeSource(relic);
            Assert.AreEqual(20f, _combat.Hits.Resolve(SwordHit(NewEnemy("b"), null)).Damage, 1e-4f);
        }

        [Test]
        public void 弱点修正_命中弱点时伤害按目标与攻击方的弱点倍率提高()
        {
            _player.Stats.SetBase(StatIds.CritChance, 0f);
            float weakPointMultiplier = _combat.Config.Damage.WeakPointMultiplier;
            Assert.IsTrue(weakPointMultiplier > 1f);

            HitResult body = _combat.Hits.Resolve(SwordHit(NewEnemy("a"), null));

            HitRequest back = SwordHit(NewEnemy("b"), null);
            back.HitWeakPoint = true;
            HitResult weak = _combat.Hits.Resolve(back);

            Assert.IsFalse(body.IsWeakPoint);
            Assert.IsTrue(weak.IsWeakPoint);
            Assert.AreEqual(body.Damage * weakPointMultiplier, weak.Damage, 1e-4f);
            Assert.AreEqual(DamageNumberKind.WeakPoint, weak.NumberKind);

            // 攻击方的弱点伤害加成(例如持枪瞄准)再乘上去。
            _player.Stats.Add(StatIds.WeakPointDamageDealt, ModifierKind.Multiply, 1.4f, "瞄准");
            HitRequest aimed = SwordHit(NewEnemy("c"), null);
            aimed.HitWeakPoint = true;
            Assert.AreEqual(body.Damage * weakPointMultiplier * 1.4f, _combat.Hits.Resolve(aimed).Damage, 1e-4f);

            // 没有命中弱点时,弱点加成不生效。
            Assert.AreEqual(body.Damage, _combat.Hits.Resolve(SwordHit(NewEnemy("d"), null)).Damage, 1e-4f);
        }

        [Test]
        public void 失衡修正_目标受到的伤害倍率提高时伤害随之提高_撤销后恢复()
        {
            _player.Stats.SetBase(StatIds.CritChance, 0f);
            CombatUnit enemy = NewEnemy("enemy");
            float normal = _combat.Hits.Resolve(SwordHit(enemy, null)).Damage;

            object offBalance = new object();
            enemy.Stats.Add(StatIds.DamageTaken, ModifierKind.Multiply, 1.3f, offBalance);
            Assert.AreEqual(normal * 1.3f, _combat.Hits.Resolve(SwordHit(enemy, null)).Damage, 1e-4f);

            enemy.Stats.RemoveSource(offBalance);
            Assert.AreEqual(normal, _combat.Hits.Resolve(SwordHit(enemy, null)).Damage, 1e-4f);
        }

        [Test]
        public void 武器层的修正只参与这把武器的结算()
        {
            _player.Stats.SetBase(StatIds.CritChance, 0f);
            var sword = new StatSheet(_player.Stats);
            var gun = new StatSheet(_player.Stats);
            gun.Add(StatIds.DamageDealt, ModifierKind.Multiply, 2f, "模组:装在枪上");

            Assert.AreEqual(20f, _combat.Hits.Resolve(SwordHit(NewEnemy("a"), sword)).Damage, 1e-4f);
            Assert.AreEqual(40f, _combat.Hits.Resolve(SwordHit(NewEnemy("b"), gun)).Damage, 1e-4f);
        }

        [Test]
        public void 状态伤害使用状态伤害倍率_不受直接伤害加成影响()
        {
            _player.Stats.Add(StatIds.DamageDealt, ModifierKind.Multiply, 2f, "直接伤害加成");
            _player.Stats.Add(StatIds.StatusDamageDealt, ModifierKind.Multiply, 1.5f, "状态伤害加成");

            var tick = new HitRequest
            {
                Attacker = _player,
                Target = NewEnemy("a"),
                BaseDamage = 4f,
                Kind = AttackKind.Status,
                CanCrit = false,
            };
            HitResult result = _combat.Hits.Resolve(tick);

            Assert.AreEqual(6f, result.Damage, 1e-4f);
            Assert.AreEqual(DamageNumberKind.Status, result.NumberKind);
        }

        [Test]
        public void 伤害不会为负_没有攻击者的伤害也能结算()
        {
            CombatUnit enemy = NewEnemy("enemy");
            enemy.Stats.Add(StatIds.DamageTaken, ModifierKind.Add, -5f, "测试");
            HitResult negative = _combat.Hits.Resolve(SwordHit(enemy, null));
            Assert.AreEqual(0f, negative.Damage);
            Assert.IsFalse(negative.DealtDamage);
            Assert.AreEqual(1000f, enemy.Health);

            var environment = new HitRequest { Target = NewEnemy("other"), BaseDamage = 7f, Kind = AttackKind.Environment };
            Assert.AreEqual(7f, _combat.Hits.Resolve(environment).Damage, 1e-5f);
        }

        [Test]
        public void 生命归零时单位死亡并发出击杀事件_之后的命中不再有效果()
        {
            _player.Stats.SetBase(StatIds.CritChance, 0f);
            CombatUnit enemy = _combat.CreateUnit("絮团", Faction.Enemy, 30f);
            var killed = new List<UnitKilledEvent>();
            var after = new List<AfterHitEvent>();
            _combat.Bus.Subscribe<UnitKilledEvent>(killed.Add);
            _combat.Bus.Subscribe<AfterHitEvent>(after.Add);

            HitResult first = _combat.Hits.Resolve(SwordHit(enemy, null));
            Assert.IsFalse(first.Killed);
            Assert.AreEqual(10f, enemy.Health, 1e-4f);

            HitResult second = _combat.Hits.Resolve(SwordHit(enemy, null));
            Assert.IsTrue(second.Killed);
            Assert.IsTrue(enemy.IsDead);
            Assert.AreEqual(0f, enemy.Health);
            Assert.AreEqual(20f, second.Damage, 1e-4f);
            Assert.AreEqual(10f, second.HealthLost, 1e-4f, "实际扣掉的不超过剩余生命");
            Assert.AreEqual(1, killed.Count);
            Assert.AreSame(enemy, killed[0].Unit);
            Assert.AreSame(_player, killed[0].Killer);
            Assert.AreEqual(2, after.Count);

            HitResult third = _combat.Hits.Resolve(SwordHit(enemy, null));
            Assert.AreEqual(HitOutcome.NoEffect, third.Outcome);
            Assert.AreEqual(1, killed.Count, "不会重复发出击杀事件");
        }

        [Test]
        public void 命中前事件可以修改参数或取消这次命中()
        {
            _player.Stats.SetBase(StatIds.CritChance, 0f);
            CombatUnit shielded = NewEnemy("shielded");
            _combat.Bus.Subscribe<BeforeHitEvent>(e =>
            {
                if (e.Hit.Target == shielded)
                {
                    e.Cancel = true;
                }
                else
                {
                    e.Hit.BaseDamage += 10f;
                }
            });

            HitResult cancelled = _combat.Hits.Resolve(SwordHit(shielded, null));
            Assert.AreEqual(HitOutcome.NoEffect, cancelled.Outcome);
            Assert.AreEqual(1000f, shielded.Health);

            Assert.AreEqual(30f, _combat.Hits.Resolve(SwordHit(NewEnemy("other"), null)).Damage, 1e-4f);
        }

        [Test]
        public void 治疗不超过生命上限_已死亡的单位不能被治疗()
        {
            CombatUnit enemy = _combat.CreateUnit("e", Faction.Enemy, 50f);
            enemy.SetHealth(20f);
            Assert.AreEqual(30f, enemy.Heal(100f), 1e-5f);
            Assert.AreEqual(50f, enemy.Health, 1e-5f);
            enemy.SetHealth(0f);
            Assert.IsTrue(enemy.IsDead);
            Assert.AreEqual(0f, enemy.Heal(10f));
        }

        [Test]
        public void 战斗参数文件缺少字段或取值不合规时启动校验报错()
        {
            InMemoryContentSource missingField = TestData.EmptySource().Set(CombatConfig.FileName, @"{ ""damage"": { ""critMultiplier"": 1.5 } }");
            ContentLoadResult parse = ContentLoader.Load(missingField);
            Assert.IsFalse(parse.Ok);
            Assert.AreEqual(ContentIssueCode.ParseError, parse.Issues[0].Code);
            Assert.AreEqual(CombatConfig.FileName, parse.Issues[0].Table);

            string badValue = TestData.RealSource().ReadText(CombatConfig.FileName).Replace("\"critMultiplier\": " + Invariant(TestData.Combat().Damage.CritMultiplier), "\"critMultiplier\": 0.5");
            ContentLoadResult invalid = ContentLoader.Load(TestData.EmptySource().Set(CombatConfig.FileName, badValue));
            Assert.AreEqual(1, invalid.Issues.Count);
            Assert.AreEqual(ContentIssueCode.InvalidValue, invalid.Issues[0].Code);
            Assert.AreEqual("damage.critMultiplier", invalid.Issues[0].Field);
        }

        private static string Invariant(float value)
        {
            return value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
