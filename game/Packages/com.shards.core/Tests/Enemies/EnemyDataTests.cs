using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Enemies;
using Shards.Core.Localization;
using Shards.Core.Stats;
using Shards.Core.Tests.Difficulty;

namespace Shards.Core.Tests.Enemies
{
    /// <summary>
    /// 任务 4.3(数据部分):四种敌人、三个词缀、Boss 的数据与启动校验,以及其中能够脱离场景计算的规则。
    /// 对应 enemies 规格的数据侧要求和 combat-core"敌方攻击必须有预警"的时长下限。
    /// </summary>
    public class EnemyDataTests
    {
        private const string Chaser = "enemy.chaser";
        private const string Shooter = "enemy.shooter";
        private const string Charger = "enemy.charger";
        private const string Fluff = "enemy.fluff";
        private const string Scarecrow = "enemy.boss.scarecrow";
        private const string MuZhong = "enemy.boss.mu_zhong";
        private const string ZheCheng = "enemy.boss.zhe_cheng";
        private const string JianYing = "enemy.boss.jian_ying";
        private const string DieQiao = "enemy.boss.die_qiao";
        private const string ZhiYuan = "enemy.boss.zhi_yuan";
        private const string DuanGe = "enemy.boss.duan_ge";
        private const string QueZhen = "enemy.boss.que_zhen";

        private static ContentDatabase Db()
        {
            return TestData.RealContent().Database;
        }

        private static EnemyDef Enemy(string id)
        {
            return Db().Enemies.Get(id);
        }

        private static AffixDef Affix(string id)
        {
            return Db().Affixes.Get(id);
        }

        private static List<string> Ids(IEnumerable<EnemyDef> defs)
        {
            var ids = new List<string>();
            foreach (EnemyDef def in defs)
            {
                ids.Add(def.Id);
            }

            return ids;
        }

        [Test]
        public void 正式数据里有全部常规敌人和一个Boss_七个词缀不变()
        {
            var regular = new List<string>();
            var bosses = new List<string>();
            foreach (EnemyDef def in Db().Enemies.Items)
            {
                (def.IsBoss ? bosses : regular).Add(def.Id);
            }

            CollectionAssert.AreEquivalent(new[]
            {
                Chaser, Shooter, Charger, Fluff, "enemy.paper_shuttle",
                "enemy.pixel_gridhopper", "enemy.overload_wasp",
                "enemy.ukiyo.reefback", "enemy.ukiyo.crestlet",
                "enemy.comic_heavypunch", "enemy.comic_halftone",
                "enemy.clay_lump",
                "enemy.dunhuang_ribbon",
                "enemy.shield_guard", "enemy.bomber", "enemy.supporter", "enemy.flyer",
            }, regular);
            CollectionAssert.AreEquivalent(new[]
            {
                Scarecrow, MuZhong, ZheCheng, JianYing, DieQiao, ZhiYuan, DuanGe, QueZhen,
            }, bosses);

            var affixes = new List<string>();
            foreach (AffixDef def in Db().Affixes.Items)
            {
                affixes.Add(def.Id);
            }

            CollectionAssert.AreEquivalent(new[] { "affix.shield", "affix.split", "affix.explosive", "affix.swift", "affix.leech", "affix.elemental", "affix.summon" }, affixes);
        }

        [Test]
        public void 数据约束_每一次敌方攻击的预警时长都不低于0点4秒()
        {
            Assert.That(Db().Difficulty.EnemyRules.MinWarning, Is.GreaterThanOrEqualTo(0.4f));

            int checkedAttacks = 0;
            foreach (EnemyDef enemy in Db().Enemies.Items)
            {
                foreach (EnemyAttackDef attack in enemy.Attacks)
                {
                    Assert.That(attack.Warning, Is.GreaterThanOrEqualTo(0.4f), enemy.Id + " 的 " + attack.Id);
                    checkedAttacks++;
                }

                if (!enemy.IsBoss)
                {
                    continue;
                }

                // Boss 各阶段可以让出招更快,但缩短之后的预警同样不能低于 0.4 秒。
                foreach (BossPhaseDef phase in enemy.Boss.Phases)
                {
                    foreach (string attackId in phase.Attacks)
                    {
                        float warning = enemy.FindAttack(attackId).Warning * phase.WindupScale;
                        Assert.That(warning, Is.GreaterThanOrEqualTo(0.4f), enemy.Id + " 某阶段的 " + attackId);
                        checkedAttacks++;
                    }
                }
            }

            foreach (AffixDef affix in Db().Affixes.Items)
            {
                if (affix.Attack != null)
                {
                    Assert.That(affix.Attack.Warning, Is.GreaterThanOrEqualTo(0.4f), affix.Id);
                    checkedAttacks++;
                }
            }

            // 基础 4 种各 1 种攻击,纸梭 2、格跳虫 1、过载蜂 2、浮世绘 3、美漫 3、黏土 2、敦煌飘带灵 2,盾卫 1、投弹手 2、支援者 1、飞行者 1,
            // 八位 Boss 各 4 种攻击并各有两个阶段的 3 + 4 次引用,爆裂的爆炸。
            Assert.AreEqual(4 + 2 + 1 + 2 + 3 + 3 + 2 + 2 + 1 + 2 + 1 + 1 + 4 + 7 + 4 + 7 + 6 * (4 + 7) + 1, checkedAttacks);
        }

