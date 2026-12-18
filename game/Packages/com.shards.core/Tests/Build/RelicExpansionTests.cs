using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Localization;
using Shards.Core.Run;
using Shards.Core.Stats;
using Shards.Core.Tests.Difficulty;
using Shards.Core.Tests.Run;
using Shards.Core.Weapons;

namespace Shards.Core.Tests.Build
{
    /// <summary>
    /// 遗物扩充(6 件 → 8 件):两件新遗物的数据与实际效果、奖励池里的可得性、满栏处理,以及旧进度的恢复兼容。
    /// 全部建立在仓库里的正式数据表上;两件新遗物的 4 个本地化键必须已经在正式文本表里,
    /// 缺键时 <see cref="Load"/> 的装载会直接失败(不在内存里补键)。
    /// </summary>
    public class RelicExpansionTests
    {
        private const string LastStand = "relic.last_stand";
        private const string FrostShield = "relic.frost_shield";
        private const float Frame = BuildFixtures.Frame;

        /// <summary>仓库里的正式数据,原样加载:不在内存里补本地化键,正式文本表缺键时装载直接失败。</summary>
        private static ContentLoadResult Load(Action<InMemoryContentSource> edit = null)
        {
            InMemoryContentSource source = EncounterTestData.FullSource();
            if (edit != null)
            {
                edit(source);
            }

            return ContentLoader.Load(source);
        }

        /// <summary>
        /// 把遗物携带上限改成 limit 的正式数据。满栏夹具用:正式上限 8 件正好等于遗物种类数,
        /// 八件全带上时没有第 9 件可以拿来触发"满栏时选中新遗物"。
        /// </summary>
        private static ContentLoadResult LoadWithRelicLimit(int limit)
        {
            return Load(source =>
            {
                JObject build = JObject.Parse(source.ReadText(BuildConfig.FileName));
                build["relics"]["carryLimit"] = limit;
                source.Set(BuildConfig.FileName, build.ToString());
            });
        }

        private static ContentLoadResult Loaded()
        {
            ContentLoadResult loaded = Load();
            Assert.IsTrue(loaded.Ok, EncounterTestData.Describe(loaded));
            return loaded;
        }

        /// <summary>两层样局用的内容:正式数据加上样局自己的敌人。</summary>
        private static ContentDatabase CrossingContent(ContentLoadResult loaded)
        {
            ContentDatabase content = loaded.Database;
            var issues = new List<ContentIssue>();
            content.Enemies.Load(ContentJson.Parse(TestData.RealSource().ReadText("crossing/enemies.json")), ContentJson.CreateSerializer(), issues);
            Assert.IsEmpty(issues);
            return content;
        }

        private static void AdvanceTo(RunState run, int roomIndex)
        {
            while (run.CurrentRoom.RoomIndex < roomIndex)
            {
                if (run.Phase == RunPhase.InRoom) run.CompleteRoom();
                run.EnterDoor(0);
            }
        }

        private static RunState Restore(ContentDatabase content, CrossingCheckpoint checkpoint)
        {
            var decoded = JsonConvert.DeserializeObject<CrossingCheckpoint>(JsonConvert.SerializeObject(checkpoint));
            return decoded.Restore(content, RunFixtures.EmptyBuild(content).Build);
        }

        private static RelicDef Acquire(BuildHarness harness, string id)
        {
            RelicDef def = harness.Build.Content.Relics.Get(id);
            Assert.AreEqual(AcquireStatus.Acquired, harness.Build.Acquire(def).Status, id);
            return def;
        }

        private static HitResult EnemyStrikes(BuildHarness harness, CombatUnit enemy, float damage)
        {
            return harness.Combat.Hits.Resolve(new HitRequest
            {
                Attacker = enemy,
                Target = harness.Player,
                BaseDamage = damage,
                Kind = AttackKind.Melee,
                AttackId = harness.Combat.NextAttackId(),
            });
        }

        /// <summary>玩家对敌人打一次不带武器的直接攻击(用来单独验证角色层的伤害修正)。</summary>
        private static HitResult PlayerStrikes(BuildHarness harness, CombatUnit enemy, float damage)
        {
            return harness.Combat.Hits.Resolve(new HitRequest
            {
                Attacker = harness.Player,
                Target = enemy,
                BaseDamage = damage,
                Kind = AttackKind.Melee,
                AttackId = harness.Combat.NextAttackId(),
            });
        }

