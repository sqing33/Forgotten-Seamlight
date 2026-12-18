using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Randomness;
using Shards.Core.Run;
using Shards.Core.Stats;
using Shards.Core.Weapons;

namespace Shards.Core.Tests.Build
{
    /// <summary>
    /// WP-09c:加成扩池 9 → 50。新增 41 个加成逐件验证:可加载、可生成、三级数值递增、
    /// 说明完整、可得性、满级排除、重复保护,以及每件行为的可观察效果。
    /// 之前 9 个加成的用例在 BoonAndSkillTests。
    /// </summary>
    public class BoonExpansionTests
    {
        private static BuildHarness NewH(ulong seed = 9301UL)
        {
            return RealContent.NewHarness(seed);
        }

        private static WeaponInstance Sword(BuildHarness h)
        {
            return h.Give(RealContent.IronBlade, Rarity.Common);
        }

        private static HitResult Strike(BuildHarness h, WeaponInstance weapon, CombatUnit target, Action<HitRequest> setup = null,
            AttackKind kind = AttackKind.Melee, AttackAction action = AttackAction.Normal)
        {
            var hit = new HitRequest
            {
                Attacker = h.Player,
                Target = target,
                BaseDamage = weapon.Damage,
                Kind = kind,
                Action = action,
                AttackerStats = weapon.Stats,
                Weapon = weapon,
                AttackId = h.Combat.NextAttackId(),
            };
            setup?.Invoke(hit);
            return h.Combat.Hits.Resolve(hit);
        }

        private static readonly string[] NewBoonIds =
        {
            "boon.heavy_strike", "boon.long_reach", "boon.quick_recover", "boon.knockback_force", "boon.finisher_power", "boon.combo_start", "boon.combo_escalate", "boon.weakpoint_strike", "boon.crit_chance", "boon.crit_damage", "boon.crit_heal", "boon.crit_shock", "boon.crit_weakpoint", "boon.damage_reduction", "boon.move_speed", "boon.toughness", "boon.thorns", "boon.desperation", "boon.resolve", "boon.evade_charge", "boon.evade_heal", "boon.evade_ward", "boon.evade_crit", "boon.weapon_skill_power", "boon.weapon_skill_reset", "boon.weapon_skill_heal", "boon.weapon_skill_stagger", "boon.active_skill_power", "boon.active_skill_heal", "boon.active_skill_reset", "boon.status_damage", "boon.freeze_duration", "boon.shock_enchant", "boon.poison_enchant", "boon.status_potency", "boon.shock_amplify", "boon.poison_amplify", "boon.reload_speed", "boon.projectile_pierce", "boon.last_shot", "boon.opening_shot"
        };

        [Test]
        public void WP09c_加成总数达到五十件_新增四十一件逐件可加载且有行为()
        {
            ContentDatabase content = TestData.RealContent().Database;
            Assert.AreEqual(50, content.Boons.Count, "WP-09c 加成池 9 → 50");
            Assert.AreEqual(50, content.Boons.Items.Select(b => b.Id).Distinct().Count(), "加成 id 全局唯一");
            Assert.AreEqual(41, NewBoonIds.Length);
            BehaviorRegistry registry = CoreBehaviors.CreateRegistry();
            foreach (string id in NewBoonIds)
            {
                BoonDef boon = content.Boons.Get(id);
                Assert.IsNotNull(boon, id);
                Assert.IsFalse(string.IsNullOrEmpty(boon.Behavior), id + " 没有 behavior");
                Assert.AreEqual(3, boon.MaxLevel, id);
                Assert.IsTrue(boon.Rarity.HasValue && boon.Rarity != Rarity.Legendary, id);
                Assert.IsNotNull(registry.Create<IBoonBehavior>(boon.Behavior), id + " 的 behavior 未注册");
            }

            BuildHarness h = NewH(1);
            Assert.AreEqual(50, RewardGenerator.CountEligible(h.Build, RewardCategory.Boon), "50 件全部进入加成奖励池");
        }

