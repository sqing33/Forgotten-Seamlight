using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Localization;
using Shards.Core.Stats;
using Shards.Core.Weapons;

namespace Shards.Core.Tests.Build
{
    /// <summary>
    /// WP-08:二级共鸣(4 件)与指定组合(2–3 件)。用正式数据表验证两档进退、首次登记与候选提示、
    /// 拆除重装不重复触发,以及加成升到三级后的不可再得。
    /// </summary>
    public class ResonanceTierAndCombinationTests
    {
        private const float Frame = BuildFixtures.Frame;

        private BuildHarness _h;

        private static float SlashWith(BuildHarness h, WeaponInstance blade, CombatUnit target)
        {
            blade.Combo.Reset();
            return h.Slash(target).Damage;
        }

        private static CombatUnit Chilled(BuildHarness h)
        {
            CombatUnit enemy = h.Enemy();
            enemy.Statuses.Apply("status.freeze", 1, h.Player);
            return enemy;
        }

        private static float BurnTick(BuildHarness h)
        {
            CombatUnit enemy = h.Enemy();
            enemy.Statuses.Apply("status.burn", 1, h.Player);
            var hits = new List<AfterHitEvent>();
            h.Bus.Subscribe<AfterHitEvent>(e =>
            {
                if (e.Hit.Kind == AttackKind.Status)
                {
                    hits.Add(e);
                }
            });
            for (int i = 0; i < 120 && hits.Count == 0; i++)
            {
                enemy.Tick(Frame);
            }

            Assert.AreEqual(1, hits.Count);
            return hits[0].Result.Damage;
        }

        private static int FireChanges(List<ResonanceChangedEvent> changes, ResonanceStatus fire)
        {
            int count = 0;
            for (int i = 0; i < changes.Count; i++)
            {
                if (ReferenceEquals(changes[i].Status, fire))
                {
                    count++;
                }
            }

            return count;
        }

        private static ResonanceChangedEvent LastFireChange(List<ResonanceChangedEvent> changes, ResonanceStatus fire)
        {
            ResonanceChangedEvent last = null;
            for (int i = 0; i < changes.Count; i++)
            {
                if (ReferenceEquals(changes[i].Status, fire))
                {
                    last = changes[i];
                }
            }

            return last;
        }

        private ModInstance ReserveWith(string id)
        {
            foreach (ModInstance mod in _h.Build.Mods.Reserve)
            {
                if (mod.Def.Id == id)
                {
                    return mod;
                }
            }

            return null;
        }

        /// <summary>储备已满时用一次替換把储备里的目标模组丢掉,换成给定的模组。</summary>
        private void ReplaceReserveMod(string incomingId, ModInstance outgoing)
        {
            _h.Build.EnemiesAlive = true;
            AcquireResult pending = _h.Acquire(incomingId);
            Assert.AreEqual(AcquireStatus.NeedsDecision, pending.Status);
            Assert.AreEqual(AcquireStatus.Acquired, pending.Pending.Replace(outgoing).Status);
            _h.Build.EnemiesAlive = false;
        }

        // ---------- 二级共鸣 ----------

        [Test]
        public void 真实标签各有两档共鸣_2件与4件_数值随档位提高且说明可渲染()
        {
            _h = RealContent.NewHarness(920UL);
            ContentDatabase content = _h.Build.Content;
            Assert.AreEqual(3, content.Tags.Count);

            TagDef fire = content.Tags.Get("tag.fire");
            Assert.AreEqual(2, fire.Resonances[0].Count);
            Assert.AreEqual(4, fire.Resonances[1].Count);
            Assert.AreEqual(0.3f, fire.Resonances[0].GetValue("burnDamageBonus"), 1e-6f);
            Assert.AreEqual(0.6f, fire.Resonances[1].GetValue("burnDamageBonus"), 1e-6f);

            TagDef frost = content.Tags.Get("tag.frost");
            Assert.AreEqual(2, frost.Resonances[0].Count);
            Assert.AreEqual(4, frost.Resonances[1].Count);
            Assert.AreEqual(0.4f, frost.Resonances[0].GetValue("freezeDurationBonus"), 1e-6f);
            Assert.AreEqual(0.8f, frost.Resonances[1].GetValue("freezeDurationBonus"), 1e-6f);

            TagDef wind = content.Tags.Get("tag.wind");
            Assert.AreEqual(2, wind.Resonances[0].Count);
            Assert.AreEqual(4, wind.Resonances[1].Count);
            Assert.AreEqual(0.08f, wind.Resonances[0].GetValue("moveSpeedBonus"), 1e-6f);
            Assert.AreEqual(0.16f, wind.Resonances[1].GetValue("moveSpeedBonus"), 1e-6f);
            Assert.AreEqual(0.1f, wind.Resonances[0].GetValue("dodgeRecoveryReduction"), 1e-6f);
            Assert.AreEqual(0.2f, wind.Resonances[1].GetValue("dodgeRecoveryReduction"), 1e-6f);

            Localizer localizer = RealContent.NewLocalizer();
            foreach (TagDef tag in content.Tags.Items)
            {
                Assert.AreEqual(2, tag.Resonances.Count);
                for (int tier = 0; tier < tag.Resonances.Count; tier++)
                {
                    ResonanceTierDef def = tag.Resonances[tier];
                    Assert.AreEqual(tier == 0 ? 2 : 4, def.Count);
                    string rendered = localizer.Get(def.DescKey, def.CreateLocArgs());
                    Assert.IsFalse(rendered.Contains("{"), tag.Id + " / " + def.DescKey + ":" + rendered);
                    StringAssert.Contains(def.Count.ToString(), rendered);
                }
            }
        }