        /// <summary>某个种子的遗物三选一里含有指定遗物时返回这份奖励和它的位置。</summary>
        private static RewardOffer RelicOfferWith(ContentDatabase db, PlayerBuild build, string relicId, out int index)
        {
            for (ulong seed = 1; seed <= 600; seed++)
            {
                RewardOffer offer = RewardGenerator.Generate(build, RewardCategory.Relic, RewardRoomTier.Normal, 1,
                    HardRewardBonus.None, RunFixtures.RewardStream(seed, 1));
                for (int i = 0; i < offer.Candidates.Count; i++)
                {
                    if (offer.Candidates[i].Def.Id == relicId)
                    {
                        index = i;
                        return offer;
                    }
                }
            }

            Assert.Fail("600 个种子的遗物三选一里都没有出现 " + relicId);
            index = -1;
            return null;
        }

        // ---------- 数据与奖励池 ----------

        [Test]
        public void 正式遗物表共六十件_行为名称说明各不相同_开局都能从奖励池里抽到()
        {
            ContentLoadResult loaded = Loaded();
            ContentDatabase db = loaded.Database;
            Assert.AreEqual(60, db.Relics.Count);

            BehaviorRegistry registry = CoreBehaviors.CreateRegistry();
            var localizer = new Localizer(loaded.Localization);
            var behaviors = new HashSet<string>();
            var names = new HashSet<string>();
            var descriptions = new HashSet<string>();
            foreach (RelicDef def in db.Relics.Items)
            {
                Assert.IsTrue(registry.Contains(def.Behavior), def.Id + " 的行为没有注册");
                Assert.AreEqual(typeof(IRelicBehavior), registry.GetContract(def.Behavior), def.Id);
                Assert.IsTrue(behaviors.Add(def.Behavior), "两件遗物共用一个行为:" + def.Behavior);

                Assert.That(def.Tags.Count, Is.InRange(1, 2), def.Id);
                foreach (string tag in def.Tags)
                {
                    Assert.IsTrue(db.Tags.Contains(tag), def.Id + " 的标签 " + tag);
                }

                Assert.That(def.Rarity.Value, Is.InRange(Rarity.Common, Rarity.Epic), def.Id + " 第一阶段只有普通、稀有、史诗");

                // 名称与说明都能显示出来,每件各不相同,说明里没有隐藏的数值。
                Assert.IsTrue(names.Add(localizer.Get(def.NameKey)), def.Id + " 的名称与另一件遗物相同");
                LocalizedText text = localizer.GetText(def.DescKey, def.CreateLocArgs());
                Assert.IsFalse(text.IsMissing, def.Id + " 的说明没有文本");
                string rendered = text.ToString();
                Assert.IsFalse(rendered.Contains("{"), def.Id + " 的说明有没填上的参数:" + rendered);
                Assert.IsTrue(descriptions.Add(rendered), def.Id + " 的说明与另一件遗物相同");

                string template;
                Assert.IsTrue(loaded.Localization.TryGet(def.DescKey, out template), def.Id);
                var placeholders = new HashSet<string>(Localizer.GetPlaceholderNames(template));
                foreach (string key in def.Values.Keys)
                {
                    Assert.IsTrue(placeholders.Contains(key), def.Id + " 的数值 " + key + " 没有写进说明");
                }
            }

            // 开局时八件全部可获得,并且每一件都会在某个种子的三选一里出现。
            BuildHarness run = RunFixtures.StartingBuild(db);
            Assert.AreEqual(60, RewardGenerator.CountEligible(run.Build, RewardCategory.Relic));
            var seen = new HashSet<string>();
            for (ulong seed = 1; seed <= 300; seed++)
            {
                RewardOffer offer = RewardGenerator.Generate(run.Build, RewardCategory.Relic, RewardRoomTier.Normal, 1,
                    HardRewardBonus.None, RunFixtures.RewardStream(seed, 1));
                Assert.AreEqual(3, offer.Candidates.Count, "种子 " + seed);
                foreach (RewardCandidate candidate in offer.Candidates)
                {
                    Assert.IsInstanceOf<RelicDef>(candidate.Def);
                    Assert.IsTrue(run.Build.CanAcquire(candidate.Def), candidate.Def.Id);
                    seen.Add(candidate.Def.Id);
                }
            }

            CollectionAssert.AreEquivalent(db.Relics.Items.Select(d => d.Id).ToArray(), seen.ToArray());
        }

