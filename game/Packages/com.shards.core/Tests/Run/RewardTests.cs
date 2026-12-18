using System;
using System.Collections.Generic;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Randomness;
using Shards.Core.Run;
using Shards.Core.Tests.Build;
using Shards.Core.Weapons;

namespace Shards.Core.Tests.Run
{
    /// <summary>
    /// 任务 4.4:奖励候选生成。对应 run-structure 规格的"三选一"、dynamic-difficulty 规格的"高难门的回报",
    /// 以及 build-system 规格里"已满级的加成不再出现"。全部用正式数据表。
    /// </summary>
    public class RewardTests
    {
        private const int SeedCount = 300;

        private static RewardOffer Offer(BuildHarness run, RewardCategory category, ulong seed)
        {
            return Offer(run, category, RewardRoomTier.Normal, HardRewardBonus.None, seed, 1);
        }

        private static RewardOffer Offer(BuildHarness run, RewardCategory category, RewardRoomTier tier, HardRewardBonus bonus, ulong seed, int room)
        {
            return RewardGenerator.Generate(run.Build, category, tier, 1, bonus, RunFixtures.RewardStream(seed, room));
        }

        private static List<string> Ids(RewardOffer offer)
        {
            var ids = new List<string>();
            foreach (RewardCandidate candidate in offer.Candidates)
            {
                ids.Add(candidate.Def.Id);
            }

            return ids;
        }

        private static string Describe(RewardOffer offer)
        {
            var parts = new List<string>();
            foreach (RewardCandidate candidate in offer.Candidates)
            {
                parts.Add(candidate.Def.Id + "/" + candidate.Rarity);
            }

            return string.Join(", ", parts.ToArray());
        }

        private static void Own(BuildHarness run, string id)
        {
            Assert.IsTrue(run.Acquire(id).Succeeded, "获得 " + id + " 应当直接成功");
        }

        private static void MaxOut(BuildHarness run, string boonId)
        {
            BoonDef boon = run.Build.Content.Boons.Get(boonId);
            for (int level = 1; level <= boon.MaxLevel; level++)
            {
                Assert.IsTrue(run.Build.AcquireBoon(boon).Succeeded);
            }
        }

        [Test]
        public void 场景_从三个候选中选一个()
        {
            BuildHarness run = RunFixtures.StartingBuild();

            // 玩家打开一份加成奖励:界面展示三个不同的加成。
            RewardOffer offer = Offer(run, RewardCategory.Boon, 7UL);
            Assert.IsTrue(offer.IsChoice);
            Assert.AreEqual(3, offer.Candidates.Count);
            Assert.AreEqual(3, new HashSet<string>(Ids(offer)).Count, Describe(offer));
            foreach (RewardCandidate candidate in offer.Candidates)
            {
                Assert.IsInstanceOf<BoonDef>(candidate.Def);
                Assert.AreEqual(ItemKind.Boon, candidate.Kind);
            }

            Assert.AreEqual(1, offer.PicksAllowed);
            Assert.IsTrue(offer.HasUnclaimed);

            // 选择一个后获得它……
            RewardCandidate chosen = offer.Candidates[1];
            AcquireResult result = offer.Take(1);
            Assert.IsTrue(result.Succeeded);
            Assert.AreEqual(1, run.Build.Boons.LevelOf(chosen.Def.Id));
            Assert.IsTrue(chosen.IsTaken);

            // ……另外两个消失:这份奖励已经领完,不能再选。
            Assert.IsTrue(offer.IsResolved);
            Assert.IsFalse(offer.HasUnclaimed);
            Assert.AreEqual(0, offer.PicksRemaining);
            Assert.Throws<InvalidOperationException>(() => offer.Take(0));
            Assert.Throws<InvalidOperationException>(() => offer.Take(2));
            Assert.AreEqual(1, run.Build.Boons.Items.Count);
        }

        [Test]
        public void 场景_可以放弃()
        {
            BuildHarness run = RunFixtures.StartingBuild();
            float powerBefore = PowerScore.Evaluate(run.Build);
            RewardOffer offer = Offer(run, RewardCategory.Relic, 11UL);
            Assert.AreEqual(3, offer.Candidates.Count);

            // 玩家对三个候选都不满意,选择放弃:不获得任何一个。
            offer.Skip();

            Assert.IsTrue(offer.IsSkipped);
            Assert.IsTrue(offer.IsResolved);
            Assert.AreEqual(0, offer.PicksTaken);
            Assert.AreEqual(0, run.Build.Relics.Items.Count);
            Assert.AreEqual(powerBefore, PowerScore.Evaluate(run.Build), 0f);
            Assert.Throws<InvalidOperationException>(() => offer.Take(0));
        }