        [Test]
        public void 预警时长低于下限的敌人攻击被启动校验拒绝()
        {
            ContentLoadResult result = EncounterTestData.LoadWithDef("enemies.json", Chaser, def => def["attacks"][0]["timeline"]["windup"] = 0.3);

            Assert.IsFalse(result.Ok);
            Assert.IsTrue(EncounterTestData.HasInvalid(result, Chaser, "attacks[0].timeline.windup"), EncounterTestData.Describe(result));
            StringAssert.Contains("0.4", EncounterTestData.Describe(result));
        }

        [Test]
        public void Boss阶段把预警缩短到下限以下时被启动校验拒绝()
        {
            // 横扫的起手 0.7 秒,乘 0.5 之后只有 0.35 秒。
            ContentLoadResult result = EncounterTestData.LoadWithDef("enemies.json", Scarecrow, def => def["boss"]["phases"][1]["windupScale"] = 0.5);

            Assert.IsFalse(result.Ok);
            Assert.IsTrue(EncounterTestData.HasInvalid(result, Scarecrow, "boss.phases[1].windupScale"), EncounterTestData.Describe(result));
        }

        [Test]
        public void 词缀自带的攻击预警低于下限时被启动校验拒绝()
        {
            ContentLoadResult result = EncounterTestData.LoadWithDef("affixes.json", "affix.explosive", def => def["attack"]["timeline"]["windup"] = 0.2);

            Assert.IsFalse(result.Ok);
            Assert.IsTrue(EncounterTestData.HasInvalid(result, "affix.explosive", "attack.timeline.windup"), EncounterTestData.Describe(result));
        }

        [Test]
        public void 预警下限本身来自数据表_调高后原本合规的攻击被拒绝()
        {
            ContentLoadResult result = EncounterTestData.LoadWithDifficulty(root => root["enemyRules"]["minWarning"] = 0.55);

            // 追击者 0.5 秒、絮团 0.4 秒的起手现在都低于下限。
            Assert.IsTrue(EncounterTestData.HasInvalid(result, Chaser, "attacks[0].timeline.windup"), EncounterTestData.Describe(result));
            Assert.IsTrue(EncounterTestData.HasInvalid(result, Fluff, "attacks[0].timeline.windup"), EncounterTestData.Describe(result));
            Assert.IsFalse(EncounterTestData.HasInvalid(result, Shooter, "attacks[0].timeline.windup"));
        }

        [Test]
        public void 没有预警或出招后没有间隙的攻击被启动校验拒绝()
        {
            ContentLoadResult noWarning = EncounterTestData.LoadWithDef("enemies.json", Shooter, def => def["attacks"][0]["timeline"]["windup"] = 0);
            Assert.IsTrue(EncounterTestData.HasInvalid(noWarning, Shooter, "attacks[0].timeline.windup"), EncounterTestData.Describe(noWarning));

            ContentLoadResult noGap = EncounterTestData.LoadWithDef("enemies.json", Chaser, def => def["attacks"][0]["gap"] = 0);
            Assert.IsTrue(EncounterTestData.HasInvalid(noGap, Chaser, "attacks[0].gap"), EncounterTestData.Describe(noGap));

            ContentLoadResult noAttack = EncounterTestData.LoadWithDef("enemies.json", Chaser, def => def["attacks"] = new JArray());
            Assert.IsTrue(EncounterTestData.HasInvalid(noAttack, Chaser, "attacks"), EncounterTestData.Describe(noAttack));
        }

