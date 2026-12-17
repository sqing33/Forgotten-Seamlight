using System;

namespace Shards.Core.Difficulty
{
    /// <summary>
    /// 一个房间的难度:在生成通向它的门时按当时的战力算出,之后不再改变(D13、D14)。
    /// </summary>
    public sealed class RoomDifficulty
    {
        internal RoomDifficulty(RoomPosition position, DifficultyTier tier, float playerPower, float expectedPower, float baseBudget, float multiplier)
        {
            Position = position;
            Tier = tier;
            PlayerPower = playerPower;
            ExpectedPower = expectedPower;
            BaseBudget = baseBudget;
            Multiplier = multiplier;
            Budget = baseBudget * multiplier;
        }

        public RoomPosition Position { get; }

        public DifficultyTier Tier { get; }

        /// <summary>计算时使用的玩家战力评分。</summary>
        public float PlayerPower { get; }

        /// <summary>这个位置的预期战力。</summary>
        public float ExpectedPower { get; }

        /// <summary>这个位置的基准难度预算。Boss 房间为 0(Boss 只按倍率调生命与伤害)。</summary>
        public float BaseBudget { get; }

        /// <summary>实际难度相对基准难度的倍率。</summary>
        public float Multiplier { get; }

        /// <summary>房间预算 = 基准预算 × 倍率。Boss 房间为 0。</summary>
        public float Budget { get; }
    }

    /// <summary>
    /// 难度倍率与房间预算的计算(D14)。纯函数:只取决于参数表、战力评分、房间位置和难度档。
    /// 战力评分在这里是输入,由战力评分模块给出。
    /// </summary>
    public static class DifficultyCalculator
    {
        /// <summary>
        /// 难度倍率 = clamp(1 + 跟随系数 × (战力 / 预期战力 − 1), 下限, 上限)。
        /// </summary>
        public static float FollowMultiplier(DifficultyConfig config, float playerPower, float expectedPower, float followCoefficient)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            if (!(playerPower >= 0f) || float.IsInfinity(playerPower))
            {
                throw new ArgumentOutOfRangeException(nameof(playerPower), "战力评分不能为负,也不能是无穷大。");
            }

            if (!(expectedPower > 0f))
            {
                throw new ArgumentOutOfRangeException(nameof(expectedPower), "预期战力必须大于 0。");
            }

            float raw = 1f + followCoefficient * (playerPower / expectedPower - 1f);
            return Math.Max(config.MinMultiplier, Math.Min(config.MaxMultiplier, raw));
        }

        /// <summary>
        /// 高难门出现的概率(dynamic-difficulty"高难门"):战力不高于预期战力时为 0;
        /// 高于时随领先幅度线性增加,不超过上限。
        /// </summary>
        public static float HardDoorChance(DifficultyConfig config, float playerPower, float expectedPower)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            if (!(playerPower >= 0f) || float.IsInfinity(playerPower))
            {
                throw new ArgumentOutOfRangeException(nameof(playerPower), "战力评分不能为负,也不能是无穷大。");
            }

            if (!(expectedPower > 0f))
            {
                throw new ArgumentOutOfRangeException(nameof(expectedPower), "预期战力必须大于 0。");
            }

            float lead = playerPower / expectedPower - 1f;
            if (!(lead > 0f))
            {
                return 0f;
            }

