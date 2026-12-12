using System.Collections.Generic;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Stats;
using Shards.Core.Weapons;

namespace Shards.Core.Tests.Build
{
    /// <summary>
    /// 任务 3.6(行为部分):6 件遗物和 3 个标签共鸣的行为类。
    /// 对应 build-system 规格的"被动遗物""标签与共鸣",以及 design 的第一阶段内容清单。
    /// </summary>
    public class RelicAndResonanceBehaviorTests
    {
        private const float Frame = BuildFixtures.Frame;
        private const float BaseMoveSpeed = 6f;

        private BuildHarness _h;
        private WeaponInstance _blade;
        private WeaponInstance _rifle;
        private List<AreaEffectRequest> _areas;

        [SetUp]
        public void SetUp()
        {
            _h = RealContent.NewHarness(37UL);
            _h.Player.Stats.SetBase(StatIds.MoveSpeed, BaseMoveSpeed);
            _blade = _h.Give(RealContent.IronBlade, Rarity.Common);
            _rifle = _h.Give(RealContent.Rifle, Rarity.Common);
            _areas = _h.Capture<AreaEffectRequest>();
        }

        private RelicDef Relic(string id)
        {
            RelicDef def = _h.Build.Content.Relics.Get(id);
            Assert.AreEqual(AcquireStatus.Acquired, _h.Build.Acquire(def).Status);
            return def;
        }

        private HitResult EnemyStrikes(CombatUnit enemy, float damage)
        {
            return _h.Combat.Hits.Resolve(new HitRequest
            {
                Attacker = enemy,
                Target = _h.Player,
                BaseDamage = damage,
                Kind = AttackKind.Melee,
                AttackId = _h.Combat.NextAttackId(),
            });
        }

        // ---------- 余烬护符 ----------

        [Test]
        public void 余烬护符_击杀燃烧中的敌人时在它所在的位置引发爆炸()
        {
            RelicDef def = Relic("relic.ember_charm");

            // 击杀没有燃烧的敌人:不爆炸。
            Assert.IsTrue(_h.Slash(_h.Enemy(1f)).Killed);
            Assert.AreEqual(0, _areas.Count);

            CombatUnit burning = _h.Enemy(1f);
            burning.Statuses.Apply(StatusIds.Burn, 1, _h.Player);
            Assert.IsTrue(_h.Slash(burning).Killed);

            Assert.AreEqual(1, _areas.Count);
            AreaEffectRequest explosion = _areas[0];
            Assert.AreEqual(EffectAnchor.Unit, explosion.Anchor);
            Assert.AreSame(burning, explosion.AnchorUnit);
            Assert.AreEqual(def.GetValue("radius"), explosion.Radius, 1e-6f);
            Assert.AreSame(_h.Player, explosion.Owner);

            // 范围内的其他敌人受到说明里写的伤害;玩家自己不会被炸到。
            CombatUnit bystander = _h.Enemy();
            Assert.AreEqual(def.GetValue("damage"), explosion.ApplyTo(bystander).Damage, 1e-4f);
            Assert.AreEqual(HitOutcome.IgnoredFriendly, explosion.ApplyTo(_h.Player).Outcome);
            Assert.IsNull(explosion.ApplyTo(burning), "被击杀的那个敌人自己不再结算");
        }

        [Test]
        public void 余烬护符_爆炸击杀的敌人若也在燃烧_同样引发爆炸()
        {
            Relic("relic.ember_charm");
            CombatUnit first = _h.Enemy(1f);
            first.Statuses.Apply(StatusIds.Burn, 1, _h.Player);
            CombatUnit second = _h.Enemy(1f);
            second.Statuses.Apply(StatusIds.Burn, 1, _h.Player);

            _h.Slash(first);
            Assert.AreEqual(1, _areas.Count);
            Assert.IsTrue(_areas[0].ApplyTo(second).Killed);

            Assert.AreEqual(2, _areas.Count);
            Assert.AreSame(second, _areas[1].AnchorUnit);
        }

        [Test]
        public void 余烬护符_燃烧的持续伤害烧死敌人时也会引发爆炸()
        {
            Relic("relic.ember_charm");
            CombatUnit enemy = _h.Enemy(1f);
            enemy.Statuses.Apply(StatusIds.Burn, 1, _h.Player);

            for (int i = 0; i < 120 && !enemy.IsDead; i++)
            {
                enemy.Tick(Frame);
            }

            Assert.IsTrue(enemy.IsDead);
            Assert.AreEqual(1, _areas.Count);
            Assert.AreSame(enemy, _areas[0].AnchorUnit);
        }

        // ---------- 霜心 ----------

