using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Localization;
using Shards.Core.Randomness;
using Shards.Core.Run;
using Shards.Core.Tests.Build;
using Shards.Core.Tests.Difficulty;

namespace Shards.Core.Tests.Run
{
    /// <summary>
    /// 任务 4.5:D13 的局编排器与 <see cref="RoomPlan"/>。
    /// 对应 run-structure 规格的"清房后选门""门的多样性""层的编排""奖励类别",
    /// dynamic-difficulty 规格的"难度在进门前确定""高难门""高难门是可选的""高难门的回报",
    /// 以及 room-system 规格里与编排有关的"房间类别""房间模板"。不变量用多个种子、多种选门和领奖策略做性质检查。
    /// </summary>
    public class RunPlannerTests
    {
        private const int Seeds = 240;

        private static readonly DoorPolicy[] DoorPolicies =
        {
            DoorPolicy.Random, DoorPolicy.First, DoorPolicy.SameViewMode, DoorPolicy.Hardest, DoorPolicy.Safest,
        };

        private static readonly RewardPolicy[] RewardPolicies = { RewardPolicy.Random, RewardPolicy.Best, RewardPolicy.Skip };

        private static ContentDatabase Db()
        {
            return RunFixtures.Db();
        }

        private static int CombatRooms()
        {
            return Db().Run.FindLayer(1).CombatRooms;
        }

        private static float Expected(int combatRoom)
        {
            return Db().Difficulty.FindLayer(1).Rooms[combatRoom - 1].ExpectedPower;
        }

        /// <summary>当前房间之后是不是一个选择点(通向第 2 到第 N 个战斗类房间)。</summary>
        private static bool AtChoicePoint(RunState run)
        {
            int next = run.CurrentRoom.Step + 1;
            return next >= 2 && next <= run.Content.Run.FindLayer(1).CombatRooms;
        }

        /// <summary>模拟一局;每一次门生成之后、玩家领奖和选门之前调用 atDoors。</summary>
        private static RunSim Play(ContentDatabase content, ulong seed, DoorPolicy doors, RewardPolicy rewards, Action<RunSim> atDoors)
        {
            RunSim sim = RunSim.Start(content, seed, seed * 31UL + 7UL);
            int guard = 0;
            while (!sim.Run.IsEnded && guard++ < 60)
            {
                if (atDoors != null)
                {
                    atDoors(sim);
                }

                sim.Claim(rewards);
                sim.Step(doors);
            }

            Assert.IsTrue(sim.Run.IsEnded);
            return sim;
        }

        /// <summary>用多个种子、轮换各种选门和领奖策略各模拟一局。</summary>
        private static void ForAllRuns(Action<RunSim> atDoors, Action<RunSim> atEnd)
        {
            for (ulong seed = 1; seed <= Seeds; seed++)
            {
                DoorPolicy doors = DoorPolicies[(int)(seed % (ulong)DoorPolicies.Length)];
                RewardPolicy rewards = RewardPolicies[(int)((seed / (ulong)DoorPolicies.Length) % (ulong)RewardPolicies.Length)];
                RunSim sim = Play(Db(), seed, doors, rewards, atDoors);
                if (atEnd != null)
                {
                    atEnd(sim);
                }
            }
        }

        /// <summary>
        /// 直接向编排器要"离开第 step 个位置时"的门,战力由调用方给定(不必真的攒出那么多物品)。
        /// </summary>
        private static List<RoomPlan> PlanAt(ulong seed, int step, float power, Action<DoorContext> edit, ContentDatabase content = null)
        {
            RunSim sim = content == null ? RunSim.Start(seed) : RunSim.Start(content, seed, seed ^ 0x5EEDUL);
            while (sim.Run.CurrentRoom.Step < step)
            {
                sim.Step(DoorPolicy.First);
            }

            var context = new DoorContext
            {
                Current = sim.Run.CurrentRoom,
                PlayerPower = power,
                ViewModeStreak = sim.Run.ViewModeStreak,
                EliteDoorOffered = sim.Run.EliteDoorOffered,
            };
            if (edit != null)
            {
                edit(context);
            }

            return RunPlanner.PlanDoors(content ?? Db(), sim.Run.Random, sim.Build, context);
        }

        private static int countDistinctModes(List<RoomCategory> categories)
        {
            var modes = new HashSet<ViewMode>();
            foreach (RoomCategory category in categories) modes.Add(category.ViewMode);
            return modes.Count;
        }

        private static int Count(IReadOnlyList<RoomPlan> doors, RoomFunction function)
        {
            int count = 0;
            for (int i = 0; i < doors.Count; i++)
            {
                count += doors[i].Function == function ? 1 : 0;
            }

            return count;
        }

        private static string Describe(IReadOnlyList<RoomPlan> doors)
        {
            var lines = new List<string>();
            for (int i = 0; i < doors.Count; i++)
            {
                lines.Add(doors[i].ToString());
            }

            return string.Join("\n", lines.ToArray());
        }

        private static void BoostTo(BuildHarness harness, float targetPower)
        {
            foreach (BoonDef boon in harness.Build.Content.Boons.Items)
            {
                while (PowerScore.Evaluate(harness.Build) < targetPower && harness.Build.CanAcquire(boon))
                {
                    Assert.IsTrue(harness.Build.AcquireBoon(boon).Succeeded);
                }
            }

            Assert.That(PowerScore.Evaluate(harness.Build), Is.GreaterThanOrEqualTo(targetPower));
        }

        // ---------- run-structure:清房后选门 ----------

        [Test]
        public void 场景_门上信息完整()
        {
            Localizer localizer = RunFixtures.NewLocalizer();
            int doorsSeen = 0;
            ForAllRuns(sim =>
            {
                foreach (RoomPlan door in sim.Run.Doors)
                {
                    doorsSeen++;

                    // 奖励类别(没有奖励的房间标功能类型)、碎片世界、视角档位、难度档:都有,而且都有中文名称。
                    if (door.IsCombatType)
                    {
                        Assert.AreNotEqual(RewardCategory.None, door.Reward, door.ToString());
                        Assert.IsTrue(localizer.HasKey(RewardCategories.NameKey(door.Reward)));
                    }
                    else
                    {
                        Assert.AreEqual(RewardCategory.None, door.Reward, door.ToString());
                    }

                    Assert.IsTrue(localizer.HasKey(RoomFunctions.NameKey(door.Function)));
                    WorldDef world = Db().Worlds.Get(door.WorldId);
                    Assert.IsTrue(localizer.HasKey(world.NameKey));
                    Assert.IsTrue(localizer.HasKey(world.RuleDescKey));
                    Assert.IsTrue(localizer.HasKey(ViewModes.NameKey(door.ViewMode)));
                    Assert.IsTrue(localizer.HasKey(DifficultyTiers.NameKey(door.Tier)));
                    Assert.AreEqual(door.Function == RoomFunction.Hard ? DifficultyTier.Hard : DifficultyTier.Normal, door.Tier);
                }
            }, null);

            Assert.That(doorsSeen, Is.GreaterThan(Seeds * 10));
            Assert.AreEqual("田园", localizer.Get(Db().Worlds.Get("world.pastoral").NameKey));
            Assert.AreEqual("2D 俯视", localizer.Get(ViewModes.NameKey(ViewMode.TopDown2D)));
            Assert.AreEqual("高难", localizer.Get(DifficultyTiers.NameKey(DifficultyTier.Hard)));
            Assert.AreEqual("精英", localizer.Get(RoomFunctions.NameKey(RoomFunction.Elite)));
        }

        [Test]
        public void 场景_选择不可撤回()
        {
            for (ulong seed = 1; seed <= 40; seed++)
            {
                RunSim sim = RunSim.Start(seed);
                sim.Step(DoorPolicy.First);
                RunState run = sim.Run;
                Assert.That(run.Doors.Count, Is.GreaterThanOrEqualTo(2));
                var offered = new List<RoomPlan>(run.Doors);
                int chosen = (int)(seed % (ulong)offered.Count);

                // 玩家进入其中一扇门:到达对应的房间……
                RoomPlan entered = run.EnterDoor(chosen);
                Assert.AreSame(offered[chosen], entered);
                Assert.AreSame(entered, run.CurrentRoom);
                Assert.AreSame(entered, run.History[run.History.Count - 1]);

                // ……其余的门失效,无法返回选择另一扇门。
                Assert.AreEqual(RunPhase.InRoom, run.Phase);
                Assert.AreEqual(0, run.Doors.Count);
                Assert.Throws<InvalidOperationException>(() => run.EnterDoor(0));

                // 清房之后的门只通向更后面的房间。
                run.CompleteRoom();
                foreach (RoomPlan door in run.Doors)
                {
                    Assert.AreEqual(entered.RoomIndex + 1, door.RoomIndex);
                    foreach (RoomPlan old in offered)
                    {
                        Assert.AreNotSame(old, door);
                    }
                }
            }
        }

        [Test]
        public void 性质_每个选择点提供两到三扇门_其余位置只有一扇()
        {
            int two = 0;
            int three = 0;
            ForAllRuns(sim =>
            {
                RunState run = sim.Run;
                if (AtChoicePoint(run))
                {
                    Assert.That(run.Doors.Count, Is.InRange(2, 3), Describe(run.Doors));
                    two += run.Doors.Count == 2 ? 1 : 0;
                    three += run.Doors.Count == 3 ? 1 : 0;
                }
                else
                {
                    // 起始房间、最后一个战斗类房间、休整房间之后各只有一扇门。
                    Assert.AreEqual(1, run.Doors.Count, Describe(run.Doors));
                }

                for (int i = 0; i < run.Doors.Count; i++)
                {
                    Assert.AreEqual(i, run.Doors[i].DoorIndex);
                    Assert.AreEqual(run.CurrentRoom.RoomIndex + 1, run.Doors[i].RoomIndex);
                    Assert.AreEqual(run.CurrentRoom.Step + 1, run.Doors[i].Step);
                    Assert.AreEqual(1, run.Doors[i].Layer);
                }
            }, null);

            Assert.That(two, Is.GreaterThan(0));
            Assert.That(three, Is.GreaterThan(0));
        }

        // ---------- run-structure:门的多样性 ----------

        [Test]
        public void 场景_奖励类别不重复()
        {
            int threeDoorSets = 0;
            ForAllRuns(sim =>
            {
                var categories = new HashSet<RewardCategory>();
                foreach (RoomPlan door in sim.Run.Doors)
                {
                    Assert.IsTrue(categories.Add(door.Reward), "同一次提供的门奖励类别重复:\n" + Describe(sim.Run.Doors));
                }

                threeDoorSets += sim.Run.Doors.Count == 3 ? 1 : 0;
            }, null);

            Assert.That(threeDoorSets, Is.GreaterThan(Seeds), "应当出现过足够多的三扇门");
        }

