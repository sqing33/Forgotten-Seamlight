using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Run;

namespace Shards.Core.Tests.Run
{
    public class CrossingRouteTests
    {
        [TearDown]
        public void ResetGlassRoute() => RunState.GlassRoomsEnabled = false;

        private ContentDatabase _content;

        [OneTimeSetUp]
        public void LoadSample()
        {
            var source = TestData.RealSource();
            _content = ContentLoader.Load(source).ThrowIfInvalid().Database;
            var issues = new List<ContentIssue>();
            _content.Enemies.Load(ContentJson.Parse(source.ReadText("crossing/enemies.json")), ContentJson.CreateSerializer(), issues);
            // 玻璃世界的世界定义与棱镜哨兵在专属根 StreamingAssets/StainedGlass/data（与 StainedGlassContent 注入同口径）；
            // 先世界后敌人合并进同一样库，样局严格校验与编成才看得到哨兵。
            var glassData = Path.Combine(Directory.GetParent(TestData.DataDirectory)!.FullName, "StainedGlass", "data");
            var worldPath = Path.Combine(glassData, "worlds.json");
            if (File.Exists(worldPath))
                _content.Worlds.Load((JArray)ContentJson.Parse(File.ReadAllText(worldPath)), ContentJson.CreateSerializer(), issues);
            var enemyPath = Path.Combine(glassData, "enemies.json");
            if (File.Exists(enemyPath))
                _content.Enemies.Load((JArray)ContentJson.Parse(File.ReadAllText(enemyPath)), ContentJson.CreateSerializer(), issues);
            Assert.IsEmpty(issues);
        }

        private RunState Start(ulong seed = 3)
        {
            return RunState.StartCrossing(_content, seed, RunFixtures.EmptyBuild(_content).Build);
        }

        private static void AdvanceTo(RunState run, int index)
        {
            while (run.CurrentRoom.RoomIndex < index)
            {
                if (run.Phase == RunPhase.InRoom) run.CompleteRoom();
                run.EnterDoor(0);
            }
        }

        [Test]
        public void MissingInkFailsBeforeGrantingWeapons_AndP1StillEndsAtItsBoss()
        {
            var content = RunFixtures.Db();
            var build = RunFixtures.EmptyBuild(content).Build;
            var error = Assert.Throws<InvalidOperationException>(() => RunState.StartCrossing(content, 3, build));
            StringAssert.Contains("enemy.ink_shadow", error.Message);
            Assert.AreEqual(0, build.Weapons.Count);
            var run = RunState.Start(content, 3, build);
            Assert.IsFalse(run.IsCrossing);
            AdvanceTo(run, 8);
            run.CompleteRoom();
            Assert.AreEqual(RunOutcome.Victory, run.Outcome);
            Assert.IsNull(run.Reward);
        }

