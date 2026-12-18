using System.Collections.Generic;
using NUnit.Framework;
using Shards.Core.Data;
using Shards.Core.Randomness;

namespace Shards.Core.Tests.Build
{
    /// <summary>
    /// 任务 3.8:物品稀有度与按房间难度、层数调整的出现权重。对应 build-system 规格的"物品稀有度"。
    /// </summary>
    public class RarityWeightTests
    {
        private const int Samples = 20000;

        private RarityWeightsConfig _weights;

        [SetUp]
        public void SetUp()
        {
            _weights = TestData.RealContent().Database.Build.RarityWeights;
        }

        private static int[] Count(RarityWeightsConfig weights, ulong seed, RewardRoomTier tier, int floor)
        {
            var rng = new Rng(seed);
            var counts = new int[4];
            for (int i = 0; i < Samples; i++)
            {
                counts[(int)weights.Roll(rng, tier, floor)]++;
            }

            return counts;
        }

        private static float HighShare(int[] counts)
        {
            return (counts[(int)Rarity.Rare] + counts[(int)Rarity.Epic] + counts[(int)Rarity.Legendary]) / (float)Samples;
        }

        private static float Share(int[] counts, Rarity rarity)
        {
            return counts[(int)rarity] / (float)Samples;
        }

        [Test]
        public void 场景_高难房间奖励更好_固定种子大量抽样时高稀有度的比例高于同层的普通战斗房间()
        {
            foreach (ulong seed in new[] { 1UL, 20261212UL, 987654321UL })
            {
                int[] normal = Count(_weights, seed, RewardRoomTier.Normal, 1);
                int[] hard = Count(_weights, seed, RewardRoomTier.Hard, 1);

                Assert.Greater(HighShare(hard), HighShare(normal) + 0.05f, "种子 " + seed + ":稀有及以上的比例");
                Assert.Greater(Share(hard, Rarity.Epic), Share(normal, Rarity.Epic), "种子 " + seed + ":史诗的比例");
                Assert.Less(Share(hard, Rarity.Common), Share(normal, Rarity.Common), "种子 " + seed + ":普通的比例");
            }
        }

        [Test]
        public void 高难房间从真实的物品池里取物品时_取到高稀有度物品的比例同样更高()
        {
            ContentDatabase content = TestData.RealContent().Database;
            var pool = new List<ContentDef>();
            pool.AddRange(content.Mods.Items);
            pool.AddRange(content.Relics.Items);
            pool.AddRange(content.Boons.Items);
            pool.AddRange(content.Skills.Items);

            int normalHigh = 0;
            int hardHigh = 0;
            var normalRng = new RunRandom(42UL).CreateStream(SeedPurposes.Rewards, 3);
            var hardRng = new RunRandom(42UL).CreateStream(SeedPurposes.Rewards, 3);
            for (int i = 0; i < Samples; i++)
            {
                normalHigh += _weights.Pick(normalRng, pool, RewardRoomTier.Normal, 1).Rarity.Value != Rarity.Common ? 1 : 0;
                hardHigh += _weights.Pick(hardRng, pool, RewardRoomTier.Hard, 1).Rarity.Value != Rarity.Common ? 1 : 0;
            }

            Assert.Greater(hardHigh, normalHigh + Samples / 20);
        }

        [Test]
        public void 稀有度越高出现概率越低()
        {
            int[] counts = Count(_weights, 7UL, RewardRoomTier.Normal, 1);

            Assert.Greater(counts[(int)Rarity.Common], counts[(int)Rarity.Rare]);
            Assert.Greater(counts[(int)Rarity.Rare], counts[(int)Rarity.Epic]);
            Assert.Greater(counts[(int)Rarity.Epic], 0);
        }

        [Test]
        public void WP07_传说稀有度有正权重_低于史诗且能被抽到()
        {
            foreach (RewardRoomTier tier in new[] { RewardRoomTier.Normal, RewardRoomTier.Elite, RewardRoomTier.Hard })
            {
                RarityWeightSet set = _weights.GetWeights(tier, 1);
                Assert.Greater(set.Legendary, 0f, tier.ToString());
                Assert.Less(set.Legendary, set.Epic, tier.ToString());
                Assert.Greater(Count(_weights, 11UL, tier, 1)[(int)Rarity.Legendary], 0, tier.ToString());
            }
        }

        [Test]
        public void 精英房间的高稀有度比例介于普通房间与高难房间之间()
        {
            float normal = HighShare(Count(_weights, 5UL, RewardRoomTier.Normal, 1));
            float elite = HighShare(Count(_weights, 5UL, RewardRoomTier.Elite, 1));
            float hard = HighShare(Count(_weights, 5UL, RewardRoomTier.Hard, 1));

            Assert.Greater(elite, normal);
            Assert.Greater(hard, elite);
        }

        [Test]
        public void 层数越高_高稀有度的出现概率越高()
        {
            float floor1 = HighShare(Count(_weights, 9UL, RewardRoomTier.Normal, 1));
            float floor3 = HighShare(Count(_weights, 9UL, RewardRoomTier.Normal, 3));

            Assert.Greater(floor3, floor1 + 0.03f);
            Assert.Greater(_weights.GetWeights(RewardRoomTier.Normal, 3).HighRarityShare, _weights.GetWeights(RewardRoomTier.Normal, 2).HighRarityShare);
            Assert.Greater(_weights.GetWeights(RewardRoomTier.Normal, 2).HighRarityShare, _weights.GetWeights(RewardRoomTier.Normal, 1).HighRarityShare);
        }