        [Test]
        public void 场景_视角不会长期重复()
        {
            int limit = Db().Run.Doors.MaxViewModeStreak;
            Assert.AreEqual(3, limit);
            int streaksOfThree = 0;
            for (ulong seed = 1; seed <= Seeds; seed++)
            {
                // 玩家总是尽量进和当前房间同一视角档位的门。
                RunSim sim = Play(Db(), seed, DoorPolicy.SameViewMode, RewardPolicies[(int)(seed % 3UL)], s =>
                {
                    RunState run = s.Run;
                    if (run.ViewModeStreak < limit || !AtChoicePoint(run))
                    {
                        return;
                    }

                    // 已连续经过三个同一视角档位的房间,且存在其他可用档位:
                    // 下一次提供的门中至少有一扇通向不同的视角档位(这里是每一扇都通向不同的档位)。
                    streaksOfThree++;
                    int different = 0;
                    foreach (RoomPlan door in run.Doors)
                    {
                        different += door.ViewMode != run.CurrentRoom.ViewMode ? 1 : 0;
                    }

                    Assert.That(different, Is.GreaterThanOrEqualTo(1), Describe(run.Doors));
                    Assert.AreEqual(run.Doors.Count, different, Describe(run.Doors));
                });

                AssertNoLongStreak(sim.Run, limit);
            }

            Assert.That(streaksOfThree, Is.GreaterThan(0), "这个策略应当能走出连续三个同档位的房间");
        }

        [Test]
        public void 性质_任何走法下同一视角档位都不会连续出现超过三个房间()
        {
            ForAllRuns(null, sim => AssertNoLongStreak(sim.Run, Db().Run.Doors.MaxViewModeStreak));
        }

        private static void AssertNoLongStreak(RunState run, int limit)
        {
            int streak = 0;
            for (int i = 0; i < run.History.Count; i++)
            {
                streak = i > 0 && run.History[i].ViewMode == run.History[i - 1].ViewMode ? streak + 1 : 1;
                Assert.That(streak, Is.LessThanOrEqualTo(limit), "第 " + i + " 个房间:同一视角档位连续出现了 " + streak + " 次");
            }
        }

        [Test]
        public void 性质_同一次提供的门尽量通向不同的房间类别()
        {
            // 生产首层按 D02 只有田园 S/T 两类,连续同档上限与必经休整/Boss 同档时不可能每处都剩两类可选;
            // 这里用同一套数据加载一份含 3 个视角档位、5 个房间类别的单层测试夹具,验证多样性算法本身的保证不变。
            ContentLoadResult edited = RunFixtures.LoadWithRun(root =>
            {
                var layers = (JArray)root["layers"];
                var first = (JObject)layers[0];
                first.Remove("bossReward");
                var categories = (JArray)first["roomCategories"];
                categories.Add(new JObject { ["world"] = "world.pastoral", ["viewMode"] = "firstPerson" });
                categories.Add(new JObject { ["world"] = "world.papercut", ["viewMode"] = "overShoulder" });
                categories.Add(new JObject { ["world"] = "world.papercut", ["viewMode"] = "topDown2D" });
                root["layers"] = new JArray { first };
            });
            Assert.IsTrue(edited.Ok, RunFixtures.Describe(edited));

            int allDistinct = 0;
            int sets = 0;
            for (ulong seed = 1; seed <= Seeds; seed++)
            {
                DoorPolicy doors = DoorPolicies[(int)(seed % (ulong)DoorPolicies.Length)];
                RewardPolicy rewards = RewardPolicies[(int)((seed / (ulong)DoorPolicies.Length) % (ulong)RewardPolicies.Length)];
                RunSim sim = Play(edited.Database, seed, doors, rewards, s =>
                {
                    RunState run = s.Run;
                    if (!AtChoicePoint(run))
                    {
                        return;
                    }

                    var categories = new HashSet<RoomCategory>();
                    foreach (RoomPlan door in run.Doors)
                    {
                        categories.Add(door.Category);
                    }

                    // 三个视角档位里最多只有一个会因为"同档位连续"被排除,5 个类别覆盖三档所以至少剩两个类别。
                    Assert.That(categories.Count, Is.GreaterThanOrEqualTo(2), Describe(run.Doors));

                    // 第一个选择点上三个视角档位都可用:有几扇门就通向几个不同的类别。
                    if (run.CurrentRoom.Step == 1)
                    {
                        Assert.AreEqual(run.Doors.Count, categories.Count, Describe(run.Doors));
                    }

                    sets++;
                    allDistinct += categories.Count == run.Doors.Count ? 1 : 0;
                });
            }

            Assert.That(sets, Is.GreaterThan(0));
            Assert.That(allDistinct, Is.GreaterThan(sets * 3 / 4));
        }

        // ---------- run-structure:层的编排 ----------

        [Test]
        public void 场景_Boss前有休整()
        {
            for (ulong seed = 1; seed <= 60; seed++)
            {
                RunSim sim = RunSim.Start(seed);
                while (sim.Run.CurrentRoom.Step < CombatRooms())
                {
                    sim.Claim(RewardPolicy.Random);
                    sim.Step(DoorPolicy.Random);
                }

                // 玩家清空了这一层的最后一个常规房间:下一个房间是休整房间……
                RunState run = sim.Run;
                Assert.IsTrue(run.CurrentRoom.IsCombatType);
                Assert.AreEqual(RunPhase.RoomCleared, run.Phase);
                Assert.AreEqual(1, run.Doors.Count);
                RoomPlan rest = run.Doors[0];
                Assert.AreEqual(RoomFunction.Rest, rest.Function);
                Assert.IsFalse(rest.HasEnemies);
                Assert.IsNull(rest.Encounter);
                Assert.AreEqual(RewardCategory.None, rest.Reward);
                var restTemplate = Db().RoomTemplates.Get(rest.TemplateId);
                Assert.That(restTemplate.Supports(RoomFunction.Rest), Is.True, rest.TemplateId);
                Assert.That(restTemplate.Category, Is.EqualTo(rest.Category), "休整房应来自计划声明的世界与视角。");
                Assert.That(Db().Worlds.Get(rest.WorldId).Allows(rest.ViewMode), Is.True, rest.WorldId);
                Assert.That(RoomTemplates.For(Db(), rest.Category, RoomFunction.Rest), Does.Contain(restTemplate), "休整房应来自其世界登记的休整模板。");

                // ……休整房间没有敌人,进门后就可以继续;之后才是 Boss 房间。
                run.EnterDoor(0);
                Assert.AreEqual(RunPhase.RoomCleared, run.Phase);
                Assert.IsNull(run.Reward);
                Assert.Throws<InvalidOperationException>(() => run.CompleteRoom());
                Assert.AreEqual(1, run.Doors.Count);
                RoomPlan boss = run.Doors[0];
                Assert.AreEqual(RoomFunction.Boss, boss.Function);
                Assert.AreEqual(DifficultyTier.Normal, boss.Tier);
                Assert.AreEqual("room.pastoral.boss", boss.TemplateId);
                Assert.AreEqual(1, boss.Encounter.EnemyCount);
                Assert.That(Db().Run.Layers[0].BossCandidates.Select(c => c.Enemy),
                    Does.Contain(boss.Encounter.Waves[0].Enemies[0].EnemyId), "Boss 房的首领应来自第 1 层首领候选");
                Assert.AreEqual(Db().Difficulty.FindLayer(1).Boss.ExpectedPower, boss.ExpectedPower, 0f);
            }
        }

        [Test]
        public void 场景_每层能遇到精英()
        {
            int atLastChoice = 0;
            ForAllRuns(null, sim =>
            {
                // 玩家走完一层的常规房间:途中至少出现过一扇通向精英房间的门。
                int eliteDoors = 0;
                foreach (IReadOnlyList<RoomPlan> doors in sim.Run.DoorHistory)
                {
                    eliteDoors += Count(doors, RoomFunction.Elite);
                    Assert.That(Count(doors, RoomFunction.Elite), Is.LessThanOrEqualTo(Db().Run.Doors.MaxEliteDoors));
                }

                Assert.That(eliteDoors, Is.GreaterThanOrEqualTo(1), "种子 " + sim.Run.Seed + ":\n" + sim.Trace);
                Assert.IsTrue(sim.Run.EliteDoorOffered);

                // 前面一直没出现时,最后一个选择点必定出现一扇。
                bool before = false;
                for (int i = 0; i < CombatRooms() - 1; i++)
                {
                    before |= Count(sim.Run.DoorHistory[i], RoomFunction.Elite) > 0;
                }

                if (!before)
                {
                    atLastChoice++;
                    Assert.AreEqual(1, Count(sim.Run.DoorHistory[CombatRooms() - 1], RoomFunction.Elite));
                }
            });

            Assert.That(atLastChoice, Is.GreaterThan(0), "应当有种子是靠最后一个选择点的保底才出现精英门的");
        }

        [Test]
        public void 精英门通向的房间至少有一个精英_奖励按精英房间的稀有度权重发放()
        {
            int elites = 0;
            ForAllRuns(sim =>
            {
                foreach (RoomPlan door in sim.Run.Doors)
                {
                    if (door.Function != RoomFunction.Elite)
                    {
                        continue;
                    }

                    elites++;
                    Assert.AreEqual(DifficultyTier.Normal, door.Tier);
                    Assert.That(door.Encounter.EliteCount, Is.GreaterThanOrEqualTo(1), door.ToString());
                    Assert.AreEqual(RewardRoomTier.Elite, door.RewardTier);
                    Assert.AreEqual(HardRewardBonus.None, door.Bonus);
                    Assert.IsTrue(RewardCategories.IsChoice(door.Reward), "精英门只发三选一的奖励");
                }
            }, null);

            Assert.That(elites, Is.GreaterThan(Seeds));
        }

        [Test]
        public void 场景_第一阶段的一局_起始_六个战斗类房间_休整_Boss_通关()
        {
            ForAllRuns(null, sim =>
            {
                RunState run = sim.Run;
                Assert.AreEqual(RunOutcome.Victory, run.Outcome);
                Assert.AreEqual(RunPhase.Ended, run.Phase);
                Assert.AreEqual(0, run.Doors.Count);

                Assert.AreEqual(6, CombatRooms());
                Assert.AreEqual(CombatRooms() + 3, run.History.Count);
                Assert.AreEqual(RoomFunction.Start, run.History[0].Function);
                for (int i = 1; i <= CombatRooms(); i++)
                {
                    Assert.IsTrue(run.History[i].IsCombatType, "第 " + i + " 个房间应当是战斗类房间");
                    Assert.AreEqual(i, run.History[i].Step);
                    Assert.AreEqual(Expected(i), run.History[i].ExpectedPower, 0f);
                }

                Assert.AreEqual(RoomFunction.Rest, run.History[CombatRooms() + 1].Function);
                Assert.AreEqual(RoomFunction.Boss, run.History[CombatRooms() + 2].Function);
                for (int i = 0; i < run.History.Count; i++)
                {
                    Assert.AreEqual(i, run.History[i].RoomIndex);
                }

                Assert.Throws<InvalidOperationException>(() => run.EnterDoor(0));
                Assert.Throws<InvalidOperationException>(() => run.CompleteRoom());
            });
        }

