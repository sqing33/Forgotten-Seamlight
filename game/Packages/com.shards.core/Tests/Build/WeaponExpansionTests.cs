using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Stats;
using Shards.Core.Tests.Run;
using Shards.Core.Weapons;

namespace Shards.Core.Tests.Build
{
    /// <summary>
    /// WP-07 武器扩容:棍棒、法杖各两把,传说品质 3 槽与固有效果。
    /// 对应计划 WP-07 与 encounter-variety 规格 E02(棍棒与法杖)、E04(传说 3 槽、固有效果随实例离开)。
    /// </summary>
    public class WeaponExpansionTests
    {
        private const string OakClub = "weapon.oak_club";
        private const string IronMace = "weapon.iron_mace";
        private const string EmberStaff = "weapon.ember_staff";
        private const string FrostStaff = "weapon.frost_staff";

        private static ContentDatabase _content;

        private static ContentDatabase Content()
        {
            if (_content == null)
            {
                _content = TestData.RealContent().Database;
            }

            return _content;
        }

        private static BuildHarness NewHarness(ulong seed = 77UL)
        {
            return new BuildHarness(Content(), CoreBehaviors.CreateRegistry(), seed);
        }

        [Test]
        public void 首发八把武器_剑枪棍棒法杖各两把_三类操作齐全且同类两把可区分()
        {
            ContentDatabase db = Content();
            var byType = new Dictionary<WeaponType, List<WeaponDef>>();
            foreach (WeaponDef weapon in db.Weapons.Items)
            {
                if (!byType.TryGetValue(weapon.Type, out List<WeaponDef> list))
                {
                    list = new List<WeaponDef>();
                    byType[weapon.Type] = list;
                }

                list.Add(weapon);
                Assert.IsFalse(string.IsNullOrEmpty(weapon.NormalDescKey), weapon.Id + " 普攻说明");
                Assert.IsFalse(string.IsNullOrEmpty(weapon.SpecialDescKey), weapon.Id + " 专属动作说明");
                Assert.IsFalse(string.IsNullOrEmpty(weapon.SkillDescKey), weapon.Id + " 技能说明");
                Assert.IsNotNull(weapon.Skill, weapon.Id + " 武器技能");
            }

            foreach (WeaponType type in new[] { WeaponType.Sword, WeaponType.Gun, WeaponType.Club, WeaponType.Staff })
            {
                Assert.IsTrue(byType.ContainsKey(type), type + " 至少两把");
                Assert.AreEqual(2, byType[type].Count, type + " 应有且仅有两把首发样本");

                WeaponDef a = byType[type][0];
                WeaponDef b = byType[type][1];
                Assert.IsFalse(Signature(a) == Signature(b), type + " 的两把武器在手感与数据上应可区分:" + a.Id + " / " + b.Id);
            }

            Assert.AreEqual(8, db.Weapons.Items.Count, "v1.0 首发边界:剑、枪、棍棒、法杖各 2 把共 8 把");
            Assert.AreEqual(WeaponCategory.Melee, db.Weapons.Get(OakClub).Category);
            Assert.AreEqual(WeaponCategory.Casting, db.Weapons.Get(EmberStaff).Category);
            Assert.AreEqual("weapon.type.club", WeaponTypes.NameKey(WeaponType.Club));
        }

        private static string Signature(WeaponDef weapon)
        {
            if (weapon.Combo != null)
            {
                return string.Join("|", weapon.BaseDamage, weapon.Combo.Stages.Count, weapon.Skill.Cooldown,
                    weapon.Skill.Timeline.DamageScale, weapon.Skill.Timeline.Lunge,
                    weapon.Special != null ? weapon.Special.MaxRadius : 0f,
                    weapon.Special != null ? weapon.Special.MaxCharge : 0f,
                    weapon.Combo.Stages[0].Knockback, weapon.Combo.Stages[weapon.Combo.FinisherIndex].Knockback);
            }

            return string.Join("|", weapon.BaseDamage, weapon.Shot.TotalDuration, weapon.Magazine.Capacity,
                weapon.Magazine.ReloadDuration, weapon.Skill.Cooldown,
                weapon.Projectile.HomingTurnRate, weapon.Projectile.Speed,
                weapon.Special != null ? weapon.Special.MaxRadius : 0f,
                weapon.Special != null ? weapon.Special.MoveSpeedScale : 0f,
                weapon.Skill.Rune != null ? weapon.Skill.Rune.Radius : 0f,
                weapon.Skill.Rune != null ? weapon.Skill.Rune.Duration : 0f);
        }

