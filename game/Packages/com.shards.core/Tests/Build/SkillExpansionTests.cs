using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Run;
using Shards.Core.Stats;

namespace Shards.Core.Tests.Build
{
    /// <summary>
    /// WP-09d：主动技能扩池 4 → 15。数据普查、说明与冷却、可得性与重复保护，
    /// 以及新增 11 个主动技能各自的可观察效果。
    /// </summary>
    public class SkillExpansionTests
    {
        private static readonly string[] NewSkillIds =
        {
            "skill.flame_wave", "skill.frost_nova", "skill.thunderbolt", "skill.venom_cloud",
            "skill.arcane_orb", "skill.blade_fan", "skill.blink_step", "skill.power_charge",
            "skill.mend", "skill.weapon_surge", "skill.earthshaker",
        };

        private static BuildHarness NewH(ulong seed = 9100UL)
        {
            return RealContent.NewHarness(seed);
        }

        [Test]
        public void WP09d_主动技能总数十五件_新增十一件逐件可加载且有行为()
        {
            ContentDatabase content = TestData.RealContent().Database;
            Assert.AreEqual(15, content.Skills.Count, "WP-09d 主动技能池 4 → 15");
            Assert.AreEqual(15, content.Skills.Items.Select(s => s.Id).Distinct().Count(), "主动技能 id 全局唯一");
            Assert.AreEqual(11, NewSkillIds.Length);
            BehaviorRegistry registry = CoreBehaviors.CreateRegistry();
            foreach (string id in NewSkillIds)
            {
                SkillDef skill = content.Skills.Get(id);
                Assert.IsNotNull(skill, id);
                Assert.IsFalse(string.IsNullOrEmpty(skill.Behavior), id + " 没有 behavior");
                Assert.AreEqual(id, skill.Behavior, id + " 的 behavior 应指向自己的行为类");
                Assert.IsTrue(skill.Rarity.HasValue, id);
                Assert.AreNotEqual(Rarity.Legendary, skill.Rarity.Value, id + " 不使用传说稀有度");
                Assert.Greater(skill.Cooldown, 0f, id + " 有冷却");
                Assert.IsNotNull(registry.Create<ISkillBehavior>(skill.Behavior), id + " 的 behavior 未注册");
            }

            foreach (SkillDef skill in content.Skills.Items)
            {
                Assert.IsNotNull(registry.Create<ISkillBehavior>(skill.Behavior), skill.Id + " 的 behavior 未注册");
            }
        }

        [Test]
        public void WP09d_新增十一件与全池十五件的稀有度分布()
        {
            ContentDatabase content = TestData.RealContent().Database;
            var newByRarity = new Dictionary<Rarity, int>();
            foreach (string id in NewSkillIds)
            {
                Rarity rarity = content.Skills.Get(id).Rarity.Value;
                newByRarity.TryGetValue(rarity, out int n);
                newByRarity[rarity] = n + 1;
            }

            Assert.AreEqual(4, newByRarity[Rarity.Common]);
            Assert.AreEqual(5, newByRarity[Rarity.Rare]);
            Assert.AreEqual(2, newByRarity[Rarity.Epic]);

            var all = new Dictionary<Rarity, int>();
            foreach (SkillDef skill in content.Skills.Items)
            {
                all.TryGetValue(skill.Rarity.Value, out int n);
                all[skill.Rarity.Value] = n + 1;
            }

            Assert.AreEqual(5, all[Rarity.Common]);
            Assert.AreEqual(7, all[Rarity.Rare]);
            Assert.AreEqual(3, all[Rarity.Epic]);
        }

        [Test]
        public void WP09d_十五件主动技能的说明都能渲染并写出全部数值()
        {
            ContentDatabase content = TestData.RealContent().Database;
            var localizer = RealContent.NewLocalizer();
            foreach (SkillDef skill in content.Skills.Items)
            {
                Assert.IsTrue(localizer.HasKey(skill.NameKey), skill.Id + " 的 nameKey 没有文本");
                var keys = new List<string>(skill.Values.Keys);
                keys.Add("cooldown");
                RealContent.AssertDescriptionComplete(skill, keys);
            }
        }

