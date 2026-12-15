using System;
using System.Collections.Generic;
using Shards.Core.Build;
using Shards.Core.Data;
using Shards.Core.Run;
using Shards.Core.Weapons;

namespace Shards.Core.Trading
{
    public sealed class TradeLine
    {
        internal TradeLine(Goods kind, int price, ContentDef item = null, string nameKey = null, string descKey = null)
        {
            Kind = kind;
            Price = price;
            Item = item;
            NameKey = nameKey ?? item?.NameKey ?? ("trade." + kind.ToString().ToLowerInvariant() + ".name");
            // 物品说明由 ItemCard 给出（模组没有统一的 descKey）；只有治疗与重掷这类服务行用固定说明键。
            DescKey = descKey ?? (item == null ? "trade." + kind.ToString().ToLowerInvariant() + ".desc" : null);
        }

        public Goods Kind { get; }
        public int Price { get; }
        public ContentDef Item { get; }
        public string NameKey { get; }
        public string DescKey { get; }
        public const Rarity BladeQuality = Rarity.Rare;
    }

    /// <summary>一次交互。Close 仅中断，Leave 才确认拒绝；重新打开按房间账本恢复售罄状态。</summary>
    public sealed class TradeVisit
    {
        private readonly RunMarket _market;
        private PendingAcquisition _pending;
        private TradeLine _waiting;
        private WeaponInstance _blade;
        private PlayerBuild Build => _market.Build;
        public string RoomId { get; }
        public TradeSite Site { get; }
        public IReadOnlyList<TradeLine> Lines { get; }
        public int Coins => _market.Coins;
        public int Rerolls => _market.Rerolls;
        public float Health => Build.Player.Health;
        public float MaxHealth => Build.Player.MaxHealth;
        public float HealPreview => Math.Min(20f, Math.Max(0f, MaxHealth - Health));
        public float LastHeal { get; private set; }
        public bool PaidClue => Site == TradeSite.InkStall && _market.Paid(RoomId);
        public bool Settled => Site == TradeSite.InkStall && _market.Resolved(RoomId);
        public bool Active => _market.IsActive(this);
        public TradeLine Waiting => _waiting;
        public IReadOnlyList<object> Replacements => _pending?.Candidates ?? Array.Empty<object>();
        public IReadOnlyList<ModSlotRef> Slots => _pending?.EmptySlots ?? Array.Empty<ModSlotRef>();

        internal TradeVisit(RunMarket market, string roomId, TradeSite site)
        {
            _market = market;
            RoomId = roomId;
            Site = site;
            var db = Build.Content;
            Lines = Array.AsReadOnly(site == TradeSite.InkStall ? new[]
            {
                new TradeLine(Goods.Heal, 8, nameKey: "trade.wash.name", descKey: "trade.wash.desc"),
                new TradeLine(Goods.Reroll, 12, nameKey: "trade.copy.name", descKey: "trade.copy.desc")
            } : new[]
            {
                new TradeLine(Goods.Heal, 6), new TradeLine(Goods.Mod, 10, db.Mods.Get("mod.lightweight")),
                new TradeLine(Goods.Reroll, 12), new TradeLine(Goods.Relic, 14, db.Relics.Get("relic.sewing_kit")),
                new TradeLine(Goods.Weapon, 16, db.Weapons.Get("weapon.rapier"))
            });
        }

        internal string Key(TradeLine line) => RoomId + "/" + Site + "/" + line.Kind;
        public bool IsSold(TradeLine line) => _market.Sold(Key(line));
        public ItemCard Card(TradeLine line)
        {
            if (line.Item is WeaponDef def)
            {
                _blade ??= Build.Weapons.Create(def, TradeLine.BladeQuality);
                return ItemCards.ForWeapon(_blade);
            }
            return line.Item == null ? null : ItemCards.ForOffer(line.Item, Build);
        }

        public TradeResult Check(TradeLine line)
        {
            if (!Active || Build.Player.IsDead || Build.EnemiesAlive) return TradeResult.Closed;
            if (line == null || !Contains(line) || (_waiting != null && _waiting != line)) return TradeResult.Unavailable;
            // 待替换期间构筑仍满栏，CanAcquire 会为假；这一行只等玩家选替换/装槽，仍按原价可成交。
            if (_waiting == line && _pending != null) return Coins < line.Price ? TradeResult.Short : TradeResult.ChooseSlot;
            if (Settled || IsSold(line)) return TradeResult.Sold;
            if (line.Kind == Goods.Heal && HealPreview <= 0f) return TradeResult.FullHealth;
            if (line.Kind == Goods.Reroll && !_market.CanOfferInkStall) return TradeResult.Unavailable;
            if (line.Item != null && (!_market.Unlocked(line.Item) || !Build.CanAcquire(line.Item))) return TradeResult.Unavailable;
            if (line.Item is WeaponDef weapon && !RewardGenerator.AllowedQualities(Build, weapon).Contains(TradeLine.BladeQuality))
                return TradeResult.Unavailable;
            return Coins < line.Price ? TradeResult.Short : TradeResult.Ready;
        }

        private bool Contains(TradeLine line)
        {
            foreach (var item in Lines) if (item == line) return true;
            return false;
        }

        public TradeResult Confirm(TradeLine line)
        {
            if (!Active || Build.Player.IsDead || Build.EnemiesAlive) return TradeResult.Closed;
            if (_waiting != null && _waiting == line) return _pending != null ? TradeResult.ChooseSlot : TradeResult.Unavailable;
            return _market.Commit(this, line, () =>
            {
                if (line.Kind == Goods.Heal)
                {
                    LastHeal = Build.Player.Heal(HealPreview);
                    return LastHeal > 0f ? TradeResult.Bought : TradeResult.FullHealth;
                }
                if (line.Kind == Goods.Reroll) return TradeResult.Bought;
                var result = line.Item is WeaponDef weapon
                    ? Build.Weapons.PickUp(_blade ??= Build.Weapons.Create(weapon, TradeLine.BladeQuality))
                    : Build.Acquire(line.Item);
                if (result.Pending == null) return result.Succeeded ? TradeResult.Bought : TradeResult.Unavailable;
                _pending = result.Pending;
                _waiting = line;
                return TradeResult.ChooseSlot;
            });
        }

        public TradeResult Replace(object old) => Resolve(p => p.Replace(old));
        public TradeResult Install(ModSlotRef slot) => Resolve(p => p.PlaceInSlot(slot.Weapon, slot.Slot));

        private TradeResult Resolve(Func<PendingAcquisition, AcquireResult> resolve)
        {
            if (_pending == null) return TradeResult.Unavailable;
            return _market.Commit(this, _waiting, () =>
            {
                if (_pending == null || !resolve(_pending).Succeeded) return TradeResult.Unavailable;
                _pending = null;
                _waiting = null;
                return TradeResult.Bought;
            }, true);
        }

        public void Cancel()
        {
            if (!Active) return;
            _pending?.Abandon();
            _pending = null;
            _waiting = null;
        }

        public void Close() { Cancel(); _market.Close(this, false); }
        public void Leave() { Cancel(); _market.Close(this, true); }
    }
}