        [Test]
        public void 火焰共鸣_两件一级_四件二级_逐件移除后逐档退回()
        {
            _h = RealContent.NewHarness(921UL);
            var changes = _h.Capture<ResonanceChangedEvent>();
            ResonanceStatus fire = _h.Build.Resonances.Get("tag.fire");

            Assert.AreEqual(3f, BurnTick(_h), 1e-4f);

            _h.Acquire("mod.ember_core");
            _h.Acquire("mod.overload");
            Assert.AreEqual(2, fire.Count);
            Assert.AreEqual(1, fire.Tier);
            Assert.AreEqual(2, fire.MissingForNext, "距二级(4 件)还差 2 件");
            Assert.AreEqual(4, fire.NextThreshold);
            Assert.AreEqual(3f * 1.3f, BurnTick(_h), 1e-4f);

            _h.Acquire("mod.ember_core");
            Assert.AreEqual(3, fire.Count);
            Assert.AreEqual(1, fire.Tier, "3 件仍是一级");
            Assert.AreEqual(1, fire.MissingForNext);
            Assert.AreEqual(3f * 1.3f, BurnTick(_h), 1e-4f);

            _h.Acquire("mod.ember_core");
            Assert.AreEqual(4, fire.Count);
            Assert.AreEqual(2, fire.Tier);
            Assert.IsNull(fire.NextTier);
            Assert.IsNull(fire.MissingForNext);
            Assert.AreEqual(3f * 1.6f, BurnTick(_h), 1e-4f, "二级取代一级而不是叠加");

            // 4 → 3:退回一级。
            changes.Clear();
            ReplaceReserveMod("mod.pierce", ReserveWith("mod.ember_core"));
            Assert.AreEqual(3, fire.Count);
            Assert.AreEqual(1, fire.Tier);
            Assert.AreEqual(3f * 1.3f, BurnTick(_h), 1e-4f);
            Assert.AreEqual(1, FireChanges(changes, fire));
            ResonanceChangedEvent change = LastFireChange(changes, fire);
            Assert.AreEqual(2, change.PreviousTier);
            Assert.AreEqual(1, change.Status.Tier);
            Assert.IsFalse(change.Activated);

            // 3 → 2:仍是一级,不重复触发切换。
            changes.Clear();
            ReplaceReserveMod("mod.pierce", ReserveWith("mod.overload"));
            Assert.AreEqual(2, fire.Count);
            Assert.AreEqual(1, fire.Tier);
            Assert.AreEqual(3f * 1.3f, BurnTick(_h), 1e-4f);
            Assert.AreEqual(0, FireChanges(changes, fire));

            // 2 → 1:共鸣失效。
            ReplaceReserveMod("mod.pierce", ReserveWith("mod.ember_core"));
            Assert.AreEqual(1, fire.Count);
            Assert.AreEqual(0, fire.Tier);
            Assert.IsFalse(fire.IsActive);
            Assert.IsNull(fire.ActiveTier);
            Assert.AreEqual(3f, BurnTick(_h), 1e-4f);
            Assert.AreEqual(1, FireChanges(changes, fire));
            change = LastFireChange(changes, fire);
            Assert.AreEqual(1, change.PreviousTier);
            Assert.IsFalse(change.Activated);
        }