        [Test]
        public void 霜心_对带冰冻层的敌人伤害提高_剑和枪都生效()
        {
            RelicDef def = Relic("relic.frost_heart");
            float bonus = def.GetValue("damageBonus");
            float slashBase = _blade.Damage * _blade.Def.Combo.Stages[0].DamageScale;
            float shotBase = _rifle.Damage * _rifle.Def.Shot.DamageScale;

            // 没有冰冻层:不提高。
            Assert.AreEqual(slashBase, _h.Slash(_h.Enemy()).Damage, 1e-3f);

            CombatUnit chilled = _h.Enemy();
            chilled.Statuses.Apply(StatusIds.Freeze, 1, _h.Player);
            _blade.Combo.Reset();
            Assert.AreEqual(slashBase * (1f + bonus), _h.Slash(chilled).Damage, 1e-3f);

            _h.Hold(_rifle);
            Assert.AreEqual(shotBase * (1f + bonus), _h.Shoot(chilled).Damage, 1e-3f);
            Assert.AreEqual(shotBase, _h.Shoot(_h.Enemy()).Damage, 1e-3f);
        }

        [Test]
        public void 霜心_不提高状态的持续伤害()
        {
            Relic("relic.frost_heart");
            CombatUnit enemy = _h.Enemy();
            enemy.Statuses.Apply(StatusIds.Freeze, 1, _h.Player);
            enemy.Statuses.Apply(StatusIds.Burn, 1, _h.Player);
            List<AfterHitEvent> hits = _h.Capture<AfterHitEvent>();
            StatusDef burn = _h.Build.Content.Statuses.Get(StatusIds.Burn);

            for (int i = 0; i < 60 && hits.Count == 0; i++)
            {
                enemy.Tick(Frame);
            }

            Assert.AreEqual(1, hits.Count);
            Assert.AreEqual(AttackKind.Status, hits[0].Hit.Kind);
            Assert.AreEqual(burn.GetValue("damagePerTick"), hits[0].Result.Damage, 1e-4f);
        }

        // ---------- 顺风符 ----------

        [Test]
        public void 顺风符_击杀后短暂提高移动速度_再次击杀刷新持续时间()
        {
            RelicDef def = Relic("relic.tailwind_charm");
            float boosted = BaseMoveSpeed * (1f + def.GetValue("speedBonus"));
            float duration = def.GetValue("duration");
            List<TimedBuffStartedEvent> started = _h.Capture<TimedBuffStartedEvent>();
            List<TimedBuffEndedEvent> ended = _h.Capture<TimedBuffEndedEvent>();

            Assert.AreEqual(BaseMoveSpeed, _h.Player.Stats.Get(StatIds.MoveSpeed), 1e-4f);
            _h.Hold(_rifle);
            Assert.IsTrue(_h.Shoot(_h.Enemy(1f)).Killed);
            Assert.AreEqual(boosted, _h.Player.Stats.Get(StatIds.MoveSpeed), 1e-3f);
            Assert.AreEqual(1, started.Count);
            Assert.AreSame(def, started[0].Source);
            Assert.AreEqual(duration, started[0].Duration, 1e-6f);

            // 快到时间时再击杀一次:持续时间刷新,加速不叠加。
            _h.Advance(duration - 0.5f);
            Assert.IsTrue(_h.Shoot(_h.Enemy(1f)).Killed);
            Assert.AreEqual(boosted, _h.Player.Stats.Get(StatIds.MoveSpeed), 1e-3f);
            _h.Advance(duration - 0.5f);
            Assert.AreEqual(boosted, _h.Player.Stats.Get(StatIds.MoveSpeed), 1e-3f, "按第二次击杀重新计时");
            Assert.AreEqual(0, ended.Count);

            _h.Advance(1f);
            Assert.AreEqual(BaseMoveSpeed, _h.Player.Stats.Get(StatIds.MoveSpeed), 1e-4f);
            Assert.AreEqual(1, ended.Count);
        }

        // ---------- 针线包 ----------

        [Test]
        public void 针线包_清房时恢复少量生命_不超过生命上限()
        {
            RelicDef def = Relic("relic.sewing_kit");
            float heal = def.GetValue("heal");
            List<UnitHealedEvent> healed = _h.Capture<UnitHealedEvent>();
            _h.Player.SetHealth(50f);

            _h.Bus.Publish(new RoomClearedEvent());

            Assert.AreEqual(50f + heal, _h.Player.Health, 1e-4f);
            Assert.AreEqual(1, healed.Count);
            Assert.AreEqual(heal, healed[0].Amount, 1e-4f);
            Assert.AreSame(def, healed[0].Source);

            _h.Player.SetHealth(_h.Player.MaxHealth - 1f);
            _h.Bus.Publish(new RoomClearedEvent());
            Assert.AreEqual(_h.Player.MaxHealth, _h.Player.Health, 1e-4f);
            Assert.AreEqual(1f, healed[1].Amount, 1e-4f);

            // 平时不回血。
            _h.Player.SetHealth(50f);
            _h.Advance(5f);
            Assert.AreEqual(50f, _h.Player.Health, 1e-4f);
        }

