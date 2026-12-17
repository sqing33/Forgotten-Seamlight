using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Randomness;
using Shards.Core.Run;

namespace Shards.Core.Tests.Run
{
    /// <summary>WP-02 五层路线、难度预算、固定难度与随机流定向验证。</summary>
    public class FullJourneyTests
    {
        private static ContentDatabase Db() => TestData.RealContent().Database;

        private static RunState Start(ulong seed, bool fixedDifficulty = false)
        {
            ContentDatabase db = Db();
            return RunState.StartJourney(db, seed, RunFixtures.EmptyBuild(db).Build, fixedDifficulty);
        }

        private static void ClaimOffer(RunState run, bool skip = false)
        {
            if (run.IsEnded || run.Reward == null) return;
            RewardOffer offer = run.Reward;
            if (skip)
            {
                offer.Skip();
                return;
            }

            if (!offer.IsChoice)
            {
                offer.ClaimHeal();
                return;
            }

            int guard = 0;
            while (offer.PicksRemaining > 0 && guard++ < 10)
            {
                int index = -1;
                for (int i = 0; i < offer.Candidates.Count; i++)
                {
                    if (!offer.Candidates[i].IsTaken)
                    {
                        index = i;
                        break;
                    }
                }

                if (index < 0) break;
                AcquireResult result = offer.Take(index);
                if (result.Status == AcquireStatus.NeedsDecision)
                {
                    PendingAcquisition pending = offer.Pending;
                    if (pending == null) break;
                    if (pending.EmptySlots.Count > 0)
                    {
                        ModSlotRef slot = pending.EmptySlots[0];
                        result = offer.ResolvePlaceInSlot(slot.Weapon, slot.Slot);
                    }
                    else
                    {
                        result = offer.ResolveReplace(pending.Candidates[0]);
                    }
                }

                if (!result.Succeeded)
                {
                    offer.CancelPending();
                    break;
                }
            }
        }

        private static int FirstDoor(RunState run, int choice)
        {
            int normal = 0;
            for (int i = 0; i < run.Doors.Count; i++)
            {
                if (run.Doors[i].Function == RoomFunction.Combat)
                {
                    normal = i;
                    break;
                }
            }

            if (run.Doors.Count <= 1) return 0;
            switch (choice % 4)
            {
                case 0: return normal;
                case 1: return run.Doors.Count - 1;
                case 2:
                    for (int i = 0; i < run.Doors.Count; i++)
                        if (run.Doors[i].Function == RoomFunction.Hard || run.Doors[i].Function == RoomFunction.Elite) return i;
                    return normal;
                default:
                    for (int i = 0; i < run.Doors.Count; i++)
                        if (run.Doors[i].Reward == RewardCategory.Heal) return i;
                    return normal;
            }
        }

