using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Randomness;
using Shards.Core.Run;
using Shards.Core.Trading;
using Shards.Core.Tests.Build;
using Shards.Core.Tests.Run;

namespace Shards.Core.Tests.Trading
{
    public sealed class RunMarketTests
    {
        private static readonly string[] ReserveMods =
        {
            "mod.split", "mod.pierce", "mod.ember_core", "mod.frost_pattern"
        };

        private static BuildHarness Build() => RunFixtures.StartingBuild();

        private static void FillReserve(BuildHarness harness)
        {
            int limit = harness.Build.Mods.ReserveLimit;
            Assert.That(limit, Is.LessThanOrEqualTo(ReserveMods.Length), "前提:正式表的模组足够填满储备。");
            for (int i = 0; i < limit; i++) harness.GiveMod(ReserveMods[i]);
            Assert.That(harness.Build.Mods.IsReserveFull, Is.True);
            Assert.That(harness.Build.Mods.GetAll(), Has.None.Matches<ModInstance>(m => m.Def.Id == "mod.lightweight"),
                "前提:储备里没有待售的同款模组。");
        }

        private static RewardOffer ModOffer(BuildHarness harness, ulong seed, int room = 1,
            RewardRoomTier tier = RewardRoomTier.Normal, HardRewardBonus bonus = HardRewardBonus.None)
        {
            return RewardGenerator.Generate(harness.Build, RewardCategory.Mod, tier, 1, bonus,
                RunFixtures.RewardStream(seed, room));
        }

        private static void AssertLegalRedraw(BuildHarness harness, RewardOffer oldOffer, RewardOffer next)
        {
            Assert.That(next, Is.Not.Null);
            Assert.That(next, Is.Not.SameAs(oldOffer));
            Assert.That(next.Category, Is.EqualTo(RewardCategory.Mod));
            Assert.That(next.RoomTier, Is.EqualTo(oldOffer.RoomTier));
            Assert.That(next.Floor, Is.EqualTo(oldOffer.Floor));
            Assert.That(next.Bonus, Is.EqualTo(oldOffer.Bonus));
            Assert.That(next.PicksAllowed, Is.EqualTo(oldOffer.PicksAllowed));
            Assert.That(next.PicksTaken, Is.Zero);
            Assert.That(next.Candidates, Has.Count.EqualTo(harness.Build.Content.Run.Rewards.Choices));

            var pool = RewardGenerator.Eligible(harness.Build, RewardCategory.Mod).Cast<ModDef>().ToList();
            var oldIds = new HashSet<string>(oldOffer.Candidates.Select(c => c.Def.Id));
            var ids = new HashSet<string>();
            foreach (RewardCandidate candidate in next.Candidates)
            {
                Assert.That(candidate.Kind, Is.EqualTo(ItemKind.Mod));
                var mod = candidate.Def as ModDef;
                Assert.That(mod, Is.Not.Null);
                Assert.That(pool.Contains(mod), Is.True, "新组只能来自正式合法池:" + mod.Id);
                Assert.That(oldIds.Contains(mod.Id), Is.False, "新组必须整组换新:" + mod.Id);
                Assert.That(ids.Add(mod.Id), Is.True, "同组内不能重复:" + mod.Id);
                Assert.That(candidate.Rarity, Is.EqualTo(mod.Rarity ?? Rarity.Common));
            }
        }