        [Test]
        public void 性质_候选互不相同_属于门上标明的类别_数量是三个或可获得的全部()
        {
            foreach (RewardCategory category in RewardCategories.Choices)
            {
                for (ulong seed = 1; seed <= SeedCount; seed++)
                {
                    BuildHarness run = RunFixtures.StartingBuild();
                    int eligible = RewardGenerator.CountEligible(run.Build, category);
                    RewardOffer offer = Offer(run, category, seed);

                    Assert.AreEqual(category, offer.Category);
                    Assert.AreEqual(Math.Min(3, eligible), offer.Candidates.Count, category + " 种子 " + seed);
                    Assert.AreEqual(offer.Candidates.Count, new HashSet<string>(Ids(offer)).Count, category + " 种子 " + seed + ":" + Describe(offer));
                    foreach (RewardCandidate candidate in offer.Candidates)
                    {
                        Assert.AreEqual(RewardCategories.KindOf(category).Value, candidate.Kind);
                        Assert.AreEqual(candidate.Kind, ItemKinds.Of(candidate.Def).Value);
                        Assert.IsFalse(candidate.IsTaken);
                    }
                }
            }
        }

        [Test]
        public void 性质_候选不包含已拥有且无法再升级的物品()
        {
            for (ulong seed = 1; seed <= SeedCount; seed++)
            {
                BuildHarness run = RunFixtures.StartingBuild();
                MaxOut(run, "boon.normal_damage");
                MaxOut(run, "boon.sword_wave");
                Own(run, "boon.fire_enchant");
                Own(run, "relic.riposte_badge");
                Own(run, "relic.sewing_kit");
                Own(run, "skill.shockwave");

                CollectionAssert.DoesNotContain(Ids(Offer(run, RewardCategory.Boon, seed)), "boon.normal_damage");
                CollectionAssert.DoesNotContain(Ids(Offer(run, RewardCategory.Boon, seed)), "boon.sword_wave");
                CollectionAssert.DoesNotContain(Ids(Offer(run, RewardCategory.Relic, seed)), "relic.riposte_badge");
                CollectionAssert.DoesNotContain(Ids(Offer(run, RewardCategory.Relic, seed)), "relic.sewing_kit");
                CollectionAssert.DoesNotContain(Ids(Offer(run, RewardCategory.Skill, seed)), "skill.shockwave");

                foreach (RewardCategory category in RewardCategories.Choices)
                {
                    foreach (RewardCandidate candidate in Offer(run, category, seed).Candidates)
                    {
                        if (candidate.Weapon == null)
                        {
                            Assert.IsTrue(run.Build.CanAcquire(candidate.Def), candidate.Def.Id);
                        }
                    }
                }
            }
        }

        [Test]
        public void 场景_满级不再出现_没满级的加成仍会出现并标为可升级()
        {
            BuildHarness run = RunFixtures.StartingBuild();
            MaxOut(run, "boon.max_health");
            Own(run, "boon.dodge_recovery");

            bool upgradeSeen = false;
            for (ulong seed = 1; seed <= SeedCount; seed++)
            {
                RewardOffer offer = Offer(run, RewardCategory.Boon, seed);
                CollectionAssert.DoesNotContain(Ids(offer), "boon.max_health");
                foreach (RewardCandidate candidate in offer.Candidates)
                {
                    if (candidate.Def.Id == "boon.dodge_recovery")
                    {
                        upgradeSeen = true;
                        ItemCard card = candidate.CreateCard(run.Build);
                        Assert.IsTrue(card.IsUpgrade);
                        Assert.AreEqual(2, card.ShownLevel);
                    }
                }
            }

            Assert.IsTrue(upgradeSeen, "已拥有但没满级的加成应当还能出现在候选里");
        }

        [Test]
        public void 性质_已携带的武器只以更高的品质出现_没带的武器可以是任何已配置的品质()
        {
            var qualitiesSeen = new HashSet<Rarity>();
            for (ulong seed = 1; seed <= SeedCount; seed++)
            {
                BuildHarness run = RunFixtures.StartingBuild();
                RewardOffer offer = Offer(run, RewardCategory.Weapon, seed);
                Assert.AreEqual(3, offer.Candidates.Count);
                foreach (RewardCandidate candidate in offer.Candidates)
                {
                    Assert.IsNotNull(candidate.Weapon);
                    Assert.AreSame(candidate.Def, candidate.Weapon.Def);
                    Assert.AreEqual(candidate.Rarity, candidate.Weapon.Quality);
                    Assert.IsFalse(candidate.Weapon.IsCarried);
                    Assert.IsNotNull(run.Build.Config.Weapons.Qualities.Get(candidate.Rarity));

                    bool carried = candidate.Def.Id == RunFixtures.IronBlade || candidate.Def.Id == RunFixtures.Rifle;
                    if (carried)
                    {
                        Assert.That(candidate.Rarity, Is.GreaterThan(Rarity.Common), "种子 " + seed + ":" + Describe(offer));
                    }
                    else
                    {
                        qualitiesSeen.Add(candidate.Rarity);
                    }
                }
            }

            CollectionAssert.AreEquivalent(new[] { Rarity.Common, Rarity.Rare, Rarity.Epic, Rarity.Legendary }, qualitiesSeen);
        }