        [Test]
        public void 权重按数据表里的公式计算_基础值加每层增量再乘房间倍率()
        {
            RarityWeightSet weights = _weights.GetWeights(RewardRoomTier.Hard, 3);

            foreach (Rarity rarity in new[] { Rarity.Common, Rarity.Rare, Rarity.Epic, Rarity.Legendary })
            {
                float expected = System.Math.Max(0f, _weights.Base.Get(rarity) + _weights.PerFloor.Get(rarity) * 2f) * _weights.RoomScale.Hard.Get(rarity);
                Assert.AreEqual(expected, weights.Get(rarity), 1e-4f, rarity.ToString());
            }

            // 抽样的比例与权重一致。
            int[] counts = Count(_weights, 13UL, RewardRoomTier.Hard, 3);
            Assert.AreEqual(weights.Epic / weights.Total, Share(counts, Rarity.Epic), 0.02f);
            Assert.AreEqual(weights.Common / weights.Total, Share(counts, Rarity.Common), 0.02f);
        }

        [Test]
        public void 层数很高时权重不会变成负数()
        {
            RarityWeightSet weights = _weights.GetWeights(RewardRoomTier.Normal, 100);

            Assert.GreaterOrEqual(weights.Common, 0f);
            Assert.Greater(weights.Total, 0f);
        }

        [Test]
        public void 同一个种子抽出的稀有度序列相同()
        {
            var first = new Rng(2026UL);
            var second = new Rng(2026UL);
            for (int i = 0; i < 200; i++)
            {
                Assert.AreEqual(_weights.Roll(first, RewardRoomTier.Elite, 1), _weights.Roll(second, RewardRoomTier.Elite, 1));
            }
        }

        private static ModDef Item(string id, Rarity rarity)
        {
            return new ModDef { Id = id, NameKey = id, Rarity = rarity };
        }

        [Test]
        public void 从候选里取物品_抽到某一档的概率只取决于权重_与这一档有多少件候选无关()
        {
            // 普通 10 件、史诗 1 件:史诗被取到的比例仍然是史诗权重占的比例,而不是 1/11。
            var pool = new List<ModDef>();
            for (int i = 0; i < 10; i++)
            {
                pool.Add(Item("common" + i, Rarity.Common));
            }

            ModDef epic = Item("epic", Rarity.Epic);
            pool.Add(epic);
            RarityWeightSet weights = _weights.GetWeights(RewardRoomTier.Normal, 1);
            float expected = weights.Epic / (weights.Common + weights.Epic);

            var rng = new Rng(77UL);
            int picked = 0;
            var commons = new HashSet<string>();
            for (int i = 0; i < Samples; i++)
            {
                ModDef item = _weights.Pick(rng, pool, RewardRoomTier.Normal, 1);
                if (ReferenceEquals(item, epic))
                {
                    picked++;
                }
                else
                {
                    commons.Add(item.Id);
                }
            }

            Assert.AreEqual(expected, picked / (float)Samples, 0.02f);
            Assert.AreEqual(10, commons.Count, "同一档里的候选均匀取,每一件都会被取到");
        }

        [Test]
        public void 从候选里取物品_候选为空返回null_只有一档稀有度时从这一档里取()
        {
            var rng = new Rng(3UL);
            Assert.IsNull(_weights.Pick(rng, new List<ModDef>(), RewardRoomTier.Normal, 1));

            var onlyEpic = new List<ModDef> { Item("a", Rarity.Epic), Item("b", Rarity.Epic) };
            for (int i = 0; i < 20; i++)
            {
                Assert.AreEqual(Rarity.Epic, _weights.Pick(rng, onlyEpic, RewardRoomTier.Normal, 1).Rarity.Value);
            }

            // 候选里只有权重为 0 的稀有度(传说)时也不会落空。
            var onlyLegendary = new List<ModDef> { Item("l", Rarity.Legendary) };
            Assert.AreEqual("l", _weights.Pick(rng, onlyLegendary, RewardRoomTier.Normal, 1).Id);
        }

        [Test]
        public void 权重参数的校验_高难房间的高稀有度比例必须高于普通房间_稀有度越高权重越低()
        {
            string build = TestData.RealSource().ReadText(BuildConfig.FileName);

            string flatHard = BuildFixtures.Mutate(build, root =>
            {
                root["rarityWeights"]["roomScale"]["hard"]["common"] = 1.0;
                root["rarityWeights"]["roomScale"]["hard"]["rare"] = 1.0;
                root["rarityWeights"]["roomScale"]["hard"]["epic"] = 1.0;
            });
            Assert.IsTrue(HasIssue(flatHard, "rarityWeights.roomScale.hard"));

            string inverted = BuildFixtures.Mutate(build, root => root["rarityWeights"]["base"]["epic"] = 500);
            Assert.IsTrue(HasIssue(inverted, "rarityWeights.base"));

            string flatFloors = BuildFixtures.Mutate(build, root =>
            {
                root["rarityWeights"]["perFloor"]["common"] = 0;
                root["rarityWeights"]["perFloor"]["rare"] = 0;
                root["rarityWeights"]["perFloor"]["epic"] = 0;
                root["rarityWeights"]["perFloor"]["legendary"] = 0;
            });
            Assert.IsTrue(HasIssue(flatFloors, "rarityWeights.perFloor"));

            string negative = BuildFixtures.Mutate(build, root => root["rarityWeights"]["roomScale"]["elite"]["rare"] = -1);
            Assert.IsTrue(HasIssue(negative, "rarityWeights.roomScale.elite.rare"));
        }

        private static bool HasIssue(string buildJson, string field)
        {
            ContentLoadResult result = ContentLoader.Load(TestData.EmptySource().Set(BuildConfig.FileName, buildJson));
            foreach (ContentIssue issue in result.Issues)
            {
                if (issue.Field == field)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