        [Test]
        public void 五层路线配置满足结构约束与逐层增量()
        {
            ContentDatabase db = Db();
            RunConfig config = db.Run;
            Assert.AreEqual(5, config.Layers.Count, "完整旅程共五层");
            Assert.AreEqual(5, db.Difficulty.Layers.Count, "难度预算按五层配置");

            int total = 0;
            var previous = new HashSet<RoomCategory>();
            for (int i = 0; i < config.Layers.Count; i++)
            {
                LayerPlanDef layer = config.Layers[i];
                Assert.AreEqual(i + 1, layer.Layer);
                Assert.That(layer.CombatRooms, Is.InRange(5, 7), "第 " + layer.Layer + " 层每层 5–7 常规位");
                total += layer.CombatRooms;
                var current = new HashSet<RoomCategory>(layer.RoomCategories.Select(c => c.ToCategory()));
                Assert.That(current, Is.SupersetOf(previous), "第 " + layer.Layer + " 层类别池应累加");
                if (i > 0) Assert.That(current.Count, Is.GreaterThan(previous.Count), "第 " + layer.Layer + " 层应新增世界或档位");
                previous = current;

                if (i < config.Layers.Count - 1)
                {
                    Assert.IsNotNull(layer.BossReward, "前四层首领发奖");
                    Assert.AreNotEqual(RewardCategory.None, layer.BossReward.Category);
                    Assert.AreNotEqual(HardRewardBonus.None, layer.BossReward.Bonus, "首领奖励必须高于普通清房");
                }
                else
                {
                    Assert.IsTrue(layer.BossReward == null || layer.BossReward.Category == RewardCategory.None, "末层是终局不放首领奖励");
                }

                Assert.IsNotNull(layer.BossCandidates, "每层至少一个首领候选");
                Assert.That(layer.BossCandidates.Count, Is.GreaterThanOrEqualTo(1));
                foreach (BossCandidateDef candidate in layer.BossCandidates)
                {
                    Assert.IsTrue(db.Worlds.Get(candidate.World).Allows(candidate.ViewMode), candidate.World + " " + candidate.ViewMode);
                    Assert.IsTrue(db.Enemies.Get(candidate.Enemy).IsBoss, candidate.Enemy);
                    Assert.IsTrue(db.Enemies.Get(candidate.Enemy).AppearsIn(candidate.World, candidate.ViewMode), candidate.Enemy);
                }

                LayerDifficultyDef table = db.Difficulty.FindLayer(layer.Layer);
                Assert.IsNotNull(table, "难度表包含第 " + layer.Layer + " 层");
                Assert.That(table.Rooms.Count, Is.GreaterThanOrEqualTo(layer.CombatRooms));
                Assert.That(table.Boss.ExpectedPower, Is.GreaterThan(table.Rooms[table.Rooms.Count - 1].ExpectedPower));
            }

            Assert.That(total, Is.InRange(25, 35), "五层共 25–35 个常规位");
            for (int i = 0; i < 4; i++)
            {
                Assert.That(config.Layers[i].RoomCategories.Any(c => c.World == "world.ukiyo"), Is.False,
                    "浮世绘只能出现在第 5 层,不得出现在第 " + (i + 1) + " 层");
            }

            Assert.That(config.Layers[4].RoomCategories.Any(c => c.World == "world.pixel" && c.ViewMode == ViewMode.TopDown2D), Is.True,
                "第 5 层要有不依赖浮世绘的兜底类别 pixel T");
            Assert.IsNotNull(config.WorldEligibility, "run.json 要配置数据驱动的世界资格表");
            Assert.That(config.WorldEligibility.Any(e => e.World == "world.ukiyo" && !string.IsNullOrEmpty(e.UnlockKey)), Is.True,
                "浮世绘资格表条目应带解锁键,WP-03 后才能接解锁来源");
        }

        [Test]
        public void 五层路线只抽取首发世界_十四个储备世界不进入路线池()
        {
            var reserve = new HashSet<string>
            {
                "world.cyberpunk", "world.comic", "world.clay", "world.dunhuang", "world.woodcut",
                "world.watercolor", "world.sketch", "world.impasto", "world.embroidery", "world.shadowplay",
                "world.porcelain", "world.chalkboard", "world.origami", "world.blueprint",
            };
            ContentDatabase db = Db();
            foreach (LayerPlanDef layer in db.Run.Layers)
            {
                foreach (RoomCategoryDef category in layer.RoomCategories)
                {
                    Assert.That(reserve.Contains(category.World), Is.False,
                        "储备世界 " + category.World + " 不得进入首发五层路线池(第 " + layer.Layer + " 层)");
                }
            }

            int checkedLayers = 0;
            for (int i = 0; i < db.Run.Layers.Count; i++)
            {
                foreach (RoomCategoryDef category in db.Run.Layers[i].RoomCategories)
                {
                    Assert.That(db.Worlds.Contains(category.World), Is.True, category.World);
                    Assert.That(reserve.Contains(category.World), Is.False, category.World);
                }

                checkedLayers++;
            }

            Assert.AreEqual(5, checkedLayers);
        }

