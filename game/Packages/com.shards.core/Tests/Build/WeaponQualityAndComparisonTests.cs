using System.Collections.Generic;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Weapons;

namespace Shards.Core.Tests.Build
{
    /// <summary>
    /// 任务 3.2:武器品质与槽数、同类型不同武器的数值差异、武器比较数据。
    /// 对应 weapons 规格的"武器品质""同类型的不同武器""武器比较"。
    /// </summary>
    public class WeaponQualityAndComparisonTests
    {
        private BuildHarness _h;
        private WeaponInventory _weapons;

        [SetUp]
        public void SetUp()
        {
            _h = new BuildHarness(32UL);
            _weapons = _h.Build.Weapons;
        }

        private static List<ContentIssue> Load(InMemoryContentSource source)
        {
            var issues = new List<ContentIssue>();
            foreach (ContentIssue issue in ContentLoader.Load(source, BuildFixtures.Registry()).Issues)
            {
                issues.Add(issue);
            }

            return issues;
        }

        private static bool HasIssue(List<ContentIssue> issues, string field)
        {
            foreach (ContentIssue issue in issues)
            {
                if (issue.Field == field)
                {
                    return true;
                }
            }

            return false;
        }

        [Test]
        public void 场景_品质决定槽数_稀有品质的武器有2个模组槽()
        {
            WeaponInstance rare = _weapons.Create(BuildFixtures.Sword, Rarity.Rare);

            Assert.AreEqual(2, rare.ModSlotCount);
            Assert.AreEqual(2, rare.Slots.Count);
            Assert.AreEqual(Rarity.Rare, rare.Quality);
        }

        [TestCase(Rarity.Common, 1)]
        [TestCase(Rarity.Rare, 2)]
        [TestCase(Rarity.Epic, 3)]
        [TestCase(Rarity.Legendary, 3)]
        public void 各品质的槽数与规格一致_普通1槽稀有2槽史诗3槽传说3槽(Rarity quality, int slots)
        {
            WeaponQualityDef def = _h.Build.Config.Weapons.Qualities.Get(quality);
            Assert.AreEqual(slots, def.ModSlots);
            Assert.AreEqual(slots, _weapons.Create(BuildFixtures.Gun, quality).ModSlotCount);
        }

        [Test]
        public void 品质越高基础数值越高()
        {
            WeaponInstance common = _weapons.Create(BuildFixtures.Sword, Rarity.Common);
            WeaponInstance rare = _weapons.Create(BuildFixtures.Sword, Rarity.Rare);
            WeaponInstance epic = _weapons.Create(BuildFixtures.Sword, Rarity.Epic);
            WeaponQualityTable qualities = _h.Build.Config.Weapons.Qualities;

            Assert.Less(common.Damage, rare.Damage);
            Assert.Less(rare.Damage, epic.Damage);
            Assert.AreEqual(common.Def.BaseDamage * qualities.Common.DamageScale, common.Damage, 1e-4f);
            Assert.AreEqual(common.Def.BaseDamage * qualities.Rare.DamageScale, rare.Damage, 1e-4f);
            Assert.AreEqual(common.Def.BaseDamage * qualities.Epic.DamageScale, epic.Damage, 1e-4f);
        }

        [Test]
        public void 品质带来的基础数值体现在命中伤害上()
        {
            WeaponInstance epic = _h.Give(BuildFixtures.Sword, Rarity.Epic);
            CombatUnit enemy = _h.Enemy();

            HitResult hit = _h.Slash(enemy);

            float expected = epic.Def.BaseDamage * _h.Build.Config.Weapons.Qualities.Epic.DamageScale * epic.Def.Combo.Stages[0].DamageScale;
            Assert.AreEqual(expected, hit.Damage, 1e-3f);
        }

        [Test]
        public void WP07_传说品质配置为3槽且基础倍率高于史诗_带固有效果()
        {
            WeaponQualityTable qualities = _h.Build.Config.Weapons.Qualities;
            WeaponQualityDef legendary = qualities.Get(Rarity.Legendary);
            Assert.IsNotNull(legendary);
            Assert.AreEqual(3, legendary.ModSlots);
            Assert.Greater(legendary.DamageScale, qualities.Epic.DamageScale);
            Assert.IsNotNull(legendary.Intrinsic, "传说品质带固有效果");
            WeaponInstance weapon = _weapons.Create(BuildFixtures.Sword, Rarity.Legendary);
            Assert.AreEqual(3, weapon.ModSlotCount);
            Assert.AreEqual(Rarity.Legendary, weapon.Quality);
        }

