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
using Shards.Core.Run;
using Shards.Core.Trading;

namespace Shards.Core.Tests.Run
{
    public class CrossingCheckpointTests
    {
        private ContentDatabase _content;

        [OneTimeSetUp]
        public void LoadSample()
        {
            var source = TestData.RealSource();
            _content = ContentLoader.Load(source).ThrowIfInvalid().Database;
            var issues = new List<ContentIssue>();
            _content.Enemies.Load(ContentJson.Parse(source.ReadText("crossing/enemies.json")), ContentJson.CreateSerializer(), issues);
            Assert.IsEmpty(issues);
        }

        private RunState Start()
        {
            return RunState.StartCrossing(_content, 20261215UL, RunFixtures.EmptyBuild(_content).Build);
        }

        private static void AdvanceTo(RunState run, int roomIndex)
        {
            while (run.CurrentRoom.RoomIndex < roomIndex)
            {
                if (run.Phase == RunPhase.InRoom) run.CompleteRoom();
                run.EnterDoor(0);
            }
        }

        private static CrossingCheckpoint Save(RunState run)
        {
            return CrossingCheckpoint.Capture(run, "crossing-test");
        }

        private RunState Restore(CrossingCheckpoint checkpoint)
        {
            string json = JsonConvert.SerializeObject(checkpoint);
            var decoded = JsonConvert.DeserializeObject<CrossingCheckpoint>(json);
            return decoded.Restore(_content, RunFixtures.EmptyBuild(_content).Build);
        }

        private static void TakePick(RunState run, int index)
        {
            AcquireResult result = run.Reward.Take(index);
            if (result.Status == AcquireStatus.NeedsDecision)
            {
                result = result.Pending.Replace(result.Pending.Candidates[0]);
            }
            Assert.IsTrue(result.Succeeded);
        }

        private static void ClaimAll(RunState run)
        {
            if (run.IsEnded) return;
            if (!run.Reward.IsChoice)
            {
                run.Reward.ClaimHeal();
                return;
            }
            while (run.Reward.PicksRemaining > 0)
            {
                int index = 0;
                while (run.Reward.Candidates[index].IsTaken) index++;
                TakePick(run, index);
            }
        }