        [Test]
        public void Market_AllFiveGoods_TradeOnce_RepeatInputIsSold_AndReentryCannotChargeAgain()
        {
            BuildHarness harness = Build();
            int heals = 0;
            float healed = 0f;
            object healSource = null;
            harness.Bus.Subscribe<UnitHealedEvent>(evt =>
            {
                heals++;
                healed = evt.Amount;
                healSource = evt.Source;
            });
            harness.Player.SetHealth(70f);
            var market = new RunMarket(harness.Build, () => true);
            Assert.That(market.Credit("funds", 58), Is.True);
            TradeVisit visit = market.Open("room-market", TradeSite.Market);
            Assert.That(visit, Is.Not.Null);
            Assert.That(market.Open("room-market", TradeSite.Market), Is.SameAs(visit), "同房间同摊位重开应回到同一次交互。");
            Assert.That(visit.Lines.Select(line => line.Kind),
                Is.EqualTo(new[] { Goods.Heal, Goods.Mod, Goods.Reroll, Goods.Relic, Goods.Weapon }));
            Assert.That(visit.Lines.Select(line => line.Price), Is.EqualTo(new[] { 6, 10, 12, 14, 16 }));
            Assert.That(visit.Lines.All(line => visit.Check(line) == TradeResult.Ready), Is.True);

            TradeLine heal = visit.Lines.Single(line => line.Kind == Goods.Heal);
            Assert.That(visit.Confirm(heal), Is.EqualTo(TradeResult.Bought));
            Assert.That(harness.Player.Health, Is.EqualTo(90f));
            Assert.That(visit.LastHeal, Is.EqualTo(20f));
            Assert.That(market.Coins, Is.EqualTo(52));
            Assert.That(heals, Is.EqualTo(1));
            Assert.That(healed, Is.EqualTo(20f));
            Assert.That(healSource, Is.SameAs(visit));
            Assert.That(visit.Confirm(heal), Is.EqualTo(TradeResult.Sold));
            Assert.That(market.Coins, Is.EqualTo(52));
            Assert.That(heals, Is.EqualTo(1));

            TradeLine mod = visit.Lines.Single(line => line.Kind == Goods.Mod);
            Assert.That(visit.Confirm(mod), Is.EqualTo(TradeResult.Bought));
            Assert.That(market.Coins, Is.EqualTo(42));
            Assert.That(harness.Build.Mods.GetAll().Count, Is.EqualTo(1));
            Assert.That(visit.Confirm(mod), Is.EqualTo(TradeResult.Sold));
            Assert.That(market.Coins, Is.EqualTo(42));
            Assert.That(harness.Build.Mods.GetAll().Count, Is.EqualTo(1));

            TradeLine reroll = visit.Lines.Single(line => line.Kind == Goods.Reroll);
            Assert.That(visit.Confirm(reroll), Is.EqualTo(TradeResult.Bought));
            Assert.That(market.Coins, Is.EqualTo(30));
            Assert.That(market.Rerolls, Is.EqualTo(1));
            Assert.That(visit.Confirm(reroll), Is.EqualTo(TradeResult.Sold));
            Assert.That(market.Coins, Is.EqualTo(30));
            Assert.That(market.Rerolls, Is.EqualTo(1));

            TradeLine relic = visit.Lines.Single(line => line.Kind == Goods.Relic);
            Assert.That(visit.Confirm(relic), Is.EqualTo(TradeResult.Bought));
            Assert.That(market.Coins, Is.EqualTo(16));
            Assert.That(harness.Build.Relics.Has("relic.sewing_kit"), Is.True);
            Assert.That(visit.Confirm(relic), Is.EqualTo(TradeResult.Sold));
            Assert.That(market.Coins, Is.EqualTo(16));
            Assert.That(harness.Build.Relics.Items.Count, Is.EqualTo(1));

            TradeLine weapon = visit.Lines.Single(line => line.Kind == Goods.Weapon);
            Assert.That(visit.Confirm(weapon), Is.EqualTo(TradeResult.ChooseSlot));
            Assert.That(market.Coins, Is.EqualTo(16));
            Assert.That(visit.Confirm(weapon), Is.EqualTo(TradeResult.ChooseSlot));
            Assert.That(market.Coins, Is.EqualTo(16));
            Assert.That(visit.Replace(harness.Build.Weapons.Slots[0]), Is.EqualTo(TradeResult.Bought));
            Assert.That(market.Coins, Is.Zero);
            Assert.That(harness.Build.Weapons.GetCarried().Any(w => w.Def.Id == "weapon.rapier" && w.Quality == Rarity.Rare),
                Is.True);
            Assert.That(visit.Confirm(weapon), Is.EqualTo(TradeResult.Sold));
            Assert.That(market.Coins, Is.Zero);
            Assert.That(visit.Lines.All(visit.IsSold), Is.True);

            visit.Close();
            TradeVisit reentered = market.Open("room-market", TradeSite.Market);
            Assert.That(reentered, Is.Not.SameAs(visit));
            Assert.That(reentered.Lines.All(line => reentered.Check(line) == TradeResult.Sold), Is.True);
            Assert.That(reentered.Confirm(reentered.Lines.Single(line => line.Kind == Goods.Mod)), Is.EqualTo(TradeResult.Sold));
            Assert.That(reentered.Confirm(reentered.Lines.Single(line => line.Kind == Goods.Reroll)), Is.EqualTo(TradeResult.Sold));
            Assert.That(market.Coins, Is.Zero);
            Assert.That(market.Rerolls, Is.EqualTo(1));
            Assert.That(harness.Build.Mods.GetAll().Count, Is.EqualTo(1));
            Assert.That(heals, Is.EqualTo(1));
        }

        [Test]
        public void Market_FullReserve_ModCancelThenInstall_DoesNotChargeUntilResolved()
        {
            BuildHarness harness = Build();
            FillReserve(harness);
            var market = new RunMarket(harness.Build, () => true);
            Assert.That(market.Credit("funds", 10), Is.True);
            TradeVisit visit = market.Open("room-full-install", TradeSite.Market);
            TradeLine line = visit.Lines.Single(entry => entry.Kind == Goods.Mod);

            Assert.That(visit.Confirm(line), Is.EqualTo(TradeResult.ChooseSlot));
            Assert.That(market.Coins, Is.EqualTo(10));
            Assert.That(harness.Build.Mods.GetAll().Count, Is.EqualTo(harness.Build.Mods.ReserveLimit));
            Assert.That(visit.Waiting, Is.SameAs(line));
            Assert.That(visit.Slots, Is.Not.Empty);
            Assert.That(visit.Replacements.Count, Is.EqualTo(harness.Build.Mods.ReserveLimit));
            Assert.That(visit.IsSold(line), Is.False);
            Assert.That(visit.Confirm(line), Is.EqualTo(TradeResult.ChooseSlot));
            Assert.That(market.Coins, Is.EqualTo(10));

            visit.Cancel();
            Assert.That(visit.Waiting, Is.Null);
            Assert.That(visit.Slots, Is.Empty);
            Assert.That(visit.Replacements, Is.Empty);
            Assert.That(visit.IsSold(line), Is.False);
            Assert.That(market.Coins, Is.EqualTo(10));
            Assert.That(harness.Build.Mods.GetAll().Count, Is.EqualTo(harness.Build.Mods.ReserveLimit));

            Assert.That(visit.Confirm(line), Is.EqualTo(TradeResult.ChooseSlot));
            ModSlotRef slot = visit.Slots[0];
            Assert.That(visit.Install(slot), Is.EqualTo(TradeResult.Bought));
            Assert.That(market.Coins, Is.Zero);
            Assert.That(harness.Build.Mods.GetAll().Count, Is.EqualTo(harness.Build.Mods.ReserveLimit + 1));
            Assert.That(slot.Weapon.GetMod(slot.Slot), Is.Not.Null);
            Assert.That(slot.Weapon.GetMod(slot.Slot).Def.Id, Is.EqualTo("mod.lightweight"));
            Assert.That(visit.IsSold(line), Is.True);
            Assert.That(visit.Waiting, Is.Null);
            Assert.That(visit.Confirm(line), Is.EqualTo(TradeResult.Sold));
            Assert.That(market.Coins, Is.Zero);
            Assert.That(harness.Build.Mods.GetAll().Count, Is.EqualTo(harness.Build.Mods.ReserveLimit + 1));
        }

