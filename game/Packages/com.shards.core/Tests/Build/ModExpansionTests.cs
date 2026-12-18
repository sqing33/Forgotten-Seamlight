using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Stats;
using Shards.Core.Weapons;

namespace Shards.Core.Tests.Build
{
    /// <summary>
    /// WP-09a:模组扩池 6 → 40。逐件验证新增 34 个模组可加载、可生成、
    /// 行为有可观察结果且卸下后恢复(效果实测)。之前 6 个模组的用例在 ContentItemTests / ModCastingTests。
    /// </summary>
    public class ModExpansionTests
    {
        private static BuildHarness NewH(ulong seed = 9001UL) => RealContent.NewHarness(seed);

        private static WeaponInstance Sword(BuildHarness h) => h.Give("weapon.iron_blade", Rarity.Common);
        private static WeaponInstance Rifle(BuildHarness h) => h.Give("weapon.rifle", Rarity.Common);
        private static WeaponInstance Staff(BuildHarness h) => h.Give("weapon.ember_staff", Rarity.Common);

        private static HitRequest Request(BuildHarness h, WeaponInstance weapon, CombatUnit target, AttackKind kind, AttackAction action = AttackAction.Normal)
        {
            return new HitRequest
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
        }

        private static HitResult Strike(BuildHarness h, WeaponInstance weapon, CombatUnit target, Action<HitRequest> setup = null,
            AttackKind kind = AttackKind.Melee, AttackAction action = AttackAction.Normal)
        {
            HitRequest hit = Request(h, weapon, target, kind, action);
            setup?.Invoke(hit);
            return h.Combat.Hits.Resolve(hit);
        }

        private static readonly string[] NewModIds =
        {
            "mod.executioner", "mod.finisher_force", "mod.breaker", "mod.hunter_mark", "mod.kill_spree",
            "mod.shock_arc", "mod.poison_coat", "mod.frostbite", "mod.ignite", "mod.vulnerable",
            "mod.septic_burst", "mod.static_chain", "mod.corrosive", "mod.crit_edge", "mod.crit_amp",
            "mod.weakpoint_mastery", "mod.crit_frostbite", "mod.crit_shock", "mod.aegis_plate", "mod.bulwark",
            "mod.thorns", "mod.parry_charge", "mod.last_breath", "mod.pain_tolerance", "mod.stout",
            "mod.blood_feast", "mod.dodge_recovery", "mod.evade_charge", "mod.reload_master", "mod.skill_haste",
            "mod.mind_focus", "mod.specialist", "mod.arc_wave", "mod.shockwave_edge",
        };

        [Test]
        public void WP09a_模组总数达到四十件_新增三十四件逐件可加载且有行为()
        {
            ContentDatabase content = TestData.RealContent().Database;
            Assert.AreEqual(40, content.Mods.Count, "WP-09a 模组池 6 → 40");
            Assert.AreEqual(40, content.Mods.Items.Select(m => m.Id).Distinct().Count(), "模组 id 全局唯一");
            Assert.AreEqual(34, NewModIds.Length);
            foreach (string id in NewModIds)
            {
                ModDef mod = content.Mods.Get(id);
                Assert.IsNotNull(mod, id);
                Assert.IsFalse(string.IsNullOrEmpty(mod.Behavior), id + " 没有 behavior");
                Assert.That(mod.Tags.Count, Is.InRange(1, 2), id);
                Assert.IsTrue(mod.Rarity.HasValue && mod.Rarity != Rarity.Legendary, id);
            }

            BehaviorRegistry registry = CoreBehaviors.CreateRegistry();
            foreach (ModDef mod in content.Mods.Items)
            {
                IModBehavior behavior = registry.Create<IModBehavior>(mod.Behavior);
                Assert.IsNotNull(behavior, mod.Id + " 的 behavior 未注册");
            }
        }