        [Test]
        public void 世界资格锁定浮世绘后_全部节点不出现在门牌与抽取_第5层仍由兜底类别通关()
        {
            ContentDatabase db = Db();
            var locked = new[] { "world.ukiyo" };
            int pixelLayer5Seen = 0;
            for (ulong seed = 1; seed <= 24; seed++)
            {
                RunState run = RunState.StartJourney(db, seed, RunFixtures.EmptyBuild(db).Build, false, locked);
                Assert.That(run.IsWorldEligible("world.ukiyo"), Is.False);
                Assert.That(run.IsWorldEligible("world.pastoral"), Is.True);
                int guard = 0;
                while (!run.IsEnded && guard++ < 80)
                {
                    Assert.AreNotEqual("world.ukiyo", run.CurrentRoom.WorldId, "被锁世界不得进入房间计划或编组抽取");
                    foreach (RoomPlan door in run.Doors)
                    {
                        Assert.AreNotEqual("world.ukiyo", door.WorldId, "被锁世界不得出现在门牌");
                    }

                    if (run.CurrentRoom.Layer == 5 && run.CurrentRoom.WorldId == "world.pixel") pixelLayer5Seen++;
                    if (run.CurrentRoom.HasEnemies)
                    {
                        ClaimOffer(run);
                        run.CompleteRoom();
                    }
                    else if (run.CurrentRoom.Function == RoomFunction.Rest && run.CanUseRestPoint)
                    {
                        run.UseRestPoint();
                    }

                    if (run.IsEnded) break;
                    if (run.Doors.Count > 0)
                    {
                        ClaimOffer(run);
                        run.EnterDoor(FirstDoor(run, (int)seed + run.CurrentRoom.Layer));
                    }
                }

                Assert.AreEqual(RunOutcome.Victory, run.Outcome, "锁定浮世绘时第 5 层仍应可通关");
                Assert.AreEqual(5, run.CurrentRoom.Layer);
                Assert.IsFalse(run.History.Any(h => h.WorldId == "world.ukiyo"), "整局历史不得含被锁世界");
                Assert.IsFalse(run.DoorHistory.SelectMany(d => d).Any(d => d.WorldId == "world.ukiyo"), "全部门历史不得含被锁世界");
            }

            Assert.Greater(pixelLayer5Seen, 0, "第 5 层应由不依赖浮世绘的 pixel T 兜底类别实际出现");
        }

