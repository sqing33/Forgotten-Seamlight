using System.Collections.Generic;
using NUnit.Framework;
using Shards.Core.Randomness;

namespace Shards.Core.Tests.Randomness
{
    /// <summary>任务 1.4:D5 的伪随机数生成器与子种子派生。</summary>
    public class RngTests
    {
        [Test]
        public void 固定种子给出已知序列_PCG32参考向量()
        {
            // PCG 官方示例程序的参考输出:pcg32_srandom_r(&rng, 42u, 54u) 之后的前六个数。
            var rng = new Rng(42UL, 54UL);
            uint[] expected = { 0xa15c02b7u, 0x7b47f409u, 0xba1d3330u, 0x83d2f293u, 0xbfa4784bu, 0xcbed606eu };
            for (int i = 0; i < expected.Length; i++)
            {
                Assert.AreEqual(expected[i], rng.NextUInt(), "第 " + i + " 个数");
            }
        }

        [Test]
        public void 固定种子给出已知序列_默认流的回归值()
        {
            // 这些数由本实现算出后固定下来;任何让它们变化的改动都会破坏旧种子的复现。
            var rng = new Rng(20261212UL);
            uint[] expected = { GoldenDefaultStream0, GoldenDefaultStream1, GoldenDefaultStream2, GoldenDefaultStream3 };
            for (int i = 0; i < expected.Length; i++)
            {
                Assert.AreEqual(expected[i], rng.NextUInt(), "第 " + i + " 个数");
            }
        }

        private const uint GoldenDefaultStream0 = 4181762865u;
        private const uint GoldenDefaultStream1 = 3483767853u;
        private const uint GoldenDefaultStream2 = 1644529686u;
        private const uint GoldenDefaultStream3 = 4188606419u;

        [Test]
        public void 同一种子两次得到相同序列_不同种子得到不同序列()
        {
            var a = new Rng(7UL);
            var b = new Rng(7UL);
            var c = new Rng(8UL);
            bool anyDifferent = false;
            for (int i = 0; i < 64; i++)
            {
                uint va = a.NextUInt();
                Assert.AreEqual(va, b.NextUInt());
                if (va != c.NextUInt())
                {
                    anyDifferent = true;
                }
            }

            Assert.IsTrue(anyDifferent);
        }

        [Test]
        public void 子种子派生给出已知值()
        {
            Assert.AreEqual(GoldenSplitMix, SeedDeriver.Mix(1234567UL + 0x9E3779B97F4A7C15UL), "SplitMix64 参考向量:种子 1234567 的第一个输出");
            Assert.AreEqual(GoldenDerivedTemplate, SeedDeriver.Derive(20261212UL, SeedPurposes.Template, 0, 0));
            Assert.AreEqual(GoldenDerivedDoors, SeedDeriver.Derive(20261212UL, SeedPurposes.Doors, 3, 1));
        }

        // SplitMix64 参考实现以 1234567 为种子的第一个输出。
        private const ulong GoldenSplitMix = 6457827717110365317UL;
        private const ulong GoldenDerivedTemplate = 675212842559428980UL;
        private const ulong GoldenDerivedDoors = 13501542089760993279UL;

        [Test]
        public void 派生的子种子随用途_房间位置_选择序号各自变化()
        {
            const ulong seed = 99UL;
            var seen = new HashSet<ulong>();
            string[] purposes = { SeedPurposes.Template, SeedPurposes.Doors, SeedPurposes.Rewards, SeedPurposes.Enemies, SeedPurposes.Combat };
            foreach (string purpose in purposes)
            {
                for (int room = 0; room < 12; room++)
                {
                    for (int choice = 0; choice < 4; choice++)
                    {
                        Assert.IsTrue(seen.Add(SeedDeriver.Derive(seed, purpose, room, choice)), purpose + " 房间 " + room + " 选择 " + choice + " 与其他组合撞了");
                    }
                }
            }

            Assert.AreNotEqual(SeedDeriver.Derive(1UL, SeedPurposes.Doors, 0, 0), SeedDeriver.Derive(2UL, SeedPurposes.Doors, 0, 0));
        }

        [Test]
        public void 不同用途的子流互不影响()
        {
            var run = new RunRandom(31415UL);

            // 先单独取一遍门的子流作为基准。
            List<uint> doorsBaseline = Take(run.CreateStream(SeedPurposes.Doors, 2), 32);

            // 再把同一位置上其他用途的子流大量消耗掉。
            Rng template = run.CreateStream(SeedPurposes.Template, 2);
            Rng rewards = run.CreateStream(SeedPurposes.Rewards, 2);
            Rng enemies = run.CreateStream(SeedPurposes.Enemies, 2);
            for (int i = 0; i < 1000; i++)
            {
                template.NextUInt();
                rewards.NextFloat();
                enemies.NextInt(10);
            }

            CollectionAssert.AreEqual(doorsBaseline, Take(run.CreateStream(SeedPurposes.Doors, 2), 32));

            // 不同用途在同一位置上的序列不同。
            CollectionAssert.AreNotEqual(doorsBaseline, Take(run.CreateStream(SeedPurposes.Rewards, 2), 32));
            CollectionAssert.AreNotEqual(doorsBaseline, Take(run.CreateStream(SeedPurposes.Template, 2), 32));
        }

