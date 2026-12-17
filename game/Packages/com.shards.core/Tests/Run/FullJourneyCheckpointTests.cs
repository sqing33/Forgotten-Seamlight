using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Run;
using Shards.Core.Trading;
using Shards.Core.Weapons;

namespace Shards.Core.Tests.Run
{
    /// <summary>WP-02 五层全节点断点与恢复定向验证。</summary>
    public class FullJourneyCheckpointTests
    {
        private ContentDatabase _content;

        [OneTimeSetUp]
        public void LoadReal()
        {
            _content = TestData.RealContent().Database;
        }

        private RunState Start(ulong seed = 20261218UL, bool fixedDifficulty = false)
        {
            return RunState.StartJourney(_content, seed, RunFixtures.EmptyBuild(_content).Build, fixedDifficulty);
        }

        private static CrossingCheckpoint Save(RunState run, string id = "full-journey-test", TradeLedger trade = null)
        {
            return CrossingCheckpoint.Capture(run, id, null, trade);
        }

        private static CrossingCheckpoint Decode(CrossingCheckpoint checkpoint)
        {
            string json = JsonConvert.SerializeObject(checkpoint);
            return JsonConvert.DeserializeObject<CrossingCheckpoint>(json);
        }

        private RunState Restore(CrossingCheckpoint checkpoint, bool viaJson = true)
        {
            CrossingCheckpoint decoded = viaJson ? Decode(checkpoint) : checkpoint;
            return decoded.Restore(_content, RunFixtures.EmptyBuild(_content).Build);
        }