        [Test]
        public void CaptureAndNewtonsoftRoundTrip_RestoresRoomBuildMagazineAndCombatRandom()
        {
            var run = Start();
            Assert.IsTrue(run.Build.AcquireMod(_content.Mods.Get("mod.pierce")).Succeeded);
            var gun = run.Build.Weapons.Slots[1];
            Assert.AreEqual(ModChangeResult.Ok, run.Build.Mods.Install(run.Build.Mods.Reserve[0], gun, 0));
            Assert.IsTrue(run.Build.AcquireMod(_content.Mods.Get("mod.split")).Succeeded);
            AdvanceTo(run, 1);
            int heldTarget = run.Build.Weapons.HeldIndex == 0 ? 1 : 0;
            Assert.IsTrue(run.Build.Weapons.SwitchTo(heldTarget));
            run.Build.Tick(run.Build.Weapons.SwapDuration);
            Assert.AreEqual(heldTarget, run.Build.Weapons.HeldIndex);
            Assert.IsTrue(gun.Gun.Magazine.TryFire());
            Assert.IsTrue(gun.Gun.Magazine.TryFire());
            Assert.IsTrue(gun.Gun.Magazine.TryReload());
            gun.Gun.Magazine.Tick(0.1f);
            run.Build.Player.SetHealth(61f);
            run.Tick(3.25f);
            var enemy = run.Build.Context.CreateUnit("test.enemy", Faction.Enemy, 10f);
            run.Build.Context.Bus.Publish(new UnitKilledEvent(enemy, run.Build.Player, null));

            CrossingCheckpoint decoded = JsonConvert.DeserializeObject<CrossingCheckpoint>(JsonConvert.SerializeObject(Save(run)));
            var restored = Restore(decoded);

            Assert.AreEqual("crossing-test", decoded.RunId);
            Assert.AreEqual(run.Seed, decoded.Seed);
            Assert.AreEqual(1, decoded.RoomIndex);
            Assert.AreEqual(run.CurrentRoom.ToString(), restored.CurrentRoom.ToString());
            Assert.AreEqual(run.CurrentRoom.ExpectedPower, restored.CurrentRoom.ExpectedPower);
            Assert.AreEqual(run.CurrentRoom.Seed, restored.CurrentRoom.Seed);
            Assert.AreEqual(run.Phase, restored.Phase);
            Assert.AreEqual(run.ElapsedSeconds, restored.ElapsedSeconds);
            Assert.AreEqual(run.Kills, restored.Kills);
            Assert.AreEqual(run.RoomsCleared, restored.RoomsCleared);
            Assert.AreEqual(run.Build.Player.Health, restored.Build.Player.Health);
            Assert.AreEqual(run.Build.Weapons.HeldIndex, restored.Build.Weapons.HeldIndex);
            Assert.AreEqual(0, restored.Build.Weapons.DroppedInRoom.Count);
            Assert.AreEqual("mod.pierce", restored.Build.Weapons.Slots[1].GetMod(0).Def.Id);
            CollectionAssert.AreEqual(new[] { "mod.split" }, restored.Build.Mods.Reserve.Select(m => m.Def.Id));
            Assert.AreEqual(gun.Gun.Magazine.Remaining, restored.Build.Weapons.Slots[1].Gun.Magazine.Remaining);
            Assert.Greater(gun.Gun.Magazine.ReloadRemaining, 0f);
            Assert.AreEqual(gun.Gun.Magazine.ReloadRemaining, restored.Build.Weapons.Slots[1].Gun.Magazine.ReloadRemaining, 0.000001f);
            gun.Gun.Magazine.Tick(0.25f);
            restored.Build.Weapons.Slots[1].Gun.Magazine.Tick(0.25f);
            Assert.AreEqual(gun.Gun.Magazine.ReloadRemaining, restored.Build.Weapons.Slots[1].Gun.Magazine.ReloadRemaining, 0.000001f);
            Assert.AreEqual(gun.Gun.Magazine.Remaining, restored.Build.Weapons.Slots[1].Gun.Magazine.Remaining);
            Assert.AreEqual(gun.Gun.Magazine.ReloadRateScale, restored.Build.Weapons.Slots[1].Gun.Magazine.ReloadRateScale);
            Assert.AreEqual(run.Random.Combat.NextUInt(), restored.Random.Combat.NextUInt());
            Assert.AreEqual(run.Random.Combat.State, restored.Random.Combat.State);
        }

        [Test]
        public void Capture_WithStoryAndTrade_RoundTripsAndOldJsonWithoutOptionalFieldsStillLoads()
        {
            var run = Start();
            var ledger = new TradeLedger { Coins = 13, Rerolls = 1 };
            ledger.Income.Add("coin:test");
            ledger.Sold.Add("L1-r0-d0/Market/Heal");
            ledger.Declined.Add("L1-r2-d0");
            ledger.Redraws.Add("op:1");
            CrossingCheckpoint checkpoint = CrossingCheckpoint.Capture(run, "crossing-test", "{\"version\":1}", ledger);
            string json = JsonConvert.SerializeObject(checkpoint);
            var decoded = JsonConvert.DeserializeObject<CrossingCheckpoint>(json);
            Assert.AreEqual("{\"version\":1}", decoded.StoryState);
            Assert.IsNotNull(decoded.Trade);
            Assert.AreEqual(13, decoded.Trade.Coins);
            Assert.AreEqual(1, decoded.Trade.Rerolls);
            CollectionAssert.AreEqual(new[] { "coin:test" }, decoded.Trade.Income);
            CollectionAssert.AreEqual(new[] { "L1-r0-d0/Market/Heal" }, decoded.Trade.Sold);
            CollectionAssert.AreEqual(new[] { "L1-r2-d0" }, decoded.Trade.Declined);
            CollectionAssert.AreEqual(new[] { "op:1" }, decoded.Trade.Redraws);
            CrossingCheckpoint refreshed = decoded.WithStoryState("next");
            Assert.AreEqual("next", refreshed.StoryState);
            Assert.AreEqual(13, refreshed.Trade.Coins);
            Assert.AreEqual(decoded.RoomIndex, refreshed.RoomIndex);
            Assert.AreEqual(decoded.RoomIndex, restoredRoom(refreshed));

            JObject oldShape = JObject.Parse(json);
            oldShape.Remove("StoryState");
            oldShape.Remove("Trade");
            var legacy = oldShape.ToObject<CrossingCheckpoint>();
            Assert.IsNull(legacy.StoryState);
            Assert.IsNull(legacy.Trade);
            Assert.AreEqual(decoded.RoomIndex, legacy.Restore(_content, RunFixtures.EmptyBuild(_content).Build).CurrentRoom.RoomIndex);

            int restoredRoom(CrossingCheckpoint snapshot)
            {
                return snapshot.Restore(_content, RunFixtures.EmptyBuild(_content).Build).CurrentRoom.RoomIndex;
            }
        }