        [Test]
        public void 多个种子与选门策略都能从第一层打到第五层通关且每层有独立休整与精英机会()
        {
            ContentDatabase db = Db();
            int bossRewardsSeen = 0;
            for (ulong seed = 1; seed <= 24; seed++)
            {
                RunState run = Start(seed);
                int guard = 0;
                int layer = 1;
                int layerCombatRooms = db.Run.FindLayer(1).CombatRooms;
                int combatInLayer = 0;
                bool restUsed = false;
                var layerPool = new HashSet<RoomCategory>(db.Run.FindLayer(1).RoomCategories.Select(c => c.ToCategory()));
                while (!run.IsEnded && guard++ < 80)
                {
                    RoomPlan room = run.CurrentRoom;
                    Assert.AreEqual(layer, room.Layer, "应按层推进");
                    Assert.IsTrue(layerPool.Contains(room.Category), "房间类别必须在当层允许池内: " + room.Category);
                    if (room.Function == RoomFunction.Start)
                    {
                        Assert.AreEqual(0, room.Step);
                        Assert.AreEqual(1, run.Doors.Count, "起始房之后只有一扇普通战斗门");
                        Assert.AreEqual(RoomFunction.Combat, run.Doors[0].Function);
                        Assert.AreNotEqual(RoomFunction.Hard, run.Doors[0].Function);
                    }
                    else if (room.IsCombatType)
                    {
                        combatInLayer++;
                        Assert.AreEqual(combatInLayer, room.Step, "常规位连续编号");
                    }
                    else if (room.Function == RoomFunction.Rest)
                    {
                        Assert.IsTrue(run.EliteDoorOffered, "第 " + layer + " 层到休整前必须出现过精英机会");
                        Assert.AreEqual(layerCombatRooms, combatInLayer, "常规位数量与 run.json 配置一致");
                        Assert.IsFalse(restUsed);
                        restUsed = true;
                        if (run.CanUseRestPoint)
                        {
                            float before = run.Build.Player.Health;
                            float max = run.Build.Player.MaxHealth;
                            float healed = run.UseRestPoint();
                            Assert.IsTrue(healed >= 0f);
                            Assert.LessOrEqual(run.Build.Player.Health, max + 1e-3f);
                            Assert.IsFalse(run.CanUseRestPoint, "休整恢复点每层只能用一次");
                        }
                    }
                    else if (room.Function == RoomFunction.Boss)
                    {
                        Assert.AreEqual(layerCombatRooms + 2, room.Step);
                        Assert.AreEqual(1, room.Encounter.EnemyCount);
                        Assert.IsTrue(run.Doors.Count == 0 || run.Doors.Count == 1);
                    }

                    if (room.HasEnemies)
                    {
                        RoomPlan before = room;
                        ClaimOffer(run);
                        run.CompleteRoom();
                        if (room.Function == RoomFunction.Boss)
                        {
                            if (layer < 5)
                            {
                                Assert.IsFalse(run.IsEnded, "前四层 Boss 后继续下一层");
                                Assert.IsNotNull(run.Reward, "前四层 Boss 清房后发奖励");
                                bossRewardsSeen++;
                                Assert.AreNotEqual(HardRewardBonus.None, run.Reward.Bonus);
                                if (run.Reward.Bonus == HardRewardBonus.ExtraPick)
                                    Assert.AreEqual(Math.Min(2, run.Reward.Candidates.Count), run.Reward.PicksAllowed, "多选一件首领奖励可选两件");
                                Assert.AreEqual(1, run.Doors.Count, "Boss 奖励后只有通往下一层起点的门");
                                Assert.AreEqual(RoomFunction.Start, run.Doors[0].Function);
                                Assert.AreEqual(layer + 1, run.Doors[0].Layer);
                                ClaimOffer(run, seed % 2 == 0);
                                run.EnterDoor(0);
                                layer++;
                                layerCombatRooms = db.Run.FindLayer(layer).CombatRooms;
                                combatInLayer = 0;
                                restUsed = false;
                                layerPool = new HashSet<RoomCategory>(db.Run.FindLayer(layer).RoomCategories.Select(c => c.ToCategory()));
                                continue;
                            }

                            Assert.IsTrue(run.IsEnded, "第五层 Boss 结束整局");
                            Assert.AreEqual(RunOutcome.Victory, run.Outcome);
                            Assert.IsEmpty(run.Doors);
                            Assert.IsNull(run.Reward, "末层胜利不产生过层或奖励");
                            break;
                        }
                    }
                    else if (room.Function == RoomFunction.Rest)
                    {
                        Assert.AreEqual(1, run.Doors.Count, "休整之后只有首领门");
                        Assert.AreEqual(RoomFunction.Boss, run.Doors[0].Function);
                        run.EnterDoor(0);
                        continue;
                    }

                    if (run.IsEnded) break;
                    if (run.Doors.Count > 0)
                    {
                        bool atChoice = room.IsCombatType && room.Step < layerCombatRooms;
                        if (atChoice)
                        {
                            Assert.That(run.Doors.Count, Is.InRange(2, 3), "非末位常规位分岔 2–3 门");
                            Assert.IsTrue(run.Doors.Any(d => d.Function == RoomFunction.Combat), "分岔处有普通门保底");
                            var distinctRewards = run.Doors.Select(d => d.Reward).Where(r => r != RewardCategory.None).Distinct().Count();
                            Assert.AreEqual(run.Doors.Count(d => d.Reward != RewardCategory.None), distinctRewards, "同一次门的奖励类别互异");
                        }
                        else if (room.IsCombatType && room.Step == layerCombatRooms)
                        {
                            Assert.AreEqual(1, run.Doors.Count, "末位只去休整");
                            Assert.AreEqual(RoomFunction.Rest, run.Doors[0].Function);
                        }

                        ClaimOffer(run);
                        run.EnterDoor(FirstDoor(run, (int)seed));
                    }
                    else
                    {
                        ClaimOffer(run);
                        run.EnterDoor(0);
                    }
                }

                Assert.IsTrue(run.IsEnded, "种子 " + seed + " 应在有限步内结束");
                Assert.AreEqual(RunOutcome.Victory, run.Outcome, "种子 " + seed);
                Assert.AreEqual(5, run.CurrentRoom.Layer);
                Assert.That(run.History.Count, Is.InRange(5 * 8, 5 * 10), "每层 起始 + 5–7 常规位 + 休整 + 首领");
                Assert.AreEqual(0, run.Doors.Count);
                int streak = 0;
                for (int i = 0; i < run.History.Count; i++)
                {
                    streak = i > 0 && run.History[i].ViewMode == run.History[i - 1].ViewMode ? streak + 1 : 1;
                    Assert.That(streak, Is.LessThanOrEqualTo(3), "种子 " + seed + " 同一视角档位连续超过上限: " + run.History[i] + " | " + string.Join(",", run.History.Select(h => h.Layer + "." + h.Step + ":" + h.ViewMode)));
                }
            }

            Assert.Greater(bossRewardsSeen, 0, "前四层首领奖励路径已覆盖");
        }