        private static void ClaimOffer(RunState run, bool skip = false)
        {
            if (run.IsEnded || run.Reward == null || !run.Reward.HasUnclaimed) return;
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

        private static void AssertSameDoors(IReadOnlyList<RoomPlan> expected, IReadOnlyList<RoomPlan> actual, string label)
        {
            Assert.AreEqual(expected.Count, actual.Count, label);
            for (int i = 0; i < expected.Count; i++)
            {
                Assert.AreEqual(expected[i].ToString(), actual[i].ToString(), label + " 第 " + i + " 扇门不得重抽");
            }
        }

        private static void AssertSameReward(RewardOffer expected, RewardOffer actual, string label)
        {
            if (expected == null)
            {
                Assert.IsNull(actual, label);
                return;
            }

            Assert.IsNotNull(actual, label);
            Assert.AreEqual(expected.Category, actual.Category, label);
            Assert.AreEqual(expected.Bonus, actual.Bonus, label);
            Assert.AreEqual(expected.PicksAllowed, actual.PicksAllowed, label);
            Assert.AreEqual(expected.PicksTaken, actual.PicksTaken, label);
            Assert.AreEqual(expected.IsSkipped, actual.IsSkipped, label);
            Assert.AreEqual(expected.Candidates.Count, actual.Candidates.Count, label);
            for (int i = 0; i < expected.Candidates.Count; i++)
            {
                Assert.AreEqual(expected.Candidates[i].Def.Id, actual.Candidates[i].Def.Id, label + " 候选 " + i);
                Assert.AreEqual(expected.Candidates[i].Rarity, actual.Candidates[i].Rarity, label + " 候选 " + i);
                Assert.AreEqual(expected.Candidates[i].IsTaken, actual.Candidates[i].IsTaken, label + " 候选 " + i);
            }
        }

        private static void AdvanceToBoss(RunState run, int targetLayer)
        {
            int guard = 0;
            while (!run.IsEnded && guard++ < 80)
            {
                RoomPlan room = run.CurrentRoom;
                if (room.Function == RoomFunction.Boss && room.Layer == targetLayer && run.Phase == RunPhase.InRoom) return;
                if (room.HasEnemies) run.CompleteRoom();
                else if (room.Function == RoomFunction.Rest && run.CanUseRestPoint) run.UseRestPoint();
                if (run.IsEnded) return;
                if (run.Reward != null) run.Reward.Skip();
                if (run.Doors.Count > 0) run.EnterDoor(0);
                else break;
            }
        }

        [Test]
        public void 五层全节点断点往返_每层起始_战斗_休整_首领与奖励均不重抽()
        {
            RunState run = Start();
            int guard = 0;
            int restoredRooms = 0;
            while (!run.IsEnded && guard++ < 100)
            {
                RoomPlan room = run.CurrentRoom;
                // 每个房间入口/清房状态都能往返恢复。
                CrossingCheckpoint entry = Save(run);
                RunState restoredEntry = Restore(entry);
                Assert.AreEqual(run.CurrentRoom.ToString(), restoredEntry.CurrentRoom.ToString(), "房间计划保持一致");
                Assert.AreEqual(run.Phase, restoredEntry.Phase, "阶段保持一致");
                Assert.AreEqual(run.History.Count, restoredEntry.History.Count);
                Assert.AreEqual(run.RoomIndex(), restoredEntry.RoomIndex());
                AssertSameDoors(run.Doors, restoredEntry.Doors, "当前门不重抽");
                AssertSameReward(run.Reward, restoredEntry.Reward, "当前奖励候选不重抽");
                restoredRooms++;

                if (room.Function == RoomFunction.Start)
                {
                    Assert.AreEqual(1, run.Doors.Count);
                    Assert.AreEqual(RoomFunction.Combat, run.Doors[0].Function);
                }
                else if (room.HasEnemies)
                {
                    run.CompleteRoom();
                    if (run.IsEnded)
                    {
                        Assert.AreEqual(RunOutcome.Victory, run.Outcome);
                        Assert.AreEqual(5, run.CurrentRoom.Layer);
                        break;
                    }

                    Assert.AreEqual(RunPhase.RoomCleared, run.Phase);
                    CrossingCheckpoint cleared = Save(run);
                    RunState clearedBack = Restore(cleared);
                    AssertSameDoors(run.Doors, clearedBack.Doors, "清房后的门不得重抽");
                    AssertSameReward(run.Reward, clearedBack.Reward, "清房后的奖励不得重抽");

                    if (run.Reward != null && run.Reward.IsChoice && run.Reward.PicksAllowed > 1 && !run.Reward.Candidates[0].IsTaken)
                    {
                        // 领奖中途节点:先领一件再中断,恢复后第一件已确认、剩余件数正确。
                        AcquireResult first = run.Reward.Take(0);
                        if (first.Status == AcquireStatus.NeedsDecision)
                        {
                            PendingAcquisition pending = run.Reward.Pending;
                            first = pending.EmptySlots.Count > 0
                                ? run.Reward.ResolvePlaceInSlot(pending.EmptySlots[0].Weapon, pending.EmptySlots[0].Slot)
                                : run.Reward.ResolveReplace(pending.Candidates[0]);
                        }

                        Assert.IsTrue(first.Succeeded);
                        CrossingCheckpoint partial = Save(run);
                        RunState partialBack = Restore(partial);
                        Assert.AreEqual(run.Reward.PicksTaken, partialBack.Reward.PicksTaken, "已领进度保持");
                        Assert.AreEqual(run.Reward.PicksAllowed, partialBack.Reward.PicksAllowed);
                        Assert.IsTrue(partialBack.Reward.Candidates[0].IsTaken, "已确认领取不可复制");
                        AssertSameReward(run.Reward, partialBack.Reward, "领奖中途奖励快照");
                        ClaimOffer(run);
                    }
                    else if (run.Reward != null)
                    {
                        ClaimOffer(run, run.CurrentRoom.Function == RoomFunction.Boss && run.CurrentRoom.Layer % 2 == 0);
                    }

                    if (run.CurrentRoom.Function == RoomFunction.Boss && run.CurrentRoom.Layer < 5)
                    {
                        Assert.IsNotNull(run.Reward, "前四层首领奖励存在");
                        Assert.AreEqual(1, run.Doors.Count);
                        Assert.AreEqual(RoomFunction.Start, run.Doors[0].Function);
                        Assert.AreEqual(run.CurrentRoom.Layer + 1, run.Doors[0].Layer);
                        CrossingCheckpoint beforeDoor = Save(run);
                        RunState beforeDoorBack = Restore(beforeDoor);
                        AssertSameDoors(run.Doors, beforeDoorBack.Doors, "层过渡门前快照");
                        run.EnterDoor(0);
                        CrossingCheckpoint afterDoor = Save(run);
                        RunState afterDoorBack = Restore(afterDoor);
                        Assert.AreEqual(run.CurrentRoom.Layer, afterDoorBack.CurrentRoom.Layer);
                        Assert.AreEqual(RoomFunction.Start, afterDoorBack.CurrentRoom.Function);
                        Assert.IsNull(afterDoorBack.Reward);
                        AssertSameDoors(run.Doors, afterDoorBack.Doors, "跨层恢复后下一层首门不重抽");
                        continue;
                    }
                }
                else if (room.Function == RoomFunction.Rest)
                {
                    Assert.AreEqual(1, run.Doors.Count);
                    Assert.AreEqual(RoomFunction.Boss, run.Doors[0].Function);
                    if (run.CanUseRestPoint)
                    {
                        run.UseRestPoint();
                        Assert.IsFalse(run.CanUseRestPoint);
                        CrossingCheckpoint used = Save(run);
                        RunState usedBack = Restore(used);
                        Assert.IsFalse(usedBack.CanUseRestPoint, "休整恢复点已用状态往返保持");
                        AssertSameDoors(run.Doors, usedBack.Doors, "休整后首领门不重抽");
                    }
                }

                if (run.IsEnded) break;
                Assert.That(run.Doors.Count, Is.GreaterThan(0), "未结束必有可走的门");
                if (run.Reward != null) ClaimOffer(run);
                run.EnterDoor(0);
            }

            Assert.AreEqual(RunOutcome.Victory, run.Outcome);
            Assert.AreEqual(5, run.CurrentRoom.Layer);
            Assert.Greater(restoredRooms, 30, "五层所有房间都走过断点往返");
            Assert.Throws<InvalidOperationException>(() => Save(run), "已结束局不能再写续玩断点");
        }

        [Test]
        public void 战斗未清回房初_恢复回到房入口并回滚生命弹匣计时与击杀()
        {
            RunState run = Start(77UL);
            run.EnterDoor(0);
            Assert.AreEqual(RunPhase.InRoom, run.Phase);
            string plan = run.CurrentRoom.ToString();
            CrossingCheckpoint entry = Save(run);

            WeaponInstance gun = run.Build.Weapons.Slots[1];
            Assert.IsNotNull(gun.Gun);
            int ammoBefore = gun.Gun.Magazine.Remaining;
            float healthBefore = run.Build.Player.Health;
            float elapsedBefore = run.ElapsedSeconds;
            int killsBefore = run.Kills;
            Assert.AreEqual(0, killsBefore);

            // 模拟战斗未清时受伤、开火、耗时与击杀。
            run.Build.Player.SetHealth(23f);
            Assert.IsTrue(gun.Gun.Magazine.TryFire());
            Assert.That(gun.Gun.Magazine.Remaining, Is.LessThan(ammoBefore));
            run.Tick(12.5f);
            var enemy = run.Build.Context.CreateUnit("test.enemy", Faction.Enemy, 10f);
            run.Build.Context.Bus.Publish(new UnitKilledEvent(enemy, run.Build.Player, null));
            run.Build.EnemiesAlive = true;
            Assert.AreEqual(1, run.Kills);

            RunState restored = Restore(entry);
            Assert.AreEqual(plan, restored.CurrentRoom.ToString());
            Assert.AreEqual(RunPhase.InRoom, restored.Phase);
            Assert.AreEqual(0, restored.Doors.Count, "战斗未清回到房初时门仍关闭");
            Assert.AreEqual(healthBefore, restored.Build.Player.Health, 1e-4f, "生命回滚到房初");
            Assert.AreEqual(ammoBefore, restored.Build.Weapons.Slots[1].Gun.Magazine.Remaining, "弹匣回滚到房初");
            Assert.AreEqual(elapsedBefore, restored.ElapsedSeconds, 1e-4f, "局时回滚到房初");
            Assert.AreEqual(killsBefore, restored.Kills, "击杀不累计");
            Assert.IsFalse(restored.Build.EnemiesAlive, "旧敌人存活标记清除");
        }

        [Test]
        public void 层过渡与跨层退出_构筑弹匣生命币保留_首领奖励已确认后不再出现()
        {
            RunState run = Start(101UL);
            AdvanceToBoss(run, 1);
            Assert.AreEqual(1, run.CurrentRoom.Layer);
            Assert.AreEqual(RoomFunction.Boss, run.CurrentRoom.Function);

            // 带伤、已装模组、未满弹匣进首领房。
            WeaponInstance gun = run.Build.Weapons.Slots[1];
            Assert.IsTrue(gun.Gun.Magazine.TryFire());
            int ammo = gun.Gun.Magazine.Remaining;
            Assert.IsTrue(run.Build.AcquireMod(_content.Mods.Get("mod.pierce")).Succeeded);
            ModInstance mod = run.Build.Mods.Reserve[0];
            Assert.AreEqual(ModChangeResult.Ok, run.Build.Mods.Install(mod, gun, 0));
            run.Build.Player.SetHealth(63f);
            var trade = new TradeLedger { Coins = 42, Rerolls = 1, Income = { "coin:L1-r1-d0" }, Sold = { "L1-r0/Market/Relic" } };
            run.CompleteRoom();
            Assert.IsFalse(run.IsEnded);
            Assert.IsNotNull(run.Reward, "前四层首领清房后发奖励");
            Assert.AreNotEqual(HardRewardBonus.None, run.Reward.Bonus);
            Assert.AreEqual(1, run.Doors.Count);
            Assert.AreEqual(RoomFunction.Start, run.Doors[0].Function);
            Assert.AreEqual(2, run.Doors[0].Layer);

            CrossingCheckpoint stopped = Save(run, "layer1-boss", trade);
            RunState stoppedBack = Restore(stopped);
            Assert.AreEqual(run.CurrentRoom.Layer, stoppedBack.CurrentRoom.Layer);
            Assert.AreEqual(RunPhase.RoomCleared, stoppedBack.Phase);
            AssertSameReward(run.Reward, stoppedBack.Reward, "首领奖励未重抽");
            AssertSameDoors(run.Doors, stoppedBack.Doors, "过层门未重抽");
            CrossingCheckpoint stoppedDecoded = Decode(stopped);
            Assert.AreEqual(42, stoppedDecoded.Trade.Coins);
            Assert.AreEqual(63f, stoppedBack.Build.Player.Health, 1e-4f);
            Assert.AreEqual(ammo, stoppedBack.Build.Weapons.Slots[1].Gun.Magazine.Remaining);
            Assert.AreEqual("mod.pierce", stoppedBack.Build.Weapons.Slots[1].GetMod(0).Def.Id);
            Assert.AreEqual("L1-r0/Market/Relic", stoppedDecoded.Trade.Sold[0]);

            // 确认领取部分首领奖励后过层:进入第二层起点,保留构筑/弹匣/生命/币,奖励不再出现。
            ClaimOffer(run);
            CrossingCheckpoint beforeDoor = Save(run, "layer1-boss-claimed", trade);
            run.EnterDoor(0);
            Assert.AreEqual(2, run.CurrentRoom.Layer);
            Assert.AreEqual(RoomFunction.Start, run.CurrentRoom.Function);
            Assert.IsNull(run.Reward);
            CrossingCheckpoint layer2Start = Save(run, "layer2-start", trade);
            RunState layer2Back = Restore(layer2Start);
            Assert.AreEqual(2, layer2Back.CurrentRoom.Layer);
            Assert.AreEqual(RoomFunction.Start, layer2Back.CurrentRoom.Function);
            Assert.IsNull(layer2Back.Reward, "已确认的首领奖励过层后不再出现");
            AssertSameDoors(run.Doors, layer2Back.Doors, "下一层首门不重抽");
            Assert.AreEqual(1, layer2Back.Doors.Count);
            Assert.AreEqual(2, layer2Back.Doors[0].Layer);
            Assert.AreEqual(63f, layer2Back.Build.Player.Health, 1e-4f);
            Assert.AreEqual(ammo, layer2Back.Build.Weapons.Slots[1].Gun.Magazine.Remaining);
            Assert.AreEqual("mod.pierce", layer2Back.Build.Weapons.Slots[1].GetMod(0).Def.Id);
            Assert.AreEqual(42, Decode(layer2Start).Trade.Coins);
            Assert.IsFalse(layer2Back.Build.EnemiesAlive, "上一层敌人与临时状态清空");

            // 跨层后进首战并保存退出:恢复仍在同层同房入口(战斗未清回房初)。
            RunState combat = layer2Back;
            RoomPlan next = combat.EnterDoor(0);
            Assert.AreEqual(2, next.Layer);
            Assert.AreEqual(RunPhase.InRoom, combat.Phase);
            CrossingCheckpoint layer2Combat = Save(combat, "layer2-combat", trade);
            RunState combatBack = Restore(layer2Combat);
            Assert.AreEqual(2, combatBack.CurrentRoom.Layer);
            Assert.AreEqual(next.ToString(), combatBack.CurrentRoom.ToString());
            Assert.AreEqual(RunPhase.InRoom, combatBack.Phase);
            Assert.AreEqual(0, combatBack.Doors.Count);
            Assert.AreEqual(63f, combatBack.Build.Player.Health, 1e-4f);
            Assert.AreEqual(ammo, combatBack.Build.Weapons.Slots[1].Gun.Magazine.Remaining);
            Assert.AreEqual(42, Decode(layer2Combat).Trade.Coins);

            // 另一局明确跳过首领奖励再进下一层,恢复后奖励同样不再出现。
            RunState skipped = Start(101UL);
            AdvanceToBoss(skipped, 1);
            float skippedHealth = skipped.Build.Player.Health;
            skipped.CompleteRoom();
            Assert.IsNotNull(skipped.Reward);
            skipped.Reward.Skip();
            skipped.EnterDoor(0);
            CrossingCheckpoint skippedStart = Save(skipped, "layer2-skipped");
            RunState skippedBack = Restore(skippedStart);
            Assert.AreEqual(2, skippedBack.CurrentRoom.Layer);
            Assert.IsNull(skippedBack.Reward, "放弃的首领奖励不因恢复重新出现");
            Assert.AreEqual(skippedHealth, skippedBack.Build.Player.Health, 1e-4f);
            Assert.AreEqual(1, skippedBack.Doors.Count);
        }

        [Test]
        public void 重掷替换待确认与确认_购买领奖节点往返保留已确认状态()
        {
            // 找一个首门为模组奖励的种子，覆盖奖励候选、重掷与替换确认节点。
            RunState run = null;
            for (ulong seed = 1; seed <= 200 && run == null; seed++)
            {
                RunState probe = Start(seed);
                if (probe.Doors[0].Reward == RewardCategory.Mod) run = probe;
            }

            Assert.IsNotNull(run, "应能通过合法种子得到模组奖励节点");
            run.EnterDoor(0);
            run.CompleteRoom();
            Assert.AreEqual(RewardCategory.Mod, run.Reward.Category);
            CrossingCheckpoint unselected = Save(run);
            RunState unselectedBack = Restore(unselected);
            AssertSameReward(run.Reward, unselectedBack.Reward, "未选奖励恢复同一组候选");
            AssertSameDoors(run.Doors, unselectedBack.Doors, "未选奖励恢复不重抽门");

            // 重掷:旧组封存、新组扣一次重掷次数,恢复后保留新组与账本,不回到旧组。
            var ledger = new TradeLedger { Coins = 9, Rerolls = 1 };
            var market = new RunMarket(run.Build, () => true, _ => true, ledger);
            var stream = run.Random.CreateStream("redraw", run.CurrentRoom.RoomIndex, 0);
            RewardOffer oldOffer = run.Reward;
            Assert.IsTrue(market.TryRedrawMods("op-redraw-1", oldOffer, stream, out RewardOffer next), "重掷应生成完整新组");
            Assert.IsTrue(run.ReplaceReward(next));
            CrossingCheckpoint rerolled = Save(run, "rerolled", market.Capture());
            RunState rerolledBack = Restore(rerolled);
            AssertSameReward(run.Reward, rerolledBack.Reward, "重掷后新组保持");
            CrossingCheckpoint rerolledDecoded = Decode(rerolled);
            Assert.AreEqual(0, rerolledDecoded.Trade.Rerolls, "重掷次数扣一次");
            CollectionAssert.Contains(rerolledDecoded.Trade.Redraws, "op-redraw-1");
            CollectionAssert.AreEquivalent(run.Reward.Candidates.Select(c => c.Def.Id), rerolledBack.Reward.Candidates.Select(c => c.Def.Id));
            Assert.IsFalse(rerolledBack.Reward.IsSkipped, "新组未解决");

            // 替换确认:填满模组储备后选奖励进入待决定,断点恢复后未确认不扣物品,确认后落盘。
            RunState pendingRun = null;
            for (ulong seed = 1; seed <= 200 && pendingRun == null; seed++)
            {
                RunState probe = Start(seed);
                if (probe.Doors[0].Reward != RewardCategory.Mod) continue;
                pendingRun = probe;
                pendingRun.EnterDoor(0);
                pendingRun.CompleteRoom();
            }

            Assert.IsNotNull(pendingRun);
            while (!pendingRun.Build.Mods.IsReserveFull)
            {
                Assert.IsTrue(pendingRun.Build.AcquireMod(_content.Mods.Get("mod.pierce")).Succeeded);
            }

            int ownedBefore = pendingRun.Build.Mods.GetAll().Count;
            AcquireResult taken = pendingRun.Reward.Take(0);
            Assert.AreEqual(AcquireStatus.NeedsDecision, taken.Status, "满储备选择新模组需要替换/装槽决定");
            CrossingCheckpoint pendingCheckpoint = Save(pendingRun, "pending-replace");
            RunState cancelled = Restore(pendingCheckpoint);
            Assert.IsNotNull(cancelled.Reward.Pending, "待确认状态被恢复");
            Assert.AreEqual(0, cancelled.Reward.PicksTaken);
            Assert.AreEqual(ownedBefore, cancelled.Build.Mods.GetAll().Count, "未确认不改变构筑");
            string pendingDefId = cancelled.Reward.Pending.Def.Id;
            cancelled.Reward.CancelPending();
            Assert.IsFalse(cancelled.Reward.Candidates[0].IsTaken);
            Assert.AreEqual(AcquireStatus.NeedsDecision, cancelled.Reward.Take(0).Status, "取消后可重新选择");
            Assert.AreEqual(pendingDefId, cancelled.Reward.Pending.Def.Id);

            RunState confirmed = Restore(pendingCheckpoint);
            AcquireResult resolved = confirmed.Reward.ResolveReplace(confirmed.Reward.Pending.Candidates[0]);
            Assert.IsTrue(resolved.Succeeded, "确认替换成功");
            Assert.AreEqual(1, confirmed.Reward.PicksTaken);
            Assert.IsNull(confirmed.Reward.Pending);
            Assert.IsTrue(confirmed.Reward.Candidates[0].IsTaken);
            Assert.IsTrue(confirmed.Build.Mods.GetAll().Any(m => m.Def.Id == pendingDefId), "确认后的物品在构筑里");
            CrossingCheckpoint confirmedCheckpoint = Save(confirmed, "confirmed-replace");
            RunState confirmedBack = Restore(confirmedCheckpoint);
            Assert.AreEqual(1, confirmedBack.Reward.PicksTaken, "确认结果保留");
            Assert.IsNull(confirmedBack.Reward.Pending);
            Assert.IsTrue(confirmedBack.Reward.Candidates[0].IsTaken);
            Assert.IsTrue(confirmedBack.Build.Mods.GetAll().Any(m => m.Def.Id == pendingDefId));
            Assert.Throws<InvalidOperationException>(() => confirmedBack.Reward.Take(0));

            // 购买节点:账本扣款/已售记录与构筑新物品一起恢复,不重复扣款或丢物。
            RunState shopRun = Start(31UL);
            shopRun.EnterDoor(0);
            shopRun.CompleteRoom();
            var boughtTrade = new TradeLedger { Coins = 17, Rerolls = 2, Income = { "coin:L1-r1-d0" }, Sold = { "L1-r1/Market/Mod" }, Declined = { "L1-r1/InkStall" } };
            int relicsBefore = shopRun.Build.Relics.Items.Count;
            AcquireResult bought = shopRun.Build.AcquireRelic(_content.Relics.Items[0]);
            if (bought.Status == AcquireStatus.NeedsDecision)
            {
                Assert.IsTrue(shopRun.Build.Relics.Items.Count >= _content.Build.Relics.CarryLimit);
            }
            else
            {
                Assert.IsTrue(bought.Succeeded);
                Assert.AreEqual(relicsBefore + 1, shopRun.Build.Relics.Items.Count);
            }

            CrossingCheckpoint purchase = Save(shopRun, "purchase", boughtTrade);
            RunState purchaseBack = Restore(purchase);
            CrossingCheckpoint purchaseDecoded = Decode(purchase);
            Assert.AreEqual(17, purchaseDecoded.Trade.Coins, "已成交扣款保留且不重复扣");
            Assert.AreEqual(2, purchaseDecoded.Trade.Rerolls);
            CollectionAssert.Contains(purchaseDecoded.Trade.Sold, "L1-r1/Market/Mod");
            CollectionAssert.Contains(purchaseDecoded.Trade.Declined, "L1-r1/InkStall");
            Assert.AreEqual(shopRun.Build.Relics.Items.Count, purchaseBack.Build.Relics.Items.Count, "已购物品保留");
            AssertSameDoors(shopRun.Doors, purchaseBack.Doors, "购买后门不重抽");
        }

        [Test]
        public void 被锁世界随断点冻结_恢复后各节点仍不抽取该世界()
        {
            var locked = new[] { "world.ukiyo" };
            RunState run = RunState.StartJourney(_content, 20261218UL, RunFixtures.EmptyBuild(_content).Build, false, locked);
            Assert.IsFalse(run.IsWorldEligible("world.ukiyo"));

            CrossingCheckpoint initial = Save(run, "journey-locked");
            RunState restored = Restore(initial);
            Assert.IsFalse(restored.IsWorldEligible("world.ukiyo"), "恢复后冻结的被锁世界仍生效");
            CollectionAssert.Contains(restored.LockedWorlds, "world.ukiyo");

            CrossingCheckpoint layer5Start = null;
            int guard = 0;
            while (!restored.IsEnded && guard++ < 90)
            {
                Assert.AreNotEqual("world.ukiyo", restored.CurrentRoom.WorldId, "被锁世界不得进入房间与编组");
                foreach (RoomPlan door in restored.Doors)
                    Assert.AreNotEqual("world.ukiyo", door.WorldId, "被锁世界不得进入门牌");
                if (restored.CurrentRoom.Layer == 5 && restored.CurrentRoom.Function == RoomFunction.Start && layer5Start == null)
                {
                    layer5Start = Save(restored, "journey-locked-layer5");
                    restored = Restore(layer5Start);
                    Assert.IsFalse(restored.IsWorldEligible("world.ukiyo"), "过渡到第 5 层后被锁世界仍冻结");
                    CollectionAssert.Contains(restored.LockedWorlds, "world.ukiyo");
                    continue;
                }

                if (restored.CurrentRoom.HasEnemies) restored.CompleteRoom();
                else if (restored.CurrentRoom.Function == RoomFunction.Rest && restored.CanUseRestPoint) restored.UseRestPoint();
                if (restored.IsEnded) break;
                if (restored.Reward != null) restored.Reward.Skip();
                if (restored.Doors.Count > 0) restored.EnterDoor(0);
                else break;
            }

            Assert.IsNotNull(layer5Start, "锁定浮世绘仍应能走到第 5 层起点");
            Assert.AreEqual(RunOutcome.Victory, restored.Outcome);
            Assert.AreEqual(5, restored.CurrentRoom.Layer);
            Assert.IsFalse(restored.History.Any(h => h.WorldId == "world.ukiyo"));
            Assert.IsFalse(restored.DoorHistory.SelectMany(d => d).Any(d => d.WorldId == "world.ukiyo"));
        }

        [Test]
        public void 固定难度断点往返保留模式与总层数_错误配置恢复拒绝且不污染原进度()
        {
            RunState fixedRun = Start(404UL, true);
            CrossingCheckpoint checkpoint = Save(fixedRun, "fixed");
            RunState restored = Restore(checkpoint);
            Assert.IsTrue(restored.IsFullJourney);
            Assert.IsTrue(restored.FixedDifficulty, "固定难度模式随断点恢复");
            Assert.AreEqual(5, restored.TotalLayers);
            Assert.AreEqual(fixedRun.FixedDifficulty, restored.FixedDifficulty);
            foreach (RoomPlan door in restored.Doors)
            {
                if (door.Encounter != null && door.Function != RoomFunction.Boss)
                    Assert.AreEqual(door.Encounter.BaseBudget, door.Encounter.Budget, 1e-4f);
            }

            // 非法内容配置恢复必须抛错且不改动原进度。
            fixedRun.EnterDoor(0);
            fixedRun.Tick(3f);
            CrossingCheckpoint valid = Save(fixedRun, "valid");
            string roomBefore = fixedRun.CurrentRoom.ToString();
            float timeBefore = fixedRun.ElapsedSeconds;
            var missingRewards = RunFixtures.LoadWithRun(root => root.Remove("rewards")).Database;
            Assert.Throws<InvalidOperationException>(() => valid.Restore(missingRewards, RunFixtures.EmptyBuild(missingRewards).Build));
            var partial = ContentLoader.Load(TestData.RealSource()).ThrowIfInvalid().Database;
            Assert.Throws<ArgumentException>(() => valid.Restore(partial, RunFixtures.EmptyBuild(_content).Build));
            Assert.AreEqual(roomBefore, fixedRun.CurrentRoom.ToString(), "失败恢复不改原局房间");
            Assert.AreEqual(timeBefore, fixedRun.ElapsedSeconds, 1e-4f, "失败恢复不改原局计时");
            Assert.AreEqual(RunPhase.InRoom, fixedRun.Phase);
            fixedRun.CompleteRoom();
            Assert.AreEqual(RunPhase.RoomCleared, fixedRun.Phase);
            Assert.That(fixedRun.Doors.Count, Is.GreaterThan(0));
        }
    }

    internal static class FullJourneyCheckpointTestExtensions
    {
        public static int RoomIndex(this RunState run)
        {
            return run.CurrentRoom.RoomIndex;
        }
    }
}