        [Test]
        public void WP09d_十五件技能都可获得_单槽已装仍至少三个合法候选_重复获得被拒()
        {
            ContentDatabase content = TestData.RealContent().Database;
            foreach (SkillDef skill in content.Skills.Items)
            {
                BuildHarness h = NewH(9200UL);
                Assert.AreEqual(15, RewardGenerator.CountEligible(h.Build, RewardCategory.Skill), skill.Id);
                Assert.AreEqual(AcquireStatus.Acquired, h.Build.Acquire(skill).Status, skill.Id);
                Assert.GreaterOrEqual(RewardGenerator.CountEligible(h.Build, RewardCategory.Skill), 3,
                    skill.Id + " 单槽已装仍须至少 3 个合法候选");
                CollectionAssert.DoesNotContain(
                    RewardGenerator.Eligible(h.Build, RewardCategory.Skill).Select(d => d.Id).ToList(), skill.Id);
                Assert.AreEqual(AcquireStatus.Rejected, h.Build.Acquire(skill).Status, skill.Id + " 重复获得被拒");
            }
        }

        [Test]
        public void WP09d_十一个新增技能的冷却按数据生效_冷却中不能再放()
        {
            foreach (string id in NewSkillIds)
            {
                BuildHarness h = NewH(9300UL);
                SkillDef def = h.Build.Content.Skills.Get(id);
                Assert.AreEqual(AcquireStatus.Acquired, h.Build.Acquire(def).Status);
                Assert.IsTrue(h.Build.Skills.TryUse(0), id);
                Assert.AreEqual(def.Cooldown, h.Build.Skills.CooldownOf(0).Remaining, 1e-4f, id);
                Assert.IsFalse(h.Build.Skills.TryUse(0), id + " 冷却中不能再放");
                h.Advance(def.Cooldown - BuildFixtures.Frame);
                Assert.IsFalse(h.Build.Skills.TryUse(0), id);
                h.Advance(2f * BuildFixtures.Frame);
                Assert.IsTrue(h.Build.Skills.TryUse(0), id + " 冷却结束可再放");
            }
        }

        [Test]
        public void 焰浪_在瞄准处造成范围伤害并附加燃烧()
        {
            BuildHarness h = NewH(9101UL);
            SkillDef def = h.Build.Content.Skills.Get("skill.flame_wave");
            Assert.AreEqual(AcquireStatus.Acquired, h.Build.Acquire(def).Status);
            List<PointAreaRequest> areas = h.Capture<PointAreaRequest>();

            Assert.IsTrue(h.Build.Skills.TryUse(0));
            Assert.AreEqual(1, areas.Count);
            PointAreaRequest area = areas[0];
            Assert.AreSame(h.Player, area.Owner);
            Assert.AreEqual(def.GetValue("radius"), area.Radius, 1e-5f);
            Assert.AreEqual(def.GetValue("damage"), area.BaseDamage, 1e-4f);
            Assert.AreEqual(EffectVisuals.FireBurst, area.Visual);
            Assert.AreEqual(AttackKind.Skill, area.Kind);
            Assert.AreEqual(AttackAction.ActiveSkill, area.Action);

            CombatUnit enemy = h.Enemy();
            HitResult hit = area.ApplyTo(enemy);
            Assert.IsNotNull(hit);
            Assert.AreEqual(def.GetValue("damage"), hit.Damage, 1e-4f);
            Assert.IsTrue(enemy.Statuses.Has(StatusIds.Burn));
            Assert.AreEqual((int)def.GetValue("burnStacks"), enemy.Statuses.GetStacks(StatusIds.Burn));
            Assert.AreEqual(def.Cooldown, h.Build.Skills.CooldownOf(0).Remaining, 1e-4f);
        }