        [Test]
        public void 无解或违规路线配置在入口前被校验拒绝并指出缺项()
        {
            ContentLoadResult missingReward = RunFixtures.LoadWithRun(root => ((JObject)root["layers"][1]).Remove("bossReward"));
            Assert.IsFalse(missingReward.Ok);
            StringAssert.Contains("layers[1].bossReward", RunFixtures.Describe(missingReward));

            ContentLoadResult lastReward = RunFixtures.LoadWithRun(root => root["layers"][4]["bossReward"] = root["layers"][0]["bossReward"]);
            Assert.IsFalse(lastReward.Ok);
            StringAssert.Contains("layers[4].bossReward", RunFixtures.Describe(lastReward));

            ContentLoadResult repeatedPool = RunFixtures.LoadWithRun(root =>
            {
                var previous = (JArray)root["layers"][1]["roomCategories"];
                ((JObject)root["layers"][2])["roomCategories"] = previous.DeepClone();
            });
            Assert.IsFalse(repeatedPool.Ok);
            StringAssert.Contains("layers[2].roomCategories", RunFixtures.Describe(repeatedPool));

            ContentLoadResult noGrowth = RunFixtures.LoadWithRun(root =>
            {
                var previous = (JArray)root["layers"][0]["roomCategories"];
                var second = (JObject)root["layers"][1];
                second["roomCategories"] = previous.DeepClone();
            });
            Assert.IsFalse(noGrowth.Ok);
            StringAssert.Contains("layers[1].roomCategories", RunFixtures.Describe(noGrowth));

            ContentLoadResult tooFewRooms = RunFixtures.LoadWithRun(root => root["layers"][2]["combatRooms"] = 4);
            Assert.IsFalse(tooFewRooms.Ok);
            StringAssert.Contains("layers[2].combatRooms", RunFixtures.Describe(tooFewRooms));

            ContentLoadResult wrongBoss = RunFixtures.LoadWithRun(root => root["layers"][0]["bossCandidates"][0]["enemy"] = "enemy.fluff");
            Assert.IsFalse(wrongBoss.Ok);
            StringAssert.Contains("layers[0].bossCandidates[0].enemy", RunFixtures.Describe(wrongBoss));

            ContentLoadResult missingLayer = RunFixtures.LoadWithRun(root => root["layers"][4]["bossCandidates"][0]["world"] = "world.nowhere");
            Assert.IsFalse(missingLayer.Ok);
            StringAssert.Contains("world.nowhere", RunFixtures.Describe(missingLayer));

            ContentLoadResult duplicateEligibility = RunFixtures.LoadWithRun(root =>
            {
                var list = (JArray)root["worldEligibility"];
                list.Add(list[0].DeepClone());
            });
            Assert.IsFalse(duplicateEligibility.Ok);
            StringAssert.Contains("worldEligibility[1].world", RunFixtures.Describe(duplicateEligibility));

            ContentLoadResult emptyUnlockKey = RunFixtures.LoadWithRun(root => root["worldEligibility"][0]["unlockKey"] = "");
            Assert.IsFalse(emptyUnlockKey.Ok);
            StringAssert.Contains("worldEligibility[0].unlockKey", RunFixtures.Describe(emptyUnlockKey));

            ContentLoadResult unknownEligibilityWorld = RunFixtures.LoadWithRun(root => root["worldEligibility"][0]["world"] = "world.nowhere");
            Assert.IsFalse(unknownEligibilityWorld.Ok);
            StringAssert.Contains("world.nowhere", RunFixtures.Describe(unknownEligibilityWorld));
        }