        [Test]
        public void 原有六件遗物的稀有度标签与数值没有变化()
        {
            ContentDatabase db = Loaded().Database;
            AssertRelic(db, "relic.ember_charm", Rarity.Rare, "tag.fire", new Dictionary<string, float> { { "radius", 3f }, { "damage", 25f } });
            AssertRelic(db, "relic.frost_heart", Rarity.Rare, "tag.frost", new Dictionary<string, float> { { "damageBonus", 0.2f } });
            AssertRelic(db, "relic.tailwind_charm", Rarity.Common, "tag.wind", new Dictionary<string, float> { { "speedBonus", 0.25f }, { "duration", 3f } });
            AssertRelic(db, "relic.sewing_kit", Rarity.Common, "tag.wind", new Dictionary<string, float> { { "heal", 8f } });
            AssertRelic(db, "relic.riposte_badge", Rarity.Epic, "tag.fire", new Dictionary<string, float> { { "parryBonusScale", 2f } });
            AssertRelic(db, "relic.rime_cloak", Rarity.Epic, "tag.frost", new Dictionary<string, float> { { "radius", 4f }, { "freezeStacks", 2f } });
        }

        private static void AssertRelic(ContentDatabase db, string id, Rarity rarity, string tag, Dictionary<string, float> values)
        {
            RelicDef def = db.Relics.Get(id);
            Assert.AreEqual(rarity, def.Rarity.Value, id);
            CollectionAssert.AreEqual(new[] { tag }, def.Tags, id);
            Assert.AreEqual(values.Count, def.Values.Count, id + " 的数值字段");
            foreach (KeyValuePair<string, float> pair in values)
            {
                Assert.AreEqual(pair.Value, def.GetValue(pair.Key), 1e-6f, id + "." + pair.Key);
            }
        }

        [Test]
        public void 两件新遗物都能从三选一里选走_选走后立即生效()
        {
            ContentDatabase db = Loaded().Database;
            foreach (string id in new[] { LastStand, FrostShield })
            {
                BuildHarness run = RunFixtures.StartingBuild(db);
                int index;
                RewardOffer offer = RelicOfferWith(db, run.Build, id, out index);

                AcquireResult result = offer.Take(index);

                Assert.AreEqual(AcquireStatus.Acquired, result.Status, id);
                Assert.IsTrue(run.Build.Relics.Has(id), id);
                Assert.IsTrue(offer.Candidates[index].IsTaken);
                Assert.AreEqual(1, offer.PicksTaken);
                Assert.IsTrue(offer.IsResolved);

                RelicDef def = db.Relics.Get(id);
                if (id == FrostShield)
                {
                    Assert.AreEqual(1f - def.GetValue("damageReduction"), run.Player.Stats.Get(StatIds.DamageTaken), 1e-6f);
                }
                else
                {
                    run.Player.SetHealth(run.Player.MaxHealth * def.GetValue("healthThreshold"));
                    HitResult hit = PlayerStrikes(run, run.Enemy(), 100f);
                    Assert.AreEqual(100f * (1f + def.GetValue("damageBonus")), hit.Damage, 1e-3f, id);
                }
            }
        }

        [Test]
        public void 持有任意不超过三件遗物时都还剩三件可提质的遗物()
        {
            // 遗物扩到 60 件后,候选池里稀有以上的遗物仍远多于三件。
            // 2^60 个持有组合不能穷举:这里做确定性抽样(全部单件 + 等距两件、三件组合)逐一验证。
            ContentDatabase db = Loaded().Database;
            List<RelicDef> all = db.Relics.Items.ToList();
            Assert.GreaterOrEqual(all.Count(r => r.Rarity >= Rarity.Rare), 6);
            var sets = new List<List<string>>();
            for (int i = 0; i < all.Count; i++)
            {
                sets.Add(new List<string> { all[i].Id });
            }

            for (int i = 0; i < all.Count; i += 3)
            {
                for (int j = i + 1; j < all.Count; j += 5)
                {
                    sets.Add(new List<string> { all[i].Id, all[j].Id });
                }
            }

            for (int i = 0; i < all.Count; i += 7)
            {
                sets.Add(new List<string> { all[i].Id, all[(i + 11) % all.Count].Id, all[(i + 23) % all.Count].Id });
            }

            foreach (List<string> owned in sets)
            {
                BuildHarness run = RunFixtures.StartingBuild(db);
                foreach (string id in owned)
                {
                    Acquire(run, id);
                }

                int upgradable = RewardGenerator.Eligible(run.Build, RewardCategory.Relic).Count(r => r.Rarity >= Rarity.Rare);
                Assert.GreaterOrEqual(upgradable, 3, "已持有 " + string.Join("、", owned.ToArray()));
            }
        }