        [Test]
        public void 起始房间没有敌人和奖励_之后只有一扇普通的战斗门_第一个房间不发治疗()
        {
            for (ulong seed = 1; seed <= Seeds; seed++)
            {
                RunSim sim = RunSim.Start(seed);
                RunState run = sim.Run;

                RoomPlan start = run.CurrentRoom;
                Assert.AreEqual(RoomFunction.Start, start.Function);
                var startTemplate = Db().RoomTemplates.Get(start.TemplateId);
                Assert.IsTrue(startTemplate.Supports(RoomFunction.Start), "起始房应来自登记为 start 的模板: " + start.TemplateId);
                Assert.AreEqual(start.Category, startTemplate.Category);
                bool startInPool = false;
                foreach (RoomCategoryDef category in Db().Run.FindLayer(1).RoomCategories)
                {
                    startInPool |= category.ToCategory().Equals(start.Category);
                }
                Assert.IsTrue(startInPool, "起始房类别应在层的类别池内: " + start.Category);
                Assert.AreEqual(ViewMode.OverShoulder, start.ViewMode);
                Assert.IsNull(start.Encounter);
                Assert.AreEqual(RewardCategory.None, start.Reward);
                Assert.AreEqual(0, start.RoomIndex);
                Assert.IsNull(run.Reward);

                Assert.AreEqual(RunPhase.RoomCleared, run.Phase);
                Assert.AreEqual(1, run.Doors.Count);
                RoomPlan first = run.Doors[0];
                Assert.AreEqual(RoomFunction.Combat, first.Function);
                Assert.AreEqual(DifficultyTier.Normal, first.Tier);
                Assert.IsTrue(RewardCategories.IsChoice(first.Reward), "开局满血,第一个房间不发治疗");
                Assert.AreEqual(Expected(1), first.ExpectedPower, 0f);

                // 开局的战力正好是第一个房间的预期战力:第一个房间是基准难度。
                Assert.AreEqual(first.ExpectedPower, first.PlayerPower, 1e-4f);
                Assert.AreEqual(first.Encounter.BaseBudget, first.Encounter.Budget, 1e-3f);
            }
        }

        [Test]
        public void 层的编排来自数据表_改房间数后一局的长度随之变化()
        {
            ContentLoadResult edited = RunFixtures.LoadWithRun(root => root["layers"][0]["combatRooms"] = 5);
            Assert.IsTrue(edited.Ok, RunFixtures.Describe(edited));

            for (ulong seed = 1; seed <= 30; seed++)
            {
                RunSim sim = Play(edited.Database, seed, DoorPolicy.Random, RewardPolicy.Random, null);
                Assert.AreEqual(RunOutcome.Victory, sim.Run.Outcome);
                Assert.AreEqual(5 + 3, sim.Run.History.Count);
                Assert.AreEqual(RoomFunction.Rest, sim.Run.History[6].Function);
                Assert.AreEqual(RoomFunction.Boss, sim.Run.History[7].Function);
                Assert.IsTrue(sim.Run.EliteDoorOffered);
            }
        }

        // ---------- room-system:房间类别与模板 ----------

        [Test]
        public void 五层路线的房间类别与模板登记_每层按阶扩展且战斗类别各有两个模板()
        {
            ContentDatabase db = Db();
            InMemoryContentSource source = EncounterTestData.FullSource();
            int expectedTemplates = JArray.Parse(source.ReadText("room_templates.json")).Count;
            JObject runJson = JObject.Parse(source.ReadText(RunConfig.FileName));
            Assert.AreEqual(expectedTemplates, db.RoomTemplates.Count);
            Assert.AreEqual(5, db.Run.Layers.Count);

            var first = db.Run.FindLayer(1);
            CollectionAssert.AreEqual(new[]
            {
                new RoomCategory("world.pastoral", ViewMode.OverShoulder),
                new RoomCategory("world.pastoral", ViewMode.TopDown2D),
            }, CategoriesOf(first));
            Assert.AreEqual(1, RoomTemplates.For(db, new RoomCategory("world.pastoral", ViewMode.OverShoulder), RoomFunction.Start).Count);
            Assert.AreEqual(1, RoomTemplates.For(db, new RoomCategory("world.pastoral", ViewMode.OverShoulder), RoomFunction.Rest).Count);
            Assert.AreEqual(1, RoomTemplates.For(db, new RoomCategory("world.pastoral", ViewMode.OverShoulder), RoomFunction.Boss).Count);

            var previous = new HashSet<RoomCategory>();
            var all = new HashSet<RoomCategory>();
            for (int i = 0; i < db.Run.Layers.Count; i++)
            {
                LayerPlanDef layer = db.Run.Layers[i];
                Assert.AreEqual(i + 1, layer.Layer);
                Assert.That(layer.CombatRooms, Is.InRange(5, 7), "每层 5–7 个常规位");
                var current = new HashSet<RoomCategory>(CategoriesOf(layer));
                Assert.That(current, Is.SupersetOf(previous), "第 " + layer.Layer + " 层应保留前面各层已开放的类别");
                if (i > 0) Assert.That(current.Count, Is.GreaterThan(previous.Count), "第 " + layer.Layer + " 层应至少新增一个世界或档位");
                foreach (RoomCategory category in current)
                {
                    Assert.That(db.Worlds.Contains(category.WorldId), Is.True, category.WorldId);
                    Assert.That(db.Worlds.Get(category.WorldId).Allows(category.ViewMode), Is.True, category.ToString());
                    foreach (RoomFunction function in new[] { RoomFunction.Combat, RoomFunction.Elite, RoomFunction.Hard })
                    {
                        Assert.That(RoomTemplates.For(db, category, function).Count, Is.GreaterThanOrEqualTo(2), category + " " + function);
                    }
                }

                previous = current;
                foreach (RoomCategory category in current) all.Add(category);
            }

            CollectionAssert.AreEquivalent(new[]
            {
                new RoomCategory("world.pastoral", ViewMode.OverShoulder),
                new RoomCategory("world.pastoral", ViewMode.TopDown2D),
                new RoomCategory("world.pastoral", ViewMode.FirstPerson),
                new RoomCategory("world.papercut", ViewMode.OverShoulder),
                new RoomCategory("world.papercut", ViewMode.TopDown2D),
                new RoomCategory("world.ukiyo", ViewMode.OverShoulder),
                new RoomCategory("world.pixel", ViewMode.TopDown2D),
            }, all);
            // 浮世绘只在第 5 层出现,第 5 层同时有不依赖浮世绘的 pixel T 兜底类别。
            for (int layer = 1; layer <= 4; layer++)
            {
                Assert.That(CategoriesOf(db.Run.FindLayer(layer)).Any(c => c.WorldId == "world.ukiyo"), Is.False,
                    "浮世绘不得出现在第 " + layer + " 层");
            }

            var fifth = CategoriesOf(db.Run.FindLayer(5));
            Assert.That(fifth.Contains(new RoomCategory("world.ukiyo", ViewMode.OverShoulder)), Is.True, "第 5 层含可选浮世绘");
            Assert.That(fifth.Contains(new RoomCategory("world.pixel", ViewMode.TopDown2D)), Is.True, "第 5 层含不依赖浮世绘的兜底类别");
            var eligibility = db.Run.WorldEligibility;
            Assert.IsNotNull(eligibility, "run.json 应配置世界资格表");
            Assert.That(eligibility.Any(e => e.World == "world.ukiyo" && !string.IsNullOrEmpty(e.UnlockKey)), Is.True,
                "浮世绘应登记解锁键,由 WP-03 接解锁来源");
            CollectionAssert.AreEquivalent(ViewModes.All, db.Worlds.Get("world.pastoral").ViewModes);
            foreach (RoomTemplateDef template in db.RoomTemplates.Items)
            {
                Assert.AreEqual(new RoomCategory(template.World, template.ViewMode), template.Category);
            }
        }

        private static List<RoomCategory> CategoriesOf(LayerPlanDef layer)
        {
            var list = new List<RoomCategory>();
            foreach (RoomCategoryDef category in layer.RoomCategories) list.Add(category.ToCategory());
            return list;
        }

        [Test]
        public void 性质_房间类别都在世界的可用档位清单内_模板属于房间的类别和功能类型()
        {
            var templatesUsed = new HashSet<string>();
            ForAllRuns(sim =>
            {
                foreach (RoomPlan door in sim.Run.Doors)
                {
                    WorldDef world = Db().Worlds.Get(door.WorldId);
                    Assert.IsTrue(world.Allows(door.ViewMode), door.ToString());

                    bool inLayerPool = false;
                    foreach (RoomCategoryDef category in Db().Run.FindLayer(1).RoomCategories)
                    {
                        inLayerPool |= category.ToCategory().Equals(door.Category);
                    }

                    Assert.IsTrue(inLayerPool, door.ToString());

                    RoomTemplateDef template = Db().RoomTemplates.Get(door.TemplateId);
                    Assert.AreEqual(door.Category, template.Category, door.ToString());
                    Assert.IsTrue(template.Supports(door.Function), door.ToString());
                    templatesUsed.Add(door.TemplateId);

                    // 敌人都可以出现在这个房间类别里。
                    if (door.Encounter != null)
                    {
                        foreach (EncounterWave wave in door.Encounter.Waves)
                        {
                            foreach (EncounterEnemy enemy in wave.Enemies)
                            {
                                Assert.IsTrue(Db().Enemies.Get(enemy.EnemyId).AppearsIn(door.WorldId, door.ViewMode), door.ToString());
                            }
                        }
                    }
                }
            }, null);

            // 首层单层模拟会在首层类别池里遍历所有可通向的模板(起始房没有门通向它)。
            var layer1Doorable = new HashSet<string>();
            foreach (RoomCategory category in CategoriesOf(Db().Run.FindLayer(1)))
            {
                foreach (RoomTemplateDef template in Db().RoomTemplates.Items)
                {
                    if (template.Category.Equals(category) && !template.Supports(RoomFunction.Start)) layer1Doorable.Add(template.Id);
                }
            }
            CollectionAssert.AreEquivalent(layer1Doorable, templatesUsed, "首层类别池里每个可通向的模板都应当出现过");
        }

        [Test]
        public void 场景_短期内不重复模板()
        {
            ForAllRuns(sim =>
            {
                // 刚使用过的模板不会被连续选中(第一阶段每个类别都有两个战斗模板)。
                foreach (RoomPlan door in sim.Run.Doors)
                {
                    Assert.AreNotEqual(sim.Run.CurrentRoom.TemplateId, door.TemplateId, door.ToString());
                }
            }, sim =>
            {
                for (int i = 1; i < sim.Run.History.Count; i++)
                {
                    Assert.AreNotEqual(sim.Run.History[i - 1].TemplateId, sim.Run.History[i].TemplateId);
                }
            });
        }