        [Test]
        public void 已经是最高品质的携带武器不再出现在候选里()
        {
            BuildHarness run = RunFixtures.EmptyBuild();
            run.Give(RunFixtures.IronBlade, Rarity.Legendary);
            run.Give(RunFixtures.Rifle, Rarity.Epic);

            Assert.AreEqual(0, RewardGenerator.AllowedQualities(run.Build, RunFixtures.Db().Weapons.Get(RunFixtures.IronBlade)).Count);
            CollectionAssert.AreEqual(new[] { Rarity.Legendary }, RewardGenerator.AllowedQualities(run.Build, RunFixtures.Db().Weapons.Get(RunFixtures.Rifle)));
            Assert.AreEqual(7, RewardGenerator.CountEligible(run.Build, RewardCategory.Weapon));

            for (ulong seed = 1; seed <= SeedCount; seed++)
            {
                RewardOffer offer = Offer(run, RewardCategory.Weapon, seed);
                Assert.AreEqual(3, offer.Candidates.Count);
                foreach (RewardCandidate candidate in offer.Candidates)
                {
                    Assert.AreNotEqual(RunFixtures.IronBlade, candidate.Def.Id);
                    if (candidate.Def.Id == RunFixtures.Rifle)
                    {
                        Assert.AreEqual(Rarity.Legendary, candidate.Rarity);
                    }
                }
            }
        }

        [Test]
        public void 候选的稀有度遵守出现权重()
        {
            // 模组池里三档稀有度都有:第一个候选的稀有度应当按 60 / 30 / 10 的权重出现。
            const int samples = 4000;
            var counts = new int[4];
            BuildHarness run = RunFixtures.StartingBuild();
            for (ulong seed = 1; seed <= samples; seed++)
            {
                counts[(int)Offer(run, RewardCategory.Mod, seed).Candidates[0].Rarity]++;
            }

            RarityWeightSet weights = RunFixtures.Db().Build.RarityWeights.GetWeights(RewardRoomTier.Normal, 1);
            Assert.AreEqual(weights.Common / weights.Total, counts[(int)Rarity.Common] / (float)samples, 0.04f);
            Assert.AreEqual(weights.Rare / weights.Total, counts[(int)Rarity.Rare] / (float)samples, 0.04f);
            Assert.AreEqual(weights.Epic / weights.Total, counts[(int)Rarity.Epic] / (float)samples, 0.04f);
            Assert.AreEqual(0, counts[(int)Rarity.Legendary]);
        }

        [Test]
        public void 房间难度越高_候选里高稀有度的比例越高()
        {
            const int samples = 2000;
            BuildHarness run = RunFixtures.StartingBuild();
            foreach (RewardCategory category in new[] { RewardCategory.Mod, RewardCategory.Relic, RewardCategory.Boon, RewardCategory.Weapon })
            {
                var high = new Dictionary<RewardRoomTier, int>();
                foreach (RewardRoomTier tier in new[] { RewardRoomTier.Normal, RewardRoomTier.Elite, RewardRoomTier.Hard })
                {
                    int count = 0;
                    for (ulong seed = 1; seed <= samples; seed++)
                    {
                        count += Offer(run, category, tier, HardRewardBonus.None, seed, 2).Candidates[0].Rarity != Rarity.Common ? 1 : 0;
                    }

                    high[tier] = count;
                }

                Assert.That(high[RewardRoomTier.Elite], Is.GreaterThan(high[RewardRoomTier.Normal]), category.ToString());
                Assert.That(high[RewardRoomTier.Hard], Is.GreaterThan(high[RewardRoomTier.Elite]), category.ToString());
            }
        }