        [Test]
        public void Market_FullReserve_ModReplace_ChargesOnceAndSwapsChosenMod()
        {
            BuildHarness harness = Build();
            FillReserve(harness);
            ModInstance chosen = harness.Build.Mods.Reserve[0];
            var market = new RunMarket(harness.Build, () => true);
            Assert.That(market.Credit("funds", 10), Is.True);
            TradeVisit visit = market.Open("room-full-replace", TradeSite.Market);
            TradeLine line = visit.Lines.Single(entry => entry.Kind == Goods.Mod);
            Assert.That(visit.Confirm(line), Is.EqualTo(TradeResult.ChooseSlot));
            Assert.That(visit.Replacements.Cast<object>().Contains(chosen), Is.True);
            Assert.That(visit.Replace(chosen), Is.EqualTo(TradeResult.Bought));
            Assert.That(market.Coins, Is.Zero);
            Assert.That(harness.Build.Mods.GetAll().Count, Is.EqualTo(harness.Build.Mods.ReserveLimit));
            Assert.That(harness.Build.Mods.GetAll(), Has.No.Member(chosen));
            Assert.That(harness.Build.Mods.GetAll().Any(m => m.Def.Id == "mod.lightweight"), Is.True);
            Assert.That(visit.IsSold(line), Is.True);
            Assert.That(visit.Confirm(line), Is.EqualTo(TradeResult.Sold));
            Assert.That(market.Coins, Is.Zero);
        }

        [Test]
        public void Market_InsufficientFundsAndFullHealth_AreSideEffectFree()
        {
            BuildHarness harness = Build();
            harness.Player.SetHealth(70f);
            int heals = 0;
            harness.Bus.Subscribe<UnitHealedEvent>(_ => heals++);
            var market = new RunMarket(harness.Build, () => true);
            Assert.That(market.Credit("poor", 5), Is.True);
            TradeVisit visit = market.Open("room-short", TradeSite.Market);
            foreach (TradeLine line in visit.Lines)
            {
                Assert.That(visit.Check(line), Is.EqualTo(TradeResult.Short), line.Kind.ToString());
                Assert.That(visit.Confirm(line), Is.EqualTo(TradeResult.Short), line.Kind.ToString());
                Assert.That(visit.IsSold(line), Is.False);
            }

            Assert.That(market.Coins, Is.EqualTo(5));
            Assert.That(harness.Player.Health, Is.EqualTo(70f));
            Assert.That(heals, Is.Zero);
            Assert.That(harness.Build.Mods.GetAll(), Is.Empty);
            Assert.That(harness.Build.Relics.Items, Is.Empty);

            BuildHarness full = Build();
            int fullHeals = 0;
            full.Bus.Subscribe<UnitHealedEvent>(_ => fullHeals++);
            var fullMarket = new RunMarket(full.Build, () => true);
            Assert.That(fullMarket.Credit("funds", 6), Is.True);
            TradeVisit fullVisit = fullMarket.Open("room-full-hp", TradeSite.Market);
            TradeLine heal = fullVisit.Lines.Single(line => line.Kind == Goods.Heal);
            Assert.That(fullVisit.Check(heal), Is.EqualTo(TradeResult.FullHealth));
            Assert.That(fullVisit.Confirm(heal), Is.EqualTo(TradeResult.FullHealth));
            Assert.That(fullMarket.Coins, Is.EqualTo(6));
            Assert.That(fullHeals, Is.Zero);
            Assert.That(fullVisit.IsSold(heal), Is.False);
        }