        [Test]
        public void 消耗战斗流不改变生成流()
        {
            var quiet = new RunRandom(271828UL);
            var busy = new RunRandom(271828UL);

            // 一局里多打了很多发子弹:战斗流被消耗的次数不同。
            for (int i = 0; i < 5000; i++)
            {
                busy.Combat.Chance(0.2f);
            }

            string[] purposes = { SeedPurposes.Template, SeedPurposes.Doors, SeedPurposes.Rewards, SeedPurposes.Enemies };
            foreach (string purpose in purposes)
            {
                for (int room = 0; room < 9; room++)
                {
                    for (int choice = 0; choice < 3; choice++)
                    {
                        CollectionAssert.AreEqual(
                            Take(quiet.CreateStream(purpose, room, choice), 16),
                            Take(busy.CreateStream(purpose, room, choice), 16),
                            purpose + " 房间 " + room + " 选择 " + choice);
                    }
                }
            }

            // 战斗流本身确实被推进了。
            Assert.AreNotEqual(quiet.Combat.State, busy.Combat.State);
        }

        [Test]
        public void 有界整数落在范围内且每个值都会出现()
        {
            var rng = new Rng(5UL);
            var counts = new int[6];
            for (int i = 0; i < 6000; i++)
            {
                int v = rng.NextInt(6);
                Assert.IsTrue(v >= 0 && v < 6);
                counts[v]++;
            }

            for (int i = 0; i < counts.Length; i++)
            {
                Assert.IsTrue(counts[i] > 800 && counts[i] < 1200, "值 " + i + " 出现 " + counts[i] + " 次,偏离均匀分布");
            }

            for (int i = 0; i < 1000; i++)
            {
                int v = rng.NextInt(-3, 4);
                Assert.IsTrue(v >= -3 && v < 4);
            }
        }

        [Test]
        public void 浮点数落在零到一之间()
        {
            var rng = new Rng(6UL);
            double sum = 0.0;
            for (int i = 0; i < 10000; i++)
            {
                float f = rng.NextFloat();
                Assert.IsTrue(f >= 0f && f < 1f);
                double d = rng.NextDouble();
                Assert.IsTrue(d >= 0.0 && d < 1.0);
                sum += f;
            }

            Assert.AreEqual(0.5, sum / 10000.0, 0.02);
        }

        [Test]
        public void 概率判定在边界值上结果确定且消耗次数一致()
        {
            var a = new Rng(11UL);
            var b = new Rng(11UL);
            for (int i = 0; i < 100; i++)
            {
                Assert.IsFalse(a.Chance(0f));
                Assert.IsTrue(b.Chance(1f));
            }

            Assert.AreEqual(a.State, b.State);
        }

        [Test]
        public void 按权重选取不会取到权重为零的项()
        {
            var rng = new Rng(12UL);
            var weights = new List<float> { 0f, 3f, 0f, 1f };
            var counts = new int[4];
            for (int i = 0; i < 4000; i++)
            {
                counts[rng.PickWeightedIndex(weights)]++;
            }

            Assert.AreEqual(0, counts[0]);
            Assert.AreEqual(0, counts[2]);
            Assert.IsTrue(counts[1] > counts[3] * 2, "权重 3 的项应明显多于权重 1 的项");
            Assert.Throws<System.ArgumentException>(() => rng.PickWeightedIndex(new List<float> { 0f, 0f }));
        }

        [Test]
        public void 洗牌可复现且不丢元素()
        {
            var first = new List<int> { 1, 2, 3, 4, 5, 6, 7, 8 };
            var second = new List<int>(first);
            new Rng(13UL).Shuffle(first);
            new Rng(13UL).Shuffle(second);
            CollectionAssert.AreEqual(first, second);
            CollectionAssert.AreEquivalent(new[] { 1, 2, 3, 4, 5, 6, 7, 8 }, first);
        }

        [Test]
        public void 状态快照可以原样恢复()
        {
            var rng = new Rng(14UL);
            rng.NextUInt();
            RngState snapshot = rng.State;
            List<uint> expected = Take(rng, 8);
            CollectionAssert.AreEqual(expected, Take(Rng.FromState(snapshot), 8));
        }

        private static List<uint> Take(Rng rng, int count)
        {
            var list = new List<uint>(count);
            for (int i = 0; i < count; i++)
            {
                list.Add(rng.NextUInt());
            }

            return list;
        }
    }
}