        [Test]
        public void 霜环_以自身为中心的范围伤害硬直并附加冰冻()
        {
            BuildHarness h = NewH(9102UL);
            SkillDef def = h.Build.Content.Skills.Get("skill.frost_nova");
            Assert.AreEqual(AcquireStatus.Acquired, h.Build.Acquire(def).Status);
            List<AreaEffectRequest> areas = h.Capture<AreaEffectRequest>();

            Assert.IsTrue(h.Build.Skills.TryUse(0));
            Assert.AreEqual(1, areas.Count);
            AreaEffectRequest area = areas[0];
            Assert.AreEqual(EffectAnchor.Owner, area.Anchor, "以自身为中心");
            Assert.AreEqual(def.GetValue("radius"), area.Radius, 1e-5f);
            Assert.AreEqual(def.GetValue("damage"), area.BaseDamage, 1e-4f);
            Assert.AreEqual(def.GetValue("stagger"), area.Stagger, 1e-4f);
            Assert.AreEqual(EffectVisuals.FrostBurst, area.Visual);
            Assert.AreEqual(AttackKind.Skill, area.Kind);
            Assert.AreEqual(AttackAction.ActiveSkill, area.Action);

            CombatUnit enemy = h.Enemy();
            HitResult hit = area.ApplyTo(enemy);
            Assert.AreEqual(def.GetValue("damage"), hit.Damage, 1e-4f);
            Assert.AreEqual((int)def.GetValue("freezeStacks"), enemy.Statuses.GetStacks(StatusIds.Freeze));
        }

        [Test]
        public void 落雷_在瞄准处造成范围伤害并附加感电()
        {
            BuildHarness h = NewH(9103UL);
            SkillDef def = h.Build.Content.Skills.Get("skill.thunderbolt");
            Assert.AreEqual(AcquireStatus.Acquired, h.Build.Acquire(def).Status);
            List<PointAreaRequest> areas = h.Capture<PointAreaRequest>();

            Assert.IsTrue(h.Build.Skills.TryUse(0));
            Assert.AreEqual(1, areas.Count);
            PointAreaRequest area = areas[0];
            Assert.AreEqual(def.GetValue("radius"), area.Radius, 1e-5f);
            Assert.AreEqual(def.GetValue("damage"), area.BaseDamage, 1e-4f);
            Assert.AreEqual(AttackKind.Skill, area.Kind);
            Assert.AreEqual(AttackAction.ActiveSkill, area.Action);

            CombatUnit enemy = h.Enemy();
            HitResult hit = area.ApplyTo(enemy);
            Assert.AreEqual(def.GetValue("damage"), hit.Damage, 1e-4f);
            Assert.AreEqual((int)def.GetValue("shockStacks"), enemy.Statuses.GetStacks(StatusIds.Shock));
        }

        [Test]
        public void 毒雾_在瞄准处造成范围伤害并附加中毒()
        {
            BuildHarness h = NewH(9104UL);
            SkillDef def = h.Build.Content.Skills.Get("skill.venom_cloud");
            Assert.AreEqual(AcquireStatus.Acquired, h.Build.Acquire(def).Status);
            List<PointAreaRequest> areas = h.Capture<PointAreaRequest>();

            Assert.IsTrue(h.Build.Skills.TryUse(0));
            Assert.AreEqual(1, areas.Count);
            PointAreaRequest area = areas[0];
            Assert.AreEqual(def.GetValue("radius"), area.Radius, 1e-5f);
            Assert.AreEqual(def.GetValue("damage"), area.BaseDamage, 1e-4f);

            CombatUnit enemy = h.Enemy();
            HitResult hit = area.ApplyTo(enemy);
            Assert.AreEqual(def.GetValue("damage"), hit.Damage, 1e-4f);
            Assert.AreEqual((int)def.GetValue("poisonStacks"), enemy.Statuses.GetStacks(StatusIds.Poison));
        }

        [Test]
        public void 奥术球_单发会追踪的投射物_穿透数来自数据()
        {
            BuildHarness h = NewH(9105UL);
            SkillDef def = h.Build.Content.Skills.Get("skill.arcane_orb");
            Assert.AreEqual(AcquireStatus.Acquired, h.Build.Acquire(def).Status);
            List<SpawnProjectileRequest> requests = h.Capture<SpawnProjectileRequest>();

            Assert.IsTrue(h.Build.Skills.TryUse(0));
            Assert.AreEqual(1, requests.Count);
            SpawnProjectileRequest request = requests[0];
            Assert.AreEqual(1, request.Count);
            Assert.AreEqual(EffectVisuals.ArcaneShard, request.Spec.Visual);
            Assert.AreEqual(def.GetValue("speed"), request.Spec.Speed, 1e-5f);
            Assert.AreEqual(def.GetValue("range"), request.Spec.Range, 1e-5f);
            Assert.AreEqual(def.GetValue("radius"), request.Spec.Radius, 1e-5f);
            Assert.AreEqual(def.GetValue("homingTurnRate"), request.Spec.HomingTurnRate, 1e-5f);
            Assert.AreEqual((int)def.GetValue("pierce"), request.Spec.Pierce);
            Assert.AreEqual(AttackAction.ActiveSkill, request.Action);
            Assert.AreEqual(AttackKind.Skill, request.Projectiles[0].Kind);
            Assert.AreEqual(def.GetValue("damage"), request.Projectiles[0].BaseDamage, 1e-4f);
            Assert.IsNull(request.Weapon, "不属于任何武器");
        }