        [Test]
        public void InkStall_PaidHeal_UsesActualCappedAmount_AndLocksOnce()
        {
            BuildHarness harness = Build();
            harness.Player.SetHealth(63f);
            int heals = 0;
            float healed = 0f;
            object source = null;
            harness.Bus.Subscribe<UnitHealedEvent>(evt =>
            {
                heals++;
                healed = evt.Amount;
                source = evt.Source;
            });
            var market = new RunMarket(harness.Build, () => true);
            Assert.That(market.Credit("funds", 12), Is.True);
            TradeVisit visit = market.Open("room-ink-heal", TradeSite.InkStall);
            Assert.That(visit, Is.Not.Null);
            Assert.That(visit.Lines.Select(line => line.Kind), Is.EqualTo(new[] { Goods.Heal, Goods.Reroll }));
            Assert.That(visit.Lines.Select(line => line.Price), Is.EqualTo(new[] { 8, 12 }));
            TradeLine heal = visit.Lines[0];
            TradeLine copy = visit.Lines[1];

            Assert.That(visit.Confirm(heal), Is.EqualTo(TradeResult.Bought));
            Assert.That(harness.Player.Health, Is.EqualTo(83f));
            Assert.That(visit.LastHeal, Is.EqualTo(20f));
            Assert.That(market.Coins, Is.EqualTo(4));
            Assert.That(heals, Is.EqualTo(1));
            Assert.That(healed, Is.EqualTo(20f));
            Assert.That(source, Is.SameAs(visit));
            Assert.That(visit.PaidClue, Is.True);
            Assert.That(visit.Settled, Is.True);
            Assert.That(visit.Check(heal), Is.EqualTo(TradeResult.Sold));
            Assert.That(visit.Check(copy), Is.EqualTo(TradeResult.Sold));
            Assert.That(visit.Confirm(copy), Is.EqualTo(TradeResult.Sold));
            Assert.That(visit.Confirm(heal), Is.EqualTo(TradeResult.Sold));
            Assert.That(market.Coins, Is.EqualTo(4));
            Assert.That(heals, Is.EqualTo(1));

            visit.Close();
            TradeVisit reentered = market.Open("room-ink-heal", TradeSite.InkStall);
            Assert.That(reentered, Is.Not.SameAs(visit));
            Assert.That(reentered.Settled, Is.True);
            Assert.That(reentered.PaidClue, Is.True);
            Assert.That(reentered.Lines.All(line => reentered.Check(line) == TradeResult.Sold), Is.True);
            Assert.That(reentered.Confirm(reentered.Lines[1]), Is.EqualTo(TradeResult.Sold));
            Assert.That(market.Coins, Is.EqualTo(4));
            Assert.That(heals, Is.EqualTo(1));

            BuildHarness capped = Build();
            capped.Player.SetHealth(95f);
            float capHeal = 0f;
            capped.Bus.Subscribe<UnitHealedEvent>(evt => capHeal = evt.Amount);
            var capMarket = new RunMarket(capped.Build, () => true);
            Assert.That(capMarket.Credit("funds", 8), Is.True);
            TradeVisit capVisit = capMarket.Open("room-ink-cap", TradeSite.InkStall);
            Assert.That(capVisit.Confirm(capVisit.Lines[0]), Is.EqualTo(TradeResult.Bought));
            Assert.That(capped.Player.Health, Is.EqualTo(100f));
            Assert.That(capVisit.LastHeal, Is.EqualTo(5f));
            Assert.That(capHeal, Is.EqualTo(5f));
            Assert.That(capMarket.Coins, Is.Zero);
        }

        [Test]
        public void InkStall_PaidCopy_GrantsOneReroll_AndLocksSiblingService()
        {
            BuildHarness harness = Build();
            var market = new RunMarket(harness.Build, () => true);
            Assert.That(market.Credit("funds", 12), Is.True);
            TradeVisit visit = market.Open("room-ink-copy", TradeSite.InkStall);
            TradeLine heal = visit.Lines[0];
            TradeLine copy = visit.Lines[1];
            Assert.That(visit.Confirm(copy), Is.EqualTo(TradeResult.Bought));
            Assert.That(market.Coins, Is.Zero);
            Assert.That(market.Rerolls, Is.EqualTo(1));
            Assert.That(visit.PaidClue, Is.True);
            Assert.That(visit.Settled, Is.True);
            Assert.That(visit.Check(heal), Is.EqualTo(TradeResult.Sold));
            Assert.That(visit.Confirm(heal), Is.EqualTo(TradeResult.Sold));
            Assert.That(visit.Confirm(copy), Is.EqualTo(TradeResult.Sold));
            Assert.That(market.Rerolls, Is.EqualTo(1));
            Assert.That(market.Coins, Is.Zero);

            visit.Close();
            TradeVisit reentered = market.Open("room-ink-copy", TradeSite.InkStall);
            Assert.That(reentered.Settled, Is.True);
            Assert.That(reentered.PaidClue, Is.True);
            Assert.That(reentered.Confirm(reentered.Lines[1]), Is.EqualTo(TradeResult.Sold));
            Assert.That(market.Rerolls, Is.EqualTo(1));
        }

