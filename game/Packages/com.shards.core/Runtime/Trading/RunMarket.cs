using System;
using System.Collections.Generic;
using System.Linq;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Run;
using Shards.Core.Weapons;

namespace Shards.Core.Trading
{
    public enum TradeSite { Market, InkStall }
    public enum Goods { Heal, Mod, Reroll, Relic, Weapon }
    public enum TradeResult { Ready, Bought, ChooseSlot, Sold, Short, FullHealth, Unavailable, Closed }

    // 仅含已确定的交易事实。宿主与同一节点的构筑、生命、当前奖励一起保存，不重放获取效果。
    [Serializable]
    public sealed class TradeLedger
    {
        public int Coins;
        public int Rerolls;
        public List<string> Income = new List<string>();
        public List<string> Sold = new List<string>();
        public List<string> Declined = new List<string>();
        public List<string> Redraws = new List<string>();

        internal TradeLedger Copy() => new TradeLedger
        {
            Coins = Coins, Rerolls = Rerolls, Income = new List<string>(Income), Sold = new List<string>(Sold),
            Declined = new List<string>(Declined), Redraws = new List<string>(Redraws)
        };
    }

    /// <summary>绑定一次出发的构筑。房间 ID 由宿主给定，须含层、房位和分支，不使用场景对象的实例号。</summary>
    public sealed class RunMarket
    {
        private TradeLedger _book;
        private readonly Func<bool> _hasFutureChoice;
        private readonly Predicate<ContentDef> _unlocked;
        private TradeVisit _active;
        private bool _busy;
        public PlayerBuild Build { get; }
        public int Coins => _book.Coins;
        public int Rerolls => _book.Rerolls;
        public bool Ended { get; private set; }

        // hasFutureChoice 由门规划器按剩余路线提供；本模块另验正式表和当前解锁集。
        public RunMarket(PlayerBuild build, Func<bool> hasFutureChoice, Predicate<ContentDef> unlocked = null,
            TradeLedger restored = null)
        {
            Build = build ?? throw new ArgumentNullException(nameof(build));
            _hasFutureChoice = hasFutureChoice ?? throw new ArgumentNullException(nameof(hasFutureChoice));
            _unlocked = unlocked ?? (_ => true);
            _book = restored?.Copy() ?? new TradeLedger();
            if (Coins < 0 || Rerolls < 0) throw new ArgumentException(nameof(restored));
        }

        public TradeLedger Capture()
        {
            if (_busy) throw new InvalidOperationException("请在交易完成后捕获账本。");
            return _book.Copy();
        }

        public bool Credit(string sourceId, int coins)
        {
            if (Ended || _busy || string.IsNullOrWhiteSpace(sourceId) || coins <= 0 || coins > int.MaxValue - Coins
                || _book.Income.Contains(sourceId)) return false;
            _book.Income.Add(sourceId);
            _book.Coins += coins;
            return true;
        }

        /// <summary>永久天赋的额外重掷:按来源幂等,同一局断点恢复不会重复发放。</summary>
        public bool CreditRerolls(string sourceId, int count)
        {
            if (Ended || _busy || string.IsNullOrWhiteSpace(sourceId) || count <= 0 || count > int.MaxValue - Rerolls
                || _book.Income.Contains(sourceId)) return false;
            _book.Income.Add(sourceId);
            _book.Rerolls += count;
            return true;
        }

        private List<ContentDef> EligibleMods() => RewardGenerator.Eligible(Build, RewardCategory.Mod)
            .Where(d => _unlocked(d)).ToList();

        public bool CanOfferInkStall => !Ended && _hasFutureChoice() && Rerolls < int.MaxValue
            && EligibleMods().Count >= 2 * Build.Content.Run.Rewards.Choices;

        public TradeVisit Open(string roomId, TradeSite site) => Open(roomId, site, 1);