        [Test]
        public void WP09a_新模组的稀有度与标签分布()
        {
            ContentDatabase content = TestData.RealContent().Database;
            var byRarity = new Dictionary<Rarity, int>();
            var byTag = new Dictionary<string, int>();
            foreach (string id in NewModIds)
            {
                ModDef mod = content.Mods.Get(id);
                byRarity.TryGetValue(mod.Rarity.Value, out int r);
                byRarity[mod.Rarity.Value] = r + 1;
                foreach (string tag in mod.Tags)
                {
                    byTag.TryGetValue(tag, out int t);
                    byTag[tag] = t + 1;
                }
            }

            Assert.AreEqual(13, byRarity[Rarity.Common]);
            Assert.AreEqual(15, byRarity[Rarity.Rare]);
            Assert.AreEqual(6, byRarity[Rarity.Epic]);
            Assert.AreEqual(10, byTag["tag.fire"]);
            Assert.AreEqual(15, byTag["tag.wind"]);
            Assert.AreEqual(9, byTag["tag.frost"]);
        }

        [Test]
        public void 处决_对低血敌增伤_对健康敌不变()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            h.GiveModOn("mod.executioner", sword);
            CombatUnit low = h.Enemy(100f);
            low.SetHealth(20f);
            Assert.AreEqual(sword.Damage * 1.4f, Strike(h, sword, low).Damage, 1e-3f);
            Assert.AreEqual(sword.Damage, Strike(h, sword, h.Enemy(100f)).Damage, 1e-3f);
        }

        [Test]
        public void 终势_近战终结段与远程最后一发增伤_施法常驻增伤()
        {
            BuildHarness hm = NewH();
            WeaponInstance sword = Sword(hm);
            hm.GiveModOn("mod.finisher_force", sword);
            Assert.AreEqual(sword.Damage * 1.35f, Strike(hm, sword, hm.Enemy(1000f), r => r.IsFinisher = true).Damage, 1e-3f);
            Assert.AreEqual(sword.Damage, Strike(hm, sword, hm.Enemy(1000f)).Damage, 1e-3f);

            BuildHarness hr = NewH();
            WeaponInstance rifle = Rifle(hr);
            hr.GiveModOn("mod.finisher_force", rifle);
            Assert.AreEqual(rifle.Damage * 1.35f, Strike(hr, rifle, hr.Enemy(1000f), r => r.MagazineSpentFraction = 1f, AttackKind.Ranged).Damage, 1e-3f);
            Assert.AreEqual(rifle.Damage, Strike(hr, rifle, hr.Enemy(1000f), null, AttackKind.Ranged).Damage, 1e-3f);

            BuildHarness hc = NewH();
            WeaponInstance staff = Staff(hc);
            hc.GiveModOn("mod.finisher_force", staff);
            Assert.AreEqual(1.12f, staff.Stats.Get(StatIds.DamageDealt), 1e-4f);
        }