        [Test]
        public void 刃雨_朝瞄准方向扇形掷出多把飞刃()
        {
            BuildHarness h = NewH(9106UL);
            SkillDef def = h.Build.Content.Skills.Get("skill.blade_fan");
            Assert.AreEqual(AcquireStatus.Acquired, h.Build.Acquire(def).Status);
            List<SpawnProjectileRequest> requests = h.Capture<SpawnProjectileRequest>();

            Assert.IsTrue(h.Build.Skills.TryUse(0));
            Assert.AreEqual(1, requests.Count);
            SpawnProjectileRequest request = requests[0];
            Assert.AreEqual((int)def.GetValue("count"), request.Count);
            Assert.AreEqual(def.GetValue("fanAngle"), request.FanAngle, 1e-5f);
            Assert.AreEqual(EffectVisuals.FlyingBlade, request.Spec.Visual);
            Assert.AreEqual(def.GetValue("speed"), request.Spec.Speed, 1e-5f);
            Assert.AreEqual(def.GetValue("range"), request.Spec.Range, 1e-5f);
            Assert.AreEqual(def.GetValue("radius"), request.Spec.Radius, 1e-5f);
            Assert.AreEqual(-def.GetValue("fanAngle") * 0.5f, request.GetAngleOffset(0), 1e-4f);
            Assert.AreEqual(def.GetValue("fanAngle") * 0.5f, request.GetAngleOffset(request.Count - 1), 1e-4f);
            foreach (var blade in request.Projectiles)
            {
                Assert.AreEqual(def.GetValue("damage"), blade.BaseDamage, 1e-4f);
                Assert.AreEqual(AttackKind.Skill, blade.Kind);
                Assert.AreEqual(AttackAction.ActiveSkill, blade.Action);
            }
        }

        [Test]
        public void 掠影_突进并强化下一击()
        {
            BuildHarness h = NewH(9107UL);
            SkillDef def = h.Build.Content.Skills.Get("skill.blink_step");
            Assert.AreEqual(AcquireStatus.Acquired, h.Build.Acquire(def).Status);
            List<DashRequest> moves = h.Capture<DashRequest>();

            Assert.IsTrue(h.Build.Skills.TryUse(0));
            Assert.AreEqual(1, moves.Count);
            Assert.AreSame(h.Player, moves[0].Owner);
            Assert.AreEqual(def.GetValue("distance"), moves[0].Distance, 1e-5f);
            Assert.IsTrue(h.Player.NextAttackBonus.IsActive, "下一击加成生效");
            Assert.AreEqual(def.GetValue("nextAttackMultiplier"), h.Player.NextAttackBonus.Multiplier, 1e-5f);
            Assert.AreEqual(def.GetValue("nextAttackDuration"), h.Player.NextAttackBonus.Remaining, 1e-4f);

            h.Advance(def.GetValue("nextAttackDuration") + BuildFixtures.Frame);
            Assert.IsFalse(h.Player.NextAttackBonus.IsActive, "限时加成到期");
        }

        [Test]
        public void 蓄势_下一击伤害倍率提高并限时()
        {
            BuildHarness h = NewH(9108UL);
            SkillDef def = h.Build.Content.Skills.Get("skill.power_charge");
            Assert.AreEqual(AcquireStatus.Acquired, h.Build.Acquire(def).Status);

            Assert.IsTrue(h.Build.Skills.TryUse(0));
            Assert.IsTrue(h.Player.NextAttackBonus.IsActive);
            Assert.AreEqual(def.GetValue("nextAttackMultiplier"), h.Player.NextAttackBonus.Multiplier, 1e-5f);
            Assert.AreEqual(def.GetValue("nextAttackDuration"), h.Player.NextAttackBonus.Remaining, 1e-4f);

            h.Advance(def.GetValue("nextAttackDuration") + BuildFixtures.Frame);
            Assert.IsFalse(h.Player.NextAttackBonus.IsActive);
        }