        public TradeVisit Open(string roomId, TradeSite site, int layer)
        {
            if (Ended || _busy || Build.Player.IsDead || Build.EnemiesAlive || string.IsNullOrWhiteSpace(roomId)) return null;
            if (_active != null && _active.RoomId == roomId && _active.Site == site) return _active;
            if (site == TradeSite.InkStall && !Resolved(roomId) && !CanOfferInkStall) return null;
            _active?.Close();
            return _active = new TradeVisit(this, roomId, site, layer);
        }

        public void EndRun()
        {
            if (_busy) throw new InvalidOperationException("请在交易完成后结束本局。");
            _active?.Close();
            Ended = true;
            _book = new TradeLedger();
        }

        internal bool IsActive(TradeVisit visit) => visit == _active && !_busy && !Ended;
        internal void Close(TradeVisit visit, bool decline)
        {
            if (!IsActive(visit)) return;
            if (decline && visit.Site == TradeSite.InkStall && !Resolved(visit.RoomId)) _book.Declined.Add(visit.RoomId);
            _active = null;
        }

        internal bool Sold(string id) => _book.Sold.Contains(id);
        internal bool Paid(string room) => Sold(room + "/InkStall/Heal") || Sold(room + "/InkStall/Reroll");
        internal bool Resolved(string room) => Paid(room) || _book.Declined.Contains(room);
        internal bool Unlocked(ContentDef def) => _unlocked(def);

        // 先锁重入，再走正式构筑决策。未成功（包括等待替换）不改账，治疗通知在落账后发布。
        internal TradeResult Commit(TradeVisit visit, TradeLine line, Func<TradeResult> deliver, bool resolving = false)
        {
            if (!IsActive(visit) || Build.EnemiesAlive || Build.Player.IsDead) return TradeResult.Closed;
            var state = visit.Check(line);
            if (resolving ? state != TradeResult.ChooseSlot : state != TradeResult.Ready) return state;
            _busy = true;
            try
            {
                var result = deliver();
                if (result != TradeResult.Bought) return result;
                _book.Coins -= line.Price;
                _book.Sold.Add(visit.Key(line));
                if (line.Kind == Goods.Reroll) _book.Rerolls++;
                if (line.Kind == Goods.Heal)
                    Build.Context.Bus.Publish(new UnitHealedEvent(Build.Player, visit.LastHeal, visit));
                return result;
            }
            finally { _busy = false; }
        }

        /// <summary>样局 2.6 的普通模组三选一。先生成完整新组，再封存旧组。操作 ID 包含奖励 ID 和换组前的轮次。</summary>
        public bool TryRedrawMods(string operationId, RewardOffer current, Shards.Core.Randomness.Rng stream,
            out RewardOffer next)
        {
            next = current;
            if (Ended || _busy || Rerolls == 0 || string.IsNullOrWhiteSpace(operationId) || _book.Redraws.Contains(operationId)
                || current == null || current.Category != RewardCategory.Mod || current.Bonus == HardRewardBonus.RarityUp
                || current.IsResolved || current.Pending != null || current.PicksTaken != 0 || stream == null) return false;
            int count = current.Candidates.Count;
            var pool = EligibleMods();
            if (count != Build.Content.Run.Rewards.Choices || pool.Count < 2 * count) return false;
            foreach (var card in current.Candidates)
                if (!pool.Remove(card.Def)) return false;
            var cards = new List<RewardCandidate>();
            var rarity = Build.Config.RarityWeights;
            var weights = rarity.GetWeights(current.RoomTier, current.Floor);
            while (cards.Count < count)
            {
                var mod = (ModDef)rarity.Pick(stream, pool, weights);
                pool.Remove(mod);
                cards.Add(new RewardCandidate(mod, ItemKind.Mod, mod.Rarity ?? Rarity.Common, null));
            }
            next = new RewardOffer(Build, current.Category, current.RoomTier, current.Floor, current.Bonus,
                cards, current.PicksAllowed, 0f);
            current.Skip();
            _book.Redraws.Add(operationId);
            _book.Rerolls--;
            return true;
        }
    }
}