        [Test]
        public void 场景_同类型武器技能不同_两把剑专属动作都是格挡但技能与节奏不同()
        {
            WeaponInstance sword = _h.Give(BuildFixtures.Sword, Rarity.Common);
            WeaponInstance rapier = _h.Give(BuildFixtures.Rapier, Rarity.Common);
            Assert.AreEqual(sword.Type, rapier.Type);
            Assert.AreEqual(WeaponCategory.Melee, rapier.Category);

            // 专属动作相同:都是格挡。
            Assert.IsTrue(_weapons.BeginSpecial());
            Assert.IsTrue(_h.Player.Guard.IsGuarding);
            _weapons.EndSpecial();
            _h.Advance(_h.Player.Guard.Config.WhiffCooldown + BuildFixtures.Frame);
            _h.Hold(rapier);
            Assert.IsTrue(_weapons.BeginSpecial());
            Assert.IsTrue(_h.Player.Guard.IsGuarding);
            _weapons.EndSpecial();

            // 武器技能、普攻节奏和基础数值不同。
            Assert.AreNotEqual(sword.Def.Skill.Cooldown, rapier.Def.Skill.Cooldown);
            Assert.AreNotEqual(sword.Def.Skill.Timeline.Lunge, rapier.Def.Skill.Timeline.Lunge);
            Assert.AreNotEqual(sword.Def.BaseDamage, rapier.Def.BaseDamage);
            WeaponComparison comparison = WeaponComparer.Compare(rapier, sword);
            Assert.AreEqual(StatVerdict.Higher, comparison.GetRow(WeaponStatKeys.AttackRate).Verdict);
        }

        [Test]
        public void 场景_拾取前看到对比_显示各项信息以及与手持武器相比哪些更高或更低()
        {
            WeaponInstance sword = _h.Give(BuildFixtures.Sword, Rarity.Common);
            _h.Give(BuildFixtures.Gun, Rarity.Common);
            WeaponInstance rapier = _weapons.Create(BuildFixtures.Rapier, Rarity.Rare);

            WeaponComparison comparison = _weapons.Compare(rapier);

            // 被查看武器的类型、品质、三种操作的说明、模组槽数。
            WeaponInfo info = comparison.Candidate;
            Assert.AreSame(rapier, info.Weapon);
            Assert.AreEqual(WeaponType.Sword, info.Type);
            Assert.AreEqual("weapon.type.sword", info.TypeNameKey);
            Assert.AreEqual("weapon.category.melee", info.CategoryNameKey);
            Assert.AreEqual(Rarity.Rare, info.Quality);
            Assert.AreEqual("rarity.rare", info.QualityNameKey);
            Assert.AreEqual(2, info.ModSlots);
            Assert.AreEqual(rapier.Def.NormalDescKey, info.NormalDescKey);
            Assert.AreEqual(rapier.Def.SpecialDescKey, info.SpecialDescKey);
            Assert.AreEqual(rapier.Def.SkillDescKey, info.SkillDescKey);
            Assert.IsTrue(info.DescriptionArgs.ContainsKey("skillCooldown"));

            // 与当前手持的剑逐项对比。
            Assert.AreSame(sword, comparison.Current.Weapon);
            float rareScale = _h.Build.Config.Weapons.Qualities.Rare.DamageScale;

            WeaponComparisonRow damage = comparison.GetRow(WeaponStatKeys.Damage);
            Assert.AreEqual(rapier.Def.BaseDamage * rareScale, damage.Value, 1e-4f);
            Assert.AreEqual(sword.Def.BaseDamage * _h.Build.Config.Weapons.Qualities.Common.DamageScale, damage.OtherValue.Value, 1e-4f);
            Assert.AreEqual(StatVerdict.Lower, damage.Verdict);
            Assert.AreEqual(false, damage.IsBetter);
            Assert.AreEqual("weapon.stat.damage", damage.NameKey);

            WeaponComparisonRow cooldown = comparison.GetRow(WeaponStatKeys.SkillCooldown);
            Assert.AreEqual(rapier.Def.Skill.Cooldown, cooldown.Value, 1e-4f);
            Assert.AreEqual(StatVerdict.Lower, cooldown.Verdict);
            Assert.AreEqual(true, cooldown.IsBetter, "冷却更短算更好");

            WeaponComparisonRow slots = comparison.GetRow(WeaponStatKeys.ModSlots);
            Assert.AreEqual(2f, slots.Value, 1e-6f);
            Assert.AreEqual(1f, slots.OtherValue.Value, 1e-6f);
            Assert.AreEqual(StatVerdict.Higher, slots.Verdict);
            Assert.AreEqual(true, slots.IsBetter);

            WeaponComparisonRow stages = comparison.GetRow(WeaponStatKeys.ComboStages);
            Assert.AreEqual(StatVerdict.Equal, stages.Verdict);
            Assert.IsNull(stages.IsBetter);

            Assert.AreEqual(StatVerdict.Higher, comparison.GetRow(WeaponStatKeys.AttackRate).Verdict);
            Assert.IsNotNull(comparison.GetRow(WeaponStatKeys.DamagePerSecond));
            Assert.IsNotNull(comparison.GetRow(WeaponStatKeys.SkillDamage));
            Assert.IsNull(comparison.GetRow(WeaponStatKeys.MagazineCapacity), "剑没有弹匣容量这一项");
        }