        [Test]
        public void 首层只有已练习类别_后续层按配置逐步新增类别_全池类别可抽到()
        {
            ContentDatabase db = Db();
            var layer1 = new HashSet<RoomCategory>(db.Run.FindLayer(1).RoomCategories.Select(c => c.ToCategory()));
            CollectionAssert.AreEquivalent(new[]
            {
                new RoomCategory("world.pastoral", ViewMode.OverShoulder),
                new RoomCategory("world.pastoral", ViewMode.TopDown2D),
            }, layer1, "第一层只有田园 S/T");

            var seen = new Dictionary<int, HashSet<RoomCategory>>();
            for (int layer = 1; layer <= 5; layer++) seen[layer] = new HashSet<RoomCategory>();
            for (ulong seed = 1; seed <= 60; seed++)
            {
                RunState run = Start(seed);
                int guard = 0;
                while (!run.IsEnded && guard++ < 80)
                {
                    RoomPlan room = run.CurrentRoom;
                    seen[room.Layer].Add(room.Category);
                    if (room.HasEnemies)
                    {
                        ClaimOffer(run);
                        run.CompleteRoom();
                    }
                    else if (room.Function == RoomFunction.Rest)
                    {
                        if (run.CanUseRestPoint) run.UseRestPoint();
                    }
                    if (run.IsEnded) break;
                    if (run.Doors.Count > 0)
                    {
                        ClaimOffer(run);
                        run.EnterDoor(FirstDoor(run, (int)seed + room.Layer));
                    }
                }

                Assert.AreEqual(RunOutcome.Victory, run.Outcome);
            }

            for (int layer = 1; layer <= 5; layer++)
            {
                foreach (RoomCategory category in db.Run.FindLayer(layer).RoomCategories.Select(c => c.ToCategory()))
                {
                    Assert.IsTrue(seen[layer].Contains(category), "第 " + layer + " 层类别池中的 " + category + " 应在多种子下实际出现");
                }

                if (layer < 5)
                {
                    Assert.IsFalse(seen[layer].Any(c => c.WorldId == "world.ukiyo"), "浮世绘在 1–4 层不得出现");
                }
            }

            Assert.IsTrue(seen[5].Any(c => c.WorldId == "world.ukiyo"), "浮世绘只可在第 5 层出现");
            Assert.IsTrue(seen[5].Any(c => c.WorldId == "world.pixel"), "第 5 层兜底 pixel T 应出现");
        }