        [Test]
        public void InkStall_ShortOrFullHealth_DoesNotSettle_FreeLeaveDeclinesOnceWithoutClue()
        {
            BuildHarness shortHarness = Build();
            shortHarness.Player.SetHealth(60f);
            int shortHeals = 0;
            shortHarness.Bus.Subscribe<UnitHealedEvent>(_ => shortHeals++);
            var shortMarket = new RunMarket(shortHarness.Build, () => true);
            Assert.That(shortMarket.Credit("funds", 7), Is.True);
            TradeVisit shortVisit = shortMarket.Open("room-ink-short", TradeSite.InkStall);
            Assert.That(shortVisit.Check(shortVisit.Lines[0]), Is.EqualTo(TradeResult.Short));
            Assert.That(shortVisit.Confirm(shortVisit.Lines[0]), Is.EqualTo(TradeResult.Short));
            Assert.That(shortVisit.Settled, Is.False);
            Assert.That(shortVisit.PaidClue, Is.False);
            Assert.That(shortMarket.Coins, Is.EqualTo(7));
            Assert.That(shortHarness.Player.Health, Is.EqualTo(60f));
            Assert.That(shortHeals, Is.Zero);

            BuildHarness fullHarness = Build();
            int fullHeals = 0;
            fullHarness.Bus.Subscribe<UnitHealedEvent>(_ => fullHeals++);
            var fullMarket = new RunMarket(fullHarness.Build, () => true);
            Assert.That(fullMarket.Credit("funds", 8), Is.True);
            TradeVisit fullVisit = fullMarket.Open("room-ink-full", TradeSite.InkStall);
            Assert.That(fullVisit.Check(fullVisit.Lines[0]), Is.EqualTo(TradeResult.FullHealth));
            Assert.That(fullVisit.Confirm(fullVisit.Lines[0]), Is.EqualTo(TradeResult.FullHealth));
            Assert.That(fullVisit.Settled, Is.False);
            Assert.That(fullMarket.Coins, Is.EqualTo(8));
            Assert.That(fullHeals, Is.Zero);

            BuildHarness declineHarness = Build();
            declineHarness.Player.SetHealth(60f);
            int declineHeals = 0;
            declineHarness.Bus.Subscribe<UnitHealedEvent>(_ => declineHeals++);
            var declineMarket = new RunMarket(declineHarness.Build, () => true);
            Assert.That(declineMarket.Credit("funds", 8), Is.True);
            TradeVisit declineVisit = declineMarket.Open("room-ink-free", TradeSite.InkStall);
            declineVisit.Leave();
            Assert.That(declineVisit.Active, Is.False);
            Assert.That(declineVisit.Settled, Is.True);
            Assert.That(declineVisit.PaidClue, Is.False);
            Assert.That(declineMarket.Coins, Is.EqualTo(8));
            Assert.That(declineHarness.Player.Health, Is.EqualTo(60f));
            Assert.That(declineHeals, Is.Zero);
            TradeLedger ledger = declineMarket.Capture();
            Assert.That(ledger.Declined, Is.EqualTo(new[] { "room-ink-free" }));
            Assert.That(ledger.Sold, Is.Empty);

            TradeVisit reentered = declineMarket.Open("room-ink-free", TradeSite.InkStall);
            Assert.That(reentered, Is.Not.SameAs(declineVisit));
            Assert.That(reentered.Settled, Is.True);
            Assert.That(reentered.PaidClue, Is.False);
            Assert.That(reentered.Lines.All(line => reentered.Check(line) == TradeResult.Sold), Is.True);
            Assert.That(reentered.Confirm(reentered.Lines[0]), Is.EqualTo(TradeResult.Sold));
            reentered.Leave();
            Assert.That(declineMarket.Capture().Declined, Is.EqualTo(new[] { "room-ink-free" }));
            Assert.That(declineMarket.Coins, Is.EqualTo(8));
            Assert.That(declineHeals, Is.Zero);
        }

        [Test]
        public void Redraw_ConsumesOneReroll_ReplacesWholeGroupFromLegalPool_AndRejectsReplayedOperation()
        {
            BuildHarness harness = Build();
            var market = new RunMarket(harness.Build, () => true);
            Assert.That(market.Credit("room-a-reward", 12), Is.True);
            // 按摊位行成交两次重掷,模拟两个房间各买一次。
            var visitA = market.Open("room-a-market", TradeSite.Market);
            Assert.That(visitA.Confirm(visitA.Lines.Single(line => line.Kind == Goods.Reroll)), Is.EqualTo(TradeResult.Bought));
            Assert.That(market.Rerolls, Is.EqualTo(1));
            Assert.That(market.Credit("room-b-reward", 12), Is.True);
            var visitB = market.Open("room-b-market", TradeSite.Market);
            Assert.That(visitB.Confirm(visitB.Lines.Single(line => line.Kind == Goods.Reroll)), Is.EqualTo(TradeResult.Bought));
            Assert.That(market.Rerolls, Is.EqualTo(2));

            RewardOffer current = ModOffer(harness, 71, 3);
            RewardOffer next;
            Assert.That(market.TryRedrawMods("reward:71#1", current, RunFixtures.RewardStream(71, 4), out next), Is.True);
            Assert.That(market.Rerolls, Is.EqualTo(1));
            Assert.That(current.IsSkipped, Is.True);
            Assert.That(current.IsResolved, Is.True);
            AssertLegalRedraw(harness, current, next);

            RewardOffer rejected;
            Assert.That(market.TryRedrawMods("reward:71#1", next, RunFixtures.RewardStream(71, 5), out rejected), Is.False);
            Assert.That(rejected, Is.SameAs(next));
            Assert.That(next.IsSkipped, Is.False);
            Assert.That(market.Rerolls, Is.EqualTo(1));

            RewardOffer third;
            Assert.That(market.TryRedrawMods("reward:71#2", next, RunFixtures.RewardStream(71, 6), out third), Is.True);
            Assert.That(market.Rerolls, Is.Zero);
            Assert.That(next.IsSkipped, Is.True);
            AssertLegalRedraw(harness, next, third);

            RewardOffer exhausted;
            Assert.That(market.TryRedrawMods("reward:71#3", third, RunFixtures.RewardStream(71, 7), out exhausted), Is.False);
            Assert.That(exhausted, Is.SameAs(third));
            Assert.That(third.IsSkipped, Is.False);
            Assert.That(market.Rerolls, Is.Zero);
        }

