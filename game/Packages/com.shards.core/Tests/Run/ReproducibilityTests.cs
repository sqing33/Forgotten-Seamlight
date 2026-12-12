using System;
using System.Collections.Generic;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Randomness;
using Shards.Core.Run;

namespace Shards.Core.Tests.Run
{
    /// <summary>
    /// 任务 4.7:可复现性。对应 run-structure 规格的"随机性可复现":
    /// 同一个种子、同一个选择序列模拟两局,房间序列、门、奖励候选、敌人编组完全相同;
    /// 中途消耗任意次数的战斗随机(D5:战斗内随机单独一条流)不改变生成结果。
    /// </summary>
    public class ReproducibilityTests
    {
        private static readonly DoorPolicy[] DoorPolicies =
        {
            DoorPolicy.Random, DoorPolicy.First, DoorPolicy.SameViewMode, DoorPolicy.Hardest, DoorPolicy.Safest,
        };

        private static readonly RewardPolicy[] RewardPolicies = { RewardPolicy.Random, RewardPolicy.Best, RewardPolicy.Skip };

        private static ContentDatabase Db()
        {
            return RunFixtures.Db();
        }

        /// <summary>逐项比较两局:房间序列、每一次提供的门、每个房间的敌人编组。</summary>
        private static void AssertSameRun(RunState a, RunState b, string label)
        {
            Assert.AreEqual(a.Seed, b.Seed, label);
            Assert.AreEqual(a.Outcome, b.Outcome, label);

            // 房间序列:功能类型、房间类别、模板、奖励类别、子种子、敌人编组。
            Assert.AreEqual(a.History.Count, b.History.Count, label + ":房间数");
            for (int i = 0; i < a.History.Count; i++)
            {
                RoomPlan x = a.History[i];
                RoomPlan y = b.History[i];
                Assert.AreEqual(x.Function, y.Function, label + ":第 " + i + " 个房间的功能类型");
                Assert.AreEqual(x.Category, y.Category, label + ":第 " + i + " 个房间的类别");
                Assert.AreEqual(x.TemplateId, y.TemplateId, label + ":第 " + i + " 个房间的模板");
                Assert.AreEqual(x.Reward, y.Reward, label + ":第 " + i + " 个房间的奖励类别");
                Assert.AreEqual(x.Bonus, y.Bonus, label);
                Assert.AreEqual(x.Seed, y.Seed, label);
                Assert.AreEqual(x.PlayerPower, y.PlayerPower, 0f, label);
                AssertSameEncounter(x.Encounter, y.Encounter, label + ":第 " + i + " 个房间的敌人编组");
            }

            // 每一次提供的门。
            Assert.AreEqual(a.DoorHistory.Count, b.DoorHistory.Count, label + ":门的次数");
            for (int i = 0; i < a.DoorHistory.Count; i++)
            {
                Assert.AreEqual(a.DoorHistory[i].Count, b.DoorHistory[i].Count, label + ":离开第 " + i + " 个房间时的门数");
                for (int d = 0; d < a.DoorHistory[i].Count; d++)
                {
                    Assert.AreEqual(a.DoorHistory[i][d].ToString(), b.DoorHistory[i][d].ToString(), label + ":离开第 " + i + " 个房间时的第 " + d + " 扇门");
                    AssertSameEncounter(a.DoorHistory[i][d].Encounter, b.DoorHistory[i][d].Encounter, label);
                }
            }
        }

        private static void AssertSameEncounter(EncounterPlan x, EncounterPlan y, string label)
        {
            if (x == null || y == null)
            {
                Assert.IsNull(x, label);
                Assert.IsNull(y, label);
                return;
            }

            Assert.AreEqual(x.Waves.Count, y.Waves.Count, label);
            Assert.AreEqual(x.HealthMultiplier, y.HealthMultiplier, 0f, label);
            Assert.AreEqual(x.DamageMultiplier, y.DamageMultiplier, 0f, label);
            for (int w = 0; w < x.Waves.Count; w++)
            {
                Assert.AreEqual(x.Waves[w].Enemies.Count, y.Waves[w].Enemies.Count, label);
                for (int e = 0; e < x.Waves[w].Enemies.Count; e++)
                {
                    EncounterEnemy p = x.Waves[w].Enemies[e];
                    EncounterEnemy q = y.Waves[w].Enemies[e];
                    Assert.AreEqual(p.EnemyId, q.EnemyId, label);
                    Assert.AreEqual(p.IsElite, q.IsElite, label);
                    Assert.AreEqual(p.PackId, q.PackId, label);
                    CollectionAssert.AreEqual(p.Affixes, q.Affixes, label);
                }
            }
        }