        // ---------- 背水 ----------

        [Test]
        public void 背水_生命不高于阈值时直接伤害提高_剑和枪都生效_高于阈值不生效_状态伤害不受影响()
        {
            ContentDatabase db = Loaded().Database;
            BuildHarness h = RunFixtures.StartingBuild(db);
            WeaponInstance blade = h.Build.Weapons.Slots[0];
            WeaponInstance rifle = h.Build.Weapons.Slots[1];
            h.Hold(blade);
            RelicDef def = Acquire(h, LastStand);
            float bonus = def.GetValue("damageBonus");
            float line = h.Player.MaxHealth * def.GetValue("healthThreshold");
            float slashBase = blade.Damage * blade.Def.Combo.Stages[0].DamageScale;
            float shotBase = rifle.Damage * rifle.Def.Shot.DamageScale;

            // 满血:不提高。
            Assert.AreEqual(h.Player.MaxHealth, h.Player.Health, 1e-4f);
            blade.Combo.Reset();
            Assert.AreEqual(slashBase, h.Slash(h.Enemy()).Damage, 1e-3f);

            // 正好在阈值上:提高。
            h.Player.SetHealth(line);
            blade.Combo.Reset();
            Assert.AreEqual(slashBase * (1f + bonus), h.Slash(h.Enemy()).Damage, 1e-3f);

            // 高于阈值:不提高。
            h.Player.SetHealth(line + 1f);
            blade.Combo.Reset();
            Assert.AreEqual(slashBase, h.Slash(h.Enemy()).Damage, 1e-3f);

            // 枪同样生效。
            h.Hold(rifle);
            h.Player.SetHealth(line);
            Assert.AreEqual(shotBase * (1f + bonus), h.Shoot(h.Enemy()).Damage, 1e-3f);
            h.Player.SetHealth(line + 1f);
            Assert.AreEqual(shotBase, h.Shoot(h.Enemy()).Damage, 1e-3f);

            // 阈值跟着生命上限走:生命上限提高之后,同样的生命值可能不再触发。
            Assert.IsTrue(h.Build.AcquireBoon(db.Boons.Get("boon.max_health")).Succeeded);
            Assert.AreEqual(120f, h.Player.MaxHealth, 1e-4f);
            float raisedLine = h.Player.MaxHealth * def.GetValue("healthThreshold");
            h.Player.SetHealth(raisedLine + 2f);
            Assert.AreEqual(shotBase, h.Shoot(h.Enemy()).Damage, 1e-3f);
            h.Player.SetHealth(raisedLine);
            Assert.AreEqual(shotBase * (1f + bonus), h.Shoot(h.Enemy()).Damage, 1e-3f);

            // 状态的持续伤害不受影响:生命在阈值上,燃烧每跳的伤害仍与说明里的一样。
            CombatUnit burning = h.Enemy();
            burning.Statuses.Apply(StatusIds.Burn, 1, h.Player);
            List<AfterHitEvent> hits = h.Capture<AfterHitEvent>();
            for (int i = 0; i < 120 && hits.Count == 0; i++)
            {
                burning.Tick(Frame);
            }

            Assert.AreEqual(1, hits.Count);
            Assert.AreEqual(AttackKind.Status, hits[0].Hit.Kind);
            Assert.AreEqual(db.Statuses.Get(StatusIds.Burn).GetValue("damagePerTick"), hits[0].Result.Damage, 1e-4f);
        }

        // ---------- 霜盾 ----------