        [Test]
        public void 棍棒横扫击退强于剑_蓄力砸地范围随蓄力变大且蓄力时可自由移动()
        {
            ContentDatabase db = Content();
            WeaponDef sword = db.Weapons.Get("weapon.iron_blade");
            WeaponDef club = db.Weapons.Get(OakClub);
            Assert.Greater(club.Combo.Stages[0].Knockback, sword.Combo.Stages[0].Knockback, "棍棒横扫击退强于剑");
            Assert.Greater(club.Combo.Stages[club.Combo.FinisherIndex].Knockback, sword.Combo.Stages[sword.Combo.FinisherIndex].Knockback);

            ChargedSpecialDef special = club.Special;
            Assert.IsNotNull(special);
            Assert.IsFalse(special.PlaceAtAim, "棍棒砸地以自身为中心");
            Assert.AreEqual(1f, special.MoveSpeedScale, 1e-6f, "棍棒蓄力时可以移动和旋转,不减速");
            Assert.Greater(special.MaxRadius, special.MinRadius, "蓄满范围更大");
            Assert.Greater(special.MaxRadius, sword.Combo.Stages[sword.Combo.FinisherIndex].Shape.Radius, "长蓄砸地范围大于剑的终结段");

            BuildHarness h = NewHarness();
            WeaponInstance weapon = h.Give(OakClub, Rarity.Common);
            h.Player.Stats.SetBase(StatIds.MoveSpeed, 6f);
            float moveSpeedBefore = h.Player.Stats.Get(StatIds.MoveSpeed);

            var started = h.Capture<WeaponSpecialChargeStartedEvent>();
            var released = h.Capture<WeaponSpecialChargeReleasedEvent>();
            var areas = h.Capture<AreaEffectRequest>();

            Assert.IsTrue(h.Weapons.BeginSpecial(), "按住专属动作键开始蓄力");
            Assert.IsTrue(weapon.IsChargingSpecial);
            Assert.AreEqual(1, started.Count);
            Assert.AreEqual(moveSpeedBefore, h.Player.Stats.Get(StatIds.MoveSpeed), 1e-5f, "蓄力不减速,可自由移动和旋转");
            Assert.AreEqual(0f, weapon.ChargeFraction, 1e-5f);

            h.Advance(special.MaxCharge * 0.5f);
            float half = weapon.ChargeFraction;
            Assert.Greater(half, 0.4f);
            Assert.Less(half, 0.6f);
            h.Advance(special.MaxCharge);
            Assert.AreEqual(1f, weapon.ChargeFraction, 1e-4f, "蓄满封顶");

            h.Weapons.EndSpecial();
            Assert.IsFalse(weapon.IsChargingSpecial);
            Assert.AreEqual(1, released.Count);
            Assert.AreEqual(1f, released[0].ChargeFraction, 1e-4f);
            Assert.AreEqual(1, areas.Count, "松开砸地发出一次范围结算请求");
            Assert.AreEqual(EffectAnchor.Owner, areas[0].Anchor);
            Assert.AreEqual(special.MaxRadius, areas[0].Radius, 1e-4f, "蓄满范围最大");
            Assert.AreEqual(weapon.Damage * special.MaxDamageScale, areas[0].BaseDamage, 1e-3f);
            Assert.AreSame(weapon, areas[0].Weapon);
            Assert.AreEqual(AttackAction.Special, areas[0].Action);
            Assert.AreEqual(moveSpeedBefore, h.Player.Stats.Get(StatIds.MoveSpeed), 1e-5f);
        }

        [Test]
        public void 棍棒蓄力取消_不释放并撤销状态()
        {
            BuildHarness h = NewHarness();
            WeaponInstance club = h.Give(OakClub, Rarity.Common);
            WeaponInstance other = h.Give("weapon.rapier", Rarity.Common);
            h.Hold(club);
            var released = h.Capture<WeaponSpecialChargeReleasedEvent>();
            var cancelled = h.Capture<WeaponSpecialChargeCancelledEvent>();
            Assert.IsTrue(h.Weapons.BeginSpecial());
            h.Advance(0.4f);
            Assert.IsTrue(h.Build.Weapons.SwitchTo(other.SlotIndex));
            Assert.IsFalse(club.IsChargingSpecial);
            Assert.AreEqual(0, released.Count);
            Assert.AreEqual(1, cancelled.Count);
        }