        [Test]
        public void 固定难度模式_无高难门_实敌倍率锁基准_结算标记模式()
        {
            ContentDatabase db = Db();
            DifficultyConfig difficulty = db.Difficulty;
            int standardHard = 0;
            for (ulong seed = 1; seed <= 30; seed++)
            {
                RunState standard = Start(seed, false);
                RunState fixedRun = Start(seed, true);
                // 在同一点把手头构筑抬到远超预期的战力，观察普通/高难门差异。
                foreach (RunState run in new[] { standard, fixedRun })
                {
                    var boons = db.Boons.Items;
                    for (int i = 0; i < boons.Count; i++)
                        for (int level = 0; level < 3; level++)
                            run.Build.AcquireBoon(boons[i]);
                    Assert.That(run.PowerScore, Is.GreaterThan(db.Difficulty.FindLayer(1).Rooms[0].ExpectedPower * 2f));
                }

                Assert.IsTrue(standard.FixedDifficulty == false);
                Assert.IsTrue(fixedRun.FixedDifficulty == true);

                // 进首门后清房，以高战力生成下一组门。
                standard.EnterDoor(0);
                fixedRun.EnterDoor(0);
                standard.CompleteRoom();
                fixedRun.CompleteRoom();

                Assert.IsFalse(fixedRun.Doors.Any(d => d.Function == RoomFunction.Hard), "固定难度永不生成高难门");
                Assert.IsTrue(fixedRun.Doors.Any(d => d.Function == RoomFunction.Combat), "固定难度仍有普通门保底");
                if (standard.Doors.Any(d => d.Function == RoomFunction.Hard)) standardHard++;
                foreach (RoomPlan door in fixedRun.Doors)
                {
                    if (door.Encounter == null || door.Function == RoomFunction.Boss) continue;
                    Assert.AreEqual(door.Encounter.BaseBudget, door.Encounter.Budget, 1e-4f, "固定难度普通/精英房实敌预算=基准");
                    Assert.That(door.Encounter.HealthMultiplier, Is.LessThanOrEqualTo(difficulty.StatScaling.MaxHealthMultiplier + 1e-4f));
                    Assert.That(door.Encounter.DamageMultiplier, Is.LessThanOrEqualTo(difficulty.StatScaling.MaxDamageMultiplier + 1e-4f));
                }

                foreach (RoomPlan door in standard.Doors)
                {
                    if (door.Encounter == null || door.Function == RoomFunction.Boss) continue;
                    if (door.Function == RoomFunction.Hard) continue;
                    Assert.Greater(door.Encounter.Budget, door.Encounter.BaseBudget, "高战力下标准难度普通门预算跟随战力上调");
                }
            }

            Assert.Greater(standardHard, 0, "标准难度在高战力下应会出现高难门");

            // 固定难度闯到终局：所有房间预算=基准，Boss倍率=1.0，结算标记固定难度与五层总数。
            RunState fixedVictory = Start(12345UL, true);
            int guard = 0;
            while (!fixedVictory.IsEnded && guard++ < 80)
            {
                RoomPlan room = fixedVictory.CurrentRoom;
                if (room.HasEnemies && room.Encounter != null)
                {
                    if (room.Function == RoomFunction.Boss)
                    {
                        Assert.AreEqual(difficulty.StatScaling.HealthMultiplier(1f), room.Encounter.HealthMultiplier, 1e-4f);
                        Assert.AreEqual(difficulty.StatScaling.DamageMultiplier(1f), room.Encounter.DamageMultiplier, 1e-4f);
                    }
                    else
                    {
                        Assert.AreEqual(room.Encounter.BaseBudget, room.Encounter.Budget, 1e-4f);
                    }
                }

                Assert.IsFalse(room.Function == RoomFunction.Hard, "固定难度路线不应出现高难房");
                if (room.HasEnemies) fixedVictory.CompleteRoom();
                else if (room.Function == RoomFunction.Rest && fixedVictory.CanUseRestPoint) fixedVictory.UseRestPoint();
                if (fixedVictory.IsEnded) break;
                if (fixedVictory.Reward != null) fixedVictory.Reward.Skip();
                fixedVictory.EnterDoor(0);
            }

            Assert.AreEqual(RunOutcome.Victory, fixedVictory.Outcome);
            Assert.AreEqual(5, fixedVictory.Result.Layer);
            Assert.AreEqual(5, fixedVictory.Result.TotalLayers);
            Assert.IsTrue(fixedVictory.Result.FixedDifficulty, "结算标记固定难度模式");
        }