        [Test]
        public void 破势_近战终结段命中额外硬直()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            h.GiveModOn("mod.breaker", sword);
            Assert.AreEqual(25f, Strike(h, sword, h.Enemy(1000f), r => r.IsFinisher = true).Hit.Stagger, 1e-3f);
            Assert.AreEqual(0f, Strike(h, sword, h.Enemy(1000f)).Hit.Stagger, 1e-3f);
        }

        [Test]
        public void 猎印_连续命中同一目标逐次叠伤_换目标清零()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            h.GiveModOn("mod.hunter_mark", sword);
            CombatUnit target = h.Enemy(100000f);
            float first = Strike(h, sword, target).Damage;
            float second = Strike(h, sword, target).Damage;
            Assert.AreEqual(sword.Damage, first, 1e-3f);
            Assert.AreEqual(sword.Damage * 1.08f, second, 1e-3f);
            Assert.AreEqual(sword.Damage, Strike(h, sword, h.Enemy(100000f)).Damage, 1e-3f, "换目标清零");
        }

        [Test]
        public void 杀意_击杀后限时增伤_到时恢复()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            h.GiveModOn("mod.kill_spree", sword);
            Strike(h, sword, h.Enemy(1f));
            Assert.AreEqual(1.25f, sword.Stats.Get(StatIds.DamageDealt), 1e-4f);
            h.Advance(3.1f);
            Assert.AreEqual(1f, sword.Stats.Get(StatIds.DamageDealt), 1e-4f);
        }

        [Test]
        public void 电弧_近战终结段施加感电()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            h.GiveModOn("mod.shock_arc", sword);
            CombatUnit enemy = h.Enemy(1000f);
            Strike(h, sword, enemy, r => r.IsFinisher = true);
            Assert.IsTrue(enemy.Statuses.Has(StatusIds.Shock));
            Assert.AreEqual(1, enemy.Statuses.GetStacks(StatusIds.Shock));
        }

        [Test]
        public void 毒衣_远程弱点命中施加中毒()
        {
            BuildHarness h = NewH();
            WeaponInstance rifle = Rifle(h);
            h.GiveModOn("mod.poison_coat", rifle);
            CombatUnit enemy = h.Enemy(1000f);
            Strike(h, rifle, enemy, r => r.HitWeakPoint = true, AttackKind.Ranged);
            Assert.IsTrue(enemy.Statuses.Has(StatusIds.Poison));
            Assert.AreEqual(2, enemy.Statuses.GetStacks(StatusIds.Poison));
        }

        [Test]
        public void 霜噬_对冻结敌人增伤()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            h.GiveModOn("mod.frostbite", sword);
            CombatUnit enemy = h.Enemy(1000f);
            enemy.Statuses.Apply(StatusIds.Freeze, 1, h.Player);
            Assert.AreEqual(sword.Damage * 1.3f, Strike(h, sword, enemy).Damage, 1e-3f);
        }

        [Test]
        public void 引燃_对燃烧敌人增伤()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            h.GiveModOn("mod.ignite", sword);
            CombatUnit enemy = h.Enemy(1000f);
            enemy.Statuses.Apply(StatusIds.Burn, 1, h.Player);
            Assert.AreEqual(sword.Damage * 1.3f, Strike(h, sword, enemy).Damage, 1e-3f);
        }

        [Test]
        public void 破绽_对失衡敌人增伤()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            h.GiveModOn("mod.vulnerable", sword);
            CombatUnit enemy = h.Enemy(1000f);
            enemy.Statuses.Apply(StatusIds.OffBalance, 1, h.Player);
            float withMod = Strike(h, sword, enemy).Damage;
            BuildHarness h0 = NewH();
            WeaponInstance sword0 = Sword(h0);
            CombatUnit enemy0 = h0.Enemy(1000f);
            enemy0.Statuses.Apply(StatusIds.OffBalance, 1, h0.Player);
            float without = Strike(h0, sword0, enemy0).Damage;
            Assert.AreEqual(without * 1.25f, withMod, 1e-2f);
        }

        [Test]
        public void 蚀爆_中毒敌人被击败时周围范围伤害并施加中毒()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            h.GiveModOn("mod.septic_burst", sword);
            var requests = h.Capture<AreaEffectRequest>();
            CombatUnit enemy = h.Enemy(1000f);
            enemy.Statuses.Apply(StatusIds.Poison, 1, h.Player);
            Strike(h, sword, enemy, r => r.BaseDamage = 100000f);
            Assert.AreEqual(1, requests.Count);
            CombatUnit other = h.Enemy(100f);
            HitResult applied = requests[0].ApplyTo(other);
            Assert.IsNotNull(applied);
            Assert.Less(other.Health, 100f);
            Assert.IsTrue(other.Statuses.Has(StatusIds.Poison));
        }

        [Test]
        public void 连锁_感电敌人被击败时周围范围伤害并施加感电()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            h.GiveModOn("mod.static_chain", sword);
            var requests = h.Capture<AreaEffectRequest>();
            CombatUnit enemy = h.Enemy(1000f);
            enemy.Statuses.Apply(StatusIds.Shock, 1, h.Player);
            Strike(h, sword, enemy, r => r.BaseDamage = 100000f);
            Assert.AreEqual(1, requests.Count);
            CombatUnit other = h.Enemy(100f);
            Assert.IsNotNull(requests[0].ApplyTo(other));
            Assert.IsTrue(other.Statuses.Has(StatusIds.Shock));
        }

        [Test]
        public void 腐蚀_命中中毒敌人时额外施加中毒()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            h.GiveModOn("mod.corrosive", sword);
            CombatUnit enemy = h.Enemy(1000f);
            enemy.Statuses.Apply(StatusIds.Poison, 1, h.Player);
            Strike(h, sword, enemy);
            Assert.AreEqual(2, enemy.Statuses.GetStacks(StatusIds.Poison));
        }

        [Test]
        public void 锐眼_暴击率提高()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            float before = sword.Stats.Get(StatIds.CritChance);
            h.GiveModOn("mod.crit_edge", sword);
            Assert.AreEqual(before + 0.08f, sword.Stats.Get(StatIds.CritChance), 1e-5f);
        }

        [Test]
        public void 暴伤_暴击伤害提高()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            float before = sword.Stats.Get(StatIds.CritMultiplier);
            h.GiveModOn("mod.crit_amp", sword);
            Assert.AreEqual(before * 1.35f, sword.Stats.Get(StatIds.CritMultiplier), 1e-4f);
        }

        [Test]
        public void 穿心_弱点伤害提高()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            float before = sword.Stats.Get(StatIds.WeakPointDamageDealt);
            h.GiveModOn("mod.weakpoint_mastery", sword);
            Assert.AreEqual(before * 1.3f, sword.Stats.Get(StatIds.WeakPointDamageDealt), 1e-4f);
        }

        [Test]
        public void 霜爆_暴击命中施加冰冻()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            h.GiveModOn("mod.crit_frostbite", sword);
            h.Combat.Damage.CritEnabled = true;
            h.Player.Stats.SetBase(StatIds.CritChance, 1f);
            CombatUnit enemy = h.Enemy(1000f);
            HitResult result = Strike(h, sword, enemy);
            Assert.IsTrue(result.IsCrit);
            Assert.IsTrue(enemy.Statuses.Has(StatusIds.Freeze));
        }

        [Test]
        public void 雷殛_暴击命中施加感电()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            h.GiveModOn("mod.crit_shock", sword);
            h.Combat.Damage.CritEnabled = true;
            h.Player.Stats.SetBase(StatIds.CritChance, 1f);
            CombatUnit enemy = h.Enemy(1000f);
            Assert.IsTrue(Strike(h, sword, enemy).IsCrit);
            Assert.IsTrue(enemy.Statuses.Has(StatusIds.Shock));
        }

        [Test]
        public void 护甲板_普通格挡正面伤害减免提高()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            float before = h.Player.Stats.Get(StatIds.BlockDamageReduction);
            h.GiveModOn("mod.aegis_plate", sword);
            Assert.AreEqual(before + 0.2f, h.Player.Stats.Get(StatIds.BlockDamageReduction), 1e-5f);
        }

        [Test]
        public void 铁壁_受到的伤害降低()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            float before = h.Player.Stats.Get(StatIds.DamageTaken);
            h.GiveModOn("mod.bulwark", sword);
            Assert.AreEqual(before * 0.85f, h.Player.Stats.Get(StatIds.DamageTaken), 1e-4f);
        }

        [Test]
        public void 荆棘_受到攻击时对攻击者造成伤害()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            h.GiveModOn("mod.thorns", sword);
            CombatUnit enemy = h.Enemy(100f);
            h.Player.SetHealth(100f);
            h.Combat.Hits.Resolve(new HitRequest
            {
                Attacker = enemy, Target = h.Player, BaseDamage = 10f, Kind = AttackKind.Melee,
                Action = AttackAction.Normal, AttackId = h.Combat.NextAttackId(),
            });
            Assert.Less(enemy.Health, 100f);
        }

        [Test]
        public void 弹反蓄能_弹反成功后限时增伤()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            h.Hold(sword);
            h.GiveModOn("mod.parry_charge", sword);
            h.Bus.Publish(new ParrySucceededEvent(h.Player, h.Enemy(100f), null, false));
            Assert.AreEqual(1.3f, sword.Stats.Get(StatIds.DamageDealt), 1e-4f);
            h.Advance(2.1f);
            Assert.AreEqual(1f, sword.Stats.Get(StatIds.DamageDealt), 1e-4f);
        }

        [Test]
        public void 临危_自身低血时增伤()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            h.GiveModOn("mod.last_breath", sword);
            h.Player.SetHealth(20f);
            Assert.AreEqual(sword.Damage * 1.3f, Strike(h, sword, h.Enemy(1000f)).Damage, 1e-3f);
        }

        [Test]
        public void 忍痛_自身低血时受到的伤害降低()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            h.GiveModOn("mod.pain_tolerance", sword);
            h.Player.SetHealth(20f);
            CombatUnit enemy = h.Enemy(100f);
            HitRequest incoming = new HitRequest { Attacker = enemy, Target = h.Player, BaseDamage = 100f, Kind = AttackKind.Melee, Action = AttackAction.Normal, AttackId = h.Combat.NextAttackId() };
            Assert.AreEqual(80f, h.Combat.Damage.Evaluate(incoming).Amount, 1e-2f);
        }

        [Test]
        public void 稳固_造成的硬直值提高()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            float before = sword.Stats.Get(StatIds.StaggerDealt);
            h.GiveModOn("mod.stout", sword);
            Assert.AreEqual(before * 1.25f, sword.Stats.Get(StatIds.StaggerDealt), 1e-4f);
        }

        [Test]
        public void 血噬_击杀敌人时回复生命()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            h.GiveModOn("mod.blood_feast", sword);
            h.Player.SetHealth(50f);
            Strike(h, sword, h.Enemy(1f));
            Assert.AreEqual(54f, h.Player.Health, 1e-3f);
        }

        [Test]
        public void 闪步_闪避后摇缩短()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            float before = h.Player.Stats.Get(StatIds.DodgeRecovery);
            h.GiveModOn("mod.dodge_recovery", sword);
            Assert.AreEqual(before * 0.75f, h.Player.Stats.Get(StatIds.DodgeRecovery), 1e-4f);
        }

        [Test]
        public void 闪击_闪避成功后限时增伤()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            h.GiveModOn("mod.evade_charge", sword);
            h.Bus.Publish(new DodgeEndedEvent(h.Player, DodgePhase.Recovery, true));
            Assert.AreEqual(1.3f, sword.Stats.Get(StatIds.DamageDealt), 1e-4f);
            h.Advance(2.1f);
            Assert.AreEqual(1f, sword.Stats.Get(StatIds.DamageDealt), 1e-4f);
        }

        [Test]
        public void 装填手_远程换弹加快_近战收招缩短()
        {
            BuildHarness hr = NewH();
            WeaponInstance rifle = Rifle(hr);
            float reloadBefore = rifle.Stats.Get(BuildStatIds.ReloadRate);
            hr.GiveModOn("mod.reload_master", rifle);
            Assert.AreEqual(reloadBefore * 1.3f, rifle.Stats.Get(BuildStatIds.ReloadRate), 1e-4f);

            BuildHarness hm = NewH();
            WeaponInstance sword = Sword(hm);
            float recBefore = sword.Stats.Get(BuildStatIds.RecoveryTime);
            hm.GiveModOn("mod.reload_master", sword);
            Assert.AreEqual(recBefore * 0.85f, sword.Stats.Get(BuildStatIds.RecoveryTime), 1e-4f);
        }

        [Test]
        public void 战技精研_武器技能冷却缩短()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            float before = sword.Stats.Get(StatIds.WeaponSkillCooldown);
            h.GiveModOn("mod.skill_haste", sword);
            Assert.AreEqual(before * 0.8f, sword.Stats.Get(StatIds.WeaponSkillCooldown), 1e-4f);
        }

        [Test]
        public void 凝神_主动技能冷却缩短()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            float before = h.Player.Stats.Get(StatIds.ActiveSkillCooldown);
            h.GiveModOn("mod.mind_focus", sword);
            Assert.AreEqual(before * 0.8f, h.Player.Stats.Get(StatIds.ActiveSkillCooldown), 1e-4f);
        }

        [Test]
        public void 专精_武器技能伤害提高()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            h.GiveModOn("mod.specialist", sword);
            Assert.AreEqual(sword.Damage * 1.3f, Strike(h, sword, h.Enemy(1000f), null, AttackKind.Melee, AttackAction.WeaponSkill).Damage, 1e-3f);
            Assert.AreEqual(sword.Damage, Strike(h, sword, h.Enemy(1000f)).Damage, 1e-3f);
        }

        [Test]
        public void 弧光_近战终结段发出弧光_远程普攻命中后发出弧光()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            h.GiveModOn("mod.arc_wave", sword);
            h.Hold(sword);
            CombatUnit enemy = h.Enemy(100000f);
            var requests = h.Capture<SpawnProjectileRequest>();
            for (int stage = 0; stage < sword.Def.Combo.FinisherIndex; stage++)
            {
                h.Slash(enemy);
                Assert.AreEqual(0, requests.Count, "非终结段不发弧光");
            }
            h.Slash(enemy);
            Assert.AreEqual(1, requests.Count);

            BuildHarness hr = NewH();
            WeaponInstance rifle = Rifle(hr);
            hr.GiveModOn("mod.arc_wave", rifle);
            hr.Hold(rifle);
            var rreq = hr.Capture<SpawnProjectileRequest>();
            SpawnProjectileRequest shot = hr.FireOnce();
            rreq.Clear();
            hr.Combat.Hits.Resolve(shot.Projectiles[0].CreateHit(hr.Enemy(1000f)));
            Assert.IsTrue(rreq.Any(r => r.IsDerived));
        }

        [Test]
        public void 震地_命中时对目标周围造成范围伤害与硬直()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            h.GiveModOn("mod.shockwave_edge", sword);
            var requests = h.Capture<AreaEffectRequest>();
            CombatUnit enemy = h.Enemy(100000f);
            HitResult hit = Strike(h, sword, enemy);
            Assert.AreEqual(1, requests.Count);
            Assert.AreEqual(hit.Damage * 0.5f, requests[0].BaseDamage, 1e-3f);
            Assert.AreEqual(10f, requests[0].Stagger, 1e-3f);
            CombatUnit other = h.Enemy(100f);
            Assert.IsNotNull(requests[0].ApplyTo(other));
            Assert.Less(other.Health, 100f);
        }

        [Test]
        public void WP09a_卸下模组后新增效果当次撤销()
        {
            BuildHarness h = NewH();
            WeaponInstance sword = Sword(h);
            ModInstance mod = h.GiveModOn("mod.executioner", sword);
            CombatUnit low = h.Enemy(100f);
            low.SetHealth(20f);
            Assert.AreEqual(sword.Damage * 1.4f, Strike(h, sword, low).Damage, 1e-3f);
            Assert.AreEqual(ModChangeResult.Ok, h.Build.Mods.Uninstall(mod));
            CombatUnit low2 = h.Enemy(100f);
            low2.SetHealth(20f);
            Assert.AreEqual(sword.Damage, Strike(h, sword, low2).Damage, 1e-3f);
        }
    }
}