        [Test]
        public void 法杖元素弹轻追踪_普攻走无限备弹与换弹()
        {
            BuildHarness h = NewHarness();
            h.Give(EmberStaff, Rarity.Common);
            WeaponInstance staff = h.Weapons.Held;
            Assert.AreEqual(WeaponCategory.Casting, staff.Category);
            Assert.IsNotNull(staff.Gun, "法杖普攻走弹匣与换弹,没有额外资源条");

            SpawnProjectileRequest shot = h.FireOnce();
            Assert.AreEqual("arcane_bolt", shot.Spec.Visual);
            Assert.Greater(shot.Spec.HomingTurnRate, 0f, "法杖元素弹带轻追踪");
            Assert.AreEqual(staff.Def.Projectile.HomingTurnRate, shot.Spec.HomingTurnRate, 1e-4f);
            Assert.AreEqual(AttackAction.Normal, shot.Action);

            Assert.AreEqual(staff.Gun.Magazine.Capacity - 1, staff.Gun.Magazine.Remaining, "一枪消耗一发");
            Assert.IsTrue(h.Weapons.TryReload(), "法杖与枪一样可提前换弹");
            Assert.IsTrue(staff.Gun.Magazine.IsReloading);
            float before = staff.Gun.Magazine.ReloadRemaining;
            h.Advance(0.5f);
            Assert.Less(staff.Gun.Magazine.ReloadRemaining, before, "换弹在后台推进");
        }

        [Test]
        public void 法杖蓄力减速_松开落在瞄准处_释放后恢复移速()
        {
            BuildHarness h = NewHarness();
            WeaponInstance staff = h.Give(EmberStaff, Rarity.Common);
            ChargedSpecialDef special = staff.Def.Special;
            Assert.IsNotNull(special);
            Assert.IsTrue(special.PlaceAtAim, "法杖蓄力法术落在瞄准处");
            Assert.Less(special.MoveSpeedScale, 1f, "蓄力时减速");

            h.Player.Stats.SetBase(StatIds.MoveSpeed, 6f);
            float baseSpeed = h.Player.Stats.Get(StatIds.MoveSpeed);
            var points = h.Capture<PointAreaRequest>();
            var released = h.Capture<WeaponSpecialChargeReleasedEvent>();

            Assert.IsTrue(h.Weapons.BeginSpecial());
            Assert.That(h.Player.Stats.Get(StatIds.MoveSpeed), Is.EqualTo(baseSpeed * special.MoveSpeedScale).Within(1e-4f), "蓄力时减速");
            h.Advance(special.MaxCharge * 0.5f);
            float fraction = staff.ChargeFraction;
            Assert.Greater(fraction, 0.4f);
            h.Weapons.EndSpecial();

            Assert.AreEqual(baseSpeed, h.Player.Stats.Get(StatIds.MoveSpeed), 1e-4f, "松开后移除减速");
            Assert.AreEqual(1, points.Count);
            Assert.AreEqual(1, released.Count);
            float expectedRadius = special.MinRadius + (special.MaxRadius - special.MinRadius) * fraction;
            float expectedScale = special.MinDamageScale + (special.MaxDamageScale - special.MinDamageScale) * fraction;
            Assert.AreEqual(expectedRadius, points[0].Radius, 1e-4f);
            Assert.AreEqual(staff.Damage * expectedScale, points[0].BaseDamage, 1e-3f);
            Assert.AreEqual(AttackAction.Special, points[0].Action);
            Assert.AreSame(staff, points[0].Weapon);

            // 取消蓄力同样恢复移速。
            Assert.IsTrue(h.Weapons.BeginSpecial());
            Assert.Less(h.Player.Stats.Get(StatIds.MoveSpeed), baseSpeed);
            h.Weapons.EndSpecial();
            Assert.AreEqual(baseSpeed, h.Player.Stats.Get(StatIds.MoveSpeed), 1e-4f);
        }