        [Test]
        public void 每种敌人都有接近或保持距离的参数_带预警的攻击和出招后的间隙()
        {
            foreach (EnemyDef enemy in Db().Enemies.Items)
            {
                Assert.That(enemy.Movement.Speed, Is.GreaterThan(0f), enemy.Id);
                Assert.That(enemy.Attacks.Count, Is.GreaterThanOrEqualTo(1), enemy.Id);
                foreach (EnemyAttackDef attack in enemy.Attacks)
                {
                    Assert.That(attack.Warning, Is.GreaterThan(0f), enemy.Id);
                    Assert.That(attack.Gap, Is.GreaterThan(0f), enemy.Id);
                    Assert.IsNotNull(attack.Timeline.Shape, enemy.Id);
                }
            }

            // 射手保持距离并用投射物;追击者贴身;冲锋者直线突进。
            Assert.IsNotNull(Enemy(Shooter).Movement.PreferredRange);
            Assert.AreEqual(EnemyAttackDelivery.Projectile, Enemy(Shooter).Attacks[0].Delivery);
            Assert.IsNotNull(Enemy(Shooter).Attacks[0].Projectile);
            Assert.IsNull(Enemy(Chaser).Movement.PreferredRange);
            Assert.AreEqual(EnemyAttackDelivery.Melee, Enemy(Chaser).Attacks[0].Delivery);
            Assert.AreEqual(EnemyAttackDelivery.Charge, Enemy(Charger).Attacks[0].Delivery);
            Assert.That(Enemy(Charger).Attacks[0].Timeline.Lunge, Is.GreaterThan(0f));
        }

        [Test]
        public void 敌人与词缀的名称和说明都是简体中文文本_说明里的数字来自数据()
        {
            var localizer = new Localizer(TestData.RealContent().Localization);

            Assert.AreEqual("追击者", localizer.Get(Enemy(Chaser).NameKey));
            Assert.AreEqual("射手", localizer.Get(Enemy(Shooter).NameKey));
            Assert.AreEqual("冲锋者", localizer.Get(Enemy(Charger).NameKey));
            Assert.AreEqual("絮团", localizer.Get(Enemy(Fluff).NameKey));
            Assert.AreEqual("裂隙稻草人", localizer.Get(Enemy(Scarecrow).NameKey));
            Assert.AreEqual("护盾", localizer.Get(Affix("affix.shield").NameKey));
            Assert.AreEqual("分裂", localizer.Get(Affix("affix.split").NameKey));
            Assert.AreEqual("爆裂", localizer.Get(Affix("affix.explosive").NameKey));

            foreach (AffixDef affix in Db().Affixes.Items)
            {
                LocalizedText text = localizer.GetText(affix.DescKey, affix.CreateLocArgs());
                Assert.IsFalse(text.IsMissing, affix.Id);
                Assert.That(text.ToString().Length, Is.GreaterThan(10), affix.Id);
                StringAssert.DoesNotContain("{", text.ToString());
            }

            AffixDef explosive = Affix("affix.explosive");
            string desc = localizer.Get(explosive.DescKey, explosive.CreateLocArgs());
            StringAssert.Contains("0.9", desc);
            StringAssert.Contains("18", desc);
            StringAssert.Contains("25%", localizer.Get(Affix("affix.shield").DescKey, Affix("affix.shield").CreateLocArgs()));
        }

        [Test]
        public void 场景_原生敌人只在本世界出现()
        {
            foreach (ViewMode mode in EncounterTestData.Phase1Modes)
            {
                CollectionAssert.Contains(Ids(EnemyPool.For(Db(), EncounterTestData.Pastoral, mode)), Fluff);

                // 非田园世界的房间里不会出现絮团。
                CollectionAssert.DoesNotContain(Ids(EnemyPool.For(Db(), EncounterTestData.OtherWorld, mode)), Fluff);
            }

            Assert.IsTrue(Enemy(Fluff).IsNative);
        }

        [Test]
        public void 场景_通用敌人跨世界出现()
        {
            foreach (ViewMode mode in EncounterTestData.Phase1Modes)
            {
                foreach (string world in new[] { EncounterTestData.Pastoral, EncounterTestData.OtherWorld })
                {
                    List<string> pool = Ids(EnemyPool.For(Db(), world, mode));
                    CollectionAssert.Contains(pool, Chaser);
                    CollectionAssert.Contains(pool, Shooter);
                    CollectionAssert.Contains(pool, Charger);
                }
            }

            Assert.IsFalse(Enemy(Chaser).IsNative);
        }

