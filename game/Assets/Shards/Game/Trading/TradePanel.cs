using System;
using Shards.Core.Build;
using Shards.Core.Localization;
using Shards.Core.Trading;
using Shards.Core.Weapons;
using Shards.Game.UI;
using UnityEngine.UIElements;

namespace Shards.Game.Trading
{
    /// <summary>独立模态。Close 只收起，不取消待替换或写入拒绝；Leave 才是结束摊位。</summary>
    public sealed class TradePanel : UiScreen
    {
        private readonly RunMarket _market;
        private readonly TradeVisit _visit;
        private VisualElement _panel;
        private ScrollView _list;
        private ScrollView _incoming;
        private string _message;
        private string _result;
        private int _epoch;

        public override string TreePath => "UI/Trading/TradePanel";
        public override bool PausesGame => true;

        public TradePanel(RunMarket market, TradeVisit visit)
        {
            _market = market ?? throw new ArgumentNullException(nameof(market));
            _visit = visit ?? throw new ArgumentNullException(nameof(visit));
        }

        protected override void OnCreate()
        {
            _panel = Require<VisualElement>("trade-panel");
            _list = Require<ScrollView>("trade-list");
            _incoming = Require<ScrollView>("trade-incoming");
            Require<Button>("trade-cancel").clicked += () => { if (Fresh(_epoch)) Cancel(); };
            Require<Button>("trade-leave").clicked += () => { if (Fresh(_epoch)) Leave(); };
        }

        protected override void OnOpen()
        {
            _message = null;
            _result = null;
            Refresh();
        }

        protected override void OnCancel()
        {
            if (!Fresh(_epoch)) return;
            if (_visit.Waiting != null) Cancel();
            else Close();
        }

        protected override void OnClose() { _epoch++; }

        private bool Fresh(int epoch) => IsOpen && epoch == _epoch && _visit.Active;
        private string T(string key, LocArgs args = null) => Ui.Text.Format(key, args);

        public void Cancel()
        {
            if (!Fresh(_epoch) || _visit.Waiting == null) return;
            _visit.Cancel();
            _message = null;
            _result = T("trade.cancelled");
            Refresh();
        }

        public void Leave()
        {
            if (!Fresh(_epoch)) return;
            _visit.Leave();
            _epoch++;
            Close();
        }

        public void Refresh()
        {
            if (!Fresh(_epoch))
            {
                if (IsOpen) { _epoch++; Close(); }
                return;
            }

            _epoch++;
            int epoch = _epoch;
            bool ink = _visit.Site == TradeSite.InkStall;
            bool waiting = _visit.Waiting != null;
            _list.Clear();
            _panel.EnableInClassList("trade-ink", ink);
            Require<Label>("trade-title").text = T(ink ? "trade.stall" : "trade.market");
            Require<Label>("trade-balance").text = T("trade.balance", new LocArgs().With("coins", _visit.Coins).With("rerolls", _visit.Rerolls));
            Require<Label>("trade-health").text = T("trade.health", new LocArgs().With("health", _visit.Health).With("max", _visit.MaxHealth));
            var message = Require<Label>("trade-message");
            message.text = _message ?? (waiting ? T("trade.choose") : T(ink ? "trade.stallHint" : "trade.marketHint"));
            message.EnableInClassList("trade-error", _message != null);
            var result = Require<Label>("trade-result");
            result.text = _result ?? (_visit.Settled && ink ? T("trade.settled") : string.Empty);
            _incoming.style.display = waiting ? DisplayStyle.Flex : DisplayStyle.None;
            var cancel = Require<Button>("trade-cancel");
            cancel.text = T("trade.cancel");
            cancel.SetEnabled(waiting);
            var leave = Require<Button>("trade-leave");
            leave.text = T(waiting ? "trade.leavePending" : _visit.Settled ? "trade.goOn" : "trade.leave");
            leave.SetEnabled(true);
            RenderCloth(ink);
            RenderLines(epoch);
            RenderReplacement(epoch);
        }

        private void RenderCloth(bool ink)
        {
            Require<VisualElement>("trade-scene").style.display = ink ? DisplayStyle.Flex : DisplayStyle.None;
            var cloth = Require<VisualElement>("trade-cloth");
            cloth.EnableInClassList("trade-unfolded", _visit.PaidClue);
            Require<Label>("trade-cloth-mark").text = T(_visit.PaidClue ? "trade.cloth.paid" : "trade.cloth.fold");
            Require<Label>("trade-rumor").text = T("trade.rumor");
        }

        private void RenderLines(int epoch)
        {
            bool waiting = _visit.Waiting != null;
            for (int i = 0; i < _visit.Lines.Count; i++)
            {
                var entry = _visit.Lines[i];
                var line = new VisualElement();
                line.AddToClassList("trade-line");
                var state = _visit.Check(entry);
                bool sold = _visit.IsSold(entry) || state == TradeResult.Sold;
                if (sold) line.AddToClassList("trade-sold");
                _list.Add(line);
                if (entry.Item != null)
                {
                    RenderCard(line, _visit.Card(entry));
                }
                else
                {
                    AddText(line, T(entry.NameKey), "shards-heading trade-name");
                    AddText(line, T(entry.DescKey, new LocArgs().With("heal", _visit.HealPreview)), "trade-desc");
                }

                AddText(line, T("trade.price", new LocArgs().With("price", entry.Price)), "trade-price");
                string reason = Reason(state, entry.Price - _visit.Coins, entry.Kind);
                if (reason != null && !(waiting && _visit.Waiting != entry))
                {
                    AddText(line, reason, "trade-desc trade-error");
                }

                var button = new Button();
                button.name = "trade-buy-" + entry.Kind;
                button.AddToClassList("trade-button");
                bool resume = waiting && _visit.Waiting == entry;
                button.text = T(sold ? "trade.sold" : resume ? "trade.resume"
                    : state == TradeResult.Short ? "trade.short" : "trade.buy", new LocArgs().With("price", entry.Price));
                button.SetEnabled(Fresh(epoch) && (!waiting || resume));
                button.clicked += () => Buy(entry, epoch);
                line.Add(button);
            }
        }