        [Test]
        public void 霜盾_受到的伤害按比例降低_直接伤害和状态伤害都算()
        {
            ContentDatabase db = Loaded().Database;
            BuildHarness h = RunFixtures.StartingBuild(db);
            CombatUnit enemy = h.Enemy();

            // 没有遗物:打 10 掉 10。
            float before = h.Player.Health;
            HitResult plain = EnemyStrikes(h, enemy, 10f);
            Assert.AreEqual(HitOutcome.Damaged, plain.Outcome);
            Assert.AreEqual(10f, plain.Damage, 1e-4f);
            Assert.AreEqual(10f, before - h.Player.Health, 1e-4f);

            h.Advance(h.Player.HurtProtectionDuration + Frame);
            RelicDef def = Acquire(h, FrostShield);
            float reduction = def.GetValue("damageReduction");
            Assert.AreEqual(1f - reduction, h.Player.Stats.Get(StatIds.DamageTaken), 1e-6f);

            before = h.Player.Health;
            HitResult reduced = EnemyStrikes(h, enemy, 10f);
            Assert.AreEqual(HitOutcome.Damaged, reduced.Outcome);
            Assert.AreEqual(10f * (1f - reduction), reduced.Damage, 1e-4f);
            Assert.AreEqual(10f * (1f - reduction), before - h.Player.Health, 1e-4f);

            // 状态的持续伤害同样按比例降低。
            h.Advance(h.Player.HurtProtectionDuration + Frame);
            h.Player.Statuses.Apply(StatusIds.Burn, 1, enemy);
            List<AfterHitEvent> hits = h.Capture<AfterHitEvent>();
            for (int i = 0; i < 120 && hits.Count == 0; i++)
            {
                h.Advance(Frame);
            }

            Assert.AreEqual(1, hits.Count);
            Assert.AreEqual(AttackKind.Status, hits[0].Hit.Kind);
            Assert.AreEqual(db.Statuses.Get(StatusIds.Burn).GetValue("damagePerTick") * (1f - reduction), hits[0].Result.Damage, 1e-4f);
        }

        // ---------- 满栏 ----------

        [Test]
        public void 满八件遗物后遗物栏已满_奖励池仍有候选_选中需要玩家决定替换()
        {
            ContentDatabase db = Loaded().Database;
            BuildHarness h = RunFixtures.StartingBuild(db);
            Assert.AreEqual(8, h.Build.Relics.Limit);
            Assert.AreEqual(60, db.Relics.Count);
            foreach (RelicDef def in db.Relics.Items.Take(8))
            {
                Assert.AreEqual(AcquireStatus.Acquired, h.Build.Acquire(def).Status, def.Id);
            }

            Assert.IsTrue(h.Build.Relics.IsFull);
            Assert.AreEqual(8, h.Build.Relics.Items.Count);
            Assert.AreEqual(52, RewardGenerator.CountEligible(h.Build, RewardCategory.Relic));

            RewardOffer offer = RewardGenerator.Generate(h.Build, RewardCategory.Relic, RewardRoomTier.Normal, 1,
                HardRewardBonus.None, RunFixtures.RewardStream(3UL, 1));
            Assert.AreEqual(3, offer.Candidates.Count);
            Assert.AreEqual(1, offer.PicksAllowed);
            Assert.IsFalse(offer.IsResolved);

            AcquireResult pending = offer.Take(0);
            Assert.AreEqual(AcquireStatus.NeedsDecision, pending.Status);
            Assert.AreEqual(8, h.Build.Relics.Items.Count);

            // 已经持有的遗物:直接拒绝,构筑不变。
            AcquireResult again = h.Build.Acquire(db.Relics.Get(LastStand));
            Assert.AreEqual(AcquireStatus.Rejected, again.Status);
            Assert.AreEqual(AcquireRejection.AlreadyOwned, again.Rejection);
            Assert.AreEqual(8, h.Build.Relics.Items.Count);
        }