        [Test]
        public void CaptureAfterRewardClaim_RestoresCandidatesAndTakenSelection()
        {
            var run = Start();
            AdvanceTo(run, 1);
            run.CompleteRoom();
            Assert.IsTrue(run.Reward.Take(0).Succeeded);
            var restored = Restore(Save(run));

            CollectionAssert.AreEqual(run.Doors.Select(d => d.ToString()), restored.Doors.Select(d => d.ToString()));
            Assert.AreEqual(run.Reward.Category, restored.Reward.Category);
            Assert.AreEqual(run.Reward.PicksAllowed, restored.Reward.PicksAllowed);
            CollectionAssert.AreEqual(run.Reward.Candidates.Select(c => c.Def.Id), restored.Reward.Candidates.Select(c => c.Def.Id));
            Assert.IsTrue(restored.Reward.Candidates[0].IsTaken);
            Assert.AreEqual(run.Reward.PicksTaken, restored.Reward.PicksTaken);
            Assert.AreEqual(run.Build.Boons.Items.Count, restored.Build.Boons.Items.Count);
            Assert.Throws<InvalidOperationException>(() => restored.Reward.Take(0));
        }

        [Test]
        public void AllEighteenRooms_CrossLayerWithCanonicalAndStrawmanExtraPickOnlyOnce()
        {
            var run = Start();
            bool reachedInk = false;
            bool reachedStrawman = false;
            for (int index = 0; index < 18; index++)
            {
                Assert.AreEqual(index, run.CurrentRoom.RoomIndex);
                if (index == 7)
                {
                    run.UseRestPoint();
                    Assert.IsFalse(run.CanUseRestPoint);
                }

                if (run.Phase == RunPhase.InRoom)
                {
                    string plan = run.CurrentRoom.ToString();
                    float expectedPower = run.CurrentRoom.ExpectedPower;
                    bool eliteOffered = run.EliteDoorOffered;
                    int kills = run.Kills;
                    float elapsed = run.ElapsedSeconds;
                    run = Restore(Save(run));
                    Assert.AreEqual(index, run.CurrentRoom.RoomIndex);
                    Assert.AreEqual(RunPhase.InRoom, run.Phase);
                    Assert.AreEqual(plan, run.CurrentRoom.ToString());
                    Assert.AreEqual(expectedPower, run.CurrentRoom.ExpectedPower);
                    Assert.AreEqual(eliteOffered, run.EliteDoorOffered);
                    Assert.AreEqual(kills, run.Kills);
                    Assert.AreEqual(elapsed, run.ElapsedSeconds);
                    Assert.IsEmpty(run.Doors);
                }

                if (run.CurrentRoom.Function == RoomFunction.Rest)
                    Assert.AreEqual(index != 7, run.CanUseRestPoint);


                if (run.Phase == RunPhase.InRoom)
                {
                    run.CompleteRoom();
                }

                if (index == 8)
                {
                    reachedStrawman = true;
                    Assert.AreEqual("enemy.boss.scarecrow", run.CurrentRoom.Encounter.Waves[0].Enemies[0].EnemyId);
                    Assert.AreEqual(HardRewardBonus.ExtraPick, run.Reward.Bonus);
                    Assert.AreEqual(2, run.Reward.PicksAllowed);
                    int priorBoonLevels = run.Build.Boons.Items.Sum(b => b.Level);
                    bool eliteOffered = run.EliteDoorOffered;
                    Assert.IsTrue(run.Reward.Take(0).Succeeded);
                    CrossingCheckpoint afterFirstPick = Save(run);
                    var interrupted = Restore(afterFirstPick);
                    Assert.AreEqual(eliteOffered, interrupted.EliteDoorOffered);
                    Assert.AreEqual(1, interrupted.Reward.PicksTaken);
                    Assert.IsTrue(interrupted.Reward.Candidates[0].IsTaken);
                    Assert.Throws<InvalidOperationException>(() => interrupted.Reward.Take(0));
                    Assert.IsTrue(interrupted.Reward.Take(1).Succeeded);
                    Assert.Throws<InvalidOperationException>(() => interrupted.Reward.Take(2));
                    Assert.AreEqual(2, interrupted.Reward.PicksTaken);
                    Assert.IsFalse(interrupted.Reward.Candidates[2].IsTaken);
                    Assert.AreEqual(priorBoonLevels + 2, interrupted.Build.Boons.Items.Sum(b => b.Level));
                    run = interrupted;
                }
                else if (run.Reward != null)
                {
                    ClaimAll(run);
                }

                if (index == 17)
                {
                    Assert.IsTrue(run.IsEnded);
                    Assert.AreEqual(RunOutcome.Victory, run.Outcome);
                    Assert.Throws<InvalidOperationException>(() => Save(run));
                    break;
                }

                bool wasRestAvailable = run.CanUseRestPoint;
                bool wasEliteOffered = run.EliteDoorOffered;
                int wasKills = run.Kills;
                run = Restore(Save(run));
                Assert.AreEqual(wasRestAvailable, run.CanUseRestPoint);
                Assert.AreEqual(wasEliteOffered, run.EliteDoorOffered);
                Assert.AreEqual(wasKills, run.Kills);

                RoomPlan next = run.EnterDoor(0);
                Assert.AreEqual(index + 1, next.RoomIndex);
                if (index == 8)
                {
                    Assert.AreEqual(2, next.Layer);
                    Assert.AreEqual("pastoral.td2d.start.yard", next.TemplateId);
                    run = Restore(Save(run));
                    Assert.AreEqual(2, run.CurrentRoom.Layer);
                    Assert.AreEqual(10, run.History.Count);
                }
                if (next.WorldId == "world.ink")
                {
                    reachedInk = true;
                    Assert.AreEqual(2, next.Layer);
                    if (index == 9)
                    {
                        Assert.AreEqual("ink.ots.combat.bay", next.TemplateId);
                        Assert.AreEqual(10, next.RoomIndex);
                    }
                    run = Restore(Save(run));
                    Assert.AreEqual("world.ink", run.CurrentRoom.WorldId);
                    Assert.AreEqual(2, run.CurrentRoom.Layer);
                    Assert.AreEqual(index + 2, run.History.Count);
                }
            }
            Assert.IsTrue(reachedStrawman);
            Assert.IsTrue(reachedInk);
            Assert.AreEqual(18, run.History.Count);
            Assert.AreEqual(RunOutcome.Victory, run.Outcome);
        }