        private string Reason(TradeResult state, int missing, Goods kind)
        {
            switch (state)
            {
                case TradeResult.Short: return T("trade.missing", new LocArgs().With("amount", missing));
                case TradeResult.FullHealth: return T("trade.full");
                case TradeResult.Unavailable: return T(kind == Goods.Reroll ? "trade.noPool" : "trade.unavailable");
                case TradeResult.Closed: return T("trade.closed");
                default: return null;
            }
        }

        private void Buy(TradeLine entry, int epoch)
        {
            if (!Fresh(epoch)) return;
            var state = _visit.Confirm(entry);
            if (state == TradeResult.ChooseSlot)
            {
                _message = null;
            }
            else if (state == TradeResult.Bought)
            {
                _message = null;
                _result = DoneText(entry);
            }
            else if (state == TradeResult.Sold) _message = T("trade.already");
            else _message = Reason(state, entry.Price - _visit.Coins, entry.Kind) ?? T("trade.closed");
            Refresh();
        }

        private string DoneText(TradeLine line)
        {
            if (line.Kind == Goods.Heal)
                return T("trade.doneHeal", new LocArgs().With("price", line.Price).With("heal", _visit.LastHeal).With("coins", _visit.Coins));
            if (line.Kind == Goods.Reroll)
                return T("trade.doneReroll", new LocArgs().With("price", line.Price).With("rerolls", _visit.Rerolls).With("coins", _visit.Coins));
            return T("trade.doneItem", new LocArgs().With("name", T(line.NameKey)).With("price", line.Price).With("coins", _visit.Coins));
        }

        private void RenderReplacement(int epoch)
        {
            _incoming.Clear();
            var entry = _visit.Waiting;
            if (entry == null) return;
            AddText(_incoming, T("trade.incoming"), "trade-section");
            RenderCard(_incoming, _visit.Card(entry));
            if (_visit.Slots.Count > 0)
            {
                AddText(_incoming, T("trade.slots"), "trade-section");
                for (int i = 0; i < _visit.Slots.Count; i++)
                {
                    var slot = _visit.Slots[i];
                    AddButton("trade-install-" + slot.Weapon.SlotIndex + "-" + slot.Slot,
                        T("trade.install", new LocArgs().With("weapon", T(slot.Weapon.Def.NameKey)).With("slot", slot.Slot + 1)),
                        epoch, () => Resolve(entry, () => _visit.Install(slot)));
                }
            }

            if (_visit.Replacements.Count > 0)
            {
                AddText(_incoming, T("trade.existing"), "trade-section");
                for (int i = 0; i < _visit.Replacements.Count; i++)
                {
                    var existing = _visit.Replacements[i];
                    var card = OwnedCard(existing);
                    RenderCard(_incoming, card);
                    string name = T(card.NameKey);
                    AddButton("trade-replace-" + i, T("trade.replace", new LocArgs().With("name", name)),
                        epoch, () => Resolve(entry, () => _visit.Replace(existing)));
                }
            }
        }

        private ItemCard OwnedCard(object item)
        {
            switch (item)
            {
                case WeaponInstance weapon: return ItemCards.ForWeapon(weapon);
                case ModInstance mod: return ItemCards.ForOwned(mod.Def, _market.Build);
                case RelicInstance relic: return ItemCards.ForOwned(relic.Def, _market.Build);
                case SkillInstance skill: return ItemCards.ForOwned(skill.Def, _market.Build);
                default: throw new ArgumentException("未知的替换物品:" + item, nameof(item));
            }
        }

        private void RenderCard(VisualElement parent, ItemCard card)
        {
            var name = new Label(T(card.NameKey));
            name.AddToClassList("shards-heading");
            name.AddToClassList("trade-name");
            name.AddToClassList(UiTheme.RarityClass(card.Rarity.ToString()));
            parent.Add(name);
            var tags = new VisualElement();
            tags.AddToClassList("trade-tags");
            parent.Add(tags);
            AddText(tags, T(card.RarityNameKey), "trade-tag");
            AddText(tags, T(card.Weapon != null ? card.Weapon.TypeNameKey : card.KindNameKey), "trade-tag");
            foreach (var tag in card.Tags) AddText(tags, T(tag.NameKey), "trade-tag");
            foreach (var part in card.Texts)
            {
                if (part.LabelKey != null) AddText(parent, T(part.LabelKey), "trade-label");
                AddText(parent, T(part.TextKey, part.Args), "trade-desc");
            }
        }

        private Label AddText(VisualElement parent, string text, string style)
        {
            var label = new Label(text);
            foreach (var name in style.Split(' ')) label.AddToClassList(name);
            parent.Add(label);
            return label;
        }

        private Button AddButton(string name, string text, int epoch, Action action)
        {
            var button = new Button { name = name };
            button.text = text;
            button.AddToClassList("trade-button");
            button.clicked += () => { if (Fresh(epoch) && _visit.Waiting != null) action(); };
            _incoming.Add(button);
            return button;
        }

        private void Resolve(TradeLine entry, Func<TradeResult> commit)
        {
            var outcome = commit();
            if (outcome != TradeResult.Bought)
            {
                _message = Reason(outcome, entry.Price - _visit.Coins, entry.Kind) ?? T("trade.unavailable");
                Refresh();
                return;
            }
            _message = null;
            _result = DoneText(entry);
            Refresh();
        }

    }
}