        [Test]
        public void Redraw_IllegalOffersStreamsAndPendingAcquisition_DoNotConsumeRerolls()
        {
            BuildHarness harness = Build();
            var market = new RunMarket(harness.Build, () => true, null, new TradeLedger { Rerolls = 1 });
            RewardOffer mod = ModOffer(harness, 9, 1);
            RewardOffer relic = RewardGenerator.Generate(harness.Build, RewardCategory.Relic,
                RewardRoomTier.Normal, 1, HardRewardBonus.None, RunFixtures.RewardStream(9, 2));
            RewardOffer rarityUp = ModOffer(harness, 9, 3, bonus: HardRewardBonus.RarityUp);
            RewardOffer extra = ModOffer(harness, 9, 4, bonus: HardRewardBonus.ExtraPick);
            RewardOffer skipped = ModOffer(harness, 9, 5);
            skipped.Skip();
            Assert.That(extra.Take(0).Succeeded, Is.True);
            Assert.That(extra.PicksTaken, Is.EqualTo(1));
            Assert.That(extra.IsResolved, Is.False);

            RewardOffer next;
            Assert.That(market.TryRedrawMods(string.Empty, mod, new Rng(1), out next), Is.False);
            Assert.That(market.TryRedrawMods("   ", mod, new Rng(1), out next), Is.False);
            Assert.That(market.TryRedrawMods("op-null-stream", mod, null, out next), Is.False);
            Assert.That(market.TryRedrawMods("op-null-offer", null, new Rng(1), out next), Is.False);
            Assert.That(next, Is.Null);
            Assert.That(market.TryRedrawMods("op-relic", relic, new Rng(1), out next), Is.False);
            Assert.That(market.TryRedrawMods("op-rarity-up", rarityUp, new Rng(1), out next), Is.False);
            Assert.That(next, Is.SameAs(rarityUp));
            Assert.That(market.TryRedrawMods("op-picked", extra, new Rng(1), out next), Is.False);
            Assert.That(next, Is.SameAs(extra));
            Assert.That(market.TryRedrawMods("op-skipped", skipped, new Rng(1), out next), Is.False);
            Assert.That(next, Is.SameAs(skipped));
            Assert.That(mod.IsSkipped, Is.False);
            Assert.That(relic.IsSkipped, Is.False);
            Assert.That(rarityUp.IsSkipped, Is.False);
            Assert.That(extra.IsSkipped, Is.False);
            Assert.That(market.Rerolls, Is.EqualTo(1));

            BuildHarness full = Build();
            FillReserve(full);
            var pendingMarket = new RunMarket(full.Build, () => true, null, new TradeLedger { Rerolls = 1 });
            RewardOffer pendingOffer = ModOffer(full, 17, 1);
            AcquireResult taken = pendingOffer.Take(0);
            Assert.That(taken.Status, Is.EqualTo(AcquireStatus.NeedsDecision));
            Assert.That(pendingOffer.Pending, Is.Not.Null);
            Assert.That(pendingMarket.TryRedrawMods("op-pending", pendingOffer, new Rng(1), out next), Is.False);
            Assert.That(next, Is.SameAs(pendingOffer));
            Assert.That(pendingOffer.Pending, Is.Not.Null);
            Assert.That(pendingOffer.IsSkipped, Is.False);
            Assert.That(pendingMarket.Rerolls, Is.EqualTo(1));
            pendingOffer.CancelPending();

            var noRerolls = new RunMarket(harness.Build, () => true);
            RewardOffer fresh = ModOffer(harness, 9, 6);
            Assert.That(noRerolls.TryRedrawMods("op-zero", fresh, new Rng(1), out next), Is.False);
            Assert.That(fresh.IsSkipped, Is.False);
            Assert.That(noRerolls.Rerolls, Is.Zero);
        }

        [Test]
        public void Redraw_IsDeterministicForSameStream_AndStaysInsideUnlockedPool()
        {
            for (ulong seed = 1; seed <= 8; seed++)
            {
                BuildHarness first = Build();
                BuildHarness second = Build();
                var marketA = new RunMarket(first.Build, () => true, null, new TradeLedger { Rerolls = 1 });
                var marketB = new RunMarket(second.Build, () => true, null, new TradeLedger { Rerolls = 1 });
                RewardOffer oldA = ModOffer(first, seed, 1);
                RewardOffer oldB = ModOffer(second, seed, 1);
                Assert.That(oldA.Candidates.Select(c => c.Def.Id), Is.EqualTo(oldB.Candidates.Select(c => c.Def.Id)));
                Assert.That(marketA.TryRedrawMods("seed-" + seed, oldA, RunFixtures.RewardStream(seed, 2), out RewardOffer nextA),
                    Is.True);
                Assert.That(marketB.TryRedrawMods("seed-" + seed, oldB, RunFixtures.RewardStream(seed, 2), out RewardOffer nextB),
                    Is.True);
                AssertLegalRedraw(first, oldA, nextA);
                Assert.That(nextA.Candidates.Select(c => c.Def.Id), Is.EqualTo(nextB.Candidates.Select(c => c.Def.Id)));
                Assert.That(nextA.Candidates.Select(c => c.Rarity), Is.EqualTo(nextB.Candidates.Select(c => c.Rarity)));
                Assert.That(marketA.Rerolls, Is.Zero);
                Assert.That(marketB.Rerolls, Is.Zero);
            }
        }