        [Test]
        public void 满栏夹具_选中新遗物要由玩家决定替换_取消不消耗选择次数_换下旧遗物后新遗物生效()
        {
            ContentLoadResult loaded = LoadWithRelicLimit(2);
            Assert.IsTrue(loaded.Ok, EncounterTestData.Describe(loaded));
            ContentDatabase db = loaded.Database;
            BuildHarness h = RunFixtures.StartingBuild(db);
            Assert.AreEqual(2, h.Build.Relics.Limit);
            Acquire(h, "relic.ember_charm");
            Acquire(h, "relic.sewing_kit");
            RelicInstance kit = h.Build.Relics.Find("relic.sewing_kit");
            Assert.IsTrue(h.Build.Relics.IsFull);

            int index;
            RewardOffer offer = RelicOfferWith(db, h.Build, FrostShield, out index);
            RelicDef mail = db.Relics.Get(FrostShield);

            // 满栏:选中的候选什么都没改变,等玩家决定换下哪一件。
            AcquireResult pending = offer.Take(index);
            Assert.AreEqual(AcquireStatus.NeedsDecision, pending.Status);
            Assert.AreSame(pending.Pending, offer.Pending);
            Assert.AreEqual(1, offer.PicksRemaining);
            Assert.IsFalse(offer.IsResolved);
            Assert.IsFalse(offer.Candidates[index].IsTaken);
            Assert.AreEqual(2, h.Build.Relics.Items.Count);
            Assert.IsFalse(h.Build.Relics.Has(FrostShield));
            Assert.AreEqual(1f, h.Player.Stats.Get(StatIds.DamageTaken), 1e-6f);
            CollectionAssert.AreEquivalent(new object[] { h.Build.Relics.Find("relic.ember_charm"), h.Build.Relics.Find("relic.sewing_kit") },
                pending.Pending.Candidates.ToArray());

            // 取消:构筑原样,这次选择不算数,还能改选别的候选。
            offer.CancelPending();
            Assert.IsNull(offer.Pending);
            Assert.IsFalse(offer.Candidates[index].IsTaken);
            Assert.AreEqual(1, offer.PicksRemaining);
            Assert.AreEqual(2, h.Build.Relics.Items.Count);

            // 换下针线包:霜盾立即生效,针线包的效果随之消失。
            Assert.AreEqual(AcquireStatus.NeedsDecision, offer.Take(index).Status);
            AcquireResult replaced = offer.ResolveReplace(h.Build.Relics.Find("relic.sewing_kit"));
            Assert.IsTrue(replaced.Succeeded);
            Assert.AreSame(kit, replaced.Removed);
            Assert.IsTrue(offer.IsResolved);
            Assert.IsTrue(offer.Candidates[index].IsTaken);
            Assert.IsTrue(h.Build.Relics.Has(FrostShield));
            Assert.IsFalse(h.Build.Relics.Has("relic.sewing_kit"));
            Assert.AreEqual(2, h.Build.Relics.Items.Count);
            Assert.AreEqual(1f - mail.GetValue("damageReduction"), h.Player.Stats.Get(StatIds.DamageTaken), 1e-6f);

            h.Player.SetHealth(50f);
            h.Bus.Publish(new RoomClearedEvent());
            Assert.AreEqual(50f, h.Player.Health, 1e-4f, "针线包被换下后清房不再回血");
        }

        [Test]
        public void 满栏夹具_新遗物被换下后它的效果随之撤销()
        {
            ContentLoadResult loaded = LoadWithRelicLimit(2);
            Assert.IsTrue(loaded.Ok, EncounterTestData.Describe(loaded));
            ContentDatabase db = loaded.Database;
            BuildHarness h = RunFixtures.StartingBuild(db);
            WeaponInstance blade = h.Build.Weapons.Slots[0];
            h.Hold(blade);
            RelicDef lastStand = Acquire(h, LastStand);
            RelicDef mail = Acquire(h, FrostShield);
            Assert.IsTrue(h.Build.Relics.IsFull);
            float slashBase = blade.Damage * blade.Def.Combo.Stages[0].DamageScale;
            float line = h.Player.MaxHealth * lastStand.GetValue("healthThreshold");

            int index;
            RewardOffer offer = RelicOfferWith(db, h.Build, "relic.ember_charm", out index);
            Assert.AreEqual(AcquireStatus.NeedsDecision, offer.Take(index).Status);
            AcquireResult replaced = offer.ResolveReplace(h.Build.Relics.Find(LastStand));

            Assert.IsTrue(replaced.Succeeded);
            Assert.IsFalse(h.Build.Relics.Has(LastStand));
            Assert.IsTrue(h.Build.Relics.Has(FrostShield));
            Assert.IsTrue(h.Build.Relics.Has("relic.ember_charm"));

            // 背水被换下:生命在阈值上也不再提高伤害;霜盾的减伤还在。
            h.Player.SetHealth(line);
            blade.Combo.Reset();
            Assert.AreEqual(slashBase, h.Slash(h.Enemy()).Damage, 1e-3f);
            Assert.AreEqual(1f - mail.GetValue("damageReduction"), h.Player.Stats.Get(StatIds.DamageTaken), 1e-6f);
        }

        [Test]
        public void 样局内容_按游戏层的合并规则并入水墨世界与敌人后装载通过()
        {
            // 游戏层启动时(GameContent.CrossingSource)把 crossing/ 下的世界与敌人并入正式表再装载;
            // 这里在规则核心里按同样的规则装载,确认样局内容不会因为缺本地化键而终止。
            InMemoryContentSource source = EncounterTestData.FullSource();
            foreach (string file in new[] { "worlds.json", "enemies.json" })
            {
                JArray merged = (JArray)ContentJson.Parse(source.ReadText(file));
                foreach (JToken item in (JArray)ContentJson.Parse(TestData.RealSource().ReadText("crossing/" + file)))
                {
                    merged.Add(item);
                }

                source.Set(file, merged.ToString(Formatting.None));
            }

            ContentLoadResult loaded = ContentLoader.Load(source);

            Assert.IsTrue(loaded.Ok, EncounterTestData.Describe(loaded));
            Assert.AreEqual(60, loaded.Database.Relics.Count);
            Assert.IsTrue(loaded.Database.Worlds.Contains("world.ink"));
            Assert.DoesNotThrow(() => RunState.ValidateCrossing(loaded.Database));
        }