        // ---------- 反击徽记 ----------

        [Test]
        public void 反击徽记_弹反后下一击的加成提高()
        {
            GuardConfig guard = _h.Combat.Config.Guard;
            CombatUnit enemy = _h.Enemy();

            // 没有徽记时的加成。
            Assert.IsTrue(_h.Build.Weapons.BeginSpecial());
            Assert.AreEqual(HitOutcome.Parried, EnemyStrikes(enemy, 10f).Outcome);
            _h.Build.Weapons.EndSpecial();
            Assert.AreEqual(1f + guard.ParryBonus, _h.Player.NextAttackBonus.Multiplier, 1e-5f);
            _h.Advance(guard.ParryBonusDuration + Frame);

            RelicDef def = Relic("relic.riposte_badge");
            Assert.IsTrue(_h.Build.Weapons.BeginSpecial());
            Assert.AreEqual(HitOutcome.Parried, EnemyStrikes(enemy, 10f).Outcome);
            _h.Build.Weapons.EndSpecial();

            float expected = 1f + guard.ParryBonus * def.GetValue("parryBonusScale");
            Assert.AreEqual(expected, _h.Player.NextAttackBonus.Multiplier, 1e-5f);

            // 体现在随后的一击上。
            HitResult hit = _h.Slash(_h.Enemy());
            Assert.IsTrue(hit.EmpoweredByParry);
            Assert.AreEqual(_blade.Damage * _blade.Def.Combo.Stages[0].DamageScale * expected, hit.Damage, 1e-3f);
        }

        // ---------- 凝霜披肩 ----------

        [Test]
        public void 凝霜披肩_受击时给附近的敌人加冰冻层()
        {
            RelicDef def = Relic("relic.rime_cloak");
            int stacks = (int)def.GetValue("freezeStacks");
            CombatUnit attacker = _h.Enemy();
            CombatUnit nearby = _h.Enemy();

            HitResult taken = EnemyStrikes(attacker, 10f);
            Assert.AreEqual(HitOutcome.Damaged, taken.Outcome);

            Assert.AreEqual(1, _areas.Count);
            AreaEffectRequest frost = _areas[0];
            Assert.AreEqual(EffectAnchor.Owner, frost.Anchor, "以玩家为中心");
            Assert.AreEqual(def.GetValue("radius"), frost.Radius, 1e-6f);
            Assert.AreEqual(0f, frost.BaseDamage, 1e-6f);

            float healthBefore = nearby.Health;
            HitResult applied = frost.ApplyTo(nearby);
            Assert.AreEqual(stacks, nearby.Statuses.GetStacks(StatusIds.Freeze));
            Assert.AreEqual(healthBefore, nearby.Health, 1e-4f, "只加冰冻层,不造成伤害");
            Assert.IsFalse(applied.DealtDamage);
            frost.ApplyTo(attacker);
            Assert.AreEqual(stacks, attacker.Statuses.GetStacks(StatusIds.Freeze));
            frost.ApplyTo(_h.Player);
            Assert.AreEqual(0, _h.Player.Statuses.GetStacks(StatusIds.Freeze), "不会冻到自己");
        }

        [Test]
        public void 凝霜披肩_没有受到伤害或只是持续伤害掉血时不触发()
        {
            Relic("relic.rime_cloak");
            CombatUnit attacker = _h.Enemy();

            // 受击保护期间的攻击没有造成伤害。
            EnemyStrikes(attacker, 10f);
            Assert.AreEqual(1, _areas.Count);
            Assert.AreEqual(HitOutcome.PassedThrough, EnemyStrikes(attacker, 10f).Outcome);
            Assert.AreEqual(1, _areas.Count);

            // 燃烧的持续伤害。
            _h.Advance(_h.Player.HurtProtectionDuration + Frame);
            _h.Player.Statuses.Apply(StatusIds.Burn, 1, attacker);
            float before = _h.Player.Health;
            _h.Advance(1.2f);
            Assert.Less(_h.Player.Health, before);
            Assert.AreEqual(1, _areas.Count);
        }

        // ---------- 共鸣 ----------

        private void AcquireTwo(string modId)
        {
            ModDef def = _h.Build.Content.Mods.Get(modId);
            _h.Build.AcquireMod(def);
            _h.Build.AcquireMod(def);
        }