        [Test]
        public void AllTenForks_KeepPracticeRoomsAndDeliverEveryPromisedReward()
        {
            var seen = new HashSet<string>();
            for (int mask = 0; mask < 1 << 12; mask++)
            {
                RunState.GlassRoomsEnabled = (mask & (1 << 11)) != 0;
                var run = Start();
                int bit = 0;
                bool eventChosen = false;
                bool shopChosen = false;
                for (int index = 0; index < 18; index++)
                {
                    RoomPlan room = run.CurrentRoom;
                    seen.Add(room.TemplateId);
                    Assert.AreEqual(index, room.RoomIndex);
                    Assert.AreEqual(index / 9 + 1, room.Layer);
                    Assert.AreEqual(index % 9, room.Step);
                    Assert.LessOrEqual(run.ViewModeStreak, 3);
                    var expectedFunction = room.Step == 0 ? RoomFunction.Start : room.Step == 7 ? RoomFunction.Rest :
                        room.Step == 8 ? RoomFunction.Boss : RoomFunction.Combat;
                    if (index == 13 && room.DoorIndex == 1)
                    {
                        expectedFunction = RoomFunction.Event;
                        eventChosen = true;
                    }
                    else if (index == 14 && room.Function == RoomFunction.Shop)
                    {
                        expectedFunction = RoomFunction.Shop;
                        shopChosen = true;
                    }
                    Assert.AreEqual(expectedFunction, room.Function == RoomFunction.Elite ? RoomFunction.Combat : room.Function);
                    bool inkRoom = index == 10 || index == 12 || index == 13 || index == 15 || index == 17 ||
                        (index == 14 && room.Function != RoomFunction.Shop);
                    if (room.WorldId == "world.stainedglass")
                    {
                        // 玻璃房只出现在已登记的 Alternate 换门位(第二层 step 1-6),视角随模板档位。
                        Assert.IsTrue(index >= 10 && index <= 15, $"玻璃房出现在未登记换门位 {index}");
                        Assert.AreEqual(index == 11 || index == 13 ? ViewMode.TopDown2D :
                            index == 10 || index == 14 ? ViewMode.OverShoulder : ViewMode.FirstPerson, room.ViewMode);
                    }
                    else
                    {
                        Assert.AreEqual(inkRoom ? "world.ink" : "world.pastoral", room.WorldId);
                        if (room.WorldId == "world.ink")
                        {
                            Assert.AreEqual(index == 10 || index == 13 || index == 14 ? ViewMode.OverShoulder : ViewMode.FirstPerson, room.ViewMode);
                        }
                        else
                        {
                            Assert.AreEqual(index == 13, room.ViewMode == ViewMode.FirstPerson);
                            Assert.Contains(room.ViewMode, new[] { ViewMode.TopDown2D, ViewMode.OverShoulder, ViewMode.FirstPerson });
                        }
                    }
                    if (index == 14 && room.Function == RoomFunction.Shop)
                    {
                        Assert.AreEqual(ViewMode.TopDown2D, room.ViewMode);
                    }

                    if (room.Step == 0) Assert.IsFalse(run.EliteDoorOffered);
                    if (room.Step == 7)
                    {
                        Assert.IsTrue(run.EliteDoorOffered);
                        run.UseRestPoint();
                        Assert.IsFalse(run.CanUseRestPoint);
                    }

                    if (room.HasEnemies)
                    {
                        CheckEncounter(run);
                        run.CompleteRoom();
                        Claim(run);
                    }
                    else if (room.Step == 4 && room.Layer == 2)
                    {
                        Assert.AreEqual(13, index);
                        Assert.IsNull(run.Reward);
                        Assert.AreEqual(RoomFunction.Event, room.Function);
                    }
                    else if (room.Function == RoomFunction.Shop)
                    {
                        Assert.AreEqual(14, index);
                        Assert.AreEqual("pastoral.td2d.shop.market", room.TemplateId);
                        Assert.IsNull(run.Reward);
                    }

                    if (index == 17) break;
                    bool fork = room.Step >= 1 && room.Step <= 5;
                    bool shopTier = run.Doors.Any(d => d.Function == RoomFunction.Shop);
                    bool tripleNext = shopTier || (RunState.GlassRoomsEnabled && room.Layer == 2 && room.Step == 1);
                    Assert.AreEqual(tripleNext ? 3 : fork ? 2 : 1, run.Doors.Count);
                    if (shopTier)
                    {
                        Assert.AreEqual(13, index);
                        Assert.AreEqual(RoomFunction.Combat, run.Doors[0].Function);
                        Assert.AreEqual(RoomFunction.Elite, run.Doors[1].Function);
                        Assert.AreEqual(RoomFunction.Shop, run.Doors[2].Function);
                        Assert.AreEqual("pastoral.td2d.shop.market", run.Doors[2].TemplateId);
                        Assert.IsFalse(run.Doors[2].HasEnemies);
                        Assert.AreEqual(RewardCategory.None, run.Doors[2].Reward);
                    }
                    else if (fork)
                    {
                        Assert.AreNotEqual(run.Doors[0].Reward, run.Doors[1].Reward);
                        Assert.AreEqual(RoomFunction.Combat, run.Doors[0].Function);
                        Assert.IsTrue(run.Doors[0].HasEnemies);
                        if (run.Doors[1].Function == RoomFunction.Event)
                        {
                            Assert.AreEqual(12, index);
                            Assert.AreEqual(4, run.Doors[1].Step);
                            Assert.AreEqual("ink.ots.event.inkstall", run.Doors[1].TemplateId);
                            Assert.AreEqual(RewardCategory.None, run.Doors[1].Reward);
                            Assert.IsFalse(run.Doors[1].HasEnemies);
                        }
                        else
                        {
                            Assert.AreEqual(RoomFunction.Combat, run.Doors[1].Function == RoomFunction.Elite ? RoomFunction.Combat : run.Doors[1].Function);
                            Assert.IsTrue(run.Doors[1].HasEnemies);
                        }
                    }

                    int selected;
                    if (shopTier)
                    {
                        selected = ((mask >> bit) & 3) % 3;
                        bit += 2;
                    }
                    else if (fork)
                    {
                        selected = (mask >> bit++) & 1;
                    }
                    else
                    {
                        selected = 0;
                    }
                    var door = run.Doors[selected];
                    Assert.AreNotEqual(room.TemplateId, door.TemplateId);
                    Assert.AreEqual(selected, door.DoorIndex);
                    Assert.AreSame(door, run.EnterDoor(selected));
                }

                Assert.AreEqual(11, bit);
                Assert.AreEqual(18, run.History.Count);
                Assert.AreEqual(17, run.DoorHistory.Count);
                Assert.AreEqual(14 - (eventChosen ? 1 : 0) - (shopChosen ? 1 : 0), run.RoomsCleared);
                Assert.AreEqual(RunOutcome.Victory, run.Result.Outcome);
                Assert.AreEqual(2, run.Result.Layer);
                Assert.IsEmpty(run.Doors);
                Assert.IsNull(run.Reward);
            }

            CollectionAssert.IsSubsetOf(new[] { "pastoral.td2d.start.yard", "pastoral.td2d.rest.well", "ink.ots.combat.bay",
                "ink.ots.combat.bridge", "ink.ots.event.inkstall", "ink.fp.combat.gallery", "ink.fp.combat.ferry", "ink.fp.boss.pool",
                "pastoral.td2d.shop.market", "room.pastoral.shoulder.b" }, seen);
        }