        [Test]
        public void 第一阶段的四种敌人在三个第一阶段档位下都能出现_Boss只在田园的越肩档位()
        {
            foreach (string id in new[] { Chaser, Shooter, Charger, Fluff })
            {
                foreach (ViewMode mode in EncounterTestData.Phase1Modes)
                {
                    Assert.IsTrue(Enemy(id).AppearsIn(EncounterTestData.Pastoral, mode), id + " / " + mode);
                }

                Assert.IsFalse(Enemy(id).AppearsIn(EncounterTestData.Pastoral, ViewMode.SideScroll2D), id);
            }

            CollectionAssert.AreEqual(new[] { Scarecrow, MuZhong }, Ids(EnemyPool.BossesFor(Db(), EncounterTestData.Pastoral, ViewMode.OverShoulder)));
            Assert.AreEqual(0, EnemyPool.BossesFor(Db(), EncounterTestData.Pastoral, ViewMode.TopDown2D).Count);
            Assert.AreEqual(0, EnemyPool.BossesFor(Db(), EncounterTestData.OtherWorld, ViewMode.OverShoulder).Count);

            // Boss 不进编组器的敌人池。
            CollectionAssert.DoesNotContain(Ids(EnemyPool.For(Db(), EncounterTestData.Pastoral, ViewMode.OverShoulder)), Scarecrow);
        }

        [Test]
        public void 絮团成群出现_生命很低_受风影响更大()
        {
            EnemyDef fluff = Enemy(Fluff);

            Assert.That(fluff.GroupMin, Is.GreaterThanOrEqualTo(3));
            Assert.That(fluff.GroupMax, Is.GreaterThanOrEqualTo(fluff.GroupMin));
            foreach (string id in new[] { Chaser, Shooter, Charger })
            {
                Assert.That(fluff.Health, Is.LessThan(Enemy(id).Health * 0.5f), id);
                Assert.That(fluff.Movement.WindFactor, Is.GreaterThan(Enemy(id).Movement.WindFactor), id);
                Assert.AreEqual(1, Enemy(id).GroupMax, id);
            }
        }

        [Test]
        public void 场景_背后弱点()
        {
            EnemyDef charger = Enemy(Charger);
            Assert.IsNotNull(charger.WeakPoint);
            Assert.AreEqual(WeakPointKind.Back, charger.WeakPoint.Kind);

            // 朝向判定:攻击者在正后方或后方一定夹角内算命中弱点,正面和侧面不算。
            Assert.IsTrue(charger.WeakPoint.IsHit(180f));
            Assert.IsTrue(charger.WeakPoint.IsHit(-170f));
            Assert.IsTrue(charger.WeakPoint.IsHit(180f - charger.WeakPoint.Arc * 0.5f));
            Assert.IsFalse(charger.WeakPoint.IsHit(0f));
            Assert.IsFalse(charger.WeakPoint.IsHit(90f));
            Assert.IsFalse(charger.WeakPoint.IsHit(180f - charger.WeakPoint.Arc * 0.5f - 1f));

            // 从背后命中冲锋者,伤害高于从正面命中。
            CombatContext context = TestData.NewCombat(1);
            CombatUnit player = context.CreatePlayer("player", 100f);
            EnemyStats stats = EnemyRules.Resolve(charger, false, null, 1f, 1f);
            CombatUnit front = EnemyRules.CreateUnit(context, "charger-front", charger, stats);
            CombatUnit back = EnemyRules.CreateUnit(context, "charger-back", charger, stats);

            HitResult fromFront = context.Hits.Resolve(new HitRequest { Attacker = player, Target = front, BaseDamage = 10f, Kind = AttackKind.Melee, AttackId = context.NextAttackId(), CanCrit = false, HitWeakPoint = charger.WeakPoint.IsHit(0f) });
            HitResult fromBack = context.Hits.Resolve(new HitRequest { Attacker = player, Target = back, BaseDamage = 10f, Kind = AttackKind.Melee, AttackId = context.NextAttackId(), CanCrit = false, HitWeakPoint = charger.WeakPoint.IsHit(180f) });

            Assert.AreEqual(10f, fromFront.Damage, 1e-4f);
            Assert.AreEqual(10f * charger.WeakPoint.DamageMultiplier.Value, fromBack.Damage, 1e-4f);
            Assert.That(fromBack.Damage, Is.GreaterThan(fromFront.Damage));
            Assert.IsTrue(fromBack.IsWeakPoint);

            // 其他三种敌人没有弱点。
            Assert.IsNull(Enemy(Chaser).WeakPoint);
            Assert.IsNull(Enemy(Shooter).WeakPoint);
            Assert.IsNull(Enemy(Fluff).WeakPoint);
        }

