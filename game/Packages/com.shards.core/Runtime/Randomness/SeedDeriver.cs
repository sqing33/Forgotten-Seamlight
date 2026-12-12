using System;

namespace Shards.Core.Randomness
{
    /// <summary>子种子的用途名。用途名参与派生,不同用途的子流互不相关。</summary>
    public static class SeedPurposes
    {
        /// <summary>房间模板选择。</summary>
        public const string Template = "template";

        /// <summary>门的生成。</summary>
        public const string Doors = "doors";

        /// <summary>奖励候选。</summary>
        public const string Rewards = "rewards";

        /// <summary>敌人编组。</summary>
        public const string Enemies = "enemies";

        /// <summary>房间自己的子种子:游戏层在房间内需要可复现的随机时使用。</summary>
        public const string Room = "room";

        /// <summary>战斗内随机(暴击等)。不参与复现保证。</summary>
        public const string Combat = "combat";
    }

    /// <summary>
    /// 按"种子 + 用途 + 房间位置 + 选择序号"派生子种子。
    /// 混合函数固定在这份代码里(SplitMix64 的终混函数与 FNV-1a),结果不随平台或运行时版本变化。
    /// </summary>
    public static class SeedDeriver
    {
        private const ulong GoldenGamma = 0x9E3779B97F4A7C15UL;
        private const ulong FnvOffset = 14695981039346656037UL;
        private const ulong FnvPrime = 1099511628211UL;

        /// <summary>派生子种子。</summary>
        /// <param name="runSeed">一局的种子。</param>
        /// <param name="purpose">用途名,见 <see cref="SeedPurposes"/>;也可以是自定义的非空字符串。</param>
        /// <param name="roomIndex">房间在一局中的位置,从 0 起。</param>
        /// <param name="choiceIndex">同一位置上的选择序号(例如第几扇门、第几次候选),从 0 起。</param>
        public static ulong Derive(ulong runSeed, string purpose, int roomIndex, int choiceIndex)
        {
            if (string.IsNullOrEmpty(purpose))
            {
                throw new ArgumentException("用途名不能为空。", nameof(purpose));
            }

            unchecked
            {
                ulong h = Mix(runSeed + GoldenGamma);
                h = Mix(h ^ HashString(purpose));
                h = Mix(h + GoldenGamma * ((ulong)(uint)roomIndex + 1UL));
                h = Mix(h ^ (0xD6E8FEB86659FD93UL * ((ulong)(uint)choiceIndex + 1UL)));
                return h;
            }
        }

        /// <summary>SplitMix64 的终混函数。</summary>
        public static ulong Mix(ulong z)
        {
            unchecked
            {
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }
        }

        /// <summary>字符串的 64 位 FNV-1a 哈希(按 UTF-16 码元逐个混入,不依赖运行时的字符串哈希)。</summary>
        public static ulong HashString(string text)
        {
            if (text == null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            unchecked
            {
                ulong hash = FnvOffset;
                for (int i = 0; i < text.Length; i++)
                {
                    char c = text[i];
                    hash ^= (byte)(c & 0xFF);
                    hash *= FnvPrime;
                    hash ^= (byte)(c >> 8);
                    hash *= FnvPrime;
                }

                return hash;
            }
        }
    }

    /// <summary>
    /// 一局的随机源。生成类的随机(模板、门、奖励候选、敌人编组)每次按位置派生独立的子流,
    /// 只取决于种子和玩家的选择路径;战斗内随机使用单独的一条流,消耗多少都不影响生成结果。
    /// </summary>
    public sealed class RunRandom
    {
        public RunRandom(ulong seed)
        {
            Seed = seed;
            Combat = new Rng(SeedDeriver.Derive(seed, SeedPurposes.Combat, 0, 0));
        }

        /// <summary>这一局的种子。</summary>
        public ulong Seed { get; }

        /// <summary>战斗内随机使用的流(暴击等)。不参与复现保证。</summary>
        public Rng Combat { get; }

        /// <summary>派生一个子种子。</summary>
        public ulong DeriveSeed(string purpose, int roomIndex, int choiceIndex)
        {
            return SeedDeriver.Derive(Seed, purpose, roomIndex, choiceIndex);
        }

        /// <summary>为给定用途与位置新建一条子流。同样的参数总是得到从头开始的同一条序列。</summary>
        public Rng CreateStream(string purpose, int roomIndex, int choiceIndex)
        {
            return new Rng(DeriveSeed(purpose, roomIndex, choiceIndex));
        }

        /// <summary>为给定用途与房间位置新建一条子流(选择序号为 0)。</summary>
        public Rng CreateStream(string purpose, int roomIndex)
        {
            return CreateStream(purpose, roomIndex, 0);
        }
    }
}