        private float BurnTickDamage()
        {
            CombatUnit enemy = _h.Enemy();
            enemy.Statuses.Apply(StatusIds.Burn, 1, _h.Player);
            List<AfterHitEvent> hits = _h.Capture<AfterHitEvent>();
            for (int i = 0; i < 60 && hits.Count == 0; i++)
            {
                enemy.Tick(Frame);
            }

            Assert.AreEqual(1, hits.Count);
            return hits[0].Result.Damage;
        }

        [Test]
        public void 火焰共鸣_燃烧伤害提高_失去共鸣后恢复()
        {
            TagDef tag = _h.Build.Content.Tags.Get("tag.fire");
            float bonus = tag.Resonances[0].GetValue("burnDamageBonus");
            float tick = _h.Build.Content.Statuses.Get(StatusIds.Burn).GetValue("damagePerTick");
            Assert.AreEqual(tick, BurnTickDamage(), 1e-4f);

            AcquireTwo("mod.ember_core");
            Assert.IsTrue(_h.Build.Resonances.IsActive("tag.fire"));
            Assert.AreEqual(tick * (1f + bonus), BurnTickDamage(), 1e-4f);

            // 只提高燃烧:直接伤害不变。
            Assert.AreEqual(_blade.Damage * _blade.Def.Combo.Stages[0].DamageScale, _h.Slash(_h.Enemy()).Damage, 1e-3f);

            // 把储备塞满后丢弃一个火焰模组,持有数回到 1 件:共鸣立即失效。
            _h.GiveMod("mod.pierce");
            _h.GiveMod("mod.pierce");
            _h.Build.EnemiesAlive = true;
            _h.Acquire("mod.pierce").Pending.Replace(_h.Build.Mods.Reserve[0]);
            Assert.IsFalse(_h.Build.Resonances.IsActive("tag.fire"));
            Assert.AreEqual(tick, BurnTickDamage(), 1e-4f);
        }

        [Test]
        public void 冰霜共鸣_冻结时间延长()
        {
            TagDef tag = _h.Build.Content.Tags.Get("tag.frost");
            float bonus = tag.Resonances[0].GetValue("freezeDurationBonus");
            StatusDef freeze = _h.Build.Content.Statuses.Get(StatusIds.Freeze);
            List<UnitFrozenEvent> frozen = _h.Capture<UnitFrozenEvent>();

            _h.Enemy().Statuses.Apply(StatusIds.Freeze, freeze.MaxStacks, _h.Player);
            Assert.AreEqual(freeze.GetValue("freezeDuration"), frozen[0].Duration, 1e-4f);

            AcquireTwo("mod.frost_pattern");
            Assert.IsTrue(_h.Build.Resonances.IsActive("tag.frost"));
            _h.Enemy().Statuses.Apply(StatusIds.Freeze, freeze.MaxStacks, _h.Player);

            Assert.AreEqual(freeze.GetValue("freezeDuration") * (1f + bonus), frozen[1].Duration, 1e-4f);
        }

        [Test]
        public void 疾风共鸣_移动速度提高_闪避冷却缩短()
        {
            TagDef tag = _h.Build.Content.Tags.Get("tag.wind");
            float speed = tag.Resonances[0].GetValue("moveSpeedBonus");
            float dodge = tag.Resonances[0].GetValue("dodgeCooldownReduction");
            float baseCooldown = _h.Combat.Config.Dodge.Cooldown;

            AcquireTwo("mod.pierce");
            Assert.IsTrue(_h.Build.Resonances.IsActive("tag.wind"));

            Assert.AreEqual(BaseMoveSpeed * (1f + speed), _h.Player.Stats.Get(StatIds.MoveSpeed), 1e-4f);
            Assert.AreEqual(DodgeResult.Started, _h.Player.Dodge.TryStart());
            Assert.AreEqual(baseCooldown * (1f - dodge), _h.Player.Dodge.Cooldown.Remaining, 1e-4f);
            Assert.Greater(_h.Player.Dodge.Cooldown.Remaining, _h.Combat.Config.Dodge.Duration, "缩短后的冷却仍然长于闪避动作本身");
        }

        [Test]
        public void 带两个标签的轻量模组同时计入冰霜和疾风()
        {
            _h.GiveMod("mod.lightweight");
            _h.GiveMod("mod.frost_pattern");
            _h.GiveMod("mod.split");

            Assert.IsTrue(_h.Build.Resonances.IsActive("tag.frost"));
            Assert.IsTrue(_h.Build.Resonances.IsActive("tag.wind"));
            Assert.IsFalse(_h.Build.Resonances.IsActive("tag.fire"));
        }
    }
}