        [Test]
        public void 对比总是相对当前手持的武器_换武后对比对象随之改变()
        {
            _h.Give(BuildFixtures.Sword, Rarity.Common);
            WeaponInstance gun = _h.Give(BuildFixtures.Gun, Rarity.Common);
            WeaponInstance rapier = _weapons.Create(BuildFixtures.Rapier, Rarity.Common);

            _h.Hold(gun);
            WeaponComparison comparison = _weapons.Compare(rapier);

            Assert.AreSame(gun, comparison.Current.Weapon);

            // 类型不同:双方都有的项照常比较,只有一方有的项标为不可比。
            Assert.AreEqual(StatVerdict.Higher, comparison.GetRow(WeaponStatKeys.Damage).Verdict);
            Assert.AreEqual(StatVerdict.Lower, comparison.GetRow(WeaponStatKeys.AttackRate).Verdict);
            WeaponComparisonRow stages = comparison.GetRow(WeaponStatKeys.ComboStages);
            Assert.AreEqual(StatVerdict.NotComparable, stages.Verdict);
            Assert.IsNull(stages.OtherValue);
            Assert.IsNull(stages.IsBetter);
        }

        [Test]
        public void 枪的基础数值包含射速与弹匣容量()
        {
            WeaponInstance gun = _weapons.Create(BuildFixtures.Gun, Rarity.Common);

            WeaponInfo info = WeaponComparer.Describe(gun);

            Assert.AreEqual(1f / gun.Def.Shot.TotalDuration, info.GetStat(WeaponStatKeys.AttackRate).Value, 1e-3f);
            Assert.AreEqual(gun.Def.BaseDamage * gun.Def.Shot.DamageScale / gun.Def.Shot.TotalDuration, info.GetStat(WeaponStatKeys.DamagePerSecond).Value, 1e-3f);
            Assert.AreEqual(gun.Def.Magazine.Capacity, info.GetStat(WeaponStatKeys.MagazineCapacity).Value, 1e-3f);
            Assert.AreEqual(gun.Def.BaseDamage * gun.Def.Skill.Timeline.DamageScale, info.GetStat(WeaponStatKeys.SkillDamage).Value, 1e-3f);
            Assert.IsNull(info.GetStat(WeaponStatKeys.ComboStages));
            Assert.AreEqual("weapon.type.gun", info.TypeNameKey);
            Assert.AreEqual("weapon.category.ranged", info.CategoryNameKey);
        }

        [Test]
        public void 手里没有武器时每一项都不可比()
        {
            WeaponInstance sword = _weapons.Create(BuildFixtures.Sword, Rarity.Common);

            WeaponComparison comparison = _weapons.Compare(sword);

            Assert.IsNull(comparison.Current);
            Assert.Greater(comparison.Rows.Count, 0);
            foreach (WeaponComparisonRow row in comparison.Rows)
            {
                Assert.AreEqual(StatVerdict.NotComparable, row.Verdict);
            }
        }