        [Test]
        public void 场景_短期内不重复模板_除非该类别只有一个模板()
        {
            // 只留一个视角档位、一个战斗模板的单层编排:没有别的可选,只能连续用同一个模板,也只能连续用同一个档位。
            InMemoryContentSource source = EncounterTestData.FullSource();
            JArray templates = JArray.Parse(source.ReadText("room_templates.json"));
            for (int i = templates.Count - 1; i >= 0; i--)
            {
                string id = (string)templates[i]["id"];
                if (id != "room.pastoral.shoulder.a" && id != "room.pastoral.start" && id != "room.pastoral.rest" && id != "room.pastoral.boss")
                {
                    templates.RemoveAt(i);
                }
            }

            JObject runJson = JObject.Parse(source.ReadText(RunConfig.FileName));
            var layers = (JArray)runJson["layers"];
            var firstLayer = (JObject)layers[0];
            var categories = (JArray)firstLayer["roomCategories"];
            while (categories.Count > 1)
            {
                categories.RemoveAt(categories.Count - 1);
            }
            firstLayer.Remove("bossReward");
            runJson["layers"] = new JArray { firstLayer };
            ContentLoadResult edited = ContentLoader.Load(source.Set("room_templates.json", templates.ToString()).Set(RunConfig.FileName, runJson.ToString()));
            Assert.IsTrue(edited.Ok, RunFixtures.Describe(edited));

            RunSim sim = Play(edited.Database, 5UL, DoorPolicy.Random, RewardPolicy.Random, null);
            Assert.AreEqual(RunOutcome.Victory, sim.Run.Outcome);
            for (int i = 1; i <= 6; i++)
            {
                Assert.AreEqual("room.pastoral.shoulder.a", sim.Run.History[i].TemplateId);
                Assert.AreEqual(ViewMode.OverShoulder, sim.Run.History[i].ViewMode);
            }
        }

        // ---------- run-structure:奖励类别 ----------

        [Test]
        public void 场景_奖励与门一致()
        {
            var seen = new HashSet<RewardCategory>();
            int relicRooms = 0;
            for (ulong seed = 1; seed <= Seeds; seed++)
            {
                RunSim sim = RunSim.Start(seed);
                while (!sim.Run.IsEnded)
                {
                    RoomPlan room = sim.Step(DoorPolicies[(int)(seed % (ulong)DoorPolicies.Length)]);
                    if (sim.Run.IsEnded)
                    {
                        break;
                    }

                    RewardOffer reward = sim.Run.Reward;
                    if (room.Reward == RewardCategory.None)
                    {
                        Assert.IsNull(reward, room.ToString());
                        continue;
                    }

                    // 玩家清房后得到的是进门前门上标明的类别(连同高难门标明的额外回报)。
                    Assert.IsNotNull(reward, room.ToString());
                    Assert.AreEqual(room.Reward, reward.Category);
                    Assert.AreEqual(room.Bonus, reward.Bonus);
                    Assert.AreEqual(room.RewardTier, reward.RoomTier);
                    seen.Add(room.Reward);
                    foreach (RewardCandidate candidate in reward.Candidates)
                    {
                        Assert.AreEqual(RewardCategories.KindOf(room.Reward).Value, candidate.Kind);
                    }

                    if (room.Reward == RewardCategory.Relic)
                    {
                        relicRooms++;
                        foreach (RewardCandidate candidate in reward.Candidates)
                        {
                            Assert.IsInstanceOf<RelicDef>(candidate.Def);
                        }
                    }

                    sim.Claim(RewardPolicies[(int)(seed % 3UL)]);
                }
            }

            // 第一阶段的六种类别都出现过。
            CollectionAssert.AreEquivalent(RewardCategories.All, seen);
            Assert.That(relicRooms, Is.GreaterThan(0));
        }

        [Test]
        public void 性质_门上标明的三选一类别到领取时一定还有候选()
        {
            // 领奖最积极的走法:每次都把能选的选满。门是在上一份奖励还没领的时候生成的,
            // 所以生成门时要把那份奖励可能拿走的物品扣掉。
            for (ulong seed = 1; seed <= Seeds; seed++)
            {
                RunSim sim = RunSim.Start(seed);
                while (!sim.Run.IsEnded)
                {
                    sim.Claim(seed % 2UL == 0UL ? RewardPolicy.Best : RewardPolicy.Random);
                    RoomPlan room = sim.Step(seed % 3UL == 0UL ? DoorPolicy.Hardest : DoorPolicy.Random);
                    if (!sim.Run.IsEnded && sim.Run.Reward != null && sim.Run.Reward.IsChoice)
                    {
                        Assert.AreEqual(3, sim.Run.Reward.Candidates.Count, room.ToString());

                        Assert.IsTrue(sim.Run.Reward.HasUnclaimed);
                    }
                }
            }
        }

        [Test]
        public void 单槽技能多取不减少后续合法候选_遗物扩池后满栏仍可标遗物门()
        {
            RunSim sim = RunSim.Start(3UL);
            sim.Step(DoorPolicy.First);
            BuildHarness harness = sim.Harness;
            var context = new DoorContext { Current = sim.Run.CurrentRoom, PlayerPower = 100f,
                PendingReward = RewardCategory.Skill, PendingPicks = 2 };
            Assert.IsTrue(RunPlanner.IsOfferable(Db(), harness.Build, context, RewardCategory.Skill));
            Assert.IsTrue(harness.Acquire("skill.shockwave").Succeeded);
            Assert.AreEqual(14, RewardGenerator.CountEligible(harness.Build, RewardCategory.Skill));
            Assert.IsTrue(RunPlanner.IsOfferable(Db(), harness.Build, context, RewardCategory.Skill));

            // 遗物扩到 60 件后,遗物栏满 8 件时池里仍有 52 件可抽:遗物门照常可标(选中后由玩家决定替换)。
            for (int i = 0; i < 8; i++)
            {
                Assert.IsTrue(harness.Acquire(Db().Relics.Items[i].Id).Succeeded);
            }

            Assert.IsTrue(harness.Build.Relics.IsFull);
            Assert.AreEqual(52, RewardGenerator.CountEligible(harness.Build, RewardCategory.Relic));
            context.PendingReward = RewardCategory.None;
            Assert.IsTrue(RunPlanner.IsOfferable(Db(), harness.Build, context, RewardCategory.Relic));
        }

        // ---------- dynamic-difficulty:难度在进门前确定 ----------

        [Test]
        public void 场景_进房后难度不变()
        {
            for (ulong seed = 1; seed <= 60; seed++)
            {
                RunSim sim = RunSim.Start(seed);
                sim.Step(DoorPolicy.First);
                RunState run = sim.Run;

                // 门已经生成:记下每扇门通向的房间。
                var doors = new List<RoomPlan>(run.Doors);
                var before = new List<string>();
                foreach (RoomPlan door in doors)
                {
                    before.Add(door.ToString());
                    Assert.AreEqual(run.PowerScore, door.PlayerPower, 1e-4f, "难度按生成门时的战力确定");
                }

                // 门生成之后玩家才获得物品:领取这个房间的奖励,再额外拿到两件史诗物品。
                float powerAtDoors = run.PowerScore;
                sim.Claim(RewardPolicy.Best);
                Assert.IsTrue(sim.Harness.Acquire("relic.riposte_badge").Succeeded || sim.Build.Relics.Has("relic.riposte_badge"));
                Assert.IsTrue(sim.Harness.Acquire("mod.overload").Succeeded);
                Assert.That(run.PowerScore, Is.GreaterThan(powerAtDoors + 30f));

                // 已生成的门所通向房间的难度不变。
                for (int i = 0; i < doors.Count; i++)
                {
                    Assert.AreSame(doors[i], run.Doors[i]);
                    Assert.AreEqual(before[i], run.Doors[i].ToString());
                    Assert.AreEqual(powerAtDoors, run.Doors[i].PlayerPower, 0f);
                }

                // 进房之后,房间用的就是门上那一份计划;在房间里拾取物品也不改变剩余波次。
                int chosen = (int)(seed % (ulong)doors.Count);
                EncounterPlan encounter = doors[chosen].Encounter;
                RoomPlan room = run.EnterDoor(chosen);
                Assert.AreSame(doors[chosen], room);
                Assert.AreSame(encounter, run.CurrentRoom.Encounter);
                Assert.IsTrue(sim.Harness.Acquire("boon.sword_wave").Succeeded);
                Assert.AreSame(encounter, run.CurrentRoom.Encounter);
                Assert.AreEqual(before[chosen], run.CurrentRoom.ToString());
                Assert.AreEqual(powerAtDoors, run.CurrentRoom.PlayerPower, 0f);
            }
        }

        [Test]
        public void 门携带的敌人编组就是用生成门时的战力和这扇门的子流编出来的()
        {
            ForAllRuns(sim =>
            {
                RunState run = sim.Run;
                foreach (RoomPlan door in run.Doors)
                {
                    if (!door.HasEnemies)
                    {
                        Assert.IsNull(door.Encounter);
                        continue;
                    }

                    RoomPosition position = door.Function == RoomFunction.Boss ? RoomPosition.Boss(1) : RoomPosition.Combat(1, door.Step);
                    var request = new EncounterRequest
                    {
                        PlayerPower = run.PowerScore,
                        Position = position,
                        Function = door.Function,
                        WorldId = door.WorldId,
                        ViewMode = door.ViewMode,
                        BossId = door.Function == RoomFunction.Boss ? door.Encounter.Waves[0].Enemies[0].EnemyId : null,
                    };
                    EncounterPlan expected = EncounterPlanner.Plan(Db(), request, run.Random.CreateStream(SeedPurposes.Enemies, door.RoomIndex, door.DoorIndex));
                    Assert.AreEqual(expected.ToString(), door.Encounter.ToString());
                    Assert.AreEqual(door.Function, door.Encounter.Function);

                    RoomDifficulty difficulty = DifficultyCalculator.Evaluate(Db().Difficulty, run.PowerScore, position, door.Tier);
                    Assert.AreEqual(difficulty.Budget, door.Encounter.Budget, 1e-3f);
                    Assert.AreEqual(difficulty.ExpectedPower, door.ExpectedPower, 0f);
                    Assert.AreEqual(run.Random.DeriveSeed(SeedPurposes.Room, door.RoomIndex, door.DoorIndex), door.Seed);
                }
            }, null);
        }