        private static void CheckEncounter(RunState run)
        {
            var room = run.CurrentRoom;
            var plan = room.Encounter;
            var first = plan.Waves[0].Enemies;
            foreach (var enemy in plan.Waves.SelectMany(w => w.Enemies))
            {
                Assert.IsTrue(run.Content.Enemies.Get(enemy.EnemyId).AppearsIn(room.WorldId, room.ViewMode));
            }

            if (room.RoomIndex == 1)
            {
                Assert.IsTrue(first.All(e => e.EnemyId == "enemy.fluff" && e.PackId == 0));
            }

            if (room.Function == RoomFunction.Elite)
            {
                Assert.AreEqual(HardRewardBonus.RarityUp, room.Bonus);
                CollectionAssert.Contains(first[0].Affixes, "affix.shield");
            }

            if ((room.RoomIndex == 4 || room.RoomIndex == 12 || room.RoomIndex == 15) && room.WorldId != "world.stainedglass")
            {
                Assert.AreEqual(RoomFunction.Combat, room.Function);
                Assert.AreEqual(1, first.Count);
                Assert.AreEqual(room.Layer == 1 ? "enemy.shooter" : "enemy.ink_shadow", first[0].EnemyId);
                Assert.AreEqual(room.Layer == 1 ? ViewMode.OverShoulder : ViewMode.FirstPerson, room.ViewMode);
            }

            if (room.RoomIndex == 10 && room.WorldId == "world.stainedglass")
            {
                Assert.IsTrue(first.Any(e => e.EnemyId == "enemy.prism_sentinel"), "玻璃房波次应含棱镜哨兵。");
            }
            else if (room.RoomIndex == 10)
            {
                Assert.AreEqual(2, plan.EnemyCount);
                Assert.AreEqual(2, plan.Waves.Count);
                Assert.AreEqual("enemy.ink_shadow", first[0].EnemyId);
                Assert.AreEqual("enemy.chaser", plan.Waves[1].Enemies[0].EnemyId);
            }
            else if (room.Layer == 2 && room.IsCombatType)
            {
                Assert.GreaterOrEqual(plan.EnemyCount, 3);
                // 预算递增是水墨脚本编成的基线语义;玻璃房走通用编成,只断言规模。
                if (room.WorldId != "world.stainedglass" && run.History[10].WorldId != "world.stainedglass")
                    Assert.Greater(plan.Budget, run.History[10].Encounter.Budget);
            }

            if (room.Function == RoomFunction.Boss)
            {
                Assert.AreEqual(1, plan.EnemyCount);
                Assert.AreEqual(room.Layer == 1 ? "enemy.boss.scarecrow" : "enemy.boss.ink_tide", first[0].EnemyId);
                float follow = DifficultyCalculator.FollowMultiplier(run.Content.Difficulty, room.PlayerPower, room.ExpectedPower,
                    run.Content.Difficulty.BossFollowCoefficient);
                Assert.AreEqual(run.Content.Difficulty.StatScaling.HealthMultiplier(follow), plan.HealthMultiplier);
            }
        }