        [Test]
        public void 场景_高难房间的回报_稀有度提升让候选的稀有度提高一档()
        {
            const int samples = 1000;
            BuildHarness run = RunFixtures.StartingBuild();
            foreach (RewardCategory category in new[] { RewardCategory.Mod, RewardCategory.Relic, RewardCategory.Boon, RewardCategory.Weapon })
            {
                int plainTotal = 0;
                int raisedTotal = 0;
                int raisedEpicFirst = 0;
                int plainEpicFirst = 0;
                for (ulong seed = 1; seed <= samples; seed++)
                {
                    RewardOffer plain = Offer(run, category, RewardRoomTier.Hard, HardRewardBonus.None, seed, 3);
                    RewardOffer raised = Offer(run, category, RewardRoomTier.Hard, HardRewardBonus.RarityUp, seed, 3);
                    Assert.AreEqual(HardRewardBonus.RarityUp, raised.Bonus);
                    Assert.AreEqual(1, raised.PicksAllowed);
                    Assert.AreEqual(3, raised.Candidates.Count);

                    // 这几类的池子里都有稀有以上的物品:提高一档之后,第一个候选不会是普通。
                    Assert.That(raised.Candidates[0].Rarity, Is.GreaterThan(Rarity.Common), category + " 种子 " + seed);
                    plainEpicFirst += plain.Candidates[0].Rarity == Rarity.Epic ? 1 : 0;
                    raisedEpicFirst += raised.Candidates[0].Rarity == Rarity.Epic ? 1 : 0;
                    foreach (RewardCandidate candidate in plain.Candidates)
                    {
                        plainTotal += (int)candidate.Rarity;
                    }

                    foreach (RewardCandidate candidate in raised.Candidates)
                    {
                        raisedTotal += (int)candidate.Rarity;
                    }
                }

                Assert.That(raisedTotal, Is.GreaterThan(plainTotal), category + ":候选稀有度的总和");
                Assert.That(raisedEpicFirst, Is.GreaterThan(plainEpicFirst + samples / 5), category + ":史诗的出现次数");
            }
        }

        [Test]
        public void 稀有度提升的权重是每一档挪到高一档_封顶在候选里最高的一档()
        {
            var weights = new RarityWeightSet { Common = 30f, Rare = 42f, Epic = 25f };

            RarityWeightSet toEpic = weights.ShiftedUp(Rarity.Epic);
            Assert.AreEqual(0f, toEpic.Common, 0f);
            Assert.AreEqual(30f, toEpic.Rare, 1e-4f);
            Assert.AreEqual(67f, toEpic.Epic, 1e-4f);
            Assert.AreEqual(0f, toEpic.Legendary, 0f);

            RarityWeightSet toRare = weights.ShiftedUp(Rarity.Rare);
            Assert.AreEqual(0f, toRare.Common, 0f);
            Assert.AreEqual(97f, toRare.Rare, 1e-4f);
            Assert.AreEqual(0f, toRare.Epic, 0f);

            // 候选里只有普通物品时没有可提高的档位,权重全部留在普通上。
            Assert.AreEqual(97f, weights.ShiftedUp(Rarity.Common).Common, 1e-4f);
            Assert.AreEqual(weights.Total, toEpic.Total, 1e-4f);
        }

        [Test]
        public void 场景_高难房间的回报_多选一件可以从候选中选两个()
        {
            BuildHarness run = RunFixtures.StartingBuild();
            RewardOffer offer = Offer(run, RewardCategory.Relic, RewardRoomTier.Hard, HardRewardBonus.ExtraPick, 5UL, 4);

            Assert.AreEqual(HardRewardBonus.ExtraPick, offer.Bonus);
            Assert.AreEqual(3, offer.Candidates.Count);
            Assert.AreEqual(2, offer.PicksAllowed);

            Assert.IsTrue(offer.Take(0).Succeeded);
            Assert.IsFalse(offer.IsResolved);
            Assert.IsTrue(offer.HasUnclaimed);
            Assert.AreEqual(1, offer.PicksRemaining);
            Assert.Throws<InvalidOperationException>(() => offer.Take(0), "同一个候选不能选两次");

            Assert.IsTrue(offer.Take(2).Succeeded);
            Assert.IsTrue(offer.IsResolved);
            Assert.AreEqual(2, run.Build.Relics.Items.Count);
            Assert.Throws<InvalidOperationException>(() => offer.Take(1));

            // 同一个房间不带"多选一件"时只能选一个。
            BuildHarness other = RunFixtures.StartingBuild();
            Assert.AreEqual(1, Offer(other, RewardCategory.Relic, RewardRoomTier.Hard, HardRewardBonus.None, 5UL, 4).PicksAllowed);
            Assert.AreEqual(1, Offer(other, RewardCategory.Relic, RewardRoomTier.Hard, HardRewardBonus.RarityUp, 5UL, 4).PicksAllowed);
        }