        [Test]
        public void 战力不同的两名玩家面前同一位置的普通门_敌人配置随战力变化()
        {
            int differs = 0;
            for (ulong seed = 1; seed <= 40; seed++)
            {
                List<RoomPlan> weak = PlanAt(seed, 3, Expected(4) * 0.7f, null);
                List<RoomPlan> strong = PlanAt(seed, 3, Expected(4) * 1.5f, c => c.EliteDoorOffered = true);
                RoomPlan weakDoor = weak.Find(d => d.Function == RoomFunction.Combat);
                RoomPlan strongDoor = strong.Find(d => d.Function == RoomFunction.Combat);

                Assert.That(strongDoor.Encounter.Budget, Is.GreaterThan(weakDoor.Encounter.Budget));
                Assert.AreEqual(weakDoor.Encounter.BaseBudget, strongDoor.Encounter.BaseBudget, 0f);
                differs += strongDoor.Encounter.EnemyCount + strongDoor.Encounter.AffixCount > weakDoor.Encounter.EnemyCount + weakDoor.Encounter.AffixCount ? 1 : 0;
            }

            Assert.That(differs, Is.GreaterThan(30), "战力高时敌人的数量或词缀应当更多");
        }

        // ---------- dynamic-difficulty:高难门 ----------

        private static float HardDoorRate(float power, int step, int samples)
        {
            int hard = 0;
            for (ulong seed = 1; seed <= (ulong)samples; seed++)
            {
                hard += Count(PlanAt(seed, step, power, null), RoomFunction.Hard) > 0 ? 1 : 0;
            }

            return hard / (float)samples;
        }

        [Test]
        public void 场景_强装备引出高难门()
        {
            const int samples = 400;
            float expected = Expected(3);

            // 战力明显高于预期战力(领先 50%)并清空一个房间:提供的门中有较高概率包含高难门。
            float strong = HardDoorRate(expected * 1.5f, 2, samples);
            Assert.That(strong, Is.GreaterThan(0.75f));
            Assert.AreEqual(DifficultyCalculator.HardDoorChance(Db().Difficulty, expected * 1.5f, expected), strong, 0.07f);

            // 领先越多概率越高。
            float slight = HardDoorRate(expected * 1.1f, 2, samples);
            float medium = HardDoorRate(expected * 1.3f, 2, samples);
            Assert.That(slight, Is.GreaterThan(0.15f));
            Assert.That(medium, Is.GreaterThan(slight + 0.1f));
            Assert.That(strong, Is.GreaterThan(medium + 0.1f));
            Assert.AreEqual(DifficultyCalculator.HardDoorChance(Db().Difficulty, expected * 1.1f, expected), slight, 0.07f);
        }

        [Test]
        public void 场景_强装备引出高难门_用真实的构筑走一遍()
        {
            int hard = 0;
            const int samples = 200;
            for (ulong seed = 1; seed <= samples; seed++)
            {
                RunSim sim = RunSim.Start(seed);
                sim.Run.EnterDoor(0);

                // 在第一个房间里就攒出了远超预期的装备。
                BoostTo(sim.Harness, Expected(2) * 1.6f);
                sim.Run.CompleteRoom();

                bool any = Count(sim.Run.Doors, RoomFunction.Hard) > 0;
                hard += any ? 1 : 0;
                if (any)
                {
                    Assert.AreEqual(3, sim.Run.Doors.Count, "高难门是最少门数之外额外的一扇");
                }
            }

            Assert.That(hard, Is.GreaterThan(samples * 3 / 4));
        }

        [Test]
        public void 场景_战力不足时没有高难门()
        {
            // 战力低于预期战力:提供的门中不出现高难门。
            for (int step = 1; step < CombatRooms(); step++)
            {
                float expected = Expected(step + 1);
                foreach (float ratio in new[] { 0.3f, 0.7f, 0.99f, 1f })
                {
                    for (ulong seed = 1; seed <= 80; seed++)
                    {
                        List<RoomPlan> doors = PlanAt(seed, step, expected * ratio, null);
                        Assert.AreEqual(0, Count(doors, RoomFunction.Hard), "战力是预期的 " + ratio + " 倍:\n" + Describe(doors));
                    }
                }
            }

            Assert.AreEqual(0f, DifficultyCalculator.HardDoorChance(Db().Difficulty, 99f, 100f), 0f);
            Assert.AreEqual(0f, DifficultyCalculator.HardDoorChance(Db().Difficulty, 100f, 100f), 0f);
        }

        [Test]
        public void 性质_高难门只在战力高于预期战力时出现_每次最多一扇()
        {
            int hardDoors = 0;
            ForAllRuns(sim =>
            {
                RunState run = sim.Run;
                int hard = Count(run.Doors, RoomFunction.Hard);
                Assert.That(hard, Is.LessThanOrEqualTo(1), Describe(run.Doors));
                if (hard > 0)
                {
                    hardDoors++;
                    Assert.IsTrue(AtChoicePoint(run));
                    Assert.That(run.PowerScore, Is.GreaterThan(Expected(run.CurrentRoom.Step + 1)), Describe(run.Doors));
                }
            }, null);

            Assert.That(hardDoors, Is.GreaterThan(0));
        }

        [Test]
        public void 高难门出现的概率来自数据表_随领先幅度线性增加并封顶()
        {
            DifficultyConfig config = Db().Difficulty;
            Assert.AreEqual(0.15f, config.HardDoor.BaseChance, 1e-6f);
            Assert.AreEqual(1.5f, config.HardDoor.ChancePerLead, 1e-6f);
            Assert.AreEqual(0.9f, config.HardDoor.MaxChance, 1e-6f);

            Assert.AreEqual(0.15f + 1.5f * 0.1f, DifficultyCalculator.HardDoorChance(config, 110f, 100f), 1e-4f);
            Assert.AreEqual(0.15f + 1.5f * 0.4f, DifficultyCalculator.HardDoorChance(config, 140f, 100f), 1e-4f);
            Assert.AreEqual(0.9f, DifficultyCalculator.HardDoorChance(config, 300f, 100f), 1e-6f);

            float previous = 0f;
            for (int i = 0; i <= 60; i++)
            {
                float chance = DifficultyCalculator.HardDoorChance(config, 100f + i * 2f, 100f);
                Assert.That(chance, Is.GreaterThanOrEqualTo(previous));
                previous = chance;
            }

            ContentLoadResult edited = RunFixtures.LoadWithDifficulty(root =>
            {
                root["hardDoor"]["baseChance"] = 0;
                root["hardDoor"]["chancePerLead"] = 0.5;
                root["hardDoor"]["maxChance"] = 0.4;
            });
            Assert.IsTrue(edited.Ok, RunFixtures.Describe(edited));
            Assert.AreEqual(0.25f, DifficultyCalculator.HardDoorChance(edited.Database.Difficulty, 150f, 100f), 1e-4f);
            Assert.AreEqual(0.4f, DifficultyCalculator.HardDoorChance(edited.Database.Difficulty, 400f, 100f), 1e-6f);

            Assert.Throws<ArgumentOutOfRangeException>(() => DifficultyCalculator.HardDoorChance(config, -1f, 100f));
            Assert.Throws<ArgumentOutOfRangeException>(() => DifficultyCalculator.HardDoorChance(config, 100f, 0f));
        }

        [Test]
        public void 高难门通向的房间难度是基准的一点六倍_至少含一个带词缀的精英_并有固定的高难标识()
        {
            int checkedDoors = 0;
            for (ulong seed = 1; seed <= 150; seed++)
            {
                int step = 1 + (int)(seed % 5UL);
                float power = Expected(step + 1) * 1.6f;
                List<RoomPlan> doors = PlanAt(seed, step, power, null);
                foreach (RoomPlan door in doors)
                {
                    if (door.Function != RoomFunction.Hard)
                    {
                        continue;
                    }

                    checkedDoors++;
                    Assert.AreEqual(DifficultyTier.Hard, door.Tier);
                    Assert.AreEqual(RewardRoomTier.Hard, door.RewardTier);
                    Assert.AreEqual(door.Encounter.BaseBudget * Db().Difficulty.HardMultiplier, door.Encounter.Budget, 1e-2f);
                    Assert.AreEqual(1.6f, Db().Difficulty.HardMultiplier, 1e-6f);
                    Assert.That(door.Encounter.EliteCount, Is.GreaterThanOrEqualTo(1));
                    Assert.That(door.Encounter.AffixCount, Is.GreaterThanOrEqualTo(1));

                    // 明显高于同位置的普通门(哪怕普通门已经因为战力高而上调)。
                    foreach (RoomPlan other in doors)
                    {
                        if (other.Function != RoomFunction.Hard)
                        {
                            Assert.AreEqual(DifficultyTier.Normal, other.Tier);
                            Assert.That(door.Encounter.Budget, Is.GreaterThan(other.Encounter.Budget));
                        }
                    }
                }
            }

            Assert.That(checkedDoors, Is.GreaterThan(100));
        }

        // ---------- dynamic-difficulty:高难门是可选的 ----------

        [Test]
        public void 场景_总有普通门()
        {
            int withHard = 0;
            for (ulong seed = 1; seed <= 300; seed++)
            {
                int step = 1 + (int)(seed % 5UL);
                List<RoomPlan> doors = PlanAt(seed, step, Expected(step + 1) * (1.2f + (seed % 4UL) * 0.3f), c => c.EliteDoorOffered = seed % 2UL == 0UL);
                if (Count(doors, RoomFunction.Hard) == 0)
                {
                    continue;
                }

                // 清房后出现了高难门:同时至少还有一扇普通难度的门可以选择。
                withHard++;
                int normalTier = 0;
                foreach (RoomPlan door in doors)
                {
                    normalTier += door.Tier == DifficultyTier.Normal ? 1 : 0;
                }

                Assert.That(normalTier, Is.GreaterThanOrEqualTo(1), Describe(doors));
                Assert.That(Count(doors, RoomFunction.Combat), Is.GreaterThanOrEqualTo(1), "而且其中总有一扇是普通的战斗门:\n" + Describe(doors));
                Assert.AreEqual(1, Count(doors, RoomFunction.Hard));
            }

            Assert.That(withHard, Is.GreaterThan(150));
        }

        [Test]
        public void 性质_每个选择点都有一扇普通的战斗门()
        {
            ForAllRuns(sim =>
            {
                if (AtChoicePoint(sim.Run))
                {
                    Assert.That(Count(sim.Run.Doors, RoomFunction.Combat), Is.GreaterThanOrEqualTo(1), Describe(sim.Run.Doors));
                }

                foreach (RoomPlan door in sim.Run.Doors)
                {
                    if (door.IsCombatType)
                    {
                        Assert.AreEqual(door.Function == RoomFunction.Hard, door.Tier == DifficultyTier.Hard);
                    }
                }
            }, null);
        }