        private static void Claim(RunState run)
        {
            var reward = run.Reward;
            if (run.IsEnded) return;
            if (run.CurrentRoom.Reward == RewardCategory.None)
            {
                Assert.IsNull(reward);
                return;
            }
            Assert.AreEqual(run.CurrentRoom.Reward, reward.Category);
            Assert.AreEqual(run.CurrentRoom.Bonus, reward.Bonus);
            if (!reward.IsChoice)
            {
                reward.ClaimHeal();
                return;
            }

            Assert.AreEqual(3, reward.Candidates.Select(c => c.Def.Id).Distinct().Count());
            Assert.AreEqual(run.CurrentRoom.Function == RoomFunction.Boss ? 2 : 1, reward.PicksAllowed);
            foreach (var candidate in reward.Candidates)
            {
                Assert.IsTrue(run.Build.CanAcquire(candidate.Def));
                if (reward.Bonus == HardRewardBonus.RarityUp) Assert.AreNotEqual(Rarity.Common, candidate.Rarity);
            }

            for (int i = 0; i < reward.PicksAllowed; i++)
            {
                var result = reward.Take(i);
                if (result.Status == AcquireStatus.NeedsDecision) result = reward.ResolveReplace(run.Build.Mods.Reserve[0]);
                Assert.IsTrue(result.Succeeded);
            }
        }

        [TestCase(0, 1)]
        [TestCase(0, 2)]
        [TestCase(1, 0)]
        [TestCase(1, 2)]
        [TestCase(2, 0)]
        [TestCase(2, 1)]
        public void LayerAward_AllOrdersKeepGunMagazineHealthAndInstalledMod(int first, int second)
        {
            var run = Start();
            AdvanceTo(run, 8);
            var build = run.Build;
            var gun = build.Weapons.Slots[1];
            Assert.IsTrue(build.AcquireMod(_content.Mods.Get("mod.pierce")).Succeeded);
            var mod = build.Mods.Reserve[0];
            Assert.AreEqual(ModChangeResult.Ok, build.Mods.Install(mod, gun, 0));
            var magazine = gun.Gun.Magazine;
            Assert.IsTrue(magazine.TryFire());
            int remaining = magazine.Remaining;
            build.Player.SetHealth(63f);
            run.CompleteRoom();
            Assert.IsNull(run.Result);
            var award = run.Reward;
            Assert.AreEqual(RewardCategory.Boon, award.Category);
            Assert.AreEqual(HardRewardBonus.ExtraPick, award.Bonus);
            Assert.IsTrue(award.Take(first).Succeeded);
            Assert.Throws<InvalidOperationException>(() => award.Take(first));
            Assert.IsTrue(award.Take(second).Succeeded);
            Assert.Throws<InvalidOperationException>(() => award.Take(3 - first - second));
            Assert.Throws<InvalidOperationException>(() => run.CompleteRoom());
            float health = build.Player.Health;
            var next = run.EnterDoor(0);
            Assert.AreEqual("pastoral.td2d.start.yard", next.TemplateId);
            Assert.AreSame(build, run.Build);
            Assert.AreSame(gun, run.Build.Weapons.Slots[1]);
            Assert.AreSame(mod, gun.GetMod(0));
            Assert.AreEqual(remaining, gun.Gun.Magazine.Remaining);
            Assert.AreEqual(health, build.Player.Health);
            Assert.Less(health, build.Player.MaxHealth);
            Assert.AreEqual(2, build.Boons.Items.Count);
            Assert.IsNull(run.Reward);
        }