        [Test]
        public void 精英是普通敌人的强化版本_体型更大_生命和韧性更高_硬直后有免疫时间()
        {
            foreach (string id in new[] { Chaser, Shooter, Charger })
            {
                EnemyDef def = Enemy(id);
                Assert.IsTrue(def.CanBeElite, id);

                EnemyStats normal = EnemyRules.Resolve(def, false, null, 1f, 1f);
                EnemyStats elite = EnemyRules.Resolve(def, true, new[] { "affix.shield" }, 1f, 1f);

                Assert.AreEqual(def.Health, normal.MaxHealth, 1e-4f);
                Assert.AreEqual(1f, normal.SizeScale, 1e-6f);
                Assert.That(elite.SizeScale, Is.GreaterThan(normal.SizeScale), id);
                Assert.That(elite.MaxHealth, Is.GreaterThan(normal.MaxHealth * 1.5f), id);
                Assert.That(elite.Poise.Toughness, Is.GreaterThan(normal.Poise.Toughness * 1.5f), id);
                Assert.That(elite.Poise.StaggerImmunity, Is.GreaterThan(0f), id);
                Assert.AreEqual(0f, normal.Poise.StaggerImmunity, 1e-6f);
                CollectionAssert.AreEqual(new[] { "affix.shield" }, elite.Affixes);
                Assert.AreEqual(0, normal.Affixes.Count);
            }

            // 絮团没有精英版本。
            Assert.IsFalse(Enemy(Fluff).CanBeElite);
            Assert.Throws<ArgumentException>(() => EnemyRules.Resolve(Enemy(Fluff), true, null, 1f, 1f));
        }

        [Test]
        public void 敌人的实际数值叠加动态难度的生命与伤害倍率()
        {
            EnemyDef chaser = Enemy(Chaser);
            EnemyStats stats = EnemyRules.Resolve(chaser, true, new[] { "affix.split" }, 1.2f, 1.1f);

            Assert.AreEqual(chaser.Health * chaser.Elite.HealthScale * 1.2f, stats.MaxHealth, 1e-3f);
            Assert.AreEqual(1.1f, stats.DamageMultiplier, 1e-6f);

            // 伤害倍率设在战斗单位的"造成的伤害倍率"上:攻击的基础伤害直接取数据里的 damage。
            CombatContext context = TestData.NewCombat(7);
            CombatUnit enemy = EnemyRules.CreateUnit(context, "elite-chaser", chaser, stats);
            CombatUnit target = context.CreateUnit("target", Faction.Player, 1000f);
            HitResult hit = context.Hits.Resolve(new HitRequest { Attacker = enemy, Target = target, BaseDamage = chaser.Attacks[0].Damage, Kind = AttackKind.Melee, AttackId = context.NextAttackId(), CanCrit = false });

            Assert.AreEqual(chaser.Attacks[0].Damage * 1.1f, hit.Damage, 1e-3f);
            Assert.AreEqual(stats.MaxHealth, enemy.MaxHealth, 1e-3f);
            Assert.AreEqual(Faction.Enemy, enemy.Faction);
            Assert.AreEqual(chaser.Poise.Toughness * chaser.Elite.ToughnessScale, enemy.Stats.Get(StatIds.Toughness), 1e-3f);
        }

        [Test]
        public void 场景_分裂词缀()
        {
            AffixDef split = Affix("affix.split");
            EnemyDef chaser = Enemy(Chaser);
            EnemyStats parent = EnemyRules.Resolve(chaser, true, new[] { "affix.split", "affix.explosive" }, 1.2f, 1.1f);

            IReadOnlyList<EnemyStats> children = SplitAffix.CreateChildren(split, chaser, parent);

            // 分裂成两个较小、生命更低且不带分裂词缀的个体。
            Assert.AreEqual(2, children.Count);
            foreach (EnemyStats child in children)
            {
                Assert.AreEqual(Chaser, child.EnemyId);
                Assert.That(child.SizeScale, Is.LessThan(parent.SizeScale));
                Assert.That(child.MaxHealth, Is.LessThan(parent.MaxHealth));
                Assert.That(child.MaxHealth, Is.GreaterThan(0f));
                CollectionAssert.DoesNotContain(child.Affixes, "affix.split");
                Assert.AreEqual(0, child.Affixes.Count);
                Assert.IsFalse(child.IsElite);
                Assert.AreEqual(parent.DamageMultiplier, child.DamageMultiplier, 1e-6f);
                Assert.AreEqual(parent.MaxHealth * split.GetValue(SplitAffix.ChildHealthFraction), child.MaxHealth, 1e-3f);

                // 分裂出的个体可以直接建成战斗单位。
                CombatUnit unit = EnemyRules.CreateUnit(TestData.NewCombat(3), "child", chaser, child);
                Assert.AreEqual(child.MaxHealth, unit.MaxHealth, 1e-3f);
            }
        }