        [Test]
        public void WP07_种子525_武器池扩到8把后仍保留武器门并抽到传说候选()
        {
            RunSim sim = RunSim.Start(525UL);
            sim.Step(DoorPolicy.First);
            Assert.AreEqual(Rarity.Rare, sim.Run.Reward.Candidates[2].Rarity);
            Assert.AreEqual(AcquireStatus.NeedsDecision, sim.Run.Reward.Take(2).Status);
            Assert.IsTrue(sim.Run.Reward.ResolveReplace(sim.Harness.Weapons.Slots[0]).Succeeded);

            sim.Run.EnterDoor(1);
            sim.Run.CompleteRoom();
            Assert.AreEqual(3, sim.Run.Reward.Candidates.Count);
            Assert.AreEqual(Rarity.Legendary, sim.Run.Reward.Candidates[1].Rarity, "8 把武器池里能抽到传说品质");
            Assert.AreEqual(AcquireStatus.NeedsDecision, sim.Run.Reward.Take(1).Status);
            Assert.IsTrue(sim.Run.Reward.ResolveReplace(sim.Harness.Weapons.Slots[1]).Succeeded);
            Assert.AreEqual(7, RewardGenerator.CountEligible(sim.Build, RewardCategory.Weapon), "只剩被携带到传说品质的那一把被排除");
            Assert.AreEqual(RewardCategory.Mod, sim.Run.Doors[0].Reward, Describe(sim.Run.Doors));
            Assert.AreEqual(RewardCategory.Relic, sim.Run.Doors[1].Reward);
            Assert.AreEqual(RoomFunction.Elite, sim.Run.Doors[2].Function);
            Assert.AreEqual(RewardCategory.Weapon, sim.Run.Doors[2].Reward, "候选仍足三张,武器门不被排除");
            sim.Run.EnterDoor(2);
            sim.Run.CompleteRoom();
            Assert.AreEqual(3, sim.Run.Reward.Candidates.Count);
        }

        [Test]
        public void WP07_武器候选不足三张时_路线仍排除武器门()
        {
            ContentDatabase content = RunFixtures.Db();
            BuildHarness harness = RunFixtures.EmptyBuild(content);
            harness.Build.UnlockedFilter = def => !(def is WeaponDef weapon)
                || weapon.Id == RunFixtures.IronBlade || weapon.Id == RunFixtures.Rifle;
            RunState run = RunState.Start(content, new RunRandom(525UL), harness.Build);
            Assert.AreEqual(2, RewardGenerator.CountEligible(harness.Build, RewardCategory.Weapon), "只有两把可用武器且都已携带在普通品质");
            RoomPlan room = run.EnterDoor(0);
            if (room.HasEnemies)
            {
                run.CompleteRoom();
            }

            Assert.IsNotNull(run.Reward);
            Assert.AreNotEqual(RewardCategory.Weapon, run.Reward.Category, "不足三张候选时不生成武器奖励门");
            foreach (RoomPlan door in run.Doors)
            {
                Assert.AreNotEqual(RewardCategory.Weapon, door.Reward);
            }
        }

        // ---------- dynamic-difficulty:高难门的回报 ----------

        // 遗物扩充到八件之后,这两扇门都还留有提档的余地(可获得的遗物多于三件,且没有哪一档占满),
        // 所以两处都是"稀有度提升"。"没有余地时改用多选一件"由  同档遗物不能提档_多取也要预留本房未领的两件  覆盖。
        [TestCase(0, HardRewardBonus.RarityUp)]
        [TestCase(2, HardRewardBonus.RarityUp)]
        public void 种子29_高难遗物门只在尚有抽取余地时提档(int thirdDoor, HardRewardBonus bonus)
        {
            RunSim sim = RunSim.Start(29UL);
            for (int i = 0; i < 2; i++)
            {
                sim.Step(DoorPolicy.First);
                sim.Claim(RewardPolicy.Best);
            }

            sim.Run.EnterDoor(thirdDoor);
            sim.Run.CompleteRoom();
            RoomPlan hard = sim.Run.Doors[2];
            Assert.AreEqual(RoomFunction.Hard, hard.Function);
            Assert.AreEqual(RewardCategory.Relic, hard.Reward);
            Assert.AreEqual(bonus, hard.Bonus);
            sim.Claim(RewardPolicy.Best);
            sim.Run.EnterDoor(hard.DoorIndex);
            sim.Run.CompleteRoom();
            Assert.AreEqual(3, sim.Run.Reward.Candidates.Count);
            Assert.AreEqual(bonus == HardRewardBonus.ExtraPick ? 2 : 1, sim.Run.Reward.PicksAllowed);
        }

        [Test]
        public void 同档遗物不能提档_多取也要预留本房未领的两件()
        {
            ContentLoadResult result = LoadWithTable("relics.json", relics =>
            {
                // 缩回原 8 件:60 件全 rare 时遗物栏上限 8 件永远到不了"可获得的遗物不足三件"。
                while (relics.Count > 8)
                {
                    relics.RemoveAt(relics.Count - 1);
                }

                foreach (JToken relic in relics)
                {
                    relic["rarity"] = "rare";
                }
            });
            Assert.IsTrue(result.Ok, RunFixtures.Describe(result));
            RunSim sim = RunSim.Start(result.Database, 29UL, 1UL);
            for (int i = 0; i < 3; i++)
            {
                sim.Step(DoorPolicy.First);
            }

            var context = new DoorContext
            {
                Current = sim.Run.CurrentRoom,
                PlayerPower = Expected(4) * 2f,
                PendingReward = RewardCategory.Relic,
                PendingPicks = 2,
            };
            List<RoomPlan> doors = RunPlanner.PlanDoors(result.Database, sim.Run.Random, sim.Build, context);
            Assert.AreEqual(RewardCategory.Relic, doors[2].Reward);
            Assert.AreEqual(HardRewardBonus.ExtraPick, doors[2].Bonus);
            // 一件一件地拿:本房还没领的两件也要预留,直到"可获得的遗物减去预留的两件不足三件"。
            int owned = 0;
            while (RunPlanner.IsOfferable(result.Database, sim.Build, context, RewardCategory.Relic))
            {
                Assert.IsTrue(sim.Harness.Acquire(result.Database.Relics.Items[owned].Id).Succeeded);
                owned++;
                Assert.LessOrEqual(owned, result.Database.Relics.Count);
            }

            Assert.IsFalse(RunPlanner.IsOfferable(result.Database, sim.Build, context, RewardCategory.Relic));
            Assert.AreEqual(result.Database.Relics.Count - 4, owned, "可获得的遗物减去预留的两件不足三件时,门不再能标遗物");
        }

        [Test]
        public void 高难技能门待领后只剩三个候选时兑现多取()
        {
            // 主动技能池扩到 15 件后，原「4 件技能池待领 1 个后只剩 3 个候选」的前提不再成立；
            // 这里把技能表裁回扩池前的 4 件来复现这个边界（只改本类别的夹具，语义不变）。
            ContentLoadResult trimmed = LoadWithTable("skills.json", skills =>
            {
                while (skills.Count > 4) skills.RemoveAt(skills.Count - 1);
            });
            Assert.IsTrue(trimmed.Ok, RunFixtures.Describe(trimmed));

            float power = Expected(2) * 2f;
            List<RoomPlan> doors = PlanAt(3UL, 1, power, null, trimmed.Database);
            Assert.AreEqual(RewardCategory.Skill, doors[2].Reward);
            Assert.AreEqual(RoomFunction.Hard, doors[2].Function);
            Assert.AreNotEqual(HardRewardBonus.None, doors[2].Bonus);

            List<RoomPlan> pending = PlanAt(3UL, 1, power, c =>
            {
                c.PendingReward = RewardCategory.Skill;
                c.PendingPicks = 1;
            }, trimmed.Database);
            Assert.AreEqual(RewardCategory.Skill, pending[2].Reward);
            Assert.AreEqual(RoomFunction.Hard, pending[2].Function);
            Assert.AreEqual(HardRewardBonus.ExtraPick, pending[2].Bonus);
            Assert.AreEqual(Count(doors, RoomFunction.Elite), Count(pending, RoomFunction.Elite));
        }

        [Test]
        public void 场景_门上标明回报()
        {
            Localizer localizer = RunFixtures.NewLocalizer();
            var forms = new Dictionary<HardRewardBonus, int>();
            for (ulong seed = 1; seed <= 300; seed++)
            {
                int step = 1 + (int)(seed % 5UL);
                List<RoomPlan> doors = PlanAt(seed, step, Expected(step + 1) * 1.6f, null);
                foreach (RoomPlan door in doors)
                {
                    if (door.Function != RoomFunction.Hard)
                    {
                        Assert.AreEqual(HardRewardBonus.None, door.Bonus, "只有高难门有额外回报");
                        continue;
                    }

                    // 玩家查看一扇高难门:门上标明奖励类别以及"稀有度提升"或"多选一件"的额外回报。
                    Assert.IsTrue(RewardCategories.IsChoice(door.Reward), door.ToString());
                    Assert.That(door.Bonus, Is.EqualTo(HardRewardBonus.RarityUp).Or.EqualTo(HardRewardBonus.ExtraPick));
                    Assert.IsTrue(localizer.HasKey(RewardCategories.NameKey(door.Reward)));
                    Assert.IsTrue(localizer.HasKey(HardRewardBonuses.NameKey(door.Bonus)));
                    Assert.IsTrue(localizer.HasKey(HardRewardBonuses.DescKey(door.Bonus)));
                    int count;
                    forms.TryGetValue(door.Bonus, out count);
                    forms[door.Bonus] = count + 1;
                }
            }

            Assert.That(forms[HardRewardBonus.RarityUp], Is.GreaterThan(40));
            Assert.That(forms[HardRewardBonus.ExtraPick], Is.GreaterThan(40));
        }

        [Test]
        public void 高难房间清房后的奖励就是门上标明的那种回报()
        {
            int extraPick = 0;
            int rarityUp = 0;
            for (ulong seed = 1; seed <= 300 && (extraPick < 5 || rarityUp < 5); seed++)
            {
                RunSim sim = RunSim.Start(seed);
                sim.Run.EnterDoor(0);
                BoostTo(sim.Harness, Expected(2) * 1.6f);
                sim.Run.CompleteRoom();
                int index = -1;
                for (int i = 0; i < sim.Run.Doors.Count; i++)
                {
                    if (sim.Run.Doors[i].Function == RoomFunction.Hard)
                    {
                        index = i;
                    }
                }

                if (index < 0)
                {
                    continue;
                }

                RoomPlan door = sim.Run.Doors[index];
                sim.Run.EnterDoor(index);
                sim.Run.CompleteRoom();
                RewardOffer reward = sim.Run.Reward;
                Assert.AreEqual(door.Reward, reward.Category);
                Assert.AreEqual(door.Bonus, reward.Bonus);
                Assert.AreEqual(RewardRoomTier.Hard, reward.RoomTier);
                if (door.Bonus == HardRewardBonus.ExtraPick)
                {
                    extraPick++;
                    Assert.AreEqual(Math.Min(2, reward.Candidates.Count), reward.PicksAllowed);
                    Assert.That(reward.Candidates.Count, Is.GreaterThanOrEqualTo(2), "只剩一个候选时不会给多选一件");
                }
                else
                {
                    rarityUp++;
                    Assert.AreEqual(1, reward.PicksAllowed);
                }
            }

            Assert.That(extraPick, Is.GreaterThanOrEqualTo(5));
            Assert.That(rarityUp, Is.GreaterThanOrEqualTo(5));
        }