        [Test]
        public void 场景_相同种子相同结果()
        {
            for (ulong seed = 1; seed <= 120; seed++)
            {
                DoorPolicy doors = DoorPolicies[(int)(seed % (ulong)DoorPolicies.Length)];
                RewardPolicy rewards = RewardPolicies[(int)((seed / 5UL) % (ulong)RewardPolicies.Length)];
                string label = "种子 " + seed + " " + doors + "/" + rewards;

                // 用同一个种子开两局,并在每个选择点做相同的选择(选门、领奖都相同)。
                RunSim first = RunSim.Start(Db(), seed, seed + 1000UL).PlayToEnd(doors, rewards);
                RunSim second = RunSim.Start(Db(), seed, seed + 1000UL).PlayToEnd(doors, rewards);

                // 两局出现的房间、门和奖励候选相同(文字记录里包含每一份奖励的候选及其稀有度)。
                AssertSameRun(first.Run, second.Run, label);
                Assert.AreEqual(first.Trace, second.Trace, label);
                StringAssert.Contains("REWARD", first.Trace);
                CollectionAssert.AreEqual(first.PowerAtDoors, second.PowerAtDoors, label);
                Assert.AreEqual(first.Run.Result.PowerScore, second.Run.Result.PowerScore, 0f, label);
            }
        }

        [TestCase(1)]
        [TestCase(7)]
        [TestCase(137)]
        [TestCase(5000)]
        public void 中途额外消耗任意次数的战斗随机_生成结果不变(int drawsPerRoom)
        {
            for (ulong seed = 1; seed <= 40; seed++)
            {
                DoorPolicy doors = DoorPolicies[(int)(seed % (ulong)DoorPolicies.Length)];
                RewardPolicy rewards = RewardPolicies[(int)(seed % (ulong)RewardPolicies.Length)];

                RunSim quiet = RunSim.Start(Db(), seed, seed).PlayToEnd(doors, rewards);
                RunSim noisy = RunSim.Start(Db(), seed, seed);
                noisy.CombatDrawsPerRoom = drawsPerRoom;
                noisy.PlayToEnd(doors, rewards);

                AssertSameRun(quiet.Run, noisy.Run, "种子 " + seed);
                Assert.AreEqual(quiet.Trace, noisy.Trace, "种子 " + seed);

                // 战斗流确实被多消耗了:两局结束时它的状态不同。
                Assert.AreNotEqual(quiet.Run.Random.Combat.State, noisy.Run.Random.Combat.State);
            }
        }

        [Test]
        public void 在房间里真的打架_暴击判定消耗战斗随机流_也不改变之后的房间门和奖励候选()
        {
            for (ulong seed = 1; seed <= 25; seed++)
            {
                // 两局用同一个种子、同样的选择;战斗环境接在这一局的战斗随机流上。
                // 第一局每个房间打几下,第二局每个房间打的次数各不相同、而且多得多。
                RunSim brief = RunSim.StartWired(Db(), seed, seed);
                brief.InRoom = (sim, room) => Fight(sim, 3);
                brief.PlayToEnd(DoorPolicy.Random, RewardPolicy.Best);

                RunSim lengthy = RunSim.StartWired(Db(), seed, seed);
                lengthy.InRoom = (sim, room) => Fight(sim, 20 + room.RoomIndex * 13);
                lengthy.PlayToEnd(DoorPolicy.Random, RewardPolicy.Best);

                AssertSameRun(brief.Run, lengthy.Run, "种子 " + seed);
                Assert.AreEqual(brief.Trace, lengthy.Trace, "种子 " + seed);

                // 两局的战斗过程确实不同:击败数不同,战斗流的消耗也不同。
                Assert.That(lengthy.Run.Result.Kills, Is.GreaterThan(brief.Run.Result.Kills));
                Assert.AreNotEqual(brief.Run.Random.Combat.State, lengthy.Run.Random.Combat.State);

                // 不接线、完全不打架的一局,生成结果也是同一份。
                RunSim idle = RunSim.Start(Db(), seed, seed).PlayToEnd(DoorPolicy.Random, RewardPolicy.Best);
                Assert.AreEqual(idle.Trace, brief.Trace, "种子 " + seed);
            }
        }