        [Test]
        public void 场景_爆裂词缀_数据侧()
        {
            AffixDef explosive = Affix("affix.explosive");

            // 被击败后先有范围预警,短暂延迟后爆炸:爆炸是一次带预警、不可弹反、以尸体为中心的范围攻击。
            Assert.IsNotNull(explosive.Attack);
            Assert.AreEqual(EnemyAttackDelivery.Area, explosive.Attack.Delivery);
            Assert.AreEqual(EnemyAttackAim.Self, explosive.Attack.Aim);
            Assert.IsFalse(explosive.Attack.Parryable);
            Assert.That(ExplosiveAffix.Delay(explosive), Is.GreaterThanOrEqualTo(0.4f));
            Assert.AreEqual(HitShapeKind.Sphere, explosive.Attack.Timeline.Shape.Kind);
            Assert.That(explosive.Attack.Timeline.Shape.Radius, Is.GreaterThan(0f));
            Assert.That(explosive.Attack.Damage, Is.GreaterThan(0f));
        }

        [Test]
        public void 护盾词缀的护盾量按生命上限的比例计算()
        {
            AffixDef shield = Affix("affix.shield");

            Assert.AreEqual(200f * shield.GetValue(ShieldAffix.ShieldFraction), ShieldAffix.ShieldAmount(shield, 200f), 1e-4f);
            Assert.That(shield.GetValue(ShieldAffix.Interval), Is.GreaterThan(0f));
        }

        [Test]
        public void 词缀缺少行为类要读的数值或取值不合规时被启动校验拒绝()
        {
            ContentLoadResult missing = EncounterTestData.LoadWithDef("affixes.json", "affix.shield", def => ((JObject)def["values"]).Remove("interval"));
            Assert.IsTrue(EncounterTestData.HasInvalid(missing, "affix.shield", "values.interval"), EncounterTestData.Describe(missing));

            ContentLoadResult oneChild = EncounterTestData.LoadWithDef("affixes.json", "affix.split", def => def["values"]["childCount"] = 1);
            Assert.IsTrue(EncounterTestData.HasInvalid(oneChild, "affix.split", "values.childCount"), EncounterTestData.Describe(oneChild));

            ContentLoadResult bigChild = EncounterTestData.LoadWithDef("affixes.json", "affix.split", def => def["values"]["childHealthFraction"] = 1.0);
            Assert.IsTrue(EncounterTestData.HasInvalid(bigChild, "affix.split", "values.childHealthFraction"), EncounterTestData.Describe(bigChild));

            ContentLoadResult noExplosion = EncounterTestData.LoadWithDef("affixes.json", "affix.explosive", def => def.Remove("attack"));
            Assert.IsTrue(EncounterTestData.HasInvalid(noExplosion, "affix.explosive", "attack"), EncounterTestData.Describe(noExplosion));

            ContentLoadResult parryable = EncounterTestData.LoadWithDef("affixes.json", "affix.explosive", def => def["attack"]["timeline"]["parryable"] = true);
            Assert.IsTrue(EncounterTestData.HasInvalid(parryable, "affix.explosive", "attack.timeline.parryable"), EncounterTestData.Describe(parryable));

            ContentLoadResult free = EncounterTestData.LoadWithDef("affixes.json", "affix.split", def => def["cost"] = 0);
            Assert.IsTrue(EncounterTestData.HasInvalid(free, "affix.split", "cost"), EncounterTestData.Describe(free));

            ContentLoadResult unknown = EncounterTestData.LoadWithDef("affixes.json", "affix.split", def => def["behavior"] = "affix.nothing");
            Assert.IsFalse(unknown.Ok);
            StringAssert.Contains("affix.nothing", EncounterTestData.Describe(unknown));
        }