        [Test]
        public void 回春_恢复生命并发出治疗事件()
        {
            BuildHarness h = NewH(9109UL);
            SkillDef def = h.Build.Content.Skills.Get("skill.mend");
            Assert.AreEqual(AcquireStatus.Acquired, h.Build.Acquire(def).Status);
            h.Player.SetHealth(30f);
            List<UnitHealedEvent> healed = h.Capture<UnitHealedEvent>();

            Assert.IsTrue(h.Build.Skills.TryUse(0));
            Assert.AreEqual(30f + def.GetValue("heal"), h.Player.Health, 1e-4f);
            Assert.AreEqual(1, healed.Count);
            Assert.AreEqual(def.GetValue("heal"), healed[0].Amount, 1e-4f);
            Assert.AreSame(h.Player, healed[0].Unit);
        }

        [Test]
        public void 战备_立即重置所有携带武器的武器技能冷却()
        {
            BuildHarness h = NewH(9110UL);
            var blade = h.Give("weapon.iron_blade", Rarity.Common);
            var rifle = h.Give("weapon.rifle", Rarity.Common);
            SkillDef def = h.Build.Content.Skills.Get("skill.weapon_surge");
            Assert.AreEqual(AcquireStatus.Acquired, h.Build.Acquire(def).Status);

            Assert.IsTrue(blade.SkillCooldown.TryTrigger());
            Assert.IsTrue(rifle.SkillCooldown.TryTrigger());
            Assert.IsFalse(blade.SkillCooldown.IsReady);
            Assert.IsFalse(rifle.SkillCooldown.IsReady);

            Assert.IsTrue(h.Build.Skills.TryUse(0));
            Assert.IsTrue(blade.SkillCooldown.IsReady, "携带的剑的武器技能冷却被重置");
            Assert.IsTrue(rifle.SkillCooldown.IsReady, "携带的枪的武器技能冷却被重置");
            Assert.IsFalse(h.Build.Skills.CooldownOf(0).IsReady, "自己的主动技能冷却照常生效");
        }

        [Test]
        public void 地裂_在瞄准处造成范围伤害硬直并击退()
        {
            BuildHarness h = NewH(9111UL);
            SkillDef def = h.Build.Content.Skills.Get("skill.earthshaker");
            Assert.AreEqual(AcquireStatus.Acquired, h.Build.Acquire(def).Status);
            List<PointAreaRequest> areas = h.Capture<PointAreaRequest>();

            Assert.IsTrue(h.Build.Skills.TryUse(0));
            Assert.AreEqual(1, areas.Count);
            PointAreaRequest area = areas[0];
            Assert.AreEqual(def.GetValue("radius"), area.Radius, 1e-5f);
            Assert.AreEqual(def.GetValue("damage"), area.BaseDamage, 1e-4f);
            Assert.AreEqual(def.GetValue("stagger"), area.Stagger, 1e-4f);
            Assert.AreEqual(def.GetValue("knockback"), area.Knockback, 1e-4f);
            Assert.AreEqual(AttackKind.Skill, area.Kind);
            Assert.AreEqual(AttackAction.ActiveSkill, area.Action);

            var poise = new PoiseDef
            {
                Toughness = def.GetValue("stagger") * 0.5f,
                StaggerDuration = 0.5f,
                StaggerImmunity = 0f,
                RecoveryDelay = 2f,
                RecoveryPerSecond = 10f,
            };
            CombatUnit enemy = h.Combat.CreateUnit("grunt", Faction.Enemy, 1000f, poise);
            HitResult hit = area.ApplyTo(enemy);
            Assert.AreEqual(def.GetValue("damage"), hit.Damage, 1e-4f);
            Assert.IsTrue(hit.Staggered);
            Assert.AreEqual(def.GetValue("knockback"), hit.Knockback, 1e-4f);
        }
    }
}