        [Test]
        public void 场景_门上标明回报_回报形式在生成门时按权重定下来_之后的候选照它发放()
        {
            RunConfig config = RunFixtures.Db().Run;
            int rarityUp = 0;
            int extraPick = 0;
            for (ulong seed = 1; seed <= 1000; seed++)
            {
                // 生成门时用门的子流定下回报形式……
                Rng doors = new RunRandom(seed).CreateStream(SeedPurposes.Doors, 3);
                HardRewardBonus bonus = HardRewardBonuses.Roll(config, doors);
                Assert.AreNotEqual(HardRewardBonus.None, bonus);
                Assert.AreEqual(bonus, HardRewardBonuses.Roll(config, new RunRandom(seed).CreateStream(SeedPurposes.Doors, 3)), "同一扇门的回报形式是确定的");
                rarityUp += bonus == HardRewardBonus.RarityUp ? 1 : 0;
                extraPick += bonus == HardRewardBonus.ExtraPick ? 1 : 0;

                // ……清房后的奖励就是门上标明的那一种。
                if (seed <= 50)
                {
                    BuildHarness run = RunFixtures.StartingBuild();
                    RewardOffer offer = Offer(run, RewardCategory.Mod, RewardRoomTier.Hard, bonus, seed, 4);
                    Assert.AreEqual(bonus, offer.Bonus);
                    Assert.AreEqual(bonus == HardRewardBonus.ExtraPick ? 2 : 1, offer.PicksAllowed);
                }
            }

            // 正式数据里两种形式的权重相同。
            Assert.AreEqual(config.Rewards.HardBonus.RarityUpWeight, config.Rewards.HardBonus.ExtraPickWeight, 0f);
            Assert.AreEqual(500, rarityUp, 60);
            Assert.AreEqual(500, extraPick, 60);

            // 权重来自数据表:把一种形式的权重改成 0 之后它不再出现。
            ContentLoadResult edited = RunFixtures.LoadWithRun(root => root["rewards"]["hardBonus"]["rarityUpWeight"] = 0);
            Assert.IsTrue(edited.Ok, RunFixtures.Describe(edited));
            for (ulong seed = 1; seed <= 200; seed++)
            {
                Assert.AreEqual(HardRewardBonus.ExtraPick, HardRewardBonuses.Roll(edited.Database.Run, new RunRandom(seed).CreateStream(SeedPurposes.Doors, 3)));
            }
        }

        [Test]
        public void 多选一件时可以只选一个然后放弃剩下的()
        {
            BuildHarness run = RunFixtures.StartingBuild();
            RewardOffer offer = Offer(run, RewardCategory.Boon, RewardRoomTier.Hard, HardRewardBonus.ExtraPick, 9UL, 2);

            Assert.IsTrue(offer.Take(1).Succeeded);
            offer.Skip();

            Assert.IsTrue(offer.IsResolved);
            Assert.AreEqual(1, offer.PicksTaken);
            Assert.AreEqual(0, offer.PicksRemaining);
            Assert.AreEqual(1, run.Build.Boons.Items.Count);
        }

        [Test]
        public void 单槽主动技能_无论已装哪件都给三个不同且可获得的候选()
        {
            foreach (var equipped in RunFixtures.Db().Skills.Items)
            {
                BuildHarness build = RunFixtures.StartingBuild();
                var empty = Offer(build, RewardCategory.Skill, 3UL);
                Assert.AreEqual(3, empty.Candidates.Count);
                CollectionAssert.AllItemsAreUnique(Ids(empty));
                Own(build, equipped.Id);
                for (ulong seed = 1; seed <= 32; seed++)
                {
                    var offer = Offer(build, RewardCategory.Skill, RewardRoomTier.Hard, HardRewardBonus.ExtraPick, seed, 1);
                    Assert.AreEqual(3, offer.Candidates.Count);
                    CollectionAssert.AllItemsAreUnique(Ids(offer));
                    CollectionAssert.DoesNotContain(Ids(offer), equipped.Id);
                    Assert.AreEqual(2, offer.PicksAllowed);
                    foreach (var candidate in offer.Candidates) Assert.IsInstanceOf<SkillDef>(candidate.Def);
                }
            }
        }

        [Test]
        public void 遗物扩池后满栏仍有可领候选_已持有遗物不再出现()
        {
            BuildHarness run = RunFixtures.StartingBuild();
            Assert.AreEqual(60, RunFixtures.Db().Relics.Count);
            for (int i = 0; i < 8; i++)
            {
                Own(run, RunFixtures.Db().Relics.Items[i].Id);
            }

            Assert.IsTrue(run.Build.Relics.IsFull);
            Assert.AreEqual(52, RewardGenerator.CountEligible(run.Build, RewardCategory.Relic));
            RewardOffer offer = Offer(run, RewardCategory.Relic, 3UL);
            Assert.AreEqual(3, offer.Candidates.Count);
            Assert.AreEqual(1, offer.PicksAllowed);
            Assert.IsFalse(offer.IsResolved);
            Assert.IsTrue(offer.HasUnclaimed);
            foreach (RewardCandidate candidate in offer.Candidates)
            {
                Assert.IsFalse(run.Build.Relics.Has(candidate.Def.Id));
            }
        }