        [Test]
        public void Boss裂隙稻草人有两个阶段_多种带预警的攻击_其中包含不可弹反的攻击()
        {
            EnemyDef boss = Enemy(Scarecrow);
            Assert.IsTrue(boss.IsBoss);
            Assert.AreEqual(2, boss.Boss.PhaseCount);

            // 一阶段:横扫(可弹反)、种子弹幕(受风影响)、砸地(不可弹反的圆形范围)。
            BossPhaseDef first = boss.Boss.Phases[0];
            CollectionAssert.AreEquivalent(new[] { "sweep", "seedBarrage", "slam" }, first.Attacks);
            Assert.IsTrue(boss.FindAttack("sweep").Parryable);
            Assert.That(boss.FindAttack("seedBarrage").Projectile.WindFactor, Is.GreaterThan(0f));
            Assert.IsFalse(boss.FindAttack("slam").Parryable);
            Assert.AreEqual(HitShapeKind.Sphere, boss.FindAttack("slam").Timeline.Shape.Kind);

            // 生命降到一半转阶段;二阶段出招更快,新增沿风向的直线阵风(不可弹反),并召来絮团。
            BossPhaseDef second = boss.Boss.Phases[1];
            Assert.AreEqual(0.5f, second.HealthThreshold, 1e-6f);
            CollectionAssert.IsSubsetOf(first.Attacks, second.Attacks);
            CollectionAssert.Contains(second.Attacks, "gust");
            CollectionAssert.DoesNotContain(first.Attacks, "gust");
            Assert.IsFalse(boss.FindAttack("gust").Parryable);
            Assert.AreEqual(EnemyAttackAim.Wind, boss.FindAttack("gust").Aim);
            Assert.AreEqual(HitShapeKind.Line, boss.FindAttack("gust").Timeline.Shape.Kind);
            Assert.That(second.GapScale, Is.LessThan(first.GapScale));
            Assert.AreEqual(Fluff, second.Summon.Enemy);
            Assert.IsNull(first.Summon);

            Assert.That(boss.Boss.TransitionDuration, Is.GreaterThan(0f));
            Assert.That(boss.Poise.StaggerImmunity, Is.GreaterThan(0f));
            Assert.That(boss.Poise.Toughness, Is.GreaterThan(Enemy(Charger).Poise.Toughness * 2f));
        }

        [Test]
        public void 场景_进入第二阶段_阶段分界由生命比例决定()
        {
            BossDef boss = Enemy(Scarecrow).Boss;

            Assert.AreEqual(0, boss.PhaseIndexAt(1f));
            Assert.AreEqual(0, boss.PhaseIndexAt(0.51f));
            Assert.AreEqual(1, boss.PhaseIndexAt(0.5f));
            Assert.AreEqual(1, boss.PhaseIndexAt(0.01f));
        }

        [Test]
        public void 不符合Boss战要求的Boss数据被启动校验拒绝()
        {
            ContentLoadResult onePhase = EncounterTestData.LoadWithDef("enemies.json", Scarecrow, def => ((JArray)def["boss"]["phases"]).RemoveAt(1));
            Assert.IsTrue(EncounterTestData.HasInvalid(onePhase, Scarecrow, "boss.phases"), EncounterTestData.Describe(onePhase));

            ContentLoadResult allParryable = EncounterTestData.LoadWithDef("enemies.json", Scarecrow, def =>
            {
                foreach (JToken attack in def["attacks"])
                {
                    attack["timeline"]["parryable"] = true;
                }
            });
            Assert.IsTrue(EncounterTestData.HasInvalid(allParryable, Scarecrow, "attacks"), EncounterTestData.Describe(allParryable));

            ContentLoadResult unknownAttack = EncounterTestData.LoadWithDef("enemies.json", Scarecrow, def => def["boss"]["phases"][1]["attacks"][3] = "tornado");
            Assert.IsTrue(EncounterTestData.HasInvalid(unknownAttack, Scarecrow, "boss.phases[1].attacks[3]"), EncounterTestData.Describe(unknownAttack));

            ContentLoadResult samePhases = EncounterTestData.LoadWithDef("enemies.json", Scarecrow, def => ((JArray)def["boss"]["phases"][1]["attacks"]).RemoveAt(3));
            Assert.IsTrue(EncounterTestData.HasInvalid(samePhases, Scarecrow, "boss.phases[1].attacks"), EncounterTestData.Describe(samePhases));

            ContentLoadResult badThreshold = EncounterTestData.LoadWithDef("enemies.json", Scarecrow, def => def["boss"]["phases"][1]["healthThreshold"] = 1.0);
            Assert.IsTrue(EncounterTestData.HasInvalid(badThreshold, Scarecrow, "boss.phases[1].healthThreshold"), EncounterTestData.Describe(badThreshold));

            ContentLoadResult noImmunity = EncounterTestData.LoadWithDef("enemies.json", Scarecrow, def => def["poise"]["staggerImmunity"] = 0);
            Assert.IsTrue(EncounterTestData.HasInvalid(noImmunity, Scarecrow, "poise.staggerImmunity"), EncounterTestData.Describe(noImmunity));
        }