        [Test]
        public void InkStall_RequiresSixEligibleModsAndFutureModChoice()
        {
            BuildHarness harness = Build();
            // WP-09a 模组池扩到 40 后门槛仍是 2×Choices=6:只放行 5 个模组时仍然不能开墨摊。
            Assert.That(RewardGenerator.Eligible(harness.Build, RewardCategory.Mod).Count, Is.EqualTo(40));
            List<string> allowed = RewardGenerator.Eligible(harness.Build, RewardCategory.Mod).Select(d => d.Id).Where(id => id != "mod.split").Take(5).ToList();
            Predicate<ContentDef> unlocked = def => allowed.Contains(def.Id);
            var locked = new RunMarket(harness.Build, () => true, unlocked, new TradeLedger { Rerolls = 1 });
            Assert.That(locked.CanOfferInkStall, Is.False);
            Assert.That(locked.Open("room-locked-stall", TradeSite.InkStall), Is.Null);
            TradeVisit marketVisit = locked.Open("room-locked-market", TradeSite.Market);
            Assert.That(marketVisit, Is.Not.Null);
            TradeLine reroll = marketVisit.Lines.Single(line => line.Kind == Goods.Reroll);
            Assert.That(marketVisit.Check(reroll), Is.EqualTo(TradeResult.Unavailable));
            Assert.That(marketVisit.Confirm(reroll), Is.EqualTo(TradeResult.Unavailable));
            Assert.That(locked.Rerolls, Is.EqualTo(1));
            RewardOffer offer = ModOffer(harness, 4, 1);
            Assert.That(locked.TryRedrawMods("op-locked-pool", offer, new Rng(1), out _), Is.False);
            Assert.That(offer.IsSkipped, Is.False);
            Assert.That(locked.Rerolls, Is.EqualTo(1));

            var noFuture = new RunMarket(harness.Build, () => false);
            Assert.That(noFuture.CanOfferInkStall, Is.False);
            Assert.That(noFuture.Open("room-no-future-stall", TradeSite.InkStall), Is.Null);
            TradeVisit noFutureMarket = noFuture.Open("room-no-future-market", TradeSite.Market);
            Assert.That(noFutureMarket, Is.Not.Null);
            Assert.That(noFutureMarket.Check(reroll), Is.EqualTo(TradeResult.Unavailable));
            Assert.That(noFutureMarket.Confirm(reroll), Is.EqualTo(TradeResult.Unavailable));
        }