        [Test]
        public void PendingModChoice_RestoresWithoutChargingUntilConfirmed_AndCancelledChoiceRemainsUntaken()
        {
            var run = Start();
            while (!run.Build.Mods.IsReserveFull)
            {
                Assert.IsTrue(run.Build.AcquireMod(_content.Mods.Get("mod.pierce")).Succeeded);
            }
            int modsOwned = run.Build.Mods.GetAll().Count;
            AdvanceTo(run, 2);
            run.CompleteRoom();
            Assert.AreEqual(RewardCategory.Mod, run.Reward.Category);
            AcquireResult taken = run.Reward.Take(0);
            Assert.AreEqual(AcquireStatus.NeedsDecision, taken.Status);
            CrossingCheckpoint checkpoint = Save(run);

            var cancelled = Restore(checkpoint);
            Assert.IsNotNull(cancelled.Reward.Pending);
            Assert.AreEqual(0, cancelled.Reward.PicksTaken);
            Assert.AreEqual(1, cancelled.Reward.PicksRemaining);
            Assert.AreEqual(modsOwned, cancelled.Build.Mods.GetAll().Count);
            string pendingDefId = cancelled.Reward.Pending.Def.Id;
            cancelled.Reward.CancelPending();
            Assert.IsTrue(cancelled.Reward.Candidates[0].IsTaken == false);
            Assert.AreEqual(AcquireStatus.NeedsDecision, cancelled.Reward.Take(0).Status);
            Assert.AreEqual(pendingDefId, cancelled.Reward.Pending.Def.Id);

            var confirmed = Restore(checkpoint);
            AcquireResult result = confirmed.Reward.ResolveReplace(confirmed.Reward.Pending.Candidates[0]);
            Assert.IsTrue(result.Succeeded);
            Assert.AreEqual(1, confirmed.Reward.PicksTaken);
            Assert.AreEqual(0, confirmed.Reward.PicksRemaining);
            Assert.IsNull(confirmed.Reward.Pending);
            Assert.IsTrue(confirmed.Reward.Candidates[0].IsTaken);
            Assert.AreEqual(modsOwned, confirmed.Build.Mods.GetAll().Count);
            Assert.IsTrue(confirmed.Build.Mods.GetAll().Any(m => m.Def.Id == pendingDefId));
            Assert.Throws<InvalidOperationException>(() => confirmed.Reward.Take(0));
        }

