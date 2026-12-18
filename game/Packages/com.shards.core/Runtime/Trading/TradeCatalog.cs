using System;
using System.Collections.Generic;
using Shards.Core.Data;

namespace Shards.Core.Trading
{
    /// <summary>
    /// 局内交易与事件的候选目录(C01):普通集市固定提供治疗、模组、重掷、遗物、武器五类商品,
    /// 且全部层都可用;事件摊至少提供两种标明成本与收益的付费选项,并可无损离开。
    /// </summary>
    public static class TradeCatalog
    {
        /// <summary>集市固定提供的五类商品。</summary>
        public static readonly Goods[] MarketGoods =
        {
            Goods.Heal, Goods.Mod, Goods.Reroll, Goods.Relic, Goods.Weapon,
        };

        /// <summary>事件摊至少要有的付费参与选项数。</summary>
        public const int MinPaidEventOptions = 2;

        /// <summary>这个交易点在这一层是否开放该类商品。五类商品全层可用,事件选项全层可用。</summary>
        public static bool IsAvailableOnLayer(TradeSite site, Goods good, int layer)
        {
            if (layer < 1) return false;
            if (site == TradeSite.Market) return Array.IndexOf(MarketGoods, good) >= 0;
            return site == TradeSite.InkStall && (good == Goods.Heal || good == Goods.Reroll);
        }

        /// <summary>这一层这个交易点的全部候选行:标明价格与说明键,费用与收益由界面直接展示。</summary>
        public static IReadOnlyList<TradeLine> LinesFor(ContentDatabase db, TradeSite site, int layer)
        {
            if (db == null) throw new ArgumentNullException(nameof(db));
            if (site == TradeSite.InkStall)
            {
                return Array.AsReadOnly(new[]
                {
                    new TradeLine(Goods.Heal, 8, nameKey: "trade.wash.name", descKey: "trade.wash.desc"),
                    new TradeLine(Goods.Reroll, 12, nameKey: "trade.copy.name", descKey: "trade.copy.desc"),
                });
            }

            return Array.AsReadOnly(new[]
            {
                new TradeLine(Goods.Heal, 6),
                new TradeLine(Goods.Mod, 10, db.Mods.Get("mod.lightweight")),
                new TradeLine(Goods.Reroll, 12),
                new TradeLine(Goods.Relic, 14, db.Relics.Get("relic.sewing_kit")),
                new TradeLine(Goods.Weapon, 16, db.Weapons.Get("weapon.rapier")),
            });
        }
    }
}
