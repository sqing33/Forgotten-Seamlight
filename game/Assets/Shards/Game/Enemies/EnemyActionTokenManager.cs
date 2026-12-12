using System;
using System.Collections.Generic;

namespace Shards.Game.Enemies
{
    /// <summary>
    /// 出手令牌管理器(任务 9.4,design.md D11):敌人起手之前必须先拿到令牌,拿到才进入起手(预警)。
    /// <list type="bullet">
    /// <item>令牌总数 <see cref="Cap"/> 是数据(difficulty.json 的 enemyRules.simultaneousAttacks),
    /// 其余敌人保持包围、走位或等待,所以同一时刻处于起手或攻击状态的敌人不会超过它。</item>
    /// <item>越肩与第一人称下,位于玩家视野外的近战敌人另有一个更小的令牌池 <see cref="OffscreenCap"/>,
    /// 由 <see cref="TryAcquire"/> 的 <c>offscreenMelee</c> 参数使用。</item>
    /// <item>令牌在进入起手时拿、离开生效窗口(进入收招)或被打断、死亡时还。</item>
    /// </list>
    /// 管理器不知道敌人长什么样,只按"谁"记账;房间换掉时 <see cref="Reset"/>。
    /// </summary>
    public sealed class EnemyActionTokenManager
    {
        private readonly HashSet<object> _holders = new HashSet<object>();
        private readonly HashSet<object> _offscreenHolders = new HashSet<object>();

        public EnemyActionTokenManager(int simultaneousAttacks, int offscreenMeleeAttacks)
        {
            Cap = Math.Max(1, simultaneousAttacks);
            OffscreenCap = Math.Max(1, Math.Min(offscreenMeleeAttacks, Cap));
        }

        /// <summary>同一时刻最多有几个敌人处于起手或攻击状态。</summary>
        public int Cap { get; }

        /// <summary>其中位于玩家视野外、发动近战的敌人最多有几个。</summary>
        public int OffscreenCap { get; }

        /// <summary>当前拿着令牌的敌人数。</summary>
        public int ActiveCount => _holders.Count;

        /// <summary>当前拿着视野外近战令牌的敌人数。</summary>
        public int OffscreenActiveCount => _offscreenHolders.Count;

        /// <summary>到目前为止同时拿着令牌的最大数量(测试与调试用)。</summary>
        public int PeakActive { get; private set; }

        /// <summary>到目前为止同时拿着视野外令牌的最大数量。</summary>
        public int PeakOffscreen { get; private set; }

        /// <summary>
        /// 为 <paramref name="holder"/> 取一个令牌。已经拿着时直接返回真。
        /// 总数已满、或 <paramref name="offscreenMelee"/> 为真而视野外的池已满时返回假。
        /// </summary>
        public bool TryAcquire(object holder, bool offscreenMelee = false)
        {
            if (holder == null)
            {
                throw new ArgumentNullException(nameof(holder));
            }

            if (_holders.Contains(holder))
            {
                return true;
            }

            if (_holders.Count >= Cap)
            {
                return false;
            }

            if (offscreenMelee && _offscreenHolders.Count >= OffscreenCap)
            {
                return false;
            }

            _holders.Add(holder);
            if (offscreenMelee)
            {
                _offscreenHolders.Add(holder);
            }

            PeakActive = Math.Max(PeakActive, _holders.Count);
            PeakOffscreen = Math.Max(PeakOffscreen, _offscreenHolders.Count);
            return true;
        }

        /// <summary>还令牌;没有拿着时什么都不做。</summary>
        public void Release(object holder)
        {
            if (holder == null)
            {
                return;
            }

            _holders.Remove(holder);
            _offscreenHolders.Remove(holder);
        }

        public bool Holds(object holder) => holder != null && _holders.Contains(holder);

        /// <summary>清空(换房间、清房)。</summary>
        public void Reset()
        {
            _holders.Clear();
            _offscreenHolders.Clear();
        }
    }
}