        // ---------- 存档恢复 ----------

        [Test]
        public void 满栏夹具_待决定的遗物替换能存进断点并原样恢复_恢复后确认才生效()
        {
            ContentLoadResult loaded = LoadWithRelicLimit(2);
            Assert.IsTrue(loaded.Ok, EncounterTestData.Describe(loaded));
            ContentDatabase content = CrossingContent(loaded);
            RunState run = RunState.StartCrossing(content, 20261217UL, RunFixtures.EmptyBuild(content).Build);
            Assert.IsTrue(run.Build.AcquireRelic(content.Relics.Get(LastStand)).Succeeded);
            Assert.IsTrue(run.Build.AcquireRelic(content.Relics.Get(FrostShield)).Succeeded);
            Assert.IsTrue(run.Build.Relics.IsFull);

            // 走到 1.3 的精英遗物门(第 3 个房间),清房后拿到遗物三选一。
            AdvanceTo(run, 2);
            run.CompleteRoom();
            Assert.AreEqual(2, run.Doors.Count);
            RoomPlan relicRoom = run.EnterDoor(1);
            Assert.AreEqual(RewardCategory.Relic, relicRoom.Reward);
            run.CompleteRoom();
            Assert.AreEqual(RewardCategory.Relic, run.Reward.Category);
            Assert.AreEqual(3, run.Reward.Candidates.Count);

            AcquireResult pending = run.Reward.Take(0);
            Assert.AreEqual(AcquireStatus.NeedsDecision, pending.Status);
            string incoming = run.Reward.Candidates[0].Def.Id;

            RunState restored = Restore(content, CrossingCheckpoint.Capture(run, "crossing-relic-full"));

            Assert.IsNotNull(restored.Reward.Pending);
            Assert.AreEqual(incoming, restored.Reward.Pending.Def.Id);
            Assert.AreEqual(0, restored.Reward.PicksTaken);
            Assert.AreEqual(1, restored.Reward.PicksRemaining);
            Assert.IsFalse(restored.Reward.Candidates[0].IsTaken);
            CollectionAssert.AreEqual(new[] { LastStand, FrostShield }, restored.Build.Relics.Items.Select(r => r.Def.Id).ToArray());
            Assert.IsTrue(restored.Build.Relics.IsFull);
            Assert.AreEqual(1f - content.Relics.Get(FrostShield).GetValue("damageReduction"), restored.Build.Player.Stats.Get(StatIds.DamageTaken), 1e-6f);

            // 恢复后取消:不消耗选择次数,构筑不变。
            restored.Reward.CancelPending();
            Assert.AreEqual(1, restored.Reward.PicksRemaining);
            Assert.AreEqual(2, restored.Build.Relics.Items.Count);

            // 重新选中并确认换下霜盾:才真正生效。
            Assert.AreEqual(AcquireStatus.NeedsDecision, restored.Reward.Take(0).Status);
            AcquireResult replaced = restored.Reward.ResolveReplace(restored.Build.Relics.Find(FrostShield));
            Assert.IsTrue(replaced.Succeeded);
            Assert.IsTrue(restored.Reward.IsResolved);
            Assert.IsTrue(restored.Build.Relics.Has(incoming));
            Assert.IsFalse(restored.Build.Relics.Has(FrostShield));
            Assert.AreEqual(2, restored.Build.Relics.Items.Count);
            Assert.AreEqual(1f, restored.Build.Player.Stats.Get(StatIds.DamageTaken), 1e-6f, "霜盾被换下后减伤消失");
        }