        [Test]
        public void 选中的武器没有空栏位时由玩家决定替换_取消不消耗选择次数()
        {
            BuildHarness run = RunFixtures.StartingBuild();
            RewardOffer offer = Offer(run, RewardCategory.Weapon, 21UL);
            WeaponInstance oldSword = run.Weapons.Slots[0];

            // 两个栏位都满了:选中候选后什么都还没有改变,等玩家决定。
            AcquireResult pending = offer.Take(0);
            Assert.AreEqual(AcquireStatus.NeedsDecision, pending.Status);
            Assert.AreSame(pending.Pending, offer.Pending);
            Assert.AreEqual(1, offer.PicksRemaining);
            Assert.IsFalse(offer.IsResolved);
            Assert.AreSame(oldSword, run.Weapons.Slots[0]);
            Assert.Throws<InvalidOperationException>(() => offer.Take(1), "上一个选择还没有决定");

            // 取消:可以改选别的候选。
            offer.CancelPending();
            Assert.IsNull(offer.Pending);
            Assert.IsFalse(offer.Candidates[0].IsTaken);
            Assert.AreEqual(1, offer.PicksRemaining);

            Assert.AreEqual(AcquireStatus.NeedsDecision, offer.Take(1).Status);

            // 选一件不在候选里的现有物品:无效,仍然等玩家决定。
            Assert.AreEqual(AcquireStatus.Rejected, offer.ResolveReplace(new object()).Status);
            Assert.IsNotNull(offer.Pending);

            AcquireResult replaced = offer.ResolveReplace(oldSword);
            Assert.IsTrue(replaced.Succeeded);
            Assert.AreSame(oldSword, replaced.Removed);
            Assert.AreSame(offer.Candidates[1].Weapon, run.Weapons.Slots[0]);
            Assert.IsTrue(offer.Candidates[1].IsTaken);
            Assert.IsTrue(offer.IsResolved);
            Assert.IsNull(offer.Pending);
            Assert.Throws<InvalidOperationException>(() => offer.CancelPending());
        }

        [Test]
        public void 模组储备已满时可以把选中的模组装进空槽()
        {
            BuildHarness run = RunFixtures.StartingBuild();
            for (int i = 0; i < run.Build.Mods.ReserveLimit; i++)
            {
                run.GiveMod("mod.pierce");
            }

            RewardOffer offer = Offer(run, RewardCategory.Mod, 2UL);
            Assert.AreEqual(AcquireStatus.NeedsDecision, offer.Take(0).Status);
            Assert.That(offer.Pending.EmptySlots.Count, Is.GreaterThan(0));

            ModSlotRef slot = offer.Pending.EmptySlots[0];
            AcquireResult placed = offer.ResolvePlaceInSlot(slot.Weapon, slot.Slot);

            Assert.IsTrue(placed.Succeeded);
            Assert.IsTrue(offer.IsResolved);
            Assert.AreSame(offer.Candidates[0].Def, slot.Weapon.GetMod(slot.Slot).Def);
        }

        [Test]
        public void 界面直接处理待决定项时_奖励的领取进度按实际结果补记()
        {
            // 直接在待决定项上替换:物品到手,算选走。
            BuildHarness run = RunFixtures.StartingBuild();
            RewardOffer offer = Offer(run, RewardCategory.Weapon, 21UL);
            AcquireResult pending = offer.Take(0);
            Assert.IsTrue(pending.Pending.Replace(run.Weapons.Slots[1]).Succeeded);
            Assert.IsTrue(offer.IsResolved);
            Assert.IsTrue(offer.Candidates[0].IsTaken);
            Assert.IsNull(offer.Pending);

            // 直接在待决定项上放弃:算取消,还可以再选。
            BuildHarness other = RunFixtures.StartingBuild();
            RewardOffer second = Offer(other, RewardCategory.Weapon, 21UL);
            second.Take(0).Pending.Abandon();
            Assert.IsFalse(second.IsResolved);
            Assert.AreEqual(1, second.PicksRemaining);
            Assert.IsFalse(second.Candidates[0].IsTaken);
            Assert.AreEqual(AcquireStatus.NeedsDecision, second.Take(2).Status);
        }