        [Test]
        public void 武器卡片带有品质_三种操作的说明和与手持武器的对比()
        {
            WeaponInstance sword = _h.Give(BuildFixtures.Sword, Rarity.Common);
            WeaponInstance rapier = _weapons.Create(BuildFixtures.Rapier, Rarity.Epic);

            ItemCard card = ItemCards.ForWeapon(rapier);

            Assert.AreEqual(ItemKind.Weapon, card.Kind);
            Assert.AreEqual(Rarity.Epic, card.Rarity);
            Assert.AreEqual("rarity.epic", card.RarityNameKey);
            Assert.AreEqual(3, card.Weapon.ModSlots);
            Assert.AreSame(sword, card.Comparison.Current.Weapon);
            Assert.AreEqual(4, card.Texts.Count);
            Assert.AreEqual(AttackActionKeys.Normal, card.Texts[1].LabelKey);
            Assert.AreEqual(AttackActionKeys.Special, card.Texts[2].LabelKey);
            Assert.AreEqual(AttackActionKeys.WeaponSkill, card.Texts[3].LabelKey);
            Assert.IsTrue(card.CanAcquire);
        }

        [Test]
        public void 武器定义的校验_缺少该类型必需的部分时报错()
        {
            string weapons = BuildFixtures.Source().ReadText("weapons.json");

            string gunWithoutMagazine = BuildFixtures.Mutate(weapons, root => BuildFixtures.Entry(root, BuildFixtures.Gun).Remove("magazine"));
            Assert.IsTrue(HasIssue(Load(BuildFixtures.Source().Set("weapons.json", gunWithoutMagazine)), "magazine"));

            string gunWithoutAim = BuildFixtures.Mutate(weapons, root => BuildFixtures.Entry(root, BuildFixtures.Gun).Remove("aim"));
            Assert.IsTrue(HasIssue(Load(BuildFixtures.Source().Set("weapons.json", gunWithoutAim)), "aim"));

            string swordWithoutCombo = BuildFixtures.Mutate(weapons, root => BuildFixtures.Entry(root, BuildFixtures.Sword).Remove("combo"));
            Assert.IsTrue(HasIssue(Load(BuildFixtures.Source().Set("weapons.json", swordWithoutCombo)), "combo"));

            string swordWithoutLunge = BuildFixtures.Mutate(weapons, root => BuildFixtures.Entry(root, BuildFixtures.Sword)["skill"]["timeline"]["lunge"] = 0);
            Assert.IsTrue(HasIssue(Load(BuildFixtures.Source().Set("weapons.json", swordWithoutLunge)), "skill.timeline.lunge"), "剑的武器技能必须带位移");

            string withRarity = BuildFixtures.Mutate(weapons, root => BuildFixtures.Entry(root, BuildFixtures.Sword)["rarity"] = "rare");
            Assert.IsTrue(HasIssue(Load(BuildFixtures.Source().Set("weapons.json", withRarity)), "rarity"), "品质属于武器实例,不写在定义里");

            string chargedWithoutPierce = BuildFixtures.Mutate(weapons, root => BuildFixtures.Entry(root, BuildFixtures.Gun)["skill"]["projectile"]["pierce"] = 0);
            Assert.IsTrue(HasIssue(Load(BuildFixtures.Source().Set("weapons.json", chargedWithoutPierce)), "skill.projectile.pierce"), "蓄能弹必须能穿透");
        }

        [Test]
        public void 品质参数的校验_高一档品质的槽数或数值不能更低()
        {
            string build = TestData.RealSource().ReadText(BuildConfig.FileName);

            string fewerSlots = BuildFixtures.Mutate(build, root => root["weapons"]["qualities"]["epic"]["modSlots"] = 1);
            Assert.IsTrue(HasIssue(Load(BuildFixtures.Source().Set(BuildConfig.FileName, fewerSlots)), "weapons.qualities.epic.modSlots"));

            string weaker = BuildFixtures.Mutate(build, root => root["weapons"]["qualities"]["rare"]["damageScale"] = 0.9);
            Assert.IsTrue(HasIssue(Load(BuildFixtures.Source().Set(BuildConfig.FileName, weaker)), "weapons.qualities.rare.damageScale"));
        }
    }
}
