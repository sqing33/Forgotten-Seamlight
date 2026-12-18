using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Enemies;
using Shards.Core.Tests.Difficulty;

namespace Shards.Core.Tests.Enemies
{
    /// <summary>
    /// WP-11 通用敌人补位与词缀:四个通用定位敌人(盾卫、投弹手、支援者、飞行者)与四个词缀
    /// (迅捷、吸血、元素、召援)的数据侧约束、行为类取值与六档覆盖。
    /// </summary>
    public class WP11EnemyAffixExpansionTests
    {
        private static readonly string[] NewEnemies = { "enemy.shield_guard", "enemy.bomber", "enemy.supporter", "enemy.flyer" };
        private static readonly string[] NewAffixes = { "affix.swift", "affix.leech", "affix.elemental", "affix.summon" };

        private static readonly ViewMode[] SixModes =
        {
            ViewMode.FirstPerson, ViewMode.OverShoulder, ViewMode.TopDown3D,
            ViewMode.SideScroll25D, ViewMode.SideScroll2D, ViewMode.TopDown2D,
        };

        private static ContentDatabase Db() => TestData.RealContent().Database;

        [Test]
        public void WP11_四个通用敌人与四个词缀都在正式数据里_词缀共七个()
        {
            foreach (string id in NewEnemies)
            {
                Assert.IsNotNull(Db().Enemies.Get(id), id);
            }

            foreach (string id in NewAffixes)
            {
                Assert.IsNotNull(Db().Affixes.Get(id), id);
            }

            Assert.AreEqual(7, Db().Affixes.Items.Count, "盾/分裂/爆裂 + 迅捷/吸血/元素/召援 共 7 个词缀");
        }

        [Test]
        public void WP11_四个通用敌人都是通用池成员_六档都可出现_都可当精英()
        {
            foreach (string id in NewEnemies)
            {
                EnemyDef def = Db().Enemies.Get(id);
                Assert.IsFalse(def.IsBoss, id);
                Assert.IsFalse(def.IsNative, id + " 应是通用敌人(worlds 为空)");
                Assert.IsTrue(def.CanBeElite, id + " 应有精英版本");
                foreach (ViewMode mode in SixModes)
                {
                    Assert.IsTrue(def.AppearsIn("world.pastoral", mode), id + " / " + mode);
                    Assert.That(EnemyPool.For(Db(), "world.pastoral", mode).Exists(e => e.Id == id), Is.True, id + " / " + mode);
                    Assert.IsTrue(def.AppearsIn("world.other", mode), id + " / " + mode + " 通用");
                }
            }
        }

        [Test]
        public void WP11_四个新敌人的数据分工_盾卫格挡_投弹手落点_支援者支援_飞行者飞行()
        {
            EnemyDef guard = Db().Enemies.Get("enemy.shield_guard");
            Assert.IsNotNull(guard.Guard);
            Assert.That(guard.Guard.Arc, Is.GreaterThan(0f).And.LessThanOrEqualTo(360f));
            Assert.IsNotNull(guard.WeakPoint);
            Assert.AreEqual(WeakPointKind.Back, guard.WeakPoint.Kind);
            Assert.IsTrue(guard.Guard.Covers(0f), "正前方在格挡夹角内");
            Assert.IsFalse(guard.Guard.Covers(180f), "正后方不在格挡夹角内");

            EnemyDef bomber = Db().Enemies.Get("enemy.bomber");
            Assert.IsTrue(bomber.Attacks.Exists(a => a.Delivery == EnemyAttackDelivery.Area && a.Aim == EnemyAttackAim.Ground),
                "投弹手要有落到地面点的范围抛射");
            Assert.IsTrue(bomber.Attacks.Exists(a => a.Delivery == EnemyAttackDelivery.Area && a.Aim == EnemyAttackAim.Ground
                && a.Timeline.Shape.Kind == HitShapeKind.Sphere && a.Timeline.Shape.Radius > 0f));

            EnemyDef supporter = Db().Enemies.Get("enemy.supporter");
            Assert.IsNotNull(supporter.Support);
            Assert.That(supporter.Support.Interval, Is.GreaterThan(0f));
            Assert.That(supporter.Support.Radius, Is.GreaterThan(0f));
            Assert.That(supporter.Support.HealFraction, Is.GreaterThan(0f).And.LessThanOrEqualTo(1f));

            EnemyDef flyer = Db().Enemies.Get("enemy.flyer");
            Assert.IsTrue(flyer.Movement.Flying, "飞行者要能越过地面障碍");
        }