        [Test]
        public void 疾风共鸣_四件升二级_移速与闪避后摇随档位变化()
        {
            _h = RealContent.NewHarness(922UL);
            _h.Player.Stats.SetBase(StatIds.MoveSpeed, 6f);
            ResonanceStatus wind = _h.Build.Resonances.Get("tag.wind");

            _h.Acquire("mod.pierce");
            _h.Acquire("mod.split");
            Assert.AreEqual(1, wind.Tier);
            Assert.AreEqual(6f * 1.08f, _h.Player.Stats.Get(StatIds.MoveSpeed), 1e-4f);
            Assert.AreEqual(0.9f, _h.Player.Stats.Get(StatIds.DodgeRecovery), 1e-5f);

            _h.Acquire("mod.pierce");
            _h.Acquire("mod.pierce");
            Assert.AreEqual(4, wind.Count);
            Assert.AreEqual(2, wind.Tier);
            Assert.AreEqual(6f * 1.16f, _h.Player.Stats.Get(StatIds.MoveSpeed), 1e-4f);
            Assert.AreEqual(0.8f, _h.Player.Stats.Get(StatIds.DodgeRecovery), 1e-5f);

            ReplaceReserveMod("mod.frost_pattern", ReserveWith("mod.split"));
            Assert.AreEqual(3, wind.Count);
            Assert.AreEqual(1, wind.Tier);
            Assert.AreEqual(6f * 1.08f, _h.Player.Stats.Get(StatIds.MoveSpeed), 1e-4f);
            Assert.AreEqual(0.9f, _h.Player.Stats.Get(StatIds.DodgeRecovery), 1e-5f);
        }

        // ---------- 指定组合 ----------

        [Test]
        public void 场景_灼霜_两件集齐生效_首次登记一次_拆除重装不重复触发()
        {
            _h = RealContent.NewHarness(931UL);
            WeaponInstance blade = _h.Give(RealContent.IronBlade, Rarity.Common);
            _h.Hold(blade);
            Assert.AreEqual(20f, SlashWith(_h, blade, _h.Enemy()), 1e-3f);
            Assert.AreEqual(20f, SlashWith(_h, blade, Chilled(_h)), 1e-3f, "只有目标冰冻、没有霜心时不增伤");

            _h.Acquire("relic.frost_heart");
            Assert.AreEqual(24f, SlashWith(_h, blade, Chilled(_h)), 1e-3f, "霜心 +20%");
            var registered = _h.Capture<CombinationRegisteredEvent>();
            var activated = _h.Capture<CombinationActivatedEvent>();
            var deactivated = _h.Capture<CombinationDeactivatedEvent>();
            Assert.IsFalse(_h.Build.Combinations.IsActive("combo.frostfire"));

            _h.Acquire("mod.ember_core");
            Assert.IsTrue(_h.Build.Combinations.IsActive("combo.frostfire"));
            Assert.AreEqual(27.6f, SlashWith(_h, blade, Chilled(_h)), 1e-3f, "20 × 1.2 × 1.15");
            Assert.AreEqual(20f, SlashWith(_h, blade, _h.Enemy()), 1e-3f, "不冰冻的目标不吃组合加成");
            Assert.AreEqual(1, registered.Count);
            Assert.AreEqual("combo.frostfire", registered[0].Status.Def.Id);
            Assert.AreEqual(1, activated.Count);
            Assert.IsTrue(activated[0].FirstTime);

            // 补满储备后丢掉灼芯:组合立即失效。
            _h.Acquire("mod.pierce");
            _h.Acquire("mod.pierce");
            _h.Acquire("mod.pierce");
            ReplaceReserveMod("mod.pierce", ReserveWith("mod.ember_core"));
            Assert.IsFalse(_h.Build.Combinations.IsActive("combo.frostfire"));
            Assert.AreEqual(1, deactivated.Count);
            Assert.AreEqual(24f, SlashWith(_h, blade, Chilled(_h)), 1e-3f);

            // 再装回灼芯:效果只恢复一次,首次登记不重复。
            ReplaceReserveMod("mod.ember_core", ReserveWith("mod.pierce"));
            Assert.IsTrue(_h.Build.Combinations.IsActive("combo.frostfire"));
            Assert.AreEqual(27.6f, SlashWith(_h, blade, Chilled(_h)), 1e-3f, "重装后仍只乘一次 1.15");
            Assert.AreEqual(1, registered.Count, "首次登记只发生一次");
            Assert.AreEqual(2, activated.Count);
            Assert.IsFalse(activated[1].FirstTime);
        }