        [Test]
        public void Ledger_RoundTripsThroughJson_RestoresFacts_EndRunClears_NewRunStartsEmpty()
        {
            BuildHarness harness = Build();
            harness.Player.SetHealth(70f);
            var market = new RunMarket(harness.Build, () => true);
            Assert.That(market.Credit("funds", 62), Is.True);
            TradeVisit marketVisit = market.Open("room-a", TradeSite.Market);
            Assert.That(marketVisit.Confirm(marketVisit.Lines.Single(line => line.Kind == Goods.Heal)), Is.EqualTo(TradeResult.Bought));
            Assert.That(marketVisit.Confirm(marketVisit.Lines.Single(line => line.Kind == Goods.Mod)), Is.EqualTo(TradeResult.Bought));
            Assert.That(marketVisit.Confirm(marketVisit.Lines.Single(line => line.Kind == Goods.Reroll)), Is.EqualTo(TradeResult.Bought));
            Assert.That(marketVisit.Confirm(marketVisit.Lines.Single(line => line.Kind == Goods.Relic)), Is.EqualTo(TradeResult.Bought));
            Assert.That(market.Coins, Is.EqualTo(20));
            TradeVisit secondMarket = market.Open("room-d", TradeSite.Market);
            Assert.That(secondMarket.Confirm(secondMarket.Lines.Single(line => line.Kind == Goods.Reroll)), Is.EqualTo(TradeResult.Bought));
            Assert.That(market.Coins, Is.EqualTo(8));
            Assert.That(market.Rerolls, Is.EqualTo(2));

            harness.Player.SetHealth(63f);
            TradeVisit stall = market.Open("room-b", TradeSite.InkStall);
            Assert.That(stall.Confirm(stall.Lines[0]), Is.EqualTo(TradeResult.Bought));
            Assert.That(harness.Player.Health, Is.EqualTo(83f));
            Assert.That(market.Coins, Is.Zero);
            TradeVisit declined = market.Open("room-c", TradeSite.InkStall);
            declined.Leave();
            Assert.That(declined.Settled, Is.True);
            Assert.That(declined.PaidClue, Is.False);

            RewardOffer current = ModOffer(harness, 42, 1);
            Assert.That(market.TryRedrawMods("reward:42#1", current, RunFixtures.RewardStream(42, 2), out RewardOffer next), Is.True);
            Assert.That(market.Rerolls, Is.EqualTo(1));

            TradeLedger captured = market.Capture();
            Assert.That(captured.Coins, Is.Zero);
            Assert.That(captured.Rerolls, Is.EqualTo(1));
            Assert.That(captured.Sold, Has.Count.EqualTo(6));
            Assert.That(captured.Declined, Is.EqualTo(new[] { "room-c" }));
            Assert.That(captured.Redraws, Is.EqualTo(new[] { "reward:42#1" }));
            captured.Coins = 999;
            captured.Sold.Clear();
            captured.Declined.Add("tampered");
            captured.Redraws.Clear();
            TradeLedger freshCopy = market.Capture();
            Assert.That(freshCopy.Coins, Is.Zero);
            Assert.That(freshCopy.Sold, Has.Count.EqualTo(6));
            Assert.That(freshCopy.Declined, Is.EqualTo(new[] { "room-c" }));
            Assert.That(freshCopy.Redraws, Is.EqualTo(new[] { "reward:42#1" }));

            string json = JsonConvert.SerializeObject(freshCopy);
            TradeLedger saved = JsonConvert.DeserializeObject<TradeLedger>(json);
            Assert.That(saved.Coins, Is.Zero);
            Assert.That(saved.Rerolls, Is.EqualTo(1));
            var restored = new RunMarket(harness.Build, () => true, null, saved);
            Assert.That(market.Coins, Is.Zero);
            Assert.That(restored.Coins, Is.Zero);
            Assert.That(restored.Rerolls, Is.EqualTo(1));
            TradeVisit restoredMarket = restored.Open("room-a", TradeSite.Market);
            Assert.That(restoredMarket.IsSold(restoredMarket.Lines.Single(line => line.Kind == Goods.Heal)), Is.True);
            Assert.That(restoredMarket.IsSold(restoredMarket.Lines.Single(line => line.Kind == Goods.Mod)), Is.True);
            Assert.That(restoredMarket.IsSold(restoredMarket.Lines.Single(line => line.Kind == Goods.Reroll)), Is.True);
            Assert.That(restoredMarket.IsSold(restoredMarket.Lines.Single(line => line.Kind == Goods.Relic)), Is.True);
            Assert.That(restoredMarket.IsSold(restoredMarket.Lines.Single(line => line.Kind == Goods.Weapon)), Is.False);
            Assert.That(restoredMarket.Confirm(restoredMarket.Lines.Single(line => line.Kind == Goods.Mod)), Is.EqualTo(TradeResult.Sold));
            TradeVisit restoredStall = restored.Open("room-b", TradeSite.InkStall);
            Assert.That(restoredStall.Settled, Is.True);
            Assert.That(restoredStall.PaidClue, Is.True);
            Assert.That(restoredStall.Lines.All(line => restoredStall.Check(line) == TradeResult.Sold), Is.True);
            TradeVisit restoredDeclined = restored.Open("room-c", TradeSite.InkStall);
            Assert.That(restoredDeclined.Settled, Is.True);
            Assert.That(restoredDeclined.PaidClue, Is.False);
            restoredDeclined.Leave();
            Assert.That(restored.Capture().Declined, Is.EqualTo(new[] { "room-c" }));
            RewardOffer freshOffer = ModOffer(harness, 43, 1);
            Assert.That(restored.TryRedrawMods("reward:42#1", freshOffer, RunFixtures.RewardStream(43, 2), out _), Is.False);
            Assert.That(restored.Rerolls, Is.EqualTo(1));
            Assert.That(freshOffer.IsSkipped, Is.False);

            restored.EndRun();
            Assert.That(restored.Ended, Is.True);
            Assert.That(restored.Coins, Is.Zero);
            Assert.That(restored.Rerolls, Is.Zero);
            Assert.That(restored.Credit("late", 2), Is.False);
            Assert.That(restored.Open("room-a", TradeSite.Market), Is.Null);
            Assert.That(restored.TryRedrawMods("late-redraw", freshOffer, new Rng(1), out _), Is.False);
            TradeLedger ended = restored.Capture();
            Assert.That(ended.Coins, Is.Zero);
            Assert.That(ended.Rerolls, Is.Zero);
            Assert.That(ended.Income, Is.Empty);
            Assert.That(ended.Sold, Is.Empty);
            Assert.That(ended.Declined, Is.Empty);
            Assert.That(ended.Redraws, Is.Empty);

            BuildHarness nextRun = Build();
            var nextMarket = new RunMarket(nextRun.Build, () => true);
            Assert.That(nextMarket.Coins, Is.Zero);
            Assert.That(nextMarket.Rerolls, Is.Zero);
            TradeVisit nextVisit = nextMarket.Open("room-a", TradeSite.Market);
            Assert.That(nextVisit.Lines.All(line => nextVisit.IsSold(line)), Is.False);
            Assert.That(nextVisit.IsSold(nextVisit.Lines.Single(line => line.Kind == Goods.Mod)), Is.False);
            Assert.That(nextVisit.Check(nextVisit.Lines.Single(line => line.Kind == Goods.Mod)), Is.EqualTo(TradeResult.Short));
            Assert.That(nextMarket.Capture().Sold, Is.Empty);
        }
    }
}