            HardDoorConfig hardDoor = config.HardDoor;
            return Math.Max(0f, Math.Min(hardDoor.MaxChance, hardDoor.BaseChance + hardDoor.ChancePerLead * lead));
        }

        /// <summary>某个房间位置的预期战力。难度表里没有这个位置时抛出异常。</summary>
        public static float ExpectedPower(DifficultyConfig config, RoomPosition position)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            LayerDifficultyDef layer = config.FindLayer(position.Layer);
            if (layer == null)
            {
                throw new ArgumentOutOfRangeException(nameof(position), "难度表里没有第 " + position.Layer + " 层。");
            }

            if (position.IsBoss)
            {
                return layer.Boss.ExpectedPower;
            }

            if (position.Room < 1 || position.Room > layer.Rooms.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(position), "难度表的第 " + position.Layer + " 层只有 " + layer.Rooms.Count + " 个房间位置,没有第 " + position.Room + " 个。");
            }

            return layer.Rooms[position.Room - 1].ExpectedPower;
        }

        /// <summary>
        /// 由(战力评分、房间位置、难度档)得出房间的难度倍率与预算。
        /// 普通档部分跟随战力;高难档用固定的更高倍率;Boss 房间用更低的跟随系数,没有高难档。
        /// 难度表里没有这个位置时抛出异常,不做外推。
        /// </summary>
        /// <summary>
        /// 固定难度:实敌=基准,倍率锁在 1.0,不随战力变化。固定难度没有高难档。
        /// </summary>
        public static RoomDifficulty EvaluateFixed(DifficultyConfig config, float playerPower, RoomPosition position, DifficultyTier tier)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            if (tier != DifficultyTier.Normal)
            {
                throw new ArgumentException("固定难度模式没有高难档。", nameof(tier));
            }

            LayerDifficultyDef layer = config.FindLayer(position.Layer);
            if (layer == null)
            {
                throw new ArgumentOutOfRangeException(nameof(position), "难度表里没有第 " + position.Layer + " 层。");
            }

            float expected;
            float baseBudget;
            if (position.IsBoss)
            {
                if (layer.Boss == null)
                {
                    throw new InvalidOperationException("难度表的第 " + position.Layer + " 层缺少 Boss 位置。");
                }

                expected = layer.Boss.ExpectedPower;
                baseBudget = 0f;
            }
            else
            {
                if (position.Room < 1 || position.Room > layer.Rooms.Count)
                {
                    throw new ArgumentOutOfRangeException(nameof(position), "难度表的第 " + position.Layer + " 层只有 " + layer.Rooms.Count + " 个房间位置,没有第 " + position.Room + " 个。");
                }

                RoomDifficultyDef room = layer.Rooms[position.Room - 1];
                expected = room.ExpectedPower;
                baseBudget = room.BaseBudget;
            }

            return new RoomDifficulty(position, tier, playerPower, expected, baseBudget, 1f);
        }

        public static RoomDifficulty Evaluate(DifficultyConfig config, float playerPower, RoomPosition position, DifficultyTier tier)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            LayerDifficultyDef layer = config.FindLayer(position.Layer);
            if (layer == null)
            {
                throw new ArgumentOutOfRangeException(nameof(position), "难度表里没有第 " + position.Layer + " 层。");
            }

            if (position.IsBoss)
            {
                if (tier != DifficultyTier.Normal)
                {
                    throw new ArgumentException("Boss 房间没有高难档。", nameof(tier));
                }

                float bossExpected = layer.Boss.ExpectedPower;
                float bossMultiplier = FollowMultiplier(config, playerPower, bossExpected, config.BossFollowCoefficient);
                return new RoomDifficulty(position, tier, playerPower, bossExpected, 0f, bossMultiplier);
            }

            if (position.Room < 1 || position.Room > layer.Rooms.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(position), "难度表的第 " + position.Layer + " 层只有 " + layer.Rooms.Count + " 个房间位置,没有第 " + position.Room + " 个。");
            }

            RoomDifficultyDef room = layer.Rooms[position.Room - 1];
            float multiplier;
            if (tier == DifficultyTier.Hard)
            {
                // 高难房间不跟随战力;战力评分仍然要是合法的输入。
                FollowMultiplier(config, playerPower, room.ExpectedPower, config.FollowCoefficient);
                multiplier = config.HardMultiplier;
            }
            else
            {
                multiplier = FollowMultiplier(config, playerPower, room.ExpectedPower, config.FollowCoefficient);
            }

            return new RoomDifficulty(position, tier, playerPower, room.ExpectedPower, room.BaseBudget, multiplier);
        }
    }
}
