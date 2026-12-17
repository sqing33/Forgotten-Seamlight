using System.Collections;
using System.Linq;
using NUnit.Framework;
using Shards.Core.Build;
using Shards.Core.Run;
using Shards.Core.Weapons;
using Shards.Game.UI;
using Shards.Game.UI.Screens;
using Shards.Game.Weapons;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Shards.Tests
{
    /// <summary>用正式表和局计划准备奖励,通过 UI Toolkit 的提交事件操作实际按钮。</summary>
    public sealed class LootPanelTests : GameplayTestBase
    {
        private UiRoot Ui => Bootstrap.Ui;

        internal static void Click(UiRoot ui, string name)
        {
            var button = ui.TopModal.Root.Q<Button>(name);
            Assert.That(button, Is.Not.Null, name);
            Assert.That(button.enabledInHierarchy, Is.True, name);
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        internal static bool HasLine(UiRoot ui, string key) =>
            ui.Root.Query<Label>().ToList().Any(label => ui.Text.GetKey(label) == key);

        private RunState StartRun(ulong seed)
        {
            SpawnPlayerWithFixedCamera();
            var run = RunState.Start(Combat.Content, seed, Player.Build);
            run.EnterDoor(0);
            return run;
        }

        private ModInstance GiveMod(string id) => (ModInstance)Player.Build.AcquireMod(Combat.Content.Mods.Get(id)).Item;

        [UnityTest]
        public IEnumerator Reward_PausesHighlightsResonanceAndNumbers_CancelPreservesOffer_SkipOnlyOnce()
        {
            // 遗物扩充到八件之后,种子 3 的首房候选(霜盾 / 针线包 / 顺风符)里已经没有带状态关键词的说明,
            // 关键词高亮无从验证;种子 15 的首房候选是霜盾 / 霜心 / 针线包:霜心的说明同时有状态关键词和数值。
            var run = StartRun(15);
            GiveMod("mod.frost_pattern");
            run.CompleteRoom();
            var offer = run.Reward;
            Assert.That(offer.Category, Is.EqualTo(RewardCategory.Relic));
            // 前提:这一轮候选里确实有霜心和新遗物霜盾。
            var ids = offer.Candidates.Select(c => c.Def.Id).ToList();
            CollectionAssert.Contains(ids, "relic.frost_heart");
            CollectionAssert.Contains(ids, "relic.frost_shield");
            using var panels = new LootPanels(Bootstrap, run);
            var closed = 0;
            panels.RewardClosed += () => closed++;
            panels.OpenReward();
            panels.OpenReward();
            yield return WaitFrames(2);
            Assert.That(Ui.Modals.Count, Is.EqualTo(1));
            Assert.That(Bootstrap.TimeControl.IsPaused, Is.True);
            Assert.That(HasLine(Ui, "loot.activates"), Is.True);
            Assert.That(HasLine(Ui, "tag.frost.name"), Is.True);
            var labels = Ui.TopModal.Root.Query<Label>().ToList();
            var text = labels.First(l => Ui.Text.GetKey(l) == "relic.frost_heart.desc");
            Assert.That(text.text, Does.Contain(Ui.Text.Style.KeywordOpen).And.Contain(Ui.Text.Style.NumberOpen));
            Assert.That(text.resolvedStyle.fontSize, Is.GreaterThanOrEqualTo(UiTheme.MinimumFontSize));
            // 新遗物霜盾的说明只有数值:数值高亮同样生效。
            var shield = labels.First(l => Ui.Text.GetKey(l) == "relic.frost_shield.desc");
            Assert.That(shield.text, Does.Contain(Ui.Text.Style.NumberOpen));
            Assert.That(shield.resolvedStyle.fontSize, Is.GreaterThanOrEqualTo(UiTheme.MinimumFontSize));
            yield return Tap(Keyboard.escapeKey);
            Assert.That(closed, Is.Zero);
            Assert.That(run.Reward, Is.SameAs(offer));
            Assert.That(offer.HasUnclaimed, Is.True);
            panels.OpenReward();
            Click(Ui, "loot-skip");
            panels.OpenReward();
            Assert.That(offer.IsSkipped, Is.True);
            Assert.That(closed, Is.EqualTo(1));
            Assert.That(run.Build.Relics.Items, Is.Empty);
            Assert.That(Bootstrap.TimeControl.IsPaused, Is.False);
        }

        [UnityTest]
        public IEnumerator WeaponReward_CancelThenReplaceSecondSlot_OneDropAndNoDuplicateListener()
        {
            var run = StartRun(34);
            var inventory = run.Build.Weapons;
            var held = inventory.Held;
            var old = inventory.Slots[1];
            var mod = GiveMod("mod.split");
            Assert.That(run.Build.Mods.Install(mod, old, 0), Is.EqualTo(ModChangeResult.Ok));
            run.CompleteRoom();
            var offer = run.Reward;
            var candidate = offer.Candidates[0];
            var before = Combat.Bus.SubscriberCount<WeaponDroppedEvent>();
            using var panels = new LootPanels(Bootstrap, run);
            var closed = 0;
            panels.RewardClosed += () => closed++;
            panels.OpenReward();
            Assert.That(HasLine(Ui, "loot.compared"), Is.True);
            Click(Ui, "loot-pick-0");
            Assert.That(offer.Pending, Is.Not.Null);
            Assert.That(inventory.Slots[1], Is.SameAs(old));
            Click(Ui, "loot-cancel");
            Assert.That(offer.Pending, Is.Null);
            Assert.That(offer.PicksTaken, Is.Zero);
            Assert.That(offer.Candidates[0], Is.SameAs(candidate));
            Assert.That(old.GetMod(0), Is.SameAs(mod));
            Assert.That(Bootstrap.TimeControl.IsPaused, Is.True);
            Click(Ui, "loot-pick-0");
            Click(Ui, "loot-replace-1");
            Assert.That(inventory.Held, Is.SameAs(held));
            Assert.That(inventory.Slots[1], Is.SameAs(candidate.Weapon));
            Assert.That(run.Build.Mods.Reserve.Single(), Is.SameAs(mod));
            Assert.That(inventory.DroppedInRoom.Single(), Is.SameAs(old));
            Assert.That(Bootstrap.Interactions.Items.OfType<WeaponPickup>().Single().Weapon, Is.SameAs(old));
            Assert.That(closed, Is.EqualTo(1));
            Assert.That(Ui.IsModalOpen, Is.False);
            panels.Dispose();
            Assert.That(Combat.Bus.SubscriberCount<WeaponDroppedEvent>(), Is.EqualTo(before));
            WeaponPickup.ClearRoom();
            Assert.That(WeaponPickup.StandingCount, Is.Zero);
            yield return null;
        }

        [UnityTest]
        public IEnumerator FullReserve_OffersFreeSlots_OrRequiresExplicitDiscardWhenAllOccupied()
        {
            var run = StartRun(1);
            var build = run.Build;
            for (var i = 0; i < build.Mods.ReserveLimit; i++)
            {
                GiveMod("mod.split");
            }

            run.CompleteRoom();
            using var panels = new LootPanels(Bootstrap, run);
            panels.OpenReward();
            Click(Ui, "loot-pick-0");
            Assert.That(Ui.TopModal.Root.Q<Button>("loot-place-0"), Is.Not.Null);
            Click(Ui, "loot-cancel");
            Click(Ui, "loot-cancel");
            foreach (var weapon in build.Weapons.GetCarried())
            {
                Assert.That(build.Mods.Install(build.Mods.Reserve[0], weapon, 0), Is.EqualTo(ModChangeResult.Ok));
                GiveMod("mod.pierce");
            }

            panels.OpenReward();
            Click(Ui, "loot-pick-0");
            Assert.That(Ui.TopModal.Root.Q<Button>("loot-place-0"), Is.Null);
            Assert.That(run.Reward.PicksTaken, Is.Zero);
            var removed = run.Reward.Pending.Candidates[0];
            Click(Ui, "loot-replace-0");
            Assert.That(build.Mods.GetAll(), Has.No.Member(removed));
            Assert.That(run.Reward.PicksTaken, Is.EqualTo(1));
            yield return null;
        }

        [UnityTest]
        public IEnumerator SkillPool_ThreeDistinctAlternatives_CancelThenReplaceFullSlot()
        {
            var run = StartRun(20);
            var old = run.Build.AcquireSkill(Combat.Content.Skills.Items[0]).Item;
            run.CompleteRoom();
            using var panels = new LootPanels(Bootstrap, run);
            panels.OpenReward();
            var ids = run.Reward.Candidates.Select(c => c.Def.Id).ToArray();
            Assert.That(ids.Distinct().Count(), Is.EqualTo(3));
            Assert.That(ids, Has.No.Member(Combat.Content.Skills.Items[0].Id));
            for (var i = 0; i < 3; i++)
            {
                Assert.That(HasLine(Ui, run.Reward.Candidates[i].Def.NameKey), Is.True);
                Click(Ui, "loot-pick-" + i);
                Click(Ui, "loot-cancel");
                Assert.That(run.Reward.PicksTaken, Is.Zero);
                Assert.That(run.Build.Skills.Get(0), Is.SameAs(old));
            }
            Click(Ui, "loot-pick-0");
            Assert.That(run.Build.Skills.Get(0), Is.SameAs(old));
            Click(Ui, "loot-replace-0");
            Assert.That(run.Build.Skills.Get(0).Def, Is.SameAs(run.Reward.Candidates[0].Def));
            yield return null;
        }

        [UnityTest]
        public IEnumerator RelicCapacity_ListsEveryExistingRelicBeforeConfirmation()
        {
            // 正式表已有八件遗物,默认上限八件；仅在创建测试构筑时降低上限。
            var rules = Combat.Content.Build.Relics;
            var limit = rules.CarryLimit;
            RunState run;
            try
            {
                rules.CarryLimit = 2;
                run = StartRun(3);
            }
            finally
            {
                rules.CarryLimit = limit;
            }

            var first = run.Build.AcquireRelic(Combat.Content.Relics.Items[0]).Item;
            var second = run.Build.AcquireRelic(Combat.Content.Relics.Items[1]).Item;
            run.CompleteRoom();
            using var panels = new LootPanels(Bootstrap, run);
            panels.OpenReward();
            Click(Ui, "loot-pick-0");
            Assert.That(run.Reward.Pending.Candidates, Is.EqualTo(new[] { first, second }));
            Assert.That(Ui.TopModal.Root.Q<Button>("loot-replace-0"), Is.Not.Null);
            Click(Ui, "loot-replace-1");
            Assert.That(run.Build.Relics.Items, Has.Member(first).And.No.Member(second));
            yield return null;
        }

        [UnityTest]
        public IEnumerator Build_LocksInCombatThenInstallsMovesAndUninstallsWithoutLoss()
        {
            var run = StartRun(0);
            var build = run.Build;
            var mod = GiveMod("mod.ember_core");
            build.AcquireRelic(Combat.Content.Relics.Get("relic.ember_charm"));
            build.AcquireRelic(Combat.Content.Relics.Get("relic.frost_heart"));
            build.AcquireSkill(Combat.Content.Skills.Items[0]);
            build.AcquireBoon(Combat.Content.Boons.Items[0]);
            using var panels = new LootPanels(Bootstrap, run);
            build.EnemiesAlive = true;
            panels.OpenBuild();
            Assert.That(Bootstrap.TimeControl.IsPaused, Is.True);
            Assert.That(Ui.TopModal.Root.Q<Button>("loot-reserve-0").enabledSelf, Is.False);
            Assert.That(HasLine(Ui, "loot.level"), Is.True);
            Assert.That(HasLine(Ui, "loot.gap"), Is.True);
            Assert.That(HasLine(Ui, "tag.fire.resonance1"), Is.True);
            Assert.That(HasLine(Ui, "tag.fire.resonance2"), Is.True, "一级已激活时面板预览二级共鸣");
            Assert.That(HasLine(Ui, "loot.combinations"), Is.True);
            Assert.That(HasLine(Ui, "loot.comboActive"), Is.True);
            Assert.That(HasLine(Ui, "combo.frostfire.desc"), Is.True);
            Assert.That(HasLine(Ui, build.Skills.Get(0).Def.NameKey), Is.True);
            Assert.That(HasLine(Ui, "relic.ember_charm.name"), Is.True);
            Click(Ui, "loot-cancel");
            build.EnemiesAlive = false;
            run.CompleteRoom();
            panels.OpenBuild();
            Click(Ui, "loot-reserve-0");
            Click(Ui, "loot-slot-0-0");
            Assert.That(build.Weapons.Slots[0].GetMod(0), Is.SameAs(mod));
            Click(Ui, "loot-slot-0-0");
            Click(Ui, "loot-slot-1-0");
            Assert.That(build.Weapons.Slots[1].GetMod(0), Is.SameAs(mod));
            Click(Ui, "loot-slot-1-0");
            Click(Ui, "loot-uninstall");
            Assert.That(build.Mods.GetAll().Single(), Is.SameAs(mod));
            Assert.That(build.Mods.Reserve.Single(), Is.SameAs(mod));
            yield return null;
        }

        [UnityTest]
        public IEnumerator ExtraPick_BothDroppedWeaponsCanBeFocusedAndExchangedIndependently()
        {
            var run = StartRun(127);
            using var panels = new LootPanels(Bootstrap, run);
            run.CompleteRoom();
            panels.OpenReward();
            int cloak = run.Reward.Candidates.ToList().FindIndex(c => c.Def.Id == "relic.rime_cloak");
            Assert.That(cloak, Is.Not.Negative);
            Click(Ui, "loot-pick-" + cloak);
            run.EnterDoor(0);
            run.CompleteRoom();
            panels.OpenReward();
            Click(Ui, "loot-skip");
            run.EnterDoor(2);
            run.CompleteRoom();
            Assert.That(run.Reward.Category, Is.EqualTo(RewardCategory.Weapon));
            Assert.That(run.Reward.Bonus, Is.EqualTo(HardRewardBonus.ExtraPick));
            var old = run.Build.Weapons.Slots.ToArray();
            panels.OpenReward();
            for (int i = 0; i < 2; i++)
            {
                Click(Ui, "loot-pick-" + i);
                Click(Ui, "loot-replace-" + i);
            }
            Assert.That(run.Reward.PicksTaken, Is.EqualTo(2));
            var drops = Bootstrap.Interactions.Items.OfType<WeaponPickup>().ToArray();
            Assert.That(drops.Length, Is.EqualTo(2));
            Assert.That((drops[0].InteractionPoint - drops[1].InteractionPoint).magnitude, Is.GreaterThan(0.75f));
            for (int i = 0; i < 2; i++)
            {
                var drop = drops.Single(p => p != null && p.Weapon == old[i]);
                var point = drop.transform.position;
                Player.Teleport(point);
                yield return WaitFrames(2);
                Assert.That(Player.Interactor.Current, Is.SameAs(drop));
                drop.Interact(Player.Interactor);
                Click(Ui, "loot-replace-" + i);
                Assert.That(run.Build.Weapons.Slots[i], Is.SameAs(old[i]));
                Assert.That(Bootstrap.Interactions.Items.OfType<WeaponPickup>().Single(p =>
                    p.Weapon == run.Reward.Candidates[i].Weapon).transform.position, Is.EqualTo(point));
            }
            WeaponPickup.ClearRoom();
            Assert.That(Bootstrap.Interactions.Items.OfType<WeaponPickup>(), Is.Empty);
        }

        [UnityTest]
        public IEnumerator ExtraPick_KeepsOriginalIndicesUntilLastChoice_UpgradeOnlyOnce()
        {
            var run = StartRun(32);
            GiveMod("mod.split");
            run.CompleteRoom();
            run.EnterDoor(0);
            run.Build.AcquireBoon(Combat.Content.Boons.Get("boon.fire_enchant"));
            run.CompleteRoom();
            var offer = run.Reward;
            Assert.That(offer.Bonus, Is.EqualTo(HardRewardBonus.ExtraPick));
            using var panels = new LootPanels(Bootstrap, run);
            var closed = 0;
            panels.RewardClosed += () => closed++;
            panels.OpenReward();
            Assert.That(HasLine(Ui, "loot.upgrade"), Is.True);
            Click(Ui, "loot-pick-0");
            Assert.That(run.Build.Boons.LevelOf("boon.fire_enchant"), Is.EqualTo(2));
            Assert.That(offer.HasUnclaimed, Is.True);
            Assert.That(closed, Is.Zero);
            Assert.That(Ui.TopModal.Root.Q<Button>("loot-pick-0"), Is.Null);
            Click(Ui, "loot-pick-1");
            Assert.That(offer.PicksTaken, Is.EqualTo(2));
            Assert.That(closed, Is.EqualTo(1));
            yield return null;
        }

        [UnityTest]
        public IEnumerator FullReserve_RewardAndGroundSwap_RequireExplicitDiscardOrCancel()
        {
            var run = StartRun(34);
            var mods = run.Build.Mods;
            var inventory = run.Build.Weapons;
            var original = inventory.Slots[1];
            var returned = GiveMod("mod.split");
            Assert.That(mods.Install(returned, original, 0), Is.EqualTo(ModChangeResult.Ok));
            for (int i = 0; i < mods.ReserveLimit; i++) GiveMod("mod.split");
            var before = mods.Reserve.ToArray();
            run.CompleteRoom();
            using var panels = new LootPanels(Bootstrap, run);
            panels.OpenReward();
            Click(Ui, "loot-pick-0");
            Click(Ui, "loot-replace-1");
            Assert.That(HasLine(Ui, "loot.reserveChoice"), Is.True);
            Assert.That(Ui.TopModal.Root.Q<Button>("loot-discard-confirm").enabledInHierarchy, Is.False);
            Click(Ui, "loot-discard-0");
            Click(Ui, "loot-cancel");
            Assert.That(run.Reward.PicksTaken, Is.Zero);
            Assert.That(run.Reward.Pending, Is.Null);
            Assert.That(mods.Reserve, Is.EqualTo(before));
            Assert.That(original.GetMod(0), Is.SameAs(returned));
            Assert.That(inventory.DroppedInRoom, Is.Empty);
            Click(Ui, "loot-pick-0");
            Click(Ui, "loot-replace-1");
            Click(Ui, "loot-discard-0");
            Click(Ui, "loot-discard-0");
            Click(Ui, "loot-discard-1");
            Click(Ui, "loot-discard-confirm");
            Assert.That(run.Reward.PicksTaken, Is.EqualTo(1));
            Assert.That(mods.Reserve, Is.EquivalentTo(new[] { before[0], before[2], before[3], returned }));
            var newWeapon = inventory.Slots[1];
            Assert.That(mods.Install(returned, newWeapon, 0), Is.EqualTo(ModChangeResult.Ok));
            var last = GiveMod("mod.split");
            yield return WaitFrames(2);
            var drop = Bootstrap.Interactions.Items.OfType<WeaponPickup>().Single();
            Assert.That(Player.Interactor.Current, Is.SameAs(drop));
            drop.Interact(Player.Interactor);
            Click(Ui, "loot-replace-1");
            Click(Ui, "loot-cancel");
            Assert.That(drop.IsAvailable, Is.True);
            Assert.That(newWeapon.GetMod(0), Is.SameAs(returned));
            drop.Interact(Player.Interactor);
            Click(Ui, "loot-replace-1");
            Click(Ui, "loot-discard-3");
            Click(Ui, "loot-discard-confirm");
            Assert.That(inventory.Slots[1], Is.SameAs(original));
            Assert.That(mods.Reserve.Contains(last), Is.False);
            Assert.That(mods.Reserve.Contains(returned), Is.True);
            Assert.That(mods.Reserve.Count, Is.EqualTo(mods.ReserveLimit));
            Assert.That(Bootstrap.Interactions.Items.OfType<WeaponPickup>().Single().Weapon, Is.SameAs(newWeapon));
            WeaponPickup.ClearRoom();
        }

        [UnityTest]
        public IEnumerator FullReserve_AcceptsDirectPlacementWithoutDiscarding()
        {
            var run = StartRun(1);
            var mods = run.Build.Mods;
            for (var i = 0; i < mods.ReserveLimit; i++)
            {
                GiveMod("mod.split");
            }

            run.CompleteRoom();
            var reserve = mods.Reserve.ToArray();
            using var panels = new LootPanels(Bootstrap, run);
            panels.OpenReward();
            Click(Ui, "loot-pick-0");
            var slot = run.Reward.Pending.EmptySlots[0];
            Click(Ui, "loot-place-0");
            Assert.That(slot.Weapon.GetMod(slot.Slot).Def, Is.SameAs(run.Reward.Candidates[0].Def));
            Assert.That(mods.Reserve, Is.EqualTo(reserve));
            Assert.That(run.Reward.IsResolved, Is.True);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Heal_IsImmediateCappedAndNotifiedOnce()
        {
            var run = StartRun(2);
            run.CompleteRoom();
            run.EnterDoor(2);
            run.CompleteRoom();
            Assert.That(run.Reward.Category, Is.EqualTo(RewardCategory.Heal));
            Strike(CreateEnemyUnit(), Player.Unit, 10f);
            Assert.That(Player.Unit.Health, Is.LessThan(Player.Unit.MaxHealth));
            using var panels = new LootPanels(Bootstrap, run);
            var count = 0;
            panels.RewardClosed += () => count++;
            panels.OpenReward();
            panels.OpenReward();
            Assert.That(Ui.IsModalOpen, Is.False);
            Assert.That(Player.Unit.Health, Is.EqualTo(Player.Unit.MaxHealth));
            Assert.That(count, Is.EqualTo(1));
            yield return null;
        }
    }
}