        [Test]
        public void 指定组合_裂风护体_两件生效且移出重装不叠加()
        {
            _h = RealContent.NewHarness(932UL);
            _h.Acquire("mod.pierce");
            _h.Acquire("mod.split");
            Assert.IsTrue(_h.Build.Combinations.IsActive("combo.gale_guard"));
            Assert.AreEqual(0.9f, _h.Player.Stats.Get(StatIds.DamageTaken), 1e-5f);

            CombatUnit attacker = _h.Enemy();
            HitResult taken = _h.Combat.Hits.Resolve(new HitRequest
            {
                Attacker = attacker,
                Target = _h.Player,
                BaseDamage = 10f,
                Kind = AttackKind.Melee,
                AttackId = _h.Combat.NextAttackId(),
            });
            Assert.AreEqual(9f, taken.HealthLost, 1e-3f);

            _h.Acquire("mod.pierce");
            _h.Acquire("mod.pierce");
            ReplaceReserveMod("mod.frost_pattern", ReserveWith("mod.split"));
            Assert.IsFalse(_h.Build.Combinations.IsActive("combo.gale_guard"));
            Assert.AreEqual(1f, _h.Player.Stats.Get(StatIds.DamageTaken), 1e-6f);
            _h.Advance(_h.Player.HurtProtectionDuration + Frame);
            HitResult plain = _h.Combat.Hits.Resolve(new HitRequest
            {
                Attacker = attacker,
                Target = _h.Player,
                BaseDamage = 10f,
                Kind = AttackKind.Melee,
                AttackId = _h.Combat.NextAttackId(),
            });
            Assert.AreEqual(10f, plain.HealthLost, 1e-3f);

            ReplaceReserveMod("mod.split", ReserveWith("mod.frost_pattern"));
            Assert.IsTrue(_h.Build.Combinations.IsActive("combo.gale_guard"));
            Assert.AreEqual(0.9f, _h.Player.Stats.Get(StatIds.DamageTaken), 1e-5f, "重装只生效一次");
            _h.Advance(_h.Player.HurtProtectionDuration + Frame);
            HitResult again = _h.Combat.Hits.Resolve(new HitRequest
            {
                Attacker = attacker,
                Target = _h.Player,
                BaseDamage = 10f,
                Kind = AttackKind.Melee,
                AttackId = _h.Combat.NextAttackId(),
            });
            Assert.AreEqual(9f, again.HealthLost, 1e-3f);
        }

        [Test]
        public void 指定组合_守夜缝补_三件齐全才生效_少一件即撤销()
        {
            _h = RealContent.NewHarness(933UL);
            Assert.AreEqual(100f, _h.Player.MaxHealth, 1e-4f);

            _h.Acquire("mod.frost_pattern");
            _h.Acquire("relic.sewing_kit");
            Assert.IsFalse(_h.Build.Combinations.IsActive("combo.watchfire"), "两件不够,需要三件");
            Assert.AreEqual(100f, _h.Player.MaxHealth, 1e-4f);

            _h.Acquire("relic.last_stand");
            Assert.IsTrue(_h.Build.Combinations.IsActive("combo.watchfire"));
            Assert.AreEqual(120f, _h.Player.MaxHealth, 1e-4f);

            _h.Acquire("mod.pierce");
            _h.Acquire("mod.pierce");
            _h.Acquire("mod.pierce");
            ReplaceReserveMod("mod.pierce", ReserveWith("mod.frost_pattern"));
            Assert.IsFalse(_h.Build.Combinations.IsActive("combo.watchfire"));
            Assert.AreEqual(100f, _h.Player.MaxHealth, 1e-4f);

            ReplaceReserveMod("mod.frost_pattern", ReserveWith("mod.pierce"));
            Assert.IsTrue(_h.Build.Combinations.IsActive("combo.watchfire"));
            Assert.AreEqual(120f, _h.Player.MaxHealth, 1e-4f, "重装不会叠到 140");
        }

        [Test]
        public void 候选提示_只对已登记的组合作出提示_图鉴接口可恢复登记()
        {
            _h = RealContent.NewHarness(934UL);
            ContentDef frostHeart = _h.Build.Content.Find("relic.frost_heart");
            _h.Acquire("mod.ember_core");

            ItemCard card = ItemCards.ForOffer(frostHeart, _h.Build);
            Assert.AreEqual(0, card.ActivatesCombinations.Count, "未登记的组合作候选时不提示");

            _h.Build.Combinations.RestoreRegistered(new[] { "combo.frostfire" });
            Assert.IsTrue(_h.Build.Combinations.IsRegistered("combo.frostfire"));
            card = ItemCards.ForOffer(frostHeart, _h.Build);
            Assert.AreEqual(1, card.ActivatesCombinations.Count);
            Assert.AreEqual("combo.frostfire", card.ActivatesCombinations[0].Def.Id);
            Assert.AreSame(frostHeart, card.ActivatesCombinations[0].Candidate);

            Assert.AreEqual(0, ItemCards.ForOffer(_h.Build.Content.Find("relic.sewing_kit"), _h.Build).ActivatesCombinations.Count,
                "无关候选不提示");
            Assert.AreEqual(0, ItemCards.ForOffer(_h.Build.Content.Find("mod.ember_core"), _h.Build).ActivatesCombinations.Count,
                "已持有的候选不再提示");

            _h.Acquire("relic.frost_heart");
            Assert.IsTrue(_h.Build.Combinations.IsActive("combo.frostfire"));
            card = ItemCards.ForOffer(frostHeart, _h.Build);
            Assert.AreEqual(0, card.ActivatesCombinations.Count, "组合已激活后不再提示");
        }