        [Test]
        public void 治疗奖励没有候选_领取时直接生效()
        {
            BuildHarness run = RunFixtures.StartingBuild();
            run.Player.SetHealth(20f);
            float fraction = RunFixtures.Db().Run.Rewards.HealFraction;

            RewardOffer offer = Offer(run, RewardCategory.Heal, 1UL);
            Assert.IsFalse(offer.IsChoice);
            Assert.AreEqual(0, offer.Candidates.Count);
            Assert.AreEqual(fraction, offer.HealFraction, 0f);
            Assert.IsTrue(offer.HasUnclaimed);
            Assert.Throws<InvalidOperationException>(() => offer.Take(0));

            float healed = offer.ClaimHeal();

            Assert.AreEqual(run.Player.MaxHealth * fraction, healed, 1e-3f);
            Assert.AreEqual(20f + run.Player.MaxHealth * fraction, run.Player.Health, 1e-3f);
            Assert.IsTrue(offer.IsHealClaimed);
            Assert.IsTrue(offer.IsResolved);
            Assert.Throws<InvalidOperationException>(() => offer.ClaimHeal(), "只能领一次");

            // 接近满血时不会超过生命上限;治疗不改变战力。
            float power = PowerScore.Evaluate(run.Build);
            run.Player.SetHealth(run.Player.MaxHealth - 5f);
            Assert.AreEqual(5f, Offer(run, RewardCategory.Heal, 2UL).ClaimHeal(), 1e-3f);
            Assert.AreEqual(run.Player.MaxHealth, run.Player.Health, 1e-3f);
            Assert.AreEqual(power, PowerScore.Evaluate(run.Build), 0f);

            // 治疗也可以放弃。
            run.Player.SetHealth(10f);
            RewardOffer skipped = Offer(run, RewardCategory.Heal, 3UL);
            skipped.Skip();
            Assert.IsTrue(skipped.IsResolved);
            Assert.AreEqual(10f, run.Player.Health, 1e-3f);
            Assert.Throws<InvalidOperationException>(() => skipped.ClaimHeal());
            Assert.Throws<InvalidOperationException>(() => Offer(run, RewardCategory.Boon, 3UL).ClaimHeal());
        }

        [Test]
        public void 候选只取决于种子房间位置和构筑_与战斗随机流无关()
        {
            foreach (RewardCategory category in RewardCategories.Choices)
            {
                var random = new RunRandom(99UL);
                BuildHarness first = RunFixtures.StartingBuild();
                string a = Describe(RewardGenerator.Generate(first.Build, category, RewardRoomTier.Elite, 1, HardRewardBonus.None, random.CreateStream(SeedPurposes.Rewards, 4)));

                // 中途消耗任意次数的战斗随机流。
                for (int i = 0; i < 137; i++)
                {
                    random.Combat.NextUInt();
                }

                BuildHarness second = RunFixtures.StartingBuild();
                string b = Describe(RewardGenerator.Generate(second.Build, category, RewardRoomTier.Elite, 1, HardRewardBonus.None, random.CreateStream(SeedPurposes.Rewards, 4)));
                Assert.AreEqual(a, b, category.ToString());
            }

            // 不同的房间位置、不同的种子给出不同的候选(池子够大的类别)。
            BuildHarness run = RunFixtures.StartingBuild();
            var distinct = new HashSet<string>();
            for (int room = 1; room <= 6; room++)
            {
                distinct.Add(Describe(Offer(run, RewardCategory.Boon, RewardRoomTier.Normal, HardRewardBonus.None, 99UL, room)));
            }

            Assert.That(distinct.Count, Is.GreaterThan(3));
        }

        [Test]
        public void 候选数量与治疗比例来自数据表_改表后随之变化()
        {
            ContentLoadResult edited = RunFixtures.LoadWithRun(root =>
            {
                root["rewards"]["choices"] = 2;
                root["rewards"]["healFraction"] = 0.5;
                root["rewards"]["hardBonus"]["extraPicks"] = 2;
            });
            Assert.IsTrue(edited.Ok, RunFixtures.Describe(edited));
            BuildHarness run = RunFixtures.StartingBuild(edited.Database);

            Assert.AreEqual(2, Offer(run, RewardCategory.Boon, 7UL).Candidates.Count);
            Assert.AreEqual(0.5f, Offer(run, RewardCategory.Heal, 7UL).HealFraction, 0f);

            // 多选两件,但候选只有两个:最多选两个。
            Assert.AreEqual(2, Offer(run, RewardCategory.Boon, RewardRoomTier.Hard, HardRewardBonus.ExtraPick, 7UL, 1).PicksAllowed);

            ContentLoadResult four = RunFixtures.LoadWithRun(root =>
            {
                root["rewards"]["choices"] = 4;
                root["rewards"]["hardBonus"]["extraPicks"] = 2;
            });
            Assert.IsTrue(four.Ok, RunFixtures.Describe(four));
            BuildHarness wide = RunFixtures.StartingBuild(four.Database);
            Assert.AreEqual(4, Offer(wide, RewardCategory.Boon, 7UL).Candidates.Count);
            Assert.AreEqual(3, Offer(wide, RewardCategory.Boon, RewardRoomTier.Hard, HardRewardBonus.ExtraPick, 7UL, 1).PicksAllowed);
        }