        [Test]
        public void 只带原有遗物的断点_在扩充后的表下照常恢复_原有遗物效果不变()
        {
            // 这份断点是用扩充后的 8 件内容库生成的,只是没有拿新遗物:验证的是"断点里只有原有遗物 id 时,
            // 能在扩充后的表下恢复",不是真实扩充前写出的存档字节(那需要一份旧版本写出的存档文件,本用例没有覆盖)。
            ContentDatabase content = CrossingContent(Loaded());
            RunState run = RunState.StartCrossing(content, 20261215UL, RunFixtures.EmptyBuild(content).Build);
            foreach (string id in new[] { "relic.ember_charm", "relic.frost_heart", "relic.sewing_kit" })
            {
                Assert.IsTrue(run.Build.AcquireRelic(content.Relics.Get(id)).Succeeded, id);
            }

            AdvanceTo(run, 1);
            run.Build.Player.SetHealth(61f);
            string json = JsonConvert.SerializeObject(CrossingCheckpoint.Capture(run, "crossing-original-relics"));

            // 断点里只有原有遗物的 id。
            CollectionAssert.AreEqual(new[] { "relic.ember_charm", "relic.frost_heart", "relic.sewing_kit" },
                JObject.Parse(json)["Build"]["Relics"].Select(t => (string)t).ToArray());

            RunState restored = JsonConvert.DeserializeObject<CrossingCheckpoint>(json).Restore(content, RunFixtures.EmptyBuild(content).Build);

            CollectionAssert.AreEqual(new[] { "relic.ember_charm", "relic.frost_heart", "relic.sewing_kit" },
                restored.Build.Relics.Items.Select(r => r.Def.Id).ToArray());
            Assert.IsFalse(restored.Build.Relics.Has(LastStand));
            Assert.IsFalse(restored.Build.Relics.Has(FrostShield));
            Assert.AreEqual(61f, restored.Build.Player.Health, 1e-4f);
            Assert.AreEqual(1f, restored.Build.Player.Stats.Get(StatIds.DamageTaken), 1e-6f);

            // 原有遗物恢复后照常生效:针线包在清房时回血。
            restored.Build.Context.Bus.Publish(new RoomClearedEvent());
            Assert.AreEqual(61f + content.Relics.Get("relic.sewing_kit").GetValue("heal"), restored.Build.Player.Health, 1e-4f);
        }

        [Test]
        public void 断点里带两件新遗物时恢复后效果仍然生效_八件全带也能恢复()
        {
            ContentDatabase content = CrossingContent(Loaded());
            RunState run = RunState.StartCrossing(content, 20261217UL, RunFixtures.EmptyBuild(content).Build);
            var fullIds = new[]
            {
                "relic.ember_charm", "relic.frost_heart", "relic.tailwind_charm", "relic.sewing_kit",
                "relic.riposte_badge", "relic.rime_cloak", LastStand, FrostShield,
            };
            foreach (string id in fullIds)
            {
                Assert.IsTrue(run.Build.AcquireRelic(content.Relics.Get(id)).Succeeded, id);
            }

            Assert.IsTrue(run.Build.Relics.IsFull);
            AdvanceTo(run, 1);
            run.Build.Player.SetHealth(30f);

            RunState restored = Restore(content, CrossingCheckpoint.Capture(run, "crossing-relics-full"));

            CollectionAssert.AreEqual(fullIds, restored.Build.Relics.Items.Select(r => r.Def.Id).ToArray());
            Assert.IsTrue(restored.Build.Relics.IsFull);
            Assert.AreEqual(30f, restored.Build.Player.Health, 1e-4f);

            // 霜盾:恢复后减伤还在。
            RelicDef mail = content.Relics.Get(FrostShield);
            Assert.AreEqual(1f - mail.GetValue("damageReduction"), restored.Build.Player.Stats.Get(StatIds.DamageTaken), 1e-6f);

            // 背水:恢复后生命在阈值上时直接伤害仍然提高,高于阈值时不提高。
            restored.Build.Context.Damage.CritEnabled = false;
            RelicDef lastStand = content.Relics.Get(LastStand);
            CombatUnit enemy = restored.Build.Context.CreateUnit("probe", Faction.Enemy, 100000f);
            float line = restored.Build.Player.MaxHealth * lastStand.GetValue("healthThreshold");
            restored.Build.Player.SetHealth(line);
            HitResult boosted = restored.Build.Context.Hits.Resolve(new HitRequest
            {
                Attacker = restored.Build.Player, Target = enemy, BaseDamage = 100f, Kind = AttackKind.Melee,
                AttackId = restored.Build.Context.NextAttackId(),
            });
            Assert.AreEqual(100f * (1f + lastStand.GetValue("damageBonus")), boosted.Damage, 1e-3f);

            restored.Build.Player.SetHealth(line + 1f);
            HitResult plain = restored.Build.Context.Hits.Resolve(new HitRequest
            {
                Attacker = restored.Build.Player, Target = enemy, BaseDamage = 100f, Kind = AttackKind.Melee,
                AttackId = restored.Build.Context.NextAttackId(),
            });
            Assert.AreEqual(100f, plain.Damage, 1e-3f);
        }
    }
}
