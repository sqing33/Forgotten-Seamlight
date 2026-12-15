using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Core.Localization;
using Shards.Core.Run;
using Shards.Core.Trading;
using Shards.Game.Input;
using Shards.Game.Trading;
using Shards.Game.UI;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Shards.Tests
{
    /// <summary>用正式数据与真实 UXML/USS 操作局内商店和洗字摊的模态面板。</summary>
    public sealed class TradePanelTests : GameplayTestBase
    {
        private const string MarketRoom = "ui-market-room";
        private const string FullRoom = "ui-full-room";
        private const string HealRoom = "ui-ink-heal";
        private const string RefuseRoom = "ui-ink-refuse";
        private const string CopyRoom = "ui-ink-copy";

        private UiRoot Ui => Bootstrap.Ui;
        private string L(string key) => Bootstrap.Localizer.Get(key);

        protected override IEnumerator OnSceneReady()
        {
            yield return base.OnSceneReady();
            Ui.CloseAllModals();
            ApplyMergedLocalization();
            SpawnPlayerWithFixedCamera();
            yield return WaitFrames(2);
            Assert.That(Bootstrap.TimeControl.IsPaused, Is.False, "测试开始前不应有残留暂停。");
        }

        private void ApplyMergedLocalization()
        {
            string basePath = Path.Combine(Application.streamingAssetsPath, "Data", "localization", "zh-Hans.json");
            string tradePath = Path.Combine(Application.dataPath, "Shards", "Game", "Trading", "Localization", "trade.zh-Hans.json");
            Assert.That(File.Exists(tradePath), Is.True, "找不到交易模块本地化附录:" + tradePath);
            LocalizationTable baseTable = LocalizationTable.Parse(LocalizationTable.SimplifiedChinese, File.ReadAllText(basePath));
            LocalizationTable tradeTable = LocalizationTable.Parse(LocalizationTable.SimplifiedChinese, File.ReadAllText(tradePath));
            var entries = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string key in baseTable.Keys)
            {
                baseTable.TryGet(key, out string text);
                entries[key] = text;
            }

            foreach (string key in tradeTable.Keys)
            {
                tradeTable.TryGet(key, out string text);
                entries[key] = text;
            }

            Bootstrap.Localizer.SetLanguage(new LocalizationTable(LocalizationTable.SimplifiedChinese, entries));
            Ui.Text.Refresh();
        }

        private RunState StartRun(ulong seed)
        {
            GameInput.SetMode(InputMode.Gameplay);
            RunState run = RunState.Start(Combat.Content, seed, Player.Build);
            Assert.That(run.Build.Weapons.Count, Is.EqualTo(2));
            return run;
        }

        private TradePanel OpenPanel(RunMarket market, TradeVisit visit)
        {
            var panel = new TradePanel(market, visit);
            Ui.PushModal(panel);
            return panel;
        }

        private static void Submit(Button button)
        {
            Assert.That(button, Is.Not.Null);
            using NavigationSubmitEvent submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        private void Click(string name)
        {
            Button button = Ui.TopModal.Root.Q<Button>(name);
            Assert.That(button, Is.Not.Null, name);
            Assert.That(button.enabledInHierarchy, Is.True, name);
            Submit(button);
        }

        private Button FindButton(string name) => Ui.TopModal.Root.Q<Button>(name);

        private string LabelText(string name) => Ui.TopModal.Root.Q<Label>(name).text;

        private string ButtonText(string name) => FindButton(name).text;

        private void AssertPanelLocalized()
        {
            List<TextElement> texts = Ui.TopModal.Root.Query<TextElement>().ToList();
            Assert.That(texts, Is.Not.Empty);
            Assert.That(texts.Any(text => text.text.Contains(UiText.KeyPrefix) || text.text.Contains("trade.")), Is.False,
                "界面上不应残留未替换的键名。");
        }

        private void AssertPanelOpenAndPaused(TradePanel panel)
        {
            Assert.That(Ui.TopModal, Is.SameAs(panel));
            Assert.That(panel.IsOpen, Is.True);
            Assert.That(Bootstrap.TimeControl.IsPaused, Is.True);
            Assert.That(GameInput.Mode, Is.EqualTo(InputMode.Ui));
        }

        [UnityTest]
        public IEnumerator Market_FullHealthPurchase_RepeatAndStaleInput_Shortfall_ExploreLeave()
        {
            RunState run = StartRun(101);
            Player.Unit.SetHealth(70f);
            int heals = 0;
            float healAmount = 0f;
            object healSource = null;
            Combat.Bus.Subscribe<UnitHealedEvent>(evt =>
            {
                heals++;
                healAmount = evt.Amount;
                healSource = evt.Source;
            });
            var market = new RunMarket(Player.Build, () => true);
            Assert.That(market.Credit("ui-funds", 30), Is.True);
            TradeVisit visit = market.Open(MarketRoom, TradeSite.Market);
            TradePanel panel = OpenPanel(market, visit);
            yield return WaitFrames(2);

            AssertPanelOpenAndPaused(panel);
            Assert.That(LabelText("trade-title"), Is.EqualTo(L("trade.market")));
            Assert.That(panel.Root.Q<VisualElement>("trade-scene").resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
            AssertPanelLocalized();
            foreach (string kind in new[] { "Heal", "Mod", "Reroll", "Relic", "Weapon" })
            {
                Assert.That(FindButton("trade-buy-" + kind), Is.Not.Null, kind);
            }

            Assert.That(ButtonText("trade-buy-Heal"), Does.Contain("6"));
            Assert.That(ButtonText("trade-buy-Mod"), Does.Contain("10"));
            Assert.That(ButtonText("trade-buy-Reroll"), Does.Contain("12"));
            Assert.That(ButtonText("trade-buy-Relic"), Does.Contain("14"));
            Assert.That(ButtonText("trade-buy-Weapon"), Does.Contain("16"));
            Assert.That(panel.Root.Query<Label>().ToList().Any(label => label.text == L("mod.lightweight.name")), Is.True);
            Assert.That(panel.Root.Query<Label>().ToList().Any(label => label.text == L("relic.sewing_kit.name")), Is.True);
            Assert.That(panel.Root.Query<Label>().ToList().Any(label => label.text == L("weapon.rapier.name")), Is.True);

            // 先拿住按钮引用:成交后面板重建,旧按钮的迟到提交必须由 epoch 忽略。
            Button staleHeal = FindButton("trade-buy-Heal");
            Submit(staleHeal);
            yield return null;
            Assert.That(Player.Unit.Health, Is.EqualTo(90f));
            Assert.That(market.Coins, Is.EqualTo(24));
            Assert.That(heals, Is.EqualTo(1));
            Assert.That(healAmount, Is.EqualTo(20f));
            Assert.That(healSource, Is.SameAs(visit));
            Assert.That(LabelText("trade-result"), Does.Contain("实际恢复"));
            Assert.That(ButtonText("trade-buy-Heal"), Is.EqualTo(L("trade.sold")));

            Submit(staleHeal);
            yield return null;
            Assert.That(LabelText("trade-message"), Does.Not.Contain(L("trade.already")));
            Assert.That(market.Coins, Is.EqualTo(24));
            Assert.That(Player.Unit.Health, Is.EqualTo(90f));
            Assert.That(heals, Is.EqualTo(1));

            // 当前新按钮成交后仍是可点的“已售出”,重复点击只提示不扣款。
            Click("trade-buy-Heal");
            yield return null;
            Assert.That(LabelText("trade-message"), Is.EqualTo(L("trade.already")));
            Assert.That(market.Coins, Is.EqualTo(24));
            Assert.That(Player.Unit.Health, Is.EqualTo(90f));
            Assert.That(heals, Is.EqualTo(1));

            Button staleMod = FindButton("trade-buy-Mod");
            Submit(staleMod);
            yield return null;
            Assert.That(market.Coins, Is.EqualTo(14));
            Assert.That(Player.Build.Mods.GetAll().Count, Is.EqualTo(1));
            Assert.That(LabelText("trade-result"), Does.Contain("买下"));
            Assert.That(ButtonText("trade-buy-Mod"), Is.EqualTo(L("trade.sold")));
            Submit(staleMod);
            yield return null;
            Assert.That(market.Coins, Is.EqualTo(14));
            Assert.That(Player.Build.Mods.GetAll().Count, Is.EqualTo(1));

            Click("trade-buy-Reroll");
            yield return null;
            Assert.That(market.Coins, Is.EqualTo(2));
            Assert.That(market.Rerolls, Is.EqualTo(1));
            Assert.That(LabelText("trade-result"), Does.Contain("重掷筹码"));
            Assert.That(ButtonText("trade-buy-Reroll"), Is.EqualTo(L("trade.sold")));
            Click("trade-buy-Reroll");
            yield return null;
            Assert.That(market.Coins, Is.EqualTo(2));
            Assert.That(market.Rerolls, Is.EqualTo(1));
            Assert.That(LabelText("trade-message"), Is.EqualTo(L("trade.already")));

            Assert.That(ButtonText("trade-buy-Relic"), Does.Contain("还差"));
            Assert.That(ButtonText("trade-buy-Relic"), Does.Contain("14"));
            Click("trade-buy-Relic");
            yield return null;
            Assert.That(LabelText("trade-message"), Does.Contain("铜线不足"));
            Assert.That(LabelText("trade-message"), Does.Contain("12"));
            Assert.That(market.Coins, Is.EqualTo(2));
            Assert.That(Player.Build.Relics.Items, Is.Empty);

            Assert.That(ButtonText("trade-buy-Weapon"), Does.Contain("还差"));
            Assert.That(ButtonText("trade-buy-Weapon"), Does.Contain("16"));
            Click("trade-buy-Weapon");
            yield return null;
            Assert.That(market.Coins, Is.EqualTo(2));
            Assert.That(Player.Build.Weapons.Count, Is.EqualTo(2));

            Assert.That(ButtonText("trade-leave"), Is.EqualTo(L("trade.leave")));
            Assert.That(ButtonText("trade-cancel"), Is.EqualTo(L("trade.cancel")));
            Assert.That(FindButton("trade-cancel").enabledSelf, Is.False);
            Click("trade-leave");
            yield return null;
            Assert.That(panel.IsOpen, Is.False);
            Assert.That(Ui.IsModalOpen, Is.False);
            Assert.That(Bootstrap.TimeControl.IsPaused, Is.False);
            Assert.That(visit.Active, Is.False);
            Assert.That(market.Coins, Is.EqualTo(2));
            Assert.That(heals, Is.EqualTo(1));

            // 主动收摊不写拒绝,同房重开仍按账本显示已售。
            TradeVisit again = market.Open(MarketRoom, TradeSite.Market);
            Assert.That(again, Is.Not.Null);
            Assert.That(market.Capture().Declined, Is.Empty);
            Assert.That(again.IsSold(again.Lines.Single(line => line.Kind == Goods.Heal)), Is.True);
            Assert.That(again.IsSold(again.Lines.Single(line => line.Kind == Goods.Mod)), Is.True);
            Assert.That(again.IsSold(again.Lines.Single(line => line.Kind == Goods.Reroll)), Is.True);
            run.Abandon();
        }

        [UnityTest]
        public IEnumerator Market_FullReserveAndFullWeapons_CancelEscapeReplace_AndRestoreReentry()
        {
            RunState run = StartRun(102);
            string[] reserveIds = { "mod.split", "mod.pierce", "mod.ember_core", "mod.frost_pattern" };
            int modsBefore = Player.Build.Mods.GetAll().Count;
            for (int i = 0; i < Player.Build.Mods.ReserveLimit; i++)
            {
                Assert.That(Player.Build.AcquireMod(Combat.Content.Mods.Get(reserveIds[i])).Succeeded, Is.True);
            }

            Assert.That(Player.Build.Mods.IsReserveFull, Is.True);
            modsBefore = Player.Build.Mods.GetAll().Count;
            var market = new RunMarket(Player.Build, () => true);
            Assert.That(market.Credit("ui-full-funds", 26), Is.True);
            TradeVisit visit = market.Open(FullRoom, TradeSite.Market);
            TradePanel panel = OpenPanel(market, visit);
            yield return WaitFrames(2);
            AssertPanelOpenAndPaused(panel);

            Click("trade-buy-Mod");
            yield return null;
            Assert.That(visit.Waiting, Is.Not.Null);
            Assert.That(market.Coins, Is.EqualTo(26));
            Assert.That(Player.Build.Mods.GetAll().Count, Is.EqualTo(modsBefore));
            Assert.That(LabelText("trade-message"), Is.EqualTo(L("trade.choose")));
            Assert.That(panel.Root.Q<VisualElement>("trade-incoming").resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(FindButton("trade-install-0-0"), Is.Not.Null, "满储备但有空模组槽时应能直接装入。");
            Assert.That(FindButton("trade-replace-0"), Is.Not.Null);
            Assert.That(FindButton("trade-replace-3"), Is.Not.Null);
            Assert.That(ButtonText("trade-leave"), Is.EqualTo(L("trade.leavePending")));
            Assert.That(FindButton("trade-cancel").enabledSelf, Is.True);
            Assert.That(FindButton("trade-buy-Mod").enabledSelf, Is.True);
            Assert.That(ButtonText("trade-buy-Mod"), Does.Contain("继续挑选"));
            Assert.That(FindButton("trade-buy-Heal").enabledSelf, Is.False);

            // 取消挑选:不扣款、不获得、摊位还开着。
            Click("trade-cancel");
            yield return null;
            Assert.That(panel.IsOpen, Is.True);
            Assert.That(visit.Waiting, Is.Null);
            Assert.That(market.Coins, Is.EqualTo(26));
            Assert.That(Player.Build.Mods.GetAll().Count, Is.EqualTo(modsBefore));
            Assert.That(LabelText("trade-result"), Is.EqualTo(L("trade.cancelled")));
            Assert.That(panel.Root.Q<VisualElement>("trade-incoming").resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
            Assert.That(ButtonText("trade-leave"), Is.EqualTo(L("trade.leave")));

            // Esc 有待替换时只取消挑选,不收起整个面板。
            Click("trade-buy-Mod");
            yield return null;
            Assert.That(visit.Waiting, Is.Not.Null);
            yield return Tap(Keyboard.escapeKey);
            yield return null;
            Assert.That(panel.IsOpen, Is.True);
            Assert.That(Ui.TopModal, Is.SameAs(panel));
            Assert.That(visit.Waiting, Is.Null);
            Assert.That(market.Coins, Is.EqualTo(26));
            Assert.That(Player.Build.Mods.GetAll().Count, Is.EqualTo(modsBefore));

            // 重新挑选并明确替换储备中的一件;只在这时扣款。
            Click("trade-buy-Mod");
            yield return null;
            Click("trade-replace-0");
            yield return null;
            Assert.That(market.Coins, Is.EqualTo(16));
            Assert.That(Player.Build.Mods.GetAll().Count, Is.EqualTo(modsBefore));
            Assert.That(Player.Build.Mods.GetAll().Any(m => m.Def.Id == "mod.lightweight"), Is.True);
            Assert.That(visit.Waiting, Is.Null);
            Assert.That(LabelText("trade-result"), Does.Contain("买下"));
            Assert.That(ButtonText("trade-buy-Mod"), Is.EqualTo(L("trade.sold")));

            // 武器栏满时进入替换列表,不会出现空槽按钮。
            Click("trade-buy-Weapon");
            yield return null;
            Assert.That(market.Coins, Is.EqualTo(16));
            Assert.That(visit.Waiting, Is.Not.Null);
            Assert.That(visit.Slots, Is.Empty);
            Assert.That(visit.Replacements, Has.Count.EqualTo(2));
            Assert.That(FindButton("trade-replace-0"), Is.Not.Null);
            Assert.That(FindButton("trade-replace-1"), Is.Not.Null);
            Assert.That(panel.Root.Query<Button>().ToList().Any(button => button.name.StartsWith("trade-install-")), Is.False);
            Click("trade-replace-0");
            yield return null;
            Assert.That(market.Coins, Is.Zero);
            Assert.That(Player.Build.Weapons.GetCarried().Any(w => w.Def.Id == "weapon.rapier" && w.Quality == Shards.Core.Data.Rarity.Rare),
                Is.True);
            Assert.That(ButtonText("trade-buy-Weapon"), Is.EqualTo(L("trade.sold")));
            Assert.That(LabelText("trade-result"), Does.Contain(L("weapon.rapier.name")));

            Click("trade-leave");
            yield return null;
            Assert.That(Ui.IsModalOpen, Is.False);
            Assert.That(Bootstrap.TimeControl.IsPaused, Is.False);

            // 账本经 JSON 往返后恢复到同一构筑与生命,重进面板仍列出已售项且不重复扣款。
            string saved = JsonConvert.SerializeObject(market.Capture());
            TradeLedger ledger = JsonConvert.DeserializeObject<TradeLedger>(saved);
            Assert.That(ledger.Sold, Has.Count.EqualTo(2));
            var restored = new RunMarket(Player.Build, () => true, null, ledger);
            TradeVisit restoredVisit = restored.Open(FullRoom, TradeSite.Market);
            Assert.That(restoredVisit, Is.Not.Null);
            TradePanel restoredPanel = OpenPanel(restored, restoredVisit);
            yield return WaitFrames(2);
            AssertPanelOpenAndPaused(restoredPanel);
            Assert.That(restored.Coins, Is.Zero);
            Assert.That(ButtonText("trade-buy-Mod"), Is.EqualTo(L("trade.sold")));
            Assert.That(ButtonText("trade-buy-Weapon"), Is.EqualTo(L("trade.sold")));
            Click("trade-buy-Mod");
            yield return null;
            Assert.That(LabelText("trade-message"), Is.EqualTo(L("trade.already")));
            Assert.That(restored.Coins, Is.Zero);
            Assert.That(Player.Build.Mods.GetAll().Count, Is.EqualTo(modsBefore));
            Click("trade-leave");
            yield return null;
            Assert.That(Ui.IsModalOpen, Is.False);
            run.Abandon();
        }

        [UnityTest]
        public IEnumerator InkStall_FullHealthPaidHeal_UnfoldsClue_LocksOnce_AndRestoresSettled()
        {
            RunState run = StartRun(103);
            int heals = 0;
            float healed = 0f;
            Combat.Bus.Subscribe<UnitHealedEvent>(evt =>
            {
                heals++;
                healed = evt.Amount;
            });
            var market = new RunMarket(Player.Build, () => true);
            Assert.That(market.Credit("ui-ink-funds", 12), Is.True);
            TradeVisit visit = market.Open(HealRoom, TradeSite.InkStall);
            Assert.That(visit, Is.Not.Null);
            TradePanel panel = OpenPanel(market, visit);
            yield return WaitFrames(2);
            AssertPanelOpenAndPaused(panel);

            Assert.That(LabelText("trade-title"), Is.EqualTo(L("trade.stall")));
            Assert.That(panel.Root.Q<VisualElement>("trade-scene").resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(LabelText("trade-cloth-mark"), Is.EqualTo(L("trade.cloth.fold")));
            Assert.That(LabelText("trade-rumor"), Is.EqualTo(L("trade.rumor")));
            Assert.That(panel.Root.Q<VisualElement>("trade-cloth").ClassListContains("trade-unfolded"), Is.False);
            Assert.That(FindButton("trade-buy-Heal"), Is.Not.Null);
            Assert.That(FindButton("trade-buy-Reroll"), Is.Not.Null);
            Assert.That(ButtonText("trade-buy-Heal"), Does.Contain("8"));
            Assert.That(ButtonText("trade-buy-Reroll"), Does.Contain("12"));
            AssertPanelLocalized();

            // 满血时不出血、不扣款、不结算。
            Click("trade-buy-Heal");
            yield return null;
            Assert.That(LabelText("trade-message"), Is.EqualTo(L("trade.full")));
            Assert.That(market.Coins, Is.EqualTo(12));
            Assert.That(Player.Unit.Health, Is.EqualTo(100f));
            Assert.That(heals, Is.Zero);
            Assert.That(visit.Settled, Is.False);
            Assert.That(visit.PaidClue, Is.False);

            Player.Unit.SetHealth(63f);
            panel.Refresh();
            yield return null;
            Click("trade-buy-Heal");
            yield return null;
            Assert.That(Player.Unit.Health, Is.EqualTo(83f));
            Assert.That(healed, Is.EqualTo(20f));
            Assert.That(heals, Is.EqualTo(1));
            Assert.That(market.Coins, Is.EqualTo(4));
            Assert.That(visit.Settled, Is.True);
            Assert.That(visit.PaidClue, Is.True);
            Assert.That(LabelText("trade-cloth-mark"), Is.EqualTo(L("trade.cloth.paid")));
            Assert.That(panel.Root.Q<VisualElement>("trade-cloth").ClassListContains("trade-unfolded"), Is.True);
            Assert.That(panel.Root.Q<VisualElement>("trade-back").resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(LabelText("trade-rumor"), Is.EqualTo(L("trade.rumor")));
            Assert.That(LabelText("trade-result"), Does.Contain("实际恢复"));
            Assert.That(LabelText("trade-result"), Does.Contain("余"));
            Assert.That(LabelText("trade-result"), Does.Contain("4"));
            Assert.That(ButtonText("trade-buy-Heal"), Is.EqualTo(L("trade.sold")));
            Assert.That(ButtonText("trade-buy-Reroll"), Is.EqualTo(L("trade.sold")));
            Assert.That(ButtonText("trade-leave"), Is.EqualTo(L("trade.goOn")));

            Click("trade-buy-Reroll");
            yield return null;
            Assert.That(LabelText("trade-message"), Is.EqualTo(L("trade.already")));
            Assert.That(market.Coins, Is.EqualTo(4));
            Assert.That(market.Rerolls, Is.Zero);
            Click("trade-buy-Heal");
            yield return null;
            Assert.That(market.Coins, Is.EqualTo(4));
            Assert.That(heals, Is.EqualTo(1));
            Assert.That(Player.Unit.Health, Is.EqualTo(83f));

            Click("trade-leave");
            yield return null;
            Assert.That(panel.IsOpen, Is.False);
            Assert.That(Ui.IsModalOpen, Is.False);
            Assert.That(Bootstrap.TimeControl.IsPaused, Is.False);
            Assert.That(visit.Active, Is.False);

            // 账本恢复后重进同一摊位:已结算,能读到布背旁证与主线传闻,但不能再获利。
            string saved = JsonConvert.SerializeObject(market.Capture());
            TradeLedger ledger = JsonConvert.DeserializeObject<TradeLedger>(saved);
            var restored = new RunMarket(Player.Build, () => true, null, ledger);
            TradeVisit restoredVisit = restored.Open(HealRoom, TradeSite.InkStall);
            Assert.That(restoredVisit, Is.Not.Null);
            TradePanel restoredPanel = OpenPanel(restored, restoredVisit);
            yield return WaitFrames(2);
            AssertPanelOpenAndPaused(restoredPanel);
            Assert.That(restoredVisit.Settled, Is.True);
            Assert.That(restoredVisit.PaidClue, Is.True);
            Assert.That(buttonTextOrNull("trade-buy-Heal"), Is.EqualTo(L("trade.sold")));
            Assert.That(LabelText("trade-cloth-mark"), Is.EqualTo(L("trade.cloth.paid")));
            Assert.That(LabelText("trade-rumor"), Is.EqualTo(L("trade.rumor")));
            Assert.That(LabelText("trade-result"), Is.EqualTo(L("trade.settled")));
            Assert.That(ButtonText("trade-leave"), Is.EqualTo(L("trade.goOn")));
            Click("trade-buy-Heal");
            yield return null;
            Assert.That(LabelText("trade-message"), Is.EqualTo(L("trade.already")));
            Assert.That(restored.Coins, Is.EqualTo(4));
            Assert.That(Player.Unit.Health, Is.EqualTo(83f));
            Assert.That(heals, Is.EqualTo(1));
            Click("trade-leave");
            yield return null;
            Assert.That(Ui.IsModalOpen, Is.False);
            run.Abandon();
        }

        [UnityTest]
        public IEnumerator InkStall_Shortfall_FreeRefusal_KeepsRumor_FoldsCloth_AndLocksOnReentry()
        {
            RunState run = StartRun(104);
            Player.Unit.SetHealth(60f);
            int heals = 0;
            Combat.Bus.Subscribe<UnitHealedEvent>(_ => heals++);
            var market = new RunMarket(Player.Build, () => true);
            Assert.That(market.Credit("ui-poor-funds", 7), Is.True);
            TradeVisit visit = market.Open(RefuseRoom, TradeSite.InkStall);
            Assert.That(visit, Is.Not.Null);
            TradePanel panel = OpenPanel(market, visit);
            yield return WaitFrames(2);
            AssertPanelOpenAndPaused(panel);

            Assert.That(buttonTextOrNull("trade-buy-Heal"), Does.Contain("还差"));
            Assert.That(buttonTextOrNull("trade-buy-Heal"), Does.Contain("8"));
            Click("trade-buy-Heal");
            yield return null;
            Assert.That(LabelText("trade-message"), Does.Contain("铜线不足"));
            Assert.That(market.Coins, Is.EqualTo(7));
            Assert.That(Player.Unit.Health, Is.EqualTo(60f));
            Assert.That(heals, Is.Zero);
            Assert.That(visit.Settled, Is.False);
            Assert.That(visit.PaidClue, Is.False);
            Assert.That(panel.Root.Q<VisualElement>("trade-cloth").ClassListContains("trade-unfolded"), Is.False);

            // 一枚不花收回布条:零成本拒绝,布面仍折起,主线传闻仍可读。
            Assert.That(ButtonText("trade-leave"), Is.EqualTo(L("trade.leave")));
            Click("trade-leave");
            yield return null;
            Assert.That(panel.IsOpen, Is.False);
            Assert.That(Ui.IsModalOpen, Is.False);
            Assert.That(Bootstrap.TimeControl.IsPaused, Is.False);
            Assert.That(visit.Active, Is.False);
            Assert.That(visit.Settled, Is.True);
            Assert.That(visit.PaidClue, Is.False);
            Assert.That(market.Coins, Is.EqualTo(7));
            Assert.That(Player.Unit.Health, Is.EqualTo(60f));
            Assert.That(heals, Is.Zero);
            TradeLedger ledger = market.Capture();
            Assert.That(ledger.Declined, Is.EqualTo(new[] { RefuseRoom }));
            Assert.That(ledger.Sold, Is.Empty);

            TradeVisit reentered = market.Open(RefuseRoom, TradeSite.InkStall);
            Assert.That(reentered, Is.Not.Null);
            TradePanel again = OpenPanel(market, reentered);
            yield return WaitFrames(2);
            AssertPanelOpenAndPaused(again);
            Assert.That(reentered.Settled, Is.True);
            Assert.That(reentered.PaidClue, Is.False);
            Assert.That(buttonTextOrNull("trade-buy-Heal"), Is.EqualTo(L("trade.sold")));
            Assert.That(buttonTextOrNull("trade-buy-Reroll"), Is.EqualTo(L("trade.sold")));
            Assert.That(LabelText("trade-cloth-mark"), Is.EqualTo(L("trade.cloth.fold")));
            Assert.That(again.Root.Q<VisualElement>("trade-cloth").ClassListContains("trade-unfolded"), Is.False);
            Assert.That(LabelText("trade-rumor"), Is.EqualTo(L("trade.rumor")));
            Assert.That(LabelText("trade-result"), Is.EqualTo(L("trade.settled")));
            Assert.That(ButtonText("trade-leave"), Is.EqualTo(L("trade.goOn")));
            Click("trade-buy-Heal");
            yield return null;
            Assert.That(LabelText("trade-message"), Is.EqualTo(L("trade.already")));
            Assert.That(market.Coins, Is.EqualTo(7));
            Assert.That(heals, Is.Zero);
            Click("trade-leave");
            yield return null;
            Assert.That(market.Capture().Declined, Is.EqualTo(new[] { RefuseRoom }));
            Assert.That(market.Coins, Is.EqualTo(7));
            run.Abandon();
        }

        [UnityTest]
        public IEnumerator InkStall_PaidCopy_AddsReroll_AndLocksSiblingRow()
        {
            RunState run = StartRun(105);
            var market = new RunMarket(Player.Build, () => true);
            Assert.That(market.Credit("ui-copy-funds", 12), Is.True);
            TradeVisit visit = market.Open(CopyRoom, TradeSite.InkStall);
            Assert.That(visit, Is.Not.Null);
            TradePanel panel = OpenPanel(market, visit);
            yield return WaitFrames(2);
            AssertPanelOpenAndPaused(panel);

            Click("trade-buy-Reroll");
            yield return null;
            Assert.That(market.Coins, Is.Zero);
            Assert.That(market.Rerolls, Is.EqualTo(1));
            Assert.That(visit.Settled, Is.True);
            Assert.That(visit.PaidClue, Is.True);
            Assert.That(LabelText("trade-cloth-mark"), Is.EqualTo(L("trade.cloth.paid")));
            Assert.That(LabelText("trade-result"), Does.Contain("重掷筹码"));
            Assert.That(buttonTextOrNull("trade-buy-Heal"), Is.EqualTo(L("trade.sold")));
            Assert.That(buttonTextOrNull("trade-buy-Reroll"), Is.EqualTo(L("trade.sold")));
            Click("trade-buy-Heal");
            yield return null;
            Assert.That(LabelText("trade-message"), Is.EqualTo(L("trade.already")));
            Assert.That(market.Coins, Is.Zero);
            Assert.That(Player.Unit.Health, Is.EqualTo(100f));
            Click("trade-buy-Reroll");
            yield return null;
            Assert.That(market.Rerolls, Is.EqualTo(1));
            Assert.That(market.Coins, Is.Zero);
            Click("trade-leave");
            yield return null;
            Assert.That(Ui.IsModalOpen, Is.False);
            run.Abandon();
        }

        [UnityTest]
        public IEnumerator Capture_MarketAndInkStallEvidence()
        {
            RenderProbe.RequireGraphics();
            RunState run = StartRun(501);
            Player.Unit.SetHealth(65f);
            var market = new RunMarket(Player.Build, () => true);
            Assert.That(market.Credit("ui-shot-funds", 30), Is.True);

            TradeVisit marketVisit = market.Open("ui-shot-market", TradeSite.Market);
            TradePanel marketPanel = OpenPanel(market, marketVisit);
            yield return WaitFrames(2);
            yield return CaptureTo("market-panel.png", saved =>
            {
                Assert.That(imageSize(saved), Is.EqualTo(new Vector2Int(1920, 1080)));
            });
            Click("trade-leave");
            yield return null;

            TradeVisit stallVisit = market.Open("ui-shot-stall", TradeSite.InkStall);
            TradePanel stallPanel = OpenPanel(market, stallVisit);
            yield return WaitFrames(2);
            yield return CaptureTo("ink-stall-folded.png");
            Click("trade-buy-Heal");
            yield return null;
            Assert.That(Player.Unit.Health, Is.EqualTo(85f));
            Assert.That(stallVisit.Settled, Is.True);
            Assert.That(stallVisit.PaidClue, Is.True);
            yield return WaitFrames(2);
            yield return CaptureTo("ink-stall-unfolded.png");
            Click("trade-leave");
            yield return null;
            Assert.That(Ui.IsModalOpen, Is.False);
            run.Abandon();
        }

        private string buttonTextOrNull(string name)
        {
            Button button = FindButton(name);
            return button != null ? button.text : null;
        }

        private static Vector2Int imageSize(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                Assert.That(texture.LoadImage(bytes), Is.True);
                return new Vector2Int(texture.width, texture.height);
            }
            finally
            {
                UnityEngine.Object.Destroy(texture);
            }
        }

        private IEnumerator CaptureTo(string fileName, Action<string> onSaved = null)
        {
            const int width = 1920;
            const int height = 1080;
            string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..",
                "2026-12-16-隙光-商店与局内事件", "evidence"));
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, fileName);
            RenderTexture target = RenderTexture.GetTemporary(
                new RenderTextureDescriptor(width, height, RenderTextureFormat.ARGB32, 24) { sRGB = true });
            try
            {
                Ui.BeginCapture(target);
                for (int i = 0; i < 5; i++)
                {
                    Camera camera = Bootstrap.MainCamera;
                    camera.aspect = width / (float)height;
                    try
                    {
                        var request = new RenderPipeline.StandardRequest { destination = target };
                        Assert.That(RenderPipeline.SupportsRenderRequest(camera, request), Is.True);
                        RenderPipeline.SubmitRenderRequest(camera, request);
                    }
                    finally
                    {
                        camera.ResetAspect();
                    }

                    yield return null;
                }

                RenderTexture previous = RenderTexture.active;
                Texture2D image = null;
                try
                {
                    RenderTexture.active = target;
                    image = new Texture2D(width, height, TextureFormat.RGBA32, false);
                    image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                    image.Apply();
                    byte[] bytes = image.EncodeToPNG();
                    File.WriteAllBytes(path, bytes);
                }
                finally
                {
                    RenderTexture.active = previous;
                    if (image != null) UnityEngine.Object.Destroy(image);
                }
            }
            finally
            {
                Ui.EndCapture();
                RenderTexture.ReleaseTemporary(target);
            }

            Assert.That(File.Exists(path), Is.True, path);
            Assert.That(new FileInfo(path).Length, Is.GreaterThan(1024), path);
            onSaved?.Invoke(path);
        }
    }
}