        [Test]
        public void SkippedAwardCannotBeReclaimed_DeathReplaysTheSameModeFromScratch()
        {
            var run = Start();
            AdvanceTo(run, 8);
            run.CompleteRoom();
            var award = run.Reward;
            run.EnterDoor(0);
            Assert.IsTrue(award.IsSkipped);
            Assert.Throws<InvalidOperationException>(() => award.Take(0));
            Assert.IsEmpty(run.Build.Boons.Items);
            run.EnterDoor(0);
            run.PlayerDied();
            Assert.AreEqual(RunOutcome.Death, run.Result.Outcome);
            Assert.AreEqual(2, run.Result.Layer);
            var replay = run.PlayAgain(run.Seed, RunFixtures.EmptyBuild(_content).Build);
            Assert.IsTrue(replay.IsCrossing);
            Assert.AreEqual(1, replay.CurrentRoom.Layer);
            Assert.AreEqual(run.History[1].ToString(), replay.Doors[0].ToString());
        }

        [Test]
        public void ScarceRareRelics_OfferThreeUpgradedModsBeforeTheDoorOpens()
        {
            var run = Start();
            AdvanceTo(run, 13);
            // 稀有以上的遗物不够三件时,精英门改发模组。扩充到八件之后要多拿几件才会出现这种情况。
            while (RewardGenerator.Eligible(run.Build, RewardCategory.Relic).Count(r => r.Rarity >= Rarity.Rare) >= 3)
            {
                RelicDef next = _content.Relics.Items.First(r => r.Rarity >= Rarity.Rare && !run.Build.Relics.Has(r.Id));
                Assert.IsTrue(run.Build.AcquireRelic(next).Succeeded);
            }

            run.CompleteRoom();
            var elite = run.Doors[1];
            Assert.AreEqual(RewardCategory.Mod, elite.Reward);
            Claim(run);
            Assert.AreSame(elite, run.EnterDoor(1));
            run.CompleteRoom();
            Claim(run);
        }

        [Test]
        public void CombatAndDecorationDrawsCannotChangeDoorsEncountersOrRewards()
        {
            var a = Start(128);
            var b = Start(128);
            while (!a.IsEnded)
            {
                b.Random.Combat.NextUInt();
                b.Random.CreateStream("decoration", b.CurrentRoom.RoomIndex).NextUInt();
                if (a.Phase == RunPhase.InRoom)
                {
                    a.CompleteRoom();
                    b.CompleteRoom();
                    if (a.Reward != null)
                    {
                        CollectionAssert.AreEqual(a.Reward.Candidates.Select(c => c.Def.Id), b.Reward.Candidates.Select(c => c.Def.Id));
                        Claim(a);
                        Claim(b);
                    }
                }

                CollectionAssert.AreEqual(a.Doors.Select(d => d.ToString()), b.Doors.Select(d => d.ToString()));
                if (a.IsEnded) break;
                int door = a.Doors.Count - 1;
                a.EnterDoor(door);
                b.EnterDoor(door);
            }
        }
    }
}