        // ---------- 生成的纯粹性、数据驱动、校验 ----------

        [Test]
        public void 生成门不改变构筑_也不消耗战斗随机流()
        {
            RunSim sim = RunSim.Start(77UL);
            sim.Step(DoorPolicy.First);
            sim.Claim(RewardPolicy.Best);
            float power = sim.Run.PowerScore;
            RngState combat = sim.Run.Random.Combat.State;
            var context = new DoorContext { Current = sim.Run.CurrentRoom, PlayerPower = power, ViewModeStreak = sim.Run.ViewModeStreak };

            string first = Describe(RunPlanner.PlanDoors(Db(), sim.Run.Random, sim.Build, context));
            string second = Describe(RunPlanner.PlanDoors(Db(), sim.Run.Random, sim.Build, context));

            Assert.AreEqual(first, second, "同样的局面总是生成同样的门");
            Assert.AreEqual(power, sim.Run.PowerScore, 0f);
            Assert.AreEqual(combat, sim.Run.Random.Combat.State);
        }

        [Test]
        public void 门的规则来自数据表_改表后门随之变化()
        {
            // 固定三扇门、每扇非高难的门都尽量是精英门:仍然留一扇普通的战斗门。
            ContentLoadResult three = RunFixtures.LoadWithRun(root =>
            {
                root["doors"]["minDoors"] = 3;
                root["doors"]["maxDoors"] = 3;
                root["doors"]["eliteDoorChance"] = 1.0;
                root["doors"]["maxEliteDoors"] = 3;
            });
            Assert.IsTrue(three.Ok, RunFixtures.Describe(three));
            for (ulong seed = 1; seed <= 30; seed++)
            {
                Play(three.Database, seed, DoorPolicy.Random, RewardPolicy.Skip, sim =>
                {
                    if (AtChoicePoint(sim.Run))
                    {
                        Assert.AreEqual(3, sim.Run.Doors.Count);
                        Assert.AreEqual(2, Count(sim.Run.Doors, RoomFunction.Elite), Describe(sim.Run.Doors));
                        Assert.AreEqual(1, Count(sim.Run.Doors, RoomFunction.Combat));
                    }
                });
            }

            // 没有额外的门、没有随机的精英门:每次两扇,精英门只在最后一个选择点保底出现;
            // 同一档位不允许连续出现。
            ContentLoadResult two = RunFixtures.LoadWithRun(root =>
            {
                root["doors"]["extraDoorChance"] = 0.0;
                root["doors"]["eliteDoorChance"] = 0.0;
                root["doors"]["maxViewModeStreak"] = 1;
            });
            Assert.IsTrue(two.Ok, RunFixtures.Describe(two));
            for (ulong seed = 1; seed <= 30; seed++)
            {
                RunSim sim = Play(two.Database, seed, DoorPolicy.SameViewMode, RewardPolicy.Skip, s =>
                {
                    if (!AtChoicePoint(s.Run))
                    {
                        return;
                    }

                    Assert.AreEqual(2, s.Run.Doors.Count);
                    bool last = s.Run.CurrentRoom.Step + 1 == 6;
                    Assert.AreEqual(last ? 1 : 0, Count(s.Run.Doors, RoomFunction.Elite), Describe(s.Run.Doors));
                    // 首层只有田园 S/T 两个类别,而休整与 Boss 都在越肩档;当前房越肩时异档只剩 2D 俯视,
                    // 强制同档的休整/Boss 会被 StreakIfChosen 预扣,所以只在存在可用异档时断言不重复当前档。
                    if (countDistinctModes(CategoriesOf(two.Database.Run.FindLayer(1))) > 2)
                    {
                        foreach (RoomPlan door in s.Run.Doors)
                        {
                            Assert.AreNotEqual(s.Run.CurrentRoom.ViewMode, door.ViewMode);
                        }
                    }
                });

                if (countDistinctModes(CategoriesOf(two.Database.Run.FindLayer(1))) > 2)
                {
                    for (int i = 2; i <= 6; i++)
                    {
                        Assert.AreNotEqual(sim.Run.History[i - 1].ViewMode, sim.Run.History[i].ViewMode);
                    }
                }
            }

            // 权重为 0 的奖励类别不出现在门上。
            ContentLoadResult noHeal = RunFixtures.LoadWithRun(root =>
            {
                root["rewards"]["categoryWeights"]["heal"] = 0.0;
                root["rewards"]["categoryWeights"]["weapon"] = 0.0;
            });
            Assert.IsTrue(noHeal.Ok, RunFixtures.Describe(noHeal));
            for (ulong seed = 1; seed <= 30; seed++)
            {
                Play(noHeal.Database, seed, DoorPolicy.Random, RewardPolicy.Random, sim =>
                {
                    foreach (RoomPlan door in sim.Run.Doors)
                    {
                        Assert.AreNotEqual(RewardCategory.Heal, door.Reward);
                        Assert.AreNotEqual(RewardCategory.Weapon, door.Reward);
                    }
                });
            }
        }

        [Test]
        public void 预期战力曲线与一个房间一件奖励的正常推进相符()
        {
            // 随机领奖和总是挑稀有度最高的候选,这两种玩家在每一次生成门时的平均战力,
            // 应当把预期战力夹在中间:预期战力代表"正常推进的玩家"。
            const int runs = 400;
            int points = CombatRooms() + 2;
            var casual = new double[points];
            var greedy = new double[points];
            for (ulong seed = 1; seed <= runs; seed++)
            {
                RunSim a = Play(Db(), seed, DoorPolicy.Random, RewardPolicy.Random, null);
                RunSim b = Play(Db(), seed, DoorPolicy.Random, RewardPolicy.Best, null);
                for (int i = 0; i < points; i++)
                {
                    casual[i] += a.PowerAtDoors[i] / runs;
                    greedy[i] += b.PowerAtDoors[i] / runs;
                }
            }

            // 调数值时用得上的实测表:每个位置上,随机领奖和总是挑最好的两种玩家的平均战力,以及当前的预期战力。
            // 用 `dotnet test tools/core-dotnet --filter "Name~预期战力曲线" --logger "console;verbosity=detailed"` 查看。
            for (int i = 0; i < points; i++)
            {
                string where = i + 1 <= CombatRooms() ? "第 " + (i + 1) + " 个房间" : i + 1 == CombatRooms() + 1 ? "休整" : "Boss";
                float expectedHere = i + 1 <= CombatRooms() ? Expected(i + 1) : i + 1 == CombatRooms() + 1 ? 0f : Db().Difficulty.FindLayer(1).Boss.ExpectedPower;
                Console.WriteLine(where + ":随机领奖 " + casual[i].ToString("0.0") + ",挑最好的 " + greedy[i].ToString("0.0") + ",预期战力 " + expectedHere.ToString("0.0"));
            }

            // 通向第 1 个房间的门在起始房间生成:战力就是开局的携带。
            Assert.AreEqual(Expected(1), casual[0], 1e-3);
            Assert.AreEqual(Expected(1), greedy[0], 1e-3);

            // 通向第 2 个房间的门在第 1 个房间清房时生成,那时第 1 个房间的奖励还没领:
            // 战力仍是开局的携带,预期战力只比它略高(曲线必须逐个房间增长)。
            Assert.AreEqual(Expected(1), casual[1], 1e-3);
            Assert.That(Expected(2), Is.GreaterThan(Expected(1)).And.LessThanOrEqualTo(Expected(1) * 1.05f));

            for (int room = 3; room <= CombatRooms(); room++)
            {
                Assert.That(Expected(room), Is.InRange(casual[room - 1] * 0.97, greedy[room - 1] * 1.03),
                    "第 " + room + " 个房间:随机领奖 " + casual[room - 1].ToString("0.0") + ",挑最好的 " + greedy[room - 1].ToString("0.0"));
            }

            // Boss 的门在休整房间生成:六件奖励都已经领了。
            float boss = Db().Difficulty.FindLayer(1).Boss.ExpectedPower;
            Assert.That(boss, Is.InRange(casual[points - 1] * 0.97, greedy[points - 1] * 1.03),
                "Boss:随机领奖 " + casual[points - 1].ToString("0.0") + ",挑最好的 " + greedy[points - 1].ToString("0.0"));
        }

        [Test]
        public void 不合法的调用报出明确的错误()
        {
            RunSim sim = RunSim.Start(1UL);
            RunState run = sim.Run;
            Assert.Throws<ArgumentOutOfRangeException>(() => run.EnterDoor(1));
            Assert.Throws<ArgumentOutOfRangeException>(() => run.EnterDoor(-1));
            Assert.Throws<InvalidOperationException>(() => run.CompleteRoom(), "起始房间没有敌人,不需要清房");

            run.EnterDoor(0);
            Assert.Throws<InvalidOperationException>(() => run.EnterDoor(0), "房间还没清空");

            var context = new DoorContext { Current = run.CurrentRoom, PlayerPower = 100f };
            Assert.Throws<ArgumentNullException>(() => RunPlanner.PlanDoors(null, run.Random, sim.Build, context));
            Assert.Throws<ArgumentNullException>(() => RunPlanner.PlanDoors(Db(), null, sim.Build, context));
            Assert.Throws<ArgumentNullException>(() => RunPlanner.PlanDoors(Db(), run.Random, null, context));
            Assert.Throws<ArgumentNullException>(() => RunPlanner.PlanDoors(Db(), run.Random, sim.Build, null));
            Assert.Throws<ArgumentException>(() => RunPlanner.PlanDoors(Db(), run.Random, sim.Build, new DoorContext { PlayerPower = 100f }));
            Assert.Throws<ArgumentOutOfRangeException>(() => RunPlanner.PlanDoors(Db(), run.Random, sim.Build, new DoorContext { Current = run.CurrentRoom, PlayerPower = -1f }));
            Assert.Throws<ArgumentOutOfRangeException>(() => RunPlanner.PlanStart(Db(), run.Random, 6, 0, 100f));

            BuildHarness other = BuildFixturesBuild();
            Assert.Throws<ArgumentException>(() => RunState.Start(Db(), 1UL, other.Build), "构筑必须建立在同一份内容数据上");
            Assert.Throws<ArgumentNullException>(() => RunState.Start(null, 1UL, sim.Build));
            Assert.Throws<ArgumentNullException>(() => RunState.Start(Db(), 1UL, null));
        }

        private static BuildHarness BuildFixturesBuild()
        {
            return new BuildHarness(1UL);
        }