        [Test]
        public void 指定组合数据校验_件数_重复与悬空引用都会报错()
        {
            string combinations = TestData.RealSource().ReadText("combinations.json");

            JArray oneItem = JArray.Parse(combinations);
            ((JArray)oneItem[0]["requires"]).RemoveAt(1);
            ContentLoadResult result = LoadWithCombinations(oneItem.ToString());
            Assert.IsTrue(HasIssue(result, ContentIssueCode.InvalidValue, "combinations", "combo.frostfire", "requires"),
                Describe(result));

            JArray duplicate = JArray.Parse(combinations);
            ((JArray)duplicate[0]["requires"])[1] = "mod.ember_core";
            result = LoadWithCombinations(duplicate.ToString());
            Assert.IsTrue(HasIssue(result, ContentIssueCode.InvalidValue, "combinations", "combo.frostfire", "requires[1]"),
                Describe(result));

            JArray dangling = JArray.Parse(combinations);
            ((JArray)dangling[0]["requires"])[1] = "relic.not_there";
            result = LoadWithCombinations(dangling.ToString());
            Assert.IsTrue(HasIssue(result, ContentIssueCode.DanglingReference, "combinations", "combo.frostfire", "requires[1]"),
                Describe(result));
        }

        [Test]
        public void 加成升到三级后满级_不再可获得()
        {
            _h = RealContent.NewHarness(936UL);
            BoonDef enchant = _h.Build.Content.Boons.Get("boon.fire_enchant");
            Assert.AreEqual(AcquireStatus.Acquired, _h.Build.Acquire(enchant).Status);
            Assert.AreEqual(AcquireStatus.Upgraded, _h.Build.Acquire(enchant).Status);
            Assert.AreEqual(AcquireStatus.Upgraded, _h.Build.Acquire(enchant).Status);
            Assert.AreEqual(3, _h.Build.Boons.LevelOf("boon.fire_enchant"));
            Assert.AreEqual(0.65f, enchant.GetLevelValue(3, "chance"), 1e-6f);
            Assert.AreEqual(1, _h.Player.Enchants.Items.Count);
            Assert.AreEqual(0.65f, _h.Player.Enchants.Items[0].Chance, 1e-6f, "三级附魔按三级几率生效");
            Assert.IsFalse(_h.Build.CanAcquire(enchant));
            ItemCard card = ItemCards.ForOffer(enchant, _h.Build);
            Assert.IsFalse(card.CanAcquire);
            Assert.AreEqual(AcquireStatus.Rejected, _h.Build.Acquire(enchant).Status);
            Assert.AreEqual(1, _h.Build.Boons.Items.Count);
        }

        private static ContentLoadResult LoadWithCombinations(string json)
        {
            DirectoryContentSource real = TestData.RealSource();
            InMemoryContentSource source = TestData.EmptySource();
            var tables = new ContentDatabase();
            for (int i = 0; i < tables.Tables.Count; i++)
            {
                source.Set(tables.Tables[i].FileName, real.ReadText(tables.Tables[i].FileName));
            }

            source.Set("combinations.json", json);
            return ContentLoader.Load(source, CoreBehaviors.CreateRegistry());
        }

        private static bool HasIssue(ContentLoadResult result, ContentIssueCode code, string table, string id, string field)
        {
            for (int i = 0; i < result.Issues.Count; i++)
            {
                ContentIssue issue = result.Issues[i];
                if (issue.Code == code && issue.Table == table && issue.Id == id && issue.Field == field)
                {
                    return true;
                }
            }

            return false;
        }

        private static string Describe(ContentLoadResult result)
        {
            var lines = new List<string>();
            for (int i = 0; i < result.Issues.Count; i++)
            {
                lines.Add(result.Issues[i].ToString());
            }

            return string.Join("\n", lines.ToArray());
        }
    }
}