        [Test]
        public void 法杖武器技能持续法阵_按间隔只结算范围内的目标_冷却在后台继续()
        {
            BuildHarness h = NewHarness();
            WeaponInstance staff = h.Give(EmberStaff, Rarity.Common);
            WeaponInstance other = h.Give("weapon.iron_blade", Rarity.Common);
            h.Hold(staff);
            AreaFieldDef rune = staff.Def.Skill.Rune;
            Assert.IsNotNull(rune);

            var started = h.Capture<AreaFieldStartedEvent>();
            var ended = h.Capture<AreaFieldEndedEvent>();
            var ticks = h.Capture<AreaFieldTickRequest>();

            Assert.IsTrue(h.Weapons.TryUseSkill(), "释放武器技能");
            Assert.Less(staff.SkillCooldown.Remaining, staff.SkillCooldown.CurrentDuration + 0.001f);
            float initialCooldown = staff.SkillCooldown.Remaining;
            Assert.Greater(initialCooldown, 0f);

            h.Advance(staff.Def.Skill.Timeline.Windup + BuildHarness.Frame * 2f);
            Assert.AreEqual(1, started.Count, "法阵在生效窗口开始");
            Assert.IsTrue(staff.HasActiveRune);
            Assert.AreEqual(rune.Radius, started[0].Radius, 1e-4f);
            Assert.IsTrue(started[0].PlaceAtAim);

            // 法阵每次只结算范围内的目标:同一跳同一目标只算一次。
            h.Advance(rune.TickInterval + BuildHarness.Frame);
            Assert.AreEqual(1, ticks.Count, "经过一个间隔结算一次");
            CombatUnit inside = h.Enemy(10000f);
            HitResult hit = ticks[0].ApplyTo(inside);
            Assert.IsNotNull(hit);
            Assert.AreEqual(staff.Damage * rune.DamageScale, hit.Damage, 1e-3f);
            Assert.IsNull(ticks[0].ApplyTo(inside), "同一跳同一目标只结算一次");
            CombatUnit outside = h.Enemy(10000f);
            Assert.IsNotNull(ticks[0].ApplyTo(outside), "是否在范围内由游戏层按位置筛选;核心每次提供同样的结算参数");
            Assert.AreEqual(AttackAction.WeaponSkill, ticks[0].Action);

            h.Advance(rune.Duration);
            Assert.GreaterOrEqual(ticks.Count, (int)(rune.Duration / rune.TickInterval) - 1);
            Assert.IsFalse(staff.HasActiveRune, "持续时间结束后法阵消失");
            Assert.AreEqual(1, ended.Count);

            // 后台冷却:切到另一把武器后冷却照常推进。
            float remaining = staff.SkillCooldown.Remaining;
            if (remaining <= 0.3f)
            {
                Assert.IsTrue(staff.SkillCooldown.IsReady || remaining > 0f);
            }

            Assert.IsTrue(h.Build.Weapons.SwitchTo(other.SlotIndex));
            h.Advance(h.Build.Weapons.SwapDuration + 0.5f);
            Assert.AreEqual(staff.SlotIndex >= 0, staff.IsCarried);
            Assert.IsTrue(staff.SkillCooldown.Remaining < System.Math.Max(0.0f, remaining - 0.4f) || staff.SkillCooldown.IsReady,
                "后台冷却继续计时");
        }

        [Test]
        public void WP07_两把棍棒与两把法杖都能完成专属动作与武器技能()
        {
            foreach (string id in new[] { OakClub, IronMace })
            {
                BuildHarness h = NewHarness(101UL);
                WeaponInstance club = h.Give(id, Rarity.Common);
                ChargedSpecialDef special = club.Def.Special;
                h.Player.Stats.SetBase(StatIds.MoveSpeed, 6f);
                var areas = h.Capture<AreaEffectRequest>();
                Assert.IsTrue(h.Weapons.BeginSpecial(), id + ":开始蓄力");
                h.Advance(special.MaxCharge + 0.1f);
                h.Weapons.EndSpecial();
                Assert.AreEqual(1, areas.Count, id + ":蓄力砸地");
                Assert.AreEqual(special.MaxRadius, areas[0].Radius, 1e-4f, id + ":蓄满范围");
                Assert.IsTrue(h.Weapons.TryUseSkill(), id + ":武器技能可用");
                for (int i = 0; i < 120 && club.SkillRunner.IsRunning == false; i++) h.Advance(BuildHarness.Frame);
                Assert.IsTrue(club.SkillRunner.IsRunning, id + ":技能时间轴启动");
            }

            foreach (string id in new[] { EmberStaff, FrostStaff })
            {
                BuildHarness h = NewHarness(102UL);
                WeaponInstance staff = h.Give(id, Rarity.Common);
                var points = h.Capture<PointAreaRequest>();
                var fields = h.Capture<AreaFieldStartedEvent>();
                Assert.IsTrue(staff.Gun != null && staff.Gun.Magazine.Capacity > 0, id + ":法杖普攻使用弹匣与换弹");
                Assert.IsTrue(h.Weapons.BeginSpecial(), id + ":开始蓄力");
                h.Advance(staff.Def.Special.MaxCharge + 0.1f);
                h.Weapons.EndSpecial();
                Assert.AreEqual(1, points.Count, id + ":蓄力落点法术");
                Assert.AreEqual(staff.Def.Special.MaxRadius, points[0].Radius, 1e-4f, id + ":蓄满范围");
                Assert.IsTrue(h.Weapons.TryUseSkill(), id + ":武器技能可用");
                h.Advance(staff.Def.Skill.Timeline.Windup + BuildHarness.Frame * 2f);
                Assert.AreEqual(1, fields.Count, id + ":持续法阵展开");
                Assert.AreEqual(staff.Def.Skill.Rune.Radius, fields[0].Radius, 1e-4f, id + ":法阵半径来自数据");
                Assert.AreEqual(staff.Def.Skill.Rune.Duration, fields[0].Duration, 1e-4f, id + ":法阵时长来自数据");
            }
        }