        /// <summary>玩家打 hits 下(每一下都做暴击判定),每一下击败一个敌人。</summary>
        private static void Fight(RunSim sim, int hits)
        {
            RngState before = sim.Run.Random.Combat.State;
            for (int i = 0; i < hits; i++)
            {
                CombatUnit enemy = sim.Harness.Enemy(1f);
                sim.Harness.Combat.Hits.Resolve(new HitRequest
                {
                    Attacker = sim.Harness.Player,
                    Target = enemy,
                    BaseDamage = 50f,
                    Kind = AttackKind.Melee,
                    AttackId = sim.Harness.Combat.NextAttackId(),
                    CanCrit = true,
                });
            }

            Assert.AreNotEqual(before, sim.Run.Random.Combat.State, "暴击判定应当消耗了战斗随机流");
        }

        [Test]
        public void 不同的种子开出不同的局_不同的选择走向不同的后续()
        {
            var traces = new HashSet<string>();
            for (ulong seed = 1; seed <= 60; seed++)
            {
                traces.Add(RunSim.Start(Db(), seed, 1UL).PlayToEnd(DoorPolicy.First, RewardPolicy.Skip).Trace);
            }

            Assert.AreEqual(60, traces.Count, "六十个种子应当开出六十个不同的局");

            // 同一个种子:选门不同,之后看到的房间就不同;但每一种选法各自都是可复现的。
            int diverged = 0;
            for (ulong seed = 1; seed <= 30; seed++)
            {
                string first = RunSim.Start(Db(), seed, 1UL).PlayToEnd(DoorPolicy.First, RewardPolicy.Skip).Trace;
                string random = RunSim.Start(Db(), seed, 99UL).PlayToEnd(DoorPolicy.Random, RewardPolicy.Skip).Trace;
                string randomAgain = RunSim.Start(Db(), seed, 99UL).PlayToEnd(DoorPolicy.Random, RewardPolicy.Skip).Trace;
                Assert.AreEqual(random, randomAgain);
                diverged += first != random ? 1 : 0;
            }

            Assert.That(diverged, Is.GreaterThan(20));
        }

        [Test]
        public void 领奖也是选择_领的不同战力就不同_之后的门随之不同_但各自可复现()
        {
            int differs = 0;
            for (ulong seed = 1; seed <= 30; seed++)
            {
                RunSim taking = RunSim.Start(Db(), seed, 5UL).PlayToEnd(DoorPolicy.First, RewardPolicy.Best);
                RunSim skipping = RunSim.Start(Db(), seed, 5UL).PlayToEnd(DoorPolicy.First, RewardPolicy.Skip);

                // 第一个房间和通向第二个房间的门还没有受到领奖的影响(门在清房时生成)。
                Assert.AreEqual(taking.Run.History[1].ToString(), skipping.Run.History[1].ToString());
                for (int d = 0; d < taking.Run.DoorHistory[1].Count; d++)
                {
                    Assert.AreEqual(taking.Run.DoorHistory[1][d].ToString(), skipping.Run.DoorHistory[1][d].ToString());
                }

                differs += taking.Trace != skipping.Trace ? 1 : 0;
                Assert.AreEqual(taking.Trace, RunSim.Start(Db(), seed, 5UL).PlayToEnd(DoorPolicy.First, RewardPolicy.Best).Trace);
                Assert.AreEqual(skipping.Trace, RunSim.Start(Db(), seed, 5UL).PlayToEnd(DoorPolicy.First, RewardPolicy.Skip).Trace);
            }

            Assert.AreEqual(30, differs);
        }

        [Test]
        public void 生成用的子流与战斗流互不相干_同样的位置总是同一条子流()
        {
            var random = new RunRandom(31337UL);
            foreach (string purpose in new[] { SeedPurposes.Template, SeedPurposes.Doors, SeedPurposes.Rewards, SeedPurposes.Enemies, SeedPurposes.Room })
            {
                ulong before = random.DeriveSeed(purpose, 3, 1);
                uint firstDraw = random.CreateStream(purpose, 3, 1).NextUInt();
                for (int i = 0; i < 1000; i++)
                {
                    random.Combat.NextUInt();
                }

                Assert.AreEqual(before, random.DeriveSeed(purpose, 3, 1), purpose);
                Assert.AreEqual(firstDraw, random.CreateStream(purpose, 3, 1).NextUInt(), purpose);
                Assert.AreNotEqual(before, random.DeriveSeed(purpose, 3, 2), purpose + ":门的序号不同,子流不同");
                Assert.AreNotEqual(before, random.DeriveSeed(purpose, 4, 1), purpose + ":房间位置不同,子流不同");
                Assert.AreNotEqual(before, random.DeriveSeed(SeedPurposes.Combat, 3, 1), purpose);
            }
        }
    }
}