        [Test]
        public void InvalidContentOrBuild_ThrowsWithoutMutatingOriginalRun()
        {
            var run = Start();
            AdvanceTo(run, 1);
            run.Tick(2f);
            CrossingCheckpoint checkpoint = Save(run);
            string roomBefore = run.CurrentRoom.ToString();
            int roomsBefore = run.RoomsCleared;
            float timeBefore = run.ElapsedSeconds;

            var partial = RunFixtures.Db();
            Assert.Throws<InvalidOperationException>(() => checkpoint.Restore(partial, RunFixtures.EmptyBuild(partial).Build));
            Assert.Throws<ArgumentException>(() => checkpoint.Restore(partial, RunFixtures.EmptyBuild(_content).Build));
            var missingRun = RunFixtures.LoadWithRun(root => root.Remove("rewards")).Database;
            Assert.Throws<InvalidOperationException>(() => checkpoint.Restore(missingRun, RunFixtures.EmptyBuild(missingRun).Build));
            Assert.Throws<ArgumentNullException>(() => checkpoint.Restore(null, RunFixtures.EmptyBuild(_content).Build));
            Assert.Throws<ArgumentException>(() => checkpoint.Restore(_content, RunFixtures.EmptyBuild(partial).Build));
            Assert.Throws<ArgumentException>(() => checkpoint.Restore(_content, run.Build));

            Assert.AreEqual(roomBefore, run.CurrentRoom.ToString());
            Assert.AreEqual(roomsBefore, run.RoomsCleared);
            Assert.AreEqual(timeBefore, run.ElapsedSeconds);
            Assert.AreEqual(RunPhase.InRoom, run.Phase);
            Assert.AreEqual("crossing-test", checkpoint.RunId);
            run.CompleteRoom();
            Assert.AreEqual(RunPhase.RoomCleared, run.Phase);
            Assert.AreEqual(roomsBefore + 1, run.RoomsCleared);
            Assert.Greater(run.Reward.Candidates.Count, 0);
        }

        [Test]
        public void CharacterId_RoundTrips_AndLegacyCheckpointWithoutTheFieldIsReadable()
        {
            var run = Start();
            CrossingCheckpoint withCharacter = CrossingCheckpoint.Capture(run, "character-id", null, null, "lampkeeper");
            string json = JsonConvert.SerializeObject(withCharacter);
            var decoded = JsonConvert.DeserializeObject<CrossingCheckpoint>(json);
            Assert.AreEqual("lampkeeper", decoded.CharacterId);

            // WP-13 之前的断点没有 CharacterId 字段:读出来是 null,按默认角色(骑士)处理,不拒载。
            JObject legacy = JObject.Parse(json);
            legacy.Remove("CharacterId");
            var legacyDecoded = JsonConvert.DeserializeObject<CrossingCheckpoint>(legacy.ToString());
            Assert.IsNull(legacyDecoded.CharacterId);
            Assert.IsNotNull(legacyDecoded.Restore(_content, RunFixtures.EmptyBuild(_content).Build));
        }
    }
}