        [TestCase("choices", 0.0, "rewards.choices")]
        [TestCase("healFraction", 0.0, "rewards.healFraction")]
        [TestCase("healFraction", 1.5, "rewards.healFraction")]
        public void 取值不合规的奖励参数被校验拒绝(string field, double value, string expectedField)
        {
            ContentLoadResult result = RunFixtures.LoadWithRun(root => root["rewards"][field] = value);

            Assert.IsFalse(result.Ok);
            StringAssert.Contains(expectedField, RunFixtures.Describe(result));
        }

        [Test]
        public void 高难回报的参数不合规或缺少局编排参数文件时被校验拒绝()
        {
            ContentLoadResult noBonus = RunFixtures.LoadWithRun(root =>
            {
                root["rewards"]["hardBonus"]["rarityUpWeight"] = 0;
                root["rewards"]["hardBonus"]["extraPickWeight"] = 0;
            });
            Assert.IsFalse(noBonus.Ok);
            StringAssert.Contains("rewards.hardBonus", RunFixtures.Describe(noBonus));

            ContentLoadResult noExtra = RunFixtures.LoadWithRun(root => root["rewards"]["hardBonus"]["extraPicks"] = 0);
            Assert.IsFalse(noExtra.Ok);
            StringAssert.Contains("rewards.hardBonus.extraPicks", RunFixtures.Describe(noExtra));

            InMemoryContentSource source = Shards.Core.Tests.Difficulty.EncounterTestData.FullSource();
            source.Remove(RunConfig.FileName);
            ContentLoadResult missing = ContentLoader.Load(source);
            Assert.IsFalse(missing.Ok);
            StringAssert.Contains(RunConfig.FileName, RunFixtures.Describe(missing));
        }

        [Test]
        public void 不合法的输入报出明确的错误()
        {
            BuildHarness run = RunFixtures.StartingBuild();
            Rng rng = RunFixtures.RewardStream(1UL, 1);

            Assert.Throws<ArgumentNullException>(() => RewardGenerator.Generate(null, RewardCategory.Boon, RewardRoomTier.Normal, 1, HardRewardBonus.None, rng));
            Assert.Throws<ArgumentNullException>(() => RewardGenerator.Generate(run.Build, RewardCategory.Boon, RewardRoomTier.Normal, 1, HardRewardBonus.None, null));
            Assert.Throws<ArgumentException>(() => RewardGenerator.Generate(run.Build, RewardCategory.None, RewardRoomTier.Normal, 1, HardRewardBonus.None, rng));
            Assert.Throws<ArgumentException>(() => RewardGenerator.Generate(run.Build, RewardCategory.Heal, RewardRoomTier.Hard, 1, HardRewardBonus.ExtraPick, rng));
            Assert.Throws<ArgumentOutOfRangeException>(() => Offer(run, RewardCategory.Boon, 1UL).Take(3));
        }

        [Test]
        public void 候选的卡片和奖励用到的文字都能显示成中文()
        {
            BuildHarness run = RunFixtures.StartingBuild();
            Shards.Core.Localization.Localizer localizer = RunFixtures.NewLocalizer();
            localizer.ShowMissingKeyMarker = true;

            foreach (RewardCategory category in RewardCategories.Choices)
            {
                foreach (RewardCandidate candidate in Offer(run, category, 13UL).Candidates)
                {
                    ItemCard card = candidate.CreateCard(run.Build);
                    Assert.AreEqual(candidate.Rarity, card.Rarity);
                    Assert.IsTrue(localizer.HasKey(card.NameKey));
                    Assert.That(card.Texts.Count, Is.GreaterThan(0));
                    if (category == RewardCategory.Weapon)
                    {
                        Assert.IsNotNull(card.Comparison, "武器候选带与手持武器的对比");
                    }
                }
            }

            foreach (RewardCategory category in RewardCategories.All)
            {
                Assert.IsTrue(localizer.HasKey(RewardCategories.NameKey(category)), category.ToString());
            }

            Assert.AreEqual("遗物", localizer.Get(RewardCategories.NameKey(RewardCategory.Relic)));
            Assert.AreEqual("治疗", localizer.Get(RewardCategories.NameKey(RewardCategory.Heal)));
            Assert.AreEqual("稀有度提升", localizer.Get(HardRewardBonuses.NameKey(HardRewardBonus.RarityUp)));
            Assert.AreEqual("多选一件", localizer.Get(HardRewardBonuses.NameKey(HardRewardBonus.ExtraPick)));
            Assert.IsNull(HardRewardBonuses.NameKey(HardRewardBonus.None));

            RunConfig config = RunFixtures.Db().Run;
            StringAssert.Contains("1", localizer.Get(HardRewardBonuses.DescKey(HardRewardBonus.ExtraPick), HardRewardBonuses.DescArgs(config)));
            StringAssert.Contains("35%", localizer.Get(RewardCategories.HealDescKey, Offer(run, RewardCategory.Heal, 1UL).HealDescArgs));
        }
    }
}