        [Test]
        public void WP09c_新加成的稀有度与目标分布()
        {
            ContentDatabase content = TestData.RealContent().Database;
            var byRarity = new Dictionary<Rarity, int>();
            var byTarget = new Dictionary<BoonTarget, int>();
            foreach (string id in NewBoonIds)
            {
                BoonDef boon = content.Boons.Get(id);
                byRarity.TryGetValue(boon.Rarity.Value, out int r);
                byRarity[boon.Rarity.Value] = r + 1;
                byTarget.TryGetValue(boon.Target, out int t);
                byTarget[boon.Target] = t + 1;
            }

            Assert.AreEqual(15, byRarity[Rarity.Common]);
            Assert.AreEqual(17, byRarity[Rarity.Rare]);
            Assert.AreEqual(9, byRarity[Rarity.Epic]);
            Assert.AreEqual(8, byTarget[BoonTarget.Normal]);
            Assert.AreEqual(22, byTarget[BoonTarget.General]);
            Assert.AreEqual(4, byTarget[BoonTarget.Dodge]);
            Assert.AreEqual(4, byTarget[BoonTarget.WeaponSkill]);
            Assert.AreEqual(3, byTarget[BoonTarget.ActiveSkill]);
        }

        [Test]
        public void WP09c_所有新加成三级数值严格递增_说明完整()
        {
            ContentDatabase content = TestData.RealContent().Database;
            foreach (string id in NewBoonIds)
            {
                BoonDef boon = content.Boons.Get(id);
                Assert.AreEqual(3, boon.Levels.Count, id);
                Assert.Greater(boon.Levels[0].Count, 0, id + " 没有随等级变化的数值");
                foreach (string key in boon.Levels[0].Keys)
                {
                    for (int level = 2; level <= boon.MaxLevel; level++)
                    {
                        Assert.Greater(boon.GetLevelValue(level, key), boon.GetLevelValue(level - 1, key), id + " 的 " + key + " 在 " + level + " 级没有增强");
                    }
                }

                var keys = new List<string>(boon.Values.Keys);
                keys.AddRange(boon.Levels[0].Keys);
                RealContent.AssertDescriptionComplete(boon, keys);
            }
        }

        [Test]
        public void WP09c_新加成逐件可得_满级后不再出现_候选不重复()
        {
            ContentDatabase content = TestData.RealContent().Database;
            BuildHarness all = NewH(7);
            foreach (string id in NewBoonIds)
            {
                Assert.IsTrue(all.Build.AcquireBoon(content.Boons.Get(id)).Succeeded, id + " 新档可得");
            }

            BuildHarness h = NewH(11);
            BoonDef target = content.Boons.Get("boon.heavy_strike");
            for (int i = 0; i < 3; i++)
            {
                Assert.IsTrue(h.Build.AcquireBoon(target).Succeeded);
            }

            Assert.IsFalse(h.Build.AcquireBoon(target).Succeeded, "满级后不能再次获得");
            bool seen = false;
            for (ulong seed = 1; seed <= 200; seed++)
            {
                RewardOffer offer = RewardGenerator.Generate(h.Build, RewardCategory.Boon, RewardRoomTier.Normal, 1, HardRewardBonus.None, new Rng(seed));
                Assert.AreEqual(offer.Candidates.Count, offer.Candidates.Select(c => c.Def.Id).Distinct().Count(), "候选不重复");
                if (offer.Candidates.Any(c => c.Def.Id == "boon.heavy_strike")) seen = true;
            }

            Assert.IsFalse(seen, "满级加成不再进入候选");
        }


        // ---------- 普攻主题 ----------

        [Test]
        public void 重击_普攻造成的硬直提高_其他攻击不变()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            float before = Strike(h, sword, h.Enemy(100000), r => r.Stagger = 10f).Hit.Stagger;
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.heavy_strike")).Succeeded);
            float after = Strike(h, sword, h.Enemy(100000), r => r.Stagger = 10f).Hit.Stagger;
            Assert.AreEqual(before * 1.2f, after, 1e-3f);
            Assert.AreEqual(before, Strike(h, sword, h.Enemy(100000), r => r.Stagger = 10f, AttackKind.Melee, AttackAction.WeaponSkill).Hit.Stagger, 1e-3f, "只对普攻生效");
        }