        [Test]
        public void Boss召唤的敌人必须存在且不能是Boss()
        {
            ContentLoadResult dangling = EncounterTestData.LoadWithDef("enemies.json", Scarecrow, def => def["boss"]["phases"][1]["summon"]["enemy"] = "enemy.nothing");
            bool found = false;
            foreach (ContentIssue issue in dangling.Issues)
            {
                found |= issue.Code == ContentIssueCode.DanglingReference && issue.Id == Scarecrow && issue.Field == "boss.phases[1].summon.enemy";
            }

            Assert.IsTrue(found, EncounterTestData.Describe(dangling));

            ContentLoadResult summonBoss = EncounterTestData.LoadWithDef("enemies.json", Scarecrow, def => def["boss"]["phases"][1]["summon"]["enemy"] = Scarecrow);
            Assert.IsTrue(EncounterTestData.HasInvalid(summonBoss, Scarecrow, "boss.phases[1].summon.enemy"), EncounterTestData.Describe(summonBoss));
        }

        [TestCase("health", 0.0, "health")]
        [TestCase("cost", 0.0, "cost")]
        [TestCase("spawnWeight", -1.0, "spawnWeight")]
        [TestCase("maxPerRoom", -1.0, "maxPerRoom")]
        public void 取值不合规的敌人定义被启动校验拒绝(string property, double value, string field)
        {
            ContentLoadResult result = EncounterTestData.LoadWithDef("enemies.json", Chaser, def => def[property] = value);

            Assert.IsTrue(EncounterTestData.HasInvalid(result, Chaser, field), EncounterTestData.Describe(result));
        }

        [Test]
        public void 敌人的出现范围_精英版本_成群提示和弱点不合规时被启动校验拒绝()
        {
            ContentLoadResult noModes = EncounterTestData.LoadWithDef("enemies.json", Chaser, def => def["viewModes"] = new JArray());
            Assert.IsTrue(EncounterTestData.HasInvalid(noModes, Chaser, "viewModes"), EncounterTestData.Describe(noModes));

            ContentLoadResult unknownMode = EncounterTestData.LoadWithDef("enemies.json", Chaser, def => def["viewModes"] = new JArray("isometric"));
            Assert.IsFalse(unknownMode.Ok);
            StringAssert.Contains("isometric", EncounterTestData.Describe(unknownMode));

            ContentLoadResult weakElite = EncounterTestData.LoadWithDef("enemies.json", Chaser, def => def["elite"]["healthScale"] = 1.0);
            Assert.IsTrue(EncounterTestData.HasInvalid(weakElite, Chaser, "elite.healthScale"), EncounterTestData.Describe(weakElite));

            ContentLoadResult smallElite = EncounterTestData.LoadWithDef("enemies.json", Chaser, def => def["elite"]["sizeScale"] = 0.9);
            Assert.IsTrue(EncounterTestData.HasInvalid(smallElite, Chaser, "elite.sizeScale"), EncounterTestData.Describe(smallElite));

            ContentLoadResult badGroup = EncounterTestData.LoadWithDef("enemies.json", Fluff, def => def["group"]["max"] = 2);
            Assert.IsTrue(EncounterTestData.HasInvalid(badGroup, Fluff, "group.max"), EncounterTestData.Describe(badGroup));

            ContentLoadResult badArc = EncounterTestData.LoadWithDef("enemies.json", Charger, def => def["weakPoint"]["arc"] = 0);
            Assert.IsTrue(EncounterTestData.HasInvalid(badArc, Charger, "weakPoint.arc"), EncounterTestData.Describe(badArc));

            ContentLoadResult noProjectile = EncounterTestData.LoadWithDef("enemies.json", Shooter, def => ((JObject)def["attacks"][0]).Remove("projectile"));
            Assert.IsTrue(EncounterTestData.HasInvalid(noProjectile, Shooter, "attacks[0].projectile"), EncounterTestData.Describe(noProjectile));

            ContentLoadResult missingName = EncounterTestData.LoadWithDef("enemies.json", Chaser, def => def["nameKey"] = "enemy.chaser.unknown");
            Assert.IsFalse(missingName.Ok);
            StringAssert.Contains("enemy.chaser.unknown", EncounterTestData.Describe(missingName));
        }

        [Test]
        public void 最低预算买不起精英房间的必备内容时被启动校验拒绝()
        {
            ContentLoadResult result = EncounterTestData.LoadWithDifficulty(root => root["layers"][0]["rooms"][0]["baseBudget"] = 40);

            Assert.IsFalse(result.Ok);
            Assert.IsTrue(EncounterTestData.HasInvalid(result, null, "layers[0].rooms[0].baseBudget"), EncounterTestData.Describe(result));
            StringAssert.Contains("精英房间", EncounterTestData.Describe(result));
        }
    }
}
