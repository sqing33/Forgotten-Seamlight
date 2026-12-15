using System;
using System.Collections.Generic;

namespace Shards.Core.Randomness
{
    /// <summary>
    /// 规则核心自带的伪随机数生成器(PCG32,XSH-RR 64/32)。
    /// 算法固定在这份代码里,同一个种子在任何平台、任何版本上给出同一个序列。
    /// 规则代码一律使用它,不使用 System.Random 或引擎的随机。
    /// </summary>
    public sealed class Rng
    {
        private const ulong Multiplier = 6364136223846793005UL;

        /// <summary>未指定流编号时使用的默认流。</summary>
        public const ulong DefaultStream = 0xDA3E39CB94B95BDBUL;

        private ulong _state;
        private ulong _increment;

        public Rng(ulong seed) : this(seed, DefaultStream)
        {
        }

        /// <param name="seed">种子。</param>
        /// <param name="stream">流编号。同一种子、不同流编号得到互不相关的序列。</param>
        public Rng(ulong seed, ulong stream)
        {
            unchecked
            {
                _state = 0UL;
                _increment = (stream << 1) | 1UL;
                NextUInt();
                _state += seed;
                NextUInt();
            }
        }

        private Rng(ulong state, ulong increment, bool raw)
        {
            _state = state;
            _increment = increment;
        }

        /// <summary>当前内部状态的快照,可用于保存后原样恢复。</summary>
        public RngState State
        {
            get { return new RngState(_state, _increment); }
        }

        /// <summary>从快照恢复一个生成器,后续序列与取快照时完全相同。</summary>
        public static Rng FromState(RngState state)
        {
            return new Rng(state.State, state.Increment, true);
        }

        // 恢复时保留战斗环境持有的生成器引用。
        internal void Restore(RngState state)
        {
            if ((state.Increment & 1UL) == 0) throw new InvalidOperationException("无效的随机流。");
            _state = state.State;
            _increment = state.Increment;
        }

        /// <summary>下一个 32 位无符号整数,均匀分布。</summary>
        public uint NextUInt()
        {
            unchecked
            {
                ulong old = _state;
                _state = old * Multiplier + _increment;
                uint xorShifted = (uint)(((old >> 18) ^ old) >> 27);
                int rot = (int)(old >> 59);
                return (xorShifted >> rot) | (xorShifted << ((-rot) & 31));
            }
        }

        /// <summary>下一个 64 位无符号整数。</summary>
        public ulong NextULong()
        {
            ulong high = NextUInt();
            ulong low = NextUInt();
            return (high << 32) | low;
        }

        /// <summary>[0, maxExclusive) 内的均匀整数,无取模偏差。</summary>
        public int NextInt(int maxExclusive)
        {
            if (maxExclusive <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxExclusive), "上界必须大于 0。");
            }

            return (int)NextBounded((uint)maxExclusive);
        }

        /// <summary>[minInclusive, maxExclusive) 内的均匀整数。</summary>
        public int NextInt(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive)
            {
                throw new ArgumentOutOfRangeException(nameof(maxExclusive), "上界必须大于下界。");
            }

            uint range = unchecked((uint)(maxExclusive - minInclusive));
            return unchecked((int)(minInclusive + NextBounded(range)));
        }

        /// <summary>[0, 1) 内的均匀单精度数,精度 2^-24。</summary>
        public float NextFloat()
        {
            return (NextUInt() >> 8) * (1f / 16777216f);
        }

        /// <summary>[0, 1) 内的均匀双精度数,精度 2^-53。</summary>
        public double NextDouble()
        {
            return (NextULong() >> 11) * (1.0 / 9007199254740992.0);
        }

        /// <summary>[minInclusive, maxExclusive) 内的均匀单精度数。</summary>
        public float NextFloat(float minInclusive, float maxExclusive)
        {
            return minInclusive + (maxExclusive - minInclusive) * NextFloat();
        }

        /// <summary>
        /// 以给定概率返回 true。概率不大于 0 或不小于 1 时结果确定,但同样消耗一次随机数,
        /// 这样调用方的后续序列不会因为概率取到边界值而错位。
        /// </summary>
        public bool Chance(float probability)
        {
            float roll = NextFloat();
            return roll < probability;
        }

        /// <summary>从列表中均匀取一个元素。</summary>
        public T Pick<T>(IReadOnlyList<T> items)
        {
            if (items == null || items.Count == 0)
            {
                throw new ArgumentException("列表不能为空。", nameof(items));
            }

            return items[NextInt(items.Count)];
        }

        /// <summary>
        /// 按权重取一个下标。权重为 0 或负数的项不会被取到;全部权重都不为正时抛出异常。
        /// </summary>
        public int PickWeightedIndex(IReadOnlyList<float> weights)
        {
            if (weights == null || weights.Count == 0)
            {
                throw new ArgumentException("权重列表不能为空。", nameof(weights));
            }

            double total = 0.0;
            for (int i = 0; i < weights.Count; i++)
            {
                if (weights[i] > 0f)
                {
                    total += weights[i];
                }
            }

            if (total <= 0.0)
            {
                throw new ArgumentException("至少要有一个正的权重。", nameof(weights));
            }

            double roll = NextDouble() * total;
            int last = -1;
            for (int i = 0; i < weights.Count; i++)
            {
                if (weights[i] <= 0f)
                {
                    continue;
                }

                last = i;
                roll -= weights[i];
                if (roll < 0.0)
                {
                    return i;
                }
            }

            // 浮点误差导致没有落进任何区间时,归到最后一个有效项。
            return last;
        }

        /// <summary>原地洗牌(Fisher–Yates)。</summary>
        public void Shuffle<T>(IList<T> items)
        {
            if (items == null)
            {
                throw new ArgumentNullException(nameof(items));
            }

            for (int i = items.Count - 1; i > 0; i--)
            {
                int j = NextInt(i + 1);
                T tmp = items[i];
                items[i] = items[j];
                items[j] = tmp;
            }
        }

        private uint NextBounded(uint bound)
        {
            unchecked
            {
                // 拒绝采样:丢掉会造成取模偏差的那一小段。
                uint threshold = (uint)(-(int)bound) % bound;
                while (true)
                {
                    uint r = NextUInt();
                    if (r >= threshold)
                    {
                        return r % bound;
                    }
                }
            }
        }
    }

    /// <summary>生成器内部状态的快照。</summary>
    public readonly struct RngState : IEquatable<RngState>
    {
        [Newtonsoft.Json.JsonConstructor]
        public RngState(ulong state, ulong increment)
        {
            State = state;
            Increment = increment;
        }

        public ulong State { get; }

        public ulong Increment { get; }

        public bool Equals(RngState other)
        {
            return State == other.State && Increment == other.Increment;
        }

        public override bool Equals(object obj)
        {
            return obj is RngState other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                return (State.GetHashCode() * 397) ^ Increment.GetHashCode();
            }
        }
    }
}