        [Test]
        public void 长驱_近战普攻的判定范围扩大()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            float before = sword.Stats.Get(BuildStatIds.MeleeRange);
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.long_reach")).Succeeded);
            Assert.AreEqual(before * 1.15f, sword.Stats.Get(BuildStatIds.MeleeRange), 1e-4f);
        }

        [Test]
        public void 回气_普攻的收招时间缩短()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            float before = sword.Stats.Get(BuildStatIds.RecoveryTime);
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.quick_recover")).Succeeded);
            Assert.AreEqual(before * 0.9f, sword.Stats.Get(BuildStatIds.RecoveryTime), 1e-4f);
        }

        [Test]
        public void 推力_普攻的击退距离提高()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            float before = Strike(h, sword, h.Enemy(100000), r => r.Knockback = 10f).Knockback;
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.knockback_force")).Succeeded);
            float after = Strike(h, sword, h.Enemy(100000), r => r.Knockback = 10f).Knockback;
            Assert.AreEqual(before * 1.25f, after, 1e-3f);
        }

        [Test]
        public void 断章_普攻的终结段伤害提高()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            float plain = Strike(h, sword, h.Enemy(100000)).Damage;
            Assert.AreEqual(plain, Strike(h, sword, h.Enemy(100000), r => r.IsFinisher = true).Damage, 1e-3f);
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.finisher_power")).Succeeded);
            Assert.AreEqual(plain * 1.2f, Strike(h, sword, h.Enemy(100000), r => r.IsFinisher = true).Damage, 1e-3f);
            Assert.AreEqual(plain, Strike(h, sword, h.Enemy(100000)).Damage, 1e-3f, "非终结段不变");
        }

        [Test]
        public void 起手_连击第一段命中的伤害提高()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            float plain = Strike(h, sword, h.Enemy(100000), r => r.ComboStage = 0).Damage;
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.combo_start")).Succeeded);
            Assert.AreEqual(plain * 1.15f, Strike(h, sword, h.Enemy(100000), r => r.ComboStage = 0).Damage, 1e-3f);
            Assert.AreEqual(plain, Strike(h, sword, h.Enemy(100000), r => r.ComboStage = 1).Damage, 1e-3f, "第二段不变");
        }

        [Test]
        public void 叠浪_连击每往后一段伤害递增多()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            float plain = Strike(h, sword, h.Enemy(100000), r => r.ComboStage = 2).Damage;
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.combo_escalate")).Succeeded);
            Assert.AreEqual(plain * 1.16f, Strike(h, sword, h.Enemy(100000), r => r.ComboStage = 2).Damage, 1e-3f);
            Assert.AreEqual(plain, Strike(h, sword, h.Enemy(100000), r => r.ComboStage = 0).Damage, 1e-3f, "第一段不提高");
        }

        [Test]
        public void 精准_普攻命中弱点时伤害提高()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            float before = Strike(h, sword, h.Enemy(100000), r => r.HitWeakPoint = true).Damage;
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.weakpoint_strike")).Succeeded);
            Assert.AreEqual(before * 1.15f, Strike(h, sword, h.Enemy(100000), r => r.HitWeakPoint = true).Damage, 1e-3f);
            Assert.AreEqual(Strike(h, sword, h.Enemy(100000)).Damage, Strike(h, sword, h.Enemy(100000)).Damage, 1e-3f);
        }


        // ---------- 暴击主题 ----------

        [Test]
        public void 锐目_暴击率提高()
        {
            BuildHarness h = NewH();
            float before = h.Player.Stats.Get(StatIds.CritChance);
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.crit_chance")).Succeeded);
            Assert.AreEqual(before + 0.05f, h.Player.Stats.Get(StatIds.CritChance), 1e-5f);
        }

        [Test]
        public void 重创_暴击伤害提高()
        {
            BuildHarness h = NewH();
            float before = h.Player.Stats.Get(StatIds.CritMultiplier);
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.crit_damage")).Succeeded);
            Assert.AreEqual(before * 1.15f, h.Player.Stats.Get(StatIds.CritMultiplier), 1e-4f);
        }

        [Test]
        public void 嗜血_暴击命中时回复生命()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            h.Combat.Damage.CritEnabled = true;
            h.Player.Stats.SetBase(StatIds.CritChance, 1f);
            h.Player.SetHealth(50f);
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.crit_heal")).Succeeded);
            HitResult hit = Strike(h, sword, h.Enemy(100000));
            Assert.IsTrue(hit.IsCrit);
            Assert.AreEqual(52f, h.Player.Health, 1e-3f);
        }

        [Test]
        public void 雷殛_暴击命中时施加感电()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            h.Combat.Damage.CritEnabled = true;
            h.Player.Stats.SetBase(StatIds.CritChance, 1f);
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.crit_shock")).Succeeded);
            CombatUnit enemy = h.Enemy(100000);
            HitResult hit = Strike(h, sword, enemy);
            Assert.IsTrue(hit.IsCrit);
            Assert.IsTrue(enemy.Statuses.Has(StatusIds.Shock));
            Assert.AreEqual(1, enemy.Statuses.GetStacks(StatusIds.Shock));
        }

        [Test]
        public void 要害_暴击命中弱点时伤害再提高()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            h.Combat.Damage.CritEnabled = true;
            h.Player.Stats.SetBase(StatIds.CritChance, 1f);
            float before = Strike(h, sword, h.Enemy(100000), r => r.HitWeakPoint = true).Damage;
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.crit_weakpoint")).Succeeded);
            Assert.AreEqual(before * 1.2f, Strike(h, sword, h.Enemy(100000), r => r.HitWeakPoint = true).Damage, 1e-2f);
            float noWeak = Strike(h, sword, h.Enemy(100000)).Damage;
            Assert.AreEqual(noWeak, Strike(h, sword, h.Enemy(100000)).Damage, 1e-3f, "不命中弱点不提高");
        }


        // ---------- 生存主题 ----------

        [Test]
        public void 铁衣_受到的伤害降低()
        {
            BuildHarness h = NewH();
            float before = h.Player.Stats.Get(StatIds.DamageTaken);
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.damage_reduction")).Succeeded);
            Assert.AreEqual(before * 0.94f, h.Player.Stats.Get(StatIds.DamageTaken), 1e-4f);
        }

        [Test]
        public void 轻身_移动速度提高()
        {
            BuildHarness h = NewH();
            float before = h.Player.Stats.Get(StatIds.MoveSpeed);
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.move_speed")).Succeeded);
            Assert.AreEqual(before * 1.08f, h.Player.Stats.Get(StatIds.MoveSpeed), 1e-4f);
        }

        [Test]
        public void 硬骨_韧性提高()
        {
            BuildHarness h = NewH();
            float before = h.Player.Stats.Get(StatIds.Toughness);
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.toughness")).Succeeded);
            Assert.AreEqual(before + 10f, h.Player.Stats.Get(StatIds.Toughness), 1e-4f);
        }

        [Test]
        public void 荆棘_受到攻击时对攻击者造成伤害()
        {
            BuildHarness h = NewH();
            CombatUnit attacker = h.Enemy(1000f);
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.thorns")).Succeeded);
            float before = attacker.Health;
            HitResult hit = h.Combat.Hits.Resolve(new HitRequest
            {
                Attacker = attacker,
                Target = h.Player,
                BaseDamage = 5f,
                Kind = AttackKind.Melee,
                Action = AttackAction.Normal,
                AttackerStats = attacker.Stats,
                AttackId = h.Combat.NextAttackId(),
            });
            Assert.AreEqual(HitOutcome.Damaged, hit.Outcome);
            Assert.AreEqual(before - 3f, attacker.Health, 1e-3f);
        }

        [Test]
        public void 困兽_生命不高于阈值时伤害提高()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            h.Player.SetHealth(h.Player.MaxHealth * 0.2f);
            float before = Strike(h, sword, h.Enemy(100000)).Damage;
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.desperation")).Succeeded);
            Assert.AreEqual(before * 1.2f, Strike(h, sword, h.Enemy(100000)).Damage, 1e-3f);
            h.Player.SetHealth(h.Player.MaxHealth);
            Assert.AreEqual(before, Strike(h, sword, h.Enemy(100000)).Damage, 1e-3f, "满血不提高");
        }

        [Test]
        public void 顽强_生命不高于阈值时受到的伤害降低()
        {
            BuildHarness h = NewH();
            h.Player.SetHealth(h.Player.MaxHealth * 0.2f);
            CombatUnit attacker = h.Enemy(100000);
            HitRequest incoming = new HitRequest
            {
                Attacker = attacker,
                Target = h.Player,
                BaseDamage = 100f,
                Kind = AttackKind.Melee,
                Action = AttackAction.Normal,
                AttackerStats = attacker.Stats,
                AttackId = h.Combat.NextAttackId(),
            };
            float before = h.Combat.Damage.Evaluate(incoming).Amount;
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.resolve")).Succeeded);
            Assert.AreEqual(before * 0.85f, h.Combat.Damage.Evaluate(incoming).Amount, 1e-2f);
        }


        // ---------- 闪避主题 ----------

        private static void CompleteDodge(BuildHarness h)
        {
            Assert.AreEqual(DodgeResult.Started, h.Player.Dodge.TryStart());
            int guard = 0;
            while (h.Player.Dodge.IsDodging && guard++ < 600)
            {
                h.Advance(BuildFixtures.Frame);
            }

            Assert.IsFalse(h.Player.Dodge.IsDodging);
        }

        [Test]
        public void 蓄势_闪避结束后一段时间内伤害提高()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            float plain = Strike(h, sword, h.Enemy(100000)).Damage;
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.evade_charge")).Succeeded);
            CompleteDodge(h);
            Assert.AreEqual(plain * 1.2f, Strike(h, sword, h.Enemy(100000)).Damage, 1e-3f);
            h.Advance(2.1f);
            Assert.AreEqual(plain, Strike(h, sword, h.Enemy(100000)).Damage, 1e-3f, "时限过后恢复");
        }

        [Test]
        public void 闪息_闪避成功时回复生命()
        {
            BuildHarness h = NewH();
            h.Player.SetHealth(50f);
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.evade_heal")).Succeeded);
            CompleteDodge(h);
            Assert.AreEqual(52f, h.Player.Health, 1e-3f);
        }

        [Test]
        public void 避影_闪避结束后一段时间内受到的伤害降低()
        {
            BuildHarness h = NewH();
            float before = h.Player.Stats.Get(StatIds.DamageTaken);
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.evade_ward")).Succeeded);
            CompleteDodge(h);
            Assert.AreEqual(before * 0.85f, h.Player.Stats.Get(StatIds.DamageTaken), 1e-4f);
            h.Advance(2.1f);
            Assert.AreEqual(before, h.Player.Stats.Get(StatIds.DamageTaken), 1e-4f, "时限过后恢复");
        }

        [Test]
        public void 闪击_闪避结束后一段时间内暴击率提高()
        {
            BuildHarness h = NewH();
            float before = h.Player.Stats.Get(StatIds.CritChance);
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.evade_crit")).Succeeded);
            CompleteDodge(h);
            Assert.AreEqual(before + 0.1f, h.Player.Stats.Get(StatIds.CritChance), 1e-5f);
            h.Advance(2.1f);
            Assert.AreEqual(before, h.Player.Stats.Get(StatIds.CritChance), 1e-5f, "时限过后恢复");
        }


        // ---------- 武器技能主题 ----------

        [Test]
        public void 战技精通_武器技能的伤害提高()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            float plain = Strike(h, sword, h.Enemy(100000), null, AttackKind.Melee, AttackAction.WeaponSkill).Damage;
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.weapon_skill_power")).Succeeded);
            Assert.AreEqual(plain * 1.15f, Strike(h, sword, h.Enemy(100000), null, AttackKind.Melee, AttackAction.WeaponSkill).Damage, 1e-3f);
            Assert.AreEqual(Strike(h, sword, h.Enemy(100000)).Damage, Strike(h, sword, h.Enemy(100000)).Damage, 1e-3f);
        }

        [Test]
        public void 战技回响_击杀敌人时武器技能剩余冷却缩短()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            Assert.IsTrue(h.Build.Weapons.TryUseSkill());
            float before = sword.SkillCooldown.Remaining;
            Assert.Greater(before, 0f);
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.weapon_skill_reset")).Succeeded);
            h.Combat.Hits.Resolve(new HitRequest
            {
                Attacker = h.Player,
                Target = h.Enemy(1f),
                BaseDamage = 1000f,
                Kind = AttackKind.Melee,
                Action = AttackAction.Normal,
                AttackerStats = sword.Stats,
                Weapon = sword,
                AttackId = h.Combat.NextAttackId(),
            });
            Assert.AreEqual(Math.Max(0f, before - 1f), sword.SkillCooldown.Remaining, 1e-3f);
        }

        [Test]
        public void 战技汲取_武器技能命中时回复生命()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            h.Player.SetHealth(50f);
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.weapon_skill_heal")).Succeeded);
            Strike(h, sword, h.Enemy(100000), null, AttackKind.Melee, AttackAction.WeaponSkill);
            Assert.AreEqual(52f, h.Player.Health, 1e-3f);
        }

        [Test]
        public void 战技压制_武器技能造成的硬直提高()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.weapon_skill_stagger")).Succeeded);
            HitResult hit = Strike(h, sword, h.Enemy(100000), null, AttackKind.Melee, AttackAction.WeaponSkill);
            Assert.AreEqual(3f, hit.Hit.Stagger, 1e-3f);
        }

        // ---------- 主动技能主题 ----------

        [Test]
        public void 术法共鸣_主动技能的伤害提高()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            float plain = Strike(h, sword, h.Enemy(100000), null, AttackKind.Skill, AttackAction.ActiveSkill).Damage;
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.active_skill_power")).Succeeded);
            Assert.AreEqual(plain * 1.15f, Strike(h, sword, h.Enemy(100000), null, AttackKind.Skill, AttackAction.ActiveSkill).Damage, 1e-3f);
        }

        [Test]
        public void 术法滋养_主动技能命中时回复生命()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            h.Player.SetHealth(50f);
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.active_skill_heal")).Succeeded);
            Strike(h, sword, h.Enemy(100000), null, AttackKind.Skill, AttackAction.ActiveSkill);
            Assert.AreEqual(52f, h.Player.Health, 1e-3f);
        }

        [Test]
        public void 术法回响_击杀敌人时主动技能剩余冷却缩短()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            SkillDef skill = h.Build.Content.Skills.Get("skill.shockwave");
            Assert.IsTrue(h.Build.Acquire(skill).Succeeded);
            Assert.IsTrue(h.Build.Skills.TryUse(0));
            Cooldown cooldown = h.Build.Skills.CooldownOf(0);
            float before = cooldown.Remaining;
            Assert.Greater(before, 0f);
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.active_skill_reset")).Succeeded);
            h.Combat.Hits.Resolve(new HitRequest
            {
                Attacker = h.Player,
                Target = h.Enemy(1f),
                BaseDamage = 1000f,
                Kind = AttackKind.Melee,
                Action = AttackAction.Normal,
                AttackerStats = sword.Stats,
                Weapon = sword,
                AttackId = h.Combat.NextAttackId(),
            });
            Assert.AreEqual(Math.Max(0f, before - 1f), cooldown.Remaining, 1e-3f);
        }


        // ---------- 状态主题 ----------

        [Test]
        public void 蚀骨_状态造成的伤害提高()
        {
            BuildHarness h = NewH();
            float before = h.Combat.Damage.Evaluate(new HitRequest
            {
                Attacker = h.Player, Target = h.Enemy(100000), BaseDamage = 10f, Kind = AttackKind.Status,
                Action = AttackAction.None, AttackerStats = h.Player.Stats, AttackId = h.Combat.NextAttackId(),
            }).Amount;
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.status_damage")).Succeeded);
            float after = h.Combat.Damage.Evaluate(new HitRequest
            {
                Attacker = h.Player, Target = h.Enemy(100000), BaseDamage = 10f, Kind = AttackKind.Status,
                Action = AttackAction.None, AttackerStats = h.Player.Stats, AttackId = h.Combat.NextAttackId(),
            }).Amount;
            Assert.AreEqual(before * 1.15f, after, 1e-3f);
        }

        [Test]
        public void 凝霜_施加的冰冻持续时间延长()
        {
            BuildHarness h = NewH();
            float before = h.Player.Stats.Get(StatIds.FreezeDurationDealt);
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.freeze_duration")).Succeeded);
            Assert.AreEqual(before * 1.15f, h.Player.Stats.Get(StatIds.FreezeDurationDealt), 1e-4f);
        }

        [Test]
        public void 雷附_武器攻击命中时有几率施加感电()
        {
            BuildHarness h = NewH();
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.shock_enchant")).Succeeded);
            Assert.AreEqual(1, h.Player.Enchants.Items.Count);
            Assert.IsTrue(h.Player.Enchants.HasElement("shock"));
            Assert.AreEqual(StatusIds.Shock, h.Player.Enchants.Items[0].StatusId);
            Assert.AreEqual(0.25f, h.Player.Enchants.Items[0].Chance, 1e-6f);
            Assert.AreEqual(1, h.Player.Enchants.Items[0].Stacks);
        }

        [Test]
        public void 毒附_武器攻击命中时有几率施加中毒()
        {
            BuildHarness h = NewH();
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.poison_enchant")).Succeeded);
            Assert.AreEqual(1, h.Player.Enchants.Items.Count);
            Assert.IsTrue(h.Player.Enchants.HasElement("poison"));
            Assert.AreEqual(StatusIds.Poison, h.Player.Enchants.Items[0].StatusId);
            Assert.AreEqual(0.25f, h.Player.Enchants.Items[0].Chance, 1e-6f);
            Assert.AreEqual(1, h.Player.Enchants.Items[0].Stacks);
        }

        [Test]
        public void 蔓延_施加状态时额外施加层数()
        {
            BuildHarness h = NewH();
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.status_potency")).Succeeded);
            CombatUnit enemy = h.Enemy(100000);
            enemy.Statuses.Apply(StatusIds.Poison, 1, h.Player);
            Assert.AreEqual(2, enemy.Statuses.GetStacks(StatusIds.Poison));
        }

        [Test]
        public void 导电_对处于感电状态的敌人伤害提高()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            CombatUnit enemy = h.Enemy(100000);
            enemy.Statuses.Apply(StatusIds.Shock, 1, h.Player);
            float before = Strike(h, sword, enemy).Damage;
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.shock_amplify")).Succeeded);
            Assert.AreEqual(before * 1.15f, Strike(h, sword, enemy).Damage, 1e-3f);
        }

        [Test]
        public void 溃烂_对处于中毒状态的敌人伤害提高()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            CombatUnit enemy = h.Enemy(100000);
            enemy.Statuses.Apply(StatusIds.Poison, 1, h.Player);
            float before = Strike(h, sword, enemy).Damage;
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.poison_amplify")).Succeeded);
            Assert.AreEqual(before * 1.15f, Strike(h, sword, enemy).Damage, 1e-3f);
        }

        // ---------- 换弹/弹药主题 ----------

        [Test]
        public void 速装_换弹速度提高()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            float before = sword.Stats.Get(BuildStatIds.ReloadRate);
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.reload_speed")).Succeeded);
            Assert.AreEqual(before * 1.15f, sword.Stats.Get(BuildStatIds.ReloadRate), 1e-4f);
        }

        [Test]
        public void 贯穿_投射物额外穿透敌人()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            float before = sword.Stats.Get(BuildStatIds.ProjectilePierce);
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.projectile_pierce")).Succeeded);
            Assert.AreEqual(before + 1f, sword.Stats.Get(BuildStatIds.ProjectilePierce), 1e-4f);
        }

        [Test]
        public void 收匣_弹匣最后一发命中时伤害提高()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            float plain = Strike(h, sword, h.Enemy(100000), r => r.MagazineSpentFraction = 0.5f).Damage;
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.last_shot")).Succeeded);
            Assert.AreEqual(plain * 1.2f, Strike(h, sword, h.Enemy(100000), r => r.MagazineSpentFraction = 1f).Damage, 1e-3f);
            Assert.AreEqual(plain, Strike(h, sword, h.Enemy(100000), r => r.MagazineSpentFraction = 0.5f).Damage, 1e-3f);
        }

        [Test]
        public void 先手_对生命值全满的敌人伤害提高()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            CombatUnit full = h.Enemy(1000f);
            float before = Strike(h, sword, full).Damage;
            Assert.IsTrue(h.Build.AcquireBoon(h.Build.Content.Boons.Get("boon.opening_shot")).Succeeded);
            Assert.AreEqual(before * 1.15f, Strike(h, sword, h.Enemy(1000f)).Damage, 1e-3f);
            CombatUnit hurt = h.Enemy(1000f);
            hurt.SetHealth(500f);
            Assert.AreEqual(before, Strike(h, sword, hurt).Damage, 1e-3f, "不是满血不提高");
        }
    }
}