        [Test]
        public void WP11_四个新词缀的行为类与取值字段齐全()
        {
            Assert.AreEqual(SwiftAffix.BehaviorId, Db().Affixes.Get("affix.swift").Behavior);
            Assert.That(Db().Affixes.Get("affix.swift").GetValue(SwiftAffix.SpeedScale), Is.GreaterThan(1f));
            Assert.That(Db().Affixes.Get("affix.swift").GetValue(SwiftAffix.GapScale), Is.GreaterThan(0f).And.LessThanOrEqualTo(1f));
            Assert.That(Db().Affixes.Get("affix.swift").GetValue(SwiftAffix.WindupScale), Is.GreaterThan(0f).And.LessThanOrEqualTo(1f));

            Assert.AreEqual(LeechAffix.BehaviorId, Db().Affixes.Get("affix.leech").Behavior);
            Assert.That(Db().Affixes.Get("affix.leech").GetValue(LeechAffix.HealFraction), Is.GreaterThan(0f).And.LessThanOrEqualTo(1f));
            Assert.That(LeechAffix.HealAmount(Db().Affixes.Get("affix.leech"), 100f), Is.GreaterThan(0f));

            Assert.AreEqual(ElementalAffix.BehaviorId, Db().Affixes.Get("affix.elemental").Behavior);
            Assert.That(ElementalAffix.Stacks(Db().Affixes.Get("affix.elemental")), Is.GreaterThanOrEqualTo(1));
            Assert.AreEqual("status.burn", ElementalAffix.StatusId, "元素沿用 statuses.json 里已有的 status.burn,不新增数值来源");

            Assert.AreEqual(SummonAffix.BehaviorId, Db().Affixes.Get("affix.summon").Behavior);
            Assert.That(SummonAffix.Threshold(Db().Affixes.Get("affix.summon")), Is.GreaterThan(0f).And.LessThanOrEqualTo(1f));
            Assert.That(SummonAffix.CountOf(Db().Affixes.Get("affix.summon")), Is.GreaterThanOrEqualTo(1));
        }

        [Test]
        public void WP11_新词缀的数值缺失或不合规时被启动校验拒绝()
        {
            ContentLoadResult missing = EncounterTestData.LoadWithDef("affixes.json", "affix.swift", def => ((JObject)def["values"]).Remove("speedScale"));
            Assert.IsTrue(EncounterTestData.HasInvalid(missing, "affix.swift", "values.speedScale"), EncounterTestData.Describe(missing));

            ContentLoadResult badGap = EncounterTestData.LoadWithDef("affixes.json", "affix.swift", def => def["values"]["gapScale"] = 0);
            Assert.IsTrue(EncounterTestData.HasInvalid(badGap, "affix.swift", "values.gapScale"), EncounterTestData.Describe(badGap));

            ContentLoadResult zeroHeal = EncounterTestData.LoadWithDef("affixes.json", "affix.leech", def => def["values"]["healFraction"] = 0);
            Assert.IsTrue(EncounterTestData.HasInvalid(zeroHeal, "affix.leech", "values.healFraction"), EncounterTestData.Describe(zeroHeal));

            ContentLoadResult zeroStacks = EncounterTestData.LoadWithDef("affixes.json", "affix.elemental", def => def["values"]["statusStacks"] = 0);
            Assert.IsTrue(EncounterTestData.HasInvalid(zeroStacks, "affix.elemental", "values.statusStacks"), EncounterTestData.Describe(zeroStacks));

            ContentLoadResult zeroCount = EncounterTestData.LoadWithDef("affixes.json", "affix.summon", def => def["values"]["count"] = 0);
            Assert.IsTrue(EncounterTestData.HasInvalid(zeroCount, "affix.summon", "values.count"), EncounterTestData.Describe(zeroCount));

            ContentLoadResult badGuard = EncounterTestData.LoadWithDef("enemies.json", "enemy.shield_guard", def => def["guard"]["arc"] = 0);
            Assert.IsTrue(EncounterTestData.HasInvalid(badGuard, "enemy.shield_guard", "guard.arc"), EncounterTestData.Describe(badGuard));

            ContentLoadResult badSupport = EncounterTestData.LoadWithDef("enemies.json", "enemy.supporter", def => def["support"]["healFraction"] = 0);
            Assert.IsTrue(EncounterTestData.HasInvalid(badSupport, "enemy.supporter", "support.healFraction"), EncounterTestData.Describe(badSupport));
        }

        [Test]
        public void WP11_新敌人的攻击预警都不低于0点4秒且出招后有间隙()
        {
            foreach (string id in NewEnemies)
            {
                EnemyDef def = Db().Enemies.Get(id);
                foreach (EnemyAttackDef attack in def.Attacks)
                {
                    Assert.That(attack.Warning, Is.GreaterThanOrEqualTo(0.4f), id + " " + attack.Id);
                    Assert.That(attack.Gap, Is.GreaterThan(0f), id + " " + attack.Id);
                }
            }
        }
    }
}