        [Test]
        public void 普通门难度锁定_生命伤害倍率界限与首领跟随系数_既定时换装不改编组()
        {
            ContentDatabase db = Db();
            DifficultyConfig difficulty = db.Difficulty;
            for (int layer = 1; layer <= 5; layer++)
            {
                LayerDifficultyDef table = difficulty.FindLayer(layer);
                for (int room = 1; room <= table.Rooms.Count; room++)
                {
                    RoomPosition position = RoomPosition.Combat(layer, room);
                    float expected = table.Rooms[room - 1].ExpectedPower;
                    foreach (float ratio in new[] { 0.2f, 0.5f, 1f, 1.5f, 3f })
                    {
                        float multiplier = DifficultyCalculator.Evaluate(difficulty, expected * ratio, position, DifficultyTier.Normal).Multiplier;
                        float want = Math.Max(0.75f, Math.Min(1.5f, 1f + 0.6f * (ratio - 1f)));
                        Assert.AreEqual(want, multiplier, 1e-4f, "第 " + layer + " 层第 " + room + " 位置倍率");
                    }

                    RoomDifficulty normal = DifficultyCalculator.Evaluate(difficulty, expected * 3f, position, DifficultyTier.Normal);
                    Assert.AreEqual(1.5f, normal.Multiplier, 1e-5f);
                    Assert.AreEqual(1.5f, difficulty.StatScaling.HealthMultiplier(normal.Multiplier), 1e-5f);
                    Assert.AreEqual(1.25f, difficulty.StatScaling.DamageMultiplier(normal.Multiplier), 1e-5f);
                    Assert.AreEqual(0.75f, DifficultyCalculator.Evaluate(difficulty, 0f, position, DifficultyTier.Normal).Multiplier, 1e-5f);
                }

                float bossExpected = table.Boss.ExpectedPower;
                float boss = DifficultyCalculator.Evaluate(difficulty, bossExpected * 1.5f, RoomPosition.Boss(layer), DifficultyTier.Normal).Multiplier;
                Assert.AreEqual(1f + 0.3f * 0.5f, boss, 1e-4f, "第 " + layer + " 层首领跟随系数 0.3");
            }

            // 高难门概率随领先幅度线性增加并有普通门保底。
            RoomPosition pos = RoomPosition.Combat(1, 1);
            float exp = difficulty.FindLayer(1).Rooms[0].ExpectedPower;
            float low = DifficultyCalculator.HardDoorChance(difficulty, exp * 1.1f, exp);
            float high = DifficultyCalculator.HardDoorChance(difficulty, exp * 1.6f, exp);
            Assert.Greater(high, low);
            Assert.AreEqual(0f, DifficultyCalculator.HardDoorChance(difficulty, exp, exp));

            // 门生成后改构筑不影响既定编组与计划；消耗战斗随机流也不改变门下一次生成与奖励候选。
            for (ulong seed = 1; seed <= 10; seed++)
            {
                RunState a = Start(seed);
                RunState b = Start(seed);
                RunState c = Start(seed);
                string doorA = a.Doors[0].ToString();
                // c 在门生成后大量消耗战斗随机流；b 大幅改构筑。
                for (int i = 0; i < 37; i++) c.Random.Combat.NextUInt();
                foreach (BoonDef boon in db.Boons.Items)
                    for (int l = 0; l < 3; l++) b.Build.AcquireBoon(boon);
                Assert.AreEqual(doorA, c.Doors[0].ToString(), "装饰/战斗随机不重排已定门的编组与奖励");
                Assert.AreEqual(doorA, b.Doors[0].ToString(), "门前改构筑不重写已承诺的门");
                RoomPlan enteredA = a.EnterDoor(0);
                RoomPlan enteredB = b.EnterDoor(0);
                Assert.AreEqual(enteredA.ToString(), enteredB.ToString(), "进门后的计划保持生成时锁定");
                Assert.AreEqual(enteredA.Encounter.ToString(), enteredB.Encounter.ToString());
            }
        }
    }
}