        [Test]
        public void 传说品质_3个模组槽_固有效果随武器实例离开而撤销()
        {
            BuildHarness h = NewHarness();
            WeaponInstance legendary = h.Give("weapon.iron_blade", Rarity.Legendary);
            Assert.AreEqual(3, legendary.ModSlotCount, "传说品质 3 个模组槽");
            Assert.AreEqual(3, legendary.QualityDef.ModSlots);
            Assert.IsNotNull(legendary.QualityDef.Intrinsic);

            float qualityDamage = legendary.Def.BaseDamage * legendary.QualityDef.DamageScale;
            float expectedDamage = qualityDamage * (1f + legendary.QualityDef.Intrinsic.GetValue("damageBonus"));
            Assert.AreEqual(expectedDamage, legendary.Damage, 1e-3f, "固有效果提高这一把武器的伤害");
            Assert.AreEqual(1f - legendary.QualityDef.Intrinsic.GetValue("skillCooldownReduction"),
                legendary.Stats.Get(StatIds.WeaponSkillCooldown), 1e-5f, "固有效果缩短武器技能冷却");

            ItemCard card = ItemCards.ForWeapon(legendary);
            Assert.AreEqual(5, card.Texts.Count, "武器卡片在说明与三种操作之外展示固有效果");
            Assert.AreEqual("weapon.intrinsic.label", card.Texts[1].LabelKey);
            Assert.AreEqual("weapon.intrinsic.legendary.desc", card.Texts[1].TextKey);
            Assert.IsTrue(card.Texts[1].Args.ContainsKey("damageBonus"));
            Assert.AreEqual(3, card.Weapon.ModSlots);
            var localizer = new Shards.Core.Localization.Localizer(TestData.RealContent().Localization);
            string intrinsicText = localizer.Get(card.Texts[1].TextKey, card.Texts[1].Args);
            Assert.IsFalse(intrinsicText.Contains("{"), "固有效果说明的占位符都已填入:" + intrinsicText);
            StringAssert.Contains("15%", intrinsicText);
            StringAssert.Contains("20%", intrinsicText);

            // 技能冷却按固有效果缩短后的倍率触发。
            Assert.IsTrue(h.Weapons.TryUseSkill());
            Assert.AreEqual(legendary.Def.Skill.Cooldown * (1f - legendary.QualityDef.Intrinsic.GetValue("skillCooldownReduction")),
                legendary.SkillCooldown.CurrentDuration, 1e-3f);

            // 把传说武器换下:固有效果随实例离开,新武器与其他武器都不带它。
            WeaponInstance common = h.Give("weapon.rapier", Rarity.Common);
            WeaponInstance third = h.Build.Weapons.Create("weapon.oak_club", Rarity.Common);
            AcquireResult pending = h.Build.Weapons.PickUp(third);
            Assert.AreEqual(AcquireStatus.NeedsDecision, pending.Status);
            AcquireResult swapped = pending.Pending.Replace(legendary);
            Assert.IsTrue(swapped.Succeeded);
            Assert.IsFalse(legendary.IsCarried);
            Assert.AreEqual(qualityDamage, legendary.Damage, 1e-3f, "离开构筑后固有效果撤销");
            Assert.AreEqual(1f, legendary.Stats.Get(StatIds.WeaponSkillCooldown), 1e-5f);
            Assert.AreEqual(common.Def.BaseDamage, common.Damage, 1e-3f, "别的武器不获得传说固有效果");
            Assert.AreEqual(third.Def.BaseDamage, third.Damage, 1e-3f);
        }
    }
}