        [TestCase("doors", "minDoors", 1.0, "doors.minDoors")]
        [TestCase("doors", "maxDoors", 1.0, "doors.maxDoors")]
        [TestCase("doors", "extraDoorChance", 1.5, "doors.extraDoorChance")]
        [TestCase("doors", "eliteDoorChance", -0.1, "doors.eliteDoorChance")]
        [TestCase("doors", "maxViewModeStreak", 0.0, "doors.maxViewModeStreak")]
        [TestCase("doors", "maxEliteDoors", 0.0, "doors.maxEliteDoors")]
        public void 取值不合规的门规则被校验拒绝(string section, string field, double value, string expectedField)
        {
            ContentLoadResult result = RunFixtures.LoadWithRun(root => root[section][field] = value);

            Assert.IsFalse(result.Ok);
            StringAssert.Contains(expectedField, RunFixtures.Describe(result));
        }

        [Test]
        public void 取值不合规的层编排和奖励权重被校验拒绝()
        {
            ContentLoadResult tooFew = RunFixtures.LoadWithRun(root => root["layers"][0]["combatRooms"] = 1);
            StringAssert.Contains("layers[0].combatRooms", RunFixtures.Describe(tooFew));

            // 战斗类房间比难度表里的房间位置多。
            ContentLoadResult tooMany = RunFixtures.LoadWithRun(root => root["layers"][0]["combatRooms"] = 7);
            Assert.IsFalse(tooMany.Ok);
            StringAssert.Contains("layers[0].combatRooms", RunFixtures.Describe(tooMany));
            StringAssert.Contains("difficulty.json", RunFixtures.Describe(tooMany));

            ContentLoadResult wrongNumber = RunFixtures.LoadWithRun(root => root["layers"][0]["layer"] = 2);
            StringAssert.Contains("layers[0].layer", RunFixtures.Describe(wrongNumber));

            ContentLoadResult sixLayers = RunFixtures.LoadWithRun(root =>
            {
                var extra = (JObject)root["layers"][4].DeepClone();
                extra["layer"] = 6;
                extra["bossReward"] = null;
                ((JArray)root["layers"]).Add(extra);
            });
            Assert.IsFalse(sixLayers.Ok);
            StringAssert.Contains("最多 5 层", RunFixtures.Describe(sixLayers));

            ContentLoadResult outOfRange = RunFixtures.LoadWithRun(root => root["layers"][0]["combatRooms"] = 8);
            Assert.IsFalse(outOfRange.Ok);
            StringAssert.Contains("layers[0].combatRooms", RunFixtures.Describe(outOfRange));

            ContentLoadResult noLayers = RunFixtures.LoadWithRun(root => root["layers"] = new JArray());
            StringAssert.Contains("layers", RunFixtures.Describe(noLayers));
            Assert.IsFalse(noLayers.Ok);

            string duplicateField = null;
            ContentLoadResult duplicate = RunFixtures.LoadWithRun(root =>
            {
                var categories = (JArray)root["layers"][0]["roomCategories"];
                duplicateField = "layers[0].roomCategories[" + categories.Count + "]";
                categories.Add(categories[0].DeepClone());
            });
            StringAssert.Contains(duplicateField, RunFixtures.Describe(duplicate));

            ContentLoadResult unknownWorld = RunFixtures.LoadWithRun(root => root["layers"][0]["roomCategories"][1]["world"] = "world.nowhere");
            Assert.IsFalse(unknownWorld.Ok);
            StringAssert.Contains("DanglingReference", RunFixtures.Describe(unknownWorld));
            StringAssert.Contains("world.nowhere", RunFixtures.Describe(unknownWorld));

            ContentLoadResult oneCategory = RunFixtures.LoadWithRun(root =>
            {
                foreach (string name in new[] { "weapon", "mod", "relic", "boon", "skill" })
                {
                    root["rewards"]["categoryWeights"][name] = 0.0;
                }
            });
            Assert.IsFalse(oneCategory.Ok);
            StringAssert.Contains("rewards.categoryWeights", RunFixtures.Describe(oneCategory));

            ContentLoadResult negative = RunFixtures.LoadWithRun(root => root["rewards"]["categoryWeights"]["boon"] = -1.0);
            StringAssert.Contains("rewards.categoryWeights.boon", RunFixtures.Describe(negative));
        }

        [Test]
        public void 场景_不允许的组合不会出现_世界的可用档位清单不包含的档位被校验拒绝()
        {
            // 田园世界的可用档位清单里去掉第一人称:第一人称的模板和房间类别都不再合法。
            ContentLoadResult result = LoadWithTable("worlds.json", worlds =>
            {
                var modes = (JArray)worlds[0]["viewModes"];
                for (int i = modes.Count - 1; i >= 0; i--)
                {
                    if ((string)modes[i] == "firstPerson")
                    {
                        modes.RemoveAt(i);
                    }
                }
            });

            Assert.IsFalse(result.Ok);
            string issues = RunFixtures.Describe(result);
            StringAssert.Contains("room.pastoral.first.a", issues);
            StringAssert.Contains("room.pastoral.first.b", issues);
            StringAssert.Contains("layers[2].roomCategories[2].viewMode", issues);

            // 把第一人称的模板和房间类别也去掉之后数据合法,一局里不会生成该世界的第一人称房间。
            InMemoryContentSource source = EncounterTestData.FullSource();
            JArray worldsJson = JArray.Parse(source.ReadText("worlds.json"));
            foreach (JToken world in worldsJson)
            {
                var modes = (JArray)world["viewModes"];
                for (int i = modes.Count - 1; i >= 0; i--)
                {
                    if ((string)modes[i] == "firstPerson")
                    {
                        modes.RemoveAt(i);
                    }
                }
            }
            Assert.AreEqual("overShoulder", (string)worldsJson[0]["viewModes"][0]);
            JArray templates = JArray.Parse(source.ReadText("room_templates.json"));
            for (int i = templates.Count - 1; i >= 0; i--)
            {
                if ((string)templates[i]["viewMode"] == "firstPerson")
                {
                    templates.RemoveAt(i);
                }
            }

            JObject runJson = JObject.Parse(source.ReadText(RunConfig.FileName));
            // 五层路线里只有第 3 层才新增第一人称类别;去掉全部第一人称模板后最少退回首层单层编排来验证无该档生成。
            var firstLayer = (JObject)((JArray)runJson["layers"])[0];
            firstLayer.Remove("bossReward");
            runJson["layers"] = new JArray { firstLayer };
            ContentLoadResult without = ContentLoader.Load(source.Set("worlds.json", worldsJson.ToString())
                .Set("room_templates.json", templates.ToString()).Set(RunConfig.FileName, runJson.ToString()));
            Assert.IsTrue(without.Ok, RunFixtures.Describe(without));
            for (ulong seed = 1; seed <= 40; seed++)
            {
                RunSim sim = Play(without.Database, seed, DoorPolicy.Random, RewardPolicy.Random, s =>
                {
                    foreach (RoomPlan door in s.Run.Doors)
                    {
                        Assert.AreNotEqual(ViewMode.FirstPerson, door.ViewMode);
                    }
                });
                AssertNoLongStreak(sim.Run, 3);
            }
        }

        [Test]
        public void 缺少模板_缺少敌人或引用了不存在的世界时启动校验报错()
        {
            ContentLoadResult noRest = LoadWithTable("room_templates.json", templates =>
            {
                for (int i = templates.Count - 1; i >= 0; i--)
                {
                    bool hasRest = false;
                    foreach (JToken function in (JArray)templates[i]["functions"])
                    {
                        hasRest |= (string)function == "rest";
                    }
                    if (hasRest)
                    {
                        templates.RemoveAt(i);
                    }
                }
            });
            Assert.IsFalse(noRest.Ok);
            StringAssert.Contains("Rest", RunFixtures.Describe(noRest));
            StringAssert.Contains("layers[0].roomCategories", RunFixtures.Describe(noRest));

            ContentLoadResult noTemplates = LoadWithTable("room_templates.json", templates =>
            {
                for (int i = templates.Count - 1; i >= 0; i--)
                {
                    if ((string)templates[i]["viewMode"] == "topDown2D")
                    {
                        templates.RemoveAt(i);
                    }
                }
            });
            Assert.IsFalse(noTemplates.Ok);
            StringAssert.Contains("layers[0].roomCategories[1]", RunFixtures.Describe(noTemplates));

            ContentLoadResult emptyFunctions = LoadWithTable("room_templates.json", templates => templates[0]["functions"] = new JArray());
            StringAssert.Contains("functions", RunFixtures.Describe(emptyFunctions));
            Assert.IsFalse(emptyFunctions.Ok);

            ContentLoadResult templateWorld = LoadWithTable("room_templates.json", templates => templates[0]["world"] = "world.nowhere");
            StringAssert.Contains("DanglingReference", RunFixtures.Describe(templateWorld));

            // 敌人的 worlds 指向不存在的世界。
            ContentLoadResult enemyWorld = EncounterTestData.LoadWithDef("enemies.json", "enemy.fluff", def => def["worlds"] = new JArray("world.nowhere"));
            Assert.IsFalse(enemyWorld.Ok);
            StringAssert.Contains("enemy.fluff", RunFixtures.Describe(enemyWorld));
            StringAssert.Contains("world.nowhere", RunFixtures.Describe(enemyWorld));

            // 一个房间类别里没有任何敌人可以出现。
            ContentLoadResult noEnemies = LoadWithTable("enemies.json", enemies =>
            {
                foreach (JToken enemy in enemies)
                {
                    var modes = (JArray)enemy["viewModes"];
                    for (int i = modes.Count - 1; i >= 0; i--)
                    {
                        if ((string)modes[i] == "topDown2D")
                        {
                            modes.RemoveAt(i);
                        }
                    }
                }
            });
            Assert.IsFalse(noEnemies.Ok);
            StringAssert.Contains("没有可以出现的敌人", RunFixtures.Describe(noEnemies));

            // Boss 模板所在的类别没有 Boss。
            ContentLoadResult noBoss = LoadWithTable("enemies.json", enemies =>
            {
                for (int i = enemies.Count - 1; i >= 0; i--)
                {
                    if ((string)enemies[i]["id"] == "enemy.boss.scarecrow")
                    {
                        enemies.RemoveAt(i);
                    }
                }
            });
            Assert.IsFalse(noBoss.Ok);
            StringAssert.Contains("Boss", RunFixtures.Describe(noBoss));

            ContentLoadResult noWorldModes = LoadWithTable("worlds.json", worlds => worlds[0]["viewModes"] = new JArray());
            StringAssert.Contains("viewModes", RunFixtures.Describe(noWorldModes));
        }

        private static ContentLoadResult LoadWithTable(string fileName, Action<JArray> edit)
        {
            InMemoryContentSource source = EncounterTestData.FullSource();
            JArray array = JArray.Parse(source.ReadText(fileName));
            edit(array);
            return ContentLoader.Load(source.Set(fileName, array.ToString()));
        }
    }
}
